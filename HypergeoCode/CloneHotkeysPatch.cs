using System.Reflection;
using Godot;
using HarmonyLib;
using MegaCrit.Sts2.Core.ControllerInput;
using MegaCrit.Sts2.Core.Nodes.CommonUi;
using MegaCrit.Sts2.Core.Nodes.GodotExtensions;

namespace Hypergeo.HypergeoCode;

/// <summary>
/// Keeps the cloned All Cards button from registering the Draw Pile's hotkeys.
///
/// The clone is a duplicate of the game's own <c>NDrawPileButton</c>, so on entering
/// the tree it registers the same key the Draw Pile does. The hotkey manager fires the
/// most recent binding, which was the clone's, and the clone has no pile to open — so
/// the Draw Pile key did nothing. On 0.111 that lasted until the real button next
/// re-registered on being re-enabled. From 0.114 a re-enabled button gets its old
/// priority back instead of a new one, so the clone kept the key for the whole combat.
///
/// Every registration path goes through <c>RegisterHotkeys</c>: the parameterless
/// form on 0.111, and on 0.114 the private <c>RegisterHotkeys(bool restorePriority)</c>
/// that the parameterless one forwards to. Every overload is patched, so both builds
/// are covered. The clone's own shortcut is pushed separately and is not affected.
/// </summary>
[HarmonyPatch]
internal static class CloneHotkeysPatch
{
    private static readonly HashSet<NButton> Clones = [];

    public static void Register(NButton clone) => Clones.Add(clone);

    public static void Forget(NButton clone) => Clones.Remove(clone);

    public static bool IsClone(NButton button) => Clones.Contains(button);

    [HarmonyTargetMethods]
    private static IEnumerable<MethodBase> TargetMethods() =>
        AccessTools.GetDeclaredMethods(typeof(NButton)).Where(m => m.Name == "RegisterHotkeys");

    /// <summary>A failure lets the registration through, as the game would have it.</summary>
    [HarmonyPrefix]
    private static bool BeforeRegisterHotkeys(NButton __instance) => Guard.Run(
        "Keeping the All Cards button off the Draw Pile key",
        () => !Clones.Contains(__instance),
        onFailure: true);
}

/// <summary>
/// Gives the cloned All Cards button its own hotkey badge.
///
/// The badge comes from the button it was duplicated from, so it named the Draw Pile's
/// binding — the same L2 as the Draw Pile beside it, for a button L2 does not press.
/// Each button now shows its own action: the clone shows the All Cards shortcut, and
/// nothing at all while that has no binding in the current scheme (it starts with none on
/// a controller). With <b>Override Draw Pile button</b> on, L2 opening All Cards is the
/// Draw Pile button doing something new, and its own badge already says L2.
///
/// <c>UpdateControllerButton</c> is where every badge refresh lands — entering the tree,
/// enable and disable, switching between mouse, keyboard-only and controller, and a
/// rebind — so one postfix keeps the badge right through all of them.
/// </summary>
[HarmonyPatch(typeof(NButton), "UpdateControllerButton")]
internal static class CloneHotkeyIconPatch
{
    private static readonly AccessTools.FieldRef<NButton, NHotkeyIcon?> HotkeyIcon =
        AccessTools.FieldRefAccess<NButton, NHotkeyIcon?>("_hotkeyIcon");

    [HarmonyPostfix]
    private static void AfterUpdateControllerButton(NButton __instance) => Guard.Run(
        "Showing the All Cards button's own hotkey",
        () =>
        {
            if (!CloneHotkeysPatch.IsClone(__instance) ||
                HotkeyIcon(__instance) is not { Visible: true } icon ||
                NInputManager.Instance is not { } input)
                return;
            var bound = NControllerManager.Instance?.InputType == InputType.Controller
                ? input.GetHotkeyIcon(AllCardsHotkey.Action) is not null
                : input.GetCurrentHotkey(AllCardsHotkey.Action) != Key.None;
            if (bound)
                icon.UpdateInput(AllCardsHotkey.Action);
            else
                icon.Visible = false;
        });
}
