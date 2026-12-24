/// <summary>
/// Diagnostic-only check that the loaded OcbCustomTextures is the
/// PaintUnlocked-compatible fork, not stock OCB.
///
/// Why this exists: stock OcbCustomTextures never grows BlockTextureData.list
/// past its vanilla default of 256 entries. The PaintUnlocked fork resizes it
/// to hold custom paint IDs (which start at 256). When a user installs stock
/// OCB by mistake ~ e.g. they grabbed it from its own mod page instead of
/// using the fork bundled with PaintUnlocked ~ custom paints above 255
/// silently fail to register. The visible symptoms are subtle and confusing:
/// the texture dropper/eyedropper grabs nothing, high paints don't apply,
/// painting.xml may error. Multiple users have hit this "wrong OCB" footgun
/// in different ways, and the root cause is invisible without this check.
///
/// This is a BEHAVIOURAL check, not a version-string parse: it inspects
/// BlockTextureData.list.Length after OCB's own InitOpaqueConfig has run.
/// That directly measures the thing that actually matters (did the list get
/// resized) rather than trusting a ModInfo string.
///
/// <see cref="Verify"/> NEVER changes state, blocks load, or alters behaviour.
/// It only writes an actionable warning to the log. Worst case if something
/// is off, the check silently no-ops ~ it can't make anything worse.
///
/// <see cref="CheckBoundOcbIsFork"/> is the one exception: it runs at mod
/// load, and its verdict decides whether the OCB patches get registered at
/// all, because on stock OCB those patches are what crash painting.xml.
/// </summary>
public static class OcbForkCheck
{
    // Run the check once per game session. Repeating it on every world load
    // would just spam the log with the same line.
    private static bool _done = false;

    internal const string OcbAssemblyName = "CustomTextures";
    internal const string OcbModName = "OcbCustomTextures";

