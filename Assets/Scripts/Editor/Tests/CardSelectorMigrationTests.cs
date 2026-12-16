using System.Collections.Generic;
using System.Linq;
using DefaultNamespace;
using DefaultNamespace.SOScripts;
using NUnit.Framework;

/// <summary>
/// EditMode coverage for the legacy-to-selector migration analyzer. The analyzer must only
/// propose migrations that preserve legacy entry semantics, and must flag ambiguous mixed
/// bindings instead of silently picking one legacy field.
/// </summary>
public class CardSelectorMigrationTests : HeadlessCombatTestFixture
{
	private static string Errors(CardSelectorMigrationResult result)
	{
		return string.Join("; ", result.Errors);
	}

	[Test]
	public void Analyze_BuryTagEntry_MapsLegacyTagAndCopiesIt()
	{
		var source = CreateCard(true, "BuryMigrationSource");
		var effect = CreateEffect<BuryEffect>(source);
		effect.tagsToCheck = new List<EnumStorage.Tag> { EnumStorage.Tag.DeathRattle };
		effect.excludeSelf = false;
		effect.creatureFilter = EffectScript.EffectCreatureFilter.Creature;

		var result = CardSelectorMigration.Analyze(effect, new[] { "BuryEffect.BuryMyCardsWithTag(Int32)" });

		Assert.IsTrue(result.IsSelectorFamily);
		Assert.IsFalse(result.AlreadySelector);
		Assert.IsTrue(result.IsMigratable, Errors(result));
		CollectionAssert.AreEqual(new[] { "BuryMyCardsWithTag" }, result.BoundMethods);
		CollectionAssert.AreEqual(new[] { "BuryMyCardsWithTag" }, result.SelectorEntries);
		Assert.IsNotNull(result.Spec);
		Assert.AreEqual(CardSelector.SelectorZone.DeckSide, result.Spec.zone);
		Assert.AreEqual(CardSelector.SelectorMinion.Exclude, result.Spec.minionMode);
		Assert.IsTrue(result.Spec.excludeBottomSlot);
		Assert.IsFalse(result.Spec.excludeTopSlot);
		Assert.IsFalse(result.Spec.includeRevealZone);
		Assert.IsTrue(result.Spec.excludeNeutral);
		Assert.IsFalse(result.Spec.excludeSelf);
		Assert.AreEqual(EffectScript.EffectCreatureFilter.Any, result.Spec.creatureFilter,
			"tag entries force the Any creature bucket at runtime");
		CollectionAssert.AreEqual(new[] { EnumStorage.Tag.DeathRattle }, result.Spec.tagFilter);
		effect.tagsToCheck.Add(EnumStorage.Tag.Linger);
		Assert.AreEqual(1, result.Spec.tagFilter.Count, "the spec must own a copy of the legacy tag list");
		Assert.IsFalse(result.Spec.requireTagMatch, "runtime-only marker must not leak into the serialized spec");

		var alias = CardSelectorMigration.Analyze(effect, new[]
		{
			"BuryMyCards_CountBasedOnFriendlyBuried(Int32)", "BuryMyCards"
		});
		Assert.IsTrue(alias.IsMigratable, Errors(alias));
		CollectionAssert.AreEqual(new[] { "BuryMyCards" }, alias.SelectorEntries, "alias maps to its real entry");
		CollectionAssert.Contains(alias.BoundMethods, "BuryMyCards_CountBasedOnFriendlyBuried");
		Assert.IsTrue(alias.Spec.excludeNeutral);
	}

	[Test]
	public void Analyze_BuryAttackPicker_MapsSideAndCreatureFilter()
	{
		var effect = CreateEffect<BuryEffect>(CreateCard(true, "BuryPickerSource"));
		effect.targetFriendly = false;
		effect.creatureFilter = EffectScript.EffectCreatureFilter.Creature;
		effect.excludeSelf = true;

		var result = CardSelectorMigration.Analyze(effect, new[] { "BuryCardWithMaxAttack" });

		Assert.IsTrue(result.IsMigratable, Errors(result));
		Assert.AreEqual(CardSelector.SelectorSide.Enemy, result.Spec.side);
		Assert.AreEqual(EffectScript.EffectCreatureFilter.Creature, result.Spec.creatureFilter);
		Assert.IsTrue(result.Spec.excludeSelf);
		Assert.IsTrue(result.Spec.excludeBottomSlot);
	}

