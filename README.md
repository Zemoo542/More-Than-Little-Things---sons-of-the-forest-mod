# More Than Little Things

A Sons of the Forest mod by Zemo. Features include enemy executions, helicopter crashes, bleeding, sharks, weapon rust, spreading fire, climbing and 14 items from The Forest. Each feature can be toggled in the mod settings.

## Install

1. Install RedLoader 0.8.6 and close the game.
2. Download the mod ZIP from [Releases](https://github.com/Zemoo542/More-Than-Little-Things---sons-of-the-forest-mod/releases/latest).
3. Extract the ZIP into your Sons of the Forest game folder. Both `Mods/MoreThanLittleThings.dll` and `Mods/MoreThanLittleThings/manifest.json` should be present.

The optional items from The Forest load from your own installation of that game.

See the [changelog](CHANGELOG.md) for execution settings and fixes.

## Build

Use .NET 6 and set `SOTF_GAME_DIR` to the game directory containing RedLoader. Run `dotnet build -c Release` to build and deploy to that directory.