# 更新日志 / Changelog

## [1.4.2] - 2026-12-17

### 截图后用键盘提问

- 在提问框按 `Tab` 顺序切换七个模板，`Shift+Tab` 反向切换。模板文字自动全选，直接输入即可替换。切回之前的模板可接着改这张截图的草稿。
- `Enter` 发送，`Shift+Enter` 换行，`F6` 在输入框、操作按钮和助手选择区之间移动。中文选词时不会切换模板或发送。仅草稿模式会把问题放入草稿。
- 滚动截图会核对重复表格和代码中的局部文字，优先在行间拼接，避开固定输入框和浮动按钮。末帧接不上时可回滚重试，或再按 `F1` 保留已拼部分。
- 图片直发改用 Everywhere 聊天流程，可流式查看回复和模型返回的可见思考。支持图片的助手默认可在当前会话追问时继续查看最近两张直发截图，数量可设为 0–4。旧版未记录的思考无法补回。
- **升级提示**　截图默认包含浮语气泡和胶囊。旧版隐藏选项会重置一次，分享截图前可重新启用。明暗和强调色默认跟随客户端，原有自动明暗搭配薄荷色的配置会迁移一次。

### Ask about a screenshot from the keyboard

- Press `Tab` or `Shift+Tab` in the question box to cycle through seven prompts. Type to replace the selected text. Returning to a prompt restores your edits for this image.
- Use `Enter` to submit, `Shift+Enter` for a new line and `F6` to move between sections. IME composition takes priority. Draft-only mode keeps the question in your draft.
- Scrolling capture checks distinctive text in repeated rows and joins between lines, avoiding fixed inputs and floating controls. If the last frame cannot be matched, scroll back to retry or press `F1` again to keep the verified part.
- Direct questions now use Everywhere’s chat flow for streaming and provider-visible reasoning. Vision assistants can revisit the last two direct captures in the current chat by default. Choose 0–4 in settings. Older, unrecorded reasoning cannot be recovered.
- **Upgrading**　Captures include Chatlet by default. The exclusion setting resets once. Re-enable it before sharing if needed. Theme and accent follow Everywhere. The old automatic theme with Mint migrates once.

## [1.4.1] - 2026-12-16

### 把长图接在行间

- 滚动截图核对重复表格和代码中的局部文字，优先在行间拼接，避开固定输入框与浮动按钮。预览使用整页坐标，减少字形断层。自适应采集更快跟上惯性滚动。末帧接不上时会暂停，可回滚重试，或再按 `F1` 保留已拼部分。
- 截图提问按 `Enter` 发送、`Shift+Enter` 换行，保留 `Ctrl/⌘+Enter`。输入法选词时不会发送。直接发送使用 Everywhere 的聊天流程，支持流式回答、可见思考、停止和用量记录。旧版未记录的思考无法补回。
- 使用当前会话时，宿主按所在分支选取历史。支持图片的助手可在追问时继续查看最近两张帧贴直发截图。可设为 0–4，设为 0 仅保留历史文件引用。禁用帧贴会移除截图处理。
- 默认截入浮语气泡和胶囊。升级会一次性关闭「截屏时暂时隐藏浮语气泡和胶囊」，共享前可重新开启。明暗和强调色默认跟随客户端，原有自动明暗搭配薄荷色的配置会迁移一次。

### Cleaner seams and image conversations

- Match distinctive text in repeated rows, prefer gaps between lines and avoid fixed inputs and floating controls. Previews sample at page coordinates. Momentum scrolling receives closer samples. If the final screen cannot be joined, scroll back and resume, or press `F1` again to keep the verified part.
- Press `Enter` to ask or `Shift+Enter` for a line break. IME composition and `Ctrl/⌘+Enter` are supported. Direct questions use Everywhere’s chat flow for streaming, provider-visible reasoning, cancellation and usage. Reasoning omitted by older versions cannot be recovered.
- Continue with the current branch and up to two recent direct screenshots by default. Choose 0–4 in Settings. Zero keeps only earlier file references. Disabling the mod removes its screenshot handling.
- Captures now include Chatlet by default. The old exclusion setting resets once and can be turned back on. Framelet follows the client theme and accent. The old automatic theme with Mint migrates once.

## [1.4.0] - 2026-12-16

### 从截图直接到气泡

