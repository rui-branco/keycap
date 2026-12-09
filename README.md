<p align="center">
  <img src="docs/logo.png" alt="" width="104" height="104">
</p>

<h1 align="center">Keycap</h1>

<p align="center">
  <strong>Make an Apple Magic Keyboard behave on Windows.</strong><br>
  Mac modifiers, the right characters, and a working function row — in a single 130&nbsp;KB executable.
</p>

<p align="center">
  <img src="docs/window.png" alt="Keycap showing the Magic Keyboard with every remapped key highlighted" width="760">
</p>

<p align="center">
  <img alt="Windows" src="https://img.shields.io/badge/Windows-10%20%7C%2011-0078D4">
  <img alt=".NET Framework 4.8" src="https://img.shields.io/badge/.NET%20Framework-4.8-512BD4">
  <img alt="No dependencies" src="https://img.shields.io/badge/dependencies-none-success">
  <img alt="MIT" src="https://img.shields.io/badge/license-MIT-blue">
</p>

---

Plug a Magic Keyboard into Windows and two separate things are wrong. Command
sits where Alt sits, so nothing you know works. And several keys type the wrong
character entirely — the key printed `~` types `º`, the key printed `+` types
`«`.

Keycap fixes both with a keyboard hook, draws your board so you can see what
every key actually does, and lets you change any of it by clicking a key.

## Features

- **Command → Ctrl** — `⌘C`, `⌘V`, `⌘A`, `⌘Z` behave as they do on macOS
- **Option → Alt**, where it physically sits, keeping `⌥←/→` word-jump, `⌥⇧←/→` word select and `⌥⌫` delete-word
- **Option+Tab** is the app switcher; right **Command** stays the Windows key
- **Every modifier can be changed**, on either side — click Control, Command or Option on the board and make it Ctrl, the Windows key or Alt. A Command key set to Ctrl, left or right, gets the `⌘` shortcuts
- **Scancode fixes** for the keys Apple reports differently, applied per keyboard layout
- **The function row does what is printed on it** — brightness (on an external monitor too, over DDC/CI), Mission Control, Search, microphone mute, media, volume
- **Phrases** — a key combination, or a word that expands as you type it
- **Keyboard battery**, read from the HID stack
- **Follows the Windows layout** — switching language switches the board and the remaps together
- **Updates itself** — it checks on startup and installs on a click
- **No installer, no dependencies** — one exe, ~135 KB

## Install

Download `keycap.exe` from [Releases](../../releases) and run it, or build from
source with `.\build.ps1`.

It lives in the tray — closing the window keeps the remaps running. **Settings**
has a switch for starting with Windows, which launches it at login straight into
the tray without opening the window, and updates: Keycap looks for a newer build
on startup, and installs one on a click — it downloads, hands over to a small
script, and restarts itself on the new version.

If the keyboard ever feels stuck, press **both Shift keys together**: that
releases every key that is held down, Keycap's or any other program's, and
turns remapping off.

## Usage

| Action | Result |
|---|---|
| Click any key on the board | See what it sends, and change it |
| `⌘C` `⌘V` `⌘X` `⌘A` `⌘Z` | Copy, paste, cut, select all, undo |
| `⌘←` `⌘→` | Line start / end |
| `⌘↑` `⌘↓` | Document start / end |
| `⌘⇧` / `⌘⌥` + arrows in Forge Deck | Reach the app as `Ctrl+Shift` / `Ctrl+Alt` + arrows: move / focus a grid cell |
| `⌘⌫` | Forward delete (the `Del` key) |
| `⌘Q` / `⌘M` / `⌘Space` | Quit app / minimise / Search |
| `⌥←` `⌥→` | Jump word by word — add `⇧` to select |
| `⌥⌫` | Delete previous word |
| `⌥Tab` | App switcher |
| `F1` / `F2` | Brightness down / up on the display under the mouse |
| `⌥F1`–`F12` | The real function keys |
| Both `⇧` together | Release everything, remapping off |

