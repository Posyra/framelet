using System.Text.Json.Serialization;
using CommunityToolkit.Mvvm.ComponentModel;
using Everywhere.Configuration;
using Everywhere.I18N;
using LocaleKey = Posyra.Framelet.I18N.LocaleKey;

namespace Posyra.Framelet.Services;

public enum CaptureMode
{
    [DynamicLocaleKey(LocaleKey.Framelet_CaptureMode_Freeze)] Freeze,
    [DynamicLocaleKey(LocaleKey.Framelet_CaptureMode_Native)] Native,
    [DynamicLocaleKey(LocaleKey.Framelet_CaptureMode_Window)] Window,
    [DynamicLocaleKey(LocaleKey.Framelet_CaptureMode_Element)] Element,
    [DynamicLocaleKey(LocaleKey.Framelet_CaptureMode_Screen)] Screen,
}

public enum Backdrop
{
    [DynamicLocaleKey(LocaleKey.Framelet_Backdrop_Lagoon)] Lagoon,
    [DynamicLocaleKey(LocaleKey.Framelet_Backdrop_Iris)] Iris,
    [DynamicLocaleKey(LocaleKey.Framelet_Backdrop_Sunset)] Sunset,
    [DynamicLocaleKey(LocaleKey.Framelet_Backdrop_Midnight)] Midnight,
    [DynamicLocaleKey(LocaleKey.Framelet_Backdrop_Paper)] Paper,
    [DynamicLocaleKey(LocaleKey.Framelet_Backdrop_Transparent)] Transparent,
    [DynamicLocaleKey(LocaleKey.Framelet_Backdrop_Solid)] Solid,
    [DynamicLocaleKey(LocaleKey.Framelet_Backdrop_Mist)] Mist,
    [DynamicLocaleKey(LocaleKey.Framelet_Backdrop_Blossom)] Blossom,
}

public enum Completion
{
    [DynamicLocaleKey(LocaleKey.Framelet_Completion_Edit)] Edit,
    [DynamicLocaleKey(LocaleKey.Framelet_Completion_Copy)] Copy,
    [DynamicLocaleKey(LocaleKey.Framelet_Completion_Pin)] Pin,
    [DynamicLocaleKey(LocaleKey.Framelet_Completion_Save)] Save,
}

public enum ThemeChoice
{
    [DynamicLocaleKey(LocaleKey.Framelet_ThemeChoice_System)] System,
    [DynamicLocaleKey(LocaleKey.Framelet_ThemeChoice_Light)] Light,
    [DynamicLocaleKey(LocaleKey.Framelet_ThemeChoice_Dark)] Dark,
}

public enum PaletteChoice
{
    [DynamicLocaleKey(LocaleKey.Framelet_Palette_Mint)] Mint,
    [DynamicLocaleKey(LocaleKey.Framelet_Palette_Sky)] Sky,
    [DynamicLocaleKey(LocaleKey.Framelet_Palette_Iris)] Iris,
    [DynamicLocaleKey(LocaleKey.Framelet_Palette_Peach)] Peach,
    [DynamicLocaleKey(LocaleKey.Framelet_Palette_Everywhere)] Everywhere,
}

public enum MotionChoice
{
    [DynamicLocaleKey(LocaleKey.Framelet_Motion_System)] System,
    [DynamicLocaleKey(LocaleKey.Framelet_Motion_Full)] Full,
    [DynamicLocaleKey(LocaleKey.Framelet_Motion_Reduced)] Reduced,
    [DynamicLocaleKey(LocaleKey.Framelet_Motion_Off)] Off,
}

public enum ToolbarDock
{
    [DynamicLocaleKey(LocaleKey.Framelet_Dock_Auto)] Auto,
    [DynamicLocaleKey(LocaleKey.Framelet_Dock_Top)] Top,
    [DynamicLocaleKey(LocaleKey.Framelet_Dock_Bottom)] Bottom,
}

public enum FloatingPosition
{
    [DynamicLocaleKey(LocaleKey.Framelet_Position_Pointer)] Pointer,
    [DynamicLocaleKey(LocaleKey.Framelet_Position_Display)] Display,
    [DynamicLocaleKey(LocaleKey.Framelet_Position_Primary)] Primary,
}

public enum PinDoubleClick
{
    [DynamicLocaleKey(LocaleKey.Framelet_PinDoubleClick_Thumbnail)] Thumbnail,
    [DynamicLocaleKey(LocaleKey.Framelet_PinDoubleClick_Close)] Close,
    [DynamicLocaleKey(LocaleKey.Framelet_PinDoubleClick_Edit)] Edit,
    [DynamicLocaleKey(LocaleKey.Framelet_PinDoubleClick_Hide)] Hide,
}

public enum ChatPresentation
{
    [DynamicLocaleKey(LocaleKey.Framelet_Presentation_Rules)] Rules,
    [DynamicLocaleKey(LocaleKey.Framelet_Presentation_Bubble)] Bubble,
    [DynamicLocaleKey(LocaleKey.Framelet_Presentation_Capsule)] Capsule,
    [DynamicLocaleKey(LocaleKey.Framelet_Presentation_Full)] Full,
}