	[Test]
	public void Analyze_StageMixedEntries_FlagsCreatureFilterConflict()
	{
		var effect = CreateEffect<StageEffect>(CreateCard(true, "StageMigrationSource"));
		effect.creatureFilter = EffectScript.EffectCreatureFilter.Creature;
		effect.creatureOnly = false;

		var conflict = CardSelectorMigration.Analyze(effect, new[] { "StageMyCards", "StageCardWithMaxAttack" });
		Assert.IsTrue(conflict.IsSelectorFamily);
		Assert.IsFalse(conflict.IsMigratable);
		Assert.IsNotEmpty(conflict.Errors);
		StringAssert.Contains("Stage creatureFilter conflict", conflict.Errors[0]);

		effect.creatureOnly = true;
		effect.targetFriendly = false;
		var compatible = CardSelectorMigration.Analyze(effect, new[] { "StageMyCards", "StageCardWithMaxAttack" });
		Assert.IsTrue(compatible.IsMigratable, Errors(compatible));
		Assert.AreEqual(CardSelector.SelectorSide.Enemy, compatible.Spec.side);
		Assert.AreEqual(EffectScript.EffectCreatureFilter.Creature, compatible.Spec.creatureFilter);
		Assert.IsTrue(compatible.Spec.excludeTopSlot);
		Assert.IsFalse(compatible.Spec.excludeBottomSlot);
	}

	[Test]
	public void Analyze_StageTagEntry_MapsSingleLegacyTag()
	{
		var effect = CreateEffect<StageEffect>(CreateCard(true, "StageTagSource"));
		effect.tagToCheck = EnumStorage.Tag.Linger;
		effect.excludeSelf = false;

		var result = CardSelectorMigration.Analyze(effect, new[] { "StageMyCardsWithTag" });

		Assert.IsTrue(result.IsMigratable, Errors(result));
		CollectionAssert.AreEqual(new[] { EnumStorage.Tag.Linger }, result.Spec.tagFilter);
		Assert.AreEqual(CardSelector.SelectorZone.Anywhere, result.Spec.zone);
		Assert.AreEqual(EffectScript.EffectCreatureFilter.Any, result.Spec.creatureFilter);
		Assert.IsFalse(result.Spec.excludeSelf);
		Assert.IsTrue(result.Spec.excludeTopSlot);
		Assert.IsFalse(result.Spec.excludeBottomSlot);
	}

