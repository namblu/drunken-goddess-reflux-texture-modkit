# DGR ModKit

A texture modding toolkit for **Drunken Goddess Reflux** (Unreal Engine 5.8 / IoStore).

Two pieces:

- **DGRModKit** - a WinForms browser/editor: browse every texture in the game, preview it,
  replace it with a PNG, revert single textures, apply everything to the installed game,
  and export a distributable mod zip.
- **DGRTex** - the command-line engine behind it: reads the game's `.utoc`/`.ucas`
  containers, exports textures as PNG, and patches replacement pixels back into the
  containers (rebuilding the container and recompressing with Oodle).

Nothing from the game is included in this repository: no containers, no textures, no
mappings, no Oodle binaries.

## Features

- Browse 1,000+ textures in a folder tree with thumbnails and a large preview.
- "Modified only" filter and a live list of your edits.
- Replace a texture with any PNG; it is resized and encoded to the texture's native
  pixel format before patching.
- Per-texture revert (keeps the original PNG under `_vanilla/`).
- Apply all edits in place: the game's base container is patched, with a one-time
  `.bak` backup and a one-click **Restore vanilla**.
- Export a mod zip laid out for another PC: extract it into the game folder and done.
- Export the original (vanilla) containers as a zip.
- Export the whole texture set as a PNG tree ready to be used as the library.
- Keyboard shortcuts for everything (see below).

## Requirements

