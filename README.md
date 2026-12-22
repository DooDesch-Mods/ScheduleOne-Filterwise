# Filterwise

> 🛟 **Need help or found a bug?** Get support at [support.doodesch.de/filterwise](https://support.doodesch.de/filterwise).

Set a storage filter in seconds, and find any product in the Products app.

![Game](https://img.shields.io/badge/game-Schedule%20I-purple)
![MelonLoader](https://img.shields.io/badge/MelonLoader-0.7.3+-green)
[![Discord](https://mods.doodesch.de/img/badge.svg)](https://mods.doodesch.de)

## Storage, stations and vehicles

Open a slot's filter, pick whitelist or blacklist, then press **+ Add**.

- **Click an item** and it is on the filter. Click again to take it off.
- **Type a name and press Enter** to tick the first match. Type the next name right away.
- **All** ticks a whole group, or unticks it.
- **Hover an item** to read its name.
- **Esc** or a click outside closes the window.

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

## Install

1. Install [MelonLoader](https://melonwiki.xyz/) 0.7.3 or newer.
2. Put `Filterwise.dll` into the game's `Mods` folder.

## Multiplayer

Filters are the game's own, so they work with players who do not have the mod.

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

## Community

[![DooDesch Mods on Discord](https://mods.doodesch.de/img/card.svg)](https://mods.doodesch.de)

## License

DooDesch API License - build on the API, do not copy the code. See [LICENSE.md](LICENSE.md).
