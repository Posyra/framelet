<picture>
  <source media="(prefers-color-scheme: dark)" srcset="docs/images/intro-dark.png">
  <img src="docs/images/intro.png" width="100%" alt="Framelet for EveryWhere, a coastal tram postcard pinned inside a viewfinder">
</picture>

# Framelet

By [Posyra](https://github.com/Posyra)　·　English / [简体中文](README.zh-Hans.md)

**Capture a detail, keep it in sight, or ask EveryWhere about it.** Circle the tram in a photo, mark the coastline and ask how to fit both into a portrait poster. Pin the reference beside your canvas. Bring back the color or sentence you copied three steps ago without leaving the document.

[**Download Framelet**](https://github.com/Posyra/framelet/releases/latest)　·　[Release notes](https://github.com/Posyra/framelet/releases)　·　[Platform checks](https://github.com/Posyra/framelet/actions/workflows/release.yml)　·　[Verify a download](docs/releasing.md#verify-a-download)

[Watch a 24-second walkthrough](docs/examples/walkthrough.zh-Hans.mp4) · Workspace, annotations, image questions, clipboard history and translucent pins. The demo uses the Chinese interface.

## Five shortcuts

| Default | What it does |
| --- | --- |
| `F1` | Freeze the whole display under the pointer, including system bars. Drag to capture, annotate or sample a pixel. |
| `F2` | Select an area to ask about, or use the selection already in the editor. Inspect the image and edit the prompt before sending. |
| `F3` | Pin the **current clipboard** image, text or color directly. In the editor, pin the current selection. |
| `Shift+F3` | **Pin from history**. Choose a previous item and keep the clipboard unchanged by default. |
| `Ctrl+Shift+V` or `⌘⇧V` on Mac | **Paste from history**. While typing, search, choose with `↑` `↓` and press `Enter` to paste back into the original field. |

Open **Framelet → Shortcuts** in the sidebar to check the active bindings. Reassign keys in **Mods → Framelet → Settings**, or clear a binding to disable it. You can also bind repeat area, scrolling capture and toggle all pins. If you use `Ctrl+Shift+V` for plain-text paste in another app, try `Ctrl+Alt+V` for history.

## See it in use

Click any screenshot to enlarge it. With the mod enabled, the same gallery is available offline in **Mods → Framelet → Overview**. The isolated EveryWhere host renders the actual controls using a synthetic photograph, question, assistant name and clipboard entries.

| [![Workspace and recent captures](docs/images/home.png)](docs/images/home.png) | [![Loupe with crosshair and pixel location](docs/images/select.png)](docs/images/select.png) |
| --- | --- |
| **Workspace** · Open a file, start a timer, join images or revisit a capture. | **Pixel loupe** · Inspect the original pixels. Press `C` to copy HEX or RGB. |
| [![Box, number, caption and arrow on a tram](docs/images/editor.png)](docs/images/editor.png) | [![Preview of an annotated image with an editable question](docs/images/ask.png)](docs/images/ask.png) |
| **Annotate** · Move the crop, label a step or cover a sensitive detail. | **Ask EveryWhere** · Check the image, then send or prepare a new draft. |
| [![Floating pin and context menu](docs/images/pin.png)](docs/images/pin.png) | [![Selecting a past clipboard item](docs/images/clipboard.png)](docs/images/clipboard.png) |
| **Floating pins** · Keep a reference visible, change its opacity or rotate it. | **Clipboard** · Find text, colors or image dimensions. Switch between paste and pin. |

## Install

1. Use a compatible [Everywhere desktop build](https://github.com/Sylinko/Everywhere). The declared host range runs from `1.0.0-canary.20261213.39` through `1.0.0`.
2. Download `posyra.framelet-X.Y.Z.zip` under **Assets** in [Releases](https://github.com/Posyra/framelet/releases/latest). macOS, Windows and Linux share the same ZIP. The `.sha256` file verifies it. GitHub’s *Source code* files contain the project sources.
3. In EveryWhere, open **Mods → More (…) → Import package (.zip)**. Choose the ZIP without extracting it and enable Framelet. Review permissions and history preferences below before your first capture.
4. Open **Framelet** from the sidebar. The workspace keeps the main actions accessible even when shortcuts are unavailable. To update, confirm the mod ID `posyra.framelet` and import the newer package.

## From capture to handoff

### Choose colors and motion

Use the four dots in the workspace to switch between fresh mint, morning sky, soft iris and peach blossom. The adjacent button cycles through light, dark and the EveryWhere theme. In narrow windows use **Mods → Framelet → Settings → Appearance and motion**. System motion respects reduced motion on Mac and Windows. Choose fades only or turn motion off entirely. Capture pixels stay still while the interface moves.

### Select, annotate and stitch

- **Select** a region on the display under the pointer. Drag its handles to refine the crop, press `W` for window selection, `D` for element selection or `Ctrl/⌘+A` for the whole image. The workspace also offers full display, the native picker, a timer and repeat area. The initial 100% view matches the desktop footprint. Press `0` to reset after zooming in.
- **Multiple displays** · Other displays receive a dim overlay by default. Click another screen before drawing to capture that screen instead. This is optional and each selection stays on one screen. If the active monitor disconnects, your crop and annotations move into an ordinary editor window.
- **Move controls** by dragging the top logo or the toolbar grip. Double-click to reset. Set the annotation bar to follow the selection or stay at the top or bottom. Press `F5` to toggle composition guides. Lens magnification is adjustable from 5× to 18×. Guides and controls stay out of the export.
- **Mark up** with `R` rectangle, `O` ellipse, `A` arrow, `L` line, `P` pen, `H` highlighter, `T` text, `N` numbered step, `S` spotlight or `U` pixel ruler. Press `I` to sample ink, `[` and `]` to adjust size, `V` to select and move, `E` to erase, `Ctrl/⌘+Z` to undo and add `Shift` to redo.
- **Review before sharing.** `K` applies an opaque cover. Extend it over the entire sensitive area and inspect the result. `M` mosaic and `B` blur can leave recognizable information.
- **Scroll** by selecting a fixed region, then moving down slowly with some overlap between views. Framelet looks for shared rows and appends new content. Pause and check the result on repetitive pages, fast movement or animations. Alternatively, select images in Recents to join them across or down in selection order.
- **Frame** with `G` for a [live presentation preview](docs/examples/frame.png). Choose a gradient, solid color or transparency. Adjust padding, corners and shadow. Check *Use as default* to reuse the style for new captures. Reopening a pin or recent image leaves its existing frame alone.
- **Finish** with `Enter` to copy, `F3` to pin, `F2` to ask, `Ctrl/⌘+S` to save or `Ctrl/⌘+Shift+S` to save as. `F4` hides the toolbar. Export PNG, JPEG or WebP to the `Framelet` folder in Pictures or a folder you choose. Filenames support `{date}`, `{time}`, `{width}` and `{height}`. A numeric suffix keeps existing files intact.

### Pins and clipboard history

A pin from a frozen selection opens in its original position at the same apparent size by default. Other pins and the clipboard picker open near the pointer when the OS supplies its location. Each can be centered on the current or primary display instead.

Drag to move a pin, scroll to zoom or hold `Ctrl/⌘` while scrolling to adjust opacity. Double-click for a thumbnail by default. Right-click to adjust picture opacity while the controls remain fully visible. Small pins open the menu beside the image. Keys `1` and `2` rotate, `3` and `4` flip, `0` resets, `L` locks, `T` toggles topmost and `P` enables click-through. Recover a click-through window in **Framelet → Pins**. Press `Space` to edit, `A` to ask, `C` to copy and `Esc` to close the menu or pin.

**Compact popup** · The default 376 × 373 panel shows seven rows. Click outside or switch apps to dismiss without choosing anything. Drag the logo to reposition. Hover a row to star, copy or delete. Use `Ctrl/⌘+E` or the expand button to [switch to details](docs/examples/detailed.png) with your search and selection intact. Under **Mods → Framelet → Settings → Clipboard history** you can disable outside dismissal, open details by default, adjust density or set a popup width of 320–680 logical pixels and 4–14 rows.

Filter history by type, or search as you type. Press `F4` to [preview an image, long note or color](docs/examples/look.png). Browse with `↑` `↓`. Star an entry with `Ctrl/⌘+S` and use the star filter to find it again. A favorite still expires and disappears when you delete or clear its entry. `Ctrl/⌘+1…9` picks a result directly, `Shift+Enter` reverses the paste/pin action once, `Ctrl/⌘+C` copies only and `Esc` clears the search or closes the list. Selecting Paste writes the chosen plain text or image to the system clipboard. If the original target can’t be confirmed, return to it and press `Ctrl/⌘+V`. Opening the list from the workspace has no external paste target.

### Ask EveryWhere

Press `F2` for a side-by-side preview and editable question. Narrow windows put a thumbnail next to the assistant name. Click the preview to inspect it and press `Esc` to return one step at a time. `Ctrl/⌘+Enter` submits after input composition ends. Each recipe retains its edits while you work on the same image. Changing the exported image or closing the editor starts a fresh question.

Configure a vision-capable assistant in EveryWhere. For text-only chat models, explicitly assign a vision-capable assistant to Image Understanding under System Assistants. The preview names the assistant that will receive the image. Ask for an explanation, text extraction, translation, a table, troubleshooting, a summary or your own prompt. Set the target language, extra instructions, longest image edge and default recipe. Custom prompts understand `{language}`, `{width}` and `{height}`. Recognition and translation use the selected model. Its provider’s billing and data policies apply.

**Send** uses EveryWhere’s image analysis service to supply the actual pixels and this question without requiring a file tool or including other chat messages. Stop the request in chat. The answer appears in the chosen conversation. Start in a temporary chat by default, or choose a new or current conversation. Opening the preview sends nothing. Prepare a draft for further editing, or disable direct sending entirely. Copy, pin, export and preview share the same cropped, annotated image. The assistant can receive a smaller copy.

## Permissions and privacy

- **macOS** · Allow screen recording for EveryWhere. Window or element selection and automatic paste may require Accessibility. If the top row adjusts brightness or opens Mission Control, hold `Fn` or enable standard function keys in keyboard settings.
- **Windows** · Another app may already own a shortcut. Different privilege levels may prevent automatic paste. Check registration status and rebind keys from the workspace.
- **Linux** · X11 availability depends on system libraries and the desktop. Wayland global shortcuts and capture depend on desktop portals and approval. Paste manually on Wayland. Use the host picker or manual stitching when a fixed region is unavailable.
- **Clipboard** · By default, new text and images are kept in memory for up to 50 entries, 48 MiB or four hours, whichever limit comes first. Pause, exclude a type, remove individual items or clear everything. Privacy markers and text heuristics can miss passwords and codes. Pause before handling private data. An explicit F3 still reads the current clipboard.
- **Recent captures** · Up to 16 images and 80 MiB in memory by default. Optional disk history stores flattened PNGs in the mod’s data folder. Clearing Framelet history leaves the system clipboard, exported files and EveryWhere attachments alone.

## Build and verify

Use .NET 11 and a compatible EveryWhere desktop installation. Copy `Everywhere.local.props.example` to `Everywhere.local.props`. Set `EverywhereHost` to the macOS app bundle or the folder containing `mod-host.json` on Windows or Linux. Alternatively pass the path directly.

```sh
dotnet build Framelet.csproj -c Release -t:EverywherePack -warnaserror -p:EverywhereHost="/path/to/Everywhere"
./proof.sh --integration --bundle
./proof.sh --examples
python3 -m unittest discover -s tests/automation -v
```

The ZIP lands in `bin/Release/net11.0/`. Proof renders go to `proof-out/`. `--examples` refreshes only the bilingual examples. Isolated tests use synthetic inputs and a controlled chat handoff. They leave your personal clipboard, system shortcuts and model provider untouched. See the [release guide](docs/releasing.md) and [artwork and prompts](docs/artwork.md).

Framelet is an independent mod licensed under [Apache-2.0](LICENSE). Interaction references include [iShot](https://www.better365.cn/ishot.html) and [Snipaste](https://www.snipaste.com/). Project conventions and parts of the tooling come from [Context Insight](https://github.com/Posyra/context-insight). See [NOTICE](NOTICE).
