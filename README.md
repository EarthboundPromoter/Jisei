# Jisei

**Version 0.8.0 — beta**

A screen-reader mod for **Shogun Showdown**. It speaks the menus, fights, map,
shops and camp through NVDA, JAWS or another screen reader (via
[Prism](https://github.com/ethindp/prism)), or the Windows voice if none is
running, so the game can be played by keyboard without sight. Sibling project
to [Chronophone](https://github.com/EarthboundPromoter/Chronophone)
(Time Break Chronicles),
[Vigil](https://github.com/EarthboundPromoter/Vigil) (Roadwarden),
[Beholder](https://github.com/EarthboundPromoter/Beholder) (SKALD),
[Words of Power](https://github.com/EarthboundPromoter/Words-of-Power-II)
(Rift Wizard 3),
[Citizen Speaker](https://github.com/EarthboundPromoter/Citizen-Speaker) and
[Sleeptalker](https://github.com/EarthboundPromoter/Sleeptalker)
(Citizen Sleeper 1 and 2).

This is an early beta. The whole game is covered, but only the early part has
been played with the mod so far. See "What's tested and what isn't" below.

## About Shogun Showdown

From the [Steam store page](https://store.steampowered.com/app/2084000/Shogun_Showdown/):

> Shogun Showdown is a turn-based combat game with rogue-like and
> deck-building elements. Position yourself and attack at the right time,
> upgrade your tiles and combo them to get ready to face the Shogun!

## Requirements

- **Shogun Showdown** (Steam, Windows).
- **NVDA**, **JAWS** or another screen reader Prism supports, started before
  the game. Without one, the Windows voice is used.
- The [BepInEx 5](https://github.com/BepInEx/BepInEx) mod loader. It comes
  with Jisei, so there is nothing else to download.

## Installing

**With the installer.** Download `JiseiInstaller.exe` from the
[latest release](https://github.com/EarthboundPromoter/Jisei/releases/latest)
and run it, with the game closed. It finds the game through Steam, or you can
choose the game folder yourself. It adds BepInEx if it isn't there, and leaves
it alone if you already have BepInEx 5 for other mods. Run it again later to
update Jisei or to uninstall it.

The installer is not code-signed, so Windows may show "Windows protected your
PC" when you run it. Choose More info, then Run anyway.

**By hand.** Extract `Jisei-0.8.0.zip` from the same release into the game
folder, the one containing `ShogunShowdown.exe`. Merge folders if asked. If you
already have BepInEx 5, extract only the `BepInEx\plugins\Jisei` folder.

Either way, you'll hear "Jisei 0.8.0" when the game starts. Updating keeps
your settings.

**Uninstalling.** Run the installer and choose Uninstall. It asks whether to
remove your settings too, and removes BepInEx only if it added it and no other
mod is using it. To uninstall by hand, delete the `BepInEx\plugins\Jisei`
folder. If you use no other mods, you can also delete the `BepInEx` folder,
`winhttp.dll`, `doorstop_config.ini` and `.doorstop_version`.

## How it works

You play with the game's own keys, and the mod speaks whatever you land on.
It adds a few keys of its own for looking around. It says what the game shows,
when the game shows it, and gives no advice.

- **Tiles** give their damage, cooldown and effects, then their description.
  Queueing one says its place: "Swirl queued first".
- **Fights** are told as they happen, one short line per action: "Arrow hits
  Ashigaru 4 for 2, dies". A number after a name is the cell it stands on,
  counted from the left.
- **Enemy intents** are read when your turn starts, nearest enemy first:
  "Ashigaru 2, attacking right, Katana 2. Twin Tachi 4, moving right". The
  number after an attack is its damage.
- **Your position** is given as each fight and wave starts, "you at 4, facing
  right", and with every step, "to 5, facing right". A step you can't take says
  "blocked, still at 5".
- **The board** is one row. Ctrl with the left and right arrows steps along
  it cell by cell, with health, facing, intent, hazards and pickups. Each turn it
  starts from your own cell.
- **Tab** steps through what's on screen that you can't select: the wave or
  room, your health, coins, an upgrade on offer, and buttons with their keys.
- **The camp** is a row of cells too. Walk onto the shop, the Archive or "go"
  to open it.
- **On-screen buttons** such as skip and reroll are read with their keys when
  they become usable. Most are held, not tapped: "Restart: hold W".

## Keys

The game's own keys are unchanged. By default, A and D move, W turns around, S
waits, Space attacks, the arrows choose a tile and Enter queues it. The mod
adds these:

| What it does | Keyboard | Controller, layouts A and B | Controller, Legacy layout |
|---|---|---|---|
| Board, one cell left or right | Ctrl+Left, Ctrl+Right | Right stick left, right | Left trigger + right stick left, right |
| Far left, far right of the board | Ctrl+Shift+Left, Ctrl+Shift+Right | Left bumper + right stick left, right | None |
| Your own cell | P | Left stick press | Left stick press |
| What's on screen, forward and back | Tab, Shift+Tab | Left bumper + right stick down, up | None |
| Earlier messages, older and newer | Comma, Period | None | None |
| The keys that work right now, the game's and the mod's | F1 | None | None |

## Settings

`BepInEx\config\jisei.cfg` appears after the first launch and explains every
setting. Each kind of speech can be turned off, enemy intents can be cut down
to attacks only, and every mod key can be changed. You can also stop your facing
being read each time you move, or have board review stay where you left it
instead of starting from you each turn. Changes apply the next time you start
the game.

## What's tested and what isn't

Played with a keyboard and working: the menus, the tutorial, ordinary fights,
a boss, curses, potions, tile rewards and upgrades, shops, the camp and the end
of a run.

Built but not yet heard in play:

- the later areas and bosses, and a completed run;
- poison, ice and traps;
- the keys for earlier messages;
- the controller, and any screen reader other than NVDA.

Known rough spots:

- In the camp's skull shop, a tile's damage and cooldown aren't read, and Tab
  leaves out the items for sale.
- In the Archive, locked tiles and hidden quests all sound alike, with nothing
  to say where you are in the list. The Stats page is read as one long line.
  Tab steps through it.

## Reporting issues

Include what you were doing, what the mod said (or didn't), and
`BepInEx\LogOutput.log` from the game folder. That log is replaced each time
the game starts, so copy it before you play again.

Reach the author on Discord, or open an
[issue](https://github.com/EarthboundPromoter/Jisei/issues).

## License and credits

Released under the [MIT License](LICENSE). It contains no game assets or game
content, and isn't affiliated with or endorsed by the developer.

- **Shogun Showdown** by Roboatino, published by Goblinz Publishing and
  Gamirror Games, on
  [Steam](https://store.steampowered.com/app/2084000/Shogun_Showdown/).
- The board is built on the key-graph from **Bradley Renshaw**'s
  [wotr-access](https://github.com/bradjrenshaw/wotr-access) (zlib). Thank
  you, Bradley.
- [BepInEx](https://github.com/BepInEx/BepInEx) by the BepInEx team
  (LGPL-2.1).
- [Prism](https://github.com/ethindp/prism) by Ethin Probst and contributors
  (MPL-2.0), for speech. It includes the NVDA Controller Client by NV Access
  (LGPL-2.1).
- The installer is adapted from
  [Chronophone](https://github.com/EarthboundPromoter/Chronophone)'s. It uses
  [miniz](https://github.com/richgel999/miniz) by Rich Geldreich and
  contributors (MIT) to read zip files.

The libraries ship unmodified. See
[THIRD_PARTY_NOTICES.md](THIRD_PARTY_NOTICES.md).