    /// <summary>
    /// Mod-load-time check that the CustomTextures.dll PaintUnlocked binds to is
    /// the fork. Returns false when it is stock OCB, in which case the caller
    /// must NOT register the OCB-dependent patches.
    ///
    /// Why this can't wait for <see cref="Verify"/>: with stock OCB, the ID-256
    /// floor hands stock InitOpaqueConfig a paint ID that its 256-slot
    /// BlockTextureData.list can't hold, so painting.xml dies with
    /// "Index was outside the bounds of the array" INSIDE InitOpaqueConfig ~
    /// the postfix that runs Verify never fires and the user gets no hint.
    /// Players hit this when another mod quietly bundles its own stock copy
    /// of OCB: it either loads first and shadows the fork ("Mod with same
    /// name ... ignoring"), or sits in a differently named folder and loads
    /// a second CustomTextures.dll side by side.
    ///
    /// Skipping the floor avoids that one crash and leaves room for an error that
    /// names the folder. It does not make the original OCB usable (tested on
    /// V3.5 with 1.6.3):
    ///   - 0.8.0 and older call a DynamicProperties.Add overload that V3.2 and
    ///     newer don't have, so the world never opens.
    ///   - 1.0.0 (2026-12-23) raises the limit itself and keeps the high bits of
    ///     a paint ID in its own chunk data. The world opens, but every custom
    ///     paint placed with PaintUnlocked reads back as a wrong vanilla paint,
    ///     and paint placed in that session is wrong once the fork is back.
    ///     It also renamed OpaqueTextures, so the bound assembly is null.
    ///
    /// All mods' assemblies are loaded before any InitMod runs, so everything
    /// this inspects is already in place.
    /// </summary>
    public static bool CheckBoundOcbIsFork()
    {
        try
        {
            var copies = new System.Collections.Generic.List<System.Reflection.Assembly>();
            foreach (var asm in System.AppDomain.CurrentDomain.GetAssemblies())
                if (asm.GetName().Name == OcbAssemblyName) copies.Add(asm);

            // Null when OCB is missing, and also when the copy PaintUnlocked binds
            // to has no OpaqueTextures, which is the original from 1.0.0 on.
            var bound = OcbIntegration.TryGetBoundOcbAssembly() ?? copies.Find(c => !IsFork(c));
            if (bound == null) return true; // missing or unusable: TryRegister reports that

            var ignored = new System.Collections.Generic.List<string>();
            foreach (var mod in ModManager.GetFailedMods(Mod.EModLoadState.DuplicateModName))
                if (mod != null && mod.Name == OcbModName) ignored.Add(mod.Path);

            bool boundIsFork = IsFork(bound);
            if (boundIsFork && copies.Count <= 1 && ignored.Count == 0)
            {
                Log.Out($"[PaintUnlocked] OCB fork detected at {Describe(bound)}.");
                return true;
            }

            KLog.Error("[PaintUnlocked] ================================================");
            if (!boundIsFork)
            {
                KLog.Error("[PaintUnlocked] NON-FORKED OcbCustomTextures DETECTED");
                KLog.Error("[PaintUnlocked]");
                KLog.Error("[PaintUnlocked] You're using the original OcbCustomTextures. PaintUnlocked");
                KLog.Error("[PaintUnlocked] needs the OCB fork that ships in its own zip. The two");
                KLog.Error("[PaintUnlocked] cannot be mixed.");
                KLog.Error("[PaintUnlocked]");
                if (HasOwnExtendedPaints(bound))
                {
                    KLog.Error("[PaintUnlocked] This one (1.0.0 or newer) stores paints its own way. If a");
                    KLog.Error("[PaintUnlocked] world opens, custom paints placed with PaintUnlocked show up");
                    KLog.Error("[PaintUnlocked] as WRONG PAINTS. They come back when the fork is back, except");
                    KLog.Error("[PaintUnlocked] on blocks painted in the meantime. Don't paint until then.");
                }
                else
                {
                    KLog.Error("[PaintUnlocked] This one (0.8.0 or older) cannot load a world on game V3.2");
                    KLog.Error("[PaintUnlocked] and newer. On older game versions custom paints stay capped");
                    KLog.Error("[PaintUnlocked] at 255.");
                }
                KLog.Error("[PaintUnlocked]");
                KLog.Error($"[PaintUnlocked] Stock OCB in use: {Describe(bound)}");
            }
            else
            {
                KLog.Error("[PaintUnlocked] MORE THAN ONE OcbCustomTextures INSTALLED");
                KLog.Error("[PaintUnlocked]");
                KLog.Error("[PaintUnlocked] Every loaded copy registers the same custom paints, so");
                KLog.Error("[PaintUnlocked] painting.xml can fail (e.g. 'No more free Paint IDs')");
                KLog.Error("[PaintUnlocked] until only the fork is left.");
                KLog.Error("[PaintUnlocked]");
                KLog.Error($"[PaintUnlocked] Fork in use: {Describe(bound)}");
            }

            foreach (var asm in copies)
                if (asm != bound)
                    KLog.Error($"[PaintUnlocked] Also loaded ({(IsFork(asm) ? "fork" : "stock")}): {Describe(asm)}");
            foreach (var path in ignored)
                KLog.Error($"[PaintUnlocked] Ignored by the game (same mod name, loaded later): {path}");

            KLog.Error("[PaintUnlocked]");
            KLog.Error("[PaintUnlocked] Another mod probably bundles its own copy of OCB. Search");
            KLog.Error("[PaintUnlocked] your Mods folder for CustomTextures.dll: there must be");
            KLog.Error("[PaintUnlocked] exactly one, inside the OcbCustomTextures folder from the");
            KLog.Error("[PaintUnlocked] PaintUnlocked zip. Delete every other OCB copy; the paints");
            KLog.Error("[PaintUnlocked] from those mods still load through the fork.");
            if (!boundIsFork)
            {
                KLog.Error("[PaintUnlocked]");
                KLog.Error("[PaintUnlocked] Don't open your worlds until that is done. Paint ID sync is");
                KLog.Error("[PaintUnlocked] off for this session.");
            }
            KLog.Error("[PaintUnlocked] ================================================");

            // Copies the game itself ignored do no harm, so they only get the log.
            var wrong = copies.FindAll(c => boundIsFork ? c != bound : !IsFork(c));
            OcbWarningPopup.Request(wrong);

            _done = true; // Verify's list-length check would only repeat this
            return boundIsFork;
        }
        catch (System.Exception ex)
        {
            // A diagnostic must never break anything. Fall back to the old
            // behaviour (register the patches) and move on.
            Log.Warning($"[PaintUnlocked] OCB fork check skipped ({ex.Message}).");
            return true;
        }
    }

