using System;
using System.Collections.Generic;
using System.Linq;
using DefaultNamespace;
using NUnit.Framework;
using UnityEngine;

/// <summary>
/// EditMode regression coverage for the selector hardening pass: WithTag entries fail closed on
/// null/empty tag lists while ordinary entries keep wildcard semantics, and the Rift override
/// restores its temporary typeID filter after the selector-mode path.
/// </summary>
public class CardSelectorHardeningTests : HeadlessCombatTestFixture
{
	private static CardSelector OpenSpec()
	{
		return new CardSelector
		{
			side = CardSelector.SelectorSide.Both,
			zone = CardSelector.SelectorZone.Anywhere,
			minionMode = CardSelector.SelectorMinion.Any,
			excludeSelf = false,
			excludeNeutral = true,
			excludePassive = false,
			excludeBottomSlot = false,
			excludeTopSlot = false,
			includeRevealZone = false
		};
	}

	private static void SetTags(GameObject card, params EnumStorage.Tag[] tags)
	{
		card.GetComponent<CardScript>().myTags = new List<EnumStorage.Tag>(tags);
	}

	[Test]
	public void Solver_RequireTagMatch_FailsClosed_ForNullOrEmpty_AndCloneCopiesState()
	{
		var source = CreateCard(true, "Source").GetComponent<CardScript>();
		var tagged = CreateCard(true, "Tagged");
		SetTags(tagged, EnumStorage.Tag.DeathRattle);
		var plain = CreateCard(true, "Plain");
		CombatManager.combinedDeckZone = new List<GameObject> { tagged, plain };
		var spec = OpenSpec();
		spec.requireTagMatch = true;

		int startIndex;
		spec.tagFilter = null;
		Assert.AreEqual(0, CardSelectorSolver.Select(CombatManager.combinedDeckZone, source, spec, out startIndex).Count,
			"WithTag semantics: null tagFilter matches nothing");

		spec.tagFilter = new List<EnumStorage.Tag>();
		Assert.AreEqual(0, CardSelectorSolver.Select(CombatManager.combinedDeckZone, source, spec, out startIndex).Count,
			"WithTag semantics: an empty tagFilter matches nothing");

		spec.requireTagMatch = false;
		Assert.AreEqual(2, CardSelectorSolver.Select(CombatManager.combinedDeckZone, source, spec, out startIndex).Count,
			"ordinary selector entries treat null/empty tagFilter as no tag filter");

		spec.tagFilter.Add(EnumStorage.Tag.DeathRattle);
		spec.requireTagMatch = true;
		var matched = CardSelectorSolver.Select(CombatManager.combinedDeckZone, source, spec, out startIndex);
		CollectionAssert.AreEqual(new[] { tagged }, matched, "WithTag with a real tag matches only tagged cards");

		var clone = spec.Clone();
		Assert.IsTrue(clone.requireTagMatch, "Clone must carry the runtime-only WithTag marker");
		clone.requireTagMatch = false;
		clone.tagFilter.Add(EnumStorage.Tag.Linger);
		Assert.IsTrue(spec.requireTagMatch, "Clone must not alias requireTagMatch");
		Assert.AreEqual(1, spec.tagFilter.Count, "Clone must deep-copy tagFilter");
	}

