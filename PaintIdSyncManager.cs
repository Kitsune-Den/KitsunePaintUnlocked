using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Text;

/// <summary>
/// Server-authoritative paint ID sync.
///
/// Problem: Paint IDs are assigned locally by both server and client using a sequential
/// counter. If dictionary iteration order shifts across restarts, IDs diverge and clients
/// see wrong textures until they fully restart their game.
///
/// Solution: After InitOpaqueConfig completes, the server builds a mapping of texture
/// config name -> paint ID. When a client connects (RequestToEnterGame), the server sends
/// this mapping via a console command (pu_sync). The client reshuffles BlockTextureData.list
/// to match the server's IDs before any chunk data arrives.
/// </summary>
public static class PaintIdSyncManager
{
    private const int CustomIdFloor = PaintIdLimits.CustomIdFloor;

    // Server's authoritative mapping: texture config ID (string) -> paint ID (ushort)
    private static Dictionary<string, ushort> _serverMapping;
    private static string _serverMappingBase64;
    private static bool _mappingReady = false;

    // True once the per-world persistent map has been reconciled this world load.
    // Reset on world unload so the next world reconciles fresh.
    private static bool _reconciledForWorld = false;

    // NOTE: no static reference to OpaqueTextures here on purpose. A static
    // field initializer touching an OcbCustomTextures type would run this
    // class's cctor against CustomTextures.dll on first use (e.g. from
    // WorldLifecyclePatch), which turns a missing OCB into a TypeLoadException
    // far from the cause. OCB-dependent work lives in OcbIntegration.

    // Reflection into NetPackageRequestToEnterGame to get the sender
    private static readonly FieldInfo _fSenderId =
        typeof(NetPackage).GetField("Sender",
            BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);

    // ----------------------------------------------------------------
    // Server side: build and store the mapping after InitOpaqueConfig
    // ----------------------------------------------------------------

    /// <summary>
    /// Called as a postfix on OpaqueTextures.InitOpaqueConfig.
    /// Scans BlockTextureData.list for all custom entries (ID >= 512)
    /// and builds a name -> ID mapping.
    ///
    /// NOTE: deterministic-by-sort remap was tried and reverted ~ it breaks
    /// any world that was saved before the remap existed (chunks reference
    /// pre-remap IDs that the remap reshuffles to different paints). Need a
    /// per-world ID mapping migration before re-enabling deterministic IDs.
    /// </summary>
    public static void OnInitOpaqueConfigDone()
    {
        // Diagnostic: confirm the user has the OCB fork, not stock OCB.
        // Runs here because InitOpaqueConfig is where the fork resizes
        // BlockTextureData.list ~ by this postfix the resize has happened
        // (or not). Purely a log warning; never affects behaviour.
        OcbForkCheck.Verify();

        DropUnstorablePaints("registration");

        try
        {
            _serverMapping = BuildMapping();
            _serverMappingBase64 = SerializeMapping(_serverMapping);
            _mappingReady = true;
            Log.Out($"[PaintUnlocked] Paint ID mapping built: {_serverMapping.Count} custom textures, {_serverMappingBase64.Length} bytes encoded");
        }
        catch (Exception ex)
        {
            KLog.Error($"[PaintUnlocked] Failed to build paint ID mapping: {ex.Message}");
            _mappingReady = false;
        }

        // If the world is already loaded (save dir known), reconcile now. Otherwise the
        // WorldLifecyclePatch.LoadWorld hook will trigger it once the save dir is set.
        TryReconcilePersistent();
    }

