using System.Collections.Generic;
using System.Reflection;
using DefaultNamespace;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.Events;

/// <summary>
/// EditMode tests for the 4.0 revive/awaken engine (plans/plan-4.0-revive-awaken-2026-08-29.md).
/// Deck layout convention: indices 0..startCardIndex-1 = grave side, then the Start Card, then the live zone.
/// </summary>
public class ReviveEffectTests : HeadlessCombatTestFixture
{
	private const string ReanimatorPrefabPath = "Assets/Prefabs/Cards/4.0/1_Uncommon/REANIMATOR.prefab";
	private const string GraveHexerPrefabPath = "Assets/Prefabs/Cards/4.0/0_Common/GRAVE_HEXER.prefab";
	private const string DoomHeraldPrefabPath = "Assets/Prefabs/Cards/4.0/1_Uncommon/DOOM_HERALD.prefab";
	private const string CurseReviverPrefabPath = "Assets/Prefabs/Cards/4.0/0_Common/CURSE_REVIVER.prefab";

	private ReviveSpy _spy;
	private readonly List<GameObject> _instantiated = new List<GameObject>();

	private class ReviveSpy : MonoBehaviour
	{
		public int meRevivedCount;
		public int anyRevivedCount;
		public int friendlyRevivedCount;

		public void OnMeRevived() { meRevivedCount++; }
		public void OnAnyRevived() { anyRevivedCount++; }
		public void OnFriendlyRevived() { friendlyRevivedCount++; }
	}

	public override void SetUp()
	{
		base.SetUp();
		var spyObj = CreateGameObject("ReviveSpy");
		_spy = spyObj.AddComponent<ReviveSpy>();
	}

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

	private GameObject InstantiateCard(string path, bool isOwner)
	{
		var prefab = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>(path);
		Assert.IsNotNull(prefab, "prefab missing: " + path);
		var card = Object.Instantiate(prefab);
		_instantiated.Add(card);
		var cs = card.GetComponent<CardScript>();
		Assert.IsNotNull(cs, "root CardScript missing on " + path);
		cs.myStatusRef = isOwner ? OwnerStatus : EnemyStatus;
		cs.theirStatusRef = isOwner ? EnemyStatus : OwnerStatus;
		cs.myStatusEffects = new List<EnumStorage.StatusEffect>();
		cs.myTags = new List<EnumStorage.Tag>();
		BridgeCard(card);
		return card;
	}

	private GameObject InstantiateReanimator()
	{
		var reanimator = InstantiateCard(ReanimatorPrefabPath, true);
		reanimator.GetComponent<AttackResolverSource>().RefreshAttackResolver();
		return reanimator;
	}

	/// <summary>
	/// Register a spy listener directly on a card. Must live on the card GO (not a child):
	/// GameEvent.ExecuteRaiseOwner dereferences GetComponent CardScript on each listener.
	/// Edit Mode does not run OnEnable for plain MonoBehaviours, so registration is manual.
	/// </summary>
	private void AttachSpyListener(GameObject card, GameEvent evt, System.Action spyMethod)
	{
		var listener = card.AddComponent<GameEventListener>();
		listener.@event = evt;
		listener.response = new UnityEvent();
		listener.response.AddListener(() => spyMethod());
		evt.RegisterListener(listener);
	}

	private ReviveEffect CreateReviver(GameObject sourceCard)
	{
		return CreateEffect<ReviveEffect>(sourceCard);
	}

	private void WithRecorder(GameObject sourceCard, EffectScript effect, System.Action action)
	{
		EffectChainManager.MakeANewEffectRecorder(sourceCard, effect.gameObject);
		action();
		EffectChainManager.Me.CloseOpenedChain();
	}

