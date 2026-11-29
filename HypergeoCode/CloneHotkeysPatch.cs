using System.Reflection;
using Godot;
using HarmonyLib;
using MegaCrit.Sts2.Core.ControllerInput;
using MegaCrit.Sts2.Core.Nodes.Combat;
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
    /// <summary>Each clone, and the Draw Pile button it was duplicated from.</summary>
    private static readonly Dictionary<NButton, NButton> Clones = [];

    public static void Register(NButton clone, NButton original) => Clones[clone] = original;

    public static void Forget(NButton clone) => Clones.Remove(clone);

    public static bool IsClone(NButton button) => Clones.ContainsKey(button);

    public static NButton? OriginalOf(NButton clone) => Clones.GetValueOrDefault(clone);

    public static IReadOnlyList<NButton> ClonesOf(NButton original) =>
        Clones.Where(pair => pair.Value == original).Select(pair => pair.Key).ToList();

    [HarmonyTargetMethods]
    private static IEnumerable<MethodBase> TargetMethods() =>
        AccessTools.GetDeclaredMethods(typeof(NButton)).Where(m => m.Name == "RegisterHotkeys");

    /// <summary>A failure lets the registration through, as the game would have it.</summary>
    [HarmonyPrefix]
    private static bool BeforeRegisterHotkeys(NButton __instance) => Guard.Run(
        "Keeping the All Cards button off the Draw Pile key",
        () => !Clones.ContainsKey(__instance),
        onFailure: true);
}

/// <summary>
/// Puts each hotkey badge on the button its input actually presses.
///
/// The All Cards button is a duplicate of the Draw Pile button and inherited its badge, so
/// both showed L2. Now the badge follows the input:
/// <list type="bullet">
/// <item>With <b>Override Draw Pile button</b> on, the Draw Pile's binding opens All Cards,
/// so its badge moves to the All Cards button and the Draw Pile shows none. It follows
/// the Draw Pile's own state too: when the game disables the piles (choosing cards from
/// the hand, say), the binding does nothing, and the badge goes with it.</item>
/// <item>With it off, each button shows its own action: the Draw Pile its binding, the
/// All Cards button the All Cards shortcut's — and nothing while that has no binding in
/// the current scheme, which is how it starts on a controller.</item>
/// </list>
///
/// <c>UpdateControllerButton</c> is where every badge refresh lands — entering the tree,
/// enable and disable, switching between mouse, keyboard-only and controller, and a
/// rebind — so one postfix keeps the badges right through all of them. The setting
/// itself can only change outside a run (Mod Settings is closed during one), so every
/// combat starts with the badges placed for it.
/// </summary>
[HarmonyPatch(typeof(NButton), "UpdateControllerButton")]
internal static class CloneHotkeyIconPatch
{
    private static readonly AccessTools.FieldRef<NButton, NHotkeyIcon?> HotkeyIcon =
        AccessTools.FieldRefAccess<NButton, NHotkeyIcon?>("_hotkeyIcon");

    private static readonly MethodInfo? UpdateControllerButton =
        AccessTools.Method(typeof(NButton), "UpdateControllerButton");

    [HarmonyPostfix]
    private static void AfterUpdateControllerButton(NButton __instance) => Guard.Run(
        "Placing the Draw Pile and All Cards hotkey badges",
        () =>
        {
            if (CloneHotkeysPatch.IsClone(__instance))
                PlaceCloneBadge(__instance);
            else if (__instance is NDrawPileButton)
                PlaceDrawPileBadge(__instance);
        });

    private static void PlaceCloneBadge(NButton clone)
    {
        // Hidden by the game itself: no controller or keyboard-only navigation in use,
        // or the button is disabled.
        if (HotkeyIcon(clone) is not { Visible: true } icon)
            return;
        if (HypergeoSettings.DrawPileTakeover)
        {
            // The badge stands for the Draw Pile's binding, which only works while the
            // Draw Pile button is enabled.
            var drawPile = CloneHotkeysPatch.OriginalOf(clone);
            if (drawPile is { IsEnabled: true } && IsBound(MegaInput.viewDrawPile))
                icon.UpdateInput(MegaInput.viewDrawPile);
            else
                icon.Visible = false;
        }
        else if (IsBound(AllCardsHotkey.Action))
            icon.UpdateInput(AllCardsHotkey.Action);
        else
            icon.Visible = false;
    }

    private static void PlaceDrawPileBadge(NButton drawPile)
    {
        if (HypergeoSettings.DrawPileTakeover && HotkeyIcon(drawPile) is { } icon)
            icon.Visible = false;
        // The clone's badge depends on this button's state, which just changed, and
        // nothing else would tell the clone.
        foreach (var clone in CloneHotkeysPatch.ClonesOf(drawPile))
            if (GodotObject.IsInstanceValid(clone))
                UpdateControllerButton?.Invoke(clone, null);
    }

    private static bool IsBound(string action) =>
        NInputManager.Instance is { } input &&
        (NControllerManager.Instance?.InputType == InputType.Controller
            ? input.GetHotkeyIcon(action) is not null
            : input.GetCurrentHotkey(action) != Key.None);
}
