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
/// Puts each hotkey badge on the button its input actually presses.
///
/// The All Cards button is a duplicate of the Draw Pile button and inherited its badge, so
/// both showed L2. Now the badge follows the input:
/// <list type="bullet">
/// <item>With <b>Override Draw Pile button</b> on, the Draw Pile's binding opens All Cards,
/// so its badge moves to the All Cards button and the Draw Pile shows none.</item>
/// <item>With it off, each button shows its own action: the Draw Pile its binding, the
/// All Cards button the All Cards shortcut's — and nothing while that has no binding in
/// the current scheme, which is how it starts on a controller.</item>
/// </list>
///
/// <c>UpdateControllerButton</c> is where every badge refresh lands — entering the tree,
/// enable and disable, switching between mouse, keyboard-only and controller, and a
/// rebind — so one postfix keeps the badges right through all of them. Toggling the
/// setting raises the game's own rebind signal for the same reason
/// (<see cref="ModSettingsPatch" />).
/// </summary>
[HarmonyPatch(typeof(NButton), "UpdateControllerButton")]
internal static class CloneHotkeyIconPatch
{
    private static readonly AccessTools.FieldRef<NButton, NHotkeyIcon?> HotkeyIcon =
        AccessTools.FieldRefAccess<NButton, NHotkeyIcon?>("_hotkeyIcon");

    [HarmonyPostfix]
    private static void AfterUpdateControllerButton(NButton __instance) => Guard.Run(
        "Placing the Draw Pile and All Cards hotkey badges",
        () =>
        {
            // Hidden by the game itself: no controller or keyboard-only navigation in
            // use, or the button is disabled.
            if (HotkeyIcon(__instance) is not { Visible: true } icon)
                return;
            var takeover = HypergeoSettings.DrawPileTakeover;
            if (CloneHotkeysPatch.IsClone(__instance))
            {
                var action = takeover ? MegaInput.viewDrawPile.ToString() : AllCardsHotkey.Action;
                if (IsBound(action))
                    icon.UpdateInput(action);
                else
                    icon.Visible = false;
            }
            else if (takeover && __instance is NDrawPileButton)
                icon.Visible = false;
        });

    private static bool IsBound(string action) =>
        NInputManager.Instance is { } input &&
        (NControllerManager.Instance?.InputType == InputType.Controller
            ? input.GetHotkeyIcon(action) is not null
            : input.GetCurrentHotkey(action) != Key.None);
}
