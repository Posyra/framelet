using System.Reflection;
using System.Text.Json.Nodes;
using Everywhere.AI;
using Everywhere.Automation;
using Everywhere.Harness;
using Everywhere.Modding.Testing;
using Microsoft.Extensions.DependencyInjection;
using Posyra.Framelet.Core;
using Posyra.Framelet.Services;
using AI = Microsoft.Extensions.AI;

namespace Posyra.Framelet.Proof;

/// <summary>Compare actual host-generated requests in memory, with no sockets or credential lookup.</summary>
internal static class AssistantProfileChecks
{
    public static async Task RunAsync(IModTestContext host, Action<bool, string> check)
    {
        var config = new AdvancedAssistantConfiguration
        {
            ModelId = "copy-fixture", Endpoint = "https://framelet.invalid/v1/", SupportsToolCall = true,
            InputModalities = Modalities.Image | Modalities.Text, OutputModalities = Modalities.Text,
            ContextLimit = 65536, OutputLimit = 8192, DefaultReasoningCapabilities = new(true, ["low", "high"]),
            DefaultOpenAIReasoningToggleFormat = OpenAIReasoningToggleFormat.EnableThinking
        };
        var source = new CustomAssistant
        {
            Name = "Settings fixture", IsToolCallEnabled = false, SystemPromptId = Guid.NewGuid(),
            MaxContextRounds = 3, ContextCompressionThreshold = 75, RequestTimeoutSeconds = 121,
            RequestMaxRetries = 0, VisualContextLengthLimit = VisualContextLengthLimit.Minimal,
            ToolEnablementRulesets = new() { ["example"] = false }, Configuration = config,
            OpenAIOptions = { IncludeReasoningContent = false, ThinkingToggleFormat = OpenAIReasoningToggleFormat.Custom,
                ThinkingType = "enabled", Temperature = "0.31", TopP = "0.78", PresencePenalty = "0.22", FrequencyPenalty = "0.63" },
            OpenAIResponsesOptions = { ReasoningSummary = "detailed", Temperature = "0.32", TopP = "0.76" },
            AnthropicOptions = { ThinkingConfig = AnthropicRequestThinkingConfig.Enabled, BudgetTokens = 3040,
                CacheControl = AnthropicRequestCacheControl.NoCache, Temperature = "0.33", TopP = "0.74", TopK = "14" },
            GoogleOptions = { IncludeThoughts = false, ThinkingBudget = "2240", Temperature = "0.34", TopP = "0.72", TopK = "9" },
            GoogleInteractionsOptions = { IncludeThoughts = false, Temperature = "0.35", TopP = "0.70" },
            MistralOptions = { IncludeReasoningContent = false, Temperature = "0.36", TopP = "0.68" }
        };
        source.RequestHeaders.Add(new("X-Example", "offline"));
        source.RequestHeaders.Add(new("x-Example", "ignored duplicate"));
        source.RequestHeaders.Add(new("bad header", "ignored invalid name"));
        using var pattern = PixelChecks.Pattern(24, 12);
        var png = Pixels.Encode(pattern);
        foreach (var schema in Enum.GetValues<ModelProviderSchema>())
        {
            config.Schema = schema;
            config.SelectNoAuthentication();
            if (source.EffectiveReasoningOptions is { } reasoning)
            {
                reasoning.ReasoningEffort = "low|high";
                reasoning.SelectedReasoningEffort = "high";
            }
            if (source.EffectiveReasoningToggleOptions is { } toggle) toggle.ReasoningToggle = ReasoningToggleState.On;
            var copy = OneTimeAssistant.Create(source);
            check(copy.Id == Guid.Empty && source.Id != Guid.Empty && copy.IsToolCallEnabled == source.IsToolCallEnabled &&
                copy.RequestTimeoutSeconds == 121 && copy.RequestMaxRetries == 0 && copy.MaxContextRounds == 3 &&
                copy.ContextCompressionThreshold == 75 && copy.VisualContextLengthLimit == source.VisualContextLengthLimit &&
                copy.SystemPromptId == source.SystemPromptId && copy.Configuration != source.Configuration &&
                copy.ToolEnablementRulesets?["example"] == false && copy.ToolEnablementRulesets != source.ToolEnablementRulesets &&
                copy.RequestHeaders.GetEffectiveHeaders()["X-Example"] == "offline" && copy.RequestHeaders.Count == 1 &&
                copy.Configuration.Schema == schema && copy.Configuration.DefaultReasoningCapabilities == config.DefaultReasoningCapabilities &&
                copy.Configuration.DefaultOpenAIReasoningToggleFormat == config.DefaultOpenAIReasoningToggleFormat &&
                copy.Configuration is AdvancedAssistantConfiguration { Authentication: NoAuthentication },
                $"one-image {schema} preserves the model, runtime capabilities, prompt, effective headers and tool preferences");
            var original = source.EffectiveSchemaOptions;
            var snapshot = copy.EffectiveSchemaOptions;
            var fields = original?.GetType().GetProperties(BindingFlags.Public | BindingFlags.Instance)
                .Where(p => p.SetMethod?.IsPublic == true).ToArray() ?? [];
            check(schema == ModelProviderSchema.Ollama ? original is null && snapshot is null :
                fields.Length > 0 && original != snapshot && fields.All(p => Equals(p.GetValue(original), p.GetValue(snapshot))),
                $"one-image {schema} preserves all {fields.Length} writable protocol properties");
            var expected = await CaptureAsync(host, source, png);
            var actual = await CaptureAsync(host, copy, png);
            check(expected.Endpoint == actual.Endpoint && expected.Header == "offline" && actual.Header == expected.Header &&
                JsonNode.DeepEquals(expected.Body, actual.Body) && ContainsImage(actual.Body, Convert.ToBase64String(png)),
                $"the native {schema} transport builds the same image request for the saved profile and its one-time override");
        }
        var keyId = Guid.NewGuid();
        var preset = new PresetAssistantConfiguration
        {
            ProviderId = "offline-preset", ModelId = "preset-image", Schema = ModelProviderSchema.OpenAIResponses,
            Authentication = new ApiKeyAuthentication { ApiKeyId = keyId }
        };
        source.Configuration = preset;
        var byKey = OneTimeAssistant.Create(source);
        preset.SelectApiKeyAuthentication(Guid.NewGuid());
        check(byKey.Configuration is PresetAssistantConfiguration { ProviderId: "offline-preset", ModelId: "preset-image" } saved &&
            saved.GetApiKeyId() == keyId && saved.Authentication != preset.Authentication,
            "a preset retains an independent key reference without reading the credential store");
        var account = new ExternalAuthentication { ProviderId = "offline-provider", AccountId = "a", Parameters = new() { ["mode"] = "test" } };
        preset.Authentication = account;
        var byAccount = OneTimeAssistant.Create(source);
        account.AccountId = "b";
        account.Parameters["mode"] = "changed";
        check(byAccount.Configuration is PresetAssistantConfiguration { Authentication: ExternalAuthentication external } &&
            external.AccountId == "a" && external.ProviderId == "offline-provider" && external.Parameters?["mode"]?.GetValue<string>() == "test",
            "a preset's external account and options are isolated from later changes");
        source.Configuration = new OfficialAssistantConfiguration { ModelId = "gateway-fixture", Schema = ModelProviderSchema.Google };
        var official = OneTimeAssistant.Create(source);
        check(official.Configuration is OfficialAssistantConfiguration { ModelId: "gateway-fixture" } &&
            !official.Configuration.SupportsCustomRequestHeaders && official.RequestHeaders.Count == 0 &&
            official.GoogleOptions.ThinkingBudget == source.GoogleOptions.ThinkingBudget,
            "the official gateway keeps its own options and never inherits custom headers");
        source.Configuration = new AdvancedAssistantConfiguration { ModelId = "unsupported", Authentication = new UnknownAuthentication() };
        try { OneTimeAssistant.Create(source); check(false, "unsupported authentication"); }
        catch (UserNotice error)
        {
            check(error.InnerException is null && !error.Message.Contains("unsupported") && !error.Message.Contains("X-Example"),
                "unsupported account snapshots stop with a private user notice and no provider details");
        }
    }

