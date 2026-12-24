# PaintUnlocked FAQ

## "I installed PaintUnlocked on an existing world and my custom paints are gone"

This is expected behaviour, not a bug. Here's what's going on.

When you install a paint pack like PyroPaints or CK Textures *without* PaintUnlocked, the game registers those custom paints in the free IDs below 256 (vanilla V3.2 has 156 paints spread across IDs 0-183, so custom paints fill the gaps and the slots above). When PaintUnlocked is enabled, custom paints register at ID 256 and up instead (512 and up before 1.6.0), so they get the same IDs on the server and every client no matter what else loaded.

The migration system updates how chunk data is stored on disk, but it can't follow paints to their new IDs — a block that used to say "paint ID 200" still says 200, but in the new world that slot doesn't point to your custom paint anymore. So those blocks render as unpainted.

**Vanilla paints are unaffected**: their IDs stay stable.

**Fix:** Repaint the affected blocks. Your existing custom paint packs all still work, they're just at different IDs now, so picking them again from the paint menu and applying them gets you back where you were.

This only happens once, when first installing PaintUnlocked. After that, the IDs are stable for that world.

---

## "painting.xml Index was outside the bounds of the array"

You're using the wrong OcbCustomTextures.

PaintUnlocked ships with a special fork of OcbCustomTextures that handles the larger paint ID range. If you downloaded OCB separately from NexusMods, it doesn't have the changes needed and will crash when it tries to register custom paints above ID 255.

**Fix:** Delete your OcbCustomTextures folder entirely. Extract both folders from the PaintUnlocked zip - `0_PaintUnlocked` AND `OcbCustomTextures`. They're a matched pair. Both must come from the same zip.

**Already did that and it still happens?** Then another mod is carrying its own copy of OCB. Some paint packs, texture mods and overhauls bundle stock OcbCustomTextures inside their own folder, and nothing on their mod page says so. A giveaway: if you remove PaintUnlocked and its OCB and still have more than vanilla's 156 paints in the menu, whatever is adding the extras brought its own OCB.

To find it, open your `Mods` folder and search it (Windows search box, top right) for `CustomTextures.dll`. There must be exactly **one** result, inside the `OcbCustomTextures` folder from the PaintUnlocked zip. Delete every other OCB copy; the paints from those mods will still load, through the fork. Also check for a second folder that is OCB under a different name (for example `0_OcbCustomTextures`). The game loads mod folders alphabetically and skips a later one with the same mod name, so a stock copy that sorts first silently replaces the fork.

Newer PaintUnlocked versions check for all of this when the game starts. Look in your log for:

```
[PaintUnlocked] NON-FORKED OcbCustomTextures DETECTED
[PaintUnlocked] You're using a non-forked OcbCustomTextures. ...
[PaintUnlocked] Stock OCB in use: <the folder to delete>
```

or `MORE THAN ONE OcbCustomTextures INSTALLED`. The lines after it name every copy it found. The main menu shows a warning too. Don't open your world until the extra copy is gone.

---

## "Can I use the original OcbCustomTextures 1.0.0 instead?"

No. The original OcbCustomTextures can go past 255 paints by itself since 1.0.0, but it stores them in a different way than PaintUnlocked. With both installed, your world opens and every custom paint you placed with PaintUnlocked shows up as a wrong vanilla paint.

**Already opened your world that way?** Your paints are not lost. Quit, delete the original OcbCustomTextures, and put the one from the PaintUnlocked zip back. Everything returns except the blocks you painted in the meantime, which you have to repaint.

The original 0.8.0 and older don't work either: on game V3.2 and newer the world never opens.

---

## "Paint icons are black/blank"

Two possible causes:

1. **OcbCustomTextures isn't installed at all.** The paint IDs get registered but there's nothing loading the actual texture images into the GPU. You need OCB.