	[Test]
	public void ReviveMyCards_GraveOnly_MovesGraveCardToTop()
	{
		var start = CreateStartCard();
		var live = CreateCard(true, "Live");
		var grave = CreateCard(true, "Grave");
		CombatManager.combinedDeckZone.AddRange(new List<GameObject> { grave, start, live });
		var source = CreateCard(true, "Reviver");
		var effect = CreateReviver(source);

		WithRecorder(source, effect, () => effect.ReviveMyCards(1));

		Assert.AreEqual(3, CombatManager.combinedDeckZone.Count, "Revive must not change deck size");
		Assert.AreSame(grave, CombatManager.combinedDeckZone[2], "Grave card should land at deck top");
		// Removing a grave-side card shifts everything up by one, then the revived card is appended:
		// [grave, start, live] -> [start, live, grave]. Reveal order: grave, live, then start.
		Assert.AreSame(start, CombatManager.combinedDeckZone[0], "Start Card boundary shifts up as the grave card leaves");
		Assert.AreSame(live, CombatManager.combinedDeckZone[1], "Live zone card keeps its relative order");
	}

	[Test]
	public void ReviveMyCards_EmptyGrave_Fizzles()
	{
		var start = CreateStartCard();
		var live = CreateCard(true, "Live");
		CombatManager.combinedDeckZone.AddRange(new List<GameObject> { start, live });
		var source = CreateCard(true, "Reviver");
		var effect = CreateReviver(source);

		Assert.DoesNotThrow(() => effect.ReviveMyCards(1), "Empty grave must fizzle without exceptions");
		Assert.AreEqual(2, CombatManager.combinedDeckZone.Count);
		Assert.AreSame(live, CombatManager.combinedDeckZone[1], "Live card must stay in the live zone");
		Assert.AreEqual(0, ValueTrackerManager.ownerRevivedCountRef.value, "No counter movement on fizzle");
		Assert.AreEqual(0, ValueTrackerManager.friendlyRevivedByOwnerThisRoundRef.value, "No actor-side counter movement on fizzle");
		Assert.AreEqual(0, ValueTrackerManager.friendlyRevivedByEnemyThisRoundRef.value, "No enemy actor-side counter movement on fizzle");
	}

	[Test]
	public void ReviveMyCards_FactionFilter_NeverPicksEnemyGrave()
	{
		var graveEnemy = CreateCard(false, "GraveEnemy");
		var graveOwner = CreateCard(true, "GraveOwner");
		var start = CreateStartCard();
		CombatManager.combinedDeckZone.AddRange(new List<GameObject> { graveEnemy, graveOwner, start });
		var source = CreateCard(true, "Reviver");
		var effect = CreateReviver(source);

		WithRecorder(source, effect, () => effect.ReviveMyCards(1));

		Assert.AreSame(graveOwner, CombatManager.combinedDeckZone[2], "Only the friendly grave card is revivable");
		Assert.AreSame(graveEnemy, CombatManager.combinedDeckZone[0], "Enemy grave card must stay in the grave");
	}

	[Test]
	public void ReviveTheirCards_PicksEnemyGraveCard()
	{
		var graveOwner = CreateCard(true, "GraveOwner");
		var graveEnemy = CreateCard(false, "GraveEnemy");
		var start = CreateStartCard();
		CombatManager.combinedDeckZone.AddRange(new List<GameObject> { graveOwner, graveEnemy, start });
		var source = CreateCard(true, "Reviver");
		var effect = CreateReviver(source);

		WithRecorder(source, effect, () => effect.ReviveTheirCards(1));

		Assert.AreSame(graveEnemy, CombatManager.combinedDeckZone[2], "Enemy grave card should be revived to top");
		Assert.AreSame(graveOwner, CombatManager.combinedDeckZone[0], "Friendly grave card must stay");
	}