public enum ChatTarget
{
    [DynamicLocaleKey(LocaleKey.Framelet_ChatTarget_Temporary)] Temporary,
    [DynamicLocaleKey(LocaleKey.Framelet_ChatTarget_New)] New,
    [DynamicLocaleKey(LocaleKey.Framelet_ChatTarget_Current)] Current,
}

public enum Recipe
{
    [DynamicLocaleKey(LocaleKey.Framelet_Recipe_Explain)] Explain,
    [DynamicLocaleKey(LocaleKey.Framelet_Recipe_Ocr)] Ocr,
    [DynamicLocaleKey(LocaleKey.Framelet_Recipe_Translate)] Translate,
    [DynamicLocaleKey(LocaleKey.Framelet_Recipe_Table)] Table,
    [DynamicLocaleKey(LocaleKey.Framelet_Recipe_Solve)] Solve,
    [DynamicLocaleKey(LocaleKey.Framelet_Recipe_Summarize)] Summarize,
    [DynamicLocaleKey(LocaleKey.Framelet_Recipe_Custom)] Custom,
}

public enum SaveFormat
{
    [DynamicLocaleKey(LocaleKey.Framelet_SaveFormat_Png)] Png,
    [DynamicLocaleKey(LocaleKey.Framelet_SaveFormat_Jpeg)] Jpeg,
    [DynamicLocaleKey(LocaleKey.Framelet_SaveFormat_Webp)] Webp,
}

public enum CopyColor
{
    [DynamicLocaleKey(LocaleKey.Framelet_CopyColor_Hex)] Hex,
    [DynamicLocaleKey(LocaleKey.Framelet_CopyColor_Rgb)] Rgb,
}

/// <summary>Live settings are patched in place by the host. Bounds also apply to hand-edited JSON.</summary>
[GeneratedSettingsItems(IncludeInheritedMembers = false)]
public sealed partial class FrameletSettings : ObservableObject
{
    [DynamicLocaleKey(LocaleKey.Framelet_IsHotkeysEnabled, LocaleKey.Framelet_IsHotkeysEnabled_Help)]
    [SettingsItem(Group = LocaleKey.Framelet_Group_Keys)]
    public bool IsHotkeysEnabled { get; set => SetProperty(ref field, value); } = true;

    [DynamicLocaleKey(LocaleKey.Framelet_CaptureKey)]
    [SettingsStringItem(Group = LocaleKey.Framelet_Group_Keys)]
    public string CaptureKey { get; set => SetProperty(ref field, value ?? string.Empty); } = "F1";

    [DynamicLocaleKey(LocaleKey.Framelet_AskKey)]
    [SettingsStringItem(Group = LocaleKey.Framelet_Group_Keys)]
    public string AskKey { get; set => SetProperty(ref field, value ?? string.Empty); } = "F2";

    [DynamicLocaleKey(LocaleKey.Framelet_PinKey)]
    [SettingsStringItem(Group = LocaleKey.Framelet_Group_Keys)]
    public string PinKey { get; set => SetProperty(ref field, value ?? string.Empty); } = "F3";

    [DynamicLocaleKey(LocaleKey.Framelet_ToggleKey)]
    [SettingsStringItem(Group = LocaleKey.Framelet_Group_Keys)]
    public string ToggleKey { get; set => SetProperty(ref field, value ?? string.Empty); } = "";

    [DynamicLocaleKey(LocaleKey.Framelet_RepeatKey)]
    [SettingsStringItem(Group = LocaleKey.Framelet_Group_Keys)]
    public string RepeatKey { get; set => SetProperty(ref field, value ?? string.Empty); } = "";

    [DynamicLocaleKey(LocaleKey.Framelet_ScrollKey)]
    [SettingsStringItem(Group = LocaleKey.Framelet_Group_Keys)]
    public string ScrollKey { get; set => SetProperty(ref field, value ?? string.Empty); } = "";

    [DynamicLocaleKey(LocaleKey.Framelet_PasteHistoryKey, LocaleKey.Framelet_PasteHistoryKey_Help)]
    [SettingsStringItem(Group = LocaleKey.Framelet_Group_Keys)]
    public string PasteHistoryKey { get; set => SetProperty(ref field, value ?? string.Empty); } = OperatingSystem.IsMacOS() ? "Meta+Shift+V" : "Ctrl+Shift+V";

    [DynamicLocaleKey(LocaleKey.Framelet_PinHistoryKey, LocaleKey.Framelet_PinHistoryKey_Help)]
    [SettingsStringItem(Group = LocaleKey.Framelet_Group_Keys)]
    public string PinHistoryKey { get; set => SetProperty(ref field, value ?? string.Empty); } = "Shift+F3";

    [DynamicLocaleKey(LocaleKey.Framelet_IsFallbackEnabled, LocaleKey.Framelet_IsFallbackEnabled_Help)]
    [SettingsItem(Group = LocaleKey.Framelet_Group_Keys)]
    public bool IsFallbackEnabled { get; set => SetProperty(ref field, value); } = true;

    [DynamicLocaleKey(LocaleKey.Framelet_Capture)]
    [SettingsItem(Group = LocaleKey.Framelet_Group_Grab)]
    public CaptureMode Capture { get; set => SetProperty(ref field, Enum.IsDefined(value) ? value : CaptureMode.Freeze); } = CaptureMode.Freeze;

