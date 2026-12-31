<picture>
  <source media="(prefers-color-scheme: dark)" srcset="docs/images/intro-dark.png">
  <img src="docs/images/intro.png" width="100%" alt="Framelet for Everywhere. A kitten in a mint scarf holds a snapshot of a coastal tram.">
</picture>

# Framelet

By [Posyra](https://github.com/Posyra)　·　English　·　[简体中文](README.zh-Hans.md)　·　For macOS, Windows and Linux

**Circle a detail, keep it beside your work or ask Everywhere about it.** How would you crop a portrait poster without losing the tram or the lighthouse? Press `F1` to select the scene and draw an arrow. Press `V` to drag its tip, then `F2` to choose an assistant and ask with the marked image.

<a href="https://everywhere.sylinko.com/mods/install/posyra.framelet">
  <picture>
    <source media="(prefers-color-scheme: dark)" srcset="https://everywhere.sylinko.com/badges/mod.svg?theme=dark&amp;lang=en" />
    <img alt="Install in Everywhere" src="https://everywhere.sylinko.com/badges/mod.svg?theme=light&amp;lang=en" height="42" />
  </picture>
</a>
<a href="https://everywhere.sylinko.com/mods/add-source?url=https%3A%2F%2Fraw.githubusercontent.com%2FPosyra%2Fchatlet%2Fmod-source%2Findex.json&amp;id=posyra.mods">
  <picture>
    <source media="(prefers-color-scheme: dark)" srcset="https://everywhere.sylinko.com/badges/source.svg?theme=dark&amp;lang=en" />
    <img alt="Add the Posyra source to Everywhere" src="https://everywhere.sylinko.com/badges/source.svg?theme=light&amp;lang=en" height="42" />
  </picture>
</a>

[Official listing](https://everywhere.sylinko.com/mods/open/posyra.framelet)　·　[Install from the author’s source](https://everywhere.sylinko.com/mods/install/posyra.framelet?sourceUrl=https%3A%2F%2Fraw.githubusercontent.com%2FPosyra%2Fchatlet%2Fmod-source%2Findex.json)　·　[Source details](https://everywhere.sylinko.com/mods/open/posyra.framelet?sourceUrl=https%3A%2F%2Fraw.githubusercontent.com%2FPosyra%2Fchatlet%2Fmod-source%2Findex.json)　·　[Signed index](https://raw.githubusercontent.com/Posyra/chatlet/mod-source/index.json)

The install badge opens the official Everywhere registry. The optional subscription badge adds the author’s signed source `posyra.mods`. Review the mod and source in the app before confirming. Older clients can import a ZIP.

[**Download**](https://github.com/Posyra/framelet/releases/latest)　·　[Changelog](CHANGELOG.md)　·　[Builds](https://github.com/Posyra/framelet/actions/workflows/release.yml)　·　[Verify a download](docs/releasing.md#verify-a-download)　·　[Artwork](docs/artwork.md)

[Watch the 50-second walkthrough](docs/examples/walkthrough.zh-Hans.mp4)　·　Adjust an arrow, compare margins, explore the Ask menu, switch assistants, browse history, collapse a pin, align a seam and read a long page.

[![An arrow over the tram with editable endpoints and controls for reverse, duplicate and delete.](docs/images/editor.png)](docs/images/editor.png)

## Five shortcuts

| Default | What it does |
| --- | --- |
| `F1` | Freeze the whole display under the pointer, including system bars. Drag to capture, annotate or sample a pixel. |
| `F2` | Ask about a fresh or existing selection. Start with a [blank custom question](docs/examples/ask-empty.png) and select an assistant. |
| `F3` | Pin the **current clipboard** image, text or color directly. In the editor, pin the current selection. |
| `Shift+F3` | **Pin from history**. Choose a previous item and keep the clipboard unchanged by default. |
| `Ctrl+Shift+V` or `⌘⇧V` on Mac | **Paste from history**. While typing, search, choose with `↑` `↓` and press `Enter` to paste back into the original field. |

Open **Framelet → Shortcuts** in the sidebar to check the active bindings. Reassign keys in **Mods → Framelet → Settings**, or clear a binding to disable it. You can also bind repeat area, scrolling capture and toggle all pins. If you use `Ctrl+Shift+V` for plain-text paste in another app, try `Ctrl+Alt+V` for history.

## From a selection to an answer

Open any image for details. These are real controls in the isolated Everywhere host. The illustration, assistants, prompts and clipboard items are fixtures. The installed **Mods → Framelet → Overview** gallery also works offline.

| [![Workspace with six recent captures](docs/images/home.png)](docs/images/home.png) | [![Loupe and pixel coordinates](docs/images/select.png)](docs/images/select.png) |
| --- | --- |
| **Workspace** · Start a timed capture, repeat a region or combine images. | **Selection** · Inspect pixels and press `C` for HEX or RGB. |
| [![The Ask menu with Translate highlighted](docs/examples/ask-menu.png)](docs/examples/ask-menu.png) | [![Review a poster question with the annotated image](docs/images/ask.png)](docs/images/ask.png) |
| **Ask** · Hover or click, then choose a preset to send the image. | **Custom** · Review the image, [change assistants](docs/examples/assistants.png), write a question or create a draft. |
| [![Floating pin menu and opacity slider](docs/images/pin.png)](docs/images/pin.png) | [![Choose a past image in the clipboard popup](docs/images/clipboard.png)](docs/images/clipboard.png) |
| **Pin** · Rotate, shrink or click through a reference. | **Clipboard** · Search, preview, favorite, paste or pin. |

## Attach from the right sidebar

Open the right sidebar in chat and choose **Framelet** on the [new tab page](docs/examples/sidebar-start.png). If another tab is open, click `+` first. Choose **Take a screenshot**, **Scrolling capture** or **Clipboard history**. Opening the tab alone never captures the screen or displays clipboard entries.

Keep the tab open in wide windows to add several items. In narrow windows the sidebar folds away to uncover the composer. Choosing a history item or pressing `Esc` returns you to the original draft with your selection intact.

[![Framelet capture and clipboard actions beside a chat draft](docs/examples/sidebar-attachments.png)](docs/examples/sidebar-attachments.png)

## Attach a screenshot to the current draft

Find **Framelet · Ask about a screenshot** in Extensions and pin it to the title bar if you like. For a draft in progress, open the composer’s [attachment menu](docs/examples/chat-attachments.png) and choose **Framelet · Capture and attach** or **Framelet · Stitch and attach**. Check the crop and redactions, then click **Attach** or press `Enter`. The draft keeps its text, strategy and existing attachments. Attaching leaves the clipboard alone and waits for you to send. If you switch chats, branches or edits, or reach the attachment limit, the image stays in the editor.

After a reply finishes, use the pin beside Copy to keep the final answer on your desktop. Disable **Show Framelet in chat** to remove the chat tools. Reply pins also require text pins and companion pins.

## Attach a saved item or recent clip

**Before updating**　Stars from 1.5.0 exist only in the running session. Save important items separately before updating. Favorites already saved by the 1.5.1 preview carry over.

Open the paperclip menu and choose **Framelet · Attach from history**. Search or select the star to filter favorites. Click an entry or press `Enter`. Text and colors become removable mod attachments. Images use the native picture preview. Chatlet 1.3 and later also offer this action under `+`.

Attaching preserves the system clipboard and the current draft. The same item is added only once. Switching conversations, branches or edits cancels the handoff. Turn off clipboard history to hide this action.

**Review before sending.** Everywhere saves the full selected text with the draft. The sent message keeps its own snapshot even after you unstar, remove the source entry or disable Framelet. Keep passwords and verification codes out of your attachments.

In a new chat, take a screenshot or attach a history item from the actions below the starter cards. Both actions also remain available in the paperclip menu.

See the [history picker](docs/examples/attach-history.png) and [draft with attachments](docs/examples/chat-history-attachments.png).

## Keep the answer beside the image

Enable [Chatlet 1.2 or later](https://github.com/Posyra/chatlet), press `F2` and ask about a selection. Follow up in the bubble or send the image to a draft first. **Show questions and drafts in** can follow separate Chatlet rules or always open a bubble, a capsule or full chat. Full chat remains available without Chatlet.

[![A screenshot question, an answer ready to pin and a follow-up draft in Chatlet](docs/examples/chatlet.png)](docs/examples/chatlet.png)

- Use Chatlet’s attachment menu to ask about a screenshot, annotate or stitch and attach directly to the draft, edit a clipboard image or repeat a region. Screenshots now include the visible bubble or capsule. Upgrading from 1.4.0 resets **Temporarily hide Chatlet during capture** once. Turn it back on in Framelet settings to exclude conversations.
- Click the pin under a reply to keep the final text on your desktop. With [Context Insight 1.4 or later](https://github.com/Posyra/context-insight), pin a usage snapshot from the inspector. Neither action changes the clipboard.
- Configure Chatlet actions, companion pins and capture visibility separately. Pinning a reading or reply also requires text pins.

## Install

Each mod works on its own. For all three integrations on Canary 46, use Context Insight 1.6.0, Framelet 1.8.0 and Chatlet 1.4.0 together.

1. Requires [Everywhere desktop](https://github.com/Sylinko/Everywhere) `>=1.0.0-canary.20261231.46` and `<2.0.0`. Enable the bundled `everywhere.api` 1.2 or newer within 1.x. On Canary 40 or 41, keep [1.4.2](https://github.com/Posyra/framelet/releases/tag/v1.4.2) until you upgrade Everywhere. On Canary 42 or 43, keep [1.5.0](https://github.com/Posyra/framelet/releases/tag/v1.5.0). On Canary 44 or 45, keep [1.7.0](https://github.com/Posyra/framelet/releases/tag/v1.7.0).
2. Download `posyra.framelet-X.Y.Z.zip` under **Assets** in [Releases](https://github.com/Posyra/framelet/releases/latest). macOS, Windows and Linux share the same ZIP. The `.sha256` file verifies it. GitHub’s *Source code* files contain the project sources.
3. In Everywhere, open **Mods → More (…) → Import package (.zip)**. Choose the ZIP without extracting it and enable Framelet. Review permissions and history preferences below before your first capture.
4. Open **Framelet** from the sidebar. The workspace keeps the main actions accessible even when shortcuts are unavailable. To update, confirm the mod ID `posyra.framelet` and import the newer package.

## From capture to handoff

### Choose colors and motion

Framelet follows Everywhere’s light, dark and accent changes live, including the selection border and loupe. Annotations and exported pixels keep their original colors. The first dot restores the client accent. The next four choose mint, sky, iris or peach. The old default of automatic brightness with Mint migrates once. Choose Mint again to keep it. The adjacent button cycles through light, dark and the Everywhere theme. In narrow windows use **Mods → Framelet → Settings → Appearance and motion**. Motion follows Everywhere’s reduced motion setting, including changes to the system preference when Everywhere follows the OS. Choose Full, Fades only or Off to override it for Framelet. Capture pixels stay still while the interface moves.

### Select, annotate and stitch

- **Select** a region on the display under the pointer. Drag its handles to refine the crop, press `W` for window selection, `D` for element selection or `Ctrl/⌘+A` for the whole image. The workspace also offers full display, the native picker, a timer and repeat area. The initial 100% view matches the desktop footprint. Press `0` to reset after zooming in.
- **Multiple displays** · Other displays receive a dim overlay by default. Click another screen before drawing to capture that screen instead. This is optional and each selection stays on one screen. If the active monitor disconnects, your crop and annotations move into an ordinary editor window.
- **Move controls** by dragging the top logo or the toolbar grip. Double-click to reset. Set the annotation bar to follow the selection or stay at the top or bottom. Press `F5` to toggle composition guides. Lens magnification is adjustable from 5× to 18×. Guides and controls stay out of the export.
- **Mark up** with `R` rectangle, `O` ellipse, `A` arrow, `L` line, `P` pen, `H` highlighter, `T` text, `N` numbered step, `S` spotlight or `U` pixel ruler. Press `I` to sample ink, `[` and `]` to adjust size.
- **Edit a mark** with `V`. Click the object, drag its body or pull a handle. Hold `Shift` to constrain proportions or direction. Drag either endpoint of a line or arrow. `X` reverses an arrow. Double-click a label to edit. Use `Ctrl/⌘+D` to duplicate, `Delete` or `Backspace` to remove and the arrow keys to nudge. `Shift` increases the step. Hold `Alt` to move the crop through a mark. `E` erases a mark and `Ctrl/⌘+Z` undoes. Add `Shift` to redo.
- **Review before sharing.** `K` applies an opaque cover. Extend it over the entire sensitive area and inspect the result. `M` mosaic and `B` blur can leave recognizable information.
- **Corners, margins and shadows.** New captures have 32 px corners, [automatic transparent margins and a soft shadow](docs/examples/margins.png). The added space sits outside the selection. A long page uses its short side to keep margins balanced. PNG and WebP preserve transparency. JPEG uses a white background.
- **Press `G`** for a [live preview](docs/examples/frame.png). Click *Auto* to fit the margin or drag its slider to set a fixed width. Turning on the shadow enables margins. Setting the margin to zero removes the shadow. Choose *Original* and apply to keep just the marked crop. Select *Use as default* to remember the result or adjust each effect in **Mods → Framelet → Settings → Presentation**. Reopening a pin or recent capture leaves its existing frame alone.
- **Finish** with `Enter` to copy, `F3` to pin, `F2` to ask, `Ctrl/⌘+S` to save or `Ctrl/⌘+Shift+S` to save as. `F4` hides the toolbar. Export PNG, JPEG or WebP to the `Framelet` folder in Pictures or a folder you choose. Filenames support `{date}`, `{time}`, `{width}` and `{height}`. A numeric suffix keeps existing files intact.

### Capture a scrolling page

1. Choose Scroll in the workspace or press `J` before or after selecting a region. You can start with annotations in place. Scroll up or down, keeping some overlap between views.
2. **Watch the thumbnail.** Click it to expand or collapse. As the page grows, a close-up shows the newest section beside the full page. Drag the dimensions or status line to move the toolbar and double-click to reset it. Capture pauses during a drag and resumes on release. Hover over a button for a hint in the same bar.
3. **Scroll between fixed panels.** Framelet follows moving details, uses small identifiers to match similar rows and avoids fixed or frosted edges. Each static side panel appears once, with quiet space extended between its controls. You can turn off side filling, live preview or adaptive sampling separately.
4. **Recover a seam.** Repeated code and tables are checked against distinctive words and numbers. Joins favor clear gaps between lines away from floating buttons and sticky footers. Blank pages, identical rows or a jump over a whole screen can leave no shared anchor. Scroll back a little and matching resumes when overlap returns. Pause to step through captures, fine-tune the seam with the slider and `−` `+` buttons, or undo the last join. If live capture fails, use the system picker to add an equally sized area.
5. **Press `F1` to finish.** Automatic capture checks the final scroll position. Adaptive capture takes closer samples as scrolling accelerates. If the last screen cannot be joined, capture pauses. Scroll back and resume, or press **F1** again to keep just the verified portion. You can stop assembly without losing the joined sections. The first frame’s marks remain editable.
6. **Press `W` to fit the width.** Use the wheel, the right-hand slider or `Page Up` / `Page Down` to read. `Home` and `End` jump to the first and last rows. `0` shows the whole page. Very tall pages open at full width automatically. Switching views preserves the crop and original pixels.

| [![The full page and a sharp detail of its advancing edge](docs/examples/scroll.png)](docs/examples/scroll.png) | [![The seam control with two guides](docs/examples/seam.png)](docs/examples/seam.png) |
| --- | --- |
| **During capture**　[Collapse the toolbar](docs/examples/scroll-small.png) to free up space. | **While paused**　Check the seam between the two guides. |
| [![A 3840 × 12374 page centered at 4% zoom](docs/examples/scroll-overview.png)](docs/examples/scroll-overview.png) | [![Reading the tram image with the slider on the right](docs/examples/scroll-reader.png)](docs/examples/scroll-reader.png) |
| **Whole page**　Both ends fit between the toolbars and the crop handles disappear. | **Fit width**　Drag the right-hand slider to inspect any section. |

**Saving long pages.** Framelet no longer cuts off a capture at a fixed sample count, edge length or pixel count. Large images use private temporary files that are released after use. Available storage, memory and image formats still matter. Save a full-size PNG with `Ctrl/⌘+S` and reopen it in Framelet. Quick save switches to PNG when the selected JPEG or WebP format cannot hold the full page. Press `Esc` during rendering to stop and keep editing. Clipboards, history, image viewers and assistants have their own limits. The history budget never truncates a saved file.

To combine existing images, select them in Recents and join them horizontally or vertically in that order.

### Pins and clipboard history

A pin from a frozen selection opens in its original position at the same apparent size by default. Other pins and the clipboard picker open near the pointer when the OS supplies its location. Each can be centered on the current or primary display instead.

Drag to move a pin, scroll to zoom or hold `Ctrl/⌘` while scrolling to adjust opacity. Press `M` or double-click to switch to a thumbnail. Reverse a resize at any time. Zoom follows the pointer. Right-click to adjust picture opacity while the controls remain fully visible. Small pins open the menu beside the image. Keys `1` and `2` rotate, `3` and `4` flip, `0` resets, `L` locks, `T` toggles topmost and `P` enables click-through. Recover a click-through window in **Framelet → Pins**. Press `Space` to edit, `A` to ask, `C` to copy and `Esc` to close the menu or pin.

**Compact popup** · The default 376 × 373 panel shows seven rows. Click outside or switch apps to dismiss without choosing anything. Drag the logo to reposition. Hover a row to star, copy or delete. Use `Ctrl/⌘+E` or the expand button to [switch to details](docs/examples/detailed.png) with your search and selection intact. Under **Mods → Framelet → Settings → Clipboard history** you can disable outside dismissal, open details by default, adjust density or set a popup width of 320–680 logical pixels and 4–14 rows. Presses are checked where they began. Moving out immediately after an inside click keeps the popup open.

**Hover to inspect an image.** In either list, pause over a picture to see a [larger preview](docs/examples/hover.png) beside the picker. A thumbnail appears first, then sharpens in the background. The original proportions and dimensions stay visible. Even tall captures use a bounded preview. Move away, scroll or type to dismiss it. Search focus and selection stay put.

**Save a favorite.** Press `Ctrl+S` (`⌘S` on Mac) in the picker or click the star beside an entry. A filled star means Framelet saved the text, color or full image to disk. After restarting your computer, use the star filter in the picker or **Clipboard → Saved** in the workspace to [see your favorites](docs/examples/favorites.png). Restoring favorites leaves the system clipboard untouched.

**Manage favorites.** Favorites never expire. Clearing history removes only unstarred items. Click the filled star again to delete the saved copy. The entry stays in memory if it still fits the ordinary history limits. Click `×` to remove both copies. Turning off history, excluding a type or enabling sensitive text filtering hides affected favorites until your settings allow them again.

**Find and select.** Filter history by type, or search as you type. Press `F4` to [preview an image, long note or color](docs/examples/look.png). Browse with `↑` `↓`. `Ctrl/⌘+1…9` picks a result directly, `Shift+Enter` reverses the paste/pin action once, `Ctrl/⌘+C` copies only and `Esc` clears the search or closes the list.

**Paste back into the original field.** Open history with the shortcut while typing. On supported macOS and Windows desktops, the original app stays in front. The picker closes immediately on selection. Framelet writes the selected plain text or image, waits for modifiers to be released and verifies the target and clipboard before one paste. A busy clipboard gets a short retry. Enter still confirms IME candidates while composing.

In Everywhere chat and the Chatlet bubble, pasted text replaces the original selection in one undo step. Pasting an image adds it to the current draft and keeps the text intact. Framelet tells you if the draft is full, the image is already attached or the text is too long. Switching chats, moving the caret or replacing the clipboard contents cancels the pending paste.

If focus changes or the OS blocks paste, use `Ctrl/⌘+V` in the intended field. If another app has already changed the clipboard, Framelet leaves its newer contents intact and stops automatic paste. Opening history from the workspace offers copy or pin only.

### Ask Everywhere

After selecting or marking an area, hover over or click **Ask** on the toolbar. The menu shows the action and destination. Choose **Explain**, **Read text**, **Translate**, **Table**, **Diagnose** or **Summarize** to send the finished image with that prompt. Translate uses the language shown in the menu. All presets include your extra instructions.

Opening the menu never sends the image. After clicking Ask, use `↑` or `↓` to select, `Enter` to confirm and `Esc` to close. If direct sending is off or an image assistant is unavailable, the menu says **Draft only**. Choosing a preset then creates a draft for review in chat.

Choose **Custom** to inspect the image, write a question or change the assistant or destination. **F2** opens the editor directly and uses your default recipe for a new image.

In the question field, press **Tab** for the [next recipe](docs/examples/ask-tab.png) or **Shift+Tab** for the previous one. Type to replace the selected text, or press **F6** to move between sections. Each recipe keeps its own edits. Return to the same image to keep writing. Click the preview to enlarge it, or use the thumbnail beside the assistant on narrow screens. `Esc` steps back. After confirming any IME candidates, press **Enter** to send or **Shift+Enter** for a new line. **Ctrl/⌘+Enter** still works. With direct sending unavailable, Enter creates a draft for review.

[Select the assistant name](docs/examples/assistants.png) to search by assistant or model. Use the arrow keys and `Enter` to choose. Both presets and custom questions follow the destination. **Current chat** uses the assistant saved for that conversation, falling back to the global default if unavailable. New saved and temporary chats use the global default.

For a text-only assistant, configure Image Understanding in Everywhere. A different assistant chosen in the question editor or through Image Understanding applies only to this image. Follow-ups use the conversation’s usual assistant. Before sending, Framelet rechecks the assistant, model, endpoint, account reference, conversation and current branch. If the destination changed, reopen Ask. Drafts follow the assistant in the destination chat.

**Send** delivers the annotated selection and question through Everywhere’s native chat. Stop generation, continue the conversation and keep your existing draft. Host tool permissions and usage reporting still apply. Preview, copy and pin never send the image. Image size limits can reduce the resolution.

A new temporary chat is the default. **Current chat** shares the branch history selected by Everywhere, including supported reasoning context, with the chosen assistant. Visible reasoning and answers are stored separately. While Framelet is enabled, vision follow-ups can include recent images sent directly from Framelet in this branch. **Previous Framelet images for follow-ups** defaults to 2. Choose 0–4. At 0, earlier screenshots stay file references. Host compression, image offloading and model capabilities can limit reuse. Reasoning discarded by an older build cannot be recovered.

To supply pixels even with tools disabled, Framelet uses the host’s MonoMod library to extend `ChatHistoryBuilder.CaptureModelInputAsync` for marked direct-send images. Ordinary files and drafts retain native behavior. Disabling Framelet removes the hook. Draft handoff remains available if the interface is unavailable.

## Permissions and privacy

This independent community mod has no telemetry. It registers global shortcuts, reads screen pixels and pointer position during captures, and verifies the target and clipboard before issuing a paste shortcut to external apps. Clipboard history starts enabled and can be paused or disabled. Image import and export use the files you choose. Large images can use temporary storage. Clicking a reply pin reads the selected final answer from the active conversation. Choosing a direct-send preset or sending from the question editor shares the image and question with the selected model provider through Everywhere.

- **macOS** · Allow screen recording for Everywhere. Window or element selection and automatic paste may require Accessibility. If the top row adjusts brightness or opens Mission Control, hold `Fn` or enable standard function keys in keyboard settings.
- **Windows** · Another app may already own a shortcut. Different privilege levels may prevent automatic paste. Check registration status and rebind keys from the workspace.
- **Linux** · X11 availability depends on system libraries and the desktop. Wayland global shortcuts and capture depend on desktop portals and approval. Paste manually on Wayland. Use the host picker or manual stitching when a fixed region is unavailable.
- **Clipboard** · Unstarred entries stay in memory for up to 50 items, 48 MiB or four hours by default. Favorites are exempt from these limits. Framelet stores them as unencrypted UTF-8 text or PNG files in `clipboard-favorites` under the mod data directory. Avoid starring secrets. Privacy filters can miss passwords and codes, so pause before copying sensitive data. An explicit F3 still reads the current clipboard.
- **Recent captures** · Up to 16 images and 80 MiB in memory by default. Optional disk history stores flattened PNGs in the mod’s data folder. Clearing Framelet history leaves the system clipboard, exported files and Everywhere attachments alone.

## Build and verify

Builds use .NET 11 and `Everywhere.Modding.Sdk 1.0.0-beta.5`. CI generates a V2 repository index with the SDK’s `build-index` and checks it against the ZIP. The Linux build job attests the release archive. Windows and macOS verify the same file.

Copy `Everywhere.local.props.example` to `Everywhere.local.props` and set `EverywhereHost` to the macOS application bundle or the directory with `mod-host.json` on Windows or Linux. You can also supply it directly.

```sh
dotnet build Framelet.csproj -c Release -t:EverywherePack -warnaserror -p:EverywhereHost="/path/to/Everywhere"
./proof.sh --integration --bundle
./proof.sh --stitch-stress
./proof.sh --examples
python3 -m unittest discover -s tests/automation -v
```

`./proof.sh --chat-scroll` exercises mixed scripts, repeated tables, jump buttons, manual corrections and glyph boundaries. `--stitch-stress` checks all pixels in 672 synthetic page sequences, covering 3,360 seams with variable steps, text, sidebars and blurred footers.

The ZIP lands in `bin/Release/net11.0/`. Proof renders go to `proof-out/`. `--examples` refreshes only the bilingual examples. Isolated tests use synthetic inputs and a controlled chat handoff. They leave your personal clipboard, system shortcuts and model provider untouched. See the [release guide](docs/releasing.md) and [artwork and prompts](docs/artwork.md).

Framelet is an independent mod licensed under [Apache-2.0](LICENSE). Interaction references include [iShot](https://www.better365.cn/ishot.html) and [Snipaste](https://www.snipaste.com/). Project conventions and parts of the tooling come from [Context Insight](https://github.com/Posyra/context-insight). See [NOTICE](NOTICE).
