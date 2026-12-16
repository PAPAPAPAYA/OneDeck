# EditMode Test Audit — 2026-12-16

Status: round 1 complete (static review and cleanup; Unity tests were not run).

Scope: `Assets/Scripts/Editor/Tests` in the OneDeck workspace. The audit is a static review of
test value, not a statement that every remaining test meets the production-path bar in
[`Testing_Realism_Guide.md`](Testing_Realism_Guide.md).

## Baseline

- 129 C# test files under `Assets/Scripts/Editor/Tests`.
- 1,140 `[Test]` attributes plus 1 `[UnityTest]` attribute; 1,141 tests total.
- No test file was run in the Unity Editor during this audit. Evidence is source inspection:
	test method bodies, serializer/prefab method-name bindings, and production call sites.

## Round 1 decisions

### Confirmed obsolete tests (34)

Each test below directly calls a production entry point that no current 3.0 or 4.0 card prefab
binds. The entry point is either referenced only by a `_DEPRECATED` prefab, or has no production
C# caller. These are test-contract removals; the deprecated production methods themselves are
outside round 1.

| Test file | Count | Removed tests |
|---|---:|---|
| `ShopRarityWeightSOTests.cs` (deleted in round 1) | 3/3 | `GetOddsPercents_WeightsNormalizeToHundred`, `GetOddsPercents_MissingTierCountsAsWeightOne`, `GetOddsPercents_ZeroTotalReturnsZeros`. The whole file targeted `ShopRarityWeightSO.GetOddsPercents`; only these tests called it. Production displays odds through `ShopRarityOdds.Compute` (called from `ShopManager.cs`), which is covered by `ShopChipsRecomputeTests`. |
| [`HPAlterEffectTests.cs`](../Assets/Scripts/Editor/Tests/HPAlterEffectTests.cs) | 2/17 | `DecreaseTheirHp_BasedOnLostHp_CalculatesCorrectly` targets the legacy `_BasedOnLostHp` entry, bound only by a `_DEPRECATED` 1.0 prefab. `DecreaseTheirHp_BasedOnInfectedCardsOwned_CountsCorrectly` targets the legacy `_BasedOnInfectedCardsOwned` entry, also only bound by a `_DEPRECATED` 1.0 prefab. |
| [`IntSOBasedEffectFactionTests.cs`](../Assets/Scripts/Editor/Tests/IntSOBasedEffectFactionTests.cs) | 13/23 | All `AllForOne_*` tests (3), all `BodyCanon_*` tests (3), and all `CurseThirstShaman_*` tests (7). They directly call legacy `HPAlterEffect.DecreaseTheirHp_BasedOnIntSO`, `DecreaseTheirHpTimes_BasedOnIntSO` and `StatusEffectGiverEffect.GiveStatusEffectToXFriendly_BasedOnIntSO`. Current prefabs bind `AttackResolverSource`, `AttackTimesBasedOnIntSO`, and `GiveAttackToXFriendly_BasedOnIntSO` respectively. `CursedSkeleton_*`, `Deterioration_*` and `GraveInvitation_*` remain because their legacy-looking methods are still wired on current prefabs. |
| [`ValueTrackerEffectTests.cs`](../Assets/Scripts/Editor/Tests/ValueTrackerEffectTests.cs) | 6/9 | `DecreaseTheirHp_BasedOnOpponentBuriedCount_DealsCorrectDamage`, `DecreaseTheirHp_BasedOnOpponentBuriedCount_EnemyCardUsesOwnerBuriedCount`, `DecreaseTheirHpTimes_BasedOnOpponentBuriedCount_DealsCorrectDamage`, `GiveStatusEffectToXFriendly_BasedOnStaged_OwnerUsesStagedOwnerRef`, `GiveStatusEffectToXFriendly_BasedOnStaged_EnemyUsesStagedEnemyRef`, `GiveStatusEffectToXFriendly_BasedOnStaged_ZeroStaged_DoesNothing`. Current prefabs do not bind these legacy entries. The three generic bury-count tests remain. |
| [`CostCheckTests.cs`](../Assets/Scripts/Editor/Tests/CostCheckTests.cs) | 5/9 | `ManaCost_Met_WhenEnoughManaStacks`, `ManaCost_NotMet_WhenInsufficientMana`, `RestedCost_ConsumesRestAndBlocksEffect`, `HasEnemyCard_Met_WhenEnoughEnemyCardsInDeck`, `HasEnemyCard_NotMet_WhenNotEnoughEnemyCards`. `CheckCost_Mana`, `CheckCost_Rested` and `CheckCost_HasEnemyCardInCombinedDeck` are only bound by `_DEPRECATED` prefabs. `IndexBeforeStartCard` and `Counter` remain (4 tests). |
| [`ExileEffectTests.cs`](../Assets/Scripts/Editor/Tests/ExileEffectTests.cs) | 2/10 | `ExileRandomCards_RemovesAnyCards` and `ExileTheirMinions_EnemyCard_RemovesFriendlyMinions`. Both legacy methods are bound only by `_DEPRECATED` 1.0 prefabs; the other eight tests keep exercising active exile entry points. |
| [`AddTempCardTests.cs`](../Assets/Scripts/Editor/Tests/AddTempCardTests.cs) | 3/10 | `AddCardToThem_AddsCardToEnemyDeck`, `AddSelfToThem_AddsCopiesOfSelfToEnemy`, `AddSelfToThem_EnemyCard_AddsCopiesToOwnerDeck`. `AddCardToThem` is bound only by one `_DEPRECATED` 1.0 prefab; `AddSelfToThem` has no active prefab binding or production caller. |

