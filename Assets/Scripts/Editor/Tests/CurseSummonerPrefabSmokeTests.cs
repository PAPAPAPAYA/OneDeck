using System.Collections.Generic;
using DefaultNamespace;
using NUnit.Framework;
using UnityEngine;

/// <summary>
/// EditMode prefab-level smoke tests for CURSE_SUMMONER and the GRAVE_HEXER friendly-revive
/// residue cleanup (plans/plan-curse-summoner-prefab-2026-09-02.md).
/// Instantiates the REAL prefabs and drives the serialized listener -> CostNEffectContainer ->
/// ReviveEffect chain, so the prefab wiring itself (bindings, typeIDFilter values) is what's tested.
/// Deck layout convention: indices 0..startCardIndex-1 = grave side, then the Start Card, then the live zone.
/// </summary>
public class CurseSummonerPrefabSmokeTests : HeadlessCombatTestFixture
{
	private const string SummonerPath = "Assets/Prefabs/Cards/4.0/1_Uncommon/CURSE_SUMMONER.prefab";
	private const string HexerPath = "Assets/Prefabs/Cards/4.0/0_Common/GRAVE_HEXER.prefab";

	private readonly List<GameObject> _instantiated = new List<GameObject>();

	public override void TearDown()
	{
		foreach (var obj in _instantiated)
		{
			if (obj != null)
				Object.DestroyImmediate(obj);
		}
		_instantiated.Clear();
		base.TearDown();
	}

	/// <summary>
	/// Instantiate a real card prefab and inject the runtime-only refs the game wires at spawn
	/// time. Listener remapping goes through the shared HeadlessCardBridge, so each listener is
	/// registered against the fixture event matching its SERIALIZED asset (the old local copy
	/// pointed every listener at onMeRevealed and silently rewrote cross-card triggers).
	/// </summary>
	private GameObject InstantiateCardPrefab(string path)
	{
		var prefab = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>(path);
		Assert.IsNotNull(prefab, "prefab missing: " + path);
		var card = Object.Instantiate(prefab);
		_instantiated.Add(card);

		var cardScript = card.GetComponent<CardScript>();
		Assert.IsNotNull(cardScript, "root CardScript missing on " + path);
		cardScript.myStatusRef = OwnerStatus;
		cardScript.theirStatusRef = EnemyStatus;
		cardScript.myStatusEffects = new List<EnumStorage.StatusEffect>();
		cardScript.myTags = new List<EnumStorage.Tag>();

		BridgeCard(card);
		return card;
	}

	[Test]
	public void CurseSummoner_OnRevealed_RevivesFriendlyAndEnemyCurse()
	{
		var enemyCurse = CreateCard(false, "EnemyCurse", "JU_ON");
		var friendlyGrave = CreateCard(true, "FriendlyGrave");
		var start = CreateStartCard();
		CombatManager.combinedDeckZone.AddRange(new List<GameObject> { enemyCurse, friendlyGrave, start });
		var summoner = InstantiateCardPrefab(SummonerPath);
		CombatManager.combinedDeckZone.Add(summoner);

		Assert.AreSame(summoner, RevealTopCard().gameObject, "summoner sits on deck top before the reveal");
		TriggerRevealedCard();

		Assert.AreEqual(3, CombatManager.combinedDeckZone.Count, "Revive must not change deck size");
		Assert.AreSame(start, CombatManager.combinedDeckZone[0], "Start Card boundary intact");
		Assert.AreSame(friendlyGrave, CombatManager.combinedDeckZone[1], "friendly half revived out of the grave");
		Assert.AreSame(enemyCurse, CombatManager.combinedDeckZone[2], "enemy-curse half (复辟) revived to deck top");
	}

	[Test]
	public void CurseSummoner_EnemyCurseHalf_SkipsNonCurseEnemyGrave()
	{
		var enemyOther = CreateCard(false, "EnemyOther", "NOT_CURSE");
		var enemyCurse = CreateCard(false, "EnemyCurse", "JU_ON");
		var start = CreateStartCard();
		CombatManager.combinedDeckZone.AddRange(new List<GameObject> { enemyOther, enemyCurse, start });
		var summoner = InstantiateCardPrefab(SummonerPath);
		CombatManager.combinedDeckZone.Add(summoner);

		RevealTopCard();
		TriggerRevealedCard();

		Assert.AreSame(enemyCurse, CombatManager.combinedDeckZone[CombatManager.combinedDeckZone.Count - 1],
			"typeIDFilter JU_ON must pick only the curse token from the enemy grave");
		Assert.AreSame(enemyOther, CombatManager.combinedDeckZone[0], "non-curse enemy grave card stays buried");
	}

	[Test]
	public void GraveHexer_RevivesFriendlyGrave_AfterResidueCleanup()
	{
		var enemyCurse = CreateCard(false, "EnemyCurse", "JU_ON");
		var friendlyGrave = CreateCard(true, "FriendlyGrave");
		var start = CreateStartCard();
		CombatManager.combinedDeckZone.AddRange(new List<GameObject> { enemyCurse, friendlyGrave, start });
		var hexer = InstantiateCardPrefab(HexerPath);
		CombatManager.combinedDeckZone.Add(hexer);

		RevealTopCard();
		TriggerRevealedCard();

		Assert.AreSame(friendlyGrave, CombatManager.combinedDeckZone[CombatManager.combinedDeckZone.Count - 1],
			"friendly revive must pick any friendly grave card (JU_ON residue cleared)");
		Assert.AreSame(enemyCurse, CombatManager.combinedDeckZone[0], "enemy grave untouched by the friendly half");
	}
}
