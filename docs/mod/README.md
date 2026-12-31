# Framelet

**From a small detail to a question.** An Everywhere mod by [Posyra](https://github.com/Posyra). Try drawing an arrow to the tram in the example above, then ask how to crop a portrait poster that keeps the coast in view.

Use Everywhere Canary 46 (`1.0.0-canary.20261231.46`) or a later 1.x build. Enable the bundled `everywhere.api` 1.2 or newer within 1.x. Keep 1.5.0 on Canary 42 or 43. On Canary 44 or 45, keep 1.7.0.

Each mod works on its own. For all three integrations on Canary 46, use Context Insight 1.6.0, Framelet 1.8.0 and Chatlet 1.4.0 together.

## Capture, adjust and pin

- **F1** freezes the full display under your pointer. Drag a region. Press **C** to sample a color, **F4** to put away the tools or **F5** to show a thirds grid. Press **Enter** to copy or **Esc** to go back one step.
- **V** selects a mark. Drag its body to move, pull a handle to resize or drag either end of an arrow to redirect it. **X** reverses an arrow. Double-click text to edit. Use **Delete** to remove, **Ctrl/⌘+D** to duplicate and **Ctrl/⌘+Z** to undo. Hold **Alt** to move the crop through a mark.
- **F3** pins the current clipboard image, text or color. Inside the editor it pins the selection. Use the wheel to zoom, right-click for more options or press **M** for a thumbnail. Recover hidden and click-through references in Pins.

## Ask Everywhere

After selecting or marking an area, hover over or click **Ask** on the toolbar. The menu shows the action and destination. Choose **Explain**, **Read text**, **Translate**, **Table**, **Diagnose** or **Summarize** to send the finished image with that prompt. Translate uses the language shown in the menu. All presets include your extra instructions.

Opening the menu never sends the image. After clicking Ask, use `↑` or `↓` to select, `Enter` to confirm and `Esc` to close. If direct sending is off or an image assistant is unavailable, the menu says **Draft only**. Choosing a preset then creates a draft for review in chat.

Choose **Custom** to inspect the image, write a question or change the assistant or destination. **F2** opens the editor directly and uses your default recipe for a new image.

In the question field, press **Tab** for the next recipe or **Shift+Tab** for the previous one. Type to replace the selected text, or press **F6** to move between sections. Click the assistant name to search for a different image-capable assistant for this send. Enlarge the preview to inspect it. After confirming any IME candidates, press **Enter** to send or **Shift+Enter** for a new line. **Ctrl/⌘+Enter** still works. With direct sending unavailable, Enter creates a draft for review.

**Current chat** uses the assistant saved for that conversation and shares the selected branch’s available history. If the saved assistant is unavailable, Everywhere uses the global default. New temporary and saved chats start empty and use the global default.

A different assistant chosen in the question editor or through Image Understanding applies only to this image. Follow-ups use the conversation’s usual assistant. Before sending, Framelet rechecks the assistant, model, endpoint, account reference, conversation and current branch. If the destination changed, reopen Ask. Drafts wait for your review.

Visible reasoning and answers are saved separately. While Framelet is enabled, vision follow-ups include up to two recent images sent directly from Framelet in this chat. Set **Previous Framelet images for follow-ups** to 0–4. With 0, earlier images remain file references.

## Attach from the right sidebar

Open the right sidebar in chat and choose **Framelet** on the new tab page. If another tab is open, click `+` first. Choose **Take a screenshot**, **Scrolling capture** or **Clipboard history**. Opening the tab alone never captures the screen or displays clipboard entries.

Keep the tab open in wide windows to add several items. In narrow windows the sidebar folds away to uncover the composer. Choosing a history item or pressing `Esc` returns you to the original draft with your selection intact.

## Attach a screenshot to the current draft

Find **Framelet · Ask about a screenshot** in Extensions and pin it to the title bar if you like. For a draft in progress, open the composer’s attachment menu and choose **Framelet · Capture and attach** or **Framelet · Stitch and attach**. Check the crop and redactions, then click **Attach** or press `Enter`. The draft keeps its text, strategy and existing attachments. Attaching leaves the clipboard alone and waits for you to send. If you switch chats, branches or edits, or reach the attachment limit, the image stays in the editor.

After a reply finishes, use the pin beside Copy to keep the final answer on your desktop. Disable **Show Framelet in chat** to remove the chat tools. Reply pins also require text pins and companion pins.

## Attach a saved item or recent clip

**Before updating**　Stars from 1.5.0 exist only in the running session. Save important items separately before updating. Favorites already saved by the 1.5.1 preview carry over.

Open the paperclip menu and choose **Framelet · Attach from history**. Search or select the star to filter favorites. Click an entry or press `Enter`. Text and colors become removable mod attachments. Images use the native picture preview. Chatlet 1.3 and later also offer this action under `+`.

Attaching preserves the system clipboard and the current draft. The same item is added only once. Switching conversations, branches or edits cancels the handoff. Turn off clipboard history to hide this action.

**Review before sending.** Everywhere saves the full selected text with the draft. The sent message keeps its own snapshot even after you unstar, remove the source entry or disable Framelet. Keep passwords and verification codes out of your attachments.

In a new chat, take a screenshot or attach a history item from the actions below the starter cards. Both actions also remain available in the paperclip menu.

## Continue in Chatlet

With Chatlet 1.2 or later, **Show questions and drafts in** follows Chatlet’s scene rules or opens a bubble, capsule or full chat. Screenshots now include the visible bubble or capsule. Upgrading from 1.4.0 resets **Temporarily hide Chatlet during capture** once. Turn it back on in Framelet settings to exclude conversations. The bubble also offers annotation, scroll capture and clipboard editing. With text and companion pins enabled, click the pin to keep an answer or a usage snapshot from Context Insight 1.4 or later on your desktop without changing the clipboard.

## Clipboard history

- While typing, press **Ctrl+Shift+V** or **⌘⇧V** on Mac. Search, use the arrow keys and press **Enter** to paste into the original field. If the target cannot be confirmed or the OS prevents automatic paste, the selected item stays on the clipboard for manual paste.
- In Everywhere chat and the Chatlet bubble, pasted text replaces the original selection in one undo step. Pasting an image adds it to the current draft and keeps the text intact. Framelet tells you if the draft is full, the image is already attached or the text is too long. Switching chats, moving the caret or replacing the clipboard contents cancels the pending paste.
- Hover over an image in either list to see a larger preview beside it. Moving away, scrolling or typing closes the preview. Your selection stays in place.
- On supported macOS and Windows desktops the original app stays in front. Framelet waits for modifiers to be released and verifies the destination and clipboard before a single paste. Changing fields cancels automatic paste. The workspace offers copy or pin only.
- Press **Shift+F3** to choose a past item to pin. Use **F4** to preview, **Shift+Enter** to switch between paste and pin for one action, or **Ctrl+C** / **⌘C** to copy only.
- Click an entry’s star or press **Ctrl/⌘+S** to save text, a color or the full image on this device. A filled star confirms the save. After restart, use the star filter or **Clipboard → Saved** in the workspace. Restoring favorites leaves the system clipboard untouched.
- Clearing history keeps favorites. Turning off history or a type hides its favorites until you re-enable it. Unstarring deletes the saved copy and keeps the entry in memory if it still fits the history limits. Click **×** to remove both copies.
- A small seven-row popup opens by default and closes when you click outside it. Press **Ctrl/⌘+E** to expand. Adjust default layout, width, row count, density and dismissal in Settings.
- Unstarred entries stay in memory for up to 50 items, 48 MiB or four hours by default. Favorites are exempt from these limits and saved as unencrypted text or PNG files in `clipboard-favorites` under the mod data directory. Avoid starring secrets and pause before copying sensitive information.

## Scroll a page

Choose Scroll or press **J** in the editor. Select the region and scroll in one direction, keeping some overlap. Click the thumbnail to resize it. A magnified view shows the newest part of a tall page. Drag the dimensions or status line to move the toolbar and double-click to reset. Sampling pauses during a drag and resumes on release. Each fixed side panel appears once, with its background extended to fill the gap.

For repeated tables and code blocks, Framelet checks distinctive words and numbers, looks for a gap between lines and avoids floating buttons and fixed inputs. If you scroll too far, roll back slightly to restore overlap. Pause to step through captures. Use the adjustment control to refine difficult seams, or undo the join. If continuous capture stops working, pick an equally sized frame manually. **F1** finishes and reopens the image with editable annotations. Adaptive capture takes closer samples as scrolling accelerates. If the last screen cannot be joined, capture pauses. Scroll back and resume, or press **F1** again to keep just the verified portion.

In the long-page editor, **W** fits the width. Use the wheel, right-hand slider or **Page Up / Page Down** to read. **Home / End** jump to the ends and **0** restores the full page. Framelet imposes no fixed sample count, edge length or total pixel limit. Large captures use private temporary files that are released after use. Free storage, memory and file formats affect practical size.

Save with **Ctrl/⌘+S**. If the page exceeds JPEG or WebP dimensions, quick save uses full-size PNG. Framelet can reopen its exported PNG even if the clipboard, history or another viewer cannot hold it. You can stop assembly or rendering and keep your work.

## Corners, margins and shadows

New captures have 32 px corners, automatic transparent margins and a soft shadow. Preview with **G**. Choose Auto to fit the image or drag the slider for a fixed width. Enabling the shadow turns on margins. Set the margin to zero to remove both. Choose Original for just the marked crop or select Use as default to keep your settings.

PNG and WebP retain alpha. JPEG uses white. Colors and brightness follow Everywhere by default. Choose the first dot to follow the client or override it with Mint, Sky, Iris or Peach. Motion follows Everywhere’s reduced motion setting by default. Choose Full, Fades only or Off to override it for Framelet.

## Access and privacy

Check Shortcuts in the workspace. Rebind conflicts or leave a shortcut blank to disable it. Macs may need Fn and Screen Recording permission for Everywhere. Automatic paste can also require Accessibility permission. Wayland capture and shortcuts depend on the desktop portal and can require manual paste.

Recent captures stay in memory by default. Optional disk history saves the finished PNG locally. Use a solid cover for confidential content before sharing. Blur and mosaic only soften detail.

This independent community mod has no telemetry. It registers global shortcuts, reads screen pixels and pointer position during captures, and verifies the target and clipboard before issuing a paste shortcut to external apps. Clipboard history starts enabled and can be paused or disabled. Image import and export use the files you choose. Large images can use temporary storage. Clicking a reply pin reads the selected final answer from the active conversation. Choosing a direct-send preset or sending from the question editor shares the image and question with the selected model provider through Everywhere.
