# Filterwise

> 🛟 **Need help or found a bug?** Get support at [support.doodesch.de/filterwise](https://support.doodesch.de/filterwise).

📖 **Documentation:** [docs.doodesch.de/mods/filterwise/](https://docs.doodesch.de/mods/filterwise/)

> 🕕 **Updates on Thunderstore:** To avoid flooding Thunderstore with small releases, I upload there at most once a day, so it can be a bit behind. If you want the newest version right away, get it from [Nexus Mods](https://www.nexusmods.com/schedule1/mods/3505) or [GitHub](https://github.com/DooDesch-Mods/ScheduleOne-Filterwise/releases/latest).

Set a storage filter in seconds, and find any product in the Products app.

![Version](https://img.shields.io/badge/version-1.0.1-blue)
![Game](https://img.shields.io/badge/game-Schedule%20I-purple)
![MelonLoader](https://img.shields.io/badge/MelonLoader-0.7.3+-green)
[![Discord](https://mods.doodesch.de/img/badge.svg)](https://mods.doodesch.de) [![Polyfill](https://polyfill.doomods.com/badge/filterwise.svg)](https://polyfill.doomods.com/mod/filterwise)

[![MLVScan Filterwise.dll](https://mlvscan.com/attestations/att_DdpZL0sMwsIrqFni4Bgq7RPH/badge.svg)](https://mlvscan.com/attestations/att_DdpZL0sMwsIrqFni4Bgq7RPH)

![Filterwise](https://raw.githubusercontent.com/DooDesch-Mods/ScheduleOne-Filterwise/main/docs/img/header.jpg)

## Storage, stations and vehicles

Open a slot's filter, pick whitelist or blacklist, then press **+ Add**.

- **Click an item** and it is on the filter, no Apply button.
- **Type a name and press Enter** to tick the first match. Type the next name right away.
- **All** ticks a whole group, or unticks it.
- **Hover an item** to read its name.

Items from mods that support Filterwise get their own group at the top. Other modded items are under "Other" at the
bottom, folded shut.

With a gamepad you get the game's own window.

## Products app

A search field and six buttons above your products:

- Favourites
- Drug type
- Mod (only when a mod adds products)
- Listed or unlisted
- Sort
- Effects (a product must have every effect you tick)

## Screenshots

![Ticking items, searching and ticking a whole group](https://raw.githubusercontent.com/DooDesch-Mods/ScheduleOne-Filterwise/main/docs/img/picker.gif)

| | |
|---|---|
| ![Items ticked one after the other](https://raw.githubusercontent.com/DooDesch-Mods/ScheduleOne-Filterwise/main/docs/img/item-picker.jpg) | ![Search with the first match marked](https://raw.githubusercontent.com/DooDesch-Mods/ScheduleOne-Filterwise/main/docs/img/search.jpg) |
| ![A whole group ticked](https://raw.githubusercontent.com/DooDesch-Mods/ScheduleOne-Filterwise/main/docs/img/whole-groups.jpg) | ![Products app with search and filter buttons](https://raw.githubusercontent.com/DooDesch-Mods/ScheduleOne-Filterwise/main/docs/img/products-app.jpg) |

## Requirements

- [MelonLoader](https://melonwiki.xyz/) 0.7.3 or newer

## Installation

### Recommended: Nexus Mods

Install [Filterwise](https://www.nexusmods.com/schedule1/mods/3505) with Vortex, or put `Filterwise.dll` into the game's `Mods` folder.

### Thunderstore mod manager

Install [Filterwise](https://thunderstore.io/c/schedule-i/p/DooDesch/Filterwise/) with r2modman or Gale.

### Manual

Download the ZIP from [GitHub Releases](https://github.com/DooDesch-Mods/ScheduleOne-Filterwise/releases) and put `Filterwise.dll` into the game's `Mods` folder.

## Multiplayer

Other players do not need the mod.

## Languages

English, German, French, Spanish, Italian, Japanese, Portuguese and Chinese.

## For mod authors

Put your items under your own group. Reference `Filterwise.Api.dll`, or copy
[`Filterwise.Api/Filterwise.cs`](Filterwise.Api/Filterwise.cs) into your project. Without Filterwise installed, every
call does nothing.

```csharp
using Filterwise.Api;

Filters.Heading("author.mymod", "strains", "My Strains", sortOrder: 100)
       .Item("mymod_haze_seed")
       .Members(() => MyRegister.KnownSeedIds());   // asked each time a filter window opens
```

## Build it yourself

You need Windows, the [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0), and Schedule I with MelonLoader and
this mod's requirements installed. Start the game once with them, then run this in an empty folder:

```powershell
git clone https://github.com/DooDesch-Mods/ScheduleOne-Stash Stash
git clone https://github.com/DooDesch-Mods/ScheduleOne-Filterwise
powershell -ExecutionPolicy Bypass -File Stash/tools/copy-game-libs.ps1 -GameRoot "C:\Program Files (x86)\Steam\steamapps\common\Schedule I"
dotnet build ScheduleOne-Filterwise -c Release
```

The DLL is in `ScheduleOne-Filterwise/bin/Release/net6.0/`. [Stash](https://github.com/DooDesch-Mods/ScheduleOne-Stash) holds the build files my mods share, and the
script copies the DLLs you need out of your own game. Pull requests are welcome.

## Community

[![DooDesch Mods on Discord](https://mods.doodesch.de/img/card.svg)](https://mods.doodesch.de)

## Credits

Made by DooDesch together with fadestyle, who brought ideas and did a lot of testing. The check mark icon is from [Lucide](https://lucide.dev) (ISC). This mod is written with help from generative AI tools (Anthropic Claude, OpenAI Codex).

## License

DooDesch API License - build on the API, do not copy the code. See [LICENSE.md](LICENSE.md).
