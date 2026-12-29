# Plan: Outer Loop UI/UX v2 - Push-Up / Push-Down Page Flow (2026-12-04)

> Status: implemented
> Evidence: P0, A-E and F landed in main (F shipped as PauseMenu + world compendium 4fe5b217/66ac18a3; E3 via PhaseManager.ShouldDeferResetToSettleMode; abandon via 06466829)
> Note: Section 6 Open Items remain: #2 volume/mixer settings UI (Sfx.MasterVolume is a non-persisted static float; no volume/fullscreen UI), #3 compendium UI content pass, #4 portrait layout deferred, #6 Miro flow frame stale, #7 graduation slot baseline (33) unresolved, #11 post-target escalation shelved.
> Regression: 0/1 closed; play-pending: RC-20261229-result-advance-in-hero

> 原状态: IMPLEMENTED IN MAIN (reconciled 2026-12-26; header previously read "implementation NOT started").
> P0, A-D, E1/E2a/E2b/E4/E5/E6 and F landed in production (F shipped as PauseMenu + world-space compendium:
> `PauseMenuTests`/`GamePauseTests`/`PauseGateTests`/`CompendiumTests`, commits 4fe5b217 and 66ac18a3);
> terminal-Result-to-settle routing and settle shelf/chip refresh are also live
> (`PhaseManager.ShouldDeferResetToSettleMode`, `ShopManager.RebuildShelfAfterSettle`, `ShopChrome.Refresh`).
> Abandon-run landed via `plans/plan-abandon-run-2026-12-18.md`. Remaining follow-ups live in §6 Open Items
> (mixer volume #2, 图鉴 UI pass #3, portrait #4, Miro sync #6, graduation baseline #7, shelved #11). The step
> log below is the historical per-slice record from implementation time.
> Design source of truth: `docs/OuterLoop_Design_Of_Record.md` - this plan IMPLEMENTS it and does not
> restate its numbers (pack rule §4, gold §5, progression §6, curves §7, meta roster §8, state §12).
> Interaction prototype: `docs/demo/OuterLoopSettleDemo.html` (2026-12-13 settled; its numbers are
> deliberately rough). One-page map: `docs/demo/OuterLoopUnlockMap.html`. The Miro page-flow frame
> 「页面转场图 v2」 is STALE (still shows the retired +2H page - open item 6).
> Order (2026-12-13 user direction "logic first"): P0 fixed-battle criterion -> A S5 economy core ->
> B unlock set + shop filter -> C server state -> D S2 popup -> E S1 settle mode -> F S3 settings +
> 图鉴. C may run in parallel with A/B; D must precede E (E's entry is the terminal popup).
> Plan revision history (11-27 .. 12-13) is preserved in Appendix A.

## 1. Final Page Flow (linear vertical stack, every leg is a push; run-end settles IN the shop)

World stack (camera pages, `PhaseFlightPlanner.PageHeightWorld`):

| Page | World Y | Status |
|---|---|---|
| 商店 | 0 | existing; doubles as the SETTLE page via settle mode (12-09) |
| 战斗 | +1H | existing; 选敌页 interposes when `selectionPageEnabled` (both legs upward) |

(The +2H 结算/卡包解锁 page of the 12-05/06/08 revisions is RETIRED 2026-12-09 - the pack offer
lives in the shop page's settle mode; there is nothing above combat any more.)

Transitions:

| From -> To | Trigger | Motion |
|---|---|---|
| 商店 -> 战斗 | 离开商店 | push up 1 page (existing ShopToCombat / selection leg1+leg2) |
| 战斗(终局) -> 商店(结算模式) | terminal Result page [查看结算] pressed, after the FIXED battle count played out (economy doc 6.3: 4/7/10 battles) | push down 1 page on the EXISTING ResultToShop leg; the landing shop enters settle mode instead of generating the shelf |
| 战斗(非终局) -> 商店 | Result page [继续] button | push down 1 page (existing ResultToShop direction) |
| 商店(结算模式) -> 商店(正常) | [确认] of the LAST pick (every card flipped), or the single [确认] of a no-pack run-end | NO camera move: `ResetRun` fires, the shelf is generated from the new unlocked set (S4 chips recompute) and the SAME visit continues as the normal shop; 离开商店 is dimmed + denial-once-per-enter until this point |

- Entries (no main page): new account -> 教程战斗 -> 商店 (`TutorialManager.IsTutorialActive`,
	unchanged); old account -> 商店 directly (boot lands on shop, unchanged).
- Per-combat settlement = the Result PAGE over the combat page, no camera move. The Result PHASE
	stays in the engine; only its presentation upgrades (S2). Form settled 2026-12-13 (user ruling):
	the 12-13 full-page chart page is KEPT and gains an explicit advance button - there is no popup.
	The run's LAST battle renders the same page with the button reading 查看结算; its press runs the
	settle-mode row above (E wires the mode behind that same callback).
- 设置弹窗: opened by ❚❚ (`ShopHudBinder.ActionKey.Options`, currently a placeholder log) or ESC
	from any loop page. Items: 音量 / 全屏窗口 / 图鉴 / 弃局确认 / 退出游戏确认 (S3).
- ALL returns are natural downward pushes - the loop-seam (cover + teleport) is cancelled; the
	run-end settle adds NO camera leg of its own (12-09).

## 2. Engine Seams (6)

### S1 - 商店结算模式 (ShopSettleMode, new; 12-09 rework - the +2H settle page is retired)

> **Superseded in part (2026-12-15).** The PRESENTATION half of this section is replaced by
> `plans/plan-settle-mode-left-column-2026-12-14.md`: the settle UI is left-column page content of
> the shop page, [确认] is removed (the borrowed top-left button is the only forward control), and
> the graduation memorial is retired - what opens after graduation is a ranked mode to be designed
> later. The seams, the predicates and the exit sequence below are unchanged, with one addition on
> the exit: `ShopManager.RebuildShelfAfterSettle` now also runs the state steps of a normal new-run
> first shop (per-visit Shop stream, slot caps + max HP recompute, the first shop's payday) and
> makes the starting-card offer (user rulings 2026-12-15). The slot rule itself lives in
> `docs/OuterLoop_Design_Of_Record.md` §7.

- NOT a world page any more: settle mode is a presentation state of the EXISTING shop page
	(world Y 0). Enable flag `settleModeEnabled` on `PhaseTransitionConfigSO` (next to
	`selectionPageEnabled`; renamed from the retired `settlePageEnabled`).
- Trigger seam: still needs a public read of run-ended state (new `PhaseManager.IsRunEnded`
	property wrapping `_isRunEnded`) and a public reset entry `PhaseManager.ResetRunForNewRun()`
	(`ResetRun` itself stays private; reset only, no phase re-entry). The run's LAST battle
	advances from its terminal popup variant ([查看结算], S2) and runs the EXISTING ResultToShop
	travel - no new camera leg. `AdvanceFromResultToShop` gains a branch:
	when `IsRunEnded && settleModeEnabled && PhaseTransitionDriver.Available` it SKIPS the inline `ResetRun`
	(deferred to the mode's exit, see below) and arms the mode; the landing `EnterShop` then
	activates settle mode and suppresses shelf generation for the visit. **The skip predicate
	MUST equal the activation predicate** (12-09 review P1): bypass is `PhaseTransitionDriver.Available`
	(the driver's existing four-condition predicate - `cfg.enabled` / batch / `overrideCombatSeed` /
	NullVisuals; do NOT invent a parallel flag, 12-11 review) - a bypassed run-end keeps the inline
	reset firing; otherwise a
	flagged-but-bypassed run-end would skip the inline reset AND never reach the mode's exit,
	and `ResetRun` would run ZERO times. Non-terminal battles and every bypass path keep the
	legacy popup->shop behavior verbatim. The phase stays Shop throughout - no latch / phase
	tricks (the 12-05 Result-dwell machinery dies with the page). Input (12-09 review): the
	reveal overlay holds a `ShopInputGate.Block()` pair for its duration only (shop PhysButtons
	consult `ShopInputGate`, NOT `CombatManager.BlockInput`; release at overlay close, pair kept
	honest via a flag); the overlay's own card flips use the demo's `animating` lock; 离开商店
	is dimmed by refusal for the whole mode, not via a gate hold.
- What the mode shows (port from demo v3, 12-09):
	- Shop chrome stays visible (top-bar chips, HP mirror, ❚❚ at its normal top-right shop home -
		the HudViewportPin settle-dwell clause is RETIRED with the +2H page).
	- `ShopSectionPanels` renders ONLY the 卡组 panel + the 商店升级 panel (they still show the
		CONCLUDED run's deck/upgrades - `ResetRun` has not fired yet).
	- Shelf + board generation suppressed for the visit (no `ShopBoardPipeline` run while the
		mode is active).
	- Right column: the packoffer combo = an LV chip + XP bar row over the 卡包 panel.
		- LV chip: `LV` + completed picks (claimed packs + purchases; increments as each pick is
			confirmed during the walk; display cap 31 = the grant slots).
		- XP bar: fill = (careerXP - cumT(last GRANTED threshold)) / need(next threshold); STATIC
			during the walk (the whole run-end grant is already banked at settlement); tooltip
			"距下一卡包还需 X XP"; the graduation memorial screen renders NO combo/XP bar at all
			(12-09 review: the old "full bar at graduation" clause had no surface to live on).
		- 卡包 panel: header 卡包 n/m - n = the CURRENT pick (1-based, 12-09 ruling), m = picks
			granted by this run-end; K=3 slots under it, K=4 from G8 (REVISED 2026-12-21: every row keeps
			K slots; the run-10 5th "fixed extra offer" slot is retired - see the S1 EXCEPTION).
- Picks (the COUNT is economy doc 6.2; the mode never computes XP or grants): the run-end's stored
	picks are walked in order - offer row -> reveal -> [确认] -> next pick's row; when the last pick is
	confirmed the mode exits. No row has an extra slot: G10's XP-gain #1 is the free fixed unlock
	card `fixed_g10_xp_gain`, shown on the first reveal without spending a pick (see the EXCEPTION below).
- Exit = the [确认] of the last pick's reveal, or the single [确认] of a no-pack run-end (2026-12-05:
	there is NO separate [开始下一局] button): -> fire `ResetRun` through the new public entry
	`PhaseManager.ResetRunForNewRun()` (full contents unchanged, S5), THEN
	generate the shelf for the new run (the new unlocked set feeds `ShopBoardPipeline` AND the S4 ✦几率
	chips recompute), then end the mode - the SAME shop visit continues as the normal shop (12-09
	ruling: 原地转正常商店). NO camera move on exit. 离开商店 is dimmed + denial-once-per-enter
	(PhysButton refusal) for the whole mode - the player cannot leave before every pick is consumed.
	every granted pick is consumed exactly once - a pack open OR a purchase; grants = opened
	packs + purchases.
- No-pack run-end (19% at the settled curve): the mode still activates - the combo shows LV + XP bar
	only (卡包 panel hidden) and the single [确认] is the whole content and the exit (12-05 ruling
	kept: no empty offer row).
- Class: `ShopSettleMode.cs` - child component on the ShopManager GameObject (code placement guide:
	shop state/UI), binder doctrine (`OpponentSelectPage` precedent): static `Bootstrap(offerRow)` /
	`TeardownStatic()` / `onConfirmed` callback; reveal-scene entry `OpenReveal(pack)` with states
	`pending -> flipping -> allFlipped -> confirmed`; a pick queue (`picksLeft` = exactly the picks
	this run-end granted; there is no carry state). Visual identity lives in prefabs, the class only
	pushes strings and actions.
- Pack prefab: `SettlePackStack.prefab` per the `OpponentSelectPanel` dumb-reference-hub doctrine.
	A pack is a **stack of card backs** - N backs, N = pack size (2 for picks 1-5, 3 afterwards -
	proposed), cascading toward the upper-left exactly like the shop's duplicate stack
	(`ShopUXManager.duplicateStackOffset`, scene value (-0.1, +0.1, +0.02): front card at the slot,
	copies peek out behind). Under the stack: ONE standard light world button
	(`Tpl_WorldButton` slots ButtonFace / OwnerText / CardShadow) whose label is the pack's tag name
	(12-09; label settled 2026-12-13): kind name on a directed pack, 随机 on a pure-mixed pack, ✦✦✦ on
	the gold pack, 升级 on a meta pack (the ✦✦✦ mark IS the contains-a-Rare contract); HOVER SWAPS the
	label to 选择 - REUSE the existing `PhysButton.label` +
	`hoverText` + `UpdateLabelSwap()` (already in the engine, `PhysButton.cs:52-55/410-415`,
	12-09 review): the tag name rides `label`, 选择 rides `hoverText`, and the mode writes the
	rest text back on unhover (the existing unhover-does-not-restore gotcha). NOT a new behavior.
	The meta card's slot button reads 选择 statically (no swap). 10 directed kinds exist
	(4 family lanes + 5 mechanic tags + utility) plus the standalone gold pack (economy doc 4-5);
	packs never contain Commons. No lane progress text, no pool counts on the page. No parsing, no
	tweens in the hub.
- Offer row: one row PER PICK - width, composition and the meta cadence come from economy doc 4.6
	(K=3, K=4 from G8; gold at q, directed at p, else pure-mixed; at most one pack of a kind per row,
	gold included; meta packs take a slot at 10%/slot). A meta PACK can take an offer slot (roster in
	economy doc 8: XP gain
	economy doc 8). No lane picker. Composition comes from S5 - the mode is a PRESENTATION of
	already-rolled rows,
	it never rolls.
	EXCEPTION (12-11 ruling; SUPERSEDED 2026-12-21 by plan-meta-fixed-unlock-cards-2026-12-21): the
	run-10 settle's FIXED first offer of the XP-gain purchase no longer rides as an EXTRA 5th slot.
	G10's XP-gain #1 is a FREE fixed grant shown as the fixed unlock card `fixed_g10_xp_gain` on the
	first reveal (with the 13 fixed unlock cards); it costs no pick and every offer row keeps K slots
	(K=3, K=4 from G8). The meta pool opens after the run-10 settle as before (run > 10).
- Meta pack (2026-12-13: UNIFORM with every other pack; roster + behaviour in economy doc 8): a
	FACE-DOWN card-back stack of 2 in the offer slot; 选择 spreads it face-down exactly like a card
	pack, every card must be flipped, [确认] lights only then; faces are upgrade faces (name + effect).
	SAME reveal state machine - no meta-specific branch; the only difference is that taking it applies
	the two effects instead of adding cards. A lone remaining purchase is a 1-card pack.
- 开包 reveal scene (presentation only; replaces the 12-04 squash-flip ritual and the "本次解锁" tray).
	On 选择 (the slot button, 12-09) the stack's cards fly to the page center, **enlarge and spread out
	horizontally, face-down**, on the shared stagger (`PhaseFlightPlanner` delay pattern); the number of
	spread cards is the pack size.
	- Unrevealed card: hover lifts it (standard `.phys` hover); click flips it with the engine squash flip
		(`CardPhysObjScript.flipDuration` 0.3 s: scaleX -> 0 InQuad 150 ms, face swap, -> 1 OutQuad 150 ms).
	- Revealed card: hover lifts it and shows `CardTagTooltip` tips - card-type block, one block per
		visible tag, card-reference block; host's right side, flipping left on overflow; 0.1 s hover delay.
		No flip-back.
	- A dimmed **[确认]** button sits below the spread cards (CardFaceDim, no shadow, denial once per
		hover-enter) and lights once every card is revealed.
	- On [确认] all revealed cards shrink while flying to the **options button (❚❚)** position; the
		mode then shows the next pick's offer row or exits (see Exit).
	- Revealed faces are real card data: name / cardDesc / tags / attack from the card prefab, art where
		wired, tooltips from `TagTooltipDatabaseSO`. A meta pack's faces are upgrade faces (name + effect
		text) instead of card prefab data - same flip flow. Packs never contain Commons (economy doc 3).
	- All durations/ease from `PhaseTransitionConfigSO` (combat-scaled like existing transitions); no new
		hover physics parameters anywhere (UIUX global-physics rule).
- Milestone unlock tile (2026-12-06: confirmed in passing - the user treated the tile as expected
	behavior when it was missing at G1; the old "first tile = G2" noise rationale is superseded):
	when the run crosses a ladder rung (economy doc 6.1, EVERY rung including G1's directed unlock),
	a face-down "unlock tile" rides the run-end's FIRST PACK reveal (meta-card picks have no reveal
	and must not lose the tile - 12-06 demo ruling) - it peeks out behind pack stack with a distinct
	back, sits at the right end of the spread, must be flipped before [确认], and flies to ❚❚ with
	the cards. It is not part of the stack, so "stack count = pack size" stays true. Ceiling-only
	rungs could stay implicit (shop counter).
- Options button (❚❚): RETIRED clause (12-09) - the button keeps its normal top-right shop home for
	the whole settle mode (the phase never leaves Shop, so NO `HudViewportPin` change is needed; the
	12-05 combat-home clause and its settle-dwell pin work die with the +2H page). It remains the
	flight target of the confirmed cards (its live pinned top-right position).
- Layout: the portrait pass is deferred (user ruling 2026-12-05) - the demo stays landscape and the page
	geometry is decided in the unified portrait UI pass.
- Graduation state: all pools exhausted -> the mode renders the 纪念屏 variant (collection
	summary + career chips), zero offers; a single confirm control is the only exit. Packs revive when a
	content version injects new pools.
- Endless mode (SUPERSEDED 12-08, economy doc 6.3): the escalation is pulled into every run (-10
	points/battle once the target win lands, floor 20%) under the fixed battle count - there is no
	[继续] offer and no stop decision; the Exit rule above is unchanged.
- Bypass matrix: cfg off / batch / `overrideCombatSeed` / NullVisuals -> the mode never activates;
	the legacy popup->shop hard cut runs (the run's last battle behaves like any other battle end);
	S5 has already granted + auto-claimed EVERY pick at
	settlement, automated full-run tests keep progressing (never idle), and the economy
	invariant (each granted pick is consumed exactly once per concluded run) holds in BOTH paths -
	the UI path merely surfaces the same grants.

### S2 - 单场结算页 (Result page + explicit advance button; 2026-12-13)

- Result phase keeps its bookkeeping untouched (`PhaseManager` outcome resolution, stats commit,
	uploads all stay). Presentation form SETTLED 2026-12-13 (user ruling): the 12-13 full-page chart
	page (`ResultStatsPanel`: hero band + per-card charts + tabs) is KEPT; S2 adds the explicit
	advance control and the terminal wording. The 12-04 "popup" wording and the 12-05/06
	"text block" wording are both superseded by this page - there is no popup.
- `ResultAdvanceButton` (runtime uGUI, page-owned through `ResultStatsPanel.BuildAdvanceButton`):
	inside HeroBand bottom-left under the outcome glyph (继续 / terminal run-end 查看结算); it reuses
	`ResultPillButton` (the tab physics) and arms after `advanceButtonArmDelay` (0.25 s) so the click
	that ended the combat cannot dismiss the page. UI revision 2026-12-29: moved from the page
	bottom-centre under the chart card into the dark hero band's bottom-left corner so the pill
	fades/scales with `PageBody` and never crowds the chart; width/left/bottom use fresh layout keys
	(`advanceButtonHeroWidthFraction` = 0.155, `advanceButtonHeroLeftMargin` = 24,
	`advanceButtonHeroBottomMargin` = 18, reference pixels at 1080p) so GameScene's serialized legacy
	`advanceButtonWidthFraction` (0.2) is ignored. Layout knobs (fractions of page height) live on
	`ResultStatsPanelLayoutV2`.
- Advance gate: with the driver available a bare click NEVER advances - only the button or
	Space/autoSpace (`ShouldAdvanceFromResultViaButton`). The terminal button's press runs the normal
	advance today; E arms the settle mode behind the same callback.
- Contents: WIN/LOSE + Rounds + battle wins so far vs the run's win target (12-08: the fixed battle
	count removed hearts), the per-card stats panel (`ResultStatsPanel` unchanged), and an explicit
	[继续] button - advancing requires the button (ESC opens settings instead; no any-click advance).
	TERMINAL VARIANT (12-11 ruling; supersedes the 12-05 "last battle skips the popup"): the run's
	LAST battle renders the SAME shell - per-card stats stay, the button
	reads 查看结算 instead of [继续], and its press starts the ResultToShop travel that lands the
	settle mode (S1).
- Bypass (12-11 review): under the S1 predicate (`!PhaseTransitionDriver.Available`) the popup is
	NEVER built - the legacy `resultInfoDisplay` text + automatic advance stay, so automated full-run
	tests keep progressing (the S1 bypass-matrix promise); the [继续]/[查看结算] buttons and the
	terminal variant are UI-path only.
- SAVED ENEMY DECKS ARE OUT OF THIS PHASE (user ruling 2026-12-13): the popup carries NO save
	button, no enemy-deck pack is offered and there are no saved-deck slots. Economy doc 9 is deferred
	whole; when it returns it brings the save button (ghost matches only, `deck_id` not yet saved,
	server-validated) and the 图鉴 management view with it.

### S3 - 设置弹窗 (Settings modal)

- Canvas modal, `UsernameRegistrationPanel` precedent: own Canvas + full-screen dim blocker,
	runtime-built, sortingOrder 300, no scene/prefab wiring. One modal, two triggers:
	❚❚ button and ESC.
- ESC interception: `PhaseManager.Update` currently quits on ESC - replace with
	`SettingsModal.Toggle()` (quit moves behind the 退出游戏确认 item).
- Items (v1, per the user's Miro frame):
	- 音量: master volume slider. NOTE: no AudioSource/AudioMixer exists in the project today
		(verified 2026-12-04) - v1 stores `PlayerPrefs` ("settings.volume") for a future mixer;
		UI-only.
	- 全屏/窗口: `Screen.fullScreenMode` toggle, persisted to PlayerPrefs.
	- 图鉴: entry point to the collection view (own sub-step, §4 F; panel shows lane
		progress, unlocked-card grid, saved-enemy-deck list + delete, replay slot v2).
	- 弃局确认: confirm dialog "放弃本局?已打的对局保留,本局不计经验,不发卡包" -> closes the run journal
		as abandoned (journal recovery already marks unfinished runs abandoned server-side) +
		`ResetRun` -> back to shop top. ASSUMPTION to verify with the user: abandon returns to a
		FRESH run at the shop (no home page exists to return to).
		SUPERSEDED 2026-12-18, implemented (plans/plan-abandon-run-2026-12-18.md): 放弃本局 is a
		working action landing on the single-run settlement; XP/packs settle from completed battles;
		no fresh-shop reset at confirm.
	- 退出游戏确认: confirm dialog -> `Application.Quit()` (with editor-stop guard, mirroring the
		current ESC body).

### S4 - 商店 ✦几率 chips 按解锁池重算

- The chrome v2 rarity-odds chips currently read `ShopRarityWeightSO` over the FULL pool. Once
	the in-run shop binding lands (economy doc §11 hard rule: shop pool = `ShopPoolRef.deck` INTERSECT
	unlocked), the chips MUST recompute ✦/✦✦/✦✦✦ percentages from 解锁池∩全池, or the HUD lies.
- Recompute TWICE per settle visit (12-09 review): once at the landing `EnterShop` (stale
	numbers from the concluded run), and AGAIN at settle-mode exit right after `ResetRun` +
	shelf regeneration - the unlocks change INSIDE this visit (packs granted by the mode), so
	the exit recompute is the one that must see the new unlocked set.
- Location: new child component on the ShopManager GameObject (code placement guide);
	`ShopHudPage` prefab + `HudTextBinding` keys stay, only the source numbers change.
- Dependency: the unlocked-set query API (`PlayerMetaCache.IsUnlocked(cardTypeID)` or
	equivalent) from the meta/unlock workstream. Until it lands, this step is feature-flagged
	(chips keep full-pool numbers).

### S5 - 结算点 roll + 发放 (economy hook)

- Grants and rows are produced ONCE per concluded run at the settlement seam - the same place
	`RunRecorder.CloseRun` fires inside `PhaseManager` (all modes reach it; it is not driver-gated).
	The ShopSettleMode (S1) is a downstream presentation of the stored grants; the bypass path auto-claims
	every pick (`picksLeft` entries) + `TestManager.Log`. No double grant: both paths consume the same
	stored grants and their idempotent claim (`open_id`, economy doc §12).
- `MetaRollService` (new static/class, pure where possible):
	- RNG: `RngChannel.Meta` on `RngService` (new channel; reseeded per run END, not per combat -
		none of Deck/Target/Shop/Setup fits, economy doc §12). Rolls happen AFTER `CloseRun` increments
		the milestone counters, so the G1 directed unlock and the G2 gold go-live read the NEW games count.
	- XP + pick grant: economy doc 6.2 (graded XP, `need(n)`, no cap / no carry, abandoned = 0);
		persisted in `player_xp` (12). Run shape: 6.3.
	- Row grammar, pack rule, pack size, gold pack, meta roster: economy doc 4.6, 4, 3, 5, 8. **Those
		numbers live ONLY in the design of record** - `MetaRollService` must read them (the meta caps from
		the config asset, S6), never restate them here.
	- Global upgrade tiers: `player_meta` (6.2 / 8) - the XP pair and the directed pair; the win
		multiplier reads the purchase COUNT (12-11 review P1), never a calendar cut.
	- Persistence: unlocks cached locally (`player_unlocks` mirror), committed via the existing outbox;
		legacy full-unlock migration flag respected (economy doc §12).
- ResetRun contents unchanged; CALL SITE moves (12-09): inside `AdvanceFromResultToShop` it is
	SKIPPED when `IsRunEnded && settleModeEnabled && PhaseTransitionDriver.Available` (the travel must not reset - the settle mode still
	shows the CONCLUDED run's deck/upgrades), and the mode's exit fires it instead via
	`PhaseManager.ResetRunForNewRun()`, immediately before the shelf regeneration. Legacy/bypass
	paths keep firing it inline - exactly once per concluded run in every path (the bypass inputs
	MUST be part of the skip predicate, else a flagged bypass run-end resets zero times - 12-09
	review P1). It carries (unchanged list): `Rng.NewRun()` (Setup reseed; Meta is not
	touched), nine IntSO resets, deck->default, both status refs + hpMax, CM/ECM counters,
	~25 ValueTracker refs, StartingCardManager + CombatStartCardGiver re-arm,
	`OpponentDeckCache.OnRunStarted`, `RunRecorder.StartRun`, upload-gate reset. The settle mode
	shows the CONCLUDED run's state (0 hearts / 6 wins, new G), which is why reset must wait for
	the mode's exit.

### S6 - 局内 meta 池 (in-run meta roster, 2-card packs; 2026-12-13)

- No post-graduation pool (user ruling 2026-12-13): every upgrade is IN-RUN and competes with card
	packs for the same picks. Post-graduation picks have no meta target - accepted.
- Offer = the 升级 PACK: a FACE-DOWN stack of two upgrade cards with the SAME spread / flip / [确认]
	flow as any card pack (2026-12-13 uniform, supersedes the face-up / no-flip ruling). Both effects
	apply and it consumes ONE pick; when a single purchase of the roster remains the pack is one card.
	Supply: 10%/slot = 27.1% per
	K=3 row, 34.4% per K=4 row (K=4 from G8). The pool opens strictly after the run-10 settle (S5).
- Roster (14 slots = 7 packs) - every cap is TUNABLE DATA in a config asset, never hardcoded:
	- XP gain: `player_meta` tier; #1 is the FREE G10 fixed unlock grant (`fixed_g10_xp_gain`, REVISED 2026-12-21;
		the old extra 5th-slot offer is retired); #2 comes from the pool; the multiplier reads the purchase count.
	- Directed upgrade: `player_meta` tier read by the row's p.
	- Starting HP+: ADDITIVE INPUT into `UtilityShopBonus.ComputeHpMax` (the shop re-computes hpMax on
		every enter/buy/sell, so a one-shot write at run start is overwritten). Naming: the in-run card is
		`IncreaseHpMax`; the meta entry must not share its name (economy doc 8).
	- Starting funds+: applied AFTER `purseRef.ResetToDefault()` (the purse is a run-scoped IntSO and is
		NOT recomputed - a one-shot at run start is correct here, unlike HP).
	- Income+: `UtilityShopBonus.ComputePayday` input.
	- Offer-row refresh: re-roll the current row AND re-persist it (an `open_id` revision) - rows are
		rolled once at settlement (S5), so an unpersisted re-roll would replay differently.
	- Caps and per-tier amounts: economy doc 8; ship them as TUNABLE DATA in a config asset.
- Whole-roster cost (archived simulator core, re-run with per-trial seeds; medians at 55/65/75%):
	**42 / 29 / 22** runs vs **35 / 26 / 20** for the XP+directed pair alone (+7 / +3 / +2). Measured buys at 65%: HP 2.66 /
	funds 2.36 / income 1.59 / refresh 0.53 of caps - with SINGLE cards the same roster reads 0.88 /
	0.25 / 0.03, i.e. the tail would effectively never appear. The sim holds the row hit at 27.1%, so
	K=4 from G8 makes the real numbers slightly better.
- Row width K 3 -> 4 is a FIXED unlock at **G8** (user ruling 2026-12-13), NOT a purchase: it adds a
	choice, never a card (still one pack per pick), and raises the row's meta hit 27.1% -> 34.4%. The
	layout must support both widths (3 slots before G8, 4 after).
- Upgrade-slot cap mirrors the deck curve exactly (user ruling 2026-12-13): `upgradeCap` starts at
	**2**, +1 at G4 (->3) and G8 (->4); `upgradeCapGrowthPerStep` goes to **0**; `maxUpgradeSlots` rides
	the SAME ceiling ladder as `maxDeckSize` (G4/G6/G10/G20 -> 11/12/13/14). Today: cap 3, +1/session
	free, ceiling 12 - the same three deltas apply to both axes.
- Balance watch: HP+ / funds+ / income+ are PERMANENT power on top of the matching anchor (economy doc
	13, `target_winrate` 60-70%). They raise the win rate and the matching pulls it back, so treat them
	as comfort, not progression; the sim cannot see that feedback (fixed p), so the true cost is lower.
- Out of v1 (reasons): starting-card option - `StartingDeckPoolRef.deck` is EMPTY (economy doc
	16.7); battle replay theater - v2 (economy doc 10); saved enemy decks - user ruling
	2026-12-13, economy doc 9 deferred whole.

## 3. Presentation conventions (frozen)

- Pack mark = the star language of the card faces (ruling 2026-11-29, narrowed 2026-12-05):
	✦✦✦ on the GOLD PACK only - the mark IS the contains-a-Rare contract (economy doc 5). Plain
	directed packs carry their kind name without a rarity mark and pure-mixed packs are unmarked: the
	pack pool holds no Commons, so a low star count would promise nothing a plain pack does not already
	give. A tint band is a demo comparison toggle only, NOT the default; if adopted it needs new
	`ColorSO`s (`GameColorPalette` single source - no hardcoded hex).
- ✦ glyph only from `NotoSansSymbols2 SDF`; fullwidth punctuation forbidden in copy
	(halfwidth only); all user-visible strings Chinese.
- Pack (2026-12-05; button label 12-09) = a stack of card backs (shop duplicate-stack cascade,
	front card = base), count = pack size; under the stack ONE light world button whose label is the
	pack's identity - kind name (directed) / 随机 (pure-mixed) / ✦✦✦ (gold; the mark IS the contract,
	card-face language) - and hover swaps the label to 选择 (PhysButton hover-label-swap); the meta
	card's slot button reads 选择 statically; packs never contain Commons; standard light world buttons
	only (no red button on this page).
- Settle-mode combo geometry (12-09 port targets, demo v3): LV chip + XP bar row above the 卡包
	panel, same total width; chip = navy chip language (read-only flat), bar track = panel navy /
	fill = GreyWhite; panel = ShopSectionPanels translucent navy + header 卡包 n/m (current number
	white, /m dim). Exact px land in E from the interaction demo.
- Reveal (2026-12-05): spread cards start face-down; the flip is the engine squash flip; hover on a
	revealed card = standard lift + `CardTagTooltip` tips at the engine placement (right side, flip left
	on overflow).
- Meta pack (2026-12-13, UNIFORM) = the 升级 pack kind: a face-down card-back stack of 2 in an offer
	slot, the SAME spread / flip / [确认] flow as any card pack; its faces are upgrade cards; it
	consumes the pick and applies both effects; a lone remaining purchase shows as a 1-card pack; its
	slot button reads 升级 and swaps to 选择 on hover like every other pack (supersedes the static-选择
	and no-flip rulings of 12-05/12-09).
- XP bar (12-09): the LV chip + bar combo, shown in settle mode ONLY (assumption - flip if it should
	persist onto the normal shop page); bar = progress from the last granted threshold to the next,
	tooltip "距下一卡包还需 X XP"; with the single [确认] it is the whole content of a no-pack
	run-end.
- Milestone unlock tile (confirmed in passing 2026-12-06; every rung announces incl. G1): a face-down
	tile riding the run-end's FIRST PACK reveal when a ladder rung is crossed - not part of the stack,
	flipped like a card.
- Options button on the settle mode (12-09) = its normal top-right shop home (NO pin clause - the
	phase stays Shop); it receives the confirmed cards. The 12-05 combat-home ruling is retired with
	the +2H page.
- R0 light source, `.phys` state machine, hover-swap price button, denial-once-per-enter for
	disabled/refused, tooltips right-side flip - all existing UIUX_Guidelines rules apply
	unchanged; the settle mode introduces NO new interaction physics.
- Visual bug fixes in `Effects/`/`UXPrototype/`/`Managers/Animation*` need VISUAL-FIX blocks +
	RegressionChecklist rows (AGENTS rules).

## 4. Implementation Order (logic first; each step: implement -> EditMode green -> Play verify -> commit -> report)

Step 0 (DONE 2026-12-13): the interaction prototype `docs/demo/OuterLoopSettleDemo.html` carries the
settled interaction (the meta offer is a 2-card 升级 pack on the shared flip flow, K=4 from G8, the
14-slot roster). The two older prototypes are archived. Tune the INTERACTION there; port its values at E.

P0 - fixed-battle run-end criterion (prerequisite, small) - DONE 2026-12-13: `_isRunEnded` now fires
from `battlesThisRun >= BattlesForRun()` (tier ladder by `concludedRuns`, a new IntSO wired in the
scene); hearts still decrement for bookkeeping but no longer end a run; the win target grades the
report only (`RunRecorder.CloseRun` result = target met, else defeat); `IsRunEnded` exposed for S1.
Evidence: `RunShapeTests` (5) + `PhaseManagerOutcomeTests` (5) green; full EditMode 990 = 989/0/1
(the skip is the pre-existing RecorderAnimationPlayer ignore).

A - S5 economy core (pure, headless-testable) - DONE 2026-12-13:
- `RngChannel.Meta` (+ `Rng.InitMeta(games)` reseeded per run END, dropped on `NewRun`).
- `MetaRollService` (pure: XP/`need(n)`/grants, row grammar, pack rule, gold pack, 14-slot roster) and
	`MetaConfigSO` (every knob + roster caps; asset `Assets/SORefs/OuterLoop/MetaConfig.asset`).
- `MetaProgress` + `MetaProgressStore` (in-memory; persistence is step C).
- Run-end seam `PhaseManager.SettleOuterLoopRunEnd()` after `CloseRun`: XP -> thresholds -> picks ->
	AUTO-CLAIM (the bypass policy; S1 will present the same grants). The pool comes from
	`ShopManager.shopPoolRef` via `MetaPoolProvider` (cached).
- Evidence: `MetaRollServiceTests` (13) + `MetaRosterTests` (7) + `MetaSettleServiceTests` (6) green,
	including three consecutive run-ends consuming every granted pick exactly once; full EditMode
	1028 = 1027 passed / 0 failed / 1 skipped (pre-existing ignore).
- Known until C: the store is process-local and `ConcludedRunsRef` does not persist, so a fresh client
	restarts at G0 / 0 XP.

B - unlock set + shop filter (design hard rule, economy doc 11) - DONE 2026-12-13:
- `PlayerMetaCache.IsUnlocked/FilterPool`: default-open = every Common (spec 3), everything else needs
	the pull-pool owned set (the mirror of `player_unlocks`; server sync is C).
- `ShopManager.EffectiveShopPool()` = ShopPoolRef filtered by the unlocked set; the `GenerateBoard`
	call site now passes it (ShopBoardPipeline untouched).
- S4 chips: `ShopRarityOdds.Compute` = sum(rarityWeight x cards of that rarity) over the effective
	pool; `GetRarityOddsPercents` uses it, so the displayed ✦/✦✦/✦✦✦ react to the unlocked pool.
	Recomputed at each read (EnterShop today; the settle-mode exit adds its own refresh in S1).
- `useUnlockedPool` ships **OFF** on purpose: turning the filter on before the settle loop and the
	server state exist would leave the shop selling only the 32 default Commons. FLIP IT AT E.
- Evidence: `ShopUnlockFilterTests` (3) + `ShopChipsRecomputeTests` (5) green, existing shop suites
	unchanged, full EditMode 1038 = 1037 passed / 0 failed / 1 skipped.

C - server state - DONE 2026-12-13:
- Tables `player_unlocks` / `player_meta` / `player_xp` / `pack_opens` in the schema block.
- `GET /api/meta/state` (xp, picksGranted, legacyMigrated, meta tiers, unlocked ids) and
	`POST /api/meta/commit` (one run-end; `openId` idempotent, monotonic max-merge on xp / picks /
	tiers, `INSERT OR IGNORE` unlocks, unknown catalog ids returned as `ignored` instead of a 400 so the
	outbox never drops a batch).
- Legacy full unlock (economy doc 12): an account with >=1 uploaded run or deck gets its catalog
	version unlocked once, source `legacy`; brand-new accounts stay empty.
- Evidence: `tests/meta.test.js` (8) + the existing 38 server tests = 46/46 green.
- Client side of the seam is NOT wired yet: the outbox sender + the local mirror land with the
	settle mode (E). The server accepts the payload today.

D - S2 result page advance button - DONE 2026-12-13 (form re-ruled: KEEP the full-page chart, add the
button; no popup):
- `ResultAdvanceButton` runtime pill (reuses `ResultPillButton`) built by
	`ResultStatsPanel.BuildAdvanceButton` inside HeroBand bottom-left (2026-12-29 revision; was page
	root bottom-centre): 继续 / terminal 查看结算, arms after 0.25 s. Layout knobs on
	`ResultStatsPanelLayoutV2`. `PhaseManager.RebuildStatsPanel` also rebuilds the button after
	`ShowStatsPanel()` so Inspector live-tuning no longer drops it.
- `PhaseManager`: builds the button only when `PhaseTransitionDriver.Available`; the normal gate is
	Space/autoSpace/button (`ShouldAdvanceFromResultViaButton`) - a bare click never advances. Bypass
	builds no button and keeps the legacy gate verbatim.
- The terminal press runs the normal advance today; E arms the settle mode behind the same callback.
- Evidence: `ResultAdvanceButtonTests` (6) + the existing Result chart suites unchanged; full EditMode
	1063 = 1062 passed / 0 failed / 1 skipped.

E - S1 settle mode (the main UI) - IN PROGRESS, sliced:
- E1 DONE 2026-12-13 (settlement session, logic only): `MetaSettleSession` + `MetaSettleService.ClaimPick`
	(rows roll once at the run end, cards materialize at claim time), `MetaProgressStore.PendingSettlement`,
	`settleModeEnabled` on `PhaseTransitionConfigSO`, and the PhaseManager defer predicate - when
	`settleModeEnabled && PhaseTransitionDriver.Available` the run-end stores the session instead of
	auto-claiming; every bypass path keeps the inline auto-claim (predicate equality, 12-09 review P1).
	(SUPERSEDED 2026-12-21: the run-10 5th-slot fixed XP offer is retired; G10 XP-gain #1 is the free fixed
	unlock card `fixed_g10_xp_gain`.) Evidence: `MetaSettleSessionTests` (7); full EditMode 1070 = 1069/0/1.
- E2a DONE 2026-12-13 (the settle loop is playable, plain visuals): `ShopSettleMode` component
	(runtime uGUI overlay): `TryActivate` on the run-end landing, shelf suppression
	(`GenerateShopItems` early-returns while active), the pick queue over the stored session (one offer
	button per row slot, kind-labelled), claim -> reveal text -> [确认] -> next pick, and exit ->
	`ResetRunForNewRun()` + `RebuildShelfAfterSettle()` in the SAME visit. `PhaseManager`:
	`ShouldDeferResetToSettleMode` (equal to the activation predicate) + public `ResetRunForNewRun()`;
	`AdvanceFromResultToShop` skips the inline reset when deferring. Evidence: `ShopSettleModeTests`
	(3, incl. the predicate-equality sweep); full EditMode 1073 = 1072/0/1.
- E2b DONE 2026-12-13 (the visual layer; seams untouched):
	- `ShopSettleMode` is now a world-space stage (`ShopSettleFlipCard` handles one flip): a dim
		covering the page below the chrome band, a 卡包 panel with header + HP-pill counter, the LV chip
		+ XP bar row, and the pack row. Packs are `PhysButton`s over sliced card backs (depth = pack size,
		or the 升级 pack's roster cards), label = kind name / 随机 / ✦✦✦ / 升级, hover swaps it to 选择.
	- Press = claim (seams unchanged): the claimed cards fly out of the pack, spread face-down at 1.05x,
		click each to flip on the shared `CardPhysObjScript` squash flip (roster tiers flip as runtime
		tiles), [确认] is gated on all-flipped and flies the spread to the ❚❚ corner -> next pick.
	- No-pack state (0 granted picks: 本局无卡包 + XP + 距下一卡包) and the graduation memorial
		(所有卡池耗尽 + roster tiers) both end with [确认] -> Exit.
	- 离开商店 is disabled for the whole mode (resolved through the authored `HudActionBinding`, so a
		prefab rename cannot break it). Deviation from the S1 note: `ShopInputGate` is blocked only for
		the 0.45 s pack->spread flight, because `PhysButton` itself consults the gate - blocking the whole
		reveal would also swallow the [确认]. The exit denial covers the mode instead.
	- Three E2a holes found while wiring the visuals: (1) a ZERO-grant run end stored no session, so
		`ShouldDeferReset` skipped `ResetRun` and nothing ever ran it - `ApplyRunEnd(!autoClaim)` now
		always hands a session over; (2) `GenerateShopItems` early-returned before clearing the board
		list, so the scene's `onEnterShopPhase` spawn re-created the PREVIOUS shelf under the stage -
		the list is cleared first; (3) the exit path spawned no shelf and no deck band -
		`RebuildShelfAfterSettle` now recomputes the utility bonus, regenerates the board and respawns
		both the deck band and the shelf.
	- Evidence: `ShopSettleModeTests` 8 (labels / pack depth / counter+LV / XP bar / panel width) +
		`MetaSettleSessionTests` 8 (zero-grant session); targeted 36/36; full EditMode
		**1079 = 1078 passed / 0 failed / 1 skipped**. Play walk still pending (flag stays OFF).
- E3 DONE (reconciled 2026-12-26; historical log said TODO): terminal Result run-end routes into the settle mode (`PhaseManager.ShouldDeferResetToSettleMode`), and settle shelf / S4 chip refresh runs via `ShopManager.RebuildShelfAfterSettle` and `ShopChrome.Refresh` (exit refresh covered by `SettleExitShopRefreshTests`).
- E4 DONE 2026-12-13 (the four dead roster tiers are wired):
	- Amounts are now config data: `MetaConfigSO.hpPerTier` (2) / `fundsPerTier` (2) / `incomePerTier` (1)
		/ `xpPerTierBonus` (0.5, read by `MetaRollService.RunXp`; the 升级 face copy reads all four).
	- `MetaBonuses` (new, pure + a cached `MetaConfigSO` accessor): Hp/Funds/Income bonus = tier x amount.
	- 生命上限: `UtilityShopBonus.ComputeHpMax(..., metaHpBonus)` - an INPUT recomputed on every shop
		entry / buy / sell via `ShopManager.ApplyHpMaxFromDeck`, so nothing can overwrite it.
	- 收入增加: `UtilityShopBonus.ComputePayday(..., metaIncomeBonus)` from `ShopManager.GetCurrentPayday`.
	- 起始资金: `PhaseManager.ApplyRunStartFundsBonus()` - once after each `ResetRun`'s purse reset,
		once at scene start (`OnEnable`, the only run start that bypasses ResetRun), and once more when a
		late server merge reveals new tiers (E5 made it a delta). The purse is never recomputed, so no
		double-apply path exists.
	- 卡包刷新: `MetaSettleSession` gained `Games` / `BaseOpenId` / `RowRevision`; claiming a meta pack
		containing `refresh` re-rolls the row NOW facing the player and revises the commit id to
		`<base>-rN` (rows rolled once at settlement must never replay a discarded row). On the last pick
		the tier is consumed without a revision. OPEN: this reads 重掷当前行 as "the row you are about
		to pick from"; confirm with the user.
	- Evidence: `MetaBonusTests` (5: config-driven amounts, hp recompute idempotence, payday, funds,
		xp multiplier) + `MetaSettleSessionTests` +2 (refresh re-roll / last-pick no-op); targeted 65/65;
		full EditMode **1086 = 1085 passed / 0 failed / 1 skipped**.
- E5 DONE 2026-12-13 (the client half of C; no server change was needed - the endpoints exist since C):
	- `MetaProgressStore` now owns the LOCAL MIRROR: `meta_progress.json` under persistentDataPath,
		loaded once on first access (offline keeps its unlocks per economy doc 12) and written on every
		settlement / merge. EditMode never touches the real file without `OverrideFilePathForTests`.
	- `MetaStateClient.FetchAndMerge` at scene start (`GET /api/meta/state?playerId&gameVersion`):
		monotonic merge - xp / picks / tiers take the MAX, unlocks union - so a stale or lost response can
		never roll the player back. The merge also tops up the run-start funds bonus (the bonus is now a
		DELTA tracked by `_fundsBonusApplied`).
	- `CommitSettlement` posts the FULL cumulative snapshot through the existing outbox
		(`NetUploadKind.MetaCommit` + `ServerConfig.uploadMetaCommits`), idempotent by `openId` (which the
		refresh tier revises). The deferred path commits ONCE, at the settle mode's exit: committing at the
		run end too would burn the openId on a partial snapshot and make the real commit a duplicate.
		The bypass path commits at the run end with `auto-<games>-<picks>`.
	- `MetaStateJson`: a hand-rolled reader/writer, because JsonUtility cannot map the `meta` OBJECT
		either way; builds and parses round-trip (escaping included).
	- Evidence: `MetaStateClientTests` (10: server-shape parse, top-level-only keys, malformed bodies,
		payload round-trip + escaping, monotonic merge both directions, mirror round-trip / missing file,
		commit endpoint); targeted 40/40; full EditMode **1096 = 1095 passed / 0 failed / 1 skipped**.
	- Known small window: on the very first launch the startup fetch can run before username
		registration lands, so run 1 uses the empty local mirror; the next scene start reconciles.
- E6 DONE 2026-12-13 (go-live flips + Play walk, `unity-playmode-verify`):
	- Switches ON: `PhaseTransitionConfig.asset settleModeEnabled = 1`; `GameScene` ShopManager
		`useUnlockedPool = 1`; `ServerConfig.asset enabled = 1` + `environment = Local` (the local dev
		server on :3000, seeded with the `test_papaya` account + an uploaded 114-card catalog).
	- Probe evidence (GameScene, real shop phase; the run-end landing was INJECTED - see below):
		SE-1a T1 the scene's own shop entry served 3 cards, all Commons, with `owned = 0` (the unlock
		filter is live and a brand-new account sees only the 32 Commons);
		SE-1b T2 `EnterShop` with a stored session: mode active, board list cleared, pack row = K,
		counter `1/3`, NO stale shelf phys cards, 离开商店 disabled;
		SE-2/3 T2 (pack button's production delegate + per-item OnMouseDown): 3 picks claimed, every
		pick's spread items == `_spreadTotal`, confirm dark before the flips / lit after;
		SE-3b/c T2 exit: mode off, shelf data + phys shelf regenerated, leave re-enabled,
		purse == `valueOg + FundsBonus`, `hpMax` == the full `ComputeHpMax` recompute;
		SE-4 mirror written (`meta_progress.json`, 10 -> 16 owned).
	- Commits verified server-side (local API): `player_xp` xp 34 / picks 10, `player_unlocks` 16
		(source `pack`, catalog-validated), `pack_opens` `end-0-7` / `end-0-9` / `end-0-10` (idempotency
		keys), `player_meta` hp 2 / funds 1 from a 升级 pack (injected row at G0, since the real pool
		opens after run 10).
	- Two live bugs found and fixed by the probe (rows 180/181 in `docs/RegressionChecklist.md`):
		the spread looked card prefabs up in `ShopUXManager.shopItems` (the EMPTY current board) instead
		of `ShopPoolRef` so nothing spawned; a click on a 升级 tile during its spawn tween was dropped so
		the confirm could never light (now queued).
	- NOT covered: the real run-end landing (T1 needs 4 battles; the settlement was injected and the
		entry driven through `EnterShop`), K=4 rows / refresh / no-pack / graduation / offline fallback.
	- Editor gotcha: `ServerConfig.Active` caches its instance; after editing the asset in the same
		editor session the stale instance kept `enabled = false` (the asset on disk was already 1), so
		the probe forced it at runtime. A fresh editor start reads the edited asset.
- E6 hotfix 2026-12-14 (user report: the pack screen opened after the FIRST battle):
	`SettleOuterLoopRunEnd()` had been placed AFTER the `if (_isRunEnded)` block ever since step A, so
	it ran on every combat end - RunXp reads run-cumulative wins/losses, so XP was re-banked per battle
	and, once `settleModeEnabled` went ON, a stored session existed after battle 1 (the stage opened on
	the result->shop landing, with a 0-pick row on a one-loss battle). Moved inside the run-end block
	and the method now guards `if (!_isRunEnded) return;` itself. Full suite 1096 = 1095 / 0 / 1.
- Exit for the whole step: `ShopSettleModeTests` green + a Play walk.

F - S3 settings modal + 图鉴: ESC interception, ❚❚ wiring, 音量 / 全屏 / 退出游戏确认 / 弃局确认,
then the collection view (lane progress / unlocked grid; replay = v2; saved decks deferred). Exit:
`SettingsModalTests` green; the 图鉴 needs its own UI pass first (open item 3).

## 5. EditMode Test Plan

- Which step owns which suite: P0 `RunShapeTests` · A `MetaRollServiceTests` + `MetaRosterTests` ·
	B `ShopUnlockFilterTests` + `ShopChipsRecomputeTests` · D `ResultAdvanceButtonTests` ·
	E `ShopSettleModeTests` · F `SettingsModalTests`. The bypass matrix runs with A and again with E.
- `RunShapeTests` (P0): a run ends after 4 / 7 / 10 battles at G1-3 / G4-7 / G8+; the target win
	count drives grading only; hearts no longer end a run; abandoned runs still close.
- `ShopUnlockFilterTests` (B): the board pool is `ShopPoolRef ∩ unlocked`; a locked card never
	appears; `CardCatalogUploader` still describes the full pool; DeckSaver/RunRecorder keep the
	full-pool seen-% semantics.

- `MetaRollServiceTests`: seeded determinism (same seed -> same row); no-repeat across the picks of
	one run-end; in-pack dedupe; directed gate (p = 0.75 from G1, +0.125 per global upgrade, cap 1.0);
	kind roll only among kinds with unowned cards, never an exhausted kind, no duplicate kind per row;
	no directed offer -> pure-mixed row (never empty); gold gate (q = 0 before G2, only while unowned
	Rares exist, at most one gold pack per row, its directed slot is a Rare drawn from ALL unowned
	Rares, never offered after the last Rare); pack size by pick index (2 for picks 1-5, then 3); run
	shape (fixed battle ladder 4/7/10 / targets 2/4/6 riding G4/G8; escalation -10/battle floor 20%);
	graded XP boundaries (overflow >= target+2 x2 / on-target x1 / below x0.5; the upgrade multiplies
	win XP only); XP pure functions (thresholds at slope 0.5, picks per run-end = every crossed
	threshold, no cap, no carry, abandoned run = 0); XP-upgrade supply (12-11 mixed; SUPERSEDED
	2026-12-21: the run-10 fixed 5th-slot offer is retired - #1 is the FREE G10 fixed unlock card
	`fixed_g10_xp_gain`, no pick spent; #2 comes from the pool from run 11, XP priority over the
	directed upgrade; every row keeps K slots); no Common in any pack; bypass auto-claim
	idempotency (each granted pick consumed once per run, no double claim).
- `ShopSettleModeTests` (12-09): mode activation gating (activates only on the run-ended landing with
	the flag on; non-terminal shop visits and bypass paths unaffected); shelf suppressed during the
	mode - only 卡组 + 商店升级 panels + the combo present; counter 卡包 n/m (n = current pick
	1-based); button label sources (directed kind name / 随机 / ✦✦✦ / 升级 - all with the hover
	swap itself is presentation, not unit-tested); the meta pack shares the card-pack reveal state
	machine (2 face-down upgrade cards, flip each, [确认] only when all are flipped; a lone remainder =
	1-card pack) - tests assert the SHARED path, not a meta branch; LV = completed picks + XP bar math
	((careerXP - cumT(last granted)) / need(next), static during the walk); pick queue (several picks -
	~2-3 on the first run - walk row -> reveal -> confirm in order, exit after the last); `ResetRun`
	fires EXACTLY once - at mode END on the UI path, INLINE AT THE LANDING on every bypass path
	(flag on + batch/overrideSeed/NullVisuals; a zero-time reset is the forbidden state, 12-09
	review P1) - then the shelf regenerates and the S4
	chips recompute sees the new unlocked set; 离开商店 denial for the whole mode; no-pack run-end
	(combo without panel + single [确认], no empty row); meta pack shares the card-pack flip state
	(two upgrade faces, consumes the pick); reveal state machine (cards start face-down, flip count,
	[确认] enabled only when all are flipped); confirmed-card flight targets the options button's live
	pinned top-right position; graduation screen switch; reveal-overlay `ShopInputGate`
	Block/Unblock pairing (NOT `CombatManager.BlockInput` - shop buttons never consult it).
- `SettingsModalTests`: ESC toggle; abandon closes the journal + resets to shop; quit confirm;
	volume/fullscreen persist to PlayerPrefs.
- `ResultAdvanceButtonTests` (D): labels 继续 / 查看结算; the arm delay swallows an early press;
	the press fires the advance callback; Clear removes the pill with the page; placement is
	bottom-centre. The terminal press routing into the settle path is asserted with E.
- `ShopChipsRecomputeTests`: percentages computed from 解锁池∩全池 on a fixed fixture.
- `MetaRosterTests` (2026-12-13): roster caps (14 slots, 2 cards per pack, a lone remainder degrades
	to 1); pool opens after run 10 and there is no post-graduation phase; HP+ / funds+ / income+
	additive math survives a shop recompute; row refresh re-rolls and re-persists idempotently per
	`open_id` revision; K=4 from G8 (row hit 27.1% before, 34.4% after); upgrade-cap curve (2 -> 3 -> 4,
	zero free growth, ceiling ladder 11/12/13/14).
- Bypass matrix: batch / `overrideCombatSeed` / NullVisuals -> no page build, auto-grant logged
	once, legacy hard cut intact.

## 6. Open Items

Live:
1. ~~弃局确认 semantics: abandon -> fresh run at shop top (assumption, S3)~~ RESOLVED 2026-12-18
	 (plans/plan-abandon-run-2026-12-18.md, implemented): abandon settles to the single-run
	 settlement screen, not a fresh shop.
2. Audio: no mixer exists; volume is a PlayerPrefs stub until an audio system lands.
3. 图鉴 content scope: the 113-card grid needs a UI pass before F.
4. Portrait layout deferred to the unified portrait pass.
5. LV + XP chip visibility: settle mode ONLY (assumption); flip if it should persist onto the shop.
6. Miro page-flow frame still shows the retired +2H page - the S1 text here is the source until synced.
7. Graduation baseline OPEN (economy doc 15.1): the grant-slot count (33, not the stale 31) is
	 unresolved; 32 / 24 / 19 is NOT a fixed target. Does not block A/B - the curve and caps are data.
8. Run-shape values (4 / 7 / 10 battles, targets 2 / 4 / 6) are P0's inputs - confirm with the user
	 when P0 starts.
9. Unlock-set API shape (`PlayerMetaCache.IsUnlocked` or equivalent) - decide before B.
10. Demo-first: the interaction demo is back (step 0). If a value changes after E, re-tune in the demo
		first, then port; the two older prototypes stay archived.
11. Post-target opponent escalation: SHELVED with matching (economy doc 6.3 / 13).

Settled (recorded for context, no action):
- Gold pack: G2, q = 0.13, slot button ✦✦✦.
- Meta roster: IN-RUN only, 14 slots / 7 packs, 2-card packs (lone remainder = 1 card), caps as
	tunable data; K 3->4 is a fixed G8 unlock; upgrade slots mirror the deck curve.
- XP curve: loss 0.25, slope 0.5, graded XP, no per-run cap / no carry; the XP upgrade is two
	purchases (mixed supply).
- Out of this phase: saved enemy decks; replay (v2); starting-card option (blocked on content).


## Appendix A - Plan revision history (2026-11-27 .. 2026-12-13)

Kept verbatim for traceability. Where a line contradicts the body above, the BODY wins:

> Status: design finalized 2026-11-27 -> 12-05, implementation NOT started. Step-gated: each
> step reports and waits for confirmation before the next (roadmap-step-gate-protocol).
> Revision 2026-12-05 (user rulings; docs updated first, nothing implemented; the second pass
> supersedes the first): the settle page walks the XP-earned picks of a run-end through stacked-card
> packs -> spread-and-flip reveal -> [确认], with the options button at its combat home; a meta card is
> one face-up card (SUPERSEDED 2026-12-13: the meta offer is the face-down 升级 pack); all Commons are
> default-open; the G20 double pick is gone (economy doc 4, 6, appendix B, 17).
> S1, S5, 3, 4, 5 and 6 below carry it.
> Revision 2026-12-06 (sync to the economy doc's 12-05/06 review pass; docs only, nothing implemented):
> directed packs go live at G1 at p = 0.75 (no pure-mixed-only lead-in); the GOLD PACK is a standalone
> kind - per-offer rate q, live from G2 (proposed), its directed slot one guaranteed Rare - and the
> g x p_gold tier roll is retired; only the gold pack carries a rarity mark (✦✦✦); a run-end grants
> one pick per crossed XP threshold - no per-run cap, no carry. Changed in place: S1, S5, 3, 4, 5, 6.
> Revision 2026-12-08 (sync to the economy doc's rhythm pass, commit 510ee12d; PackOfferDemo synced the
> same day): the run shape is a FIXED battle count (4/7/10 battles, win targets 2/4/6 - no hearts, no
> early stop; escalation -10 points/battle after the target, floor 20%), XP is GRADED by performance
> (overflow x2 / on-target x1 / below x0.5), the curve settles at slope 0.5, and the XP upgrade is TWO
> milestone purchases (G10/G16, +50% each, each costs one pick); endless is superseded by 6.3. Changed
> in place: 1, S1, S2, S5, 5 and 6.
> Revision 2026-12-09 (pack-offer combo + settle-in-shop rework; demo + docs only, nothing
> implemented): the pack offer moves ONTO the shop page as a settle MODE. After the run's final
> battle the normal 1-page push-down returns to the shop, which lands in settle mode: shelf panel
> hidden, 卡组 + 商店升级 panels shown, and on the right the packoffer combo = LV chip + XP bar over
> the 卡包 panel (K=3 slots; per-pack button shows the pack's tag name - 随机 mixed, ✦✦✦ gold - and
> swaps to 选择 on hover; the meta card's button reads 选择 statically). The +2H settle page, its
> driver legs and the HudViewportPin settle-dwell clause are RETIRED. User rulings 12-08/09: the
> panel counter reads current pick 1-based / granted total; LV = completed picks (claimed packs +
> purchases, cap 31), XP bar = progress from the last granted threshold toward the next; after the
> last [确认] ResetRun fires and the shelf reappears - the SAME shop visit continues as the normal
> shop. Changed in place: 1, S1, S5, 3, 4, 5 and 6.
> Revision 2026-12-11 (13 findings from the deepseek-flash plan audit applied + two rulings;
> demo + docs only): bypass folded into the reset-skip predicate (P1: a flagged bypass run-end
> must keep the inline reset); terminal popup VARIANT ([查看结算] button - per-card stats and the
> 存敌卡组 button keep their home on the run's last battle, P2; SUPERSEDED 2026-12-13 - saved
> enemy decks are out of this phase); reveal input gate corrected to
> `ShopInputGate` (P2); `ResetRun` public entry named `PhaseManager.ResetRunForNewRun()` (P2);
> S4 double recompute per settle visit (P2); fixed-battle-count criterion flagged as an
> economy-workstream dependency (P2); hover swap corrected to REUSE `PhysButton.label`/`hoverText`
> (P3); graduation bar clause fixed (P3); ResultPopupTests bypass qualifier (P3); demo residue
> fixed (exit note, ❚❚ top-right home, LV copy). RULING 12-11: the XP-gain purchase supply is
> MIXED - #1 one fixed G10 offer as a 4th slot (K+1), every unbought purchase continues from the
> meta pool with XP priority over the directed upgrade (supersedes the 12-08 two-milestone ruling;
> the 12-11 EconomyDemo recalibration follows). Changed in place: 1, S1, S2, S4, S5, 4, 5 and 6.
> Economy design of record: `docs/OuterLoop_Design_Of_Record.md` (single source; pack rule §4,
> gold pack §5, progression §6, deck curve §7, shop binding §11, state/RNG §12, pack pools §14).
> Page-flow source of truth: Miro board `uXjVP0BKuQ4=` user frame 「UI版面流程」; detailed map =
> my frame 「页面转场图 v2 (上下推模型)」 (widget 3458764691986188376; STALE since the 12-09
> rework - still shows the +2H model, see open item 13).
> Tuning surface: `docs/demo/OuterLoopSettleDemo.html` (interaction prototype, 2026-12-13 - meta as the
> 升级 pack, K=4 from G8, 14-slot roster; its numbers are deliberately rough). The two OLD prototypes
> are archived in `docs/archive/demo/` (retired grammar). Numbers live ONLY in
> `docs/OuterLoop_Design_Of_Record.md`; the one-page map is `docs/demo/OuterLoopUnlockMap.html`.
> Superseded and dropped: the 2026-11-30 main-page (world page Y-1) and pack->shop loop-seam
> (cover + teleport) proposals.
> Revision 2026-12-13 (meta roster SETTLED; docs only, nothing implemented): the roster is IN-RUN
> ONLY and a meta OFFER is the 升级 pack (two upgrade cards, standard flip flow) - XP gain x2,
> directed upgrade x2, starting
> HP+ x3 (+2), starting funds+ x3 (+2), income+ x3 (+1 payday), offer-row refresh x1 = 14 slots /
> 7 packs, every cap shipped as TUNABLE DATA. A post-graduation sink was proposed the same day and
> DELETED by user ruling; ceiling rungs 13/14 stay on the fixed ladder (G10/G20) and row width
> K 3->4 is a fixed unlock at G8. Upgrade slots mirror the deck curve exactly (2 -> 3 -> 4, ceiling
> 10 -> 14, free per-session growth zeroed). Whole-roster cost: +7 / +3 / +2 runs at 55 / 65 / 75%.
> Out of v1: starting-card option (empty starter pool), battle replay (v2 by step 5), SAVED ENEMY
> DECKS (user ruling 2026-12-13 - save button, enemy-deck pack and saved-deck slots all leave).
> Changed in place: 1, 2, 3, 4, 5 and 6.
>
> Revision 2026-12-21 (fixed unlock cards; implemented - plan-meta-fixed-unlock-cards-2026-12-21):
> the run-10 fixed XP-gain offer (an extra 5th offer slot, K=4 + fixed, costing a pick) is RETIRED.
> G10's XP-gain #1 is now a FREE fixed grant delivered as the 11th card of the 13-card fixed
> unlock catalog (`fixed_g10_xp_gain`); the 13 fixed unlock tiles ride the run-end's first pack
> reveal to the right of the spread (or a no-pack unlock scene) and flipping one records it as
> obtained. Every offer row keeps its K slots (3 / 4 from G8); the meta pool opens after the
> run-10 settle as before. Changed in place: settle-page 卡包 panel + picks, offer-row EXCEPTION,
> S5 meta roster (XP gain), the E1/S5 completion evidence lines marked SUPERSEDED. The current
> supply rules live in `docs/OuterLoop_Design_Of_Record.md` §6 / §8.
