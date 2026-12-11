using Godot;
using HarmonyLib;
using MegaCrit.Sts2.Core.Entities.Cards;
using MegaCrit.Sts2.Core.Nodes.Cards.Holders;
using MegaCrit.Sts2.Core.Nodes.Screens;

namespace Hypergeo.HypergeoCode;

[HarmonyPatch(typeof(NCardPileScreen))]
internal static class CardPileScreenPatch
{
    private static readonly Dictionary<NCardPileScreen, DrawOddsView> Views = [];

    [HarmonyPostfix]
    [HarmonyPatch(nameof(NCardPileScreen._Ready))]
    private static void AfterReady(NCardPileScreen __instance) =>
        Guard.Run("Building the pile screen view", () =>
        {
            if (AllCardsPileScreenCoordinator.TryAttach(__instance))
                return;
            if (__instance.Pile.Type is not (PileType.Draw or PileType.Discard) ||
                Views.ContainsKey(__instance))
                return;
            var view = new DrawOddsView(__instance);
            Views.Add(__instance, view);
            view.Attach();
        });

    [HarmonyPrefix]
    [HarmonyPatch(nameof(NCardPileScreen._ExitTree))]
    private static void BeforeExitTree(NCardPileScreen __instance) =>
        Guard.Run("Tearing down the pile screen view", () =>
        {
            AllCardsPileScreenCoordinator.Detach(__instance);
            if (Views.Remove(__instance, out var view))
                view.Dispose();
        });

    /// <summary>
    /// All Cards opens with focus on its shelf rather than on the first card, whose hover
    /// tips would cover the grid. The game asks every screen this after opening it —
    /// deferred, so after the grid is filled — and again whenever a controller or the
    /// keyboard-only directions take over, and grabs the answer only while one of those
    /// is in use. The same on 0.111 to 0.115. Screens without the shelf keep the grid's
    /// answer.
    /// </summary>
    [HarmonyPostfix]
    [HarmonyPatch(nameof(NCardPileScreen.DefaultFocusedControl), MethodType.Getter)]
    private static void AfterDefaultFocusedControl(
        NCardPileScreen __instance, ref Control? __result)
    {
        var screen = __instance;
        if (Guard.Run<Control?>(
                "Choosing where All Cards starts focus",
                () => AllCardsPileScreenCoordinator.StartFocus(screen),
                onFailure: null) is { } start)
            __result = start;
    }

    public static bool TryShowHoverTips(NCardHolder holder)
    {
        if (AllCardsPileScreenCoordinator.TryShowHoverTips(holder))
            return true;
        foreach (var view in Views.Values)
            if (view.TryShowHoverTips(holder))
                return true;
        return false;
    }
}

[HarmonyPatch(typeof(NCardHolder), "CreateHoverTips")]
internal static class DrawOddsHoverTipPatch
{
    /// <summary>
    /// Returning false suppresses the game's own hover tips in favour of the mod's, so
    /// a failure here has to fall back to true: better the native tip than none at all.
    /// </summary>
    [HarmonyPrefix]
    private static bool BeforeCreateHoverTips(NCardHolder __instance) =>
        Guard.Run(
            "Showing the draw chance hover tip",
            () => !CardPileScreenPatch.TryShowHoverTips(__instance),
            onFailure: true);
}