	[Test]
	public void BuryWithTagEntries_NullOrEmptyFilterFizzles_NonNullFilterBuries()
	{
		var source = CreateCard(true, "BurySource");
		var effect = CreateEffect<BuryEffect>(source);
		effect.useTargetSelector = true;
		var bottom = CreateCard(true, "Bottom");
		var friendly = CreateCard(true, "FriendlyTagged");
		var enemy = CreateCard(false, "EnemyTagged");
		var start = CreateStartCard();
		var untagged = CreateCard(true, "UntaggedLive");
		SetTags(friendly, EnumStorage.Tag.DeathRattle);
		SetTags(enemy, EnumStorage.Tag.DeathRattle);
		// Bury reaches only the live deck above the Start Card; keep tagged candidates above it.
		var initialDeck = new[] { bottom, start, friendly, enemy, untagged };
		var calls = new Action[]
		{
			() => effect.BuryCardsWithTag(1),
			() => effect.BuryMyCardsWithTag(1),
			() => effect.BuryTheirCardsWithTag(1)
		};
		var expected = new[]
		{
			new[] { friendly, enemy },
			new[] { friendly },
			new[] { enemy }
		};

		for (var i = 0; i < calls.Length; i++)
		{
			effect.targetSelector.tagFilter = null;
			CombatManager.combinedDeckZone = new List<GameObject>(initialDeck);
			calls[i]();
			Assert.AreEqual(5, CombatManager.combinedDeckZone.Count, "null filter must fizzle for " + i);
			CollectionAssert.AreEqual(initialDeck, CombatManager.combinedDeckZone, "null filter must not move cards for " + i);

			effect.targetSelector.tagFilter = new List<EnumStorage.Tag>();
			calls[i]();
			Assert.AreEqual(5, CombatManager.combinedDeckZone.Count, "empty filter must fizzle for " + i);
			CollectionAssert.AreEqual(initialDeck, CombatManager.combinedDeckZone, "empty filter must not move cards for " + i);

			effect.targetSelector.tagFilter = new List<EnumStorage.Tag> { EnumStorage.Tag.DeathRattle };
			calls[i]();
			Assert.AreEqual(5, CombatManager.combinedDeckZone.Count, "a real tag filter must still bury for " + i);
			Assert.IsTrue(expected[i].Contains(CombatManager.combinedDeckZone[0]),
				"buried card must be the expected tagged side for entry " + i);
		}
	}

	[Test]
	public void StageWithTagEntries_NullOrEmptyFilterFizzles_NonNullFilterStages()
	{
		var source = CreateCard(true, "StageSource");
		var effect = CreateEffect<StageEffect>(source);
		effect.useTargetSelector = true;
		var friendly = CreateCard(true, "FriendlyTagged");
		var enemy = CreateCard(false, "EnemyTagged");
		var start = CreateStartCard();
		var untagged = CreateCard(true, "UntaggedLive");
		var top = CreateCard(true, "TopFiller");
		SetTags(friendly, EnumStorage.Tag.DeathRattle);
		SetTags(enemy, EnumStorage.Tag.DeathRattle);
		// Stage cannot reach cards below the Start Card; keep both tagged candidates above it.
		var initialDeck = new[] { start, friendly, enemy, untagged, top };
		var calls = new Action[]
		{
			() => effect.StageCardsWithTag(1),
			() => effect.StageMyCardsWithTag(1),
			() => effect.StageTheirCardsWithTag(1)
		};
		var expected = new[]
		{
			new[] { friendly, enemy },
			new[] { friendly },
			new[] { enemy }
		};

		for (var i = 0; i < calls.Length; i++)
		{
			effect.targetSelector.tagFilter = null;
			CombatManager.combinedDeckZone = new List<GameObject>(initialDeck);
			calls[i]();
			Assert.AreEqual(5, CombatManager.combinedDeckZone.Count, "null filter must fizzle for " + i);
			CollectionAssert.AreEqual(initialDeck, CombatManager.combinedDeckZone, "null filter must not move cards for " + i);

			effect.targetSelector.tagFilter = new List<EnumStorage.Tag>();
			calls[i]();
			Assert.AreEqual(5, CombatManager.combinedDeckZone.Count, "empty filter must fizzle for " + i);
			CollectionAssert.AreEqual(initialDeck, CombatManager.combinedDeckZone, "empty filter must not move cards for " + i);

			effect.targetSelector.tagFilter = new List<EnumStorage.Tag> { EnumStorage.Tag.DeathRattle };
			calls[i]();
			Assert.AreEqual(5, CombatManager.combinedDeckZone.Count, "a real tag filter must still stage for " + i);
			var topCard = CombatManager.combinedDeckZone[^1];
			Assert.IsTrue(expected[i].Contains(topCard), "staged card must be the expected tagged side for entry " + i);
		}
	}

