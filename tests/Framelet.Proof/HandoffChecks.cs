using System.Reflection;
using CommunityToolkit.Mvvm.Messaging;
using Everywhere.Messages;
using Everywhere.AI;
using Everywhere.Chat;
using Everywhere.Configuration;
using Everywhere.Modding.Testing;
using Everywhere.Harness;
using Everywhere.Storage;
using Microsoft.Extensions.DependencyInjection;
using Posyra.Framelet.Core;
using Posyra.Framelet.Services;
using SkiaSharp;

namespace Posyra.Framelet.Proof;

internal static class HandoffChecks
{
    public static async Task RunAsync(IModTestContext host, Action<bool, string> check)
    {
        var folder = Path.Combine(host.DataDirectory, "framelet-test");
        var settings = new FrameletSettings { SaveDirectory = folder, FilePattern = "../demo-{width}x{height}" };
        using var raw = PixelChecks.Pattern(710, 480);
        using var image = SKImage.FromBitmap(raw);
        var area = new Box(30, 20, 600, 400);
        using var result = Renderer.Flatten(image, new(area, [new Mark(Tool.Cover, new(40, 30), new(70, 80), default)]));
        var clip = Clip.Picture(result);
        var sources = Enumerable.Range(0, 8).Select(i =>
        {
            using var sample = PixelChecks.Pattern(60, 40, i);
            return Clip.Picture(sample);
        }).ToArray();
        var files = await Task.WhenAll(sources.Select(value => Files.QuickSaveAsync(value, settings, default)));
        check(files.Distinct().Count() == sources.Length, $"concurrent quick saves reserve {files.Distinct().Count()} unique filenames");
        check(files.All(p => Path.GetFullPath(Path.GetDirectoryName(p) ?? "") == Path.GetFullPath(folder)), "quick-save paths stay under the destination");
        check(files.Zip(sources).All(pair => File.ReadAllBytes(pair.First).SequenceEqual(pair.Second.Png ?? [])), "concurrent output matches complete flattened PNG data");
        check(Files.Stem("NUL.txt", clip, DateTimeOffset.Now) == "Framelet-NUL.txt" && Files.Stem("....", clip, DateTimeOffset.Now) == "Framelet",
            "portable filename templates cannot escape or address a reserved device");
        var store = Path.Combine(folder, "recent");
        await using (var recent = new RecentImages(folder, settings))
        {
            await recent.LoadAsync(default);
            recent.History.Remember(clip);
        }
        check(!Directory.Exists(store), "in-memory screenshot history creates no image files");
        settings.CanPersistHistory = true;
        await using (var recent = new RecentImages(folder, settings))
        {
            await recent.LoadAsync(default);
            recent.History.Remember(clip);
        }
        var saved = Directory.GetFiles(store).Single();
        check(File.ReadAllBytes(saved).SequenceEqual(clip.Png ?? []), "opt-in archive contains only the cropped and redacted PNG");
        var unrelated = Path.Combine(store, "user-image.png");
        await File.WriteAllTextAsync(unrelated, "untouched");
        await using (var reload = new RecentImages(folder, settings))
        {
            await reload.LoadAsync(default);
            check(reload.History.Items.Single().Id == clip.Id, "archive restores and checks content hashes");
            settings.CanPersistHistory = false;
            reload.Configure();
        }
        check(!File.Exists(saved) && File.Exists(unrelated), "disabling disk history removes only mod-owned records");
        settings.CanPersistHistory = true;
        await using (var seed = new RecentImages(folder, settings))
        {
            await seed.LoadAsync(default);
            seed.History.Remember(clip);
        }
        await using (var reopening = new RecentImages(folder, settings))
        {
            var read = reopening.LoadAsync(default);
            reopening.History.Remember(sources[0]);
            await read;
            check(reopening.History.Items.Select(entry => entry.Id).SequenceEqual(new[] { sources[0].Id, clip.Id }),
                "a new capture stays above older images restored asynchronously");
        }
        await using (var clearing = new RecentImages(folder, settings))
        {
            var read = clearing.LoadAsync(default);
            clearing.Clear();
            await read;
            check(clearing.History.Items.Count == 0, "clearing during startup invalidates the in-flight archive");
        }
        check(!Directory.EnumerateFiles(store, "frame-*.png").Any() && File.Exists(unrelated), "a clear issued during startup reaches disk");
        await using (var reenabled = new RecentImages(folder, settings))
        {
            var read = reenabled.LoadAsync(default);
            settings.CanPersistHistory = false;
            reenabled.Configure();
            await read;
            settings.CanPersistHistory = true;
            reenabled.Configure();
            reenabled.History.Remember(sources[2]);
        }
        check(Directory.GetFiles(store, "frame-*.png").Length == 1, "disabling during a read does not break later persistence");
        settings.CanPersistHistory = false;
        var hostSettings = host.Services.GetRequiredService<Settings>();
        var contexts = host.Services.GetRequiredService<IChatContextManager>();
        var service = DispatchProxy.Create<IChatService, LocalAdmission>();
        var recorder = (LocalAdmission)service;
        var ask = new AskEverywhere(host.Services.GetRequiredService<IBlobStorage>(), contexts, service, hostSettings, settings);
        var listener = new object();
        var reveals = new List<(Guid, string)>();
        var uncloaked = 0;
        WeakReferenceMessenger.Default.Register<object, CloakChatWindowMessage>(listener, (_, message) => { if (!message.IsCloaked) uncloaked++; });
        WeakReferenceMessenger.Default.Register<object, Tuple<Guid, string, Action>, string>(listener, ChatletBridge.Present, (_, message) =>
        {
            reveals.Add((message.Item1, message.Item2));
            message.Item3();
        });
        var existing = contexts.CreateChat(true);
        existing.Input.Draft.Text = "keep this original draft";
        settings.CustomQuestion = "{language} | {width} × {height}";
        settings.Language = "French";
        check(Prompts.Compose(Recipe.Custom, settings, 600, 400) == "French | 600 × 400" &&
            Prompts.Compose(Recipe.Translate, settings, 600, 400).Contains("French"), "prompt placeholders and translation target are expanded");
        try
        {
            await ask.HandOffAsync(clip, new("new text", ChatTarget.Current, true, null), default);
            check(false, "existing draft must not be replaced");
        }
        catch (UserNotice) { check(existing.Input.Draft.Text == "keep this original draft", "existing text is protected from draft replacement"); }
        await ask.HandOffAsync(clip, new("Explain the route", ChatTarget.Temporary, true, null), default);
        check(reveals.SequenceEqual([(contexts.Current.Data.Metadata.Id, "framelet.draft")]) && uncloaked == 0,
            "the accepted draft requests just its own bubble, with no full window reveal or duplicated handoff");
        settings.Presentation = ChatPresentation.Bubble;
        var draft = contexts.Current.Input.Draft;
        var attachment = draft.AttachmentsSource.Items.OfType<FileAttachment>().Single();
        var actual = await File.ReadAllBytesAsync(attachment.FilePath);
        check(contexts.Current.Data.Metadata.IsTemporary && draft.Text == "Explain the route" && attachment.IsImage &&
            actual.SequenceEqual(clip.Png ?? []) && recorder.Calls == 0 && existing.Input.Draft.Text == "keep this original draft",
            "real temporary host draft owns exactly the flattened image and question with no provider call");
        using var reduced = Pixels.Decode(AskEverywhere.Prepare(clip, 512));
        check(reduced.Width == 512 && reduced.Height == 341, "chat size limit preserves image aspect ratio");
        var selected = hostSettings.Model.SelectedCustomAssistant;
        var fake = new CustomAssistant { Name = "Framelet offline test",
            Configuration = new AdvancedAssistantConfiguration { InputModalities = Modalities.Text | Modalities.Image, ModelId = "fixture" } };
        hostSettings.Model.CustomAssistants.Add(fake);
        hostSettings.Model.SelectedCustomAssistant = fake;
        try
        {
            await ask.HandOffAsync(clip, new("Read only this selection", ChatTarget.Current, false, fake.Id), default);
            check(recorder.Calls == 1 && recorder.Prompt == "Read only this selection" && recorder.Png?.SequenceEqual(clip.Png!) == true &&
                draft.Text == "Explain the route" && draft.AttachmentsSource.Count == 1 && ReferenceEquals(recorder.Assistant, fake),
                "direct handoff submits one native message to the selected assistant and leaves other draft contents untouched");
            check(reveals.Count == 2 && reveals.Last() == (contexts.Current.Data.Metadata.Id, "framelet.ask.bubble") && uncloaked == 0,
                "the explicit image question requests a bubble only after host admission");
            WeakReferenceMessenger.Default.UnregisterAll(listener, ChatletBridge.Present);
            ChatletBridge.Reveal(contexts.Current.Data.Metadata.Id, false, ChatPresentation.Capsule);
            check(uncloaked == 1, "an absent Chatlet falls back to one host reveal");
            WeakReferenceMessenger.Default.UnregisterAll(listener);
            var approved = ask.ResolveVision(ask.SelectedFor(ChatTarget.Current));
            fake.Configuration.ModelId = "different-fixture";
            try { await ask.HandOffAsync(clip, new("model changed", ChatTarget.Current, false, fake.Id, approved), default); check(false, "changed model"); }
            catch (UserNotice) { check(recorder.Calls == 1, "changing the model behind an open preview requires another review"); }
            fake.Configuration.InputModalities = Modalities.Text;
            try { await ask.HandOffAsync(clip, new("no images", ChatTarget.Current, false, fake.Id), default); check(false, "text only"); }
            catch (UserNotice) { check(recorder.Calls == 1, "a text-only assistant cannot receive a misleading file-only prompt"); }
            fake.Configuration.InputModalities = Modalities.Text | Modalities.Image;
            var other = new CustomAssistant { Name = "Second fixture", Configuration = new AdvancedAssistantConfiguration
                { InputModalities = Modalities.Image | Modalities.Text, ModelId = "alternate" } };
            hostSettings.Model.CustomAssistants.Add(other);
            var directed = new Question("Read with second", ChatTarget.Temporary, false, other.Id, ask.ResolveVision(other), true);
            try
            {
                await ask.HandOffAsync(clip, directed, default);
                check(recorder.Calls == 2 && recorder.Assistant is CustomAssistant { Configuration.ModelId: "alternate" } once &&
                    once.Id == Guid.Empty && other.Id != Guid.Empty && ReferenceEquals(ask.SelectedFor(ChatTarget.Current), fake),
                    "an explicit screenshot choice goes to the second model without changing the chat assistant");
                other.Configuration.ModelId = "modified";
                try { await ask.HandOffAsync(clip, directed, default); check(false, "stale image target"); }
                catch (UserNotice) { check(recorder.Calls == 2, "a replaced explicit model requires review"); }
                var conversation = contexts.Current;
                conversation.Input.Draft.Text = "Keep this conversation intact";
                async Task ExpectBlocked(Question question, string reason)
                {
                    try { await ask.HandOffAsync(clip, question, default); check(false, reason); }
                    catch (UserNotice)
                    {
                        check(recorder.Calls == 2 && contexts.Current == conversation &&
                            conversation.Input.Draft.Text == "Keep this conversation intact" && hostSettings.Model.SelectedCustomAssistant == fake,
                            reason + " stops before sending or creating a new chat and keeps the original draft");
                    }
                }
                var profile = (AdvancedAssistantConfiguration)other.Configuration;
                profile.ModelId = "alternate";
                profile.SelectApiKeyAuthentication(Guid.NewGuid());
                await ExpectBlocked(directed, "a changed key reference");
                profile.SelectExternalAuthentication("fixture", "first");
                var external = directed with { Vision = ask.ResolveVision(other) };
                profile.SelectExternalAuthentication("fixture", "second");
                await ExpectBlocked(external, "a changed account at the same endpoint");
                profile.SelectNoAuthentication();
                profile.Schema = (ModelProviderSchema)int.MaxValue;
                await ExpectBlocked(directed with { Vision = ask.ResolveVision(other) }, "an unsupported protocol");
                profile.Schema = ModelProviderSchema.OpenAI;
                profile.ModelId = null;
                await ExpectBlocked(directed with { Vision = ask.ResolveVision(other) }, "a profile missing its model");
            }
            finally { hostSettings.Model.CustomAssistants.Remove(other); }
            try { await ask.HandOffAsync(clip, directed, default); check(false, "removed assistant"); }
            catch (UserNotice) { check(recorder.Calls == 2, "removed assistant fails closed without rerouting an image"); }
            var origin = ChatDestination.Capture(contexts.CaptureNavigationSnapshot());
            var nextChat = contexts.CreateChat(true);
            foreach (var draftOnly in new[] { false, true })
            {
                var stale = new Question("Quick question", ChatTarget.Current, draftOnly, fake.Id, ask.ResolveVision(ask.SelectedFor(ChatTarget.Current))) { Origin = origin };
                try { await ask.HandOffAsync(clip, stale, default); check(false, "stale quick question destination"); }
                catch (UserNotice)
                {
                    check(recorder.Calls == 2 && contexts.Current == nextChat && !nextChat.Input.HasContent,
                        $"switching chats during flattening blocks a quick question before handoff (draft={draftOnly})");
                }
            }
            await nextChat.DispatchAsync(() => nextChat.Data.StartTurn(new UserChatMessage("A", [])));
            var original = ChatDestination.Capture(contexts.CaptureNavigationSnapshot());
            await nextChat.DispatchAsync(() => nextChat.Data.CreateBranchOn(nextChat.Data.SelectedNodes[^1], new UserChatMessage("B", [])));
            var staleBranch = new Question("Wrong branch", ChatTarget.Current, false, fake.Id) { Origin = original };
            try { await ask.HandOffAsync(clip, staleBranch, default); check(false, "stale branch"); }
            catch (UserNotice)
            {
                check(original.Navigation == contexts.CaptureNavigationSnapshot() && recorder.Calls == 2 &&
                    nextChat.Data.SelectedNodes[^1].Message is UserChatMessage { Content: "B" },
                    "a branch change within the same chat invalidates an open question without sending");
            }
            using var stopping = new CancellationTokenSource();
            var stopped = new AskEverywhere(host.Services.GetRequiredService<IBlobStorage>(), contexts, service, hostSettings,
                settings, lifetime: stopping.Token);
            var preparing = stopped.HandOffAsync(clip, new("Canceled", ChatTarget.Temporary, false, fake.Id), default);
            stopping.Cancel();
            try { await preparing; check(false, "stopped image operation"); }
            catch (OperationCanceledException)
            {
                check(recorder.Calls == 2 && contexts.Current == nextChat, "unloading during image preparation never creates a new chat or sends");
            }
            await AssistantProfileChecks.RunAsync(host, check);
            settings.CanSend = false;
            try { await ask.HandOffAsync(clip, new("not allowed", ChatTarget.New, false, fake.Id), default); check(false, "draft-only mode"); }
            catch (UserNotice) { check(recorder.Calls == 2, "draft-only mode prevents direct submission"); }
        }
        finally
        {
            hostSettings.Model.SelectedCustomAssistant = selected;
            hostSettings.Model.CustomAssistants.Remove(fake);
        }
    }

    public class LocalAdmission : DispatchProxy
    {
        public int Calls { get; private set; }
        public string? Prompt { get; private set; }
        public byte[]? Png { get; private set; }
        public Assistant? Assistant { get; private set; }
        protected override object? Invoke(MethodInfo? method, object?[]? args)
        {
            if (method?.Name != nameof(IChatService.SendMessageAsync) || args is not [ChatContext,
                    UserChatMessage { Attachments: [FileAttachment { Description: FrameletImages.Description } file] } message, Assistant assistant])
                throw new InvalidOperationException("Unexpected chat call.");
            Calls++;
            Prompt = message.Content;
            Png = File.ReadAllBytes(file.FilePath);
            Assistant = assistant;
            return Task.FromResult(true);
        }
    }
}