    /// <summary>
    /// Removes every paint registered above PaintIdLimits.MaxPaintId. Chunk storage keeps
    /// 10 bits per face, so painting with one would save id &amp; 0x3FF: the paint shows in
    /// the menu but the block comes out as a different paint. Dropping it keeps it out of
    /// the menu and logs one error that says why and what to do.
    /// </summary>
    private static void DropUnstorablePaints(string stage)
    {
        var list = BlockTextureData.list;
        if (list == null) return;

        var dropped = new List<string>();
        for (int i = PaintIdLimits.MaxPaintId + 1; i < list.Length; i++)
        {
            if (list[i] == null) continue;
            dropped.Add(string.IsNullOrEmpty(list[i].Name) ? $"#{i}" : list[i].Name);
            list[i] = null;
        }
        if (dropped.Count == 0) return;

        var sample = string.Join(", ", dropped.GetRange(0, Math.Min(5, dropped.Count)).ToArray());
        KLog.Error($"[PaintUnlocked] Too many custom paints ({stage}): a painted block can store paint IDs up to " +
                  $"{PaintIdLimits.MaxPaintId}, which leaves room for {PaintIdLimits.CustomCapacity} custom paints. " +
                  $"Skipped {dropped.Count} paint(s) past that limit; they won't be in the paint menu. " +
                  $"Remove a paint pack to make room. Skipped: {sample}{(dropped.Count > 5 ? ", ..." : "")}");
    }

    /// <summary>
    /// Scans BlockTextureData.list for entries with ID >= CustomIdFloor.
    /// Returns a dictionary of Name -> ID.
    ///
    /// Duplicate names (two paints sharing a Name across packs) cannot be told apart by a
    /// name-keyed map, so which one "wins" would otherwise depend on iteration order and
    /// diverge per machine — players then see different textures on the same block. We
    /// make the winner deterministic (lowest ID, i.e. first registered) and warn. Run
    /// pu_audit for the full collision list; the real fix is to rename the packs.
    /// </summary>
    private static Dictionary<string, ushort> BuildMapping()
    {
        var mapping = new Dictionary<string, ushort>();
        var list = BlockTextureData.list;
        if (list == null) return mapping;

        int collisions = 0;
        for (int i = CustomIdFloor; i < list.Length; i++)
        {
            var entry = list[i];
            if (entry == null) continue;
            if (string.IsNullOrEmpty(entry.Name)) continue;

            if (mapping.TryGetValue(entry.Name, out var existingId))
            {
                collisions++;
                ushort keep = existingId <= (ushort)entry.ID ? existingId : (ushort)entry.ID;
                Log.Warning($"[PaintUnlocked] Duplicate paint name '{entry.Name}' at IDs {existingId} and {entry.ID} — keeping {keep}. Rename one in its pack (run pu_audit for the full list).");
                mapping[entry.Name] = keep;
            }
            else
            {
                mapping[entry.Name] = (ushort)entry.ID;
            }
        }

        if (collisions > 0)
            Log.Warning($"[PaintUnlocked] {collisions} duplicate paint-name collision(s) — affected paints may render inconsistently until renamed. Run 'pu_audit' for details.");

        return mapping;
    }

    // ----------------------------------------------------------------
    // Per-world persistent ID reconcile (authoritative side only)
    // ----------------------------------------------------------------

    /// <summary>
    /// Reset per-world reconcile state. Called on world unload so the next world starts
    /// fresh.
    /// </summary>
    public static void ResetWorldState()
    {
        _reconciledForWorld = false;
    }