	[Test]
	public void DelayedRevive_LandsAtStartCardTail()
	{
		var start = CreateStartCard();
		var liveA = CreateCard(true, "LiveA");
		var liveB = CreateCard(true, "LiveB");
		var grave = CreateCard(true, "Grave");
		CombatManager.combinedDeckZone.AddRange(new List<GameObject> { grave, start, liveA, liveB });
		var source = CreateCard(true, "Reviver");
		var effect = CreateReviver(source);
		effect.delayedRevive = true;

		WithRecorder(source, effect, () => effect.ReviveMyCards(1));

		Assert.AreEqual(4, CombatManager.combinedDeckZone.Count);
		Assert.AreSame(start, CombatManager.combinedDeckZone[0], "Start Card stays at the boundary");
		Assert.AreSame(grave, CombatManager.combinedDeckZone[1], "Delayed revive lands at startCardIndex + 1 (R2 bounce slot)");
	}

	[Test]
	public void ReviveMyCards_ExcludesPassiveCards()
	{
		var passive = CreateCard(true, "Passive");
		passive.GetComponent<CardScript>().isPassive = true;
		var normal = CreateCard(true, "Normal");
		var start = CreateStartCard();
		CombatManager.combinedDeckZone.AddRange(new List<GameObject> { passive, normal, start });
		var source = CreateCard(true, "Reviver");
		var effect = CreateReviver(source);

		WithRecorder(source, effect, () => effect.ReviveMyCards(1));

		Assert.AreSame(normal, CombatManager.combinedDeckZone[2], "Passive card is never revivable; the normal card is picked");
		Assert.AreSame(passive, CombatManager.combinedDeckZone[0], "Passive card must stay in the grave");
	}

	[Test]
	public void ReviveMyCards_TypeIdFilter_PicksOnlyMatchingType()
	{
		var believer = CreateCard(true, "Believer", "RIFT");
		var other = CreateCard(true, "Other", "OTHER_TYPE");
		var start = CreateStartCard();
		CombatManager.combinedDeckZone.AddRange(new List<GameObject> { other, believer, start });
		var source = CreateCard(true, "Reviver");
		var effect = CreateReviver(source);
		effect.targetSelector.typeIDFilter = "RIFT";

		WithRecorder(source, effect, () => effect.ReviveMyCards(1));

		Assert.AreSame(believer, CombatManager.combinedDeckZone[2], "typeIDFilter must select only matching grave cards");
	}

	[Test]
	public void Revive_RaisesAwakenEventFamily()
	{
		var start = CreateStartCard();
		var grave = CreateCard(true, "Grave");
		CombatManager.combinedDeckZone.AddRange(new List<GameObject> { grave, start });
		var source = CreateCard(true, "Reviver");
		var effect = CreateReviver(source);

		AttachSpyListener(grave, GameEventStorage.onMeRevived, () => _spy.OnMeRevived());
		AttachSpyListener(source, GameEventStorage.onAnyCardRevived, () => _spy.OnAnyRevived());
		AttachSpyListener(grave, GameEventStorage.onFriendlyCardRevived, () => _spy.OnFriendlyRevived());

		WithRecorder(source, effect, () => effect.ReviveMyCards(1));

		Assert.AreEqual(1, _spy.meRevivedCount, "onMeRevived (苏醒) must raise once on the revived card");
		Assert.AreEqual(1, _spy.anyRevivedCount, "onAnyCardRevived must raise once");
		Assert.AreEqual(1, _spy.friendlyRevivedCount, "onFriendlyCardRevived must raise for an owner-side revival");
	}

	[Test]
	public void StageSelf_DoesNotRaiseAwaken()
	{
		var start = CreateStartCard();
		var grave = CreateCard(true, "Grave");
		// Card placed ABOVE the Start Card: the 2026-09-17 stage/grave split makes StageSelf
		// from below the Start Card a no-op (revive is the only grave-side channel), so the
		// stage-does-not-raise-awaken assertion is exercised from the live zone instead.
		var filler = CreateCard(true, "Filler");
		CombatManager.combinedDeckZone.AddRange(new List<GameObject> { start, grave, filler });
		AttachSpyListener(grave, GameEventStorage.onMeRevived, () => _spy.OnMeRevived());
		var stage = CreateEffect<StageEffect>(grave);

		WithRecorder(grave, stage, () => stage.StageSelf());

		Assert.AreSame(grave, CombatManager.combinedDeckZone[CombatManager.combinedDeckZone.Count - 1], "Stage should still move the card to top (sanity)");
		Assert.AreEqual(0, _spy.meRevivedCount, "苏醒 must NOT fire on Stage — only revive effects trigger it");
	}

