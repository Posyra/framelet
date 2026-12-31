<picture>
  <source media="(prefers-color-scheme: dark)" srcset="docs/images/intro-dark.png">
  <img src="docs/images/intro.png" width="100%" alt="Framelet for Everywhere，系着薄荷绿领巾的小猫举起一张海岸电车照片">
</picture>

# 帧贴 · Framelet

作者 [Posyra](https://github.com/Posyra)　·　[English](README.md)　·　简体中文　·　适用于 macOS、Windows 与 Linux

**把一处细节圈出来，贴在手边，或带着它问 Everywhere。** 做一张竖版海报，电车和远处的灯塔该留哪一边？按 `F1` 框住画面，画支箭头。想换个指向，按 `V` 拖动箭头尖端。再按 `F2`，选一位助手，把图和问题一起交给它。

<a href="https://everywhere.sylinko.com/mods/install/posyra.framelet">
  <picture>
    <source media="(prefers-color-scheme: dark)" srcset="https://everywhere.sylinko.com/badges/mod.svg?theme=dark&amp;lang=zh" />
    <img alt="一键安装至 Everywhere" src="https://everywhere.sylinko.com/badges/mod.svg?theme=light&amp;lang=zh" height="42" />
  </picture>
</a>
<a href="https://everywhere.sylinko.com/mods/add-source?url=https%3A%2F%2Fraw.githubusercontent.com%2FPosyra%2Fchatlet%2Fmod-source%2Findex.json&amp;id=posyra.mods">
  <picture>
    <source media="(prefers-color-scheme: dark)" srcset="https://everywhere.sylinko.com/badges/source.svg?theme=dark&amp;lang=zh" />
    <img alt="订阅 Posyra 模组源" src="https://everywhere.sylinko.com/badges/source.svg?theme=light&amp;lang=zh" height="42" />
  </picture>
</a>

[官方源详情](https://everywhere.sylinko.com/mods/open/posyra.framelet)　·　[从作者源安装](https://everywhere.sylinko.com/mods/install/posyra.framelet?sourceUrl=https%3A%2F%2Fraw.githubusercontent.com%2FPosyra%2Fchatlet%2Fmod-source%2Findex.json)　·　[作者源详情](https://everywhere.sylinko.com/mods/open/posyra.framelet?sourceUrl=https%3A%2F%2Fraw.githubusercontent.com%2FPosyra%2Fchatlet%2Fmod-source%2Findex.json)　·　[签名索引](https://raw.githubusercontent.com/Posyra/chatlet/mod-source/index.json)

安装徽章打开 Everywhere 官方源。订阅徽章可选，它会添加作者签名源 `posyra.mods`。请在客户端核对模组和来源后确认。旧版客户端也可手动导入 ZIP。

[**下载模组**](https://github.com/Posyra/framelet/releases/latest)　·　[版本记录](CHANGELOG.md)　·　[验证构建](https://github.com/Posyra/framelet/actions/workflows/release.yml)　·　[校验下载](docs/releasing.md#verify-a-download)　·　[美术与配图](docs/artwork.md)

[观看 50 秒操作演示](docs/examples/walkthrough.zh-Hans.mp4)　·　改箭头、对比外边距、打开快捷提问菜单、换助手、翻剪贴板、收起贴图、微调接缝和浏览长图

[![指针工具选中电车上方的箭头，可拖动两端，也可在工具栏中反向、复制或删除](docs/images/editor.zh-Hans.png)](docs/images/editor.zh-Hans.png)

## 五个快捷键

| 默认快捷键 | 操作 |
| --- | --- |
| `F1` | 冻结指针所在的完整屏幕，包含菜单栏和 Dock。拖动框选、标注或取色。 |
| `F2` | 新框一块区域，或使用手头的选区。默认是[空白的自定义问题](docs/examples/ask-empty.zh-Hans.png)，点助手名称即可切换。 |
| `F3` | 直接贴出**当前剪贴板**里的图片、文字或颜色。截图编辑器内使用时贴出当前选区。 |
| `Shift+F3` | **从历史贴图**。选择一条旧记录置顶，默认保留当前剪贴板内容。 |
| `Ctrl+Shift+V`，Mac 用 `⌘⇧V` | **从历史粘贴**。在原输入框中呼出列表，键入关键词，用 `↑` `↓` 选择，按 `Enter` 粘贴。 |

在侧栏打开 **帧贴 → 快捷键** 查看当前绑定。在 **模组 → 帧贴 → 设置** 可换键、留空关闭某项，或给重截上次区域、长截图、显示或隐藏全部贴图单独设键。常用「粘贴为纯文本」的应用可能也会使用 `Ctrl+Shift+V`，可改为 `Ctrl+Alt+V` 等组合。

## 从框选到提问

点开图片查看大图。示例由隔离的 Everywhere 宿主实际渲染，使用同一幅海岸插画和虚构的助手、问题及剪贴板条目。启用后也能在 **模组 → 帧贴 → 概览** 离线查看。

| [![帧贴工作台和最近六张图片](docs/images/home.zh-Hans.png)](docs/images/home.zh-Hans.png) | [![冻结画面上的十字线与取色放大镜](docs/images/select.zh-Hans.png)](docs/images/select.zh-Hans.png) |
| --- | --- |
| **工作台**　延时、重截、拼图和历史都在这里。 | **选区**　查看原始像素，按 `C` 复制 HEX 或 RGB。 |
| [![悬停提问按钮后可直接翻译选区或选择其他预设](docs/examples/ask-menu.zh-Hans.png)](docs/examples/ask-menu.zh-Hans.png) | [![检查最终选区并编辑海报问题](docs/images/ask.zh-Hans.png)](docs/images/ask.zh-Hans.png) |
| **快捷提问**　悬停或点击「提问」，选预设直接带图发送。 | **自定义**　预览截图、[换助手](docs/examples/assistants.zh-Hans.png)、输入问题或放入草稿。 |
| [![贴图右键菜单与透明度设置](docs/images/pin.zh-Hans.png)](docs/images/pin.zh-Hans.png) | [![小浮窗中选择历史图片](docs/images/clipboard.zh-Hans.png)](docs/images/clipboard.zh-Hans.png) |
| **桌面贴图**　参考图随时可收起、转向、穿透。 | **剪贴板**　搜索、收藏、预览，选择粘贴或贴图。 |

## 在右侧栏添加附件

在聊天窗口展开右侧栏。在[新标签页](docs/examples/sidebar-start.zh-Hans.png)选择 **帧贴**。如果已经打开其他标签，先点 `+`。这里可以 **截图标注**、截取 **滚动长截图**，或打开 **剪贴板历史** 选择一条记录。打开帧贴标签本身不会截屏，也不会显示历史内容。

宽窗口可以保留帧贴标签，连续添加多份附件。窄窗口会收起覆盖输入框的侧栏。选中历史记录或按 `Esc` 返回时，原草稿的光标和选区会保留。

[![帧贴右侧栏在聊天窗口旁提供截图、长截图和历史附件入口](docs/examples/sidebar-attachments.zh-Hans.png)](docs/examples/sidebar-attachments.zh-Hans.png)

## 把截图附加到当前草稿

在聊天标题栏的扩展菜单中找到 **帧贴 · 截图提问**，可固定到标题栏。要继续写当前草稿，请打开输入框的[附件菜单](docs/examples/chat-attachments.zh-Hans.png)，选择 **帧贴 · 截图标注后附加** 或 **帧贴 · 滚动长截图后附加**。检查选区与遮盖，点 **附加** 或按 `Enter`。原文字、策略与已有附件保留，图片不会自动发出，也不改写剪贴板。若会话、分支或编辑目标已变，或附件已满，图片仍留在编辑器里。

回答完成后，点复制按钮旁的图钉，将最终正文贴到桌面。可关闭「在聊天窗口显示帧贴工具」。图钉还受文字贴图和「允许固定回答与上下文用量」控制。

## 从剪贴板历史添加附件

**升级前**　1.5.0 的星标仅保存在当次运行的内存中，请先另存需要的内容。1.5.1 预览版已写入本机的收藏会继续保留。

打开聊天输入框的回形针菜单，选择 **帧贴 · 从剪贴板历史附加**。搜索记录，或点星标只看收藏。选中后按 `Enter`，也可以直接单击。文字和色值会成为可移除的模组附件，图片会成为可预览的原生图片附件。浮语 1.3 及以上版本的 `+` 菜单也有这个入口。

附加不会改写系统剪贴板、替换已输入的文字或自动发送。重复选择同一条记录不会添加第二份。打开选择器后切换会话、分支或编辑对象，帧贴会取消这次附加。关闭剪贴板历史可单独隐藏这个入口。

**发送前请核对内容。** 选中的完整文字会随附件保存到 Everywhere 草稿中。发送后，对话会保留这份快照。取消收藏、删除历史或停用帧贴不会删除已附加的内容。不要附加密码或验证码。

在新会话的策略卡片下方，也可以直接截图或从剪贴板历史附加内容。回形针菜单保留这两个入口。

查看[历史选择器](docs/examples/attach-history.zh-Hans.png)和[附加后的草稿](docs/examples/chat-history-attachments.zh-Hans.png)。

## 让回答出现在截图旁

启用 [浮语 1.2 或更新版](https://github.com/Posyra/chatlet)，按 `F2` 框选并提问，回答会直接出现在气泡里。想先补充文字就选「放入草稿」。在帧贴的「截图提问与草稿的显示方式」里，可跟随浮语的两套场景规则，或固定为气泡、胶囊、完整聊天。未启用浮语时仍打开完整聊天。

[![带图提问后，直接在气泡追问并可将回答贴在桌面](docs/examples/chatlet.zh-Hans.png)](docs/examples/chatlet.zh-Hans.png)

- 在浮语的附件菜单中启动提问、标注、长截图、编辑剪贴板或重用上次选区，也能直接把标注图和长图附加到当前草稿。默认截入屏幕上可见的浮语气泡或胶囊。从 1.4.0 升级时会一次性关闭「截屏时暂时隐藏浮语气泡和胶囊」。如需排除对话内容，可在帧贴设置中重新开启。
- 回答下方的图钉把本轮最终正文贴到桌面。启用 [上下文洞察 1.4 或更新版](https://github.com/Posyra/context-insight)，还可以在详情页贴出用量快照。两种贴图都不改动剪贴板。
- 「允许从浮语启动帧贴」「允许固定回答与上下文用量」和截屏时隐藏浮语均可分别设置。固定文字还需开启文字贴图。

## 安装

三款模组可独立使用。若需联动，在 Canary 46 上推荐搭配上下文洞察 1.6.0、帧贴 1.8.0 和浮语 1.4.0。

1. 适用的 [Everywhere 桌面版](https://github.com/Sylinko/Everywhere) 为 `>=1.0.0-canary.20261231.46` 且 `<2.0.0`。请启用随客户端提供的 `everywhere.api` 1.2 或更高的 1.x 版本。Canary 40 或 41 请先保留 [1.4.2](https://github.com/Posyra/framelet/releases/tag/v1.4.2)，待客户端升级后再更新。Canary 42 或 43 请保留 [1.5.0](https://github.com/Posyra/framelet/releases/tag/v1.5.0)。Canary 44 或 45 请保留 [1.7.0](https://github.com/Posyra/framelet/releases/tag/v1.7.0)。
2. 在 [Releases](https://github.com/Posyra/framelet/releases/latest) 的 **Assets** 下载 `posyra.framelet-版本号.zip`。macOS、Windows 和 Linux 使用同一个文件。`.sha256` 用于校验，`Source code` 是源码。
3. 在 Everywhere 打开 **模组 → 更多操作（…）→ 导入模组包 (.zip)**，直接选择 ZIP，启用帧贴。首次使用前可检查下方的权限与历史记录设置。
4. 打开侧栏的 **帧贴**。从这里启动截图，也能在快捷键冲突时操作全部主要功能。升级时核对模组 ID `posyra.framelet`，然后导入新版 ZIP。

## 从截图到交付

### 配色与动效

默认实时跟随 Everywhere 的明暗和强调色，选区边框和取色器也同步更新。切换主题不会改变标注与导出的颜色。工作台第一个色点恢复跟随，也可选薄荷青、晴空蓝、鸢尾紫和蜜桃粉。旧版的「跟随明暗＋薄荷青」会迁移为跟随客户端，可随时改回。点旁边的图标切换浅色、深色或跟随 Everywhere。窄窗口请打开 **模组 → 帧贴 → 设置 → 外观与动效**。动效默认跟随 Everywhere 的减少动态效果设置。客户端选择跟随系统时，帧贴也会随系统偏好更新。也可为帧贴单独选择「流畅」「轻柔」或「关闭」，其中「轻柔」只保留淡入淡出。截图和鼠标坐标始终保持同步。

### 框选、标注与长截图

- **选择范围**　冻结画面后可框选、拖动边缘精调，按 `W` 切到窗口选择，`D` 切到控件选择，`Ctrl/⌘+A` 全选。工作台另有整屏、宿主选区、延时和重截功能。默认冻结指针所在屏幕，画面以桌面显示大小的 100% 展示。可放大后平移，按 `0` 复位。
- **多显示器**　其他屏幕默认只加遮罩。框选前点击另一块屏幕，才会读取点击位置所在的显示器。可在设置中关闭副屏遮罩。每次选区限一块屏幕。编辑过程中拔下屏幕，帧贴会把已有截图和标注移入普通窗口。
- **移动工具条**　拖动顶栏图标或标注栏左侧的手柄，双击复位。默认跟随选区，也可设为固定顶部或底部。`F5` 切换三分构图线，放大镜支持 5–18 倍。辅助线和界面控件不会写进图片。
- **画出重点**　`R` 矩形、`O` 椭圆、`A` 箭头、`L` 直线、`P` 画笔、`H` 荧光笔、`T` 文字、`N` 序号、`S` 聚光、`U` 像素尺。`I` 取色作画笔，`[` `]` 调整大小。
- **改动已有标注**　`V` 切回指针，点选要改的标注。拖动主体平移，拖动控制点改变大小，按住 `Shift` 约束比例或方向。线段和箭头可以分别拖动两端，`X` 反向。双击文字修改内容。`Ctrl/⌘+D` 复制，`Delete` 或 `Backspace` 删除，方向键微调，加 `Shift` 走大步。`Alt` 拖动选区可避开标注。`E` 擦除，`Ctrl/⌘+Z` 撤销，配合 `Shift` 重做。
- **分享前检查**　`K` 实色遮盖，`M` 马赛克，`B` 模糊。机密信息请完全覆盖并检查输出。模糊和马赛克可能保留可辨认的细节。
- **圆角、外边距和阴影**　新截图默认加 32 像素圆角、[自动透明外边距和柔和阴影](docs/examples/margins.zh-Hans.png)。外边距加在选区之外，保留选中内容的原始比例。长图按短边控制留白。PNG 和 WebP 保留透明度，JPEG 会铺上白底。
- **美化**　按 `G` [预览成品](docs/examples/frame.zh-Hans.png)。点「自动」匹配图片大小，拖动滑块改为固定外边距。开启阴影会同时打开外边距，外边距调到零会关闭阴影。只想要选区时，点「原图」再应用。勾选「保存为默认样式」可保留本次设置，也可在 **模组 → 帧贴 → 设置 → 截图美化** 中分别调整。打开历史图片和贴图时不会重复加框。
- **输出**　`Enter` 复制，`F3` 贴图，`F2` 提问，`Ctrl/⌘+S` 快速保存，加 `Shift` 另存为，`F4` 隐藏工具栏。支持 PNG、JPEG、WebP，默认保存在系统图片目录的 `Framelet` 子目录。文件名支持 `{date}`、`{time}`、`{width}`、`{height}`，重名会自动编号。

### 滚动长截图

1. 在工作台点「长截图」，或在编辑器按 `J`。可以先框选、标注，再开始滚动。向上或向下滚动，让前后画面保留一段重叠。
2. **看预览**　控制栏显示已拼接的像素尺寸。点缩略图展开或收起，长图旁会放大最新接上的一段。拖动尺寸或状态文字移动控制栏，双击复位。拖动时暂缓取帧，松手后自动恢复。悬停按钮可在栏内查看用法。
3. **中间滚动，两侧不动**　帧贴跟踪随页面移动的内容，用文字、数字和细小图标区分相似的行。拼接前检查接缝上下的像素，优先选择行间空白，避开悬浮按钮、固定输入框和渐变。两侧静止的菜单各保留一份，空隙自动补齐。可在截图设置中分别关闭侧边填充、实时预览和自适应采集。
4. **接缝没对上**　遇到纯色、完全重复的行或跳过一整屏时，稍微往回滚，恢复重叠后会自动续接。也可以暂停、逐帧补拍，点调节按钮用滑块或 `−` `+` 精调，或撤回上一次拼接。取屏中断时，可以用系统选区补拍同样大小的画面。
5. **按 `F1` 完成**　自动采集会检查最后一次滚动。自适应采集会随滚动加快取帧。末帧无法接上时会暂停，可稍往回滚再继续，或再按 **F1** 保留已拼好的部分。合成长图时可中止并保留拼接进度。回到编辑器，仍能修改首帧的标注。
6. **按 `W` 适合宽度**　使用滚轮、右侧滑块或 `Page Up` / `Page Down` 浏览。`Home` 和 `End` 直达首尾，`0` 返回整页。特别细长的截图会自动按宽度打开。切换视图保留原始像素和裁剪范围。

| [![整页缩略图与刚接上的清晰局部](docs/examples/scroll.zh-Hans.png)](docs/examples/scroll.zh-Hans.png) | [![微调接缝的像素位置](docs/examples/seam.zh-Hans.png)](docs/examples/seam.zh-Hans.png) |
| --- | --- |
| **滚动时**　[收起为紧凑操作栏](docs/examples/scroll-small.zh-Hans.png)，留出更多空间。 | **暂停后**　检查两侧的接缝标记。 |
| [![3840 × 12374 的长图在 4% 缩放时居中完整显示](docs/examples/scroll-overview.zh-Hans.png)](docs/examples/scroll-overview.zh-Hans.png) | [![按宽度浏览长图并拖动右侧滑块查看电车](docs/examples/scroll-reader.zh-Hans.png)](docs/examples/scroll-reader.zh-Hans.png) |
| **整页**　图像居中，工具栏让开首尾，整张图上不显示裁剪框。 | **适合宽度**　拖动右侧滑块，停在要检查的位置。 |

**保存超长图**　帧贴不再按采集次数、边长或总像素数截断长图。大图会分段写入私有临时文件，使用结束后释放。实际长度取决于可用磁盘、内存和图片格式。建议用 `Ctrl/⌘+S` 保存 PNG，帧贴可重新打开自己导出的长 PNG。JPEG 或 WebP 容纳不下时，快速保存会改用原尺寸 PNG。导出时可按 `Esc` 中止并继续编辑。剪贴板、历史记录、图片查看器和 AI 附件各有容量限制，超出历史容量仍可保存到文件。

已有多张图片时，也可在「最近截图」按勾选顺序横拼或竖拼。

### 贴图与历史粘贴

从冻结画面贴图时默认还原选区位置和显示大小。其他贴图与剪贴板历史列表在系统允许时跟随指针，可分别改为当前屏幕居中或主屏居中。

拖动贴图移动，滚轮缩放，按住 `Ctrl/⌘` 滚动调整透明度。按 `M` 或双击切换缩略图。缩放围绕指针，连续按键可以中途折返。右键菜单可调图片透明度，菜单文字保持清晰。小贴图的菜单显示在图片旁。`1` `2` 旋转，`3` `4` 翻转，`0` 还原，`L` 锁定，`T` 切换置顶，`P` 开启鼠标穿透。可在 **帧贴 → 贴图** 恢复操作。`Space` 重新标注，`A` 提问，`C` 复制，`Esc` 关闭菜单或贴图。

**轻量浮窗**　默认 376 × 373 个逻辑像素，可见 7 条。以按下时的位置判断内外。在窗口内点完快速移出不会收起。点击外部或切换应用默认关闭，取消不会粘贴。拖动左上角图标移位，悬停条目可收藏、复制或移除。按 `Ctrl/⌘+E` 或点击右上角的展开按钮，[切换详细列表](docs/examples/detailed.zh-Hans.png)时保留搜索和选择。**模组 → 帧贴 → 设置 → 剪贴板历史** 可关闭外部点击收起、改为默认详细列表、调整行密度，或设定轻量浮窗宽度（320–680）与行数（4–14）。

**悬停看图**　在轻量浮窗或详细列表里，将鼠标停在图片上即可在旁边查看[大图预览](docs/examples/hover.zh-Hans.png)。先显示缩略图，再在后台加载更清晰的预览。保留原始比例和尺寸信息，长截图只加载有限大小的预览。移开、滚动或按键即可收起，不改变当前选择或搜索焦点。

**收藏到本机**　在历史浮窗里按 `Ctrl+S`（Mac 用 `⌘S`），或点击记录旁的星标。实心星标表示文字、色值或原图已写入磁盘。重启电脑后，打开帧贴，点浮窗上方的星标或工作台「剪贴板 → 收藏」即可[只看收藏](docs/examples/favorites.zh-Hans.png)。恢复收藏不会改动系统剪贴板。

**管理收藏**　收藏不会过期。清空历史只移除普通记录。再点一次实心星标会删除磁盘副本，仍符合普通历史保留条件的条目会留在内存中。点条目旁的 `×` 可同时移除记录和收藏。关闭历史、关闭某类内容或开启敏感信息过滤后，帧贴会隐藏不符合设置的收藏，重新允许后可再次查看。

**搜索和选择**　历史列表支持按内容类型筛选和搜索。用 `F4` [预览图片、长文本或颜色](docs/examples/look.zh-Hans.png)，用 `↑` `↓` 连续查看。`Ctrl/⌘+1…9` 直接选取前九项，`Shift+Enter` 临时切换粘贴和贴图，`Ctrl/⌘+C` 只复制，`Esc` 清除搜索或退出。

**粘回原处**　在原输入框使用快捷键呼出历史。macOS 和 Windows 支持时会保持原应用处于前台。选中后浮窗立即关闭，帧贴把图片或纯文本写入剪贴板，等待组合键松开并确认焦点，只执行一次粘贴。系统短暂占用剪贴板时会自动重试。输入法选词期间，回车用于确认候选词。

在 Everywhere 聊天或浮语气泡里，粘贴文字只替换原选区，一次撤销就能还原。图片直接加入当前草稿，保留原文字。遇到附件已满、图片重复或文字超长，帧贴会提示原因。切换会话、移动光标或剪贴板出现其他内容时，帧贴会取消这次自动粘贴。

如果输入位置已变或系统禁止自动粘贴，所选内容可用 `Ctrl/⌘+V` 手动粘贴。如果其他应用已更新剪贴板，帧贴会停止自动粘贴并保留新内容。从工作台打开列表时只复制或贴图。

### 问 Everywhere

框选或标注后，悬停或点击工具栏的 **提问**。菜单上方会显示发送方式和目标对话。选 **看图解释、提取文字、翻译、提取表格、排查问题** 或 **总结**，帧贴会把处理好的选区和对应问题一起发送。翻译会使用菜单中显示的目标语言，所有预设都会附上你设置的附加要求。

只打开菜单不会发送图片。点开菜单后，可用 `↑` `↓` 选择，`Enter` 确认，`Esc` 收起。关闭「允许直接发送截图和问题」或没有可用的图片助手时，菜单显示「仅草稿」，选择预设只会在聊天中创建草稿。

选 **自定义** 可预览图片、输入问题、换助手或切换目标对话。按 **F2** 也能直接打开提问框，新截图会使用你设置的默认模板。

在提问框里按 **Tab** [顺序切换模板](docs/examples/ask-tab.zh-Hans.png)，**Shift+Tab** 反向切换。切换后会选中模板内容，直接输入即可替换，按 **F6** 可移到其他控件组。不同模板各自保留输入。返回同一张图时能接着写，换图后会开始新问题。点选区预览放大检查，窄窗下点助手旁的小图。`Esc` 逐层返回，中文组词时优先选词。选词完成后，按 **Enter** 发送，**Shift+Enter** 换行，也可继续用 **Ctrl/⌘+Enter**。不能直接发送时，回车只会把问题和选区放入草稿。

[点开助手名称](docs/examples/assistants.zh-Hans.png)，按助手或模型名搜索，用方向键选择、`Enter` 确认。快捷提问和自定义问题都按目标对话选择助手。「当前对话」沿用该会话记住的助手，无法使用时跟随 Everywhere 的全局默认设置。新普通对话和临时对话使用全局默认助手。

当前助手只接受文字时，可在 Everywhere 的系统助手里指定图像理解助手。提问框里临时换助手或调用图像理解助手只影响这张图，后续追问仍沿用会话原先的助手。发送前帧贴会再次核对助手、模型、服务地址、账号或密钥标识、会话和当前分支。若目标有变，请重新打开提问。草稿沿用目标聊天窗口的助手。

「发送」通过 Everywhere 原生聊天流程把标注后的图片和问题交给所选助手。可在聊天中停止生成、继续追问，原有草稿不会被覆盖。保留宿主的工具审批与用量统计。打开预览、复制或贴图不会发起请求。图片可能按尺寸上限缩小。

默认新建临时对话。选「当前对话」时，本次助手会收到该分支经宿主筛选的历史，包括可继续使用的推理内容。模型返回的可见推理与回答分别显示和保存。帧贴启用时，向支持图片的助手追问会附带当前分支最近的帧贴直发截图。「追问时带入的历史截图数」默认为 2，范围 0–4。设为 0 只保留历史文件引用。宿主压缩历史、移除图片或模型不支持图片时，可复用的内容会相应减少。旧版未保存的推理无法补回。

为使关闭工具的模型也能看图，帧贴通过宿主提供的 MonoMod 为 `ChatHistoryBuilder.CaptureModelInputAsync` 注册可撤销的处理，只为帧贴标记的直发图片补入像素。普通文件和草稿仍遵循宿主处理规则。禁用时解除注册。接口不可用时保留草稿功能。

## 权限与隐私

本模组由社区独立维护，无遥测。全局快捷键响应你设置的组合键。截图时读取屏幕和指针位置，自动粘贴时核对焦点和剪贴板，只对外部应用模拟粘贴快捷键。剪贴板历史默认开启，可在设置中暂停或关闭。只在你选择时打开或保存图片，大图处理会使用临时文件。点回答图钉时，帧贴从当前对话取指定回复的最终正文。选择直接发送的预设或在提问框中发送时，Everywhere 会把图片和问题交给所选模型服务商。

- **macOS**　为 Everywhere 允许屏幕录制。窗口或控件识别、自动粘贴可能需要辅助功能权限。若 F1 至 F3 仍控制亮度或调度中心，试用 `Fn`，或在键盘设置里将功能键用作标准功能键。
- **Windows**　快捷键可能已被其他软件占用。不同权限级别的窗口可能无法自动粘贴。工作台中可查看注册结果、修改组合键。
- **Linux**　X11 依赖桌面与系统库。Wayland 的全局快捷键和截图受桌面门户支持与授权限制，自动粘贴退回手动操作。无法连续取屏时，可使用系统选区逐帧接图。
- **剪贴板**　普通记录只存内存，默认最多 50 条、48 MiB、4 小时。收藏不占这些额度。帧贴将收藏单独保存在模组数据目录的 `clipboard-favorites` 文件夹中，格式为未加密的 UTF-8 文本或 PNG。请勿收藏机密信息。隐私过滤可能漏掉密码或验证码，复制前请暂停记录。显式按 F3 仍会读取当前剪贴板。
- **最近截图**　默认最多 16 张、80 MiB，仅在内存中。单独开启磁盘历史才会把完成的 PNG 留在模组数据目录。清空帧贴历史不会清除系统剪贴板、已导出的文件或 Everywhere 对话附件。

## 开发与验证

构建使用 .NET 11 和 `Everywhere.Modding.Sdk 1.0.0-beta.5`。CI 用 SDK 的 `build-index` 生成并校验 V2 仓库索引。Linux 打包任务对发布 ZIP 签发 GitHub 构建溯源证明，Windows 和 macOS 验证同一份文件。

复制 `Everywhere.local.props.example` 为 `Everywhere.local.props`，将 `EverywhereHost` 设为 macOS 应用包或 Windows、Linux 中包含 `mod-host.json` 的目录，也可直接指定路径。

```sh
dotnet build Framelet.csproj -c Release -t:EverywherePack -warnaserror -p:EverywhereHost="/path/to/Everywhere"
./proof.sh --integration --bundle
./proof.sh --stitch-stress
./proof.sh --examples
python3 -m unittest discover -s tests/automation -v
```

`./proof.sh --chat-scroll` 专测中文混排、重复表格、浮动按钮、手动修正与断字。`--stitch-stress` 逐像素比对 672 组模拟长页面、3,360 道接缝，覆盖不同滚动步长、等行距文字、侧栏和模糊页脚。

安装包位于 `bin/Release/net11.0/`，验证截图位于 `proof-out/`。`--examples` 仅更新双语示例。隔离测试使用合成素材与受控聊天入口，不操作个人剪贴板、注册系统快捷键或向真实模型发送请求。发布流程请看[发布说明](docs/releasing.md)，美术素材与生成提示词见[设计记录](docs/artwork.md)。

帧贴是独立项目，采用 [Apache-2.0](LICENSE) 许可。交互参考 [iShot](https://www.better365.cn/ishot.html) 与 [Snipaste](https://www.snipaste.com/)，模组组织方式参考 [Context Insight](https://github.com/Posyra/context-insight)。详见 [NOTICE](NOTICE)。
