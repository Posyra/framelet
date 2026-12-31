using Everywhere.AI;
using Everywhere.Configuration.Engine;
using static Posyra.Framelet.Core.Tr;

namespace Posyra.Framelet.Services;

/// <summary>Canary 46 records a nonempty custom assistant ID when a root turn starts. A
/// one-image override must never replace the conversation preference, even transiently.</summary>
internal static class OneTimeAssistant
{
    public static CustomAssistant Create(CustomAssistant source)
    {
        try { return Snapshot(source); }
        catch (Exception error) when (error is not (OperationCanceledException or OutOfMemoryException))
        {
            // Neither the original (which would persist its ID) nor another model is a safe fallback.
            // Configuration errors can contain private request details. Keep them out of the UI and logs.
            throw new UserNotice(Of("无法读取本次助手设置，请重新选择或放入草稿。",
                "Could not prepare this assistant. Choose again or create a draft."));
        }
    }

    private static CustomAssistant Snapshot(CustomAssistant source)
    {
        var config = source.Configuration;
        lock (config)
        {
            // Only host types survive handoff. Keep the selected prompt, tools, transport and
            // reasoning options. No settings document, request headers or secrets are serialized.
            var copy = new CustomAssistant
            {
                Id = Guid.Empty,
                Name = source.Name,
                Description = source.Description,
                Icon = source.Icon,
                Configuration = AssistantSnapshotMapper.Copy(config),
                RequestTimeoutSeconds = source.RequestTimeoutSeconds,
                RequestMaxRetries = source.RequestMaxRetries,
                SystemPromptId = source.SystemPromptId,
                IsToolCallEnabled = source.IsToolCallEnabled,
                ToolEnablementRulesets = source.ToolEnablementRulesets is { } rules ? new(rules) : null,
                VisualContextLengthLimit = source.VisualContextLengthLimit,
                ContextCompressionThreshold = source.ContextCompressionThreshold,
                MaxContextRounds = source.MaxContextRounds
            };
            if (config.SupportsCustomRequestHeaders)
            {
                foreach (var (name, value) in source.RequestHeaders.GetEffectiveHeaders())
                    copy.RequestHeaders.Add(new(name, value));
            }
            // Every protocol owns a different read-only options object. Use the same generated
            // settings descriptors the host uses to populate its writable properties in place.
            if (config.Schema == ModelProviderSchema.Ollama) return copy;
            if (source.EffectiveSchemaOptions is not { } original || copy.EffectiveSchemaOptions is not { } options ||
                original.GetType() != options.GetType()) throw new NotSupportedException();
            var wroteOptions = false;
            foreach (var property in new SettingsPatchBinder().GetDescriptor(original.GetType()).Properties)
            {
                if (!property.Flags.HasFlag(SettingsPropertyFlags.CanWrite)) continue;
                property.SetValue(options, property.GetValue(original));
                wroteOptions = true;
            }
            if (!wroteOptions) throw new NotSupportedException();
            return copy;
        }
    }
}
