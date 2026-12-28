# Framelet artwork

The [day cover](images/intro.png) and [night cover](images/intro-dark.png) follow a kitten and a seaside tram. Its companion [Context Insight](https://github.com/Posyra/context-insight) follows the same kitten through a notebook. Both 2172 × 724 covers and the [1672 × 941 scene](../tests/fixtures/coast.png) are original illustrations made with the built-in OpenAI image generation tool. The prompts below document the direction for each image. The SVG [mod icon](../Assets/Icon.svg) frames our winking ginger and cream kitten with a capture outline and a gold glint. It remains readable at sidebar size.

## Daylight

Generated from the following prompt.

> Use case: ads-marketing. Create a complete, extra-wide 3:1 panoramic GitHub README hero, 2304 × 768 landscape, full bleed, for a charming independent desktop screenshot mod. Fresh Japanese stationery editorial illustration, crisp graphic gouache with faint paper grain, sumptuous art direction, rounded silhouettes but assured and airy. Background pale mint-ivory sky and a low gentle turquoise coast, lemon specks of sunshine, a few fluffy clouds and tiny daisies at the bottom edges. On the LEFT, beautifully typeset oversized, very legible rounded dark ocean-teal friendly bold wordmark exactly “Framelet”, and directly below it the much smaller but clear single line exactly “for Everywhere” with lowercase w, clear geometric sans type. Only those two lines of text. Text block vertically centered, aligned left, with generous whitespace and ample safe margins. On the RIGHT, an original cute plump white kitten with tiny dot eyes, triangular apricot ears, two caramel patches, blush cheeks and a mint-green neckerchief joyfully peeks over a slightly angled instant-photo print. The photo shows one tiny coral-red electric tram traveling on a sunny seaside promenade with cypress and blue water. Four mint-teal right angle screenshot corner brackets around the tram. A vivid coral pushpin stuck into the top-right border of the photo and a small white speech bubble with a golden four-point sparkle. Little sprigs and flecks of yellow. Painterly but clean, no heavy outline, natural contact shadows. Keep the scene cohesive, simple silhouette and immediately readable at half size. No screenshots or UI, no seals, no humans, no additional text, no watermarks, no borders. Make sure the only lettering has the exact case “Framelet” and “for Everywhere”.

## Blue hour

The daylight cover supplied the layout and character reference.

> Use case: lighting-weather. Create a dark theme, blue-hour companion to this exact 3:1 panoramic Framelet illustration for the top of a GitHub page. Keep the aspect, scale, shapes, graphic gouache texture, typography and all subject positions. Preserve the exact spelling and case of the only two lines, “Framelet” and “for Everywhere” (lowercase w). Make the two lines pale ivory and pastel mint, crisp and very legible on a deep ink-blue ocean night sky. Keep the bright friendly white kitten with apricot patches and mint neckerchief in a soft warm pool of light. Sea and mountains are twilight indigo and turquoise with tiny lights in the village, a few small stars, a crescent moon and warm glowing fireflies in the low grasses and daisies. In the instant print, golden light shines out of the coral tram windows. Keep all four mint screenshot brackets, red pushpin, sparkle in a speech bubble, and the original composition. Never add more writing or extra marks. Full bleed, refined, cozy, enchanting.

## A ride along the coast

The daylight cover supplied the style reference. The isolated editor uses the raw illustration for screen pixels. The test host draws every annotation, interface element and preview. Two overlapping crops also test whether scroll alignment can reconstruct the full scene pixel for pixel.

> Use case: illustration-story. The reference image serves as a visual style guide only. Paint a standalone scenic, borderless 16:9 landscape in the same exquisite, cheerful Japanese gouache travel stationery style as the miniature postcard. The entire image is the scene depicted in the photograph with no photograph frame. It should be an exceptionally lovely desktop wallpaper. A single warm coral painted vintage streetcar with cream roof and forest teal inset panels, round headlights, visible bell and an overhead thin pantograph on a sunlit rail track on top of a stone coastal viaduct. Strong readable side and front view of the whole vehicle placed just left of center, fully visible, occupying roughly x=18% to 47% of the canvas, y=34% to 66%. Big fluffy cream clouds in a serene mint-blue sky. A gentle hillside village of sunwashed apricot villas with tall slim cypresses to the left, bright aqua ocean, white sailboats on the right, the coast and a tiny lighthouse in the hazy far distance. A few large white and yellow daisies along the bottom foreground, warm speckled sunlight. Subtle hand-painted texture, refined bright pastels, soft brush strokes and crisp silhouettes. The upper center-right area has open sky and soft distant hills. No text of any kind, no letters, no digits, no signage. No watermark, UI, kitten, pushpin, frames, crop marks, or extraneous graphic element. Full-bleed 16:9 wide composition.

## Reproduce the examples

The workspace embeds three original vector illustrations for [capture](../Assets/Workspace/Capture.svg), [questions](../Assets/Workspace/Ask.svg) and [pins](../Assets/Workspace/Pin.svg). The installed gallery reads its examples from the ZIP. It needs no network access.

`./proof.sh --examples` captures English and Simplified Chinese views from the real Avalonia controls with fixtures. To refresh the two attachment menus as well, run `./proof.sh --integration --examples` and copy `proof-out/chat-attachments*.png`, `proof-out/attach-history*.png` and `proof-out/chat-history-attachments*.png` to `docs/examples/`. Only the six named gallery views and the two covers enter the ZIP. The supplemental examples and the [walkthrough](examples/walkthrough.zh-Hans.mp4) stay in this repository.

The [recorder](../tests/Framelet.Proof/Walkthrough.cs) drives the controls with synthetic pointer events, sample clipboard items and test assistants. It adds a cursor, dimming and a shadow to make separate windows easier to follow. No personal screen, clipboard, chat, global key binding or model account is used. The long screenshot uses five overlapping movements inside the illustration. Both the small overview and the sharp detail are rendered from the stitched pixels. The final scene fits the result to the window width, drags the reading slider and restores the full view. The [4% overview](examples/scroll-overview.zh-Hans.png) uses a synthetic 3840 × 12374 page assembled from the public gallery. Allow about 5.4 GB for 1,450 temporary 1280 × 720 BGRA frames at 30 fps. The optional macOS encoder expects a fresh destination file.

```sh
./proof.sh --walkthrough
swift build/encode-preview.swift proof-out/walkthrough.bgra proof-out/framelet.mp4
```

## Companion view

The [English](examples/chatlet.png) and [Simplified Chinese](examples/chatlet.zh-Hans.png) captures come from [Chatlet’s isolated host gallery](https://github.com/Posyra/chatlet/tree/main/tests/Chatlet.Proof). Run `./proof.sh --examples` there and copy the `images/vision` language pair. The scene uses the Chatlet lighthouse artwork, offline fixtures and real mod controls. It contains no personal desktop, clipboard or conversation data.