	[Test]
	public void ExileWithTagEntries_NullOrEmptyFilterFizzles_NonNullFilterExiles()
	{
		var source = CreateCard(true, "ExileSource");
		var effect = CreateEffect<ExileEffect>(source);
		effect.useTargetSelector = true;
		var friendly = CreateCard(true, "FriendlyTagged");
		var enemy = CreateCard(false, "EnemyTagged");
		var untagged = CreateCard(true, "Untagged");
		var start = CreateStartCard();
		SetTags(friendly, EnumStorage.Tag.DeathRattle);
		SetTags(enemy, EnumStorage.Tag.DeathRattle);
		var initialDeck = new[] { friendly, enemy, untagged, start };
		var calls = new Action[]
		{
			() => effect.ExileCardsWithTag(1),
			() => effect.ExileMyCardsWithTag(1),
			() => effect.ExileTheirCardsWithTag(1)
		};
		var expected = new[]
		{
			new[] { friendly, enemy },
			new[] { friendly },
			new[] { enemy }
		};

		for (var i = 0; i < calls.Length; i++)
		{
			effect.targetSelector.tagFilter = null;
			CombatManager.combinedDeckZone = new List<GameObject>(initialDeck);
			calls[i]();
			Assert.AreEqual(4, CombatManager.combinedDeckZone.Count, "null filter must fizzle for " + i);
			CollectionAssert.AreEqual(initialDeck, CombatManager.combinedDeckZone, "null filter must not exile cards for " + i);

			effect.targetSelector.tagFilter = new List<EnumStorage.Tag>();
			calls[i]();
			Assert.AreEqual(4, CombatManager.combinedDeckZone.Count, "empty filter must fizzle for " + i);
			CollectionAssert.AreEqual(initialDeck, CombatManager.combinedDeckZone, "empty filter must not exile cards for " + i);

			effect.targetSelector.tagFilter = new List<EnumStorage.Tag> { EnumStorage.Tag.DeathRattle };
			calls[i]();
			Assert.AreEqual(3, CombatManager.combinedDeckZone.Count, "a real tag filter must still exile for " + i);
			var removed = initialDeck.Where(card => !CombatManager.combinedDeckZone.Contains(card)).ToList();
			Assert.AreEqual(1, removed.Count, "exactly one card is exiled for " + i);
			Assert.IsTrue(expected[i].Contains(removed[0]), "exiled card must be the expected tagged side for entry " + i);
		}
	}