    private sealed class UnknownAuthentication : AssistantAuthentication
    {
        public override AssistantAuthenticationKind Kind => AssistantAuthenticationKind.External;
    }

    private static bool ContainsImage(JsonNode? node, string image) => node switch
    {
        JsonObject obj => obj.Any(entry => ContainsImage(entry.Value, image)),
        JsonArray array => array.Any(entry => ContainsImage(entry, image)),
        JsonValue value => value.TryGetValue<string>(out var text) && text.Contains(image, StringComparison.Ordinal),
        _ => false
    };

    private static async Task<Captured> CaptureAsync(IModTestContext host, CustomAssistant assistant, byte[] png)
    {
        var wire = new OfflineTransport();
        var factory = ActivatorUtilities.CreateInstance<ModelSessionFactory>(host.Services, wire);
        using var session = factory.Create(assistant);
        var prompt = new AI.ChatMessage(AI.ChatRole.User, [new AI.TextContent("Pattern"), new AI.DataContent(png, "image/png")]);
        await foreach (var update in session.StreamRequestAsync([prompt], session.CreateChatOptions(), new ChatRequestOptions(0)))
            if (update is ChatRequestUpdate.AttemptFailed) break;
        return wire.Request ?? throw new InvalidOperationException($"{session.Dialect} did not reach the offline transport.");
    }

    private sealed record Captured(Uri Endpoint, string? Header, JsonNode Body);

    private sealed class OfflineTransport : HttpMessageHandler, IHttpClientFactory
    {
        public Captured? Request { get; private set; }
        public HttpClient CreateClient(string name) => new(this);
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage message, CancellationToken token)
        {
            if (Request is not null || message.RequestUri?.Host != "framelet.invalid" || message.Content is null)
                throw new InvalidOperationException("Unexpected fixture request.");
            var body = JsonNode.Parse(await message.Content.ReadAsStringAsync(token))!;
            Request = new(message.RequestUri, message.Headers.TryGetValues("X-Example", out var headers) ? headers.Single() : null, body);
            return new(System.Net.HttpStatusCode.BadRequest) { Content = new StringContent("{}") };
        }
    }
}