	[Test]
	public void Analyze_ExileTypeIdEntry_ValidatesLegacySourceAndMixedBindings()
	{
		var so = CreateScriptableObject<StringSO>();
		so.value = "RIFT";
		var effect = CreateEffect<ExileEffect>(CreateCard(true, "ExileMigrationSource"));
		effect.cardTypeIDSO = so;

		var single = CardSelectorMigration.Analyze(effect, new[] { "ExileMyCardsWithTypeID" });
		Assert.IsTrue(single.IsMigratable, Errors(single));
		Assert.AreEqual("RIFT", single.Spec.typeIDFilter);
		Assert.AreEqual(CardSelector.SelectorZone.Anywhere, single.Spec.zone);
		Assert.IsFalse(single.Spec.excludeSelf);
		Assert.AreEqual(CardSelector.SelectorMinion.Any, single.Spec.minionMode);
		Assert.IsTrue(single.Spec.excludeNeutral);
		Assert.IsFalse(single.Spec.excludeBottomSlot);
		Assert.IsFalse(single.Spec.excludeTopSlot);

		var mixed = CardSelectorMigration.Analyze(effect, new[] { "ExileMyCardsWithTypeID", "ExileMyCards" });
		Assert.IsFalse(mixed.IsMigratable);
		Assert.IsNotEmpty(mixed.Errors);
		StringAssert.Contains("typeIDFilter conflict", mixed.Errors[0]);

		so.value = "";
		var empty = CardSelectorMigration.Analyze(effect, new[] { "ExileMyCardsWithTypeID" });
		Assert.IsFalse(empty.IsMigratable);
		Assert.IsNotEmpty(empty.Errors);
		StringAssert.Contains("cardTypeIDSO.value is empty", empty.Errors[0]);

		effect.cardTypeIDSO = null;
		var missing = CardSelectorMigration.Analyze(effect, new[] { "ExileMyCardsWithTypeID" });
		Assert.IsFalse(missing.IsMigratable);
		Assert.IsNotEmpty(missing.Errors);
		StringAssert.Contains("no cardTypeIDSO", missing.Errors[0]);

		var tagEffect = CreateEffect<ExileEffect>(CreateCard(true, "ExileTagSource"));
		tagEffect.tagToCheck = EnumStorage.Tag.DeathRattle;
		var tag = CardSelectorMigration.Analyze(tagEffect, new[] { "ExileCardsWithTag" });
		Assert.IsTrue(tag.IsMigratable, Errors(tag));
		CollectionAssert.AreEqual(new[] { EnumStorage.Tag.DeathRattle }, tag.Spec.tagFilter);
	}

	[Test]
	public void Analyze_ReviveEntry_MapsLegacyFiltersAndCopiesTagList()
	{
		var effect = CreateEffect<ReviveEffect>(CreateCard(true, "ReviveMigrationSource"));
		effect.creatureFilter = ReviveEffect.CreatureFilter.Creature;
		effect.rarityFilter = ReviveEffect.ReviveRarityFilter.Rare;
		effect.sortBy = ReviveEffect.ReviveSortBy.MaxExtraAttackTimes;
		effect.typeIDFilter = "JU_ON";
		effect.onlyEnhanced = true;
		effect.excludeSelf = false;
		effect.tagsToCheck = new List<EnumStorage.Tag> { EnumStorage.Tag.DeathRattle };

		var result = CardSelectorMigration.Analyze(effect, new[] { "ReviveEffect.ReviveMyCardsWithTag(Int32)" });

		Assert.IsTrue(result.IsMigratable, Errors(result));
		Assert.AreEqual(CardSelector.SelectorZone.GraveSide, result.Spec.zone);
		Assert.AreEqual(CardSelector.SelectorSide.Friendly, result.Spec.side);
		Assert.AreEqual(CardSelector.SelectorMinion.Exclude, result.Spec.minionMode);
		Assert.IsTrue(result.Spec.excludeNeutral);
		Assert.IsTrue(result.Spec.excludePassive);
		Assert.IsFalse(result.Spec.excludeSelf);
		Assert.AreEqual(EffectScript.EffectCreatureFilter.Creature, result.Spec.creatureFilter);
		Assert.AreEqual(CardSelector.SelectorRarity.Rare, result.Spec.rarityFilter);
		Assert.AreEqual(CardSelector.SelectorSort.MaxExtraAttackTimes, result.Spec.sort);
		Assert.AreEqual("JU_ON", result.Spec.typeIDFilter);
		Assert.IsTrue(result.Spec.enhancedOnly);
		Assert.IsFalse(result.Spec.positiveAttackOnly);
		CollectionAssert.AreEqual(new[] { EnumStorage.Tag.DeathRattle }, result.Spec.tagFilter);
		effect.tagsToCheck.Add(EnumStorage.Tag.Linger);
		Assert.AreEqual(1, result.Spec.tagFilter.Count, "the spec must own a copy of the legacy tag list");

		var alias = CardSelectorMigration.Analyze(effect, new[] { "FriendRiftRevealOrOverride" });
		Assert.IsTrue(alias.IsMigratable, Errors(alias));
		CollectionAssert.AreEqual(new[] { "ReviveMyCards", "ReviveTheirCards" }, alias.SelectorEntries);
	}

