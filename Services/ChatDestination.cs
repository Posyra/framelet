using Everywhere.Chat;

namespace Posyra.Framelet.Services;

/// <summary>Navigation versions do not change when another branch is selected inside the same chat.</summary>
internal readonly record struct ChatDestination(ChatNavigationSnapshot Navigation, long BranchRevision)
{
    public RootChatContext Context => Navigation.Context;

    public static ChatDestination Capture(ChatNavigationSnapshot navigation) => new(navigation, navigation.Context.Data.BranchRevision);

    public bool IsCurrent(IChatContextManager chats, bool checkBranch = true) =>
        !Navigation.WasSwitching && Navigation == chats.CaptureNavigationSnapshot() &&
        (!checkBranch || Context.Data.BranchRevision == BranchRevision);
}
