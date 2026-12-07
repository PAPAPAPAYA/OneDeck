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
> Economy design of record: `docs/OuterLoop_MetaProgression_Design_2026-11-28.md` (pack rule §4,
> gold pack §5, progression §6, deck curve §7, shop binding §11, state/RNG §12, pack pools §14).
> Page-flow source of truth: Miro board `uXjVP0BKuQ4=` user frame 「UI版面流程」; detailed map =
> my frame 「页面转场图 v2 (上下推模型)」 (widget 3458764691986188376, kept in sync).
> Tuning surface: `docs/demo/PackOfferDemo.html` (tune there, port numbers per the UIUX_Guidelines
> demo-first doctrine). **REBUILT 2026-12-06 to the S1 spec below (§4 step 0 done; user walkthrough
> pending)**: XP-earned pick queue, stacked-card packs (10 directed kinds from G1, gold standalone
> kind, ✦✦✦ on gold only), face-up meta card, spread-and-flip reveal, no [开始下一局]; the 12-04
> wireframe (standing pack / lane picker / tray / tier strips) is gone. Card data embedded from
> `tools/outputs/unity_cards_40_current.json` (81 non-Common); regen script
> `tools/outputs/_packdemo_gen.py`. Economy calibration lives in
> `docs/demo/OuterLoopEconomyDemo.html` (embedded simulator, economy doc 16.17).
> Superseded and dropped: the 2026-11-30 main-page (world page Y-1) and pack->shop loop-seam
> (cover + teleport) proposals.

## 1. Final Page Flow (linear vertical stack, every leg is a push)

World stack (camera pages, `PhaseFlightPlanner.PageHeightWorld`):

| Page | World Y | Status |
|---|---|---|
| 商店 | 0 | existing |
| 战斗 | +1H | existing; 选敌页 interposes when `selectionPageEnabled` (both legs upward) |
| 结算/卡包解锁 | +2H | NEW, reached only on run end |

Transitions:

| From -> To | Trigger | Motion |
|---|---|---|
| 商店 -> 战斗 | 离开商店 | push up 1 page (existing ShopToCombat / selection leg1+leg2) |
| 战斗 -> 结算/卡包解锁 | run end (`wins >= winCon` or `hearts <= 0`) | push up 1 more page (NEW) |
| 战斗(非终局) -> 商店 | 单场结算弹窗 [继续] | push down 1 page (existing ResultToShop direction) |
| 结算/卡包解锁 -> 商店 | [确认] of the LAST pick (every card flipped), or the single [确认] of a no-pack run-end | push down 2 pages; `ResetRun` fires at travel start |

- Entries (no main page): new account -> 教程战斗 -> 商店 (`TutorialManager.IsTutorialActive`,
  unchanged); old account -> 商店 directly (boot lands on shop, unchanged).
- Per-combat settlement = popup over the combat page, no camera move. The Result PHASE stays in
  the engine; only its presentation upgrades (S2).
- 设置弹窗: opened by ❚❚ (`ShopHudBinder.ActionKey.Options`, currently a placeholder log) or ESC
  from any loop page. Items: 音量 / 全屏窗口 / 图鉴 / 弃局确认 / 退出游戏确认 (S3).
- ALL returns are natural downward pushes - the loop-seam (cover + teleport) is cancelled; the
  settle->shop leg reuses the existing ResultToShop travel shape, extended to 2 pages.

## 2. Engine Seams (5)

### S1 - 结算/卡包解锁页 (SettlePage, new)

- World page at `combatPageY + 1H`. Pure addition ABOVE combat: `ApplyWorldOffset` and every
  existing marker offset stay untouched (nothing lives above combat today). Enable flag
  `settlePageEnabled` on `PhaseTransitionConfigSO` (next to `selectionPageEnabled`).
- Trigger seam: the Result branch of `PhaseManager.Update`. Needs a public read of run-ended
  state (new `PhaseManager.IsRunEnded` property wrapping `_isRunEnded`). Driver entry
  `RequestResultToSettle(pm)`: gated on `IsRunEnded && settlePageEnabled && Available`; runs
  instead of the popup->shop path. During the dwell the phase stays Result and the transition
  latch stays TRUE, so the existing `IsTransitioning` guard (`PhaseManager.cs:292`) keeps the
  branch inert - same pattern as the selection dwell (dwell keeps the old phase, latch gates).
