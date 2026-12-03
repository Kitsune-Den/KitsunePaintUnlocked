// Error logging that works on every game version. V3.5 replaced
// Log.Error(string) and Log.Exception(Exception) with overloads that take a
// category and an SdtdErrorCodes, so a DLL built against either version cannot
// run on the other: the old signature is gone and the new one is absent before
// V3.5. UnityEngine.Debug goes through the game's Log.UnityLogCallback, which
// did not change, so these land in the server log as ERR and EXC exactly as
// before and one build serves V3.2, V3.4 and V3.5 alike.
// Log.Out and Log.Warning are untouched by V3.5 and are still called directly.
//
// The UnityEngine calls sit in their own methods, marked NoInlining, because a
// host that has no real Unity assemblies, which is any unit test run that builds
// against the game's reference assemblies, cannot load UnityEngine.CoreModule for
// execution. Keeping those calls out of the method that catches means the failure
// happens where the catch can see it, rather than when this method itself is
// compiled, and the line still reaches the log as a warning instead of taking the
// caller down. In the game, where Unity is real, the catch never runs.
static class KLog
{
    public static void Error(string message)
    {
        try { UnityError(message); }
        catch (System.Exception) { global::Log.Warning(message); }
    }

    public static void Exception(System.Exception e)
    {
        try { UnityException(e); }
        catch (System.Exception) { global::Log.Warning(e.ToString()); }
    }

    [System.Runtime.CompilerServices.MethodImpl(
        System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    private static void UnityError(string message)
    {
        UnityEngine.Debug.LogError(message);
    }

    [System.Runtime.CompilerServices.MethodImpl(
        System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    private static void UnityException(System.Exception e)
    {
        UnityEngine.Debug.LogException(e);
    }
}

// Looking a type up by name is how this mod notices an optional mod next to it.
// Harmony's AccessTools.TypeByName logs when the name is not there, which is the
// ordinary case, and on game V3.5 that log call throws: TFP's own TfpHarmony.dll,
// the subscriber to Harmony's logger, still calls Log.Error(string), an overload
// V3.5 replaced. The exception comes back out of the lookup, so a static field
// initialised this way takes its whole class down with it. This does the same
// search without logging, and returns null when the type is absent, on every
// game version.
static class TypeLookup
{
    public static System.Type ByName(string name)
    {
        System.Type t = System.Type.GetType(name, false);
        if (t != null) return t;
        foreach (System.Reflection.Assembly a in System.AppDomain.CurrentDomain.GetAssemblies())
        {
            try
            {
                t = a.GetType(name, false);
                if (t != null) return t;
            }
            catch (System.Reflection.ReflectionTypeLoadException) { }
        }
        return null;
    }
}