Round 1 also removes the now-dead `ShopRarityWeightSO.GetOddsPercents` helper itself. `GetWeight`
stays because production odds code still calls it.

### Definite duplicate (1)

- [`Batch3ResolverTermTests.cs`](../Assets/Scripts/Editor/Tests/Batch3ResolverTermTests.cs)
	`EnemyNegativeTotal_SumsEnemyCurseAttack` duplicates the same-named test in
	[`AttackResolverSourceTests.cs`](../Assets/Scripts/Editor/Tests/AttackResolverSourceTests.cs).
	Both assert enemy-curse-only attack summation. The Batch3 copy is weaker and mutates the global
	`GameEventStorage.curseCardTypeID` without restoring it. Round 1 removes the Batch3 copy and keeps
	the standalone AttackResolverSource test, which uses an explicit term card type and includes
	other-curse and own-curse distractors. The other three Batch3 tests stay.

### Overlaps deliberately kept

- `HeadlessCombatRigParityTests` and `HeadlessCombatTestFixtureParityTests` each have four
	`PutToBottom_*` tests with matching scenarios. They pin two independent mirror helpers
	(`HeadlessCombatRig` and `HeadlessCombatTestFixture`), both of which now call production
	`CombatManager.ResolveGravePlacement`; they are not accidental copy-paste duplicates. No test is
	removed in round 1.
- `CombatFlowTests.PutRevealedCardToBottom_MovesCardToIndexZero` is a weaker subset of the fixture
	parity no-start-card case. Kept for now; candidate for a later merge into the fixture-primitive
	group.
- `Batch3ResolverTermTests.GraveyardFriendlyCount_CountsFriendlyOnlyBelowStartCard` overlaps
	`AttackResolverSourceTests.GraveyardFriendlyCount_CountsFriendlyCardsBelowStartCard`, but the
	Batch3 version adds enemy and live-zone distractors. Kept for now.
- `DeckSlotMeterTests.NullCounter_LegacyBehavior_NoThrow` and the same-named test in
	`UpgradeCapMeterTests` cover different meters. The near-identical pairs in
	`TransferStatusEffectEffectTests`, `DeathAbortPlaybackTests`, `EnemyDamagingTargetFilterTests`
	and `StatusEffectTests` cover opposite sides or branches. None is a duplicate.

### Deferred (not removed in round 1)

- Selector suites (`BuryStageSelectorTests`, `ExileEffectSelectorTests`,
	`ReviveEffectSelectorTests`): no prefab sets `useTargetSelector: 1`; the tests opt in manually.
	These pin an inactive, opt-in migration path. Remove only after the selector direction is decided.
- `LogicPhaseSyncContractTests.DelayMyCards_DeferredReorder_PositiveControls` and
	`PassiveCardTests.DelayMyCards_SkipsPassives`: `DelayMyCards`/`DelayTheirCards` have no prefab
	binding or production caller, but `AGENTS.md` still documents Delay as a mechanic. Hold pending
	a product decision.
- Thin helper-only tests such as `ThroneZoneTests.IsCardInThroneZone_ChecksZoneMembership` and
	`OpponentStrengthPlannerTests.ExpectedWinRate_MatchesTheEloTable` exercise helpers with no
	production caller. They are API cleanup candidates, not clearly obsolete behavior contracts.

## Validation

- Removed 35 tests: 34 obsolete-contract tests and one definite duplicate. This is 32 tests
	removed from seven test files plus three tests from deleting
	`Assets/Scripts/Editor/Tests/ShopRarityWeightSOTests.cs` (and its `.meta`).
- Removed `ShopRarityWeightSO.GetOddsPercents`; source search finds no remaining references to
	that helper or to `ShopRarityWeightSOTests`.
- The duplicate's remaining copy is `AttackResolverSourceTests.EnemyNegativeTotal_SumsEnemyCurseAttack`;
	no other test carries that name.
- No EditMode or PlayMode run was executed for this cleanup. The result was checked statically:
	edited source files use CRLF and tab indentation, and the removed method bodies were inspected
	before deletion. No claim is made about compilation or a green test run.

## Round 1 result

- 35 tests removed across the seven edited test files and the deleted
	`ShopRarityWeightSOTests.cs`: 1 file and its `.meta` removed, plus the dead
	`ShopRarityWeightSO.GetOddsPercents` helper.
- Current test tree count at validation: 130 C# test files and 1,118 `[Test]`/`[UnityTest]`
	attributes. This includes tests added concurrently by another session after the audit baseline
	(`CardSelectorHardeningTests.cs`, 5 tests; `CardSelectorMigrationTests.cs`, 7 tests). Baseline
	129 files / 1,141 tests − 1 file / 35 tests + 2 files / 12 tests = 130 files / 1,118 tests.
- The tree count is a moving snapshot: parallel sessions continued editing tests during closeout
	(a later count saw 1,120 attributes). Those further edits are outside this cleanup's 35-test
	deletion.
- Deferred selector, Delay and helper-only candidates were left untouched.
