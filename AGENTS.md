# Hypergeometric Draw Odds — repository instructions

This repository is one Slay the Spire 2 mod. These instructions apply throughout it.
A more specific `AGENTS.md` may add to or override them for its directory.

`docs/sts2-modding.md` describes how the game's mod loader, manifest, and Steam Workshop
pipeline work. Those are platform facts. This file is how I want the work done.

## This mod

| | |
| --- | --- |
| Mod id | `Hypergeo` |
| Display name | Hypergeometric Draw Odds |
| Installs to | `<game>/mods/Hypergeo/` |
| Manifest | `Hypergeo.json` |
| Version is also printed in | `HypergeoCode/MainFile.cs` |
| Gameplay | Informational only; `affects_gameplay` is `false` and must stay `false` |
| Dependencies | None. Do not add BaseLib unless something actually needs it. |

The mod adds native-style draw-chance analysis to the combat pile screens. The core
calculation is `1 - C(N-K, n) / C(N, n)`, implemented in `HypergeoCode/Hypergeometric.cs`
and driven by `HypergeoCode/DrawOddsCalculator.cs`. Both are covered by
`Hypergeo.Tests` and are the one part of this mod that must never regress silently.

Note that `DrawOdds*` type names describe what the mod computes and are intentional.
`Hypergeo` is the mod's identity; `draw odds` is its subject matter.

### Game versions: both branches

The mod runs on **both branches**. As of 2026-12-11 main (public) is **0.111.1** and
the beta is **0.115.0**, both at or above `min_game_version` (0.111.0). Keep the
Workshop item open to both (see **Steam Workshop** below) and name both on the store
page. Until 2026-11-18 main was 0.107.1, which the loader refuses, and the mod was
beta-only.

### One build for every game version it loads on

The code runs on 0.111 (main) and 0.115 (the current beta), and on 0.113 and 0.114
(earlier betas), and the compatibility layer stays so one build serves them all. Where
the builds differ, the call goes through `HypergeoCode/GameCompat.cs` by name
and takes whichever form the running game has; never call a member that differs
between them directly. A direct call compiles against whichever `sts2.dll` is
installed and then throws `MissingMethodException` on the other build — when the
*containing method* is first called, before any of it runs, and inside `Guard`, so
all anyone sees is a feature that quietly stopped working. The known differences:

- `HoverTip.Id` — settable on 0.111, get-only on 0.113 (`GameCompat.SetHoverTipId`).
- `NHotkeyManager.Push/RemoveHotkeyReleasedBinding` — 0.113 added a trailing
  `long sequence = 0` and made Remove return it; 0.114 added a `Node owner` after the
  hotkey (`GameCompat.*HotkeyReleasedBinding`, which takes the owner and fills
  arguments by type). On 0.114 a binding fires only while its owner is visible and not
  behind an open screen, and Remove must be given the same owner as Push. The All
  Cards shortcut is owned by the combat **%** button, so on 0.114 it does not fire
  over the Draw or Discard pile screen; with **Override Draw Pile button** on, All
  Cards lists the Draw Pile key among its own close keys for the same reason.
- **Hotkey badges follow the input, not the button.** The **%** button is a duplicate of
  the Draw Pile button and would otherwise wear its badge. With **Override Draw Pile
  button** on, the Draw Pile's binding opens All Cards, so that badge sits on **%**
  (only while the Draw Pile is enabled, since a disabled one has released its key) and
  the Draw Pile shows none; off, each shows its own action (**%** shows nothing while
  the All Cards shortcut is unbound in the current scheme). `CloneHotkeyIconPatch`
  does it from `NButton.UpdateControllerButton`, and a Draw Pile refresh re-runs its
  clone's. The setting cannot change mid-run: Mod Settings is closed during one.
- **No keyboard-only default.** In keyboard-only mode W is the game's own `topPanel`
  key, and a default there fired both. The column is bindable but starts empty, the same
  rule as Pathing Plus. A rebind of an action with no entry used to throw inside the
  game's key swap (`map[input]`, unchecked) and leave Settings stuck listening, so
  prefixes on `ModifyMKbKey` / `ModifyKbOnlyKey` seed `Key.None` first, and prefixes on
  the private `ProcessHotkeyInput` / `ProcessFkbInput` drop key events with no keycode
  (vanilla never holds None, so they match nothing there). Saves from earlier versions
  can still hold the old keyboard-only W beside `topPanel`'s; only that default could
  leave both on W, so `ClearOldKeyboardOnlyDefault` removes the mod's at startup and
  on each combat attach (0.111 loads the maps after mods).