    /// <summary>
    /// Authoritative-side only. Aligns this session's paint IDs to the per-world
    /// persistent map (&lt;SaveDir&gt;/paintunlocked.idmap) so painted blocks stay stable
    /// across restarts.
    ///
    /// Runs once per world load, and only after BOTH the baseline mapping is built
    /// (InitOpaqueConfig done) AND the save dir is known (world loaded) — whichever
    /// happens second triggers it. Pure clients skip this and get their IDs from the
    /// server via pu_sync instead.
    /// </summary>
    public static void TryReconcilePersistent()
    {
        if (_reconciledForWorld) return;
        if (!_mappingReady) return; // InitOpaqueConfig not done — no custom paints registered yet

        // Pure clients receive IDs from the server (pu_sync); never persist on a client.
        var cm = ConnectionManager.Instance;
        bool isAuthoritative = cm == null || cm.IsServer;
        if (!isAuthoritative) return;

        var saveDir = WorldMigrationState.SaveDir;
        if (string.IsNullOrEmpty(saveDir)) return; // world not loaded yet

        try
        {
            var current = BuildMapping();                 // this session's (deduped) assignment

            // Guard: if no custom paints are loaded yet, do not reconcile — remapping now
            // would replace every persisted entry with a blank placeholder. Leave
            // _reconciledForWorld false so a later trigger retries once paints are present.
            if (current.Count == 0)
            {
                Log.Out("[PaintUnlocked] TryReconcilePersistent: no custom paints registered yet — deferring reconcile.");
                return;
            }

            var persisted = PaintIdPersistence.Load(saveDir);
            bool firstRun = persisted.Count == 0;

            // A world an earlier PaintUnlocked played (sentinel already on disk) but never
            // snapshotted predates the idmap (1.3.0), and its blocks were painted with IDs
            // counted from the old 512 floor. Snapshot those, not this session's 256-based
            // ones, or every custom paint in it would shift.
            bool legacyFloorWorld = firstRun && WorldMigrationState.SentinelFoundAtLoad;
            if (legacyFloorWorld)
                current = PaintIdMerge.LegacyAssignment(CustomNamesInIdOrder(), PaintIdLimits.LegacyIdFloor);

            // Persisted IDs are authoritative for names we've seen before. Brand-new names
            // keep their natural session ID when free, otherwise get the lowest free slot
            // below the old 512 floor, then the next one above the max — never an ID
            // already claimed by a persisted (possibly painted) name. The merge math lives
            // in PaintIdMerge (pure, unit-tested in PaintIdMerge.Tests).
            int added;
            List<string> dropped;
            var merged = PaintIdMerge.Merge(persisted, current,
                PaintIdLimits.CustomIdFloor, PaintIdLimits.LegacyIdFloor, PaintIdLimits.MaxPaintId,
                out added, out dropped);

            if (legacyFloorWorld)
                Log.Out($"[PaintUnlocked] No persistent paint map for this world, which an earlier PaintUnlocked played — snapshotting {merged.Count} IDs as that release assigned them (from {PaintIdLimits.LegacyIdFloor}).");
            else if (firstRun)
                Log.Out($"[PaintUnlocked] No persistent paint map for this world — snapshotting current {merged.Count} IDs as the baseline (existing paint is NOT reshuffled).");
            else
                Log.Out($"[PaintUnlocked] Reconciled with persistent paint map: {persisted.Count} persisted, {added} new paint(s) appended.");

            // Align this session's live BlockTextureData.list to the merged map so the
            // server itself reads and writes chunk data using the stable IDs. Reuses the
            // same remap the client runs when it receives the server's mapping.
            // Paints Merge had no room for come out of it as leftovers above the max, which
            // the remap then drops from the menu.
            RemapBlockTextureData(merged);

            if (firstRun || added > 0 || merged.Count != persisted.Count)
                PaintIdPersistence.Save(saveDir, merged);

            // This merged map is now what we sync to connecting clients.
            _serverMapping = merged;
            _serverMappingBase64 = SerializeMapping(merged);
            _reconciledForWorld = true;

            Log.Out($"[PaintUnlocked] Persistent paint ID reconcile complete — {merged.Count} stable IDs for this world.");
        }
        catch (Exception ex)
        {
            KLog.Error($"[PaintUnlocked] TryReconcilePersistent failed: {ex.Message}\n{ex.StackTrace}");
        }
    }

    // ----------------------------------------------------------------
    // Serialization: compact binary -> base64
    // Format: [ushort count] [per entry: ushort nameLen, UTF8 bytes, ushort paintId]
    // ----------------------------------------------------------------