- Windows 10/11 x64.
- [.NET 10 SDK](https://dotnet.microsoft.com/download) to build; .NET 10 Desktop
  Runtime to run.
- A legal copy of the game.
- `oodle-data-shared.dll` next to `DGRTex.exe`. It ships with Unreal Engine games and
  is **not** redistributable here.
- `texconv.exe` from [DirectXTex](https://github.com/microsoft/DirectXTex) (MIT),
  used to resize/encode PNGs.
- A `.usmap` mappings file matching the installed game build (for example
  `PUKEY.usmap`). It is generated per game build and is not included.

## Build

```bat
dotnet build DGRTex\DGRTex.csproj -c Release
dotnet build DGRModKit\DGRModKit.csproj -c Release
```

Then:

1. Copy `oodle-data-shared.dll` next to `DGRTex\bin\Release\net10.0\DGRTex.exe`.
2. Either put `texconv.exe` and your `.usmap` next to `DGRTex.exe`, or point to them in
   the app's Options dialog (recommended).
3. Run `DGRModKit\bin\Release\net10.0-windows\DGRModKit.exe`.

## Configure

Open **Options...** (or press `Ctrl+,`). Every path is configurable; no rebuild needed.

| Field | Meaning |
|---|---|
| Game folder | Folder that contains the shipping `.exe` |
| Game exe | What **Launch game** starts (always launched directly, never through Steam) |
| Paks folder | Folder with the `-Windows.utoc` / `.ucas` containers |
| Texture library | Folder of PNGs that mirror the game's asset paths |
| Editor program | Program used by **Open in editor**; blank means the Windows default app |
| DGRTex tool | `DGRTex.exe` built above |
| texconv tool | `texconv.exe`; blank means "next to DGRTex.exe" |
| Mappings file | `.usmap` for this game build; blank means "PUKEY.usmap next to DGRTex.exe" |

Settings are stored in `%APPDATA%\DGRModKit\settings.json`.

## Texture library

The library is a plain folder of PNGs whose subfolders mirror the game's asset paths,
for example:

```
G:\Textures\
  PUKEY_GODDESS_SHOT_TRICK\
    Content\Bacchus\Art\Environment\Prop\Texture\T_Apple01_C.png
```

You do not need to assemble it by hand: **Options -> Export textures...** extracts every
texture from your installed game into a folder and offers to use it as the library.
It also records a baseline (`_baseline.json`) so untouched PNGs start out as "vanilla".

## Typical workflow

1. Pick a texture in the tree/grid (or search).
2. **Replace image...** (`F2`) and choose your PNG.
3. **Apply to game** (`Ctrl+Enter`). Close the game first; the container is locked
   while it runs. The first apply writes `.bak` copies of the containers.
4. **Launch game** (`F9`) and look at it. Bad edit? **Revert** (`Ctrl+Z`) restores the
   PNG in the library; apply again.

**Restore vanilla** (`Ctrl+Shift+R`) copies the `.bak` containers back over the live
ones, undoing every applied texture at once. It does not touch your PNG library, so
applying again re-applies your edits.

## Exporting a mod

**Export mod...** (`Ctrl+E`) builds a zip like:

```
PUKEY_GODDESS_SHOT_TRICK/Content/Paks/PUKEY_GODDESS_SHOT_TRICK-Windows.utoc
PUKEY_GODDESS_SHOT_TRICK/Content/Paks/PUKEY_GODDESS_SHOT_TRICK-Windows.ucas
README.txt
```

On the other PC: close the game, extract the zip into the folder that contains the
game's `.exe`, allow it to overwrite, and start the game directly.

The zip is large (about the size of the game container, ~370 MB) because this game
only mounts its monolithic container - there is no small override-pak directory to
drop files into. The archive is stored uncompressed since the container is already
Oodle-compressed.

**Options -> "Advanced: export vanilla containers"** makes the reverse zip from the
`.bak` copies, for undoing a mod on another machine.

## Hotkeys

| Key | Action |
|---|---|
| `F1` | shortcut help |
| `F2` | replace selected image |
| `F3` / `Enter` | open selected texture in the editor |
| `Ctrl+Z` | revert selected texture |
| `F5` | rescan library |
| `F9` | launch game |
| `Ctrl+Enter` | apply modified textures |
| `Ctrl+E` | export mod zip |
| `Ctrl+Shift+R` | restore vanilla container |
| `Ctrl+F` / `Esc` | focus search / clear search |
| `Ctrl+D` | toggle "Modified only" |
| `Ctrl+L` | pick texture library |
| `Ctrl+O` | open current folder |
| `Ctrl+,` | options |
| `Backspace` / `Alt+Left` | up one folder |

## CLI (DGRTex)

```
DGRTex <mode> <paks-folder> [out-dir] [filter]
```

| Mode | Purpose |
|---|---|
| `list` | list container entries matching the filter |
| `paths` | write every entry path to `out-dir\paths.txt` |
| `info` | dump texture metadata (dimensions, format, mips, blocks) |
| `export` | export matching packages to PNG |
| `exportall` | export every texture in the game to a PNG tree |
| `dumpchunk` | write matching container entries (decompressed) to disk |
| `patch` | patch one package: `patch <paks> <out> <filter> <image> [install]` |
| `patchset` | patch packages whose PNGs are in a folder |
| `apply` | patch everything listed in a manifest |
| `restore` | copy `.bak` containers back over the live ones |

`apply` manifest format - one line per texture, tab (or `|`) separated:

```
PUKEY_GODDESS_SHOT_TRICK\Content\...\T_Example.uasset<TAB>G:\my\textures\T_Example.png
```

If the third argument to `apply` is `inplace` (or omitted) the game's containers are
patched directly; otherwise it is treated as an output folder and the installed game
is left untouched.

Environment variables: `DGR_PAKS`, `DGR_OUT`, `DGR_USMAP`, `DGR_TEXCONV`.

## How it works

- Containers are parsed with [CUE4Parse](https://github.com/FabianFG/CUE4Parse)
  (Apache-2.0).
- A replacement PNG is encoded to the texture's pixel format and dimensions with
  `texconv`, then only the top mip (mip 0) is replaced - either in the package chunk
  or in a sibling `.ubulk` entry.
- The affected 64 KiB compression blocks are recompressed with Oodle (Kraken /
  Leviathan / LZNA, whichever is smallest), and the `.ucas` is rebuilt with an updated
  block table in the `.utoc`.
- Untouched blocks are copied byte-for-byte.
- **Restore vanilla** simply copies the `.bak` containers over the live ones.

## Limitations

- Only mip 0 is replaced; lower mips still contain the original image (usually only
  visible at distance).
- Containers are rebuilt for the exact game build they came from. A game update can
  invalidate the `.bak`, the `.usmap`, and exported mod zips.
- Textures in formats without a texconv mapping (or with unusual layouts) are skipped
  and reported, not silently ignored.
- Some materials sample a sibling texture (`_N`, `_MI`, ...); editing the `_C` file does
  not always change what you see.
- The tool never talks to Steam and never modifies anything except the container
  folder you configure.
- The build prints `NU1902`/`NU1903` advisories for `SixLabors.ImageSharp` 3.1.12, which
  `CUE4Parse-Conversion` pulls in. The patched 3.2+ line needs a paid Six Labors license,
  so it is not referenced here. Only image files you explicitly open are decoded.

## License

MIT - see [LICENSE](LICENSE).

## Credits

- [CUE4Parse](https://github.com/FabianFG/CUE4Parse) - Apache-2.0.
- [DirectXTex / texconv](https://github.com/microsoft/DirectXTex) - MIT.
- Oodle is property of Epic Games / RAD Game Tools; its runtime is not distributed here.

## Disclaimer

This project is unofficial and not affiliated with the game's developer or publisher.
It contains no game assets. You need to own the game, and you are responsible for how
you use the tool. Modding may break saves or the installation; keep backups.