    /// <summary>
    /// Every fork build since 1.0.1 carries these two members on OpaqueTextures
    /// (the BlockTextureData.list grow logic); stock OCB has neither.
    /// </summary>
    private static bool IsFork(System.Reflection.Assembly asm)
    {
        const System.Reflection.BindingFlags any =
            System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic |
            System.Reflection.BindingFlags.Static;
        var opaque = asm.GetType("OpaqueTextures", false);
        if (opaque == null) return false;
        return opaque.GetNestedType("BlockTextureDataInitPatch", any) != null
            || opaque.GetMethod("EarlyResizeBlockTextureList", any) != null;
    }

    /// <summary>
    /// The original OCB from 1.0.0 on, which goes past 255 paints by itself and
    /// calls the class PaintTextures.
    /// </summary>
    private static bool HasOwnExtendedPaints(System.Reflection.Assembly asm)
    {
        return asm.GetType("PaintTextures", false) != null
            && asm.GetType("OpaqueTextures", false) == null;
    }

    private static string Describe(System.Reflection.Assembly asm)
    {
        try
        {
            var mod = ModManager.GetModForAssembly(asm);
            if (mod != null)
                return string.IsNullOrEmpty(mod.VersionString) ? mod.Path : $"{mod.Path} (v{mod.VersionString})";
        }
        catch (System.Exception) { /* fall through to the assembly name */ }
        return asm.FullName;
    }

    /// <summary>
    /// Called once, as part of the InitOpaqueConfig postfix. By this point
    /// the fork (if installed) has already resized BlockTextureData.list.
    /// </summary>
    public static void Verify()
    {
        if (_done) return;
        _done = true;

        try
        {
            var list = BlockTextureData.list;
            int len = list?.Length ?? 0;

            // Vanilla BlockTextureData.InitStatic() allocates exactly 256.
            // The PaintUnlocked fork resizes well past that (to >=768) so it
            // can hold custom IDs at 256+. So len <= 256 means the fork's
            // resize never happened ~ the user is on stock OCB (or OCB is
            // missing / failed to init).
            if (len > 256)
            {
                Log.Out($"[PaintUnlocked] OCB fork check passed (BlockTextureData.list = {len} slots).");
                return;
            }

            KLog.Error("[PaintUnlocked] ================================================");
            KLog.Error("[PaintUnlocked] WRONG OcbCustomTextures DETECTED");
            KLog.Error($"[PaintUnlocked] BlockTextureData.list is only {len} slots ~ the");
            KLog.Error("[PaintUnlocked] PaintUnlocked-compatible OCB fork did not resize it.");
            KLog.Error("[PaintUnlocked] You are most likely running STOCK OcbCustomTextures.");
            KLog.Error("[PaintUnlocked]");
            KLog.Error("[PaintUnlocked] Consequence: custom paints above 255 will not register.");
            KLog.Error("[PaintUnlocked] The texture dropper/eyedropper grabs nothing, and high");
            KLog.Error("[PaintUnlocked] paints will not apply.");
            KLog.Error("[PaintUnlocked]");
            KLog.Error("[PaintUnlocked] Fix: delete the OcbCustomTextures folder from Mods/ and");
            KLog.Error("[PaintUnlocked] replace it with the fork bundled in the PaintUnlocked");
            KLog.Error("[PaintUnlocked] download.");
            KLog.Error("[PaintUnlocked] ================================================");
        }
        catch (System.Exception ex)
        {
            // A diagnostic must never break anything. Swallow and move on.
            Log.Warning($"[PaintUnlocked] OCB fork check skipped ({ex.Message}).");
        }
    }