    private static string SerializeMapping(Dictionary<string, ushort> mapping)
    {
        using (var ms = new MemoryStream())
        using (var bw = new BinaryWriter(ms, Encoding.UTF8))
        {
            bw.Write((ushort)mapping.Count);
            foreach (var kv in mapping)
            {
                var nameBytes = Encoding.UTF8.GetBytes(kv.Key);
                bw.Write((ushort)nameBytes.Length);
                bw.Write(nameBytes);
                bw.Write(kv.Value);
            }
            return Convert.ToBase64String(ms.ToArray());
        }
    }

    private static Dictionary<string, ushort> DeserializeMapping(string base64)
    {
        var mapping = new Dictionary<string, ushort>();
        var bytes = Convert.FromBase64String(base64);
        using (var ms = new MemoryStream(bytes))
        using (var br = new BinaryReader(ms, Encoding.UTF8))
        {
            int count = br.ReadUInt16();
            for (int i = 0; i < count; i++)
            {
                int nameLen = br.ReadUInt16();
                var nameBytes = br.ReadBytes(nameLen);
                string name = Encoding.UTF8.GetString(nameBytes);
                ushort paintId = br.ReadUInt16();
                mapping[name] = paintId;
            }
        }
        return mapping;
    }

    // ----------------------------------------------------------------
    // Server side: send mapping to connecting client
    // ----------------------------------------------------------------

    /// <summary>
    /// Prefix on NetPackageRequestToEnterGame.ProcessPackage (server-side).
    /// Sends the paint ID mapping to the connecting client before chunk data flows.
    /// </summary>
    public static void OnRequestToEnterGamePrefix(NetPackage __instance)
    {
        if (!_mappingReady || string.IsNullOrEmpty(_serverMappingBase64))
        {
            Log.Warning("[PaintUnlocked] Paint ID mapping not ready when client connected");
            return;
        }

        try
        {
            // The package's Sender IS the joining client's ClientInfo. Send to it
            // directly. Do not look it up again by entity id: the joiner has no
            // entity yet (entityId is -1), and ClientInfoCollection.ForEntityId
            // caches its answer, so a lookup for -1 returns whichever client was
            // first seen with -1 (often a player who is already in game) and
            // the mapping went to the wrong player.
            var sender = __instance.Sender;
            if (sender == null)
            {
                Log.Warning("[PaintUnlocked] RequestToEnterGame: no sender info");
                return;
            }

            SendMappingToClient(sender);
        }
        catch (Exception ex)
        {
            KLog.Error($"[PaintUnlocked] Failed to send paint mapping: {ex.Message}\n{ex.StackTrace}");
        }
    }

    private static void SendMappingToClient(ClientInfo client)
    {
        // Send as a console command: pu_sync <base64data>
        // NetPackageConsoleCmdClient executes a console command on the client
        var cmd = $"pu_sync {_serverMappingBase64}";
        client.SendPackage(NetPackageManager.GetPackage<NetPackageConsoleCmdClient>().Setup(cmd, false));
        Log.Out($"[PaintUnlocked] Sent paint ID mapping to {client.playerName} ({_serverMapping.Count} textures)");
    }

    // ----------------------------------------------------------------
    // Client side: apply the server's mapping
    // ----------------------------------------------------------------

    /// <summary>
    /// Called by ConsoleCmdPaintSync when the client receives pu_sync.
    /// Reshuffles BlockTextureData.list to match the server's ID assignment.
    /// </summary>
    public static void ApplyServerMapping(string base64)
    {
        try
        {
            var serverMap = DeserializeMapping(base64);
            Log.Out($"[PaintUnlocked] Received server paint mapping: {serverMap.Count} textures");

            RemapBlockTextureData(serverMap);

            Log.Out($"[PaintUnlocked] Paint ID remap complete");
        }
        catch (Exception ex)
        {
            KLog.Error($"[PaintUnlocked] Failed to apply server mapping: {ex.Message}\n{ex.StackTrace}");
        }
    }