	[Test]
	public void ReviveCounters_IncrementAndResetPerRound()
	{
		var start = CreateStartCard();
		var grave = CreateCard(true, "Grave");
		CombatManager.combinedDeckZone.AddRange(new List<GameObject> { grave, start });
		var source = CreateCard(true, "Reviver");
		var effect = CreateReviver(source);

		WithRecorder(source, effect, () => effect.ReviveMyCards(1));

		Assert.AreEqual(1, ValueTrackerManager.ownerRevivedCountRef.value, "Cumulative owner revive count increments");
		Assert.AreEqual(1, ValueTrackerManager.ownerRevivedCountThisRoundRef.value, "Per-round owner revive count increments");
		Assert.AreEqual(1, ValueTrackerManager.friendlyRevivedByOwnerThisRoundRef.value, "Owner-caused friendly revive increments the actor-side counter");
		Assert.AreEqual(0, ValueTrackerManager.friendlyRevivedByEnemyThisRoundRef.value, "Enemy actor-side counter stays untouched");

		ValueTrackerManager.ownerRevivedCountRef.value = 5;
		ValueTrackerManager.enemyRevivedCountThisRoundRef.value = 3;
		ValueTrackerManager.friendlyRevivedByOwnerThisRoundRef.value = 4;
		ValueTrackerManager.friendlyRevivedByEnemyThisRoundRef.value = 6;

		var handleNewRoundStart = typeof(CombatManager).GetMethod("HandleNewRoundStart", BindingFlags.NonPublic | BindingFlags.Instance);
		Assert.IsNotNull(handleNewRoundStart, "HandleNewRoundStart should exist");
		handleNewRoundStart.Invoke(CombatManager, null);

		Assert.AreEqual(5, ValueTrackerManager.ownerRevivedCountRef.value, "Cumulative count survives the round start");
		Assert.AreEqual(0, ValueTrackerManager.ownerRevivedCountThisRoundRef.value, "Per-round count resets at round start");
		Assert.AreEqual(0, ValueTrackerManager.enemyRevivedCountThisRoundRef.value, "Legacy enemy per-round count resets at round start");
		Assert.AreEqual(0, ValueTrackerManager.friendlyRevivedByOwnerThisRoundRef.value, "Owner actor-side count resets at round start");
		Assert.AreEqual(0, ValueTrackerManager.friendlyRevivedByEnemyThisRoundRef.value, "Enemy actor-side count resets at round start");
	}

	[TestCase(true, true, 1, 0, 1, 0)]
	[TestCase(true, false, 0, 0, 0, 1)]
	[TestCase(false, true, 0, 0, 1, 0)]
	[TestCase(false, false, 0, 1, 0, 1)]
	public void ReviveCounters_ClassifyByCauserAndTargetSide(
		bool sourceIsOwner, bool targetIsOwner,
		int expectedActorOwner, int expectedActorEnemy,
		int expectedLegacyOwner, int expectedLegacyEnemy)
	{
		var start = CreateStartCard();
		var target = CreateCard(targetIsOwner, "Target");
		CombatManager.combinedDeckZone.AddRange(new List<GameObject> { target, start });
		var source = CreateCard(sourceIsOwner, "Reviver");
		var effect = CreateReviver(source);

		if (sourceIsOwner == targetIsOwner)
			WithRecorder(source, effect, () => effect.ReviveMyCards(1));
		else
			WithRecorder(source, effect, () => effect.ReviveTheirCards(1));

		Assert.AreSame(target, CombatManager.combinedDeckZone[CombatManager.combinedDeckZone.Count - 1],
			"The selected card must actually have been revived");
		Assert.AreEqual(expectedActorOwner, ValueTrackerManager.friendlyRevivedByOwnerThisRoundRef.value,
			"Owner actor-side count only records friendly revives caused by the owner");
		Assert.AreEqual(expectedActorEnemy, ValueTrackerManager.friendlyRevivedByEnemyThisRoundRef.value,
			"Enemy actor-side count only records friendly revives caused by the enemy");
		Assert.AreEqual(expectedLegacyOwner, ValueTrackerManager.ownerRevivedCountThisRoundRef.value,
			"Legacy owner count still follows the revived card's side");
		Assert.AreEqual(expectedLegacyEnemy, ValueTrackerManager.enemyRevivedCountThisRoundRef.value,
			"Legacy enemy count still follows the revived card's side");
	}

