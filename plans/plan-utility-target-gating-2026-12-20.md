# Utility Target Gating (2026-12-20)

> Status: implemented
> Evidence: 6a52b17b, 0b156282 (UtilityAvailability.cs + UtilityAvailabilityTests.cs)

## Problem

Default-open includes every Common. Two Common utility cards (`UTILITY_SLOT_U_1` 裂变 and
`UTILITY_WEIGHT_U` 深入) name the Uncommon rarity, but a brand-new account owns no Uncommon card.
The same dead-offer problem applies to other target-dependent utilities on every acquisition surface:
the compendium shows them unlocked, the utility pack can award them before their target group exists,
and graduation reads "unowned" without checking whether a card can actually be offered.

## Rule

- The threshold is `MetaConfigSO.utilityStableTargetMin` on
	`Assets/SORefs/OuterLoop/MetaConfig.asset`, default and asset value **5**; negative values behave
	as 0, and 0 disables the gate.
- A target-dependent utility is `RaritySlotU` (Uncommon), `RaritySlotR` (Rare), `RarityWeight`
	(every rarity with a positive multiplier), or `ReservedTag` (its tag). Other utility kinds are
	never gated.
- A stable target is an unlocked (Common or owned) card that is not a utility passive, not a start
	card, and carries none of the three system meter effects (`DeckSizeIncreaseEffect`,
	`UpgradeCapIncreaseEffect`, `HpMaxIncreaseEffect`).
- An owned target-dependent utility stays unlocked even if its target group later drops below the
	threshold. Unowned cards need every named group to meet the threshold.
- Same-pack completion counts: a pack containing a currently dormant utility is legal only if the
	targets unlocked by that pack make the utility meet its threshold. Pack generation retries if a
	draw falls short, and never removes a valid ordinary card to make room.

## Single Gate

`Assets/Scripts/Managers/UtilityAvailability.cs` owns the requirements, stable-target count,
configurable threshold, pending state and pack reachability. `MetaPoolProvider.Describe` maps the
prefab facts (`utilityKind`, `utilityValue2`-independent weights, `reservedTag`, meter/start
markers) onto `MetaCardRef`.

- **Outer loop**: `MetaRollService.Materialize`, `AvailableKinds`, `GoldLive` and
	`HasRemainingPackRewards` read `UtilityAvailability.IsPackRewardCandidate`; `Materialize` also
	excludes currently unlocked cards before pack reachability. `HasRemainingPackRewards` feeds
	`ShopSettleMode` graduation.
- **Default-open and shop**: `PlayerMetaCache.IsUnlocked` / `FilterPool` and
	`ShopBoardPipeline.ClassifyPools` (via an injected `utilityGate` predicate) both apply it.
- **Compendium**: locked entries show the existing locked well plus `待激活` and one line per unmet
	group, for example `✦✦卡 3/5` or `苏醒卡 3/5`. Pending entries cannot open the preview.
- **Shop odds**: `ShopManager.EffectiveShopPool` already feeds the displayed rarity odds, so the
	filter also applies there.

Initial real-pool result: 30 unlocked cards; 8 target-dependent utilities exist, of which 7 are
pending. `UTILITY_TAG_REVIVE` is live from six Common Revive cards; `UTILITY_TAG_AWAKEN` (3 Commons)
and `UTILITY_TAG_CURSE` (4 Commons) stay pending until their target count reaches 5. The first two
Common pending cards are the original bug (裂变 and 深入).

## Tests

- `UtilityAvailabilityTests`: threshold default/config/off, requirement mapping, stable-target
	exclusions, owned grandfathering, pack reachability, pack materialization, `HasRemainingPackRewards` /
	`AvailableKinds` / `GoldLive`, and a real `ShopPoolRef` initial-state sample over both pack sizes.
- `CompendiumTests`: updated default-open count (30), pending hint layout/interaction, threshold
	crossing, grandfathering, and page refresh after target progress changes.
- `ShopUnlockFilterTests`: dormant Common utility filtered at 0 and 4 targets, released at 5.
- `ShopBoardPipelineTests`: injected utility gate drops a dormant passive but never a combat card.

## Out Of Scope / Follow-Up

- **Fixed 2026-12-20 (follow-up)**: `MetaRollService.Materialize` previously included unowned
	Commons in packs because it equated "not in owned" with "locked", while default-open Commons never
	enter `owned`. `UtilityAvailability.IsPackRewardCandidate` now requires `!IsUnlocked` and live
	targets, and excludes Commons unless already unlocked; `Materialize` skips every unlocked or
	Common card. `HasUnowned` / `CanOffer` were renamed to
	`HasRemainingPackRewards` / `IsPackRewardCandidate` so reward candidacy is not mistaken for
	ownership or target gating. Clean saves keep `owned` at 81 non-Commons; after those are owned,
	all 32 Commons are unlocked by rule and no reward remains. Legacy Commons accidentally stored in
	`owned` stay harmless claim rows and are not migrated.
- The server catalog is not gated by this change; the outer loop roll is client-side today.