    [DynamicLocaleKey(LocaleKey.Framelet_AfterCapture, LocaleKey.Framelet_AfterCapture_Help)]
    [SettingsItem(Group = LocaleKey.Framelet_Group_Grab)]
    public Completion AfterCapture { get; set => SetProperty(ref field, Enum.IsDefined(value) ? value : Completion.Edit); } = Completion.Edit;

    [DynamicLocaleKey(LocaleKey.Framelet_DelaySeconds)]
    [SettingsIntegerItem(Group = LocaleKey.Framelet_Group_Grab, Min = 0, Max = 30)]
    public int DelaySeconds { get; set => SetProperty(ref field, Math.Clamp(value, 0, 30)); } = 0;

    [DynamicLocaleKey(LocaleKey.Framelet_ShouldHidePins)]
    [SettingsItem(Group = LocaleKey.Framelet_Group_Grab)]
    public bool ShouldHidePins { get; set => SetProperty(ref field, value); } = true;

    [DynamicLocaleKey(LocaleKey.Framelet_ShouldHideChat)]
    [SettingsItem(Group = LocaleKey.Framelet_Group_Grab)]
    public bool ShouldHideChat { get; set => SetProperty(ref field, value); } = false;

    [DynamicLocaleKey(LocaleKey.Framelet_ShouldHideMain)]
    [SettingsItem(Group = LocaleKey.Framelet_Group_Grab)]
    public bool ShouldHideMain { get; set => SetProperty(ref field, value); } = true;

    [DynamicLocaleKey(LocaleKey.Framelet_ShadeOtherDisplays, LocaleKey.Framelet_ShadeOtherDisplays_Help)]
    [SettingsItem(Group = LocaleKey.Framelet_Group_Grab)]
    public bool ShadeOtherDisplays { get; set => SetProperty(ref field, value); } = true;

    [DynamicLocaleKey(LocaleKey.Framelet_DimPercent)]
    [SettingsIntegerItem(Group = LocaleKey.Framelet_Group_Grab, Min = 0, Max = 90)]
    public int DimPercent { get; set => SetProperty(ref field, Math.Clamp(value, 0, 90)); } = 48;

    [DynamicLocaleKey(LocaleKey.Framelet_HasLens)]
    [SettingsItem(Group = LocaleKey.Framelet_Group_Grab)]
    public bool HasLens { get; set => SetProperty(ref field, value); } = true;

    [DynamicLocaleKey(LocaleKey.Framelet_HasThirds, LocaleKey.Framelet_HasThirds_Help)]
    [SettingsItem(Group = LocaleKey.Framelet_Group_Grab)]
    public bool HasThirds { get; set => SetProperty(ref field, value); }

    [DynamicLocaleKey(LocaleKey.Framelet_LensZoom)]
    [SettingsIntegerItem(Group = LocaleKey.Framelet_Group_Grab, Min = 5, Max = 18)]
    public int LensZoom { get; set => SetProperty(ref field, Math.Clamp(value, 5, 18)); } = 10;

    [DynamicLocaleKey(LocaleKey.Framelet_HasCrosshair)]
    [SettingsItem(Group = LocaleKey.Framelet_Group_Grab)]
    public bool HasCrosshair { get; set => SetProperty(ref field, value); } = true;

    [DynamicLocaleKey(LocaleKey.Framelet_ColorFormat)]
    [SettingsItem(Group = LocaleKey.Framelet_Group_Grab)]
    public CopyColor ColorFormat { get; set => SetProperty(ref field, Enum.IsDefined(value) ? value : CopyColor.Hex); } = CopyColor.Hex;

    [DynamicLocaleKey(LocaleKey.Framelet_FillScrollSides, LocaleKey.Framelet_FillScrollSides_Help)]
    [SettingsItem(Group = LocaleKey.Framelet_Group_Grab)]
    public bool FillScrollSides { get; set => SetProperty(ref field, value); } = true;

    [DynamicLocaleKey(LocaleKey.Framelet_ShowScrollPreview, LocaleKey.Framelet_ShowScrollPreview_Help)]
    [SettingsItem(Group = LocaleKey.Framelet_Group_Grab)]
    public bool ShowScrollPreview { get; set => SetProperty(ref field, value); } = true;

    [DynamicLocaleKey(LocaleKey.Framelet_AdaptiveScroll, LocaleKey.Framelet_AdaptiveScroll_Help)]
    [SettingsItem(Group = LocaleKey.Framelet_Group_Grab)]
    public bool AdaptiveScroll { get; set => SetProperty(ref field, value); } = true;

    [DynamicLocaleKey(LocaleKey.Framelet_ScrollInterval)]
    [SettingsIntegerItem(Group = LocaleKey.Framelet_Group_Grab, Min = 160, Max = 2500)]
    public int ScrollInterval { get; set => SetProperty(ref field, Math.Clamp(value, 160, 2500)); } = 360;

    [DynamicLocaleKey(LocaleKey.Framelet_Theme)]
    [SettingsItem(Group = LocaleKey.Framelet_Group_Appearance)]
    public ThemeChoice Theme { get; set => SetProperty(ref field, Enum.IsDefined(value) ? value : ThemeChoice.System); } = ThemeChoice.System;

    [DynamicLocaleKey(LocaleKey.Framelet_Palette)]
    [SettingsItem(Group = LocaleKey.Framelet_Group_Appearance)]
    public PaletteChoice Palette { get; set => SetProperty(ref field, Enum.IsDefined(value) ? value : PaletteChoice.Everywhere); } = PaletteChoice.Everywhere;