- Dwell input: `ShopInputGate` reopens at landing; the page's `CombatManager.BlockInput` hold
  must be RELEASED at dwell start (11-26 hover lesson: a held block keeps
  `IsHoverBlockedByCombatState` true and hover/lift/enlarge never fire - selection-page
  `ReleaseDwellInputHold` precedent, pair kept honest via a flag).
- Picks (2026-12-05 second pass; cap removed 2026-12-06): the run-end grants one pick per XP threshold
  the run crossed, in full - no cap, no carry (economy doc 6.2). Early run-ends carry several picks
  (first run ~3.3, then 2.6 / 1.9 / 1.5 with the proposed parameters), 12-36% carry none. Each pick
  gets a fresh row of 3 offers. The page walks the picks in order (offer row -> reveal -> [确认] -> next
  pick's offer row); when the last pick is confirmed the page exits.
- XP bar (proposed): a bar on the settle page showing the run's XP gain and "X XP to the next pack".
  Together with the run stats and a single [确认] exit it is the whole content of a no-pack run-end -
  no empty offer row.
- Exit = the [确认] of the last pick's reveal, or the single [确认] of a no-pack run-end (2026-12-05:
  there is NO separate [开始下一局] button - confirm IS "start next run"): -> driver coroutine runs
  `pm.AdvanceFromResultToShop()` at travel start (exiting Result, `sessionNum++`, `ResetRun` because
  the run ended, entering Shop), then pushes the camera DOWN two pages, landing at the shop TOP
  (`shopPageY`), NOT `_lastShopY` (the new run's shop presents from the top; `_lastShopY` semantics
  unchanged for mid-run returns). A granted pick can never be skipped, so grants and opened packs
  stay 1:1.
- Page class: `SettlePage.cs` (binder doctrine, `OpponentSelectPage` precedent): static
  `Bootstrap(offerRow, pageY)` / `TeardownStatic()` / `onConfirmed` callback; reveal-scene entry
  `OpenReveal(pack)` with states `pending -> flipping -> allFlipped -> confirmed`; a pick queue
  (`picksLeft` = exactly the picks this run-end granted; there is no carry state). Visual identity
  lives in prefabs, the class only pushes strings and actions.
- Pack prefab: `SettlePackStack.prefab` per the `OpponentSelectPanel` dumb-reference-hub doctrine.
  A pack is a **stack of card backs** - N backs, N = pack size (2 for picks 1-5, 3 afterwards -
  proposed), cascading toward the upper-left exactly like the shop's duplicate stack
  (`ShopUXManager.duplicateStackOffset`, scene value (-0.1, +0.1, +0.02): front card at the slot,
  copies peek out behind). Under the stack: the pack label (kind name on a directed pack; the gold
  pack carries the ✦✦✦ mark - the contains-a-Rare contract, an extra name is open, economy doc 16.13;
  pure-mixed packs are unmarked - see §3) and one standard light world button
  开启 (`Tpl_WorldButton` slots ButtonFace / OwnerText / CardShadow) hanging outside the stack like
  the shop price button. 10 directed kinds exist (4 family lanes + 5 mechanic tags + utility) plus
  the standalone gold pack (economy doc 4-5); packs never contain Commons. No lane progress text,
  no pool counts on the page. No parsing, no tweens in the hub.
- Offer row: one row PER PICK, K=3 offers - each a GOLD PACK with probability q (0 before G2,
  proposed 0.10-0.15 after, global, not purchasable), else a directed pack with probability p (0.75
  from G1 - the first settle page already offers directed packs; +0.125 per global meta upgrade, cap
  1.0), else a pure-mixed pack (economy doc 4.6-4.7). At most one pack of a kind per row, gold
  included. A meta card can take an offer slot (cadence TBD, 6.8). No lane picker. Composition comes
  from S5 - the page is a PRESENTATION of already-rolled rows, it never rolls.
- Meta card (2026-12-05, second pass): ONE **face-up** card offered in a row slot - never a face-down
  stack, no flip. It shows its effect (global directed upgrade / XP gain / ...). Taking it runs the
  same flow as a pack (fly to the page center -> [确认] -> fly to the options button) WITHOUT the flip
  animation, and it consumes the pick.