	[Test]
	public void ReviveCounters_BatchFriendlyRevivesIncrementPerSuccessfulCard()
	{
		var start = CreateStartCard();
		var graveA = CreateCard(true, "GraveA");
		var graveB = CreateCard(true, "GraveB");
		CombatManager.combinedDeckZone.AddRange(new List<GameObject> { graveA, graveB, start });
		var source = CreateCard(true, "Reviver");
		var effect = CreateReviver(source);

		WithRecorder(source, effect, () => effect.ReviveMyCards(2));

		Assert.AreEqual(2, ValueTrackerManager.friendlyRevivedByOwnerThisRoundRef.value, "Both successful friendly revives count");
		Assert.AreEqual(0, ValueTrackerManager.friendlyRevivedByEnemyThisRoundRef.value);
		Assert.AreEqual(2, ValueTrackerManager.ownerRevivedCountThisRoundRef.value, "Legacy owner target-side count still counts both");
	}

	[Test]
	public void ReviveCounters_SpentGateDoesNotIncrementAgain()
	{
		var start = CreateStartCard();
		var graveA = CreateCard(true, "GraveA");
		var graveB = CreateCard(true, "GraveB");
		CombatManager.combinedDeckZone.AddRange(new List<GameObject> { graveA, graveB, start });
		var source = CreateCard(true, "Reviver");
		var effect = CreateReviver(source);
		effect.oncePerRound = 1;

		WithRecorder(source, effect, () => effect.ReviveMyCards(1));
		WithRecorder(source, effect, () => effect.ReviveMyCards(1));

		Assert.AreEqual(1, ValueTrackerManager.friendlyRevivedByOwnerThisRoundRef.value, "A gated revive attempt must not count");
		Assert.AreEqual(1, ValueTrackerManager.ownerRevivedCountThisRoundRef.value, "Legacy count also stays at the single success");
	}

	[Test]
	public void RealGraveHexer_OwnerFriendlyRevive_FeedsOwnerReanimator()
	{
		var reanimator = InstantiateReanimator();
		var reanimatorAttackBefore = reanimator.GetComponent<CardScript>().GetAttack();
		var grave = CreateCard(true, "FriendlyGrave");
		grave.GetComponent<CardScript>().printedAttack = 1;
		var enemyCurse = CreateCard(false, "EnemyCurse", "JU_ON");
		var start = CreateStartCard();
		CombatManager.combinedDeckZone.AddRange(new List<GameObject> { grave, start, enemyCurse });
		var hexer = InstantiateCard(GraveHexerPrefabPath, true);
		CombatManager.combinedDeckZone.Add(hexer);

		RevealTopCard();
		TriggerRevealedCard();

		Assert.AreSame(grave, CombatManager.combinedDeckZone[CombatManager.combinedDeckZone.Count - 1],
			"The real GRAVE_HEXER reveal chain revives the friendly grave card");
		Assert.AreEqual(1, ValueTrackerManager.ownerRevivedCountThisRoundRef.value, "Legacy target-side owner count still increments");
		Assert.AreEqual(1, ValueTrackerManager.friendlyRevivedByOwnerThisRoundRef.value, "Owner actor-side count increments at the real revive success point");
		Assert.AreEqual(0, ValueTrackerManager.friendlyRevivedByEnemyThisRoundRef.value, "Enemy actor-side count stays zero");
		Assert.AreEqual(reanimatorAttackBefore + 1, reanimator.GetComponent<CardScript>().GetAttack(),
			"Owner REANIMATOR sees the new revive live through the real prefab chain");
	}