    /// <summary>
    /// Two-pass remap of BlockTextureData.list:
    /// Pass 1: Extract all custom entries (ID >= 512) into a name-keyed dictionary, null their slots
    /// Pass 2: Place each at the server's assigned ID
    /// </summary>
    private static void RemapBlockTextureData(Dictionary<string, ushort> serverMap)
    {
        var list = BlockTextureData.list;
        if (list == null)
        {
            KLog.Error("[PaintUnlocked] BlockTextureData.list is null during remap");
            return;
        }

        // Find max server ID to ensure list is big enough
        ushort maxServerId = CustomIdFloor;
        foreach (var id in serverMap.Values)
        {
            if (id > maxServerId) maxServerId = id;
        }

        // Ensure list can hold all server IDs
        if (list.Length <= maxServerId)
        {
            var newLen = Math.Max(1024, ((maxServerId + 1) / 256 + 1) * 256);
            Array.Resize(ref BlockTextureData.list, newLen);
            list = BlockTextureData.list;
            Log.Out($"[PaintUnlocked] Resized list to {newLen} for server mapping");
        }

        // Pass 1: Extract all custom entries
        var extracted = new Dictionary<string, BlockTextureData>();
        for (int i = CustomIdFloor; i < list.Length; i++)
        {
            var entry = list[i];
            if (entry == null) continue;
            if (!string.IsNullOrEmpty(entry.Name) && !extracted.ContainsKey(entry.Name))
            {
                extracted[entry.Name] = entry;
            }
            list[i] = null; // clear the slot
        }

        Log.Out($"[PaintUnlocked] Extracted {extracted.Count} local custom textures for remapping");

        int remapped = 0;
        int placeholders = 0;

        // Pass 2: Place at server-assigned IDs
        foreach (var kv in serverMap)
        {
            string name = kv.Key;
            ushort serverId = kv.Value;

            if (extracted.TryGetValue(name, out var entry))
            {
                // We have this texture locally — move it to server's ID
                entry.ID = serverId;
                list[serverId] = entry;
                extracted.Remove(name);
                remapped++;
            }
            else
            {
                // Server has a texture we don't — create placeholder
                // Existing null-safety (ClampValue64Result, UpdateBackgroundTexturePatch)
                // handles rendering gracefully
                var placeholder = new BlockTextureData
                {
                    Name = name,
                    ID = serverId,
                    TextureID = 0, // falls back to default texture
                    LocalizedName = name,
                    Group = "",
                    Hidden = false,
                    SortIndex = 255,
                    PaintCost = 1
                };
                list[serverId] = placeholder;
                placeholders++;
            }
        }

        // Remaining extracted entries: client has textures server doesn't
        // Place them in unused slots above the server's max
        int nextSlot = maxServerId + 1;
        foreach (var kv in extracted)
        {
            if (nextSlot >= list.Length)
            {
                Array.Resize(ref BlockTextureData.list, nextSlot + 256);
                list = BlockTextureData.list;
            }
            kv.Value.ID = nextSlot;
            list[nextSlot] = kv.Value;
            nextSlot++;
        }

        // Reset the allocation counter so any further GetFreePaintID calls
        // continue from after the last assigned slot
        OcbPaintLimitPatch.ResetCounterTo(nextSlot);

        Log.Out($"[PaintUnlocked] Remap result: {remapped} matched, {placeholders} placeholders, {extracted.Count} client-only");

        // Leftovers placed above the max (no room in the map, or client-only paints past
        // a full server range) can't be stored on a block.
        DropUnstorablePaints("paint ID remap");
    }

    /// <summary>
    /// Names of every registered custom paint, by ascending ID, duplicates included — the
    /// order OCB registered them in, which is the order the pre-1.6.0 counter numbered them.
    /// A paint without a name stays in as null: it used up an ID all the same, and leaving
    /// it out would shift every paint after it by one.
    /// </summary>
    private static List<string> CustomNamesInIdOrder()
    {
        var names = new List<string>();
        var list = BlockTextureData.list;
        if (list == null) return names;
        for (int i = CustomIdFloor; i < list.Length; i++)
        {
            var entry = list[i];
            if (entry != null) names.Add(entry.Name);
        }
        return names;
    }
}