- 开包 reveal scene (presentation only; replaces the 12-04 squash-flip ritual and the "本次解锁" tray).
  On 开启 the stack's cards fly to the page center, **enlarge and spread out horizontally, face-down**,
  on the shared stagger (`PhaseFlightPlanner` delay pattern); the number of spread cards is the
  pack size.
  - Unrevealed card: hover lifts it (standard `.phys` hover); click flips it with the engine squash flip
    (`CardPhysObjScript.flipDuration` 0.3 s: scaleX -> 0 InQuad 150 ms, face swap, -> 1 OutQuad 150 ms).
  - Revealed card: hover lifts it and shows `CardTagTooltip` tips - card-type block, one block per
    visible tag, card-reference block; host's right side, flipping left on overflow; 0.1 s hover delay.
    No flip-back.
  - A dimmed **[确认]** button sits below the spread cards (CardFaceDim, no shadow, denial once per
    hover-enter) and lights once every card is revealed.
  - On [确认] all revealed cards shrink while flying to the **options button (❚❚)** position; the
    page then shows the next pick's offer row or exits (see Exit).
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
- Options button (❚❚): keeps its **combat home** - viewport bottom-right (`HudViewportPin` combat
  corner, insetFromRight 0.25 / insetFromBottom 0.105) - at the same page-relative position on the
  settle page, so the Result->Settle push carries it without a corner glide (the shop / Result top-right
  home is not used here). It is also the flight target of the confirmed cards.
  - Implementation note (verified 2026-12-05): `HudViewportPin.UpdateCornerBlend` grants the
    combat home only to the Combat phase and the selection dwell (`OpponentSelectPage.Instance != null`
    while the phase reads Shop); Shop + Result snap to the top-right home. The settle page dwells in the
    **Result** phase, so today the button would snap to the top-right on Result entry - the opposite of
    this ruling. Add a third combat-home clause scoped to the settle dwell (a static `SettlePage` dwell
    flag while the phase reads Result, same shape as the selection clause). Do NOT widen it to the whole
    Result phase - the mid-run result popup (S2) is a separate decision. The pin is viewport-relative and
    both homes are the same corner, so no entry glide is needed: the button stays put through the
    Result->Settle push. Exit: glide it back to the top-right shop home across the Settle->Shop push-down
    (corner blend 1 -> 0, mirror of the Shop->Combat glide, RegressionChecklist row 148) instead of
    today's instant Result->Shop snap - assumed, confirm in Play.
- Layout: the portrait pass is deferred (user ruling 2026-12-05) - the demo stays landscape and the page
  geometry is decided in the unified portrait UI pass.
- Graduation state: all pools exhausted -> the page renders the 纪念屏 variant (collection
  summary + career chips), zero offers; a single confirm control is the only exit. Packs revive when a
  content version injects new pools.
- Endless mode (declared direction, economy doc 6.3; phasing open): at 6 wins the settle page would
  also offer [继续] - the run resumes instead of exiting (no `ResetRun`), and every later
  single-combat popup offers [继续] / [结束并开包]. Not designed here; it changes the Exit rule above.
- Bypass matrix: cfg off / batch / `overrideCombatSeed` / NullVisuals -> the page never builds;
  the legacy popup->shop hard cut runs; S5 has already granted + auto-claimed EVERY pick at
  settlement, automated full-run tests keep progressing (never idle), and the economy
  invariant (each granted pick is consumed exactly once per concluded run) holds in BOTH paths -
  the UI path merely surfaces the same grants.

### S2 - 单场结算弹窗 (Result popup)

- Result phase keeps its bookkeeping untouched (`PhaseManager` outcome resolution, stats commit,
  uploads all stay). Presentation change only: the `resultInfoDisplay` text block becomes a
  proper popup panel on the combat page (own small canvas per the `ResultStatsPanel` pattern, or
  a framed overlay on the existing result canvas - decided at implementation, either way
  camera never moves).