2. **Your paint pack's .unity3d bundles are missing or broken.** The painting.xml references Atlas_001.unity3d (etc.) but those files either don't exist in the Resources folder or failed to build. If you made the pack with KitsunePaint, re-download it from [paint.kitsuneden.net](https://paint.kitsuneden.net) - the bundle builder was updated recently.

---

## "Paint menu is empty after reloading my save"

If you're on v1.0.4 or earlier, update to v1.0.5. There was a bug where the paint ID counter didn't reset properly when you quit to menu and reloaded on a listen server (P2P hosted game). The IDs would drift and your custom paints would vanish from the menu.

Also double-check you're using the OcbCustomTextures from the PaintUnlocked zip. The original from NexusMods doesn't pre-size the paint registry correctly.

---

## "Do I need a new world?"

**No.** As of v1.1.0, PaintUnlocked migrates existing worlds automatically.

The first time you load a pre-PaintUnlocked world with the mod installed, you'll see something like this in the log:

```
[PaintUnlocked] Migration sentinel NOT found — treating world as legacy 8-bit
[PaintUnlocked] EagerMigrator: starting scan of N chunks
[PaintUnlocked] EagerMigrator: scan complete in Xms. N migrated, 0 failed
[PaintUnlocked] Migration complete. Sentinel written
```

The world load waits while it rewrites every chunk on disk from 48-bit to 64-bit texture storage. It costs a few milliseconds per chunk: a small testbed save is done in a second, an explored world with ~40,000 chunks takes around three minutes on a fast PC, and a fully explored 8k/10k map takes longer. The loading screen shows `PaintUnlocked: upgrading this save` with a chunk counter the whole time, so it's working, not frozen. Once it's done, a marker file (`paintunlocked.migrated`) is written to the save folder, and subsequent loads skip the scan entirely.

Before touching anything it copies the save's `Region` folder to `Region.pre-paintunlocked` (skipped, with a log warning, if the disk doesn't have room). Delete that folder once you're happy with the world. Closing the game during the upgrade is safe: every converted chunk is recorded in `paintunlocked.migrating`, and the next load continues from there.

**One caveat:** if you were using custom paint packs *before* installing PaintUnlocked, those paints will appear unpainted after migration — see the entry above. Vanilla paints survive the conversion intact.

---

## "Stuck on 'Configuring splatmaps' when loading my save"

Versions up to 1.4.4 ran the save upgrade above without updating the loading screen. The game sat on "Configuring splatmaps" (and Windows could call it Not Responding) until every chunk was done, which on a big save took minutes. Update PaintUnlocked: the upgrade now shows its progress.

If you closed the game during one of those long loads, 1.4.4 and older lost track of the chunks it had already converted, and the next load threw them away (`EXCEPTION: In load chunk ... Attempted to read past the end of the stream` in the log, terrain regenerated). The current version recognises those converted chunks and keeps them, so load the save with the update **before** playing it again on the old version. Any chunk already thrown away left an `error_backup_*.bak` file in the save's `Region` folder; those can't be put back automatically.

---

## "My base disappeared" / "The world reset to fresh terrain"

This happens when a world that has been played with PaintUnlocked is loaded **without** PaintUnlocked running.

PaintUnlocked stores paint in a wider format, and it does that for every chunk in the world, painted or not. The game on its own can't read that format. When it fails to read a chunk, it treats the chunk as corrupt: it saves a copy of it as `error_backup_*.bak` in the save's `Region` folder, throws it away and generates it again from the world map. So your builds vanish chunk by chunk as you walk around, and the original terrain and POIs come back in their place. The log shows `EXCEPTION: In load chunk ... Attempted to read past the end of the stream` and has no `[PaintUnlocked]` lines.

Common ways PaintUnlocked ends up missing:

