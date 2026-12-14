using System.Runtime.CompilerServices;
using Everywhere.AI;
using Everywhere.Chat;
using Everywhere.Configuration;
using Everywhere.Harness;
using Everywhere.Modding.Testing;
using Everywhere.Storage;
using Microsoft.Extensions.DependencyInjection;
using Posyra.Framelet.Core;
using Posyra.Framelet.Services;
using SkiaSharp;
using AI = Microsoft.Extensions.AI;

namespace Posyra.Framelet.Proof;

/// <summary>Keep the real conversation, blob, image, prompt and streaming pipelines. Replace only the final model transport.</summary>
internal sealed class OfflineVision : IModelSessionFactory
{
    public int Requests { get; private set; }
    public bool Hold { get; set; }
    public bool Fail { get; set; }
    public AI.ChatMessage? Received { get; private set; }
    public const string Answer = "The highlighted area contains a test pattern.";
    public ModelSession Create(Assistant assistant) => new Session(assistant.Configuration, new LocalClient(this));

    private sealed class Session(AssistantConfiguration config, AI.IChatClient client) : ModelSession(config,
        new ModelConnection(config.Schema, "https://framelet.invalid/", null, new HttpClient(new NoNetwork()), null, 0))
    {
        public override string Dialect => "framelet-fixture";
        public override AI.IChatClient ChatClient => client;
    }
    private sealed class NoNetwork : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token) =>
            throw new InvalidOperationException("The offline vision test cannot access a provider.");
    }
    private sealed class LocalClient(OfflineVision owner) : AI.IChatClient
    {
        public object? GetService(Type serviceType, object? serviceKey = null) => serviceKey is null && serviceType.IsInstanceOfType(this) ? this : null;
        public void Dispose() { }
        public Task<AI.ChatResponse> GetResponseAsync(IEnumerable<AI.ChatMessage> messages, AI.ChatOptions? options = null,
            CancellationToken cancellationToken = default) => throw new NotSupportedException("Expected streaming.");
        public async IAsyncEnumerable<AI.ChatResponseUpdate> GetStreamingResponseAsync(IEnumerable<AI.ChatMessage> messages,
            AI.ChatOptions? options = null, [EnumeratorCancellation] CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            owner.Requests++;
            owner.Received = messages.Last(m => m.Role == AI.ChatRole.User);
            if (owner.Hold) await Task.Delay(Timeout.Infinite, cancellationToken);
            if (owner.Fail) throw new InvalidOperationException("Intentionally rejected by the fixture.");
            yield return new AI.ChatResponseUpdate(AI.ChatRole.Assistant, Answer[..20]);
            await Task.Delay(5, cancellationToken);
            yield return new AI.ChatResponseUpdate(AI.ChatRole.Assistant, Answer[20..]) { FinishReason = AI.ChatFinishReason.Stop };
        }
    }
}