- `AmnesiaPower` and `AeonglassDominionPower` exist only from 0.114. `NextHandDraw`
  finds Aeonglass by class name, and `AmnesiaPredictionPatch` resolves its target by
  name in `Prepare`/`TargetMethod`, so it is skipped on 0.111.
- The `compressed` texture atlas became `compressed_atlas` in 0.113 (`GameArt`, which
  tries each path newest first).

0.115 added none: nothing the mod calls, patches or reads by name changed.

**All Cards opens on its shelf.** With a controller or keyboard-only directions, focus
starts on the Draw count (Rawdog Mode: the first live stepper), never on a card, whose
hover tips would cover the grid, and never on the search row. A postfix on the
`NCardPileScreen.DefaultFocusedControl` getter answers for the All Cards screen only;
the game reads it after opening any screen, and again when a controller or the
keyboard-only directions take over, and grabs it only in those modes, so the mouse is
unaffected. The Draw and Discard Pile screens have no shelf and keep the grid's answer.
The getter and its callers are the same on 0.111 to 0.115. The grid's own answer is
not: from 0.115 `NCardGrid` forgets its last focused holder on rebuild, while 0.111 and
0.114 keep a holder the rebuild has freed; All Cards never asks the grid.

Cards, relics or powers that only some supported versions have are referenced by
class name, never by `typeof`, so the older build does not fail a type load.

To check a new game build: compare the `[sts2]` member references, and for inlined
enum values and constants the whole normalized IL, between a DLL built against the
old game and one built against the new (`ilspycmd -il`); any difference is a
signature that moved. Then check what references cannot show: the Harmony targets by
name and parameter types (including new overloads), the private fields
`NextHandDraw.TurnBoundary` and `InputSettingsPatch` read by name (`_mKbInputMap`,
`_fKbInputMap`, `_controllerInputMap`, `SaveFKbInputMapping`, the two default getters), the
private `NInputManager.ProcessHotkeyInput` / `ProcessFkbInput` patched by string,
`ModifyMKbKey` / `ModifyKbOnlyKey`, `NButton._hotkeyIcon` and `UpdateControllerButton`
(`CloneHotkeyIconPatch`), the `NCardPileScreen.DefaultFocusedControl` getter and the
deferred `ActiveScreenContext.FocusOnDefaultControl` that reads it on open, node paths and
resource paths in the `.pck`, the `gameplay_ui` loc key, and every model that
overrides `ModifyHandDraw`, `ShouldDraw` or `BeforeHandDraw` (and their `…Late` forms) —
a new one that depends on per-turn bookkeeping needs a `TurnBoundary` entry. Effects
that draw when a card is played or on any other trigger (Steady Cadence, `AfterCardDrawn`)
have already moved the cards by the time the screen reads the piles, and need nothing.

The keyboard default is a patch on the game's default table, and on 0.114 the input
manager builds its maps from that table **before** mods load (the loader awaits a Steam
Workshop query first), so the patch arrives too late and W is unbound.
`InputSettingsPatch.MergeIntoLiveMaps` runs the game's defaults-then-saved merge again
at the start of `Install`, adding only actions the live maps lack — a rebinding is always
saved, so it is never touched — and holding a default back when another action already
has its key. Keep it if the patch ever moves.

### Surfaces to audit

Any directional change must be applied across all of these:

- the Draw Pile screen, the Discard Pile screen, and the combined **ALL** screen;
- individual-card odds, selected-card analysis, empty states, and the discard-pile
  boundary marker;
- the **ANY** and **ALL** aggregate calculations and the two `−`/`+` control rows;
- the native bottom information strip, the Draw Chance hover tip, selection outlines,
  and keyboard/controller dismissal.

## Mod UI: match the game

Treat the game's existing UI as the design system for this mod.

- Prefer duplicating or instantiating native game scenes, controls, textures,
  frames, hover tips, labels, buttons, selection outlines, and animations.
