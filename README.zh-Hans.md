<picture>
  <source media="(prefers-color-scheme: dark)" srcset="docs/images/intro-dark.png">
  <img src="docs/images/intro.png" width="100%" alt="Framelet for EveryWhere，取景框里是一张图钉固定的海岸电车明信片">
</picture>

# 帧贴 · Framelet

作者 [Posyra](https://github.com/Posyra)　｜　[English](README.md)　/　简体中文

**截图留住细节，贴在手边，带着标注问 EveryWhere。** 比如在设计稿上圈出需要保留的电车，写一句「如何裁成竖版海报」，把选区和问题一起交给当前助手。也可以把参考图贴在编辑器旁，随时从剪贴板找回之前复制的色值或文字。

[**下载模组**](https://github.com/Posyra/framelet/releases/latest)　｜　[版本记录](https://github.com/Posyra/framelet/releases)　｜　[跨平台检查](https://github.com/Posyra/framelet/actions/workflows/release.yml)　｜　[校验下载](docs/releasing.md#verify-a-download)

## 五个快捷键

| 默认快捷键 | 操作 |
| --- | --- |
| `F1` | 冻结指针所在屏幕，拖动框选、标注或取色。 |
| `F2` | 框选后提问。已有选区时直接使用当前画面，发送前可以检查图片和修改问题。 |
| `F3` | 直接贴出**当前剪贴板**里的图片、文字或颜色。截图编辑器内使用时贴出当前选区。 |
| `Shift+F3` | **从历史贴图**。选择一条旧记录置顶，默认保留当前剪贴板内容。 |
| `Ctrl+Shift+V`，Mac 用 `⌘⇧V` | **从历史粘贴**。在原输入框中呼出列表，键入关键词，用 `↑` `↓` 选择，按 `Enter` 粘贴。 |

在侧栏打开 **帧贴 → 快捷键** 查看当前绑定。在 **模组 → 帧贴 → 设置** 可换键、留空关闭某项，或给重截上次区域、长截图、显示或隐藏全部贴图单独设键。常用「粘贴为纯文本」的应用可能也会使用 `Ctrl+Shift+V`，可改为 `Ctrl+Alt+V` 等组合。

## 界面预览

点开图片查看细节。启用模组后，**模组 → 帧贴 → 概览** 内也能离线浏览这些截图。下图由隔离测试宿主里的实际控件自动渲染，电车照片、问题、助手名称和剪贴板条目均为示例。

| [![工作台与最近截图](docs/images/home.zh-Hans.png)](docs/images/home.zh-Hans.png) | [![放大镜、十字线与像素坐标](docs/images/select.zh-Hans.png)](docs/images/select.zh-Hans.png) |
| --- | --- |
| **工作台**　打开图片、定时截屏、拼图或找回最近的选区。 | **框选与取色**　放大镜查看原始像素，按 `C` 复制 HEX 或 RGB。 |
| [![电车上的矩形、步骤号、文字和箭头](docs/images/editor.zh-Hans.png)](docs/images/editor.zh-Hans.png) | [![检查带标注的选区并向助手提问](docs/images/ask.zh-Hans.png)](docs/images/ask.zh-Hans.png) |
| **截图标注**　移动选区和标注，加入序号或用实色遮盖隐私。 | **带图提问**　预览最终图片，发送问题或新建图文草稿。 |
| [![贴图右键菜单](docs/images/pin.zh-Hans.png)](docs/images/pin.zh-Hans.png) | [![选择剪贴板历史贴图](docs/images/clipboard.zh-Hans.png)](docs/images/clipboard.zh-Hans.png) |
| **悬浮贴图**　置顶参考图，调整大小、透明度和方向。 | **剪贴板**　搜索文字、颜色和图片尺寸，切换粘贴与贴图。 |

## 安装

1. 安装兼容的 [Everywhere 桌面版](https://github.com/Sylinko/Everywhere)。本项目以 `1.0.0-canary.20261213.39` 为基线，清单兼容范围截至 `1.0.0`。
2. 在 [Releases](https://github.com/Posyra/framelet/releases/latest) 的 **Assets** 下载 `posyra.framelet-版本号.zip`。macOS、Windows 和 Linux 使用同一个文件。`.sha256` 用于校验，`Source code` 是源码。
3. 在 EveryWhere 打开 **模组 → 更多操作（…）→ 导入模组包 (.zip)**，直接选择 ZIP，启用帧贴。首次使用前可检查下方的权限与历史记录设置。
4. 打开侧栏的 **帧贴**。从这里启动截图，也能在快捷键冲突时操作全部主要功能。升级时核对模组 ID `posyra.framelet`，然后导入新版 ZIP。

## 从截图到交付

### 框选、标注与长截图

- **选择范围**　冻结画面后可框选、拖动边缘精调，按 `W` 切到窗口选择，`D` 切到控件选择，`Ctrl/⌘+A` 全选。工作台另有整屏、宿主选区、延时和重截功能。多显示器按指针所在屏幕工作。
- **画出重点**　`R` 矩形、`O` 椭圆、`A` 箭头、`L` 直线、`P` 画笔、`H` 荧光笔、`T` 文字、`N` 序号、`S` 聚光、`U` 像素尺。`I` 取色作画笔，`[` `]` 调整大小。`V` 选择并移动，`E` 擦除，`Ctrl/⌘+Z` 撤销，配合 `Shift` 重做。
- **分享前检查**　`K` 实色遮盖，`M` 马赛克，`B` 模糊。机密信息请完全覆盖并检查输出。模糊和马赛克可能保留可辨认的细节。
- **滚动长截图**　选择「长截图」，框选固定区域，向下慢慢滚动，每次保留部分相同内容。插件检测重叠并拼接新内容。遇到重复纹理、动画或滚动过快时，暂停并检查结果。也可以在最近截图中依次勾选图片，按选择顺序横拼或竖拼。
- **美化**　按 `G` [实时预览成品](docs/examples/frame.zh-Hans.png)，挑选渐变、纯色或透明背景，调节留白、圆角和阴影。只在勾选「保存为默认样式」后用于往后的新截图。打开历史图片和贴图再编辑时默认不重复加框。
- **输出**　`Enter` 复制，`F3` 贴图，`F2` 提问，`Ctrl/⌘+S` 快速保存，加 `Shift` 另存为，`F4` 隐藏工具栏。支持 PNG、JPEG、WebP，默认保存在系统图片目录的 `Framelet` 子目录。文件名支持 `{date}`、`{time}`、`{width}`、`{height}`，重名会自动编号。

### 贴图与历史粘贴

从冻结画面贴图时默认还原选区位置和显示大小。其他贴图与剪贴板历史列表在系统允许时跟随指针，可分别改为当前屏幕居中或主屏居中。

拖动贴图移动，滚轮缩放，按住 `Ctrl/⌘` 滚动调整透明度。双击默认缩成小图。`1` `2` 旋转，`3` `4` 翻转，`0` 还原，`L` 锁定，`T` 切换置顶，`P` 开启鼠标穿透。可在 **帧贴 → 贴图** 恢复操作。`Space` 重新标注，`A` 提问，`C` 复制，`Esc` 关闭菜单或贴图。

历史列表支持按内容类型筛选和搜索。用 `F4` [预览图片、长文本或颜色](docs/examples/look.zh-Hans.png)，用 `↑` `↓` 连续查看。`Ctrl/⌘+S` 收藏当前条目，点星标筛选。收藏不会延长保留时间，删除或清空记录时同步移除。`Ctrl/⌘+1…9` 直接选取前九项，`Shift+Enter` 临时切换粘贴和贴图，`Ctrl/⌘+C` 只复制，`Esc` 清除搜索或退出。粘贴会将所选图片或纯文本写入系统剪贴板。自动粘贴要求能够确认原目标，失败时请回到输入位置，按 `Ctrl/⌘+V`。从工作台启动的列表没有外部输入目标。

### 问 EveryWhere

先在 EveryWhere 配置支持图像的助手。若当前聊天助手只接受文字，可在系统助手中明确指定支持图片的「图像理解」助手。预览会显示本次实际使用的助手。可以让助手解释截图、提取文字、翻译、整理表格、排查问题、总结内容，或使用自定义问题。设置支持翻译目标语言、补充指令、图片最长边、默认模板及 `{language}`、`{width}`、`{height}` 占位符。识字和翻译使用助手模型，费用与数据处理方式由所选服务决定。

「发送」使用 EveryWhere 图像理解接口，直接提供图片像素和本次问题，不需要模型调用文件工具，也不会附带其他聊天消息。在聊天窗口可停止请求，回答会写回所选对话。默认使用临时对话，也可指定新对话或当前对话。打开预览不会发送图片。选择新建草稿可继续编辑，关闭直接发送后只提供草稿路径。复制、贴图、导出和 AI 预览共用裁剪和标注结果。交给助手的图片可进一步缩小。

## 权限与隐私

- **macOS**　为 EveryWhere 允许屏幕录制。窗口或控件识别、自动粘贴可能需要辅助功能权限。若 F1 至 F3 仍控制亮度或调度中心，试用 `Fn`，或在键盘设置里将功能键用作标准功能键。
- **Windows**　快捷键可能已被其他软件占用。不同权限级别的窗口可能无法自动粘贴。工作台中可查看注册结果、修改组合键。
- **Linux**　X11 依赖桌面与系统库。Wayland 的全局快捷键和截图受桌面门户支持与授权限制，自动粘贴退回手动操作。无法固定区域时使用宿主选区或手动拼图。
- **剪贴板**　默认记录启用之后复制的图片与文字，在内存中最多保留 50 条、48 MiB、4 小时，达到任一限制即淘汰旧项。可以暂停、分类关闭、单条删除或清空。隐私标记和敏感文本过滤无法识别所有密码或验证码，处理机密信息前请暂停。显式按 F3 仍会读取当前剪贴板。
- **最近截图**　默认最多 16 张、80 MiB，仅在内存中。单独开启磁盘历史才会把完成的 PNG 留在模组数据目录。清空帧贴历史不会清除系统剪贴板、已导出的文件或 EveryWhere 对话附件。

## 开发与验证

需要 .NET 11 SDK 和兼容的 EveryWhere 桌面版。复制 `Everywhere.local.props.example` 为 `Everywhere.local.props`，将 `EverywhereHost` 设为 macOS 应用包或 Windows、Linux 中包含 `mod-host.json` 的目录，也可直接指定路径。

```sh
dotnet build Framelet.csproj -c Release -t:EverywherePack -warnaserror -p:EverywhereHost="/path/to/Everywhere"
./proof.sh --integration --bundle
./proof.sh --examples
python3 -m unittest discover -s tests/automation -v
```

安装包位于 `bin/Release/net11.0/`，验证截图位于 `proof-out/`。`--examples` 仅更新双语示例。隔离测试使用合成素材与受控聊天入口，不操作个人剪贴板、注册系统快捷键或向真实模型发送请求。发布流程请看[发布说明](docs/releasing.md)，美术素材与生成提示词见[设计记录](docs/artwork.md)。

帧贴是独立项目，采用 [Apache-2.0](LICENSE) 许可。交互参考 [iShot](https://www.better365.cn/ishot.html) 与 [Snipaste](https://www.snipaste.com/)，模组组织方式参考 [Context Insight](https://github.com/Posyra/context-insight)。详见 [NOTICE](NOTICE)。
