using System.Collections.Generic;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// P2 pipeline tests (plan-infinity-detection §4): attribution tri-run, ddmin minimization and
/// the combo-library entry. Runs entirely through RunBudgetSim, so these tests exercise the same
/// path the batch scan (P5) and the runtime attribution hook (P2 wiring) will use.
/// Specimens: the synthetic TEST_LOOP_HUB pair for "loops" (plan-infinity-specimen-synthetic
/// 2026-09-21, option 2B — ungated and damage-free, so no future production gate can starve the
/// positive control again), the 09-13 ring for "no longer loops" (§6/§19.4), and a single JU_ON
/// enemy deck — the reachable maximum curse count (§17) — for the non-looping opponent side.
/// PairOnly has no test: §7.1 records that no cross-side-only specimen is currently known, and
/// inventing one would be testing a fiction.
/// </summary>
public class InfinityPipelineTests
{
	private const string DeckFolder = "Assets/SORefs/Decks/test decks/chain tests/4.0";
	private const string JuOnPrefabPath = "Assets/Prefabs/Cards/3.0 no cost (current)/_DONT INCLUDE/Token/JU_ON.prefab";
	private const string BurialPath = "Assets/Prefabs/Cards/4.0/1_Uncommon/RELIC_CHAIN_BURIAL.prefab";
	private const string GrantPath = "Assets/Prefabs/Cards/4.0/1_Uncommon/DEATHBED_GRANT.prefab";
	private const string SkeletonPath = "Assets/Prefabs/Cards/4.0/0_Common/SOLDIER_SKELETON_4.0.prefab";
	private const string UtilityIncomePath = "Assets/Prefabs/Cards/4.0/0_Common/UTILITY_INCOME_1.prefab";
	private const string UtilitySlotPath = "Assets/Prefabs/Cards/4.0/1_Uncommon/UTILITY_SLOT_U_2.prefab";

	private static readonly int[] Seeds = { 4242, 7 };

	/// <summary>
	/// Keep the minimizer cheap: every predicate evaluation is a full combat per seed, and the
	/// 1e8-HP dummy would otherwise push each run to the 1500-reveal cap. The arrangement trip
	/// lands around reveal 7-19, so a 300 cap is far past the signal.
	/// </summary>
	private static RunBudgetSim.Options FastOptions()
	{
		var options = new RunBudgetSim.Options();
		options.GuardTotal = 300;
		return options;
	}

	private readonly List<Object> _tempObjects = new List<Object>();

	/// <summary>Preview scene for runtime-built cards; see SetUp for why the active scene is off-limits.</summary>
	private Scene _cardScene;

	[SetUp]
	public void SetUp()
	{
		// Runtime-built cards must live outside the active scene: creating them in GameScene
		// marks it dirty, and a dirty scene makes the next Test Runner run hit the save modal
		// (same reason HeadlessCombatRig builds everything in a preview scene).
		_cardScene = EditorSceneManager.NewPreviewScene();
	}

	[TearDown]
	public void TearDown()
	{
		foreach (var obj in _tempObjects)
		{
			if (obj != null) Object.DestroyImmediate(obj);
		}
		_tempObjects.Clear();
		if (_cardScene.IsValid()) EditorSceneManager.ClosePreviewScene(_cardScene);
	}


	[Test]
	public void Attribution_EnemyDeckLoopsAlone_IsFlagged()
	{
		var specimen = LoadSampleDeck("test infinite loop");
		var result = InfinityAttribution.Attribute(specimen, specimen, seed: 4242, options: FastOptions());

		Debug.Log("[P2] " + result);

		Assert.AreEqual(InfinityResponsibility.EnemyDeck, result.Responsibility,
			"the enemy deck loops on its own against the dummy: " + result.Explain());
		Assert.IsTrue(result.ShouldFlagEnemy, "an enemy-side combo is the only flaggable verdict");
		Assert.IsNotNull(result.EnemyVsDummy, "step-1 evidence must be kept");
		Assert.IsNull(result.PairReplay, "the tri-run must stop at the first conclusive step");
	}