## Phrases

A phrase is a block of text with a trigger, and the trigger is either kind:

| Trigger | How it fires |
|---|---|
| A combination — `⌘⌥M` | when you press it |
| A word — `mymail` | as soon as you finish typing it, anywhere |

Both are captured the same way: click the box and do the thing. Press the keys
for a combination, or type the word for a word.

A typed trigger rubs itself out — the last keystroke is swallowed, the letters
already on screen are backspaced away, and the phrase is typed in their place.
Only letters and digits are tracked, deliberately: asking Windows which
character a key produces (`ToUnicode`) advances the layout's dead-key state, so
asking would break typing `ã`. Command or Option breaks the word rather than
extending it, and the longest match wins, so `mail` and `mymail` can coexist.

## The scancode problem

Apple's ISO boards report a handful of keys on **different scancodes** than
Windows layouts expect, and two of them — the key below `Esc` and the key left
of `Z` — are outright crossed:

| Key as printed | Apple sends | pt-PT expects |
|---|---|---|
| `+ *` | SC00D | SC01A |
| `º ª` | SC01A | SC028 |
| `~ ^` | SC028 | SC02B |
| `\ \|` | SC02B | SC029 |
| `< >` | SC029 | SC056 |
| `± §` | SC056 | not in pt-PT at all |

Chasing them one at a time never converges — fixing one just moves the problem,
because they form a cycle. They have to be corrected as a set.

The fixes are sent as **scancodes**, not characters, so Windows' own layout
engine still handles Shift, AltGr and dead keys — `~` then `a` still gives `ã`.

## Layouts

The board is described as *positions*, not keys. An XKB-style skeleton (`AE01`,
`LSGT`, `SPCE`) carries the widths, scancodes and roles; each language supplies
only the legends, so adding one is a table rather than a new keyboard.

Both physical forms are supported — ISO and ANSI — and the picker lists the
layouts Windows actually has installed, opens on the active one, and switches
Windows when you change it. Ships with Portuguese, Spanish, German, French,
British and US.

## How it works

A low-level keyboard hook (`WH_KEYBOARD_LL`) sees every key before the focused
application does. Keycap swallows the ones it handles and injects replacements
with `SendInput`.

Two rules keep that honest. Everything injected is tagged in `dwExtraInfo`, so
the hook ignores its own output and cannot feed itself. And when a shortcut
fires, whatever modifier is being held on the OS's behalf is lifted first and
restored after — otherwise `⌘←` would arrive as `Ctrl+Home` rather than `Home`.

The hook runs on a thread of its own, at time-critical priority. Windows holds
every keystroke, in every app, until a low-level hook answers — and gives up on
one that takes longer than 300 ms, letting the key through unremapped. So
nothing else happens on that thread: the window, the indicator and the battery
reading live on others, and the mapping reaches the hook as a finished copy it
never has to lock.

### Stuck modifiers

Holding Command means Keycap is holding **Ctrl** down for you. If a key-up is
ever missed — a window stealing focus mid-press is enough — that Ctrl stays
down and the keyboard appears dead.

This cannot be checked against the hardware: the modifiers are *swallowed*, so
Windows never records them and `GetAsyncKeyState` reports them as up even while
held. Recovery is by idle time instead — hold something with no key for a few
seconds and it lets go — plus both Shift keys as a manual release.

Windows can also be left holding a modifier Keycap has already let go of — a
release is dropped, for instance, when an admin window is in front. So every
0.7 s Keycap also checks for a Ctrl, Alt, Win or Shift that Windows still holds
although Keycap released it and no key or program is holding it, and lets it go
once it has been stuck for two checks in a row, retrying until the release
lands. Each repair is logged to `%LOCALAPPDATA%\Keycap\error.log` with the app
that was in front.

A remapped key's release always undoes exactly what its press sent, even if the
layout or a rule changed in between. Two keys acting as the same modifier —
both Commands as Ctrl, say — share it: it goes up with the last of them. And starting Keycap lets go of any key
Windows still thinks is held, such as one left down by a Keycap that was closed
mid-press.