- Contents: WIN/LOSE + Rounds + Wins/Hearts (existing text), the per-card stats panel
  (`ResultStatsPanel` unchanged), and an explicit [继续] button - advancing requires the button
  (ESC opens settings instead; no any-click advance). Non-terminal only: the terminal outcome
  never shows this popup (the run-end path goes to S1 instead).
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
- Recompute at `EnterShop` and after any unlock change mid-visit (meta grants only happen at
  run end, so one recompute per `EnterShop` suffices in practice).
- Location: new child component on the ShopManager GameObject (code placement guide);
  `ShopHudPage` prefab + `HudTextBinding` keys stay, only the source numbers change.
- Dependency: the unlocked-set query API (`PlayerMetaCache.IsUnlocked(cardTypeID)` or
  equivalent) from the meta/unlock workstream. Until it lands, this step is feature-flagged
  (chips keep full-pool numbers).

### S5 - 结算点 roll + 发放 (economy hook)

- Grants and rows are produced ONCE per concluded run at the settlement seam - the same place
  `RunRecorder.CloseRun` fires inside `PhaseManager` (all modes reach it; it is not driver-gated).
  The SettlePage (S1) is a downstream presentation of the stored grants; the bypass path auto-claims
  every pick (`picksLeft` entries) + `TestManager.Log`. No double grant: both paths consume the same
  stored grants and their idempotent claim (`open_id`, economy doc §12).
- `MetaRollService` (new static/class, pure where possible):
  - RNG: `RngChannel.Meta` on `RngService` (new channel; reseeded per run END, not per combat -
    none of Deck/Target/Shop/Setup fits, economy doc §12). Rolls happen AFTER `CloseRun` increments
    the milestone counters, so the G1 directed unlock and the G2 gold go-live read the NEW games count.
  - XP (economy doc §6.2; parameters proposed): run XP = wins x 1 + losses x `loss_xp` (endless wins
    x `endless_mult`), added to the account total at CloseRun. Pick n is granted when the total
    crosses the accumulated `need(n) = 1 + floor(slope x (n-1))`; a run-end grants one pick per
    threshold crossed, in full - no per-run cap, no carry state (removed 2026-12-06). Abandoned runs
    grant nothing. Persisted in `player_xp` (economy doc §12).
  - Row grammar (economy doc §4.6-4.7, review pass): one row of K=3 offers PER PICK; each offer is a
    gold pack with probability q (0 before G2, proposed 0.10-0.15 after, global, not purchasable),
    else a directed pack with probability p (0.75 from G1, +0.125 per global meta upgrade, cap 1.0),
    else a pure-mixed pack. A directed offer rolls its kind uniformly among the 10 kinds that still
    hold unowned cards (4 family lanes, 5 mechanic tags, utility), at most one pack of a kind per
    row, gold included. No gold / directed offer -> pure-mixed row; the row is never empty while the
    pool holds cards. Meta cards enter rows on a cadence that is TBD (6.8).
  - Pack rule (economy doc §4): every card pack = 1 directed slot from the kind's pool P + (size-1)
    global mixed slots; mixed draws uniform over ALL unowned; no-repeat inside a pack AND across the
    picks of one run-end (packs materialize at claim time against the then-current unowned set);
    exhausted kind -> never rolled; graduation (pool empty) retires all packs. Packs contain no
    Commons - all 32 Commons are default-open.
  - Pack size: 2 cards for picks 1-5, 3 afterwards (proposed - keyed to the pick index, not to games).
  - Gold pack (economy doc §5; replaces the retired g x p_gold tier roll): a standalone kind with
    normal capacity whose directed slot is ONE guaranteed Rare, drawn uniformly from all unowned
    Rares (wildcard, not lane-bound); its other slots draw mixed. Offered only from G2 and only while
    unowned Rares exist - it retires at the last Rare. Plain directed packs draw their directed slot
    at the natural U/R distribution; no other pack carries a rarity roll. Rarity weights stay in-run
    only.
  - Global upgrades: `player_meta` tiers for the directed-probability upgrade (+0.125 each; two
    purchases reach the 1.0 cap) and for the XP-gain upgrade - additive inputs read by the row / XP
    functions above. The meta upgrade raises p only, never q (economy doc 4.7).
  - Persistence: unlocks cached locally (`player_unlocks` mirror), committed via the existing outbox;
    legacy full-unlock migration flag respected (economy doc §12).
