using System.Diagnostics;
using System.Globalization;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Everywhere.Modding.Testing;
using Posyra.Framelet.Core;
using Posyra.Framelet.Services;
using Posyra.Framelet.Views;
using static Posyra.Framelet.Proof.PickerChecks;

namespace Posyra.Framelet.Proof;

/// <summary>Opt-in timings for the isolated picker. No desktop clipboard or input injection.</summary>
internal static class PickerBenchmark
{
    public static async Task RunAsync(IModTestContext host, string output, Action<bool, string> check)
    {
        var owner = new Window();
        owner.Show();
        try
        {
            var settings = new FrameletSettings { ClipboardMinutes = 0, ClipboardCount = 250, Motion = MotionChoice.Full };
            await using var shelf = new ClipboardShelf(owner.Clipboard!, settings, host.DataDirectory, () => 1, () => false);
            shelf.Configure();
            using var bitmap = Pixels.Decode(await File.ReadAllBytesAsync("tests/fixtures/coast.png"));
            var image = Clip.Picture(bitmap);
            var samples = new List<(string Step, int Cycle, double Milliseconds)>();
            var correct = 0;
            var paced = Environment.GetEnvironmentVariable("PROOF_PACED") == "1";
            const int cycles = 24;
            for (var i = 249; i >= 0; i--)
                shelf.History.Remember(i == 1 ? image : Clip.Plain($"coast {i:000} record " + new string('a', 4096)));
            check(shelf.History.Items.Count == 250, "the timing fixture fills the largest history list");
            for (var cycle = -4; cycle < cycles; cycle++)
            {
                var timer = Stopwatch.StartNew();
                var picker = new ClipboardPicker(shelf, settings, ClipAction.Paste);
                picker.Show();
                await Present();
                Record("open");
                var search = Find<TextBox>(picker, "SearchHistory");
                foreach (var term in new[] { "c", "co", "coa", "coast", "coast 2", "coast 24", "coast 243" })
                {
                    if (paced) await Task.Delay(55);
                    timer.Restart();
                    search.Text = term;
                    await Present();
                    Record("search");
                }
                timer.Restart();
                KeyPress(picker, Key.Enter);
                var result = await picker.Completion.WaitAsync(TimeSpan.FromSeconds(3));
                Record("commit");
                if (cycle >= 0 && result is { Action: ClipAction.Paste, Item.Text: { } text } && text.StartsWith("coast 243 ", StringComparison.Ordinal)) correct++;
                await host.DrainUIAsync();
                if (paced) await Task.Delay(180);

                async Task Present()
                {
                    await host.DrainUIAsync();
                    picker.UpdateLayout();
                    AvaloniaHeadlessPlatform.ForceRenderTimerTick();
                }
                void Record(string step)
                {
                    if (cycle == -4 && step == "open") Console.WriteLine($"COLD {timer.Elapsed.TotalMilliseconds:F3}");
                    if (cycle >= 0) samples.Add((step, cycle, timer.Elapsed.TotalMilliseconds));
                }
            }
            check(correct == cycles, $"all {cycles} selections target the requested result");
            var lines = samples.Select(s => string.Create(CultureInfo.InvariantCulture, $"{s.Step},{s.Cycle},{s.Milliseconds:F4}"));
            await File.WriteAllLinesAsync(Path.Combine(output, "picker-timings.csv"), lines.Prepend("step,cycle,milliseconds"));
            foreach (var group in samples.GroupBy(s => s.Step))
            {
                var ms = group.Select(s => s.Milliseconds).Order().ToArray();
                var median = (ms[(ms.Length - 1) / 2] + ms[ms.Length / 2]) * .5;
                var p95 = ms[(int)Math.Ceiling(ms.Length * .95) - 1];
                Console.WriteLine($"BENCH {group.Key} n={ms.Length} median {median:F2} ms p95 {p95:F2} ms");
            }
        }
        finally { owner.Close(); }
    }
}
