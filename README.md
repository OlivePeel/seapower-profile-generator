# Profile Generator

A Code/DLL mod for *Sea Power: Naval Combat in the Missile Age* (AnchorChain + BepInEx) that captures 1024px transparent PNG side-profile and top-down plan silhouettes with solid helicopter rotor blades.

**Steam Workshop:** https://steamcommunity.com/sharedfiles/filedetails/?id=3841308642

## Usage

- **In-game browser**: Press `Ctrl+Shift+P` to open the Profile Generator overlay. Search units, filter by mod or category, batch-save every unit in a mod, configure studio lighting/sun controls, toggle tight framing, and optionally copy output directly to the mod folder.
- **Console commands**:
  - `save_profile <ini_name>`
  - `save_plan <ini_name>`

## Building from Source

### Requirements

- [.NET SDK](https://dotnet.microsoft.com/download) (targeting `net472`)
- A *Sea Power* installation with BepInEx (`0Harmony.dll` in `BepInEx\core`)
- `AnchorChain.dll` (from AnchorChain's dev package), placed at `lib\AnchorChain.dll`

### Build

Using the .NET CLI:

```powershell
dotnet build -c Release /p:SeaPowerDir="<path-to-Sea Power>"
```

Or update the `GAME` path at the top of `build.bat` and run:

```cmd
build.bat
```

The build packages the mod to `dist\ProfileGenerator\` (`ProfileGenerator.dll` and `_info.ini`). When using `build.bat`, it also copies the packaged folder into `<GAME>\Sea Power_Data\StreamingAssets\ProfileGenerator` if that directory exists.

## Rights / License

All rights reserved. This source code is published publicly for transparency and *Sea Power* Steam Workshop verification. No permission is granted to reuse, modify, or redistribute this code without explicit permission from the author.