- ResetRun stays EXACTLY where it is (inside `AdvanceFromResultToShop`, now triggered by the
  settle page's exit). It carries (unchanged list): `Rng.NewRun()` (Setup reseed; Meta is not
  touched), nine IntSO resets, deck->default, both status refs + hpMax, CM/ECM counters,
  ~25 ValueTracker refs, StartingCardManager + CombatStartCardGiver re-arm,
  `OpponentDeckCache.OnRunStarted`, `RunRecorder.StartRun`, upload-gate reset. The settle page
  shows the CONCLUDED run's state (0 hearts / 6 wins, new G), which is why reset must wait for
  the page's exit.

## 3. Presentation conventions (frozen)

- Pack mark = the star language of the card faces (ruling 2026-11-29, narrowed 2026-12-05):
  ✦✦✦ on the GOLD PACK only - the mark IS the contains-a-Rare contract (economy doc 5). Plain
  directed packs carry their kind name without a rarity mark and pure-mixed packs are unmarked: the
  pack pool holds no Commons, so a low star count would promise nothing a plain pack does not already
  give. A tint band is a demo comparison toggle only, NOT the default; if adopted it needs new
  `ColorSO`s (`GameColorPalette` single source - no hardcoded hex).
- ✦ glyph only from `NotoSansSymbols2 SDF`; fullwidth punctuation forbidden in copy
  (halfwidth only); all user-visible strings Chinese.
- Pack (2026-12-05) = a stack of card backs (shop duplicate-stack cascade, front card = base); the
  kind name as a label under the stack, the ✦✦✦ mark on the gold pack only, nothing on a pure-mixed
  pack (review pass 2026-12-05); packs never contain Commons; standard light world buttons only (no
  red button on this page).
- Reveal (2026-12-05): spread cards start face-down; the flip is the engine squash flip; hover on a
  revealed card = standard lift + `CardTagTooltip` tips at the engine placement (right side, flip left
  on overflow).
- Meta card (2026-12-05, second pass) = ONE face-up card in an offer slot; same open flow as a pack
  minus the flip animation; it consumes the pick.
- XP bar (proposed): shown on the settle page with "X XP to the next pack"; with the run stats and a
  single [确认] it is the whole content of a no-pack run-end.
- Milestone unlock tile (confirmed in passing 2026-12-06; every rung announces incl. G1): a face-down
  tile riding the run-end's FIRST PACK reveal when a ladder rung is crossed - not part of the stack,
  flipped like a card.
- Options button on the settle page (2026-12-05) = its combat home (viewport bottom-right); it receives
  the confirmed cards. Needs a settle-dwell clause in `HudViewportPin` (the Result phase is pinned
  top-right today; S1 has the note).
- R0 light source, `.phys` state machine, hover-swap price button, denial-once-per-enter for
  disabled/refused, tooltips right-side flip - all existing UIUX_Guidelines rules apply
  unchanged; the settle page introduces NO new interaction physics.
- Visual bug fixes in `Effects/`/`UXPrototype/`/`Managers/Animation*` need VISUAL-FIX blocks +
  RegressionChecklist rows (AGENTS rules).

## 4. Implementation Order (each step: implement -> EditMode green -> Play verify -> commit -> report)

Step 0 (added 2026-12-05, docs-first ruling; spec synced 2026-12-06): rebuild
`docs/demo/PackOfferDemo.html` to the S1 spec in this revision. **DONE 2026-12-06 (headless-browser
walkthrough green: pick queue / gold pack contract / meta card flow / milestone tile gating / no-pack
state / endless choice / graduation / tooltip; real card data + real tag strings)**. The demo exposes
the open knobs with 待拍板 badges (q, loss_xp, slope, metaChance, gold-name, unlock tile, endless);
the 12-04 wireframe is replaced, nothing below starts until the user says go.

1. S2 result popup (+ 存敌卡组 button). Smallest, standalone; removes the any-click advance.
2. S3 settings modal shell: ESC interception, ❚❚ wiring, 音量/全屏/退出游戏确认/弃局确认;
   图鉴 = placeholder entry.
