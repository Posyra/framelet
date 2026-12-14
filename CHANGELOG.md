# 更新日志 / Changelog

## [1.1.0] - 2026-12-14

### 帧贴 1.1 · 全屏取景与轻量浮窗

- **全屏截图**　修复 macOS 冻结画面被压进工作区、左右留灰边、底部重复显示 Dock 的问题。菜单栏与台前调度区域一起覆盖。100% 对应桌面原有显示大小，放大、平移、取色和导出使用同一组原图坐标。
- **多显示器**　框选前点另一块屏幕即可切换。副屏默认只加遮罩，关闭此选项可保持其他屏幕正常显示。编辑途中拔掉显示器，保留选区与标注。
- **截图提问**　文字输入时降低截图窗口层级，为输入法候选框留出显示空间。组词按键不再触发提交、关闭或粘贴。预览可以放大检查，同一图片下各模板分别保留未提交的内容。
- **剪贴板历史**　默认打开七行小浮窗，点击外部即关闭。`Ctrl/⌘+E` 可临时展开详情。可配置宽度、行数、密度、默认布局与外部点击。截图开始前自动收起历史。`F3` 仍贴当前内容，`Shift+F3` 选择历史贴图，`Ctrl+Shift+V` 或 Mac 上的 `⌘⇧V` 选择粘贴。
- **外观与交互**　工作台新增三幅原创插画、四套配色和深浅主题。动效可跟随系统、减弱或关闭。工具条可拖动与复位，`F5` 切换三分线。新增晨雾和春樱背景。贴图菜单始终清晰，缩略图的菜单显示在外侧。

在 EveryWhere 的模组页直接导入新版 ZIP 即可升级。现有设置保留。按需授予录屏和辅助功能权限。每个选区限单块屏幕，Wayland 取决于桌面门户。剪贴板历史仅存内存，处理敏感信息前请暂停记录。

[观看 24 秒操作演示](https://github.com/Posyra/framelet/blob/v1.1.0/docs/examples/walkthrough.zh-Hans.mp4) · [中文指南与示例](https://github.com/Posyra/framelet/blob/v1.1.0/README.zh-Hans.md)

### Full-display capture and compact clipboard history

- The frozen editor now covers the native display, including the macOS menu bar and Dock. Switch monitors before drawing. Other displays are shaded by default and are captured only after selection.
- Typing in image questions and text labels yields the overlay level to input methods. Review a larger image and keep separate prompt edits while working on the same crop.
- Clipboard history opens as a seven-row popup and dismisses on outside clicks. Use `Ctrl/⌘+E` to expand it. Customize sizing, row density, layout and dismissal. Starting a capture closes the picker.
- Choose one of four palettes and adjust motion. Drag the toolbar, double-click its grip to reset, press `F5` for composition guides and try two new framing backgrounds. Picture opacity leaves the pin menu legible.

Import the ZIP over the previous version to retain your preferences. Each capture uses one display. Wayland depends on desktop portals and requires manual paste. Pause clipboard history before handling sensitive information.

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
