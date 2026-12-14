// Usage: swift build/encode-preview.swift proof-out/walkthrough.bgra proof-out/framelet.mp4
// Input is the isolated Avalonia fixture rendered by ./proof.sh --walkthrough.
import Foundation
import AVFoundation
import CoreVideo

let width = 1280, height = 720, frameRate: Int32 = 30
let length = width * height * 4
let args = CommandLine.arguments
precondition(args.count == 3)
let source = try FileHandle(forReadingFrom: URL(fileURLWithPath: args[1]))
let destination = URL(fileURLWithPath: args[2])
let video = try AVAssetWriter(outputURL: destination, fileType: .mp4)
let frames = AVAssetWriterInput(mediaType: .video, outputSettings: [
    AVVideoCodecKey: AVVideoCodecType.h264,
    AVVideoWidthKey: width,
    AVVideoHeightKey: height,
    AVVideoCompressionPropertiesKey: [AVVideoAverageBitRateKey: 5_600_000,
        AVVideoMaxKeyFrameIntervalKey: 30, AVVideoProfileLevelKey: AVVideoProfileLevelH264HighAutoLevel]
])
let adaptor = AVAssetWriterInputPixelBufferAdaptor(assetWriterInput: frames, sourcePixelBufferAttributes: [
    kCVPixelBufferPixelFormatTypeKey as String: Int(kCVPixelFormatType_32BGRA),
    kCVPixelBufferWidthKey as String: width, kCVPixelBufferHeightKey as String: height])
video.add(frames)
video.shouldOptimizeForNetworkUse = true
guard video.startWriting() else { fatalError(video.error?.localizedDescription ?? "Cannot start encoder") }
video.startSession(atSourceTime: .zero)
let pool = adaptor.pixelBufferPool!
var index: Int64 = 0
while let data = try source.read(upToCount: length), !data.isEmpty {
    precondition(data.count == length, "Partial input frame")
    while !frames.isReadyForMoreMediaData {
        if video.status == .failed { fatalError(video.error!.localizedDescription) }
        Thread.sleep(forTimeInterval: 0.005)
    }
    autoreleasepool {
        var buffer: CVPixelBuffer?
        precondition(CVPixelBufferPoolCreatePixelBuffer(nil, pool, &buffer) == kCVReturnSuccess)
        let image = buffer!
        CVPixelBufferLockBaseAddress(image, [])
        let stride = CVPixelBufferGetBytesPerRow(image)
        let pixels = CVPixelBufferGetBaseAddress(image)!
        data.withUnsafeBytes { bytes in
            for row in 0 ..< height {
                memcpy(pixels.advanced(by: stride * row), bytes.baseAddress!.advanced(by: width * 4 * row), width * 4)
            }
        }
        CVPixelBufferUnlockBaseAddress(image, [])
        if !adaptor.append(image, withPresentationTime: CMTime(value: index, timescale: frameRate)) {
            fatalError(video.error?.localizedDescription ?? "Cannot encode input frame")
        }
    }
    index += 1
}
precondition(index > 0, "No input frames")
frames.markAsFinished()
let done = DispatchSemaphore(value: 0)
video.finishWriting { done.signal() }
precondition(done.wait(timeout: .now() + 90) == .success && video.status == .completed, "Encoding failed")
print("Encoded \(index) frames at \(frameRate) fps, \(width) × \(height).")