- 配合[浮语 1.1](https://github.com/Posyra/chatlet)及以上版本，`F2` 截图提问和放入草稿可直接进入气泡。可按场景分别选择，或统一指定气泡、胶囊、完整聊天。没有浮语时仍打开完整聊天。
- 从气泡就能带图提问、截图标注、接成长图、编辑剪贴板或重用上一次选区。截屏时默认暂时隐藏浮语，取消后恢复。各入口可在设置中关闭。
- 回答下的图钉可把最终正文贴到桌面。[上下文洞察 1.3](https://github.com/Posyra/context-insight)及以上版本还能贴出用量快照。两种操作均不改动剪贴板，也不附带思考过程或工具明细。
- 搭配模组均为可选项。直接升级 ZIP 或使用项目首页的作者签名源即可保留原有快捷键和设置。

### From capture to bubble

- Chatlet 1.1 or later can receive screenshot questions and drafts directly. Follow separate scene rules or choose bubble, capsule or full chat for both. Without Chatlet, Framelet uses full chat.
- Start a question, annotation, scrolling capture, clipboard edit or repeat capture in the bubble. Capture hides Chatlet by default and restores it on cancellation. These controls are configurable.
- Pin a final answer or a usage snapshot from Context Insight 1.3 or later. Both actions leave the clipboard alone and omit reasoning and tool details.
- Both companions are optional. Import the new ZIP or use the signed author source on the project page to keep existing shortcuts and preferences.

## [1.3.0] - 2026-12-16

### 帧贴 1.3 · 看清整页，也看清每一段

- **滚动时操作栏保持可见。** 取帧时不再反复隐藏和显示控制栏。新接上的画面会在缩略图旁放大。点缩略图可平滑展开或收起，拖动尺寸或状态文字移动面板，双击复位。拖动期间暂停取帧，松手后恢复。
- **缩小后整张图居中显示。** 修复低倍率下遮罩越过图片、四周出现弧形灰边和闪烁的问题。整页视图会让开上下工具栏，只有裁剪时才显示选框。
- **长图不设固定边长和总像素上限。** 超大图分段合成、按需显示，并按行写入原尺寸 PNG。合成或导出时可以取消，保留当前进度或编辑内容。特别长的截图建议保存为 PNG，可在帧贴里重新打开。可用磁盘、内存、图片格式和接收应用仍会影响实际容量。
- **浏览细节更方便。** 按 `W` 适合宽度，使用滚轮、右侧滑块或 `Page Up` / `Page Down` 翻页。`Home` 和 `End` 直达首尾，`0` 看整页。缩放不会改变导出的像素尺寸。

[48 秒操作演示](https://github.com/Posyra/framelet/blob/v1.3.0/docs/examples/walkthrough.zh-Hans.mp4) · [4% 整页预览](https://github.com/Posyra/framelet/blob/v1.3.0/docs/examples/scroll-overview.zh-Hans.png) · [按宽度阅读](https://github.com/Posyra/framelet/blob/v1.3.0/docs/examples/scroll-reader.zh-Hans.png)

### 升级

适配 Everywhere `1.0.0-canary.20261215.41` 的模组详情页。兼容范围为 `>=1.0.0-canary.20261214.40` 且 `<2.0.0`。在模组页导入新版 ZIP，保留现有快捷键和偏好。

### Framelet 1.3 · From the full page to the finest detail

The scrolling toolbar stays visible during capture. Click the thumbnail to expand the preview, drag the status line to move it or double-click to reset. The editor centers the full page between its toolbars without the stray mask or border at low zoom. Press `W` to fit the width, use the wheel or the slider to read, and press `0` for the whole page.

Framelet no longer cuts off a page at a preset edge length or pixel count. Large captures use temporary storage, tiled viewing and full-size PNG streaming. Cancel assembly or export without losing your work. Actual capacity depends on storage, memory, file formats and receiving apps. Import the ZIP over your existing mod to keep your preferences. The gallery supports both the `.40` and `.41` Everywhere builds.

## [1.2.0] - 2026-12-15

### 帧贴 1.2 · 长截图实时预览，标注随时改

- **标注可以回头改。** 按 `V` 点选标注，拖动主体和控制点来移动、缩放。拖动直线或箭头的两端调整指向，`X` 反向，双击文字改内容。支持复制、删除、键盘微调、撤销与重做。
- **长截图边滚边看。** 按 `J` 开始，紧凑操作栏显示尺寸和实时缩略图。点缩略图切换大小，长页面还能看到刚接上的清晰局部。移除采集次数上限和计数显示，保留单张图片的像素与内存保护。按 `F1` 收尾，自动采集会检查最后一段。已有标注仍可编辑。
- **滚动续接更稳。** 支持向上或向下滚动，过滤动画图标和滚动条，匹配相似行里的细小差异。自动填充静止侧栏，避开固定栏与渐变遮挡。滚动太快时稍微回滚，恢复重叠后继续拼接。缺少共同内容时可手动补拍、撤回和微调接缝。
- **F2 从空白问题开始。** 新选区默认打开「自定义」，可以按名字或模型搜索并切换本次发送的助手。未发出的输入和所选助手随当前图片保留。草稿仍沿用聊天助手。
- **透明外边距和柔和阴影。** 新截图默认按尺寸留白，配合 32 像素圆角和可调阴影。关闭外边距会同时关闭阴影，开启阴影会恢复外边距。按 `G` 切换自动或固定宽度，选择「原图」可临时去除效果。PNG 和 WebP 保留透明度。贴图会尽量让主体与原选区重合。
- **浮窗与动效。** 修复在剪贴板历史内点击后快速移出导致误关的问题。外部点击仍默认收起。缩略图、旋转、缩放、提问、预览与工作台切换都能中途接续。支持减少或关闭动画。

### 升级与验证

安装前请先更新到 Everywhere `>=1.0.0-canary.20261214.40` 且 `<2.0.0`。直接导入同一模组 ID 的新版 ZIP。原有快捷键和使用偏好继续生效。旧版默认的「看图解释」会一次性迁移为空白自定义问题，仍可从预设中选回。附带全新中英指南、日夜插画和实际界面示例。构建流程校验 V2 仓库索引，在实际编译、打包的任务中签发 ZIP 构建溯源证明。

### English

Use `V` to edit annotations, including arrow endpoints. `F2` starts with a blank Custom question and a searchable assistant picker. Clipboard history now checks the original press location. Motion can be interrupted or reduced.

Press `J` to scroll up or down. Watch the live overview and a sharp detail of the newest section. The toolbar no longer shows or enforces a sample count. Per-image safety limits still apply. Framelet distinguishes similar rows, filters small animations, fills static rails and avoids fixed or frosted edges. Roll back to restore overlap or refine the seam manually. Press `F1` to finish.

New captures have automatic transparent margins, a soft shadow and adjustable 32 px corners. Press `G` to change margins or use Original. Shadows require margins. The pin keeps the subject aligned with the source where space allows.

Update Everywhere before importing this ZIP. Existing settings carry over. The former Explain default migrates once to Custom. This release includes a new bilingual gallery, V2 index checks and build-job provenance for the downloadable ZIP.

## [1.1.0] - 2026-12-14

### 帧贴 1.1 · 全屏取景与轻量浮窗

- **全屏截图**　修复 macOS 冻结画面被压进工作区、左右留灰边、底部重复显示 Dock 的问题。菜单栏与台前调度区域一起覆盖。100% 对应桌面原有显示大小，放大、平移、取色和导出使用同一组原图坐标。
- **多显示器**　框选前点另一块屏幕即可切换。副屏默认只加遮罩，关闭此选项可保持其他屏幕正常显示。编辑途中拔掉显示器，保留选区与标注。
- **截图提问**　文字输入时降低截图窗口层级，为输入法候选框留出显示空间。组词按键不再触发提交、关闭或粘贴。预览可以放大检查，同一图片下各模板分别保留未提交的内容。
- **剪贴板历史**　默认打开七行小浮窗，点击外部即关闭。`Ctrl/⌘+E` 可临时展开详情。可配置宽度、行数、密度、默认布局与外部点击。截图开始前自动收起历史。`F3` 仍贴当前内容，`Shift+F3` 选择历史贴图，`Ctrl+Shift+V` 或 Mac 上的 `⌘⇧V` 选择粘贴。
- **外观与交互**　工作台新增三幅原创插画、四套配色和深浅主题。动效可跟随系统、减弱或关闭。工具条可拖动与复位，`F5` 切换三分线。新增晨雾和春樱背景。贴图菜单始终清晰，缩略图的菜单显示在外侧。

在 Everywhere 的模组页直接导入新版 ZIP 即可升级。现有设置保留。按需授予录屏和辅助功能权限。每个选区限单块屏幕，Wayland 取决于桌面门户。剪贴板历史仅存内存，处理敏感信息前请暂停记录。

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
- **F2 带图提问**　预览后调用 Everywhere 的图像理解接口。选区像素和本次问题一起交给图像助手，回答出现在所选聊天中。也可以只建立图文草稿。
- **F3 直接贴图**　将当前图片、文字或色值贴在桌面。可缩放、旋转、翻转、调节透明度、锁定、穿透并重新标注。
- **Shift+F3 选择历史贴图**　从剪贴板历史挑选旧内容。输入时用 `Ctrl+Shift+V` 或 Mac 的 `⌘⇧V` 选择历史粘贴。按 `F4` 预览，`Ctrl/⌘+S` 收藏。
- 侧栏工作台和 8 组 79 项原生设置支持中英文。模组概览内置双主题宣传图与离线界面预览。

### 使用前请留意

剪贴板记录默认开启，仅在内存中保留最多 50 条、48 MiB、4 小时。处理机密前请暂停。最近截图默认也只保存在内存。直接提问需要支持图像的助手。快捷键冲突可在模组设置里调整。Mac 可能需要 `Fn`、屏幕录制和辅助功能权限。Wayland 依赖桌面门户，无法确认原输入位置时需手动粘贴。

### Framelet’s first release

- Capture and annotate with **F1**, ask a vision assistant with **F2**, or pin the current clipboard with **F3**. Sample colors, redact sensitive areas, stitch scrolling captures, and press `G` to style a finished image.
- Use **Shift+F3** to choose an earlier item to pin. While typing, press **Ctrl+Shift+V** or **⌘⇧V** on Mac to search and paste from history. Preview with `F4` and favorite with `Ctrl/⌘+S`.
- Direct image analysis sends the marked crop and this question to your Everywhere vision assistant. Drafts are also available. Customize shortcuts and behavior in the sidebar and native settings.
- Clipboard recording starts enabled with in-memory limits of 50 entries, 48 MiB and four hours. Pause before handling private content. Capture history is memory-only by default. Screen recording and Accessibility permissions may be needed. Wayland uses desktop portals where available and requires manual paste.