    [DynamicLocaleKey(LocaleKey.Framelet_Motion, LocaleKey.Framelet_Motion_Help)]
    [SettingsItem(Group = LocaleKey.Framelet_Group_Appearance)]
    public MotionChoice Motion { get; set => SetProperty(ref field, Enum.IsDefined(value) ? value : MotionChoice.System); }

    [DynamicLocaleKey(LocaleKey.Framelet_Dock, LocaleKey.Framelet_Dock_Help)]
    [SettingsItem(Group = LocaleKey.Framelet_Group_Appearance)]
    public ToolbarDock Dock { get; set => SetProperty(ref field, Enum.IsDefined(value) ? value : ToolbarDock.Auto); }

    [DynamicLocaleKey(LocaleKey.Framelet_PenColor)]
    [SettingsStringItem(Group = LocaleKey.Framelet_Group_Ink)]
    public string PenColor { get; set => SetProperty(ref field, value ?? string.Empty); } = "#F45441";

    [DynamicLocaleKey(LocaleKey.Framelet_StrokeWidth)]
    [SettingsIntegerItem(Group = LocaleKey.Framelet_Group_Ink, Min = 1, Max = 30)]
    public int StrokeWidth { get; set => SetProperty(ref field, Math.Clamp(value, 1, 30)); } = 4;

    [DynamicLocaleKey(LocaleKey.Framelet_TextSize)]
    [SettingsIntegerItem(Group = LocaleKey.Framelet_Group_Ink, Min = 10, Max = 120)]
    public int TextSize { get; set => SetProperty(ref field, Math.Clamp(value, 10, 120)); } = 26;

    [DynamicLocaleKey(LocaleKey.Framelet_HasTextOutline)]
    [SettingsItem(Group = LocaleKey.Framelet_Group_Ink)]
    public bool HasTextOutline { get; set => SetProperty(ref field, value); } = true;

    [DynamicLocaleKey(LocaleKey.Framelet_FirstStep)]
    [SettingsIntegerItem(Group = LocaleKey.Framelet_Group_Ink, Min = 1, Max = 999)]
    public int FirstStep { get; set => SetProperty(ref field, Math.Clamp(value, 1, 999)); } = 1;

    [DynamicLocaleKey(LocaleKey.Framelet_BlockSize, LocaleKey.Framelet_BlockSize_Help)]
    [SettingsIntegerItem(Group = LocaleKey.Framelet_Group_Ink, Min = 4, Max = 80)]
    public int BlockSize { get; set => SetProperty(ref field, Math.Clamp(value, 4, 80)); } = 16;

    [DynamicLocaleKey(LocaleKey.Framelet_UndoLimit)]
    [SettingsIntegerItem(Group = LocaleKey.Framelet_Group_Ink, Min = 4, Max = 250)]
    public int UndoLimit { get; set => SetProperty(ref field, Math.Clamp(value, 4, 250)); } = 70;

    [DynamicLocaleKey(LocaleKey.Framelet_ShouldRememberInk)]
    [SettingsItem(Group = LocaleKey.Framelet_Group_Ink)]
    public bool ShouldRememberInk { get; set => SetProperty(ref field, value); } = true;

    [DynamicLocaleKey(LocaleKey.Framelet_IsDoubleClickCopy)]
    [SettingsItem(Group = LocaleKey.Framelet_Group_Ink)]
    public bool IsDoubleClickCopy { get; set => SetProperty(ref field, value); } = true;

    [DynamicLocaleKey(LocaleKey.Framelet_HasHints)]
    [SettingsItem(Group = LocaleKey.Framelet_Group_Ink)]
    public bool HasHints { get; set => SetProperty(ref field, value); } = true;

    [DynamicLocaleKey(LocaleKey.Framelet_HasRoundedCorners, LocaleKey.Framelet_HasRoundedCorners_Help)]
    [SettingsItem(Group = LocaleKey.Framelet_Group_Frame)]
    public bool HasRoundedCorners { get; set => SetProperty(ref field, value); } = true;

    [DynamicLocaleKey(LocaleKey.Framelet_CaptureRadius)]
    [SettingsIntegerItem(Group = LocaleKey.Framelet_Group_Frame, Min = 0, Max = 160, IsEnabledBindingPath = nameof(HasRoundedCorners))]
    public int CaptureRadius { get; set => SetProperty(ref field, Math.Clamp(value, 0, 160)); } = 32;

    [DynamicLocaleKey(LocaleKey.Framelet_HasCapturePadding, LocaleKey.Framelet_HasCapturePadding_Help)]
    [SettingsItem(Group = LocaleKey.Framelet_Group_Frame)]
    public bool HasCapturePadding
    {
        get;
        set
        {
            if (!value) HasCaptureShadow = false;
            SetProperty(ref field, value);
        }
    } = true;

    [DynamicLocaleKey(LocaleKey.Framelet_AutoCapturePadding, LocaleKey.Framelet_AutoCapturePadding_Help)]
    [SettingsItem(Group = LocaleKey.Framelet_Group_Frame, IsEnabledBindingPath = nameof(HasCapturePadding))]
    public bool AutoCapturePadding { get; set => SetProperty(ref field, value); } = true;