    /// <summary>
    /// Called when registering the OcbCustomTextures-dependent patches threw.
    /// The raw exception ("Unexpected null in DMD&lt;OpaqueTextures::InitOpaqueConfig&gt;
    /// @ IL_0132: call System.String Localization::Get(System.String,System.Boolean)")
    /// tells a user nothing, so translate it into the actual problem and the fix.
    ///
    /// The dominant cause is an outdated CustomTextures.dll: 7 Days to Die V3.0
    /// changed Localization.Get(string, bool) to Get(string, bool, string), so a
    /// V2.x-era OcbCustomTextures still references an overload that no longer
    /// exists. Harmony copies the original method body to build a patch, hits
    /// the dangling member reference, and throws. Vortex users hit this by
    /// installing 0_PaintUnlocked-X.Y.Z.zip on its own and keeping whatever
    /// OcbCustomTextures they already had.
    /// </summary>
    public static void ReportIntegrationFailure(System.Exception ex)
    {
        // Never let a diagnostic be the thing that breaks mod load.
        try
        {
            // The mod DLL is loaded from bytes, so Assembly.Location is empty ~
            // ask ModManager where the folder actually is instead.
            string where = null, version = null;
            var ocbAssembly = OcbIntegration.TryGetOcbAssembly();
            if (ocbAssembly != null)
            {
                try
                {
                    var mod = ModManager.GetModForAssembly(ocbAssembly);
                    if (mod != null) { where = mod.Path; version = mod.VersionString; }
                }
                catch (System.Exception) { /* fall through to the assembly name */ }
                if (string.IsNullOrEmpty(where)) where = ocbAssembly.FullName;
            }

            // Harmony nests the real cause; Message alone is just
            // "IL Compile Error (unknown location)".
            string chain = DescribeChain(ex);
            bool preV3Localization = MentionsPreV3Localization(chain);

            KLog.Error("[PaintUnlocked] ================================================");
            KLog.Error("[PaintUnlocked] INCOMPATIBLE OcbCustomTextures ~ paint sync disabled");
            KLog.Error("[PaintUnlocked]");

            if (ocbAssembly == null)
            {
                KLog.Error("[PaintUnlocked] CustomTextures.dll is not loaded. PaintUnlocked");
                KLog.Error("[PaintUnlocked] requires the PaintUnlocked-compatible");
                KLog.Error("[PaintUnlocked] OcbCustomTextures fork bundled in its release.");
            }
            else
            {
                KLog.Error($"[PaintUnlocked] Loaded from: {where}");
                if (!string.IsNullOrEmpty(version))
                    KLog.Error($"[PaintUnlocked] Reported version: {version}");
            }

            if (preV3Localization)
            {
                KLog.Error("[PaintUnlocked]");
                KLog.Error("[PaintUnlocked] That CustomTextures.dll was built for 7 Days to Die");
                KLog.Error("[PaintUnlocked] V2.x. V3.0 replaced Localization.Get(string, bool)");
                KLog.Error("[PaintUnlocked] with Get(string, bool, string), so the old build");
                KLog.Error("[PaintUnlocked] calls a method that no longer exists. It cannot");
                KLog.Error("[PaintUnlocked] register custom paints on this game version, with");
                KLog.Error("[PaintUnlocked] or without PaintUnlocked.");
            }
            else if (MentionsV3OnlyMember(chain))
            {
                KLog.Error("[PaintUnlocked]");
                KLog.Error("[PaintUnlocked] That CustomTextures.dll was built for 7 Days to Die");
                KLog.Error("[PaintUnlocked] V3.x, and this game is older (V2.6). Use the V2.6");
                KLog.Error("[PaintUnlocked] download of PaintUnlocked, whose OcbCustomTextures");
                KLog.Error("[PaintUnlocked] is built against V2.6.");
            }

            KLog.Error("[PaintUnlocked]");
            KLog.Error("[PaintUnlocked] Fix: delete the OcbCustomTextures folder from Mods/ and");
            KLog.Error("[PaintUnlocked] replace it with the OcbCustomTextures-X.Y.Z.zip that");
            KLog.Error("[PaintUnlocked] shipped alongside this version of PaintUnlocked. Both");
            KLog.Error("[PaintUnlocked] mods are versioned together and must match.");
            KLog.Error("[PaintUnlocked] Vortex users: install BOTH per-mod zips, not just");
            KLog.Error("[PaintUnlocked] 0_PaintUnlocked-X.Y.Z.zip.");
            KLog.Error("[PaintUnlocked]");
            KLog.Error("[PaintUnlocked] Until that is done custom paints will not work, and worlds");
            KLog.Error("[PaintUnlocked] may not load.");
            KLog.Error($"[PaintUnlocked] Underlying error: {chain}");
            KLog.Error("[PaintUnlocked] ================================================");

            if (ocbAssembly != null) OcbWarningPopup.Request(new[] { ocbAssembly });
        }
        catch (System.Exception inner)
        {
            Log.Warning($"[PaintUnlocked] OCB incompatibility report failed ({inner.Message}).");
        }
    }

