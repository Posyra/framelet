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
    public TaskCompletionSource? ReasoningGate { get; set; }
    public List<AI.ChatMessage> History { get; private set; } = [];
    public const string Analysis = "Inspecting the marked area.";
    public bool Fail { get; set; }
    public AI.ChatMessage? Received { get; private set; }
    public const string Answer = "The highlighted area contains a test pattern.";
    public Assistant? LastAssistant { get; private set; }
    public ModelSession Create(Assistant assistant)
    {
        LastAssistant = assistant;
        return new Session(assistant.Configuration, new LocalClient(this));
    }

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
            owner.History = [.. messages];
            owner.Received = owner.History.Last(m => m.Role == AI.ChatRole.User);
            if (owner.Hold) await Task.Delay(Timeout.Infinite, cancellationToken);
            if (owner.Fail) throw new InvalidOperationException("Intentionally rejected by the fixture.");
            yield return new AI.ChatResponseUpdate { Role = AI.ChatRole.Assistant, Contents = [new AI.TextReasoningContent(Analysis[..11])
            {
                AdditionalProperties = new() { ["reasoningItemId"] = "framelet-proof" }
            }] };
            if (owner.ReasoningGate is { } gate) await gate.Task.WaitAsync(cancellationToken);
            yield return new AI.ChatResponseUpdate { Role = AI.ChatRole.Assistant, Contents = [new AI.TextReasoningContent(Analysis[11..])] };
            yield return new AI.ChatResponseUpdate(AI.ChatRole.Assistant, Answer[..20]);
            await Task.Delay(120, cancellationToken);
            yield return new AI.ChatResponseUpdate(AI.ChatRole.Assistant, Answer[20..]) { FinishReason = AI.ChatFinishReason.Stop };
            yield return new AI.ChatResponseUpdate { Contents = [new AI.UsageContent(new AI.UsageDetails
            {
                InputTokenCount = 230, CachedInputTokenCount = 115, OutputTokenCount = 40, ReasoningTokenCount = 16, TotalTokenCount = 270
            })] };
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
        var prefs = new FrameletSettings();
        using var projection = new FrameletImages(host.Services.GetRequiredService<IBlobStorage>(), prefs);
        var delivery = new AskEverywhere(host.Services.GetRequiredService<IBlobStorage>(), chats,
            host.Services.GetRequiredService<IChatService>(), settings, prefs,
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
            clients.ReasoningGate = new(TaskCreationOptions.RunContinuationsAsynchronously);
            await delivery.HandOffAsync(image, new(prompt, ChatTarget.Temporary, false, assistant.Id), default);
            var result = chats.Current;
            await AppearanceChecks.UntilAsync(host, () => !result.IsBusy || result.Data.SelectedNodes.LastOrDefault()?.Message is
                AssistantChatMessage { Spans: [AssistantChatMessageReasoningSpan { ReasoningOutput.Length: > 0 }] }, 12000);
            check(result.IsBusy && result.Data.SelectedNodes[^1].Message is AssistantChatMessage
                { IsBusy: true, Spans: [AssistantChatMessageReasoningSpan interim] } && interim.ReasoningOutput == OfflineVision.Analysis[..11],
                "the first reasoning delta is visible before the provider can return an answer");
            clients.ReasoningGate.TrySetResult();
            clients.ReasoningGate = null;
            await AppearanceChecks.UntilAsync(host, () => !result.IsBusy, 12000);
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
            check(reply?.Spans is [AssistantChatMessageReasoningSpan reasoning, AssistantChatMessageTextSpan] &&
                reasoning.ReasoningOutput == OfflineVision.Analysis && reasoning.FinishedAt.HasValue &&
                reasoning.Metadata.TryGetValue(ReasoningMetadata.ItemIdKey, out var item) && item is "framelet-proof",
                "the native assistant stores ordered reasoning, its provider identity and the answer separately");
            check(reply?.UsageDetails is { InputTokenCount: 230, CachedInputHitRate: .5, OutputTokenCount: 40, ReasoningTokenCount: 16,
                TotalTokenCount: 270, TokensPerSecond: > 0 }, "native turn statistics include reasoning, cache hits and measured generation speed");
            await chats.PersistChatAsync(result.Data.Metadata);
            await chats.FlushPendingSavesAsync();
            var storage = host.Services.GetRequiredService<IChatContextStorage>();
            var stored = await storage.LoadMessagesAsync(result.Data.Metadata.Id, result.Data.SelectedTurns.Single().Id, default);
            var persisted = stored.Values.OfType<AssistantChatMessage>().Single();
            var persistedImage = stored.Values.OfType<UserChatMessage>().Single().Attachments.OfType<FileAttachment>().Single();
            check(persisted.Spans is [AssistantChatMessageReasoningSpan saved, AssistantChatMessageTextSpan answer] &&
                saved.ReasoningOutput == OfflineVision.Analysis && answer.Content == OfflineVision.Answer &&
                persisted.UsageDetails.ReasoningTokenCount == 16 && persistedImage.Description == FrameletImages.Description &&
                saved.Metadata.TryGetValue(ReasoningMetadata.ItemIdKey, out var savedId) && savedId is "framelet-proof",
                "the real host database restores the image marker, separate reasoning, provider metadata, usage and answer");
            persisted.Dispose();
            var native = host.Services.GetRequiredService<IChatService>();
            result.Input.Draft.Text = "Unsent text";
            await delivery.HandOffAsync(image, new("A second picture", ChatTarget.Current, false, assistant.Id), default);
            await AppearanceChecks.UntilAsync(host, () => !result.IsBusy, 12000);
            check(clients.Requests == 2 && result.Data.SelectedTurns.Count == 2 && result.Input.Draft.Text == "Unsent text" &&
                clients.History.SelectMany(m => m.Contents).OfType<AI.TextReasoningContent>().SingleOrDefault()?.Text == OfflineVision.Analysis &&
                clients.History.Any(m => m.Role == AI.ChatRole.Assistant && m.Text.Contains(OfflineVision.Answer)) &&
                clients.History.SelectMany(m => m.Contents).OfType<AI.DataContent>().Count() == 2,
                "a second screenshot in the current chat receives prior reasoning, answer and image without consuming the draft");
            // A collected weak preview forces a fresh read from the managed host blob.
            GC.Collect();
            GC.WaitForPendingFinalizers();
            prefs.RecentChatImages = 1;
            await native.SendMessageAsync(result, new UserChatMessage("Compare the details", []), assistant);
            await AppearanceChecks.UntilAsync(host, () => !result.IsBusy, 12000);
            check(clients.Requests == 3 && clients.History.SelectMany(m => m.Contents).OfType<AI.DataContent>().Count() == 1 &&
                clients.History.Last(m => m.Contents.OfType<AI.DataContent>().Any()).Text.Contains("A second picture") &&
                clients.History.SelectMany(m => m.Contents).OfType<AI.TextReasoningContent>().Count() == 2,
                "a plain native follow-up can see the latest selection within the configured image history limit");
            prefs.RecentChatImages = 0;
            await native.SendMessageAsync(result, new UserChatMessage("Text only", []), assistant);
            await AppearanceChecks.UntilAsync(host, () => !result.IsBusy, 12000);
            check(!clients.History.SelectMany(m => m.Contents).OfType<AI.DataContent>().Any() && clients.History.Any(m => m.Text.Contains(prompt)),
                "turning off image reuse preserves host history but includes no previous screenshot bytes");
            prefs.RecentChatImages = 2;
            var otherChat = chats.CreateChat(true);
            await native.SendMessageAsync(otherChat, new UserChatMessage("Unrelated", [new FileAttachment(persistedImage.HeaderKey,
                persistedImage.FilePath, persistedImage.Sha256, persistedImage.MimeType)]), assistant);
            await AppearanceChecks.UntilAsync(host, () => !otherChat.IsBusy, 12000);
            check(!clients.History.SelectMany(m => m.Contents).Any(c => c is AI.DataContent or AI.TextReasoningContent) &&
                clients.History.All(m => !m.Text.Contains(prompt)), "ordinary user files, even with the same digest, keep native semantics in another chat");
            var textOnly = new CustomAssistant { Name = "Writing assistant",
                Configuration = new AdvancedAssistantConfiguration { InputModalities = Modalities.Text, ModelId = "text-fixture" } };
            settings.Model.CustomAssistants.Add(textOnly);
            settings.Model.SelectedCustomAssistant = textOnly;
            check(delivery.SelectedFor(ChatTarget.Current) == assistant && delivery.SelectedFor(ChatTarget.New) == textOnly &&
                delivery.SelectedFor(ChatTarget.Temporary) == textOnly,
                "the current target uses the conversation preference while new and temporary chats inherit the global assistant");
            settings.SystemAssistant.ImageUnderstanding = new CustomHybridAssistant { AssistantId = assistant.Id };
            await otherChat.DispatchAsync(() => otherChat.Data.Metadata.SetCustomAssistantId(textOnly.Id));
            var vision = delivery.ResolveVision(delivery.SelectedFor(ChatTarget.Current));
            check(vision is { IsImageEnabled: true } resolved && ReferenceEquals(resolved.Assistant, assistant),
                "a text-only chat can use an explicitly configured image-understanding assistant");
            clients.Hold = true;
            result = otherChat;
            await delivery.HandOffAsync(image, new("Stop this request", ChatTarget.Current, false, textOnly.Id, vision), default);
            for (var i = 0; i < 80 && clients.Requests < 6; i++) await Task.Delay(15);
            check(result.IsBusy && clients.Requests == 6 && clients.Received?.Contents.OfType<AI.DataContent>().Count() == 1, "an admitted image operation remains cancellable from chat after the editor is gone");
            check(result.Data.Metadata.CustomAssistantId == textOnly.Id && clients.LastAssistant is CustomAssistant
                { Configuration.ModelId: "framelet-fixture", IsToolCallEnabled: false } && settings.Model.SelectedCustomAssistant == textOnly,
                "a specialized image assistant receives pixels without becoming the conversation or global assistant");
            result.Cancel();
            await AppearanceChecks.UntilAsync(host, () => !chats.Current.IsBusy, 12000);
            var stopped = result.Data.SelectedNodes[^1].Message as AssistantChatMessage;
            check(!result.IsBusy && stopped is { IsCanceled: true, IsBusy: false }, "Stop in Everywhere cancels image analysis and clears its busy state");
            clients.Hold = false;
            clients.Fail = true;
            await delivery.HandOffAsync(image, new("Handle a provider error", ChatTarget.Temporary, false, textOnly.Id, vision), default);
            await AppearanceChecks.UntilAsync(host, () => !chats.Current.IsBusy, 12000);
            var failure = chats.Current.Data.SelectedNodes[^1].Message as AssistantChatMessage;
            check(failure is { IsBusy: false, ErrorMessageKey: not null, IsCanceled: false } && !chats.Current.IsBusy,
                "a model failure results in a readable error without losing the question");
            clients.Fail = false;
            await VerifyConversationSelectionAsync(host, chats, delivery, clients, image, settings, assistant, textOnly, check);
            settings.Model.SelectedCustomAssistant = assistant;
            settings.Model.CustomAssistants.Remove(textOnly);
        }
        finally
        {
            clients.ReasoningGate?.TrySetResult();
            clients.ReasoningGate = null;
            clients.Hold = clients.Fail = false;
            settings.SystemAssistant.ImageUnderstanding = previousVision;
            settings.Model.SelectedCustomAssistant = previous;
            settings.Model.CustomAssistants.Remove(assistant);
            settings.ChatWindow.AutomaticallyGenerateTitle = titles;
        }
    }

    private static async Task VerifyConversationSelectionAsync(IModTestContext host, IChatContextManager chats,
        AskEverywhere delivery, OfflineVision clients, Clip image, Settings settings, CustomAssistant vision,
        CustomAssistant global, Action<bool, string> check)
    {
        var second = new CustomAssistant
        {
            Name = "A different vision assistant", IsToolCallEnabled = false,
            Configuration = new AdvancedAssistantConfiguration
            {
                ModelId = "alternate-fixture", InputModalities = Modalities.Text | Modalities.Image,
                OutputModalities = Modalities.Text, ContextLimit = 16384, OutputLimit = 512
            }
        };
        second.OpenAIOptions.ReasoningEffort = "low|high";
        second.OpenAIOptions.SelectedReasoningEffort = "high";
        settings.Model.CustomAssistants.Add(second);
        try
        {
            var chat = chats.CreateChat(true);
            var metadata = chat.Data.Metadata;
            await chat.DispatchAsync(() => metadata.SetCustomAssistantId(vision.Id));
            var changes = 0;
            metadata.PropertyChanged += (_, args) =>
            {
                if (args.PropertyName == nameof(ChatMetadata.CustomAssistantId)) Interlocked.Increment(ref changes);
            };
            var draft = chat.Input.Draft;
            draft.Text = "Keep intact";
            var initial = clients.Requests;
            await delivery.HandOffAsync(image, new("Use this conversation", ChatTarget.Current, false, vision.Id,
                delivery.ResolveVision(delivery.SelectedFor(ChatTarget.Current))), default);
            await AppearanceChecks.UntilAsync(host, () => !chat.IsBusy, 12000);
            check(clients.Requests == initial + 1 && clients.LastAssistant == vision &&
                metadata.CustomAssistantId == vision.Id && settings.Model.SelectedCustomAssistant == global,
                "the native service accepts the stored conversation assistant even when the global selection differs");
            await delivery.HandOffAsync(image, new("Override this one", ChatTarget.Current, false, second.Id,
                delivery.ResolveVision(second), true), default);
            await AppearanceChecks.UntilAsync(host, () => !chat.IsBusy, 12000);
            check(clients.Requests == initial + 2 && clients.LastAssistant is CustomAssistant
                { Configuration.ModelId: "alternate-fixture", OpenAIOptions.SelectedReasoningEffort: "high" } &&
                clients.Received?.Contents.OfType<AI.DataContent>().SingleOrDefault()?.Data.Span.SequenceEqual(image.Png) == true &&
                changes == 0 && metadata.CustomAssistantId == vision.Id && settings.Model.SelectedCustomAssistant == global &&
                draft.Text == "Keep intact", "an explicit one-image override preserves the assistant throughout admission, generation and completion");
            var sent = await host.Services.GetRequiredService<IChatService>().SubmitMessageAsync(chat,
                new UserChatMessage("Continue with my conversation assistant", []), null, ChatInputDeliveryMode.Queue);
            await AppearanceChecks.UntilAsync(host, () => !chat.IsBusy, 12000);
            check(sent && clients.Requests == initial + 3 && clients.LastAssistant == vision && changes == 0,
                "an ordinary follow-up after an override still runs on the saved conversation assistant");
            var stale = new Question("Never send to a new assistant", ChatTarget.Current, false, vision.Id, delivery.ResolveVision(vision));
            await chat.DispatchAsync(() => metadata.SetCustomAssistantId(second.Id));
            try { await delivery.HandOffAsync(image, stale, default); check(false, "stale conversation selection"); }
            catch (UserNotice)
            {
                check(clients.Requests == initial + 3 && metadata.CustomAssistantId == second.Id,
                    "changing the chat assistant during review cannot silently redirect a screenshot");
            }
            settings.Model.CustomAssistants.Remove(second);
            check(delivery.SelectedFor(ChatTarget.Current) == global,
                "a deleted conversation assistant follows the host fallback on the next review");
        }
        finally { settings.Model.CustomAssistants.Remove(second); }
    }
}
