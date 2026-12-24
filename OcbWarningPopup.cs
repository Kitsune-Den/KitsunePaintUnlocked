using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;

/// <summary>
/// Shows the wrong-OcbCustomTextures warning as a message box on the main menu.
///
/// The log blocks in <see cref="OcbForkCheck"/> only reach people who already
/// know to open the log. With the wrong OCB the damage comes one click later:
/// the world does not open, or it opens with every custom paint wrong. The main
/// menu is the last safe place to say so.
///
/// Shown once per game start. A dedicated server has no main menu, so there the
/// log block is all there is. Nothing here may ever stop the game from starting:
/// if the box cannot be shown, the log still has everything.
/// </summary>
public static class OcbWarningPopup
{
    internal const string TitleKey = "puWrongOcbTitle";
    internal const string TextKey = "puWrongOcbText";

    // Used when Config/Localization did not come along with the DLL.
    private const string TitleEnglish = "Paint Unlocked: wrong OcbCustomTextures";
    private const string TextEnglish =
        "Paint Unlocked only works with its own version of OcbCustomTextures. Another version is installed here:\n\n{0}\n\n" +
        "Don't open a world yet. It may not load, or your custom paints may look wrong.\n\n" +
        "Quit the game and delete the folder or file shown above. Then make sure the OcbCustomTextures from your Paint Unlocked download is installed.";

    private static List<string> _copies;
    private static bool _shown;

    /// <summary>Asks for the box, naming the copies the player has to delete.</summary>
    public static void Request(IEnumerable<Assembly> wrongCopies)
    {
        try
        {
            if (_copies != null) return; // one box per start, the first finding wins
            var found = wrongCopies.Select(WhatToDelete).Where(p => !string.IsNullOrEmpty(p)).Distinct().ToList();
            if (found.Count == 0) return;
            _copies = found;
            ModEvents.MainMenuOpened.RegisterHandler(OnMainMenuOpened);
        }
        catch (Exception ex)
        {
            Log.Warning($"[PaintUnlocked] Main menu warning not set up ({ex.Message}).");
        }
    }

    /// <summary>
    /// The OcbCustomTextures folder, or only the DLL when the copy sits inside
    /// some other mod: nobody should delete a whole paint pack because of it.
    /// </summary>
    private static string WhatToDelete(Assembly asm)
    {
        var mod = ModManager.GetModForAssembly(asm);
        if (mod == null) return null;
        if (mod.Name == OcbForkCheck.OcbModName) return Clean(mod.Path);
        string dll = null;
        try { dll = Directory.GetFiles(mod.Path, OcbForkCheck.OcbAssemblyName + ".dll", SearchOption.AllDirectories).FirstOrDefault(); }
        catch (Exception) { /* the folder is still worth naming */ }
        return Clean(dll ?? mod.Path);
    }

    // The game hands out paths like "...\7DaysToDie_Data/../Mods\OcbCustomTextures".
    private static string Clean(string path)
    {
        try { return Path.GetFullPath(path); }
        catch (Exception) { return path; }
    }

    private static void OnMainMenuOpened(ref ModEvents.SMainMenuOpenedData _data)
    {
        if (_shown) return;
        _shown = true; // closing the box reopens the menu, which fires this again
        ThreadManager.StartCoroutine(ShowWhenMenuIsUp());
    }

    // The event fires in the middle of the menu's own OnOpen, which goes on to
    // close and open other windows. Let it finish first.
    private static IEnumerator ShowWhenMenuIsUp()
    {
        yield return null;
        yield return null;
        try { Show(); }
        catch (Exception ex)
        {
            Log.Warning($"[PaintUnlocked] Main menu warning could not be shown ({(ex.InnerException ?? ex).Message}). The log above has the details.");
        }
    }

    private static void Show()
    {
        var xui = LocalPlayerUI.primaryUI?.xui;
        if (xui == null) return;

        // V3.x has ShowOk(xui, title, text, ...), V2.6 has ShowMessageBox(xui,
        // title, text, ...). Everything after the text is optional in both, and
        // the defaults give one OK button that returns to the main menu.
        var show = typeof(XUiC_MessageBoxWindowGroup).GetMethods(BindingFlags.Public | BindingFlags.Static)
            .Where(m => m.Name == "ShowOk" || m.Name == "ShowMessageBox")
            .Where(m =>
            {
                var p = m.GetParameters();
                return p.Length >= 3 && p[0].ParameterType == typeof(XUi)
                    && p[1].ParameterType == typeof(string) && p[2].ParameterType == typeof(string)
                    && p.Skip(3).All(x => x.HasDefaultValue);
            })
            .OrderBy(m => m.GetParameters().Length)
            .FirstOrDefault();
        if (show == null)
        {
            Log.Warning("[PaintUnlocked] Main menu warning not shown: this game version has no message box call I know.");
            return;
        }

        var args = show.GetParameters().Select(p => p.HasDefaultValue ? p.DefaultValue : null).ToArray();
        args[0] = xui;
        args[1] = Text(TitleKey, TitleEnglish);
        args[2] = Text(TextKey, TextEnglish).Replace("{0}", string.Join("\n", _copies));
        show.Invoke(null, args);
        Log.Out("[PaintUnlocked] Wrong OcbCustomTextures: warning shown on the main menu.");
    }

    private static string Text(string key, string english)
    {
        string text = GameCompat.Localize(key);
        return string.IsNullOrEmpty(text) || text == key ? english : text.Replace("\\n", "\n");
    }
}
