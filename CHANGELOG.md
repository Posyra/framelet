# 更新日志 / Changelog

## [1.8.0] - 2027-01-01

### 从聊天侧栏截图，回原处继续输入

- 在聊天右侧栏点 `+`，选择 **帧贴**。可直接截图标注、截取滚动长图，或从历史与收藏挑选附件。打开标签页不会截屏或展示剪贴板内容。窄窗里，标签、历史按钮和关闭按钮互不遮挡。
- 在聊天或浮语气泡中按 `Ctrl+Shift+V`，Mac 用 `⌘⇧V`。悬停预览大图，粘贴文字只替换原选区，一次撤销即可还原。图片写入草稿后才算成功。附件已满、图片重复、文字超长都会提示原因。
- 切换目标、移动光标、遇到新的剪贴板内容或验证超时时，帧贴会停止自动粘贴。图片存储在后台完成。用附件菜单添加历史记录不会改写系统剪贴板，也不会自动发送。
- 截图提问跟随目标会话的助手。单次换助手不会更改会话或全局默认设置。发送前会重新核对分支、模型和账号，保留原有快捷提问菜单。动画跟随宿主偏好。
- **升级**　需要 Everywhere `1.0.0-canary.20261231.46` 或更新的 1.x 版本，并启用内置 `everywhere.api` 1.2 或更新的 1.x 版本。Canary 44、45 请保留 v1.7.0。浮语与上下文洞察均为可选联动。

### Capture from the sidebar and keep typing

- Select `+` in the chat sidebar, then **Framelet**, to annotate a screenshot, capture a scrolling page or attach a recent or saved clip. Opening the tab alone does not capture anything or show your clipboard. Compact tabs stay clear of the History button.
- Press `Ctrl+Shift+V` or `⌘⇧V` in chat or the Chatlet bubble. Hover for a larger preview. Text replaces the original selection in one undo step. Images are confirmed only after they reach the draft. Full drafts, duplicates and text limits have explicit notices.
- Automatic paste stops if the target, caret or clipboard changes, or if verification times out. Image storage runs in the background. Attaching from the menu leaves the clipboard unchanged and sends nothing.
- Screenshot questions respect the conversation’s assistant. A one-time choice leaves both saved selections intact. Framelet rechecks the branch, model and account before sending. The quick Ask menu remains available. Animations follow the host preference.
- **Upgrade**　Use Everywhere `1.0.0-canary.20261231.46` or a newer 1.x build with the bundled `everywhere.api` 1.2 or later in the 1.x series enabled. Keep v1.7.0 on Canary 44 or 45. Chatlet and Context Insight are optional.

## [1.7.0] - 2026-12-30

### 从「提问」菜单直接带图对话

- 框选或标注后，悬停或点击工具栏的「提问」。选择看图解释、提取文字、翻译、提取表格、排查问题或总结，帧贴会把处理好的选区和对应问题一起发到菜单所示的对话。翻译会显示目标语言。预设沿用附加要求，不会带入未提交的个人草稿。
- 在菜单中选择「自定义」才打开原提问框，可检查图片、输入问题、换助手或放入草稿。`F2` 和 `Ctrl/⌘+Enter` 仍可直接进入提问框。点击展开后用 `↑` `↓` 选择、`Enter` 确认、`Esc` 收起。
- **发送与隐私**　打开菜单不会发图。关闭直接发送或没有可用的图片助手时，预设只会创建聊天草稿。处理长图时切换对话会取消本次提交，保留截图供你继续编辑。

### Ask about a screenshot from the toolbar

- Hover over or click **Ask** after selecting or marking an area. Choose **Explain**, **Read text**, **Translate**, **Table**, **Diagnose** or **Summarize** to send the finished image with that prompt to the displayed chat. Translate shows the target language. Presets include your extra instructions and leave unsent edits private.
- Choose **Custom** to review the image, write a question, change assistants or create a draft. `F2` and `Ctrl/⌘+Enter` still open the question editor directly. After clicking Ask, use `↑` or `↓` to select, `Enter` to confirm and `Esc` to close.
- **Sending and privacy**　Opening the menu never sends an image. If direct sending is off or an image assistant is unavailable, presets create drafts only. Switching chats while a long image renders cancels the handoff and keeps the editor open.

## [1.6.0] - 2026-12-28

### 从剪贴板历史直接附加到对话