	[Test]
	public void Attribution_OwnerDeckLoopsAlone_FlagsNothing()
	{
		var specimen = LoadSampleDeck("test infinite loop");
		var singleCurseEnemy = BuildSingleCurseDeck();
		var result = InfinityAttribution.Attribute(specimen, singleCurseEnemy, seed: 4242, options: FastOptions());

		Debug.Log("[P2] " + result);

		Assert.AreEqual(InfinityResponsibility.OwnerDeck, result.Responsibility,
			"the player-side combo triggers with an innocent enemy: " + result.Explain());
		Assert.IsFalse(result.ShouldFlagEnemy,
			"§1.2/§9: the player side is allowed — nothing may be flagged for serving");
		Assert.IsTrue(result.HasOneSidedCombo, "the owner-side core still belongs in the library");
	}

	[Test]
	public void Attribution_TwoInertSides_ReportsNone()
	{
		var inert = BuildSingleCurseDeck();
		var result = InfinityAttribution.Attribute(inert, inert, seed: 4242, options: FastOptions());

		Assert.AreEqual(InfinityResponsibility.None, result.Responsibility,
			"nothing loops here, so attribution must not invent a culprit: " + result.Explain());
		Assert.IsFalse(result.ShouldFlagEnemy);
	}


	[Test]
	public void Minimize_LoopingSpecimen_KeepsBothComboCards()
	{
		var specimen = LoadSampleDeck("test infinite loop");
		var result = ComboMinimizer.Minimize(specimen, Seeds, dummySize: 3, dummyHp: 100000000, options: FastOptions());

		Debug.Log("[P2] minimize specimen -> " + result.CardIds() + " runs=" + result.RunsPerformed
			+ " oneMinimal=" + result.IsOneMinimal + " stable=" + result.MultiSeedStable);

		Assert.IsTrue(result.MultiSeedStable, "the full deck must loop on every seed before minimizing");
		Assert.AreEqual(2, result.Cards.Count,
			"a single hub cannot revive anything (excludeSelf), so the minimum is both copies: " + result.CardIds());
		Assert.IsTrue(result.IsOneMinimal, "removing either copy must break the loop: " + result.CardIds());
		Assert.IsFalse(result.Truncated, "the budget must be ample for a two-card deck");
		Assert.AreEqual("TEST_LOOP_HUB", result.Cards[0].GetComponent<CardScript>().cardTypeID,
			"the minimal pair is two copies of the hub card: " + result.CardIds());
		Assert.AreEqual("TEST_LOOP_HUB", result.Cards[1].GetComponent<CardScript>().cardTypeID,
			"the minimal pair is two copies of the hub card: " + result.CardIds());
	}

	[Test]
	public void Minimize_NonLoopingRing_IsNotIngested()
	{
		var ring = BuildRingDeck();
		var result = ComboMinimizer.Minimize(ring, Seeds, dummySize: 3, dummyHp: 100000000, options: FastOptions());

		Assert.IsFalse(result.MultiSeedStable,
			"§4: a deck that does not loop must never produce a combo entry");
		Assert.IsFalse(result.IsOneMinimal, "nothing was minimized");
	}

