# 帧贴协作规范

本仓库维护 EveryWhere 模组 `posyra.framelet`，作者为 [Posyra](https://github.com/Posyra)。开始前运行 `git status --short --branch`，阅读当前宿主契约、实现和相关验证。保留其他协作者的工作，用户明确指定的范围、提交方式和交付要求优先。

## Git 提交

每完成一个可以独立验证的模块，运行对应检查并立即提交。按路径暂存，先核对 `git diff --check`、`git diff --cached --check` 和 `git diff --cached`。不改写公开历史。根据用户要求推送已验证的提交。使用 `emoji type(英文小写模块): 中文变更说明`，例如 `✨ feat(editor): 支持框选后移动标注`。可用类型包括 ✨ feat、🐛 fix、📝 docs、✅ test、🔧 chore、⚡ perf、🎨 style、♻️ refactor、🔒 security 和 🚀 deploy。

## 实现边界

- 使用 .NET 11、Everywhere Modding SDK 和宿主已有依赖。新依赖先说明用途并征得同意。本机路径放入被忽略的 `Everywhere.local.props`。根命名空间 `Posyra.Framelet`，运行时通过 `IModContext` 确认 ID 和数据目录。
- `Core` 负责像素几何、绘制、编辑状态和拼接。`Platform` 负责系统快捷键，`Services` 接入宿主截屏、存储、剪贴板和聊天。`Ui` 提供共用控件，`Views` 提供编辑器、贴图和主页面，`Mod` 负责注册与逆序清理。
- 不改写宿主快捷键、其他模组或未提交的聊天草稿。只有明确的用户动作才能将图片交给聊天或写入外部文件。预览、剪贴板、历史、导出和 AI 共用裁剪与标注渲染路径。日志、仓库和测试截图不得含真实桌面、对话、凭证、个人路径或用户图片。
- UI 操作留在 Avalonia 线程，耗时任务支持取消，退出时释放系统注册、窗口、位图、订阅和计时器。优先使用公开宿主契约。英文注释，中英文界面与说明同步维护，检查深浅色、缩放、窄窗口、键盘和输入法。

## 验证和发布

开发时运行 `./build.sh Release -t:EverywherePack -warnaserror`、`./proof.sh --integration --bundle`。需要刷新文档示例时用 `./proof.sh --examples`，检查生成的中英文 PNG。通过隔离配置与合成素材覆盖像素边界、快捷键、隐私、真实控件渲染和包的装卸。检查 `proof-out/` 的实际结果。报告未验证的平台及路径。

更新正式版本时先核对 `main` 和远端标签，运行 `python3 -m build.version bump patch`（或指定更高版本），审阅 `CHANGELOG.md`。运行 `python3 -m unittest discover -s tests/automation -v` 和 `python3 -m build.ci`。版本提交只含 `Framelet.csproj` 与更新日志，标题为 `🚀 deploy(release): 发布帧贴 vX.Y.Z`。用户要求发布时推送到 `origin/main`，跟进自动化检查、标签、通用 ZIP 与 SHA-256，不覆盖已发布版本。