- It was removed or disabled for that save, or a server update or modpack change dropped it.
- EAC was turned on. EAC silently blocks mod DLLs, so the game loads without PaintUnlocked.
- It failed to load. Check the log for `Failed initializing ModAPI instance on mod 'PaintUnlocked'`, and see the [README](README.md#troubleshooting).
- On a server, the **server** loaded the save without it.

**What to do:**

1. Stop playing that save. Every minute it runs, more chunks get thrown away and saved over.
2. Copy the whole save folder somewhere safe before you do anything else.
3. Put **PaintUnlocked 1.6.1 or later** back (EAC off) and load the save. Chunks the game never loaded while PaintUnlocked was missing are still intact and load normally.
4. Since 1.6.1, PaintUnlocked puts the thrown-away chunks back by itself when the world loads. It reads the `error_backup_*.bak` files the game left in the `Region` folder, and the log says `Lost-chunk check done: N restored`. Check that your base is back.

How the automatic restore works, and its limits:

- It only uses backups of PaintUnlocked chunks, and only where the chunk in the save now is missing, or is a vanilla chunk the game generated while PaintUnlocked was missing. A chunk PaintUnlocked has saved since then is left alone.
- Anything built *in a thrown-away chunk* while PaintUnlocked was missing is replaced by the restored original. The replaced chunk is kept as `paintunlocked_replaced_*.comp.bak`, and the used backup is renamed to `paintunlocked_restored_*.bak`.
- Chunks the game saved without PaintUnlocked that were never thrown away (new areas you explored or built in) are kept and converted, not discarded.
- The game keeps only one backup per chunk. Loading the save with **PaintUnlocked 1.6.0 or older** after the loss throws the regenerated chunks away too, and their backups overwrite the original ones. So go straight to 1.6.1 or later.

If the restore can't bring something back, restore a backup of the save from before the loss.

Removing PaintUnlocked from a world is one-way, the same as installing it. To stop using it, start a new world, or restore a backup from before PaintUnlocked's first load. That first load copies the save's `Region` folder to `Region.pre-paintunlocked`, but anything you built since then isn't in that copy.

---

## "Paint all sides leaves one part unpainted"

That part is the block's 7th face, "Middle". Besides its six sides, a block shape can have geometry that isn't on the outside of the block: the frame pieces inside the window shapes, the inside of the hollow counters, `logsHalfCorner`. About 130 shapes have one. The game stores paint for six faces only, so in vanilla the Middle part always shows the block's default texture, and "paint all sides" skips it.

Since 1.5.1 PaintUnlocked remembers Middle as "the same paint as one of the sides" in four spare bits it has left over:

- **Paint all sides** now paints the Middle part too.
- **Clicking a Middle part** with the brush works if one of that block's sides already has the paint. Otherwise nothing changes (same as vanilla), and the log says why.
- The Middle part **follows its side**: repaint that side and the Middle part changes with it.

Blocks painted before 1.5.1 keep their unpainted Middle until you paint them again with paint all sides.

---

## "Does the server AND client need it?"

Yes. Both.

The server needs PaintUnlocked to handle the wider chunk storage and network encoding. The client needs it to decode paint IDs above 255 and display them correctly. If either side is missing the mod, you'll get crashes or wrong textures.

Both `0_PaintUnlocked` and `OcbCustomTextures` (from the zip) on both server and every client.

---

## "One player sees the wrong paints on a server"

Everyone else sees a block's paint correctly, but one player sees a different paint there, and what they paint can come out as a different paint for everyone else.

When you join, the server sends your game its paint ID list, so both sides agree on which number means which paint. Before 1.5.4 the server could send that list to the wrong player when someone else was already online, and the player who was joining kept their own numbering. That only shows when the two differ, for example when the world's paint ID list has gaps left by a paint pack that was removed.

**Fix:** Update the server and every client to 1.5.4 or later. To check, the server log has `[PaintUnlocked] Sent paint ID mapping to <player>` each time someone joins, and it should name the player who just joined.

On older versions, the first player to join after a server restart gets the list; later players may not.

---

## "How many custom textures can I have?"

Two limits, and the second one is usually the one you hit first.

**Paints: up to 768 custom, on top of vanilla's own.** Custom paints get IDs 256 through 1023 (1023 is the highest ID a painted block face can store), and vanilla keeps its 156 paints below that, in IDs 0-183. For comparison, vanilla was hardcapped at 255. Before 1.6.0 custom paints started at 512, which left room for only 512 of them.

Worlds from before 1.6.0 keep every paint exactly where it was. Paints you add later fill IDs 256-511 first, since no older release ever used them.

**Texture slots: 2048 in total, vanilla included.** Every texture lives in one big texture array on your graphics card, and 2048 is a hard limit of the graphics API that no mod can raise. Vanilla uses 407 of them, which leaves 1641 for packs. A 1×1 paint takes one slot, but a 2×2 paint takes four, so big multi-tile packs fill this up fast. For example, CK Textures N Paints and CK Textures N Paints Vol II together use 1628 slots, which leaves room for only 13 more.

---

## "Too many custom textures: they need N texture slots, but your graphics card supports at most 2048"

Your paint and texture packs together need more texture slots than the 2048 a graphics card can hold (see above). Since 1.5.2, OcbCustomTextures loads everything that fits and skips the rest, so the last N textures are missing from the paint menu. Everything else works.

Before 1.5.2 this showed up as `Texture2DArray has out of range depth (got N max supported 2048)` followed by `Loading and parsing 'painting.xml' failed`, and every custom paint broke.

**Fix:** Remove a texture or paint pack (move its folder out of `Mods`) until you're under the limit. Packs load alphabetically by folder name, so the textures that get skipped are the ones from the pack whose folder name sorts last.

---

## "Too many custom paints: a painted block can store paint IDs up to 1023"

Your packs register more than the 768 custom paints that fit in IDs 256-1023. A block face stores its paint in 10 bits, so a paint with a higher ID would get saved as a different paint. Before 1.6.0 that's exactly what happened: the paint showed up fine in the menu, but painting with it put down a vanilla texture instead. Since 1.6.0 PaintUnlocked skips the paints past the limit, so they're missing from the paint menu, and logs this error with the first few names.

**Fix:** Remove a paint pack until you're under the limit. As with texture slots, the paints that get skipped come from the pack whose folder name sorts last.

---

## "Does it work with [paint pack name]?"

If the paint pack uses OcbCustomTextures (most of them do), yes. We've tested with PyroPaints, CK Textures N Paints, and KitsunePaints. Custom POI packs like Fluffy Panda also work correctly.

The only requirement is that both PaintUnlocked and the included OcbCustomTextures fork are installed. The paint packs themselves don't need any changes.

---

## "The game crashes a second or two after I spawn" (with paint packs)

Look in your client log just before the crash. If you see `The file 'none' is corrupted!` and, a little earlier, while paints were loading (between `[PaintUnlocked] GetFreePaintID seeded` and `Loaded (local): painting`), lines like `The referenced script on this Behaviour (Game Object 'farmTruckEmptyPrefab') is missing!` naming vanilla objects, a paint pack with broken bundles is the cause.

Some paint packs were built with a tool that left a broken table inside each `Atlas_XXX.unity3d`: Kitsune Washitsu up to 0.7.7, and packs made with the KitsunePaint web tool or its DIY kit since April 2026. Loading such a bundle makes the game read past the end of that table and damage random game objects, and the game crashes later when it uses one of them. It doesn't happen every time, so a relaunch often works.

**Fix:** update to PaintUnlocked **1.6.2 or later** (V3.x download). Its OcbCustomTextures checks every paint bundle before loading it and loads a repaired copy from memory when the table is broken. The log then says `Loading a repaired copy from memory` once per bundle. Nothing on disk changes and paints keep their ids. Rebuilding the pack with a fixed tool, or updating Kitsune Washitsu to 0.7.8 or later, removes the warning.

The crash happens in each player's own game, so every player needs 1.6.2. Update the server too, so the versions match.

---

## "My Custom Avatars thumbnails turned yellow"

With Custom Avatars (by Alter) and OcbCustomTextures both installed, the small avatar pictures in the Custom Avatars list can turn into flat yellow squares once a world starts. Both mods keep working, and only those pictures are affected.

Custom Avatars draws them once at the main menu and keeps them only on the graphics card. While OcbCustomTextures builds the paint textures it switches the game's texture quality to full for a moment and back. The game reloads its textures when that happens, and those pictures come back empty. The standard OcbCustomTextures does the same.

Since 1.5.3 the included OcbCustomTextures asks Custom Avatars to draw them again once it is done.

**Fix on older versions, or if you still see yellow:** in the world, open Options, then Video, change any setting and apply. Custom Avatars redraws its pictures whenever the video options are saved.

---

## "I'm getting NullReferenceException in updateBackgroundTexture"

That's expected and harmless. It's our mod catching a null reference when the game tries to render a toolbar thumbnail for a custom paint ID that doesn't have a vanilla texture entry. The error is swallowed (caught and ignored) so it doesn't affect gameplay. You might see it in the log but it won't cause any problems.

---

## "Can I make my own paint packs?"

Yep. Check out [KitsunePaint](https://paint.kitsuneden.net) - it's a web tool that lets you upload textures and download a ready-to-install modlet with pre-built .unity3d bundles. No Unity Editor needed.

Each paint gets its own Atlas_XXX.unity3d file containing the diffuse, normal, and specular maps. Normal and specular are generated automatically if you don't provide them.