	[Test]
	public void Minimize_StripsUtilityPassives_AndReverifiesTheRemainder()
	{
		// A real deck's shape: the hub pair plus utility passives. ddmin measures the ARRANGEMENT,
		// and a passive changes it without doing anything, so a "1-minimal" set can keep one for
		// structural reasons — measured on decks 110/111, where ddmin kept two (2026-09-19). Those
		// must not reach a combo key: the key is a containment test, so a passive inside it would
		// hide every variant that runs the same loop with a different passive.
		var cards = new List<GameObject>();
		var specimen = LoadSampleDeck("test infinite loop");
		foreach (var card in specimen.deck) cards.Add(card);
		foreach (var path in new[] { UtilityIncomePath, UtilitySlotPath })
		{
			var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
			Assert.IsNotNull(prefab, "utility prefab missing: " + path);
			cards.Add(prefab);
		}

		var result = ComboMinimizer.Minimize(NewDeck("specimen+passives", cards), Seeds,
			dummySize: 3, dummyHp: 100000000, options: FastOptions());
		Debug.Log("[P2] minimize specimen+passives -> " + result.CardIds()
			+ " stripped=" + result.StrippedIds() + " verified=" + result.StripVerified);

		// What matters is the END STATE: a combo key must never contain a utility passive, whether
		// ddmin dropped it (small decks — it can, since the pair loops alone) or the strip did
		// (large decks, where removing a passive breaks the trip — decks 110/111 in the field).
		Assert.AreEqual(2, result.Cards.Count, "the adopted minimum is the two combo cards: " + result.CardIds());
		Assert.IsTrue(result.IsOneMinimal, "1-minimality holds on the adopted set");
		Assert.IsFalse(result.CardIds().Contains("UTILITY_"), "no utility passive may survive: " + result.CardIds());
		if (result.StrippedCards.Count > 0)
		{
			Assert.IsTrue(result.StripVerified,
				"a stripped set is adopted only after re-verifying that it still loops: " + result.StrippedIds());
		}

		// The adopted set is what the combo key is built from, so the payload must explain itself
		// whenever the strip (not ddmin) did the removal.
		var attribution = new InfinityAttributionResult
		{
			OwnerDeckName = "test", EnemyDeckName = "specimen+passives", Seed = Seeds[0],
			Responsibility = InfinityResponsibility.EnemyDeck, EnemyVsDummy = new BudgetTripReport(),
		};
		var report = LoopReportBuilder.Build(attribution, result, Seeds, attribution.EnemyVsDummy);
		Assert.AreEqual(2, report.mySide.Length);
		Assert.IsFalse(string.Join(",", report.mySide).Contains("UTILITY_"));
		if (result.StrippedCards.Count > 0)
		{
			StringAssert.Contains("stripped utility passive", report.stripNote);
			StringAssert.Contains("re-verified", report.stripNote);
		}
	}


	[Test]
	public void Minimize_NullOrEmptySeeds_Throws()
	{
		var lethal = LoadSampleDeck("lethal infinite test");
		Assert.Throws<System.ArgumentException>(
			() => ComboMinimizer.Minimize(lethal, null, dummySize: 3, dummyHp: 100, options: FastOptions()),
			"null seeds must be refused: the old { 0 } fallback hit the seed-0 sentinel (no override), so the combat seed derived from UnityEngine.Random via Rng.RunSeed and the multi-seed predicate was nondeterministic");
		Assert.Throws<System.ArgumentException>(
			() => ComboMinimizer.Minimize(lethal, new List<int>(), dummySize: 3, dummyHp: 100, options: FastOptions()),
			"an empty seed list must be refused for the same reason");
	}

	[Test]
	public void Minimize_MaxRuns_IsHardCapOnIndividualSimExecutions()
	{
		// Two seeds per predicate used to overshoot maxRuns mid-predicate (runs checked only between
		// predicates). With maxRuns = 3 and 2 seeds, at most 3 individual RunVsDummy runs may execute.
		var specimen = LoadSampleDeck("test infinite loop");
		var result = ComboMinimizer.Minimize(specimen, Seeds, dummySize: 3, dummyHp: 100000000,
			options: FastOptions(), maxRuns: 3);

		Assert.LessOrEqual(result.RunsPerformed, 3, "maxRuns must bound individual sim runs, not multi-seed predicate calls");
		Assert.Greater(result.RunsPerformed, 0, "a budget of 3 with 2 seeds should still run sims");
		Assert.IsTrue(result.Truncated, "stopping on budget before finishing ddmin is a Truncated candidate");
		Assert.AreEqual("maxRuns", result.TruncationReason);
		Assert.IsFalse(result.IsOneMinimal, "an unproven minimum must never claim 1-minimality");

		var zeroBudget = ComboMinimizer.Minimize(specimen, Seeds, dummySize: 3, dummyHp: 100000000,
			options: FastOptions(), maxRuns: 0);
		Assert.AreEqual(0, zeroBudget.RunsPerformed, "maxRuns = 0 must execute zero sims");
		Assert.IsTrue(zeroBudget.Truncated);
		Assert.AreEqual("maxRuns", zeroBudget.TruncationReason);
	}