### Microphone

`F5` mutes the **default communications capture device** through Core Audio —
the one a call app actually picks up. Note that this is an endpoint-level mute:
Teams will receive silence, but its own mute button will not know, so its UI
will still show you as unmuted.

### Brightness

Windows only drives brightness for built-in panels. For an external monitor
Keycap sends the DDC/CI brightness command (VCP `0x10`) straight to the monitor
— the same channel its own buttons use. `F1` and `F2` go to the display under
the mouse pointer, or to the displays that answer if that one cannot be
controlled; Settings can make them move every display together instead. The
indicator appears on that display too.

Some monitors leave brightness out of the capability list they report even
though they accept it, so Keycap does not consult the list — it just asks. A
monitor that does not answer usually has DDC/CI switched off in its own menu,
and some models do not offer it at all. **Settings** lists every connected
display, with a brightness slider for each one Keycap can control.

A monitor that does not answer is dimmed in software instead: Keycap lays a
click-through dark layer over its picture, so `F1` and `F2` still work on it.
That can only go below the monitor's own brightness, and it bottoms out at a
level that stays readable. It is left out of screenshots and screen shares, a
full-screen game may draw over it, and it can be switched off in **Settings**.

**Full dimming**, also in **Settings**, dims that same kind of display at its
output instead of under the layer: the display's gamma ramp is scaled down,
so the mouse pointer, dialogs and everything else on the display dim as well
— including Keycap's own indicator. Because the scaling happens after the
framebuffer, screenshots and screen shares still show the real picture, as
they do with the layer. Any colour calibration the display already has is
kept; only how much of it gets out is reduced.

Windows will not accept a ramp darker than about half output, so below
that level Keycap holds the ramp at its floor and adds the dark layer for
the rest: the pointer, dialogs and everything else still dim — to the
floor — and the picture as a whole reaches the chosen level.

It has limits. A secure desktop — the UAC prompt or the lock screen — may
not be affected. A display using HDR or Advanced Colour may refuse its ramp
altogether; Keycap reads the ramp back to check, and quietly falls back to
the dark layer on any display where the scaling did not take. And like every
gamma ramp, this is last-write-wins: Night Light, f.lux and colour-profile
loaders write their own, so whichever runs last is what you see. Keycap
reapplies its scaling whenever it next changes a level or rescans the
displays, and puts the display's own ramp back at 100%, when the setting is
switched off, and when it exits. That ramp is the one the display had before
Keycap first dimmed it — so if another tool changed the colour while Keycap
was dimming, Keycap's restore at the end may undo that change too.

A ramp outlives the program that set it, so Keycap also keeps each display's
own ramp in `%LOCALAPPDATA%\Keycap\gamma.txt` until it has been put back. If
Keycap is killed while dimming, the next start dims from, and restores, that
ramp rather than the dimmed one left on the display.

### AltGr

On a layout with AltGr, Windows presses a left Ctrl of its own just before
right Alt. Keycap tells it apart from the real Control key, so a Control set
to act as the Windows key leaves AltGr alone; and when right Option is
remapped, that Ctrl is dropped along with it.

### The Globe key

Not bindable. Raw Input on both the keyboard collection and Apple's vendor page
`0xFF00` receives nothing from it — it is consumed inside the keyboard and never
reaches Windows.

## Config

`%LOCALAPPDATA%\Keycap\mapping.txt` — plain text, hand-editable, with a backup
taken before every change Keycap makes.

```
mod LWin LCtrl
mod LAlt LAlt
scan 00D 01A 0816
text 056 ± § 0816
phrase 5 69 hello there
word mymail me@example.com
indicator 1
brightness 1
brightness-step 10
brightness-all 0
softdim 1
fulldim 0
```

Unhandled errors append to `%LOCALAPPDATA%\Keycap\error.log`.

## License

MIT