    [DynamicLocaleKey(LocaleKey.Framelet_CapturePadding)]
    [SettingsIntegerItem(Group = LocaleKey.Framelet_Group_Frame, Min = 1, Max = 240,
        IsVisibleBindingPath = $"{nameof(HasCapturePadding)} && !{nameof(AutoCapturePadding)}")]
    public int CapturePadding { get; set => SetProperty(ref field, Math.Clamp(value, 1, 240)); } = 32;

    [DynamicLocaleKey(LocaleKey.Framelet_HasCaptureShadow, LocaleKey.Framelet_HasCaptureShadow_Help)]
    [SettingsItem(Group = LocaleKey.Framelet_Group_Frame)]
    public bool HasCaptureShadow
    {
        get;
        set
        {
            if (value) HasCapturePadding = true;
            SetProperty(ref field, value);
        }
    } = true;

    [DynamicLocaleKey(LocaleKey.Framelet_CaptureShadow)]
    [SettingsIntegerItem(Group = LocaleKey.Framelet_Group_Frame, Min = 1, Max = 100, IsVisibleBindingPath = nameof(HasCaptureShadow))]
    public int CaptureShadow { get; set => SetProperty(ref field, Math.Clamp(value, 1, 100)); } = 32;

    [DynamicLocaleKey(LocaleKey.Framelet_HasFrame, LocaleKey.Framelet_HasFrame_Help)]
    [SettingsItem(Group = LocaleKey.Framelet_Group_Frame)]
    public bool HasFrame { get; set => SetProperty(ref field, value); } = false;

    [DynamicLocaleKey(LocaleKey.Framelet_Backdrop)]
    [SettingsItem(Group = LocaleKey.Framelet_Group_Frame)]
    public Backdrop Backdrop { get; set => SetProperty(ref field, Enum.IsDefined(value) ? value : Backdrop.Lagoon); } = Backdrop.Lagoon;

    [DynamicLocaleKey(LocaleKey.Framelet_AutoFramePadding)]
    [SettingsItem(Group = LocaleKey.Framelet_Group_Frame)]
    public bool AutoFramePadding
    {
        get;
        set
        {
            if (!value && FramePadding == 0) FrameShadow = 0;
            SetProperty(ref field, value);
        }
    }

    [DynamicLocaleKey(LocaleKey.Framelet_FramePadding)]
    [SettingsIntegerItem(Group = LocaleKey.Framelet_Group_Frame, Min = 0, Max = 240, IsVisibleBindingPath = "!" + nameof(AutoFramePadding))]
    public int FramePadding
    {
        get;
        set
        {
            if (value <= 0 && !AutoFramePadding) FrameShadow = 0;
            SetProperty(ref field, Math.Clamp(value, 0, 240));
        }
    } = 72;

    [DynamicLocaleKey(LocaleKey.Framelet_FrameRadius)]
    [SettingsIntegerItem(Group = LocaleKey.Framelet_Group_Frame, Min = 0, Max = 160)]
    public int FrameRadius { get; set => SetProperty(ref field, Math.Clamp(value, 0, 160)); } = 24;

    [DynamicLocaleKey(LocaleKey.Framelet_FrameShadow)]
    [SettingsIntegerItem(Group = LocaleKey.Framelet_Group_Frame, Min = 0, Max = 100)]
    public int FrameShadow
    {
        get;
        set
        {
            if (value > 0 && FramePadding == 0 && !AutoFramePadding) AutoFramePadding = true;
            SetProperty(ref field, Math.Clamp(value, 0, 100));
        }
    } = 48;

    [DynamicLocaleKey(LocaleKey.Framelet_FrameColor)]
    [SettingsStringItem(Group = LocaleKey.Framelet_Group_Frame)]
    public string FrameColor { get; set => SetProperty(ref field, value ?? string.Empty); } = "#D9E9EE";

    [DynamicLocaleKey(LocaleKey.Framelet_IsTopmost)]
    [SettingsItem(Group = LocaleKey.Framelet_Group_Pins)]
    public bool IsTopmost { get; set => SetProperty(ref field, value); } = true;

    [DynamicLocaleKey(LocaleKey.Framelet_PinOpacity)]
    [SettingsIntegerItem(Group = LocaleKey.Framelet_Group_Pins, Min = 15, Max = 100)]
    public int PinOpacity { get; set => SetProperty(ref field, Math.Clamp(value, 15, 100)); } = 100;

    [DynamicLocaleKey(LocaleKey.Framelet_IsPinOnSelection, LocaleKey.Framelet_IsPinOnSelection_Help)]
    [SettingsItem(Group = LocaleKey.Framelet_Group_Pins)]
    public bool IsPinOnSelection { get; set => SetProperty(ref field, value); } = true;

    [DynamicLocaleKey(LocaleKey.Framelet_PinPosition)]
    [SettingsItem(Group = LocaleKey.Framelet_Group_Pins)]
    public FloatingPosition PinPosition { get; set => SetProperty(ref field, Enum.IsDefined(value) ? value : FloatingPosition.Pointer); } = FloatingPosition.Pointer;

    [DynamicLocaleKey(LocaleKey.Framelet_PinZoom)]
    [SettingsIntegerItem(Group = LocaleKey.Framelet_Group_Pins, Min = 10, Max = 300)]
    public int PinZoom { get; set => SetProperty(ref field, Math.Clamp(value, 10, 300)); } = 100;

