# Plan: Outer Loop UI/UX v2 - Push-Up / Push-Down Page Flow (2026-12-04)

> Status: design finalized 2026-11-27 -> 12-05, implementation NOT started. Step-gated: each
> step reports and waits for confirmation before the next (roadmap-step-gate-protocol).
> Revision 2026-12-05 (user rulings; docs updated first, nothing implemented; the second pass
> supersedes the first): the settle page walks the XP-earned picks of a run-end through stacked-card
> packs -> spread-and-flip reveal -> [确认], with the options button at its combat home; a meta card is
> one face-up card; all Commons are default-open; the G20 double pick is gone (economy doc 4, 6, 15.2, 17).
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
> the 卡包 panel (K=3 slots; per-pack button shows the pack's tag name - 随机 mixed, 金包 gold - and
> swaps to 选择 on hover; the meta card's button reads 选择 statically). The +2H settle page, its
> driver legs and the HudViewportPin settle-dwell clause are RETIRED. User rulings 12-08/09: the
> panel counter reads current pick 1-based / granted total; LV = completed picks (claimed packs +
> purchases, cap 31), XP bar = progress from the last granted threshold toward the next; after the
> last [确认] ResetRun fires and the shelf reappears - the SAME shop visit continues as the normal
> shop. Changed in place: 1, S1, S5, 3, 4, 5 and 6.
> Revision 2026-12-11 (13 findings from the deepseek-flash plan audit applied + two rulings;
> demo + docs only): bypass folded into the reset-skip predicate (P1: a flagged bypass run-end
> must keep the inline reset); terminal popup VARIANT ([查看结算] button - per-card stats and the
> 存敌卡组 button keep their home on the run's last battle, P2); reveal input gate corrected to
> `ShopInputGate` (P2); `ResetRun` public entry named `PhaseManager.ResetRunForNewRun()` (P2);
> S4 double recompute per settle visit (P2); fixed-battle-count criterion flagged as an
> economy-workstream dependency (P2); hover swap corrected to REUSE `PhysButton.label`/`hoverText`
> (P3); graduation bar clause fixed (P3); ResultPopupTests bypass qualifier (P3); demo residue
> fixed (exit note, ❚❚ top-right home, LV copy). RULING 12-11: the XP-gain purchase supply is
> MIXED - #1 one fixed G10 offer as a 4th slot (K+1), every unbought purchase continues from the
> meta pool with XP priority over the directed upgrade (supersedes the 12-08 two-milestone ruling;
> the 12-11 EconomyDemo recalibration follows). Changed in place: 1, S1, S2, S4, S5, 4, 5 and 6.
> Economy design of record: `docs/OuterLoop_MetaProgression_Design_2026-11-28.md` (pack rule §4,
> gold pack §5, progression §6, deck curve §7, shop binding §11, state/RNG §12, pack pools §14).
> Page-flow source of truth: Miro board `uXjVP0BKuQ4=` user frame 「UI版面流程」; detailed map =
> my frame 「页面转场图 v2 (上下推模型)」 (widget 3458764691986188376; STALE since the 12-09
> rework - still shows the +2H model, see open item 13).
> Tuning surface: `docs/demo/PackOfferDemo.html` (tune there, port numbers per the UIUX_Guidelines
> demo-first doctrine). **REBUILT 2026-12-06 to the S1 spec below (§4 step 0 done; user walkthrough
> pending); UPDATED 2026-12-09 to demo v3 = the settle-mode combo**: XP-earned pick queue, stacked-card packs (10 directed kinds from G1, gold standalone
> kind, ✦✦✦ on gold only), face-up meta card, spread-and-flip reveal, no [开始下一局]; the 12-04
> wireframe (standing pack / lane picker / tray / tier strips) is gone. Card data embedded from
> `tools/outputs/unity_cards_40_current.json` (81 non-Common); regen script
> `tools/outputs/_packdemo_gen.py`. Economy calibration lives in
> `docs/demo/OuterLoopEconomyDemo.html` (embedded simulator, economy doc 16.17).
> Superseded and dropped: the 2026-11-30 main-page (world page Y-1) and pack->shop loop-seam
> (cover + teleport) proposals.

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
| 战斗(终局) -> 商店(结算模式) | terminal popup [查看结算] pressed, after the FIXED battle count played out (economy doc 6.3: 4/7/10 battles) | push down 1 page on the EXISTING ResultToShop leg; the landing shop enters settle mode instead of generating the shelf |
| 战斗(非终局) -> 商店 | 单场结算弹窗 [继续] | push down 1 page (existing ResultToShop direction) |
| 商店(结算模式) -> 商店(正常) | [确认] of the LAST pick (every card flipped), or the single [确认] of a no-pack run-end | NO camera move: `ResetRun` fires, the shelf is generated from the new unlocked set (S4 chips recompute) and the SAME visit continues as the normal shop; 离开商店 is dimmed + denial-once-per-enter until this point |

- Entries (no main page): new account -> 教程战斗 -> 商店 (`TutorialManager.IsTutorialActive`,
  unchanged); old account -> 商店 directly (boot lands on shop, unchanged).
- Per-combat settlement = popup over the combat page, no camera move. The Result PHASE stays in
  the engine; only its presentation upgrades (S2). The run's LAST battle renders the popup's
  TERMINAL VARIANT - same shell (per-card stats + 存敌卡组), the button reads 查看结算 and its
  press triggers the settle-mode row above (12-11 ruling; supersedes the retired
  "never shows the popup" wording).
- 设置弹窗: opened by ❚❚ (`ShopHudBinder.ActionKey.Options`, currently a placeholder log) or ESC
  from any loop page. Items: 音量 / 全屏窗口 / 图鉴 / 弃局确认 / 退出游戏确认 (S3).
- ALL returns are natural downward pushes - the loop-seam (cover + teleport) is cancelled; the
  run-end settle adds NO camera leg of its own (12-09).

## 2. Engine Seams (5)

### S1 - 商店结算模式 (ShopSettleMode, new; 12-09 rework - the +2H settle page is retired)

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
      granted by this run-end; K=3 slots under it (the run-10 settle's first row is K+1 - see the
      S1 EXCEPTION).
- Picks (2026-12-05 second pass; cap removed 2026-12-06; params SETTLED 12-08): the run-end grants one
  pick per XP threshold the run crossed, in full - no cap, no carry (economy doc 6.2). At the settled
  parameters (slope 0.5, graded XP) the first run carries ~2 picks and 19% of run-ends carry none.
  Each pick gets a fresh row of 3 offers (the run-10 settle's first row is K+1 - S1 EXCEPTION). The
  MODE walks the picks in order (offer row -> reveal ->
  [确认] -> next pick's offer row); when the last pick is confirmed the mode exits.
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
  (12-09): kind name on a directed pack, 随机 on a pure-mixed pack, 金包 on the gold pack
  (proposed - gives open item 16.13 a concrete direction; the ✦✦✦ mark stays the card-face
  language); HOVER SWAPS the label to 选择 - REUSE the existing `PhysButton.label` +
  `hoverText` + `UpdateLabelSwap()` (already in the engine, `PhysButton.cs:52-55/410-415`,
  12-09 review): the tag name rides `label`, 选择 rides `hoverText`, and the mode writes the
  rest text back on unhover (the existing unhover-does-not-restore gotcha). NOT a new behavior.
  The meta card's slot button reads 选择 statically (no swap). 10 directed kinds exist
  (4 family lanes + 5 mechanic tags + utility) plus the standalone gold pack (economy doc 4-5);
  packs never contain Commons. No lane progress text, no pool counts on the page. No parsing, no
  tweens in the hub.
- Offer row: one row PER PICK, K=3 offers - each a GOLD PACK with probability q (0 before G2,
  proposed 0.10-0.15 after, global, not purchasable), else a directed pack with probability p (0.75
  from G1 - the first settle mode already offers directed packs; +0.125 per global meta upgrade, cap
  1.0), else a pure-mixed pack (economy doc 4.6-4.7). At most one pack of a kind per row, gold
  included. A meta card can take an offer slot (pool residents 12-11: the directed upgrade until
  its 2 purchases, the XP-gain purchase until both bought - supply rules in S5). No lane picker.
  Composition comes from S5 - the mode is a PRESENTATION of already-rolled rows, it never rolls.
  EXCEPTION (12-11 ruling): the run-10 settle's FIXED first offer of the XP-gain purchase rides
  as an EXTRA 4th slot (K+1) on the settle's FIRST pick row, APPENDED after the 3 slots; taking it
  or skipping both close the fixed offer - continuation runs through the meta pool (opening run > 10).
  A run-10 settle with ZERO picks never surfaces the fixed offer (counts as skipped - pool fallback).
- Meta card (2026-12-05, second pass): ONE **face-up** card offered in a row slot - never a face-down
  stack, no flip. It shows its effect (global directed upgrade / XP gain / ...). Taking it runs the
  same flow as a pack (fly to the page center -> [确认] -> fly to the options button) WITHOUT the flip
  animation, and it consumes the pick.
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
    wired, tooltips from `TagTooltipDatabaseSO`. Packs never contain Commons (economy doc 3).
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

### S2 - 单场结算弹窗 (Result popup)

- Result phase keeps its bookkeeping untouched (`PhaseManager` outcome resolution, stats commit,
  uploads all stay). Presentation change only: the `resultInfoDisplay` text block becomes a
  proper popup panel on the combat page (own small canvas per the `ResultStatsPanel` pattern, or
  a framed overlay on the existing result canvas - decided at implementation, either way
  camera never moves).
- Contents: WIN/LOSE + Rounds + battle wins so far vs the run's win target (12-08: the fixed battle
  count removed hearts), the per-card stats panel (`ResultStatsPanel` unchanged), and an explicit
  [继续] button - advancing requires the button (ESC opens settings instead; no any-click advance).
  TERMINAL VARIANT (12-11 ruling; supersedes the 12-05 "last battle skips the popup"): the run's
  LAST battle renders the SAME shell - per-card stats and the 存敌卡组 button stay, the button
  reads 查看结算 instead of [继续], and its press starts the ResultToShop travel that lands the
  settle mode (S1). This also gives the 存敌卡组 button its home on the run's last battle.
- Bypass (12-11 review): under the S1 predicate (`!PhaseTransitionDriver.Available`) the popup is
  NEVER built - the legacy `resultInfoDisplay` text + automatic advance stay, so automated full-run
  tests keep progressing (the S1 bypass-matrix promise); the [继续]/[查看结算] buttons and the
  terminal variant are UI-path only.
- 存敌卡组 button lives in this popup: enabled iff the match was a ghost match AND this
  `deck_id` is not saved yet; otherwise dim + one denial animation per hover-enter (PhysButton
  refusal). Server validation (`deck_id in match_reports.opponent_deck_id`) is engine-side
  (economy doc §9); the button is presentation only. Management (delete) lives in 图鉴.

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
  - 图鉴: entry point to the collection view (own sub-step, §4 step 5; panel shows lane
    progress, unlocked-card grid, saved-enemy-deck list + delete, replay slot v2).
  - 弃局确认: confirm dialog "放弃本局?已打的对局保留,本局不计经验,不发卡包" -> closes the run journal
    as abandoned (journal recovery already marks unfinished runs abandoned server-side) +
    `ResetRun` -> back to shop top. ASSUMPTION to verify with the user: abandon returns to a
    FRESH run at the shop (no home page exists to return to).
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
  - XP (economy doc §6.2 SETTLED 12-08): run XP = (wins x 1 x xp_mult + losses x `loss_xp` 0.25) x
    performance grade - overflow wins >= target+2 x2 / on-target x1 / below-target x0.5 - added to
    the account total at CloseRun. Pick n is granted when the total crosses the accumulated
    `need(n) = 1 + floor(0.5 x (n-1))` (thresholds 1, 2, 4, 6, 9, 12, 16, 20, 25, ...; 256 XP across
    the 31 grant slots = 29 packs + 2 purchases); a run-end grants one pick per threshold crossed,
    in full - no per-run cap, no carry state (removed 2026-12-06). Abandoned runs grant nothing.
    Persisted in `player_xp` (economy doc §12). Run shape = the fixed battle ladder 4/7/10 battles /
    targets 2/4/6 riding the G4/G8 milestones (6.3); escalation -10 points/battle past the target
    (floor 20%), no XP multiplier past it.
  - Row grammar (economy doc §4.6-4.7, review pass): one row of K=3 offers PER PICK; each offer is a
    gold pack with probability q (0 before G2, proposed 0.10-0.15 after, global, not purchasable),
    else a directed pack with probability p (0.75 from G1, +0.125 per global meta upgrade, cap 1.0),
    else a pure-mixed pack. A directed offer rolls its kind uniformly among the 10 kinds that still
    hold unowned cards (4 family lanes, 5 mechanic tags, utility), at most one pack of a kind per
    row, gold included. No gold / directed offer -> pure-mixed row; the row is never empty while the
    pool holds cards. Meta cards enter rows on a cadence SETTLED 12-11: metaChance 10%/slot (=
    ~27.1% per K=3 row), pool residents = the XP-gain purchase until both bought (PRIORITY over
    the directed upgrade) then the directed upgrade until its 2 purchases; the pool opens
    strictly AFTER the run-10 settle (run > 10).
  - Pack rule (economy doc §4): every card pack = 1 directed slot from the kind's pool P + (size-1)
    global mixed slots; mixed draws uniform over ALL unowned; no-repeat inside a pack AND across the
    picks of one run-end (packs materialize at claim time against the then-current unowned set);
    exhausted kind -> never rolled; graduation (pool empty) retires all packs. Packs contain no
    Commons - all 32 Commons are default-open.
  - Pack size: 2 cards for picks 1-5, 3 afterwards (keyed to the pick index, not to games).
  - Gold pack (economy doc §5; replaces the retired g x p_gold tier roll): a standalone kind with
    normal capacity whose directed slot is ONE guaranteed Rare, drawn uniformly from all unowned
    Rares (wildcard, not lane-bound); its other slots draw mixed. Offered only from G2 and only while
    unowned Rares exist - it retires at the last Rare. Plain directed packs draw their directed slot
    at the natural U/R distribution; no other pack carries a rarity roll. Rarity weights stay in-run
    only.
  - Global upgrades: `player_meta` tiers for the directed-probability upgrade (+0.125 each; two
    purchases reach the 1.0 cap) and the XP-gain upgrade - 12-11 REVISION (supersedes the 12-08
    two-milestone ruling; the 12-11 economy recalibration follows): still TWO purchases (+50% win
    XP each -> x2 total, each consumes the pick that takes it), supplied MIXED - purchase #1 is
    offered ONCE at the run-10 settle as an extra 4th slot (K+1) on the settle's FIRST pick row,
    appended after the 3 slots (a zero-pick run-10 settle never surfaces it and counts as
    skipped); the pool opens strictly AFTER the run-10 settle (run > 10); every
    purchase not yet bought supplies from the META POOL there (#2 after #1 is taken; #1
    falls back to the pool if the G10 offer was skipped - x2 stays reachable for skippers), with
    the XP card PRIORITY over the directed upgrade inside the pool. The WIN MULTIPLIER reads the
    purchase COUNT (1 -> 1.5 -> 2 only as purchases land - 12-11 review P1: never a calendar
    cut). Additive inputs read by
    the row / XP functions above. The meta upgrade raises p only, never q (economy doc 4.7).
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
  pack's identity - kind name (directed) / 随机 (pure-mixed) / 金包 (gold; the ✦✦✦ mark stays the
  card-face language) - and hover swaps the label to 选择 (PhysButton hover-label-swap); the meta
  card's slot button reads 选择 statically; packs never contain Commons; standard light world buttons
  only (no red button on this page).
- Settle-mode combo geometry (12-09 port targets, demo v3): LV chip + XP bar row above the 卡包
  panel, same total width; chip = navy chip language (read-only flat), bar track = panel navy /
  fill = GreyWhite; panel = ShopSectionPanels translucent navy + header 卡包 n/m (current number
  white, /m dim). Exact px land at step 4 from the demo.
- Reveal (2026-12-05): spread cards start face-down; the flip is the engine squash flip; hover on a
  revealed card = standard lift + `CardTagTooltip` tips at the engine placement (right side, flip left
  on overflow).
- Meta card (2026-12-05, second pass) = ONE face-up card in an offer slot; same open flow as a pack
  minus the flip animation; it consumes the pick; its slot button reads 选择 statically (no hover
  swap, 12-09).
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

## 4. Implementation Order (each step: implement -> EditMode green -> Play verify -> commit -> report)

Dependency (12-09 review, P2): the FIXED battle count and its run-end criterion belong to the
economy workstream (6.3) - today `_isRunEnded` is set by the hearts/wins branches in
`PhaseManager`, i.e. it fires on the WRONG criterion (hearts/winCon, not the fixed battle
count); until the 6.3 criterion lands,
the settle mode can only be exercised with forced flags in Play. Whoever implements 6.3 owns
switching the criterion and parking hearts/winCon; the run-shape assertions already live in the
`MetaRollServiceTests` line of §5.

Step 0 (added 2026-12-05, docs-first ruling; spec synced 2026-12-06): rebuild
`docs/demo/PackOfferDemo.html` to the S1 spec in this revision. **DONE 2026-12-06 (headless-browser
walkthrough green: pick queue / gold pack contract / meta card flow / milestone tile gating / no-pack
state / endless choice / graduation / tooltip; real card data + real tag strings)**. The demo exposes
the open knobs with 待拍板 badges (q, loss_xp, slope, metaChance, gold-name, unlock tile, endless);
the 12-04 wireframe is replaced, nothing below starts until the user says go. **UPDATED 2026-12-09
(demo v3)**: the offer row is rebuilt as the settle-mode combo - LV chip (completed picks) + XP bar
over the 卡包 panel (header 卡包 n/m, n = current 1-based); per-pack buttons carry the tag name
(随机 mixed / 金包 gold) and swap to 选择 on hover; meta card button static 选择; reveal flow
unchanged; the engine host changed to the shop-page settle mode (S1 rework above) - the +2H page is
retired.

1. S2 result popup (+ 存敌卡组 button). Smallest, standalone; removes the any-click advance;
   gated on the S1 bypass predicate (bypass keeps the legacy auto-advance, 12-11 review).
2. S3 settings modal shell: ESC interception, ❚❚ wiring, 音量/全屏/退出游戏确认/弃局确认;
   图鉴 = placeholder entry.
3. S5 `MetaRollService` + XP grant + `RngChannel.Meta` + settlement grant hook (pure,
   headless-testable): G1 / G2 gates, gold pack, 10-kind grammar, global upgrades (12-11 mixed XP
   supply), XP thresholds;
   cross-check against the simulator embedded in `docs/demo/OuterLoopEconomyDemo.html` before quoting
   calibration numbers (`tools/outer_loop_sim.py` still models the retired grammar, economy doc
   16.17); S4 chips recompute behind the unlocked-set interface (flag until the meta workstream lands).
4. S1 settle mode: `SettlePackStack.prefab` + `ShopSettleMode.cs` (ShopManager child component) +
   mode activation/gating (`IsRunEnded` + flag, deferred `ResetRun`) + shelf suppression & post-exit
   regeneration + reveal scene + pick queue + LV/XP combo + 卡包 panel + no-pack state + face-up
   meta card + PhysButton hover-label-swap; port tuned numbers from demo v3
   (`docs/demo/PackOfferDemo.html`). Once the demo is confirmed, record the pack / reveal
   conventions in `docs/UIUX_Guidelines.md`.
5. 图鉴 collection view inside the settings modal (lane progress / unlocked grid / saved decks
   management; replay = v2, out of scope).

## 5. EditMode Test Plan

- `MetaRollServiceTests`: seeded determinism (same seed -> same row); no-repeat across the picks of
  one run-end; in-pack dedupe; directed gate (p = 0.75 from G1, +0.125 per global upgrade, cap 1.0);
  kind roll only among kinds with unowned cards, never an exhausted kind, no duplicate kind per row;
  no directed offer -> pure-mixed row (never empty); gold gate (q = 0 before G2, only while unowned
  Rares exist, at most one gold pack per row, its directed slot is a Rare drawn from ALL unowned
  Rares, never offered after the last Rare); pack size by pick index (2 for picks 1-5, then 3); run
  shape (fixed battle ladder 4/7/10 / targets 2/4/6 riding G4/G8; escalation -10/battle floor 20%);
  graded XP boundaries (overflow >= target+2 x2 / on-target x1 / below x0.5; the upgrade multiplies
  win XP only); XP pure functions (thresholds at slope 0.5, picks per run-end = every crossed
  threshold, no cap, no carry, abandoned run = 0); XP-upgrade supply (12-11 mixed: one fixed
  run-10 offer as an extra 4th slot on the settle's FIRST pick row, appended after the 3 slots
  (a zero-pick run-10 = skipped), consuming the pick if taken; pool continuation from run 11 for
  every unbought purchase, XP priority over the directed upgrade; a skipped G10 offer falls back
  to the pool, keeping x2 reachable); no Common in any pack; bypass auto-claim
  idempotency (each granted pick consumed once per run, no double claim).
- `ShopSettleModeTests` (12-09): mode activation gating (activates only on the run-ended landing with
  the flag on; non-terminal shop visits and bypass paths unaffected); shelf suppressed during the
  mode - only 卡组 + 商店升级 panels + the combo present; counter 卡包 n/m (n = current pick
  1-based); button label sources (directed kind name / 随机 / 金包 / meta static 选择 - the hover
  swap itself is presentation, not unit-tested); LV = completed picks + XP bar math
  ((careerXP - cumT(last granted)) / need(next), static during the walk); pick queue (several picks -
  ~2-3 on the first run - walk row -> reveal -> confirm in order, exit after the last); `ResetRun`
  fires EXACTLY once - at mode END on the UI path, INLINE AT THE LANDING on every bypass path
  (flag on + batch/overrideSeed/NullVisuals; a zero-time reset is the forbidden state, 12-09
  review P1) - then the shelf regenerates and the S4
  chips recompute sees the new unlocked set; 离开商店 denial for the whole mode; no-pack run-end
  (combo without panel + single [确认], no empty row); meta card face-up
  flow (no flip state, consumes the pick); reveal state machine (cards start face-down, flip count,
  [确认] enabled only when all are flipped); confirmed-card flight targets the options button's live
  pinned top-right position; graduation screen switch; reveal-overlay `ShopInputGate`
  Block/Unblock pairing (NOT `CombatManager.BlockInput` - shop buttons never consult it).
- `SettingsModalTests`: ESC toggle; abandon closes the journal + resets to shop; quit confirm;
  volume/fullscreen persist to PlayerPrefs.
- `ResultPopupTests`: non-terminal advance only via [继续]; terminal variant (12-11) shows
  查看结算 and its press advances into the settle path (cfg on, non-bypass); bypass keeps the
  legacy popup hard cut.
- `ShopChipsRecomputeTests`: percentages computed from 解锁池∩全池 on a fixed fixture.
- Bypass matrix: batch / `overrideCombatSeed` / NullVisuals -> no page build, auto-grant logged
  once, legacy hard cut intact.

## 6. Open Items

1. 弃局确认 semantics: abandon -> fresh run at shop top (assumption, §S3) - confirm with user.
2. Audio: no mixer exists; volume is a PlayerPrefs stub until an audio system lands.
3. Gold pack calibration: q (proposed 0.10-0.15 per offer) and the G2 go-live rung are proposed knobs
   (economy doc 5, 6.1); the demo exposes q.
4. Collection view (图鉴) content scope: 113-card grid layout + saved-deck cards need a UI pass
   before step 5.
5. Demo tuning results (offer-row pitch, stack size, reveal timings, star sizes) to be transcribed
   into prefab constants at step 4.
6. SETTLED 2026-12-08 (economy doc 16.9): loss XP 0.25, slope 0.5, graded performance XP, pack size
   by pick index, one row per pick, XP upgrade = two purchases costing a pick. The per-run pick cap
   stays REMOVED. Re-tune on the demo simulator first if anything changes.
7. (2026-12-05; re-checked 12-08: 19% of run-ends at the settled curve) No-pack run-end design: XP
   bar + single confirm - tuned in the demo.
8. (12-11) XP-gain supply SETTLED as mixed (S5: one fixed G10 offer + pool continuation, XP
   priority over the directed upgrade inside the pool); the meta-pool cadence is SETTLED at
   metaChance 10%/slot (= ~27.1%/row; hardcoded in the economy sim as the derived row probability -
   expose the knob in both demos if it is ever retuned); recalibrated graduation numbers (12-11
   corrected model): medians 32 / 24 / 19, no-pack 31% / 19% / 11% (economy doc 6.2/16.12/17). Pool
   residents: directed upgrade (cap 2 purchases), XP-gain (cap 2 purchases); row-refresh/HP+ are
   not designed.
9. (2026-12-05; tile confirmed in passing 2026-12-06 - every rung announces incl. G1, tile rides the
   first PACK reveal) Gold pack naming: 12-09 the slot button carries 金包 (proposed) - the ✦✦✦ mark
   stays the card-face language (economy doc 16.13); the demo checkbox toggles 金包/✦✦✦; confirm at
   demo review.
10. Endless mode SUPERSEDED 2026-12-08 (economy doc 6.3, 16.11): the escalation lives inside every
    run; no [继续] offer and no stop decision - the settle exit rule and the popup are unchanged.
11. (2026-12-05) Portrait layout is deferred to the unified portrait UI pass; the demo stays landscape.
12. (2026-12-09) LV + XP chip visibility: settle mode ONLY (assumption); flip if it should persist
    onto the normal shop page.
13. (2026-12-09) Miro 页面转场图 frame (widget 3458764691986188376) still shows the +2H settle page -
    needs a sync pass to the settle-mode model.