internal static class VisionChecks
{
    public static async Task RunAsync(IModTestContext host, Action<bool, string> check)
    {
        var settings = host.Services.GetRequiredService<Settings>();
        var clients = (OfflineVision)host.Services.GetRequiredService<IModelSessionFactory>();
        var chats = host.Services.GetRequiredService<IChatContextManager>();
        var delivery = new AskEverywhere(host.Services.GetRequiredService<IBlobStorage>(), chats,
            host.Services.GetRequiredService<IChatService>(), settings, new FrameletSettings(),
            host.Services.GetRequiredService<AssistantSpecializationResolver>());
        var previous = settings.Model.SelectedCustomAssistant;
        var titles = settings.ChatWindow.AutomaticallyGenerateTitle;
        var previousVision = settings.SystemAssistant.ImageUnderstanding;
        var assistant = new CustomAssistant
        {
            Name = "Offline vision fixture", IsToolCallEnabled = false,
            Configuration = new AdvancedAssistantConfiguration
            {
                ModelId = "framelet-fixture", InputModalities = Modalities.Text | Modalities.Image,
                OutputModalities = Modalities.Text, ContextLimit = 32768, OutputLimit = 1024
            }
        };
        settings.ChatWindow.AutomaticallyGenerateTitle = false;
        settings.Model.CustomAssistants.Add(assistant);
        settings.Model.SelectedCustomAssistant = assistant;
        try
        {
            using var pattern = PixelChecks.Pattern(680, 410);
            using var source = SKImage.FromBitmap(pattern);
            var cover = new Mark(Tool.Cover, new(72, 65), new(206, 141), default);
            using var redacted = Renderer.Flatten(source, new(new Box(32, 50, 512, 322), [cover]));
            var image = Clip.Picture(redacted);
            const string prompt = "What is in this annotated image?";
            var before = chats.Current;
            await delivery.HandOffAsync(image, new(prompt, ChatTarget.Temporary, false, assistant.Id), default);
            var result = chats.Current;
            await delivery.DrainAsync().WaitAsync(TimeSpan.FromSeconds(12));
            check(result != before && result.Data.Metadata.IsTemporary, "image send opens a new temporary conversation in the real host");
            for (var i = 0; i < 240 && result.IsBusy; i++) { await host.DrainUIAsync(); await Task.Delay(25); }
            await host.DrainUIAsync();
            var reply = result.Data.GetAllNodes().Where(n => n.IsMessageLoaded).Select(n => n.Message).OfType<AssistantChatMessage>().LastOrDefault();
            var data = clients.Received?.Contents.OfType<AI.DataContent>().SingleOrDefault();
            check(clients.Requests == 1 && clients.Received?.Text.Contains(prompt, StringComparison.Ordinal) == true,
                $"the host forwards the question through the model-session interface exactly once ({clients.Requests} received)");
            check(data is not null && data.MediaType == "image/png" && data.Data.Span.SequenceEqual(image.Png),
                "the vision model receives only the flattened selection, including the opaque cover");
            check(!result.IsBusy && reply is { Error: null, IsCanceled: false } &&
                string.Concat(reply.Spans.OfType<AssistantChatMessageTextSpan>().Select(s => s.Content)) == OfflineVision.Answer,
                "the host assembles a two-part answer back into the same temporary conversation");
            var textOnly = new CustomAssistant { Name = "Writing assistant",
                Configuration = new AdvancedAssistantConfiguration { InputModalities = Modalities.Text, ModelId = "text-fixture" } };
            settings.Model.CustomAssistants.Add(textOnly);
            settings.Model.SelectedCustomAssistant = textOnly;
            settings.SystemAssistant.ImageUnderstanding = new CustomHybridAssistant { AssistantId = assistant.Id };
            check(delivery.Vision is { IsImageEnabled: true } resolved && ReferenceEquals(resolved.Assistant, assistant),
                "a text-only chat can use an explicitly configured image-understanding assistant");
            clients.Hold = true;
            await delivery.HandOffAsync(image, new("Stop this request", ChatTarget.Current, false, textOnly.Id, delivery.Vision), default);
            for (var i = 0; i < 80 && clients.Requests < 2; i++) await Task.Delay(15);
            check(result.IsBusy && clients.Requests == 2, "an admitted image operation remains cancellable from chat after the editor is gone");
            result.Cancel();
            await delivery.DrainAsync().WaitAsync(TimeSpan.FromSeconds(12));
            var stopped = result.Data.SelectedNodes[^1].Message as AssistantChatMessage;
            check(!result.IsBusy && stopped is { IsCanceled: true, IsBusy: false }, "Stop in EveryWhere cancels image analysis and clears its busy state");
            clients.Hold = false;
            clients.Fail = true;
            await delivery.HandOffAsync(image, new("Handle a provider error", ChatTarget.Temporary, false, textOnly.Id, delivery.Vision), default);
            await delivery.DrainAsync().WaitAsync(TimeSpan.FromSeconds(12));
            var failure = chats.Current.Data.SelectedNodes[^1].Message as AssistantChatMessage;
            check(failure is { IsBusy: false, ErrorMessageKey: not null, IsCanceled: false } && !chats.Current.IsBusy,
                "a model failure results in a readable error without losing the question");
            settings.Model.SelectedCustomAssistant = assistant;
            settings.Model.CustomAssistants.Remove(textOnly);
        }
        finally
        {
            clients.Hold = clients.Fail = false;
            settings.SystemAssistant.ImageUnderstanding = previousVision;
            settings.Model.SelectedCustomAssistant = previous;
            settings.Model.CustomAssistants.Remove(assistant);
            settings.ChatWindow.AutomaticallyGenerateTitle = titles;
        }
    }
}