	[Test]
	public void Analyze_AlreadySelectorUnsupportedAndNonSelector_DoNotProposeMigrations()
	{
		var bury = CreateEffect<BuryEffect>(CreateCard(true, "AlreadySelectorSource"));
		bury.useTargetSelector = true;
		var already = CardSelectorMigration.Analyze(bury, new[] { "BuryMyCards" });
		Assert.IsTrue(already.IsSelectorFamily);
		Assert.IsTrue(already.AlreadySelector);
		Assert.IsFalse(already.IsMigratable);
		Assert.IsNull(already.Spec);

		var stage = CreateEffect<StageEffect>(CreateCard(true, "StageNonSelectorSource"));
		var noSelector = CardSelectorMigration.Analyze(stage, new[] { "StageSelf" });
		Assert.IsTrue(noSelector.IsSelectorFamily);
		Assert.IsFalse(noSelector.IsMigratable);
		Assert.IsEmpty(noSelector.SelectorEntries);
		Assert.IsEmpty(noSelector.Errors);

		var unknown = CardSelectorMigration.Analyze(stage, new[] { "StageTotallyUnknownMethod" });
		Assert.IsFalse(unknown.IsMigratable);
		Assert.IsNotEmpty(unknown.Errors);
		StringAssert.Contains("Unsupported bound method", unknown.Errors[0]);

		var unsupported = CardSelectorMigration.Analyze(CreateEffect<HPAlterEffect>(CreateCard(true, "HpSource")),
			new[] { "HPAlterEffect.DecreaseMyHp" });
		Assert.IsFalse(unsupported.IsSelectorFamily);
		Assert.IsFalse(unsupported.IsMigratable);
		Assert.IsEmpty(unsupported.Errors);
	}

	[Test]
	public void DefaultScope_ExcludesArchiveAndTestFolders_ButKeepsProductionFolders()
	{
		Assert.IsTrue(CardSelectorMigrationTool.IsInDefaultScope(
			"Assets/Prefabs/Cards/4.0/0_Common/RIFT_SHEPHERD.prefab"));
		Assert.IsTrue(CardSelectorMigrationTool.IsInDefaultScope(
			"Assets/Prefabs/Cards/3.0 no cost (current)/Bury and buried/Bury/0_Common/GRAVE_PUNCH.prefab"));
		Assert.IsTrue(CardSelectorMigrationTool.IsInDefaultScope(
			"Assets/Prefabs/Cards/4.0/_Default cards/START.prefab"));
		Assert.IsTrue(CardSelectorMigrationTool.IsInDefaultScope(
			"Assets/Prefabs/Cards/3.0 no cost (current)/_UTILITY/IncreaseDeckSize.prefab"));
		Assert.IsTrue(CardSelectorMigrationTool.IsInDefaultScope(
			"Assets\\Prefabs\\Cards\\4.0\\1_Uncommon\\CURSE_SUMMONER.prefab"));

		Assert.IsFalse(CardSelectorMigrationTool.IsInDefaultScope(
			"Assets/Prefabs/Cards/_DEPRECATED/2.0 token cost/General/Birth Portal.prefab"));
		Assert.IsFalse(CardSelectorMigrationTool.IsInDefaultScope(
			"Assets/Prefabs/Cards/3.0 no cost (current)/_DONT INCLUDE/Token/RIFT.prefab"));
		Assert.IsFalse(CardSelectorMigrationTool.IsInDefaultScope(
			"Assets/Prefabs/Cards/3.0 no cost (current)/_DONT INCLUDE/_Recycle Bin/CURSE_THIRST_SUMMONER_OLD.prefab"));
		Assert.IsFalse(CardSelectorMigrationTool.IsInDefaultScope(
			"Assets/Prefabs/Cards/3.0 no cost (current)/_DONT INCLUDE/_Test Cards/SWITCH.prefab"));
		Assert.IsFalse(CardSelectorMigrationTool.IsInDefaultScope(
			"Assets/Prefabs/Cards/4.0/-1_Test/BURY.prefab"));
		Assert.IsFalse(CardSelectorMigrationTool.IsInDefaultScope(""));
	}
}