	[Test]
	public void Minimize_CancellationAndTimeBudget_StopBeforeSimAndNeverClaimMinimum()
	{
		var specimen = LoadSampleDeck("test infinite loop");

		var cancelled = ComboMinimizer.Minimize(specimen, Seeds, dummySize: 3, dummyHp: 100000000,
			options: FastOptions(), maxRuns: 120, shouldStop: () => true);
		Assert.AreEqual(0, cancelled.RunsPerformed, "an already-cancelled minimizer must run zero sims");
		Assert.IsTrue(cancelled.Truncated);
		Assert.AreEqual("cancelled", cancelled.TruncationReason);
		Assert.IsFalse(cancelled.IsOneMinimal);
		Assert.IsFalse(cancelled.MultiSeedStable, "untested seeds must not be reported multi-seed stable");

		// One microsecond expires before the first sim's budget check can pass.
		var timeBounded = ComboMinimizer.Minimize(specimen, Seeds, dummySize: 3, dummyHp: 100000000,
			options: FastOptions(), maxRuns: 120, maxSeconds: 0.000001);
		Assert.IsTrue(timeBounded.Truncated);
		Assert.AreEqual("timeBudget", timeBounded.TruncationReason);
		Assert.IsFalse(timeBounded.IsOneMinimal);
		Assert.LessOrEqual(timeBounded.RunsPerformed, Seeds.Length);
	}


	[Test]
	public void Minimize_SingleCardLoop_IsOneMinimal()
	{
		// A one-card deck whose card carries R2 life: it bounces above the Start Card every lap,
		// so the arrangement repeats inside one round — a genuine single-card loop. Removing its
		// only card leaves an EMPTY deck, which cannot loop (LoopsOnAllSeeds false for empty), so
		// the set IS 1-minimal. The old polarity break reported false, which would have made the
		// server reject a real single-card combo.
		// life 40, not 5: criterion v2 (§26, 2026-09-20) only trips on a periodic run of >= 8
		// cycles without a round boundary — a 5-life bounce is a bounded repetition by that
		// definition. This test is about minimizer POLARITY, so the specimen only has to loop long
		// enough to be flagged (40 laps trip via the starvation test well before the backstop).
		var deck = NewDeck("single-life-loop", new List<GameObject> { CreateLifeCard("LIFE_LOOPER", 40) });
		var result = ComboMinimizer.Minimize(deck, Seeds, dummySize: 2, dummyHp: 100000000, options: FastOptions());

		Debug.Log("[P2] minimize single-card -> " + result.CardIds() + " runs=" + result.RunsPerformed
			+ " oneMinimal=" + result.IsOneMinimal + " stable=" + result.MultiSeedStable);

		Assert.IsTrue(result.MultiSeedStable, "the single life-bearing card must loop on every seed");
		Assert.AreEqual(1, result.Cards.Count, "nothing can be removed from a one-card set");
		Assert.IsTrue(result.IsOneMinimal,
			"removing the only card yields an empty (non-looping) deck: a 1-card loop IS 1-minimal");
		Assert.IsFalse(result.Truncated, "a one-card set needs almost no budget");
	}