	[Test]
	public void ReviveWithTagEntries_NullOrEmptyFilterFizzles_NonNullFilterRevives()
	{
		var source = CreateCard(true, "ReviveSource");
		var effect = CreateEffect<ReviveEffect>(source);
		effect.useTargetSelector = true;
		var friendly = CreateCard(true, "FriendlyTagged");
		var enemy = CreateCard(false, "EnemyTagged");
		var start = CreateStartCard();
		var live = CreateCard(true, "LiveUntagged");
		SetTags(friendly, EnumStorage.Tag.DeathRattle);
		SetTags(enemy, EnumStorage.Tag.DeathRattle);
		var initialDeck = new[] { friendly, enemy, start, live };
		var calls = new Action[]
		{
			() => effect.ReviveMyCardsWithTag(1),
			() => effect.ReviveTheirCardsWithTag(1)
		};
		var expected = new[] { friendly, enemy };

		for (var i = 0; i < calls.Length; i++)
		{
			effect.targetSelector.tagFilter = null;
			CombatManager.combinedDeckZone = new List<GameObject>(initialDeck);
			CombatManager.lastCardRevived = null;
			calls[i]();
			Assert.AreEqual(4, CombatManager.combinedDeckZone.Count, "null filter must fizzle for " + i);
			Assert.IsNull(CombatManager.lastCardRevived, "null filter must not revive for " + i);
			CollectionAssert.AreEqual(initialDeck, CombatManager.combinedDeckZone, "null filter must not move cards for " + i);

			effect.targetSelector.tagFilter = new List<EnumStorage.Tag>();
			CombatManager.lastCardRevived = null;
			calls[i]();
			Assert.AreEqual(4, CombatManager.combinedDeckZone.Count, "empty filter must fizzle for " + i);
			Assert.IsNull(CombatManager.lastCardRevived, "empty filter must not revive for " + i);
			CollectionAssert.AreEqual(initialDeck, CombatManager.combinedDeckZone, "empty filter must not move cards for " + i);

			effect.targetSelector.tagFilter = new List<EnumStorage.Tag> { EnumStorage.Tag.DeathRattle };
			CombatManager.lastCardRevived = null;
			calls[i]();
			Assert.AreEqual(4, CombatManager.combinedDeckZone.Count, "a real tag filter must still revive for " + i);
			Assert.AreSame(expected[i].GetComponent<CardScript>(), CombatManager.lastCardRevived,
				"revived card must be the expected tagged side for entry " + i);
			Assert.AreSame(expected[i], CombatManager.combinedDeckZone[^1], "revived card lands on top for " + i);
		}

		// An ordinary entry must ignore the serialized tag list even after WithTag used it.
		effect.targetSelector.tagFilter = new List<EnumStorage.Tag> { EnumStorage.Tag.DeathRattle };
		var plain = CreateCard(true, "UntaggedOwner");
		CombatManager.combinedDeckZone = new List<GameObject> { plain, CreateStartCard() };
		CombatManager.lastCardRevived = null;
		effect.ReviveMyCards(1);
		Assert.AreSame(plain.GetComponent<CardScript>(), CombatManager.lastCardRevived,
			"ReviveMyCards without tags keeps ordinary wildcard semantics");
		CollectionAssert.AreEqual(new[] { EnumStorage.Tag.DeathRattle }, effect.targetSelector.tagFilter,
			"ordinary entry must clear only the working spec's tagFilter, not the serialized spec");
	}

	[TestCase(true)]
	[TestCase(false)]
	public void RiftOverride_RestoresTypeIDFilter_AfterEnemyCurseRevive(bool useSelector)
	{
		var friendly = CreateCard(true, "FriendlyRift", "RIFT");
		var enemyCurse = CreateCard(false, "EnemyCurse", "JU_ON");
		var start = CreateStartCard();
		CombatManager.combinedDeckZone = new List<GameObject> { friendly, enemyCurse, start };
		ValueTrackerManager.riftOverrideOwnerThisRoundRef.value = 1;
		GameEventStorage.curseCardTypeID.value = "JU_ON";
		var source = CreateCard(true, "RiftSource", "RIFT");
		var effect = CreateEffect<RiftOverrideAwareReviveEffect>(source);
		effect.useTargetSelector = useSelector;
		if (useSelector) effect.targetSelector.typeIDFilter = "RIFT";
		else effect.typeIDFilter = "RIFT";

		CombatManager.lastCardRevived = null;
		effect.FriendRiftRevealOrOverride();
		Assert.AreSame(enemyCurse.GetComponent<CardScript>(), CombatManager.lastCardRevived,
			"armed override revives the enemy curse");
		if (useSelector)
		{
			Assert.IsNull(effect.SelectorTypeIDOverride, "selector override must be cleared after the revive");
			Assert.AreEqual("RIFT", effect.targetSelector.typeIDFilter, "serialized selector filter must not be mutated");
		}
		else
		{
			Assert.AreEqual("RIFT", effect.typeIDFilter, "legacy typeIDFilter must be restored after the revive");
		}

		ValueTrackerManager.riftOverrideOwnerThisRoundRef.value = 0;
		CombatManager.lastCardRevived = null;
		effect.FriendRiftRevealOrOverride();
		Assert.AreSame(friendly.GetComponent<CardScript>(), CombatManager.lastCardRevived,
			"after the flag clears, the restored filter must select the friendly RIFT instead of leaking JU_ON");
		if (useSelector)
		{
			Assert.IsNull(effect.SelectorTypeIDOverride, "selector override must stay cleared on the non-override path");
			Assert.AreEqual("RIFT", effect.targetSelector.typeIDFilter);
		}
		else
		{
			Assert.AreEqual("RIFT", effect.typeIDFilter);
		}
	}
}