	[Test]
	public void RealDoomHerald_EnemyRevivesOwnerCard_LegacyCountRisesButOwnerReanimatorDoesNot()
	{
		var reanimator = InstantiateReanimator();
		var reanimatorAttackBefore = reanimator.GetComponent<CardScript>().GetAttack();
		var ownerGrave = CreateCard(true, "OwnerGrave");
		ownerGrave.GetComponent<CardScript>().printedAttack = 5;
		var start = CreateStartCard();
		CombatManager.combinedDeckZone.AddRange(new List<GameObject> { ownerGrave, start });
		var herald = InstantiateCard(DoomHeraldPrefabPath, false);
		CombatManager.combinedDeckZone.Add(herald);

		RevealTopCard();
		TriggerRevealedCard();

		Assert.AreSame(ownerGrave, CombatManager.combinedDeckZone[CombatManager.combinedDeckZone.Count - 1],
			"The enemy DOOM_HERALD reveal chain revives the owner's highest-attack grave card");
		Assert.AreEqual(1, ValueTrackerManager.ownerRevivedCountThisRoundRef.value,
			"The unchanged legacy counter still records an owner-owned victim regardless of who caused the revive");
		Assert.AreEqual(0, ValueTrackerManager.friendlyRevivedByOwnerThisRoundRef.value,
			"The owner's actor-side count must not rise for an enemy-caused revive");
		Assert.AreEqual(0, ValueTrackerManager.friendlyRevivedByEnemyThisRoundRef.value,
			"The revived owner card is not friendly to the enemy actor");
		Assert.AreEqual(reanimatorAttackBefore, reanimator.GetComponent<CardScript>().GetAttack(),
			"The owner REANIMATOR must not gain attack from DOOM_HERALD reviving an owner card");
	}

	[Test]
	public void RealCurseReviver_OwnerRevivesEnemyCurse_DoesNotFeedOwnerReanimator()
	{
		var reanimator = InstantiateReanimator();
		var reanimatorAttackBefore = reanimator.GetComponent<CardScript>().GetAttack();
		var enemyCurse = CreateCard(false, "EnemyCurse", "JU_ON");
		var start = CreateStartCard();
		CombatManager.combinedDeckZone.AddRange(new List<GameObject> { enemyCurse, start });
		var reviver = InstantiateCard(CurseReviverPrefabPath, true);
		CombatManager.combinedDeckZone.Add(reviver);

		RevealTopCard();
		TriggerRevealedCard();

		Assert.AreSame(enemyCurse, CombatManager.combinedDeckZone[CombatManager.combinedDeckZone.Count - 1],
			"The real CURSE_REVIVER reveal chain revives the enemy curse");
		Assert.AreEqual(1, ValueTrackerManager.enemyRevivedCountThisRoundRef.value, "Legacy victim-side enemy count still increments");
		Assert.AreEqual(0, ValueTrackerManager.friendlyRevivedByOwnerThisRoundRef.value,
			"Reviving an enemy card never increments the owner actor-side count");
		Assert.AreEqual(0, ValueTrackerManager.friendlyRevivedByEnemyThisRoundRef.value,
			"The owner actor does not increment the enemy's actor-side count either");
		Assert.AreEqual(reanimatorAttackBefore, reanimator.GetComponent<CardScript>().GetAttack(),
			"Owner REANIMATOR must not gain attack when the owner revives an enemy card");
	}
}