    [DynamicLocaleKey(LocaleKey.Framelet_ZoomStep)]
    [SettingsIntegerItem(Group = LocaleKey.Framelet_Group_Pins, Min = 2, Max = 50)]
    public int ZoomStep { get; set => SetProperty(ref field, Math.Clamp(value, 2, 50)); } = 12;

    [DynamicLocaleKey(LocaleKey.Framelet_PinLimit)]
    [SettingsIntegerItem(Group = LocaleKey.Framelet_Group_Pins, Min = 1, Max = 40)]
    public int PinLimit { get; set => SetProperty(ref field, Math.Clamp(value, 1, 40)); } = 12;

    [DynamicLocaleKey(LocaleKey.Framelet_PinRadius)]
    [SettingsIntegerItem(Group = LocaleKey.Framelet_Group_Pins, Min = 0, Max = 36)]
    public int PinRadius { get; set => SetProperty(ref field, Math.Clamp(value, 0, 36)); } = 9;

    [DynamicLocaleKey(LocaleKey.Framelet_PinAction)]
    [SettingsItem(Group = LocaleKey.Framelet_Group_Pins)]
    public PinDoubleClick PinAction { get; set => SetProperty(ref field, Enum.IsDefined(value) ? value : PinDoubleClick.Thumbnail); } = PinDoubleClick.Thumbnail;

    [DynamicLocaleKey(LocaleKey.Framelet_HasPinBorder)]
    [SettingsItem(Group = LocaleKey.Framelet_Group_Pins)]
    public bool HasPinBorder { get; set => SetProperty(ref field, value); } = true;

    [DynamicLocaleKey(LocaleKey.Framelet_ShouldCopyPinned)]
    [SettingsItem(Group = LocaleKey.Framelet_Group_Pins)]
    public bool ShouldCopyPinned { get; set => SetProperty(ref field, value); } = false;

    [DynamicLocaleKey(LocaleKey.Framelet_CanPinText)]
    [SettingsItem(Group = LocaleKey.Framelet_Group_Pins)]
    public bool CanPinText { get; set => SetProperty(ref field, value); } = true;

    [DynamicLocaleKey(LocaleKey.Framelet_NoteSize)]
    [SettingsIntegerItem(Group = LocaleKey.Framelet_Group_Pins, Min = 12, Max = 56)]
    public int NoteSize { get; set => SetProperty(ref field, Math.Clamp(value, 12, 56)); } = 22;

    [DynamicLocaleKey(LocaleKey.Framelet_IsClipboardEnabled, LocaleKey.Framelet_IsClipboardEnabled_Help)]
    [SettingsItem(Group = LocaleKey.Framelet_Group_Clipboard)]
    public bool IsClipboardEnabled { get; set => SetProperty(ref field, value); } = true;

    [DynamicLocaleKey(LocaleKey.Framelet_CanRememberImages)]
    [SettingsItem(Group = LocaleKey.Framelet_Group_Clipboard)]
    public bool CanRememberImages { get; set => SetProperty(ref field, value); } = true;

    [DynamicLocaleKey(LocaleKey.Framelet_CanRememberText)]
    [SettingsItem(Group = LocaleKey.Framelet_Group_Clipboard)]
    public bool CanRememberText { get; set => SetProperty(ref field, value); } = true;

    [DynamicLocaleKey(LocaleKey.Framelet_ClipboardCount)]
    [SettingsIntegerItem(Group = LocaleKey.Framelet_Group_Clipboard, Min = 1, Max = 250)]
    public int ClipboardCount { get; set => SetProperty(ref field, Math.Clamp(value, 1, 250)); } = 50;

    internal const int MaxClipboardMB = 180;

    [DynamicLocaleKey(LocaleKey.Framelet_ClipboardMB)]
    [SettingsIntegerItem(Group = LocaleKey.Framelet_Group_Clipboard, Min = 4, Max = MaxClipboardMB)]
    public int ClipboardMB { get; set => SetProperty(ref field, Math.Clamp(value, 4, MaxClipboardMB)); } = 48;

    [DynamicLocaleKey(LocaleKey.Framelet_ClipboardMinutes, LocaleKey.Framelet_ClipboardMinutes_Help)]
    [SettingsIntegerItem(Group = LocaleKey.Framelet_Group_Clipboard, Min = 0, Max = 1440)]
    public int ClipboardMinutes { get; set => SetProperty(ref field, Math.Clamp(value, 0, 1440)); } = 240;

    [DynamicLocaleKey(LocaleKey.Framelet_IsPrivateFilterEnabled, LocaleKey.Framelet_IsPrivateFilterEnabled_Help)]
    [SettingsItem(Group = LocaleKey.Framelet_Group_Clipboard)]
    public bool IsPrivateFilterEnabled { get; set => SetProperty(ref field, value); } = true;

    [DynamicLocaleKey(LocaleKey.Framelet_ShouldPaste, LocaleKey.Framelet_ShouldPaste_Help)]
    [SettingsItem(Group = LocaleKey.Framelet_Group_Clipboard)]
    public bool ShouldPaste { get; set => SetProperty(ref field, value); } = true;