3. S5 `MetaRollService` + XP grant + `RngChannel.Meta` + settlement grant hook (pure,
   headless-testable): G1 / G2 gates, gold pack, 10-kind grammar, global upgrades, XP thresholds;
   cross-check against the simulator embedded in `docs/demo/OuterLoopEconomyDemo.html` before quoting
   calibration numbers (`tools/outer_loop_sim.py` still models the retired grammar, economy doc
   16.17); S4 chips recompute behind the unlocked-set interface (flag until the meta workstream lands).
4. S1 settle page: `SettlePackStack.prefab` + `SettlePage.cs` + driver legs
   (Result->Settle push-up, Settle->Shop push-down) + reveal scene + pick queue + XP bar + no-pack
   state + face-up meta card + `HudViewportPin` settle-dwell clause; port tuned numbers from the
   rebuilt `docs/demo/PackOfferDemo.html`. Once the demo is confirmed, record the pack / reveal
   conventions in `docs/UIUX_Guidelines.md`.
5. 图鉴 collection view inside the settings modal (lane progress / unlocked grid / saved decks
   management; replay = v2, out of scope).

## 5. EditMode Test Plan

- `MetaRollServiceTests`: seeded determinism (same seed -> same row); no-repeat across the picks of
  one run-end; in-pack dedupe; directed gate (p = 0.75 from G1, +0.125 per global upgrade, cap 1.0);
  kind roll only among kinds with unowned cards, never an exhausted kind, no duplicate kind per row;
  no directed offer -> pure-mixed row (never empty); gold gate (q = 0 before G2, only while unowned
  Rares exist, at most one gold pack per row, its directed slot is a Rare drawn from ALL unowned
  Rares, never offered after the last Rare); pack size by pick index (2 for picks 1-5, then 3); XP
  pure functions (run XP from wins/losses, thresholds, picks per run-end = every crossed threshold,
  no cap, no carry, abandoned run = 0); no Common in any pack; bypass auto-claim idempotency (each
  granted pick consumed once per run, no double claim).
- `SettlePageTests`: offer-row binding per pick (stack count = pack size, label = kind name, ✦✦✦ on
  the gold pack only, nothing on pure-mixed, no lane picker); pick queue (several picks - ~3 on the
  first run - walk row -> reveal -> confirm in order, exit after the last); XP bar
  numbers ("X XP to the next pack"); no-pack run-end (single [确认], no empty row); meta card face-up
  flow (no flip state, consumes the pick); reveal state machine (cards start face-down, flip count,
  [确认] enabled only when all are flipped); exit runs `AdvanceFromResultToShop` exactly once per run;
  confirmed-card flight targets the options button position (its live pinned position); the options
  button holds the combat home for the whole settle dwell and leaves it only on exit (pin clause);
  graduation screen switch; dwell input hold pairing (Block/Unblock balanced, hover runnable during
  dwell).
- `SettingsModalTests`: ESC toggle; abandon closes the journal + resets to shop; quit confirm;
  volume/fullscreen persist to PlayerPrefs.
- `ResultPopupTests`: non-terminal advance only via [继续]; terminal outcome never shows the
  popup (goes to the settle path).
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
6. (2026-12-05, second pass) XP parameters are proposals (economy doc 16.9): loss XP, slope, pack size
   by pick index, one row per pick, endless wins x1.5 - confirm before the demo rebuild. The per-run
   pick cap and its carry were REMOVED (2026-12-06) and are no longer parameters.
7. (2026-12-05) No-pack run-end design (12-36% of runs): XP bar + single confirm - tune in the demo.
8. (2026-12-05) Meta card cadence (how often an offer slot is a meta card) and its two v1 effects
   (global directed upgrade, XP gain) - undecided.
9. (2026-12-05; tile confirmed in passing 2026-12-06 - every rung announces incl. G1, tile rides the
   first PACK reveal) Remaining: whether the gold pack shows a name next to its ✦✦✦ (economy doc 16.13).
10. (2026-12-05) Endless mode ([继续] after 6 wins) changes the settle page's exit rule and the
    single-combat popup; phasing and engine impact are open (economy doc 6.3, 16.11).
11. (2026-12-05) Portrait layout is deferred to the unified portrait UI pass; the demo stays landscape.