- Use the game's `MegaLabel`/`MegaRichTextLabel` fonts and theme values. Do not
  introduce generic Godot controls, arbitrary fonts, improvised colors, or
  custom panel styling when an equivalent game element exists.
- Before creating a UI element, inspect the installed game/decompiled source
  and find the closest native screen or widget to use as the reference.
- Preserve native interaction behavior: hover animation, click handling,
  focus behavior, tooltips, dismissal, input capture, and selection feedback.
- If a native element is duplicated outside its original container, reset all
  inherited anchors, offsets, scale, rotation, minimum size, and mouse filters,
  then explicitly center its label after it has a real layout size.
- Selection state must be visually unmistakable and should reuse the relevant
  native selection outline or reticle. Do not layer multiple independent
  selection indicators.
- Prefer native hover tips for contextual details instead of persistent tiny
  overlays. Persistent information belongs in the screen's native information
  strip or another established game surface.

UI work is not complete until it has been inspected in-game at the target
resolution and checked for overlap, centering, clipping, input leakage, hover
behavior, and consistency with adjacent native UI.

## Dense information: use structure and alignment

When presenting several related values, optimize for scanning.

- Prefer tables or explicit columns over prose-like runs of labels and values.
- Keep row labels left-aligned and numeric values right-aligned.
- Give numeric columns enough fixed or proportional width that values line up
  against the right side of their containing panel.
- Center controls within their rows and center text within button bounds.
- Use concise visible labels when space is limited and put the longer
  explanation in a native tooltip.
- Avoid placing important text over detailed card art. Use native dark
  backgrounds, information strips, or tooltip frames for legibility.

## Directional changes apply across the whole mod

A product or visual direction is a mod-wide rule unless the request explicitly
limits it to one screen.

Do not fix only the screenshot or screen where the inconsistency was reported.
Search for every implementation of the old wording, style, calculation, or
interaction and update or intentionally exempt each one. Keep shared behavior
in shared helpers where practical so screens cannot silently diverge.

For every directional change, audit all equivalent surfaces of this mod — see
**Surfaces to audit** above — including buttons, labels, selection state, hover
tips, persistent overlays, bottom information text, empty states, and
keyboard/controller dismissal.

## Version, verification, and GitHub

Every new mod version must be committed and pushed to this repository during the
same task.

1. Keep the manifest version and any displayed/logged version in sync.
2. Update user-facing documentation when behavior or controls change.
3. Build the mod and run its test suite before committing.
4. Check `git diff --check` and review the complete scoped diff.
5. Commit only the intended project files; preserve unrelated and untracked
   user files.
6. Push the active branch to GitHub and report the commit hash.

Do not describe a version as complete if it exists only in the working tree.
A local game deployment is separate from a GitHub release. Always deploy a
verified mod build when the game is not running, even if the user did not
separately request deployment. Verify the installed manifest and DLL after
copying. If the game is running, do not terminate it to replace a locked DLL;
report that deployment is pending instead.

## Steam Workshop

The `workshop/` directory is this mod's uploader workspace. See
`docs/sts2-modding.md` for what each file means.

- **Branch range.** With main at 0.111.1 (2026-11-18), the range stays empty — open
  to every branch, which is what a new upload gets by default. Only if main falls
  below `min_game_version` again must it be limited to the beta branch. Do not put `minBranch`/`maxBranch` in
  `workshop.json` (uploads carrying them time out; see `docs/sts2-modding.md`).
  Any limit is set by hand on the item's change-notes page after **every** upload,
  because Steam attaches it to that item version only.

- Never change the manifest `id` once the mod has been published. It is the
  Workshop item's identity, the install folder name, and the DLL filename.
- `workshop/mod_id.txt` is created by the uploader on the first publish and must
  be committed. Losing it orphans the published item and the next upload creates
  a duplicate.
- Stage uploads with `scripts/package-workshop.ps1`. It rebuilds Release and
  populates `workshop/content/`. Do not hand-copy files, and do not ship the
  `.pdb`.
- Fill in `changeNote` in `workshop/workshop.json` before every update; it is
  the changelog subscribers see.
- Bump the manifest version and push to GitHub before uploading, so the
  published version always corresponds to a commit.
