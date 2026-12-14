# 更新日志 / Changelog

## [1.0.0] - 2026-12-14

### 帧贴首次发布

- **F1 截图标注**　冻结指针所在屏幕，框选、放大取色、标记步骤或用实色遮盖隐私。支持窗口与控件选择、定时截图、重截、滚动拼接和手动拼图。按 `G` 预览背景、留白、圆角与阴影。
- **F2 带图提问**　预览后调用 EveryWhere 的图像理解接口。选区像素和本次问题一起交给图像助手，回答出现在所选聊天中。也可以只建立图文草稿。
- **F3 直接贴图**　将当前图片、文字或色值贴在桌面。可缩放、旋转、翻转、调节透明度、锁定、穿透并重新标注。
- **Shift+F3 选择历史贴图**　从剪贴板历史挑选旧内容。输入时用 `Ctrl+Shift+V` 或 Mac 的 `⌘⇧V` 选择历史粘贴。按 `F4` 预览，`Ctrl/⌘+S` 收藏。
- 侧栏工作台和 8 组 79 项原生设置支持中英文。模组概览内置双主题宣传图与离线界面预览。

### 使用前请留意

剪贴板记录默认开启，仅在内存中保留最多 50 条、48 MiB、4 小时。处理机密前请暂停。最近截图默认也只保存在内存。直接提问需要支持图像的助手。快捷键冲突可在模组设置里调整。Mac 可能需要 `Fn`、屏幕录制和辅助功能权限。Wayland 依赖桌面门户，无法确认原输入位置时需手动粘贴。

### Framelet’s first release

- Capture and annotate with **F1**, ask a vision assistant with **F2**, or pin the current clipboard with **F3**. Sample colors, redact sensitive areas, stitch scrolling captures, and press `G` to style a finished image.
- Use **Shift+F3** to choose an earlier item to pin. While typing, press **Ctrl+Shift+V** or **⌘⇧V** on Mac to search and paste from history. Preview with `F4` and favorite with `Ctrl/⌘+S`.
- Direct image analysis sends the marked crop and this question to your EveryWhere vision assistant. Drafts are also available. Customize shortcuts and behavior in the sidebar and native settings.
- Clipboard recording starts enabled with in-memory limits of 50 entries, 48 MiB and four hours. Pause before handling private content. Capture history is memory-only by default. Screen recording and Accessibility permissions may be needed. Wayland uses desktop portals where available and requires manual paste.
