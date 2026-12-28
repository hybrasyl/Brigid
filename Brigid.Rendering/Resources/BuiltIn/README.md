# Built-in art

Brigid's own default art (BRIG-123). `BuiltInArt` draws an image from this folder when the installed `ui_theme` pack has no part for the role. The built-in art is one step to run Brigid with no dat file.

- Give each image the name of the `ui_theme` role that it replaces, with `.png`: for example `icon.status.awake.png`.
- Only original art goes here. Purchased art stays out of the repository.
- Each image has an SVG source in `src/` with the same name. `Scripts/build-builtin-art.py` renders each source to its PNG at the role's size at density 4 (a status icon is 72 by 72); run it after a change to a source (`python -m pip install resvg-py`, then `python Scripts/build-builtin-art.py`), and commit the SVG and the PNG together.
- The build embeds each `.png` in `Brigid.Rendering`. A role with no image falls back to the legacy art.
- Brigid draws an image like a theme part with no slice: it scales the image to fit its rectangle, keeps the aspect ratio, and centres it. Draw the image large (for example 64 by 64 for an 18 by 18 icon), so that it stays sharp at large window sizes.

The cursors (BRIG-217), `cursor.pointer` and `cursor.hand`, are drawn at 64 by 64 for a 16 by 16 logical px cursor, on a 16-unit grid, so one unit is one logical px: an arrow and a hand with the index finger up, in off-white with a 1-unit dark outline, so that they show on light and dark ground. The shapes are moved half a unit right and down, so that the outline is on whole pixels at 16 by 16. `CursorArt` holds the hotspot of each: the tip of the arrow at 1.5, 1.5 and the tip of the finger at 7, 1.5. If you move a tip in a source, change its hotspot in `CursorArt`; a test checks each hotspot against the PNG. A theme's `cursor.*` part replaces a cursor.

The social status icons are `icon.status.awake`, `icon.status.do_not_disturb`, `icon.status.daydreaming`, `icon.status.need_group`, `icon.status.grouped`, `icon.status.lone_hunter`, `icon.status.group_hunting` and `icon.status.need_help`. The set is single-colour line art in white on a 24-unit grid with a 2-unit stroke: a sun, a circle with a bar, a thought cloud, a person with a plus, two people, a sword, crossed swords, and an exclamation mark in a circle. A theme's `icon.status.*` part replaces an icon.

The top bar icons of the new HUD (BRIG-144) are drawn at 64 by 64 for a 13 by 13 icon. `icon.hud.latency.none`, `icon.hud.latency.good`, `icon.hud.latency.fair` and `icon.hud.latency.poor` are three rising bars: the filled bars are the reading (none, three, two, one), in blue grey, green, orange and red, so the shape and the colour both give the bucket. `icon.hud.secure` is a padlock, `icon.hud.gold` a coin in gold, `icon.hud.weight` a weight, `icon.hud.mail` an envelope and `icon.hud.parcel` a box, the last four in white line art like the status icons.

The window button icons of the new HUD (BRIG-144) are drawn at 72 by 72 for an 18 by 18 button, in white line art like the status icons: `icon.window.abilities` (a spark), `icon.window.inventory` (a chest), `icon.window.equipment` (a shield), `icon.window.mastery` (a star), `icon.window.quests` (a scroll), `icon.window.menu` (three lines), `icon.window.mail` (an envelope), `icon.window.community` (two people), `icon.window.map` (a folded map), `icon.window.group` (a flag) and `icon.window.screenshot` (a camera).

The buttons of the chat box of the new HUD (BRIG-145) are drawn at 64 by 64 for a 13 by 13 button (15 by 13 for hide), in white line art with a 2.5-unit stroke, so they stay clear at that size: `icon.chat.hide` (a chevron down), `icon.chat.show` (a chevron up) and `icon.chat.add` (a plus). Focused chat (BRIG-216) adds `icon.chat.maximize` (a window with a title bar: the max button beside the hide button) and, for the 18 by 12 buttons of its bottom row, `icon.chat.emotes` (a smiling face), `icon.chat.journal` (a book with lines) and `icon.chat.windowed` (a small window in front of a larger one).

The gold bag of the Inventory window of the new HUD (BRIG-150), `icon.inventory.gold_bag`, is drawn at 64 by 64 for a 16 by 16 icon: a sack tied at the neck, with a coin ring, in the gold of `icon.hud.gold`. A drag of it drops or gives gold.

The swap button of a compact window panel of the new HUD (BRIG-150), `icon.panel.swap_sides`, is drawn at 56 by 56 for a 14 by 14 button, in white line art with a 2.5-unit stroke like the chat box buttons: an arrow to the right over an arrow to the left. The title link to the Legend window (BRIG-151), `icon.panel.legend`, has the same size and a 2.25-unit stroke: an open book. A panel shows it at the left end of its title row (today the Details window). The button that changes the Inventory panel to the movable window (BRIG-186), `icon.panel.float`, has the same size and a 2.5-unit stroke like the swap button: a window in front of another window. The button of the movable window that puts the panel back, `icon.panel.dock`, is the same: a window with a title bar.

The buttons in the title row of the Vault window of the new HUD (BRIG-198) have the size and the 2.5-unit stroke of the swap button: `icon.panel.view_icons` (four squares: the grid view), `icon.panel.view_list` (three lines with dots: the list view), `icon.panel.deposit_gold` (a coin over an arrow down into a tray) and `icon.panel.withdraw_gold` (an arrow up out of a tray, under a coin).

The marks of the other player's accept in the Trade window of the new HUD (BRIG-199) are drawn at 64 by 64 for a 16 by 16 mark, with a 3-unit stroke: `icon.trade.accepted` is a check in the green of `icon.hud.latency.good`, and `icon.trade.not_accepted` is an X in white.

The empty-slot outlines of the Equipment window of the new HUD (BRIG-151), `icon.equipment.*`, one for each slot, are drawn at 128 by 128 for a 32 by 32 slot, in white line art with a 1.5-unit stroke. The slot draws them at 35% alpha, so they read as a faint outline of the item that the slot takes.

The arrows of the stat raise of the Details window of the new HUD (BRIG-151), `icon.details.raise` and `icon.details.lower`, are drawn at 56 by 56 for a 14 by 14 button, in white line art with a 3-unit stroke: a chevron up and a chevron down.

The page arrows of the hotbar of the new HUD (BRIG-146), `icon.hotbar.page_up` and `icon.hotbar.page_down`, are drawn at 56 by 56 for a 14 by 10 button (the icon area is 10 by 6), as solid white triangles that fill the width of the image; the button draws the square image in its 10 by 6 icon area at 6 by 6: up and down, as in the wireframe.

The icon row of the lobby main menu (BRIG-218) is drawn at 80 by 80 for a 20 by 20 icon in a 24 by 24 button, in white line art with a 2-unit stroke like the status icons: `icon.menu.servers` (a rack of three stacked units, each with a light), `icon.menu.config` (a gear), `icon.menu.homepage` (a house) and `icon.menu.about` (an i in a circle; a question mark is for help in the house apps).

The tabs of the retail layouts (BRIG-156), `icon.tab.*`, are drawn at 72 by 72 for an 18 by 18 icon in a 25 by 24 tab, in white line art with a 2-unit stroke: `inventory` (a backpack), `skills` (a sword), `spells` (a star), `chat` (a speech bubble), `stats` (a solid head and shoulders) and `tools` (a toolbox).