    /// <summary>
    /// Flattens an exception and its InnerException chain into one line. The
    /// detail that identifies the incompatibility (the unresolvable member
    /// reference) is always in an inner exception, never in the outer Message.
    /// </summary>
    private static string DescribeChain(System.Exception ex)
    {
        var sb = new System.Text.StringBuilder();
        for (int depth = 0; ex != null && depth < 8; depth++, ex = ex.InnerException)
        {
            if (sb.Length > 0) sb.Append(" ---> ");
            sb.Append(ex.GetType().Name).Append(": ").Append(ex.Message);
        }
        return sb.ToString();
    }


    /// <summary>
    /// True if the exception chain names the pre-V3.0 two-argument
    /// Localization.Get overload. Two runtimes word the same failure
    /// differently, so match both spellings:
    ///
    ///   client (MonoMod DMD, from the Cecil MethodReference):
    ///     Unexpected null in DMD&lt;OpaqueTextures::InitOpaqueConfig&gt;
    ///     @ IL_0132: call System.String Localization::Get(System.String,System.Boolean)
    ///   dedicated server (Mono JIT):
    ///     MissingMethodException: Method not found: string .Localization.Get(string,bool)
    /// </summary>
    private static bool MentionsPreV3Localization(string chain)
    {
        if (string.IsNullOrEmpty(chain)) return false;
        string flat = chain.Replace(" ", "");
        return flat.Contains("Localization.Get(string,bool)")
            || flat.Contains("Localization::Get(System.String,System.Boolean)");
    }

    /// <summary>
    /// The reverse mix-up: a V3.x CustomTextures.dll on V2.6 references members V2.6
    /// doesn't have (the three-argument Localization.Get, DynamicProperties.Add(XElement, bool)).
    /// </summary>
    private static bool MentionsV3OnlyMember(string chain)
    {
        if (string.IsNullOrEmpty(chain)) return false;
        string flat = chain.Replace(" ", "");
        return flat.Contains("Localization.Get(string,bool,string)")
            || flat.Contains("Localization::Get(System.String,System.Boolean,System.String)")
            || flat.Contains("DynamicProperties.Add(System.Xml.Linq.XElement,bool)")
            || flat.Contains("DynamicProperties::Add(System.Xml.Linq.XElement,System.Boolean)");
    }

}