    [DynamicLocaleKey(LocaleKey.Framelet_ClipboardPosition)]
    [SettingsItem(Group = LocaleKey.Framelet_Group_Clipboard)]
    public FloatingPosition ClipboardPosition { get; set => SetProperty(ref field, Enum.IsDefined(value) ? value : FloatingPosition.Pointer); } = FloatingPosition.Pointer;

    [DynamicLocaleKey(LocaleKey.Framelet_IsLightweightClipboard, LocaleKey.Framelet_IsLightweightClipboard_Help)]
    [SettingsItem(Group = LocaleKey.Framelet_Group_Clipboard)]
    public bool IsLightweightClipboard { get; set => SetProperty(ref field, value); } = true;

    [DynamicLocaleKey(LocaleKey.Framelet_ClipboardPopupWidth)]
    [SettingsIntegerItem(Group = LocaleKey.Framelet_Group_Clipboard, Min = 320, Max = 680)]
    public int ClipboardPopupWidth { get; set => SetProperty(ref field, Math.Clamp(value, 320, 680)); } = 376;

    [DynamicLocaleKey(LocaleKey.Framelet_ClipboardPopupRows)]
    [SettingsIntegerItem(Group = LocaleKey.Framelet_Group_Clipboard, Min = 4, Max = 14)]
    public int ClipboardPopupRows { get; set => SetProperty(ref field, Math.Clamp(value, 4, 14)); } = 7;

    [DynamicLocaleKey(LocaleKey.Framelet_ShouldDismissClipboard, LocaleKey.Framelet_ShouldDismissClipboard_Help)]
    [SettingsItem(Group = LocaleKey.Framelet_Group_Clipboard)]
    public bool ShouldDismissClipboard { get; set => SetProperty(ref field, value); } = true;

    [DynamicLocaleKey(LocaleKey.Framelet_IsCompactClipboard)]
    [SettingsItem(Group = LocaleKey.Framelet_Group_Clipboard)]
    public bool IsCompactClipboard { get; set => SetProperty(ref field, value); } = false;

    [DynamicLocaleKey(LocaleKey.Framelet_Presentation, LocaleKey.Framelet_Presentation_Help)]
    [SettingsItem(Group = LocaleKey.Framelet_Group_Ask)]
    public ChatPresentation Presentation { get; set => SetProperty(ref field, Enum.IsDefined(value) ? value : ChatPresentation.Rules); }

    [DynamicLocaleKey(LocaleKey.Framelet_ShowChatTools, LocaleKey.Framelet_ShowChatTools_Help)]
    [SettingsItem(Group = LocaleKey.Framelet_Group_Ask)]
    public bool ShowChatTools { get; set => SetProperty(ref field, value); } = true;

    [DynamicLocaleKey(LocaleKey.Framelet_AllowChatletActions, LocaleKey.Framelet_AllowChatletActions_Help)]
    [SettingsItem(Group = LocaleKey.Framelet_Group_Ask)]
    public bool AllowChatletActions { get; set => SetProperty(ref field, value); } = true;

    [DynamicLocaleKey(LocaleKey.Framelet_AllowCompanionPins, LocaleKey.Framelet_AllowCompanionPins_Help)]
    [SettingsItem(Group = LocaleKey.Framelet_Group_Ask)]
    public bool AllowCompanionPins { get; set => SetProperty(ref field, value); } = true;

    [DynamicLocaleKey(LocaleKey.Framelet_ShouldHideChatlet, LocaleKey.Framelet_ShouldHideChatlet_Help)]
    [SettingsItem(Group = LocaleKey.Framelet_Group_Ask)]
    public bool ShouldHideChatlet { get; set => SetProperty(ref field, value); }

    [DynamicLocaleKey(LocaleKey.Framelet_Chat, LocaleKey.Framelet_Chat_Help)]
    [SettingsItem(Group = LocaleKey.Framelet_Group_Ask)]
    public ChatTarget Chat { get; set => SetProperty(ref field, Enum.IsDefined(value) ? value : ChatTarget.Temporary); } = ChatTarget.Temporary;

    [DynamicLocaleKey(LocaleKey.Framelet_DefaultRecipe)]
    [SettingsItem(Group = LocaleKey.Framelet_Group_Ask)]
    public Recipe DefaultRecipe { get; set => SetProperty(ref field, Enum.IsDefined(value) ? value : Recipe.Custom); } = Recipe.Custom;

    [DynamicLocaleKey(LocaleKey.Framelet_Language, LocaleKey.Framelet_Language_Help)]
    [SettingsStringItem(Group = LocaleKey.Framelet_Group_Ask)]
    public string Language { get; set => SetProperty(ref field, value ?? string.Empty); } = "";

    [DynamicLocaleKey(LocaleKey.Framelet_CustomQuestion, LocaleKey.Framelet_CustomQuestion_Help)]
    [SettingsStringItem(Group = LocaleKey.Framelet_Group_Ask, IsMultiline = true, Height = 88)]
    public string CustomQuestion { get; set => SetProperty(ref field, value ?? string.Empty); } = "";

    [DynamicLocaleKey(LocaleKey.Framelet_Instruction)]
    [SettingsStringItem(Group = LocaleKey.Framelet_Group_Ask, IsMultiline = true, Height = 88)]
    public string Instruction { get; set => SetProperty(ref field, value ?? string.Empty); } = "";

