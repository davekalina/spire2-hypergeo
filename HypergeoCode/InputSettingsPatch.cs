using System.Reflection;
using Godot;
using HarmonyLib;
using MegaCrit.Sts2.Core.Nodes.CommonUi;
using MegaCrit.Sts2.Core.Nodes.Screens.Settings;
using MegaCrit.Sts2.addons.mega_text;

namespace Hypergeo.HypergeoCode;

/// <summary>
/// Teaches the game's input system about the All Cards shortcut: a keyboard default,
/// a readable label in Settings → Input, and a safe first controller binding.
/// </summary>
[HarmonyPatch(typeof(NInputManager))]
internal static class InputSettingsPatch
{
    private static readonly FieldInfo? ControllerMapField = typeof(NInputManager)
        .GetField("_controllerInputMap", BindingFlags.Instance | BindingFlags.NonPublic);

    /// <summary>
    /// Put the shortcut in the defaults rather than injecting it after load. The
    /// defaults are the base every saved mapping is layered onto and the exact thing
    /// Reset to Default restores, so this is the one place that covers a fresh profile,
    /// a returning one, and a reset alike.
    /// </summary>
    [HarmonyPostfix]
    [HarmonyPatch("DefaultHotkeyInputMap", MethodType.Getter)]
    private static void AfterDefaultHotkeyInputMap(
        Dictionary<StringName, Key> __result) =>
        __result[AllCardsHotkey.Action] = AllCardsHotkey.DefaultKey;

    // No keyboard-only default, deliberately. That mode is a separate map in which W is
    // already the game's own top-panel key, and a default there fired both at once. The
    // keyboard-only column stays bindable; it just starts empty, as Pathing Plus's does.

    /// <summary>
    /// Redoes the game's own merge — defaults first, the player's saved keys over them —
    /// for any action the live maps are missing, now that the defaults include it.
    ///
    /// The patch above only helps if it exists when the game reads its defaults, and
    /// nothing promises that. <c>NInputManager</c> builds its maps once Steam Input has
    /// initialised; the mod loader first waits on a Steam Workshop query and only then
    /// runs mod initializers. When the input manager wins, as it does on 0.114, the maps
    /// are built from the unpatched tables and the shortcut simply has no key — no error,
    /// nothing.
    ///
    /// Only missing actions are filled. The game saves the whole map whenever anything is
    /// rebound, so a key the player chose is already there and is never touched. A
    /// default is also held back when another action already has that key: while the
    /// shortcut was missing, a player could have given its key to something else, and
    /// one key opening two things is worse than a shortcut with none. An empty map means
    /// the manager has not loaded yet, and it will read the patched defaults itself.
    /// </summary>
    internal static void MergeIntoLiveMaps()
    {
        if (NInputManager.Instance is not { } manager)
            return;
        Merge(manager, "_mKbInputMap", "DefaultHotkeyInputMap");
        Merge(manager, "_fKbInputMap", "DefaultKbOnlyInputMap");
    }

    private static void Merge(NInputManager manager, string liveField, string defaultsProperty)
    {
        if (LiveMap(manager, liveField) is not { } live)
            return;
        // Not loaded yet: the manager reads the patched defaults when it is.
        if (live.Count == 0)
            return;
        if (AccessTools.PropertyGetter(typeof(NInputManager), defaultsProperty)?.Invoke(null, null)
            is not Dictionary<StringName, Key> defaults)
        {
            MainFile.Logger.Warn($"NInputManager.{defaultsProperty} not found; shortcut defaults may be missing.");
            return;
        }
        foreach (var (action, key) in defaults)
        {
            if (live.ContainsKey(action))
                continue;
            if (live.FirstOrDefault(binding => binding.Value == key).Key is { } holder)
            {
                MainFile.Logger.Info($"{action} left without its default, {key}: {holder} already has it.");
                continue;
            }
            live[action] = key;
            MainFile.Logger.Info($"Input map was built before mods loaded; gave {action} its default, {key}.");
        }
    }

