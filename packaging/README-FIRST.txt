DGR ModKit 1.0.0 - texture modding toolkit for Drunken Goddess Reflux
=====================================================================

CONTENTS
  DGRModKit.exe          the app (browse, preview, replace, apply, export)
  DGRTex.exe             the patcher the app drives (also usable from a shell)
  CUE4Parse-Natives.dll  required by DGRTex (zlib / oodle support)
  libSkiaSharp.dll       required by DGRTex (image encoding)
  README.md              full documentation
  LICENSE                MIT

No game files are included in this archive.

BEFORE FIRST RUN - three things you must supply
  1. oodle-data-shared.dll -> place it NEXT TO DGRTex.exe
     It ships with Unreal Engine 5 games (usually in the game's
     Binaries\Win64 folder). It is proprietary and not redistributed here.
  2. texconv.exe (DirectXTex, MIT) -> next to DGRTex.exe, or set it in Options
     https://github.com/microsoft/DirectXTex/releases
  3. A .usmap mappings file matching YOUR game build (e.g. PUKEY.usmap)
     -> next to DGRTex.exe, or set it in Options.
     Listing and exporting textures works without it; patching needs it.

QUICK START
  1. Run DGRModKit.exe.
  2. Options -> set "Game folder" to the folder containing the game's .exe.
     The game exe, Paks folder and tool paths are filled in automatically.
  3. Options -> "Export textures..." -> pick an empty folder.
     This dumps every texture as PNG and offers to use the folder as
     your texture library.
  4. Select a texture, "Replace image...", then "Apply to game".
     CLOSE THE GAME FIRST - the containers are locked while it runs.

SAFETY
  * The first apply writes .bak copies of the game containers next to them.
  * "Restore vanilla" copies those .bak files back over the live ones.
  * Keep your own backup of the Paks folder as well.
  * A game update can invalidate the .bak files, the .usmap and any
    mod zips you shared.

Press F1 inside the app for the hotkey list.