    [DynamicLocaleKey(LocaleKey.Framelet_CanSend, LocaleKey.Framelet_CanSend_Help)]
    [SettingsItem(Group = LocaleKey.Framelet_Group_Ask)]
    public bool CanSend { get; set => SetProperty(ref field, value); } = true;

    [DynamicLocaleKey(LocaleKey.Framelet_RecentChatImages, LocaleKey.Framelet_RecentChatImages_Help)]
    [SettingsIntegerItem(Group = LocaleKey.Framelet_Group_Ask, Min = 0, Max = 4)]
    public int RecentChatImages { get; set => SetProperty(ref field, Math.Clamp(value, 0, 4)); } = 2;

    [DynamicLocaleKey(LocaleKey.Framelet_AiMaxSide, LocaleKey.Framelet_AiMaxSide_Help)]
    [SettingsIntegerItem(Group = LocaleKey.Framelet_Group_Ask, Min = 512, Max = 4096)]
    public int AiMaxSide { get; set => SetProperty(ref field, Math.Clamp(value, 512, 4096)); } = 1920;

    [DynamicLocaleKey(LocaleKey.Framelet_Format)]
    [SettingsItem(Group = LocaleKey.Framelet_Group_Files)]
    public SaveFormat Format { get; set => SetProperty(ref field, Enum.IsDefined(value) ? value : SaveFormat.Png); } = SaveFormat.Png;

    [DynamicLocaleKey(LocaleKey.Framelet_Quality)]
    [SettingsIntegerItem(Group = LocaleKey.Framelet_Group_Files, Min = 40, Max = 100)]
    public int Quality { get; set => SetProperty(ref field, Math.Clamp(value, 40, 100)); } = 94;

    [DynamicLocaleKey(LocaleKey.Framelet_SaveDirectory, LocaleKey.Framelet_SaveDirectory_Help)]
    [SettingsStringItem(Group = LocaleKey.Framelet_Group_Files)]
    public string SaveDirectory { get; set => SetProperty(ref field, value ?? string.Empty); } = "";

    [DynamicLocaleKey(LocaleKey.Framelet_FilePattern, LocaleKey.Framelet_FilePattern_Help)]
    [SettingsStringItem(Group = LocaleKey.Framelet_Group_Files)]
    public string FilePattern { get; set => SetProperty(ref field, value ?? string.Empty); } = "Framelet-{date}-{time}";

    [DynamicLocaleKey(LocaleKey.Framelet_ShouldRevealSave)]
    [SettingsItem(Group = LocaleKey.Framelet_Group_Files)]
    public bool ShouldRevealSave { get; set => SetProperty(ref field, value); } = false;

    [DynamicLocaleKey(LocaleKey.Framelet_HistoryLimit, LocaleKey.Framelet_HistoryLimit_Help)]
    [SettingsIntegerItem(Group = LocaleKey.Framelet_Group_Files, Min = 0, Max = 100)]
    public int HistoryLimit { get; set => SetProperty(ref field, Math.Clamp(value, 0, 100)); } = 16;

    [DynamicLocaleKey(LocaleKey.Framelet_CanPersistHistory, LocaleKey.Framelet_CanPersistHistory_Help)]
    [SettingsItem(Group = LocaleKey.Framelet_Group_Files)]
    public bool CanPersistHistory { get; set => SetProperty(ref field, value); } = false;

    [DynamicLocaleKey(LocaleKey.Framelet_HistoryDays)]
    [SettingsIntegerItem(Group = LocaleKey.Framelet_Group_Files, Min = 1, Max = 90)]
    public int HistoryDays { get; set => SetProperty(ref field, Math.Clamp(value, 1, 90)); } = 7;

    [DynamicLocaleKey(LocaleKey.Framelet_HistoryMegabytes)]
    [SettingsIntegerItem(Group = LocaleKey.Framelet_Group_Files, Min = 8, Max = 300)]
    public int HistoryMegabytes { get; set => SetProperty(ref field, Math.Clamp(value, 8, 300)); } = 80;

    [DynamicLocaleKey(LocaleKey.Framelet_HasNotifications)]
    [SettingsItem(Group = LocaleKey.Framelet_Group_Files)]
    public bool HasNotifications { get; set => SetProperty(ref field, value); } = true;
}

[JsonSerializable(typeof(FrameletSettings))]
[JsonSerializable(typeof(CaptureMode))]
[JsonSerializable(typeof(Completion))]
[JsonSerializable(typeof(ThemeChoice))]
[JsonSerializable(typeof(PaletteChoice))]
[JsonSerializable(typeof(MotionChoice))]
[JsonSerializable(typeof(ToolbarDock))]
[JsonSerializable(typeof(PinDoubleClick))]
[JsonSerializable(typeof(ChatTarget))]
[JsonSerializable(typeof(ChatPresentation))]
[JsonSerializable(typeof(Recipe))]
[JsonSerializable(typeof(SaveFormat))]
[JsonSerializable(typeof(CopyColor))]
[JsonSerializable(typeof(string))]
[JsonSerializable(typeof(bool))]
[JsonSerializable(typeof(int))]
public sealed partial class FrameletSettingsJsonSerializerContext : JsonSerializerContext;

[GeneratedSettingsDescriptor(typeof(FrameletSettings))]
internal sealed partial class FrameletSettingsDescriptors;
