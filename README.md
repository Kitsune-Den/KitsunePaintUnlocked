# KitsunePaintUnlocked

![KitsunePaintUnlocked — 302 paints running simultaneously](kitsune-paint-unlocked.png)

[![Download on Nexus Mods](https://img.shields.io/badge/Download-Nexus_Mods-da8e35?style=flat&logo=nexusmods&logoColor=white)](https://www.nexusmods.com/7daystodie/mods/10059)
[![7 Days to Die V2.6, V3.0 to V3.5](https://img.shields.io/badge/7_Days_to_Die-V2.6_%2F_V3.0_to_V3.5-8b0000?style=flat)](https://7daystodie.com)
[![License](https://img.shields.io/github/license/Kitsune-Den/KitsunePaintUnlocked?style=flat)](LICENSE)
[![GitHub stars](https://img.shields.io/github/stars/Kitsune-Den/KitsunePaintUnlocked?style=flat&logo=github)](https://github.com/Kitsune-Den/KitsunePaintUnlocked/stargazers)

**Breaks the hardcoded 255 paint texture limit in 7 Days to Die, raising it to 1023.**

Vanilla 7D2D caps paint textures at 255 across five separate engine layers. KitsunePaintUnlocked patches all five simultaneously using Harmony, allowing large paint packs like PyroPaints, CK Textures, and KitsunePaints to run together without conflict.

**302 total paints confirmed working** on a dedicated server with KitsunePaints + PyroPaints + CK Textures running simultaneously — something the community previously accepted as impossible.

## Requirements

- 7 Days to Die V3.0 (Dead Hot Summer) to V3.5 (V3.3 needs PaintUnlocked 1.4.3+, V3.5 needs 1.6.3+), or **V2.6** (PaintUnlocked 1.5.0+, with the V2.6 download -- see below)
- [OcbPaintUnlocked](https://github.com/Kitsune-Den/OcbPaintUnlocked) (KitsunePaintUnlocked-compatible fork of OcbCustomTextures, included in release)
- EAC **disabled** on server and all clients

## Installation

Each release ships three downloads:

- `PaintUnlocked-X.Y.Z.zip` -- the bundle (both mods). Use this for **manual installs**: extract into your `Mods/` folder.
- `0_PaintUnlocked-X.Y.Z.zip` and `OcbCustomTextures-X.Y.Z.zip` -- single-mod zips for **Vortex / mod manager users**. Install both. Vortex's 7DTD extension nests the bundle into a wrapper folder if you give it the combined zip; the per-mod zips install cleanly.

**On 7 Days to Die V2.6** (e.g. for Undead Legacy) use `PaintUnlocked-X.Y.Z-V2.6.zip` instead, or `0_PaintUnlocked-X.Y.Z.zip` plus `OcbCustomTextures-X.Y.Z-V2.6.zip` for Vortex. `PaintUnlocked.dll` is the same file for every game version; only the OcbCustomTextures fork is built separately, because V3.0 changed two game methods it calls. Mixing them up is caught at startup with a log message saying which download you need.

The V2.6 download's OcbCustomTextures (`0.8.0.10604` in 1.6.4) is the same DLL as the V2.6 build in 1.5.2, with only the version number moved on, so the Custom Avatars fix from 1.5.3 and the broken paint bundle repair from 1.6.2 are in the V3.x download only.

Steps:

1. **Back up your saves.** Existing worlds are migrated to the new chunk format on first load, and that is one-way: a migrated world needs PaintUnlocked to load. Loading it without PaintUnlocked (removed, disabled, or blocked by EAC) makes the game throw away and regenerate every chunk it reads, which wipes player builds. Since 1.6.1, putting PaintUnlocked back restores those chunks from the backups the game leaves behind. To revert, restore the backup. See the [FAQ](FAQ.md#my-base-disappeared--the-world-reset-to-fresh-terrain).
2. If you already have an `OcbCustomTextures` folder in `Mods/`, delete it entirely. The PaintUnlocked fork replaces it -- vanilla OcbCustomTextures is not compatible, and overwriting in place can leave stale files behind.
3. Install (manual or via Vortex) on **both the server and all connecting clients**. You should end up with two folders side-by-side under `Mods/`: `0_PaintUnlocked` and `OcbCustomTextures`. Mismatched installs cause disconnects.
4. Install your paint packs as usual (KitsunePaints, PyroPaints, CK Textures, etc.).
5. Load your world. The first load of a pre-PaintUnlocked world repacks every chunk on disk; the loading screen shows `PaintUnlocked: upgrading this save` with a chunk count, and a big explored world can take a few minutes. Before it starts, the save's `Region` folder is copied to `Region.pre-paintunlocked` next to it. If the game is closed part-way, the next load picks up where it stopped. When it finishes, a `paintunlocked.migrated` marker is written and later loads skip the scan. See the [FAQ](FAQ.md#do-i-need-a-new-world) for what happens to paints from packs installed before PaintUnlocked.

## What it patches

PaintUnlocked modifies five engine layers to break the 255 limit:

### Layer 1: Network wire format

`NetPackageSetBlockTexture` sends paint indices as a single `byte` field, in a fixed 19-byte layout that both ends must agree on (up to V3.2 `GetLength()` is hardcoded to match) -- adding bytes causes stream desync and instant disconnection.

PaintUnlocked uses a **field mutation prefix** on `write()`: for indices above 255, the `channel` byte is repurposed to carry the overflow. It is set to a marker in the range `0x80`-`0x83`, whose low two bits are bits 8-9 of the index, and the `idx` byte carries bits 0-7. The marker range deliberately excludes `0xFF`, which vanilla uses as its own "all channels" sentinel. Vanilla `write()` then serializes the modified fields through its normal `PooledBinaryWriter` path. For indices 0-254, the packet is byte-identical to vanilla.

On the receive side, `ProcessPackagePrefix` decodes the overflow from the channel field before vanilla `ProcessPackage` runs. This is reliable on both client and dedicated server, unlike `read()` prefixes which can be bypassed by JIT virtual dispatch.

### Layer 2: Chunk face storage (10-bit)

`Chunk.SetBlockFaceTexture`, `Chunk.GetBlockFaceTexture`, and `Chunk.Value64FullToIndex` use 8-bit masks and shifts to pack/unpack paint indices into an `Int64` per block. IL transpilers widen these to 10-bit (`0x3FF` mask, 10-bit shifts), supporting up to 1023 indices per face.

### Layer 3: Chunk storage width (64-bit)

`ChunkBlockChannel` stores `bytesPerVal` bytes per block position. Vanilla uses 6 bytes (48 bits) for textures -- only enough for 8 bits per face. PaintUnlocked patches the `ChunkBlockChannel` constructor to use 8 bytes (64 bits), providing room for 10 bits per face with 4 bits to spare.

### Layer 4: Paint ID allocation

Stock OCB hands each custom paint the first free slot, so IDs depend on what else loaded and can diverge between server and client. PaintUnlocked seeds `GetFreePaintID` at ID 256 on both sides (vanilla uses 0-183; 184-255 stays free for painting.xml mods), skipping any slot that's already taken, so allocation is identical. Paints that would land above 1023 are dropped with an error, since a block face can't store them. The paint ID is independent of the paint's GPU texture slot (`TextureID`), so the floor has nothing to do with the texture array. The OcbCustomTextures fork resizes `BlockTextureData.list` when more paints are registered.

### Layer 5: Prefab texture re-encoding

Prefab placement uses `GetSetTextureFullArray` to write pre-packed Int64 texture values where faces are at 8-bit positions. PaintUnlocked re-encodes these to 10-bit positions before they enter the chunk, preventing custom textures from bleeding onto POI buildings.

### Stable paint IDs across restarts and players

Custom paint IDs are assigned in load order, so adding or removing a paint pack would otherwise shift them and repaint existing blocks with the wrong texture. PaintUnlocked records each world's custom paint IDs by name in `paintunlocked.idmap` in the save folder and reuses them on every load, and the server sends its mapping to each client on connect so every player agrees on which ID is which paint.

### Network buffers

The wider chunk storage makes every chunk-texture network payload about a third larger, which can overrun vanilla's fixed 32 KiB per-player connection buffers during the join burst. PaintUnlocked widens them to 256 KiB after vanilla sets them up (on V3.3 this includes the new package staging buffer).

### UI fixes

- **Toolbar thumbnails**: The game truncates paint IDs to a byte (`conv.u1`) before storing in `itemValue.Meta`, causing wrong thumbnails for custom paints. A transpiler removes the byte cast so the full paint ID is preserved (handles both the pre-V3.3 field and the V3.3 property).
- **Background texture protection**: A finalizer on `updateBackgroundTexture` catches exceptions for paint IDs beyond the atlas size, keeping the UI functional.
- **Stale paint selection**: A paint tool can remember a paint from a pack that is no longer installed. A guard on `XUiC_MaterialStackGrid.SetMaterials` keeps that from throwing every frame and wedging the paint menu.

### Console commands

Available in the F1 console:

- `pu_audit` -- lists custom paints that share a name (duplicate names across packs make paint sync ambiguous), and shows whether this world's paint ID map is present
- `pu_debug <paintID>` -- dumps BlockTextureData, TextureID, uvMapping, and GPU slot for a paint
- `pu_debug channels` -- shows ChunkBlockChannel array info for the chunk at the player's position
- `pu_debug toolbar` -- dumps the current paint tool's Meta value and BlockTextureData lookup

## Compatibility

- Works with any OcbCustomTextures-based paint pack
- Backward compatible: indices 0-254 are wire-identical to vanilla
- Compatible with custom POI packs (Fluffy Panda, etc.) -- prefab textures are re-encoded automatically
- Existing worlds are migrated automatically on first load (v1.1.0+)
- **Required on the server and every client** -- see the [FAQ](FAQ.md#does-the-server-and-client-need-it)
- **Requires the PaintUnlocked-compatible OcbCustomTextures fork** (included in release)

## Troubleshooting

### `Failed initializing ModAPI instance on mod 'PaintUnlocked'`

Accompanied by one of:

```
IL Compile Error (unknown location) ---> Unexpected null in
  DMD<OpaqueTextures::InitOpaqueConfig> @ IL_0132:
  call System.String Localization::Get(System.String,System.Boolean)
```
```
MissingMethodException: Method not found: string .Localization.Get(string,bool)
```

Your `OcbCustomTextures` is an old build made for 7 Days to Die V2.x. V3.0
replaced `Localization.Get(string, bool)` with `Get(string, bool, string)`, so
that build calls a method the game no longer has -- it cannot register custom
paints on V3.x with or without PaintUnlocked.

Fix: delete the `OcbCustomTextures` folder from `Mods/` and replace it with the
`OcbCustomTextures-X.Y.Z.zip` from this release. Installing
`0_PaintUnlocked-X.Y.Z.zip` on its own (the usual Vortex path) leaves whatever
OcbCustomTextures you already had in place -- install **both** per-mod zips.

Since v1.4.2 this no longer aborts mod load: PaintUnlocked logs an
`INCOMPATIBLE OcbCustomTextures` block naming the folder it found, and the rest
of the mod still installs. Custom paints will not work, and worlds may not
load, until OCB is updated. The main menu shows the same warning.

### `Loading and parsing 'painting.xml' failed` / `Index was outside the bounds of the array`

The CustomTextures.dll PaintUnlocked hooked into is **stock** OcbCustomTextures,
not the fork. Stock OCB keeps the paint list at 256 slots, so the first custom
paint at ID 256 overflows it. When the only OCB folder is the one from the zip,
the stock copy usually comes from another mod that bundles it, either in a
folder that sorts before `OcbCustomTextures` (the game skips the later one with
the same mod name) or under a different mod name.

Fix: search `Mods/` for `CustomTextures.dll` and delete every OCB copy except
the `OcbCustomTextures` folder from this release. See the
[FAQ](FAQ.md#paintingxml-index-was-outside-the-bounds-of-the-array).

PaintUnlocked checks for this at startup. It logs
`NON-FORKED OcbCustomTextures DETECTED` (or `MORE THAN ONE OcbCustomTextures
INSTALLED`) followed by the path of every copy it found, and shows a warning on
the main menu. **Don't open a world until it is gone:**

| Original OCB | What happens with PaintUnlocked |
|---|---|
| 0.8.0 and older, game V3.2 and newer | The world never opens. |
| 1.0.0 and newer | The world opens, but every custom paint placed with PaintUnlocked shows up as a wrong vanilla paint. |

With 1.0.0, putting the fork back brings your paints back, except on blocks you
painted in the meantime. Those need repainting. OCB 1.0.0 also goes past 255
paints, but it stores them in a different way, so the two can't share a world.

## Known limitations

- Picking a paint from the menu while holding a building block (to place it pre-painted) goes through `TextureIdxToTextureFullValue64`, which is not patched yet: it works for paint IDs up to 255, but custom paints (256+) place as the wrong paint. Painting placed blocks with the brush, including "paint all sides", is unaffected.
- The 7th face slot ("Middle": the frame parts inside window shapes, hollow counters, `logsHalfCorner`) can't hold a paint of its own, in vanilla or here. Since 1.5.1 PaintUnlocked stores it as "same paint as one of the sides": "paint all sides" covers it, and clicking a Middle part works if one of the block's sides already has that paint. See the [FAQ](FAQ.md).
- All textures share one GPU texture array capped at 2048 slots (a graphics API limit), and vanilla uses 407 of them. A 2×2 paint takes 4 slots, so large multi-tile packs can fill it before the 768 custom paint IDs (256-1023) run out. Since 1.5.2 the fork skips whatever doesn't fit and logs one clear error, instead of crashing the whole paint load. See the [FAQ](FAQ.md).
- Migration is one-way: once a world has been converted to the 10-bit chunk format, it needs PaintUnlocked to load. Without it, the game can't read the chunks and regenerates them from the world map, so player builds disappear. Back up saves before the first load, and keep PaintUnlocked (and EAC off) for that world from then on. If it happens anyway, 1.6.1 and later put the lost chunks back from the game's `error_backup_*.bak` files on the next load with PaintUnlocked, and keep chunks the game saved without it instead of discarding them. See the [FAQ](FAQ.md#my-base-disappeared--the-world-reset-to-fresh-terrain).
- Custom paints from packs you had installed *before* PaintUnlocked may need to be re-applied after migration: their IDs move from below 256 to 256+, and blocks painted earlier still reference the old IDs. Vanilla paints survive intact. See the [FAQ](FAQ.md).
- V3.3: v1.4.3 was verified against the V3.3 b17 experimental dedicated server, and a V3.3.0 (b18) client has since joined a V3.3.0 (b18) dedicated server running it with no PaintUnlocked errors. Picking and placing paints above 255 from a 3.3 client has not been exercised yet.
- `Graphics.CopyTexture` mip level warnings may appear for paint packs with mismatched texture mip counts. These are cosmetic and come from the paint packs, not PaintUnlocked.

## Building from source

Copy these from your 7D2D install's `7DaysToDie_Data/Managed/` into `7dtd-binaries/`:

- `Assembly-CSharp.dll`
- `Assembly-CSharp-firstpass.dll`
- `UnityEngine.dll`
- `UnityEngine.CoreModule.dll`
- `0Harmony.dll`
- `CustomTextures.dll` (from OcbCustomTextures fork)
- `LogLibrary.dll`

Then:

```
dotnet build PaintUnlocked.csproj -c Release
```

Output: `bin/Release/net48/PaintUnlocked.dll`

The mod folder is that DLL, `ModInfo.xml` and the `Config` folder. `Config` holds the
main menu warning's texts, as `Localization.csv` for V3.x and an identical
`Localization.txt` for V2.6. Edit them in `tools/loc/build-localization.py` and run it.

## Versioning

PaintUnlocked and the OcbCustomTextures fork are versioned together to prevent version mismatches.

- **PaintUnlocked**: semver (e.g. `1.0.0`), drives the shared version
- **OcbCustomTextures fork**: `{upstream base}.{pu build}` (e.g. `0.8.1.10402` =
  upstream 0.8.1 carrying PaintUnlocked 1.4.2), where the fourth part encodes the
  PaintUnlocked version as `major*10000 + minor*100 + patch`

Both version numbers are bumped together on every release.

The V2.6 build of the fork uses upstream base `0.8.0` (the V2.x line) instead of
`0.8.1`, e.g. `0.8.0.10500`, so the log line tells the two builds apart. It is the
same source compiled against the V2.6 game assemblies; `pack-release.ps1 -Variant V2.6`
packs it.

The fork's fourth part exists so the fork is identifiable from the log line
`Loaded Mod: OcbCustomTextures (...)` alone -- stock upstream reports a bare
three-part version, and PaintUnlocked's incompatible-OCB diagnostic prints
whatever it finds. Earlier releases used a `-pu{version}` suffix instead
(`0.8.0-pu1.0.1`); that was dropped because `Mod.ParseModInfo` runs the string
through `Version.TryParse`, which rejects a non-numeric suffix, leaving
`Mod.Version` null. A null `Mod.Version` logs "does not define a valid Version"
on every boot **and** makes the `mod_version()` XML-patch condition read the
fork as `0.0`, so any paint pack gating on it sees the wrong number. A four-part
number parses cleanly and stays just as distinguishable.

The encoding is only reversible while minor and patch each stay below 100 --
`major*10000 + minor*100 + patch` collides above that. `pack-release.ps1`
enforces this, along with both ModInfo versions matching the release, before it
writes any zip.

## Packaging a release

Once a build is staged in `PaintUnlocked-X.Y.Z/`, run:

```powershell
./pack-release.ps1
```

This auto-detects the highest staged version and produces three zips: the bundle (`PaintUnlocked-X.Y.Z.zip`) plus the two single-mod zips (`0_PaintUnlocked-X.Y.Z.zip`, `OcbCustomTextures-X.Y.Z.zip`) for Vortex installs. Each zip's structure is verified before the script exits. Pass `-BundleOnly` or `-PerModOnly` to regenerate just one set.

## License

[CC BY-NC-SA 4.0](LICENSE), with an extra permission for servers that make money: see [NOTICE.md](NOTICE.md). In short: play it, change it and share it, with credit, not for sale, and with changed versions under the same license.

## Credits

- [ocbMaurice](https://github.com/OCB7D2D) for OcbCustomTextures, the foundation this builds on
- The 7D2D modding community for the paint packs that inspired this work