    /// <summary>
    /// Lets an action with no key in a map be rebound to a key another action holds.
    ///
    /// Rebinding swaps keys: the action that held the key is handed the rebound action's
    /// old one, read with <c>map[input]</c> and no check that it exists. An action with
    /// no entry — the shortcut in the keyboard-only map, which deliberately has no
    /// default — threw there, and the throw escaped the settings panel before it stopped
    /// listening, leaving it stuck waiting for a key. Seeding <c>Key.None</c> first turns
    /// the swap into what it means here: the previous holder becomes unbound, visibly, in
    /// the same list. Any action, not only this mod's, since the failure is the same.
    /// </summary>
    [HarmonyPrefix]
    [HarmonyPatch(nameof(NInputManager.ModifyMKbKey))]
    private static void BeforeModifyMKbKey(NInputManager __instance, StringName input) =>
        Guard.Run("Preparing a keyboard rebind", () => SeedUnbound(__instance, "_mKbInputMap", input));

    [HarmonyPrefix]
    [HarmonyPatch(nameof(NInputManager.ModifyKbOnlyKey))]
    private static void BeforeModifyKbOnlyKey(NInputManager __instance, StringName input) =>
        Guard.Run("Preparing a keyboard-only rebind", () => SeedUnbound(__instance, "_fKbInputMap", input));

    private static void SeedUnbound(NInputManager manager, string liveField, StringName input) =>
        LiveMap(manager, liveField)?.TryAdd(input, Key.None);

    private static Dictionary<StringName, Key>? LiveMap(NInputManager manager, string field)
    {
        if (AccessTools.Field(typeof(NInputManager), field)?.GetValue(manager) is Dictionary<StringName, Key> map)
            return map;
        MainFile.Logger.Warn($"NInputManager.{field} not found; shortcut defaults may be missing.");
        return null;
    }

    /// <summary>
    /// Rebinding a controller button swaps it with whatever held it, by giving that
    /// input the button the rebound action used to have. The shortcut starts with no
    /// controller button at all, so there is nothing to hand over and the game would
    /// throw looking for it.
    ///
    /// Free the button instead: whatever held it becomes unbound, which is visible in
    /// the same list and is the honest outcome when a nineteen-button pad gains a
    /// twentieth action. This only runs for a shortcut that is currently unbound, a
    /// state the game's own actions are never in.
    /// </summary>
    [HarmonyPrefix]
    [HarmonyPatch(nameof(NInputManager.ModifyControllerButton))]
    private static void BeforeModifyControllerButton(
        NInputManager __instance, StringName input, StringName controllerInput) =>
        Guard.Run("Freeing a controller button for the All Cards shortcut", () =>
        {
            if (input.ToString() != AllCardsHotkey.Action)
                return;
            if (ControllerMapField?.GetValue(__instance) is not
                Dictionary<StringName, StringName> map)
                return;
            if (map.ContainsKey(input))
                return;
            foreach (var held in map
                         .Where(binding => binding.Value == controllerInput)
                         .Select(binding => binding.Key)
                         .ToList())
                map.Remove(held);
        });
}

/// <summary>Gives the shortcut's settings row a readable name.</summary>
[HarmonyPatch(typeof(NInputSettingsEntry))]
internal static class InputSettingsEntryPatch
{
    /// <summary>
    /// Every other row takes its title from the game's localisation tables, which a mod
    /// cannot add to, so this one is written directly after the row builds itself.
    /// </summary>
    [HarmonyPostfix]
    [HarmonyPatch(nameof(NInputSettingsEntry._Ready))]
    private static void AfterReady(NInputSettingsEntry __instance) =>
        Guard.Run("Naming the All Cards row in Settings", () =>
        {
            if (__instance.InputName?.ToString() != AllCardsHotkey.Action)
                return;
            // A MegaLabel since 0.110; it was a MegaRichTextLabel before, and asking
            // for the wrong one throws rather than returning null.
            __instance.GetNode<MegaLabel>("%InputLabel").Text =
                AllCardsHotkey.SettingsTitle;
        });
}