	[Test]
	public void LoopReport_CarriesSchemaAndBindingEvidence()
	{
		var specimen = LoadSampleDeck("test infinite loop");
		var attribution = InfinityAttribution.Attribute(specimen, specimen, seed: 4242, options: FastOptions());
		var minimized = ComboMinimizer.Minimize(specimen, Seeds, dummySize: 3, dummyHp: 100000000, options: FastOptions());
		var report = LoopReportBuilder.Build(attribution, minimized, Seeds, attribution.EnemyVsDummy);

		Debug.Log("[P2] " + report.Summary());
		foreach (var role in report.roles) Debug.Log("[P2] evidence " + role);

		Assert.AreEqual("EnemyDeck", report.responsibility);
		Assert.AreEqual("candidate", report.status, "§4 lifecycle starts at candidate");
		Assert.AreEqual(2, report.mySide.Length);
		Assert.AreEqual(report.mySide.Length, report.roles.Length, "one evidence line per card, same order");

		// Cross-side is reserved and must stay empty until §7.1 is revisited.
		Assert.AreEqual(0, report.enemySide.Length);
		Assert.AreEqual(Seeds.Length, report.reproSeeds.Length);

		// Evidence is the load-bearing part (the role labels are a documented heuristic): assert the
		// REAL bindings, read off the prefabs, not the classifier's verdict.
		string joined = string.Join(" | ", report.roles);
		StringAssert.Contains("OnMeRevealed", joined);
		StringAssert.Contains("ReviveMyCards", joined);
		StringAssert.Contains("TEST_LOOP_HUB", joined);

		StringAssert.Contains("arrangement-cycle", report.tripSignal);

		string json = report.ToJson();
		StringAssert.Contains("mySide", json);
		StringAssert.Contains("candidate", json);
	}


	private DeckSO LoadSampleDeck(string assetName)
	{
		var deck = AssetDatabase.LoadAssetAtPath<DeckSO>(DeckFolder + "/" + assetName + ".asset");
		Assert.IsNotNull(deck, "sample deck missing: " + assetName);
		return deck;
	}

	/// <summary>A real deck holding one JU_ON — the reachable maximum (§17) — as an inert enemy.</summary>
	private DeckSO BuildSingleCurseDeck()
	{
		var juOn = AssetDatabase.LoadAssetAtPath<GameObject>(JuOnPrefabPath);
		Assert.IsNotNull(juOn, "JU_ON prefab missing: " + JuOnPrefabPath);
		return NewDeck("inert-enemy(1xJU_ON)", new List<GameObject> { juOn });
	}

	private DeckSO BuildRingDeck()
	{
		var cards = new List<GameObject>();
		foreach (var path in new[] { BurialPath, GrantPath, SkeletonPath })
		{
			var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
			Assert.IsNotNull(prefab, "ring card prefab missing: " + path);
			cards.Add(prefab);
		}
		return NewDeck("ring-0913(3 cards)", cards);
	}

	private DeckSO NewDeck(string name, List<GameObject> cards)
	{
		var deck = ScriptableObject.CreateInstance<DeckSO>();
		_tempObjects.Add(deck);
		deck.name = name;
		deck.deck = cards;
		return deck;
	}

	/// <summary>A runtime-built card carrying R2 life, living in the preview scene (see SetUp).</summary>
	private GameObject CreateLifeCard(string cardTypeID, int lifeMax)
	{
		var card = new GameObject(cardTypeID + "_obj");
		SceneManager.MoveGameObjectToScene(card, _cardScene);
		_tempObjects.Add(card);
		var cs = card.AddComponent<CardScript>();
		cs.cardTypeID = cardTypeID;
		cs.myStatusEffects = new List<EnumStorage.StatusEffect>();
		cs.myTags = new List<EnumStorage.Tag>();
		cs.lifeMax = lifeMax;
		cs.currentLife = lifeMax;
		return card;
	}
}