- 打开回形针菜单，选择「帧贴 · 从剪贴板历史附加」。文字、色值和图片都可追加到原草稿，不改写剪贴板或自动发送。支持浮语 1.3 的 `+` 菜单。切换会话或编辑目标时取消附加。
- 收藏的文字、颜色与 PNG 图片会保存在本机，重启后可用。清空普通历史保留收藏，取消收藏会删除本地副本。长图按段恢复预览。普通记录仍只在内存中。
- 修复 Canary 44 的截图直发和图像追问，保留其他模组的附件处理。在支持 `everywhere.api` 1.1 的客户端，可从新会话策略下方开始截图或选择历史。
- **隐私与升级**　收藏文件未加密，请勿收藏敏感数据。已附加的内容由 Everywhere 随草稿或对话另行保存。请先另存 v1.5.0 的内存收藏。v1.5.1 预览版已写入本机的收藏会保留。需要 Everywhere `1.0.0-canary.20261223.44` 或更新的 1.x 版本和内置 `everywhere.api`。Canary 42、43 请保留 v1.5.0。

### Attach from clipboard history

- Open the paperclip menu and select **Framelet · Attach from history**. Add text, colors or images to the original draft without changing the clipboard or sending. Switching chats or edits cancels the handoff. Chatlet 1.3 also offers this action under `+`.
- Starred text, colors and PNG images survive restarts. Clearing recent items keeps favorites. Unstarring removes the saved copy. Long screenshots restore their previews in bands. Unstarred history stays in memory.
- Restores direct screenshot questions and follow-up images on Canary 44 while preserving other mods’ attachment handlers. The `everywhere.api` 1.1 starter area also offers capture and history actions where available.
- **Privacy and upgrade**　Local favorites are unencrypted. Avoid saving sensitive items. Chat attachments have a separate lifetime in Everywhere. Save any in-memory v1.5.0 stars before updating. Favorites saved by the v1.5.1 preview carry over. Use Everywhere `1.0.0-canary.20261223.44` or later in the 1.x series with the bundled `everywhere.api`. Stay on v1.5.0 for Canary 42 or 43.

## [1.5.0] - 2026-12-20

### 预览历史图片，粘回原输入位置

- 在轻量浮窗或详细列表中，鼠标悬停在图片上即可在旁边看大图。保留完整比例，先显示缩略图再加载清晰预览。移开、滚动或按键就会收起。`F4` 仍可逐条浏览。
- 在输入框按 `Ctrl+Shift+V`，Mac 用 `⌘⇧V`。支持时通过系统非激活面板接收键盘和输入法，保留原应用的前台状态。选中后立即关闭浮窗，粘贴无需等待动画或图片预览。搜索、回车和数字键使用最新结果。
- 自动粘贴会等组合键松开，核对焦点、草稿及剪贴板，短暂占用时安全重试，确认后只粘贴一次。在 Everywhere 和浮语 1.2 中可恢复原选区。输入位置已变或系统不支持时只复制。Mac 向其他应用粘贴需要辅助功能权限，Wayland 需手动粘贴。
- 从聊天扩展菜单启动截图提问，或从附件菜单截图标注、滚动长截图。点「附加」或按 `Enter` 只添加到原草稿，保留文字和已有附件。点复制旁的图钉可将已完成的回答贴到桌面。聊天工具和文字贴图可分别关闭。
- **升级要求**　请先升级到 Everywhere `1.0.0-canary.20261219.42` 或更新的 1.x 版本，并启用内置 `everywhere.api`。Canary 40 和 41 请保留 1.4.2。快捷键与偏好沿用原设置，剪贴板历史只在本次运行的内存中保留。

### Preview images and paste back into the original field

- Hover over a picture in either history list for a larger, uncropped preview. A thumbnail appears first and sharpens in the background. Moving away, scrolling or typing dismisses it. `F4` still opens the browsable preview.
- Press `Ctrl+Shift+V` or `⌘⇧V` on Mac while typing. Supported systems keep the original app in front while the picker accepts search and IME input. Selecting a result closes the picker immediately, independent of animation and image decoding. Enter and number shortcuts use the latest query.
- Framelet waits for modifiers to be released, verifies focus, draft and clipboard, and retries short periods of clipboard contention before a single paste. Everywhere and Chatlet 1.2 can restore the original selection. If focus changes or automatic paste is unavailable, paste manually. External paste on Mac requires Accessibility. Wayland requires manual paste.
- Start a screenshot question from Extensions. Use the attachment menu to capture, annotate or stitch a page. **Attach** or `Enter` adds the result to the original unsent draft with its existing text and attachments. Pin a finished reply beside Copy. Chat tools and text pins can be disabled independently.
- **Upgrade**　Enable the bundled `everywhere.api` on Everywhere `1.0.0-canary.20261219.42` or a later 1.x build. Keep 1.4.2 on Canary 40 and 41. Shortcuts and preferences carry over. Clipboard history remains in memory for the current session only.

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
