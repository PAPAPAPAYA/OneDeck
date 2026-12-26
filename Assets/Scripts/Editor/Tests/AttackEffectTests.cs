using System.Collections.Generic;
using System.Reflection;
using DefaultNamespace;
using DefaultNamespace.SOScripts;
using NUnit.Framework;
using UnityEngine;

/// <summary>
/// EditMode tests for the attack-attribute engine (AttackEffect + CardScript attack fields).
/// </summary>
public class AttackEffectTests : HeadlessCombatTestFixture
{
	[Test]
	public void Attack_DealsAttackPerSegment()
	{
		var card = CreateCard(true, "Attacker");
		var cs = card.GetComponent<CardScript>();
		cs.printedAttack = 3;
		cs.extraAttackTimes = 1;
		var atk = CreateEffect<AttackEffect>(card);

		EffectChainManager.MakeANewEffectRecorder(card, atk.gameObject);
		atk.Attack();
		EffectChainManager.Me.CloseOpenedChain();

		Assert.AreEqual(94, EnemyStatus.hp, "2 segments x 3 attack = 6 damage");
	}

	[Test]
	public void Attack_CapturesOneAnimationRequestPerSegment()
	{
		var card = CreateCard(true, "Attacker");
		var cs = card.GetComponent<CardScript>();
		cs.printedAttack = 2;
		var atk = CreateEffect<AttackEffect>(card);

		EffectChainManager.MakeANewEffectRecorder(card, atk.gameObject);
		atk.Attack();

		// The Attack capture lives in the per-segment recorder (scope-closed by
		// EndAttackSegmentScope), not in the attacker's own invocation recorder.
		Assert.AreEqual(1, EffectChainManager.closedEffectRecorders.Count, "1 segment -> 1 scope-closed segment recorder");
		var segmentRecorder = EffectChainManager.closedEffectRecorders[0].GetComponent<EffectRecorder>();
		Assert.AreEqual(1, segmentRecorder.animationRequests.Count, "1 segment -> 1 request");
		Assert.AreEqual(AnimationRequestType.Attack, segmentRecorder.animationRequests[0].type, "Should be Attack type");
		EffectChainManager.Me.CloseOpenedChain();
	}

	[Test]
	public void AttackTimes_DealsExplicitSegmentCount()
	{
		var card = CreateCard(true, "Attacker");
		var cs = card.GetComponent<CardScript>();
		cs.printedAttack = 4;
		var atk = CreateEffect<AttackEffect>(card);

		EffectChainManager.MakeANewEffectRecorder(card, atk.gameObject);
		atk.AttackTimes(3);
		EffectChainManager.Me.CloseOpenedChain();

		Assert.AreEqual(88, EnemyStatus.hp, "3 segments x 4 attack = 12 damage");
	}

	[Test]
	public void Attack_ZeroAttackDrySwingsCapturesAttackRequestAndKeepsHp()
	{
		var card = CreateCard(true, "Attacker");
		var atk = CreateEffect<AttackEffect>(card);
		int dmgEvents = 0;
		RegisterDamageEventListeners(() => dmgEvents++);

		EffectChainManager.MakeANewEffectRecorder(card, atk.gameObject);
		atk.Attack();
		var requests = CollectAttackRequests();
		EffectChainManager.Me.CloseOpenedChain();

		Assert.AreEqual(100, EnemyStatus.hp, "Dry swing deals no damage to enemy");
		Assert.AreEqual(100, OwnerStatus.hp, "Dry swing deals no damage to owner");
		Assert.AreEqual(0, dmgEvents, "Dry swing raises no damage events");
		Assert.AreEqual(1, requests.Count, "0-attack Attack captures 1 dry-swing Attack request for presentation parity");
		Assert.AreEqual(card, requests[0].attackerCard, "Dry swing request carries the attacking card");
		Assert.IsTrue(requests[0].isAttackingEnemy, "Owner attacker dry swing points at enemy");
		Assert.IsNull(requests[0].onHit, "Dry swing request has no HP-commit callback");
	}

	[Test]
	public void Attack_AppliesPermanentGrowth()
	{
		var card = CreateCard(true, "Attacker");
		var cs = card.GetComponent<CardScript>();
		cs.printedAttack = 2;
		cs.ModifyAttack(1);
		var atk = CreateEffect<AttackEffect>(card);

		EffectChainManager.MakeANewEffectRecorder(card, atk.gameObject);
		atk.Attack();
		EffectChainManager.Me.CloseOpenedChain();

		Assert.AreEqual(97, EnemyStatus.hp, "2 base + 1 growth = 3 damage");
	}

	[Test]
	public void Attack_AppliesThisRoundModifierUntilReset()
	{
		var card = CreateCard(true, "Attacker");
		var cs = card.GetComponent<CardScript>();
		cs.printedAttack = 3;
		cs.ModifyAttackThisRound(-1);
		var atk = CreateEffect<AttackEffect>(card);

		EffectChainManager.MakeANewEffectRecorder(card, atk.gameObject);
		atk.Attack();
		EffectChainManager.Me.CloseOpenedChain();
		Assert.AreEqual(98, EnemyStatus.hp, "3 - 1 this round = 2 damage");

		cs.ResetRoundAttackModifiers();
		EffectChainManager.MakeANewEffectRecorder(card, atk.gameObject);
		atk.Attack();
		EffectChainManager.Me.CloseOpenedChain();
		Assert.AreEqual(95, EnemyStatus.hp, "After round reset: 3 damage again");
	}

	[Test]
	public void Attack_ResolvesDynamicAttackLive()
	{
		var card = CreateCard(true, "Attacker");
		var cs = card.GetComponent<CardScript>();
		cs.printedAttack = 1;
		cs.ModifyAttack(5);
		int dynamicValue = 7;
		cs.SetAttackResolver(() => dynamicValue);
		var atk = CreateEffect<AttackEffect>(card);

		EffectChainManager.MakeANewEffectRecorder(card, atk.gameObject);
		atk.Attack();
		EffectChainManager.Me.CloseOpenedChain();
		Assert.AreEqual(93, EnemyStatus.hp, "Resolver wins over base + growth");

		dynamicValue = 10;
		EffectChainManager.MakeANewEffectRecorder(card, atk.gameObject);
		atk.Attack();
		EffectChainManager.Me.CloseOpenedChain();
		Assert.AreEqual(83, EnemyStatus.hp, "Resolver re-read at settlement time");
	}

	[Test]
	public void Attack_RaisesOnAnyCardAttackedOncePerSegment()
	{
		var card = CreateCard(true, "Attacker");
		var cs = card.GetComponent<CardScript>();
		cs.printedAttack = 2;
		cs.extraAttackTimes = 1;
		var atk = CreateEffect<AttackEffect>(card);

		int attackCount = 0;
		RegisterEventCallback(GameEventStorage.onAnyCardAttacked, () => attackCount++);

		EffectChainManager.MakeANewEffectRecorder(card, atk.gameObject);
		atk.Attack();
		EffectChainManager.Me.CloseOpenedChain();

		Assert.AreEqual(2, attackCount, "Per-segment redesign 2026-09-05: 2 segments -> 2 attack events");
	}

	[Test]
	public void Attack_ZeroAttackRaisesAttackEventsPerOwnerSide()
	{
		var card = CreateCard(true, "Attacker");
		var atk = CreateEffect<AttackEffect>(card);
		int ownerAny = 0;
		int ownerFriendly = 0;
		int enemyAny = 0;
		RegisterEventCallback(GameEventStorage.onAnyCardAttacked, () => ownerAny++);
		RegisterEventCallback(GameEventStorage.onAnyFriendlyCardAttacked, () => ownerFriendly++);
		RegisterEventCallback(GameEventStorage.onAnyCardAttacked, () => enemyAny++, EnemyStatus);

		EffectChainManager.MakeANewEffectRecorder(card, atk.gameObject);
		atk.Attack();
		EffectChainManager.Me.CloseOpenedChain();

		Assert.AreEqual(1, ownerAny, "0-attack owner dry swing raises onAnyCardAttacked on owner side");
		Assert.AreEqual(1, ownerFriendly, "0-attack owner dry swing raises onAnyFriendlyCardAttacked on owner side");
		Assert.AreEqual(0, enemyAny, "0-attack owner dry swing does not reach enemy-side listeners");
		Assert.AreSame(card.GetComponent<CardScript>(), CombatManager.lastCardAttacked, "lastCardAttacked updates on dry swing");

		var enemyCard = CreateCard(false, "EnemyAttacker");
		var enemyAtk = CreateEffect<AttackEffect>(enemyCard);
		EffectChainManager.MakeANewEffectRecorder(enemyCard, enemyAtk.gameObject);
		enemyAtk.Attack();
		EffectChainManager.Me.CloseOpenedChain();

		Assert.AreEqual(1, ownerAny, "Enemy dry swing does not reach owner-side listeners");
		Assert.AreEqual(1, enemyAny, "0-attack enemy dry swing raises onAnyCardAttacked on enemy side");
	}

	[Test]
	public void AttackSelf_DealsAttackToSelf()
	{
		var card = CreateCard(true, "SelfAttacker");
		var cs = card.GetComponent<CardScript>();
		cs.printedAttack = 3;
		cs.extraAttackTimes = 1;
		var atk = CreateEffect<AttackEffect>(card);

		EffectChainManager.MakeANewEffectRecorder(card, atk.gameObject);
		atk.AttackSelf();
		EffectChainManager.Me.CloseOpenedChain();

		Assert.AreEqual(94, OwnerStatus.hp, "2 segments x 3 attack = 6 self damage");
	}

	[Test]
	public void AttackSelf_ZeroAttackDrySwingsAndRaisesFriendlyAttackEvents()
	{
		var card = CreateCard(true, "SelfAttacker");
		var atk = CreateEffect<AttackEffect>(card);
		OwnerStatus.shield = 5;
		int anyCount = 0;
		int friendlyCount = 0;
		int enemyFriendlyCount = 0;
		RegisterEventCallback(GameEventStorage.onAnyCardAttacked, () => anyCount++);
		RegisterEventCallback(GameEventStorage.onAnyFriendlyCardAttacked, () => friendlyCount++);
		RegisterEventCallback(GameEventStorage.onAnyFriendlyCardAttacked, () => enemyFriendlyCount++, EnemyStatus);
		int dmgEvents = 0;
		RegisterDamageEventListeners(() => dmgEvents++);

		EffectChainManager.MakeANewEffectRecorder(card, atk.gameObject);
		atk.AttackSelf();
		var requests = CollectAttackRequests();
		EffectChainManager.Me.CloseOpenedChain();

		Assert.AreEqual(100, OwnerStatus.hp, "0-attack self dry swing loses no HP");
		Assert.AreEqual(5, OwnerStatus.shield, "0-attack self dry swing loses no shield");
		Assert.AreEqual(0, dmgEvents, "0-attack self dry swing raises no damage events");
		Assert.AreEqual(1, anyCount, "0-attack self dry swing raises onAnyCardAttacked");
		Assert.AreEqual(1, friendlyCount, "0-attack self dry swing raises onAnyFriendlyCardAttacked per ruling");
		Assert.AreEqual(0, enemyFriendlyCount, "Owner self dry swing does not reach enemy listeners");
		Assert.AreEqual(1, requests.Count, "Self dry swing captures 1 Attack request");
		Assert.IsFalse(requests[0].isAttackingEnemy, "Owner self-attack dry swing matches DecreaseMyHp isAttackingEnemy=false");
		Assert.IsNull(requests[0].onHit, "Self dry swing has no HP-commit callback");
	}

	[Test]
	public void Attack_RaisesOnAnyFriendlyCardAttackedOncePerSegment()
	{
		var card = CreateCard(true, "Attacker");
		var cs = card.GetComponent<CardScript>();
		cs.printedAttack = 2;
		cs.extraAttackTimes = 1;
		var atk = CreateEffect<AttackEffect>(card);

		int attackCount = 0;
		RegisterEventCallback(GameEventStorage.onAnyFriendlyCardAttacked, () => attackCount++);

		EffectChainManager.MakeANewEffectRecorder(card, atk.gameObject);
		atk.Attack();
		EffectChainManager.Me.CloseOpenedChain();

		Assert.AreEqual(2, attackCount, "Per-segment redesign 2026-09-05: 2 segments -> 2 friendly attack events");
	}

	[Test]
	public void Attack_FiresSameReactorOncePerSegment()
	{
		// RELIC_HIVE-style regression: a card reacting to the attack event through a REAL
		// CostNEffectContainer invocation must fire once PER SEGMENT — EndAttackSegmentScope
		// scope-closes its recorder so the chain pair guard does not block segment 2+.
		var attacker = CreateCard(true, "Attacker");
		var cs = attacker.GetComponent<CardScript>();
		cs.printedAttack = 2;
		cs.extraAttackTimes = 1;
		var atk = CreateEffect<AttackEffect>(attacker);

		var reactor = CreateCard(true, "Reactor");
		// CreateCostContainer initializes the UnityEvents (null at runtime after AddComponent)
		// and injects _myCardScript — the raw AddComponent path would NRE on effectEvent.
		var container = CreateCostContainer(reactor);
		var listener = reactor.AddComponent<GameEventListener>();
		listener.@event = GameEventStorage.onAnyFriendlyCardAttacked;
		listener.response.AddListener(container.InvokeEffectEventVoid);
		GameEventStorage.onAnyFriendlyCardAttacked.RegisterListener(listener);
		int reactionCount = 0;
		container.effectEvent.AddListener(() => reactionCount++);

		EffectChainManager.MakeANewEffectRecorder(attacker, atk.gameObject);
		atk.Attack();
		EffectChainManager.Me.CloseOpenedChain();

		Assert.AreEqual(2, reactionCount, "2 segments -> the same reactor container fires once per segment");
	}

	[Test]
	public void AttackSelf_RaisesBothAttackEventsOncePerSegment()
	{
		var card = CreateCard(true, "SelfAttacker");
		var cs = card.GetComponent<CardScript>();
		cs.printedAttack = 2;
		cs.extraAttackTimes = 1;
		var atk = CreateEffect<AttackEffect>(card);

		int anyCount = 0;
		int friendlyCount = 0;
		RegisterEventCallback(GameEventStorage.onAnyCardAttacked, () => anyCount++);
		RegisterEventCallback(GameEventStorage.onAnyFriendlyCardAttacked, () => friendlyCount++);

		EffectChainManager.MakeANewEffectRecorder(card, atk.gameObject);
		atk.AttackSelf();
		EffectChainManager.Me.CloseOpenedChain();

		Assert.AreEqual(96, OwnerStatus.hp, "2 segments x 2 attack = 4 self damage");
		Assert.AreEqual(2, anyCount, "Self-attack raises onAnyCardAttacked once per segment");
		Assert.AreEqual(2, friendlyCount, "Self-attack also raises onAnyFriendlyCardAttacked once per segment (ruling 2026-12-15)");
	}

	[Test]
	public void AttackSelf_DeliversFriendlyEventOnlyToAttackerFaction()
	{
		var ownerAttacker = CreateCard(true, "OwnerSelfAttacker");
		ownerAttacker.GetComponent<CardScript>().printedAttack = 2;
		var ownerAttack = CreateEffect<AttackEffect>(ownerAttacker);

		var enemyAttacker = CreateCard(false, "EnemySelfAttacker");
		enemyAttacker.GetComponent<CardScript>().printedAttack = 2;
		var enemyAttack = CreateEffect<AttackEffect>(enemyAttacker);

		int ownerSideHears = 0;
		int enemySideHears = 0;
		RegisterEventCallback(GameEventStorage.onAnyFriendlyCardAttacked, () => ownerSideHears++);
		RegisterEventCallback(GameEventStorage.onAnyFriendlyCardAttacked, () => enemySideHears++, EnemyStatus);

		EffectChainManager.MakeANewEffectRecorder(ownerAttacker, ownerAttack.gameObject);
		ownerAttack.AttackSelf();
		EffectChainManager.Me.CloseOpenedChain();

		Assert.AreEqual(1, ownerSideHears, "Owner card's self-attack reaches owner-side listeners");
		Assert.AreEqual(0, enemySideHears, "Owner card's self-attack must not reach enemy-side listeners");

		EffectChainManager.MakeANewEffectRecorder(enemyAttacker, enemyAttack.gameObject);
		enemyAttack.AttackSelf();
		EffectChainManager.Me.CloseOpenedChain();

		Assert.AreEqual(1, ownerSideHears, "Enemy card's self-attack must not reach owner-side listeners");
		Assert.AreEqual(1, enemySideHears, "Enemy card's self-attack reaches enemy-side listeners");
	}

	[Test]
	public void Attack_DeliversFactionFilteredByAttacker()
	{
		var friendlyAttacker = CreateCard(true, "FriendlyAttacker");
		friendlyAttacker.GetComponent<CardScript>().printedAttack = 2;
		var atkFriendly = CreateEffect<AttackEffect>(friendlyAttacker);

		var enemyAttacker = CreateCard(false, "EnemyAttacker");
		enemyAttacker.GetComponent<CardScript>().printedAttack = 2;
		var atkEnemy = CreateEffect<AttackEffect>(enemyAttacker);

		int ownerSideHears = 0;
		int enemySideHears = 0;
		RegisterEventCallback(GameEventStorage.onAnyCardAttacked, () => ownerSideHears++);
		RegisterEventCallback(GameEventStorage.onAnyCardAttacked, () => enemySideHears++, EnemyStatus);

		EffectChainManager.MakeANewEffectRecorder(enemyAttacker, atkEnemy.gameObject);
		atkEnemy.Attack();
		EffectChainManager.Me.CloseOpenedChain();

		Assert.AreEqual(0, ownerSideHears, "Enemy attack must not reach owner-side listeners");
		Assert.AreEqual(1, enemySideHears, "Enemy attack reaches enemy-side listeners");

		EffectChainManager.MakeANewEffectRecorder(friendlyAttacker, atkFriendly.gameObject);
		atkFriendly.Attack();
		EffectChainManager.Me.CloseOpenedChain();

		Assert.AreEqual(1, ownerSideHears, "Friendly attack reaches owner-side listeners");
		Assert.AreEqual(1, enemySideHears, "Friendly attack must not reach enemy-side listeners");
	}

	[Test]
	public void Attack_SetsLastCardAttackedContext()
	{
		var card = CreateCard(true, "Attacker");
		var cs = card.GetComponent<CardScript>();
		cs.printedAttack = 2;
		var atk = CreateEffect<AttackEffect>(card);

		EffectChainManager.MakeANewEffectRecorder(card, atk.gameObject);
		atk.Attack();
		EffectChainManager.Me.CloseOpenedChain();

		Assert.AreEqual(cs, CombatManager.lastCardAttacked, "lastCardAttacked tracks the attacking card");
	}

	[Test]
	public void AttackTimesBasedOnOpponentBuriedCount_SegmentsAndRaisesAttackEvent()
	{
		var card = CreateCard(true, "BoneCombo");
		var cs = card.GetComponent<CardScript>();
		cs.printedAttack = 2;
		var atk = CreateEffect<AttackEffect>(card);

		ValueTrackerManager.enemyCardsBuriedCountRef.value = 3;

		int attackCount = 0;
		RegisterEventCallback(GameEventStorage.onAnyCardAttacked, () => attackCount++);

		EffectChainManager.MakeANewEffectRecorder(card, atk.gameObject);
		atk.AttackTimesBasedOnOpponentBuriedCount();
		EffectChainManager.Me.CloseOpenedChain();

		Assert.AreEqual(94, EnemyStatus.hp, "3 segments x 2 attack = 6 damage");
		Assert.AreEqual(3, attackCount, "Dynamic segment count still fires the attack event once per segment");
	}

	[Test]
	public void AttackTimesBasedOnIntSO_SegmentsFromIntSO()
	{
		var card = CreateCard(true, "BodyCanon");
		var cs = card.GetComponent<CardScript>();
		cs.printedAttack = 3;
		var atk = CreateEffect<AttackEffect>(card);

		var intSO = CreateScriptableObject<IntSO>();
		intSO.value = 2;
		var ownerField = typeof(HPAlterEffect).GetField("ownerIntSO", BindingFlags.Public | BindingFlags.Instance);
		Assert.IsNotNull(ownerField, "ownerIntSO field must exist on HPAlterEffect");
		ownerField.SetValue(atk, intSO);

		EffectChainManager.MakeANewEffectRecorder(card, atk.gameObject);
		atk.AttackTimesBasedOnIntSO();
		EffectChainManager.Me.CloseOpenedChain();

		Assert.AreEqual(94, EnemyStatus.hp, "2 segments x 3 attack = 6 damage");
	}

	[Test]
	public void AttackSelf_RealRelicHive_GeneratesBeliever()
	{
		GameObject hive = null;
		try
		{
			hive = InstantiatePrefabCard("Assets/Prefabs/Cards/4.0/2_Rare/RELIC_HIVE.prefab", OwnerStatus, 201);
			CombatManager.combinedDeckZone.Add(hive);
			var attacker = CreateCard(true, "HiveSelfAttacker");
			attacker.GetComponent<CardScript>().printedAttack = 1;
			var atk = CreateEffect<AttackEffect>(attacker);

			EffectChainManager.MakeANewEffectRecorder(attacker, atk.gameObject);
			atk.AttackSelf();
			EffectChainManager.Me.CloseOpenedChain();
			EffectChainManager.Me.ResetGenerationGuards();

			Assert.AreEqual(1, CountDeckCards("RIFT"),
				"RELIC_HIVE's real prefab listener generates one believer from the self-attack");
		}
		finally
		{
			EffectChainManager.Me.CloseOpenedChain();
			EffectChainManager.Me.ResetGenerationGuards();
			CombatManager.combinedDeckZone.Clear();
			if (hive != null) UnityEngine.Object.DestroyImmediate(hive);
		}
	}

	[Test]
	public void AttackSelf_RealRelicAttackHex_EnhancesEnemyCurse()
	{
		GameObject hex = null;
		GameObject curse = null;
		try
		{
			GameEventStorage.curseCardTypeID.value = "JU_ON";
			hex = InstantiatePrefabCard("Assets/Prefabs/Cards/4.0/2_Rare/RELIC_ATTACK_HEX.prefab", OwnerStatus, 202);
			curse = InstantiatePrefabCard(
				"Assets/Prefabs/Cards/3.0 no cost (current)/_DONT INCLUDE/Token/JU_ON.prefab", EnemyStatus, 203);
			CombatManager.combinedDeckZone.Add(hex);
			CombatManager.combinedDeckZone.Add(curse);
			var curseScript = curse.GetComponent<CardScript>();

			var attacker = CreateCard(true, "HexSelfAttacker");
			attacker.GetComponent<CardScript>().printedAttack = 1;
			var atk = CreateEffect<AttackEffect>(attacker);

			EffectChainManager.MakeANewEffectRecorder(attacker, atk.gameObject);
			atk.AttackSelf();
			EffectChainManager.Me.CloseOpenedChain();
			EffectChainManager.Me.ResetGenerationGuards();

			Assert.AreEqual(1, curseScript.GetAttack(),
				"RELIC_ATTACK_HEX's real prefab listener enhances the enemy curse from the self-attack");
			Assert.AreEqual(99, OwnerStatus.hp, "The self-attack still damages its owner");
			Assert.AreEqual(100, EnemyStatus.hp, "The enemy curse enhancement does not deal immediate damage");
		}
		finally
		{
			EffectChainManager.Me.CloseOpenedChain();
			EffectChainManager.Me.ResetGenerationGuards();
			CombatManager.combinedDeckZone.Clear();
			if (hex != null) UnityEngine.Object.DestroyImmediate(hex);
			if (curse != null) UnityEngine.Object.DestroyImmediate(curse);
		}
	}

	[Test]
	public void AttackSelf_RealRelicAttackBurial_BuriesLiveZoneTop()
	{
		GameObject relic = null;
		GameObject start = null;
		GameObject bottomFodder = null;
		GameObject topTarget = null;
		try
		{
			relic = InstantiatePrefabCard("Assets/Prefabs/Cards/4.0/1_Uncommon/RELIC_ATTACK_BURIAL.prefab", OwnerStatus, 204);
			start = CreateStartCard();
			bottomFodder = CreateCard(true, "BottomFodder");
			topTarget = CreateCard(true, "TopTarget");
			CombatManager.combinedDeckZone.Add(relic);
			CombatManager.combinedDeckZone.Add(start);
			CombatManager.combinedDeckZone.Add(bottomFodder);
			CombatManager.combinedDeckZone.Add(topTarget);

			var attacker = CreateCard(true, "BurialSelfAttacker");
			attacker.GetComponent<CardScript>().printedAttack = 1;
			var atk = CreateEffect<AttackEffect>(attacker);

			EffectChainManager.MakeANewEffectRecorder(attacker, atk.gameObject);
			atk.AttackSelf();
			EffectChainManager.Me.CloseOpenedChain();
			EffectChainManager.Me.ResetGenerationGuards();

			Assert.AreEqual(4, CombatManager.combinedDeckZone.Count, "Bury moves a card; it does not remove it");
			Assert.AreSame(topTarget, CombatManager.combinedDeckZone[0],
				"RELIC_ATTACK_BURIAL's real prefab listener buries the live-zone top card from the self-attack");
			Assert.AreSame(relic, CombatManager.combinedDeckZone[1], "The passive stays below the Start Card");
		}
		finally
		{
			EffectChainManager.Me.CloseOpenedChain();
			EffectChainManager.Me.ResetGenerationGuards();
			CombatManager.combinedDeckZone.Clear();
			if (relic != null) UnityEngine.Object.DestroyImmediate(relic);
			if (start != null) UnityEngine.Object.DestroyImmediate(start);
			if (bottomFodder != null) UnityEngine.Object.DestroyImmediate(bottomFodder);
			if (topTarget != null) UnityEngine.Object.DestroyImmediate(topTarget);
		}
	}

	private GameObject InstantiatePrefabCard(string path, PlayerStatusSO owner, int cardId)
	{
		var prefab = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>(path);
		Assert.IsNotNull(prefab, "missing prefab: " + path);
		var parent = owner == OwnerStatus ? CombatManager.playerDeckParent.transform : CombatManager.enemyDeckParent.transform;
		var card = UnityEngine.Object.Instantiate(prefab, parent);
		var cs = card.GetComponent<CardScript>();
		cs.cardID = cardId;
		cs.myStatusRef = owner;
		cs.theirStatusRef = owner == OwnerStatus ? EnemyStatus : OwnerStatus;
		BridgeCard(card);
		return card;
	}

	private int CountDeckCards(string cardTypeID)
	{
		int count = 0;
		foreach (var card in CombatManager.combinedDeckZone)
		{
			var cs = card != null ? card.GetComponent<CardScript>() : null;
			if (cs != null && cs.cardTypeID == cardTypeID) count++;
		}
		return count;
	}

	[Test]
	public void AttackTimes_AllZeroMultiSegmentSwingsOriginalSegmentCount()
	{
		var card = CreateCard(true, "ZeroMulti");
		var cs = card.GetComponent<CardScript>();
		cs.printedAttack = 0;
		cs.extraAttackTimes = 2;
		var atk = CreateEffect<AttackEffect>(card);
		int attackEvents = 0;
		RegisterEventCallback(GameEventStorage.onAnyCardAttacked, () => attackEvents++);

		EffectChainManager.MakeANewEffectRecorder(card, atk.gameObject);
		atk.Attack();
		var requests = CollectAttackRequests();
		EffectChainManager.Me.CloseOpenedChain();

		Assert.AreEqual(3, requests.Count, "Attack x3 at 0 attack swings all 3 segments");
		Assert.AreEqual(3, attackEvents, "Each of the 3 dry-swing segments raises attack event");
		Assert.AreEqual(100, EnemyStatus.hp, "All 3 dry-swing segments deal 0 damage");
	}

	[Test]
	public void AttackTimes_NegativeComputedDamageDrySwingsWithoutHealing()
	{
		var card = CreateCard(true, "WeakenedMulti");
		var cs = card.GetComponent<CardScript>();
		cs.printedAttack = 1;
		cs.attackGrowth = -4;
		var atk = CreateEffect<AttackEffect>(card);
		Assert.AreEqual(0, cs.GetAttack(), "GetAttack floors negative totals to 0");
		atk.extraDmg = -2;

		EffectChainManager.MakeANewEffectRecorder(card, atk.gameObject);
		atk.AttackTimes(2);
		var requests = CollectAttackRequests();
		EffectChainManager.Me.CloseOpenedChain();

		Assert.AreEqual(100, EnemyStatus.hp, "Negative computed damage dry swings instead of healing enemy");
		Assert.AreEqual(2, requests.Count, "Both negative-damage segments dry swing");
		Assert.IsTrue(requests.TrueForAll(r => r.onHit == null), "All dry-swing requests omit onHit");
	}

	[Test]
	public void AttackTimes_RecomputesAttackEachSegment_DropsToZeroAfterFirstHit()
	{
		var card = CreateCard(true, "DecayAttacker");
		var cs = card.GetComponent<CardScript>();
		cs.printedAttack = 3;
		var atk = CreateEffect<AttackEffect>(card);
		int attackEvents = 0;
		RegisterEventCallback(GameEventStorage.onAnyCardAttacked, () =>
		{
			attackEvents++;
			if (attackEvents == 1) cs.ModifyAttackThisRound(-3);
		});

		EffectChainManager.MakeANewEffectRecorder(card, atk.gameObject);
		atk.AttackTimes(3);
		var requests = CollectAttackRequests();
		EffectChainManager.Me.CloseOpenedChain();

		Assert.AreEqual(97, EnemyStatus.hp, "Segment 1 deals 3 damage; segments 2 and 3 dry swing at 0 attack");
		Assert.AreEqual(3, attackEvents, "All 3 segments raise attack events");
		Assert.AreEqual(3, requests.Count, "All 3 segments capture Attack requests");
		Assert.IsNotNull(requests[0].onHit, "First segment is a normal damaging hit");
		Assert.IsNull(requests[1].onHit, "Second segment is a dry swing");
		Assert.IsNull(requests[2].onHit, "Third segment is a dry swing");
	}

	[Test]
	public void AttackTimes_ZeroOrNegativeTimesStillNoOps()
	{
		var card = CreateCard(true, "Attacker");
		var atk = CreateEffect<AttackEffect>(card);
		int attackEvents = 0;
		RegisterEventCallback(GameEventStorage.onAnyCardAttacked, () => attackEvents++);

		EffectChainManager.MakeANewEffectRecorder(card, atk.gameObject);
		atk.AttackTimes(0);
		atk.AttackTimes(-2);
		var requests = CollectAttackRequests();
		EffectChainManager.Me.CloseOpenedChain();

		Assert.AreEqual(0, requests.Count, "times <= 0 never swings");
		Assert.AreEqual(0, attackEvents, "times <= 0 raises no attack events");
	}

	[Test]
	public void AttackTimes_DrySwingUnderBloodPactDoesNotEnhanceEnemyCurse()
	{
		GameEventStorage.curseCardTypeID.value = "JU_ON";
		var card = CreateCard(true, "PactDryAttacker");
		card.GetComponent<CardScript>().printedAttack = 0;
		var atk = CreateEffect<AttackEffect>(card);
		ValueTrackerManager.bloodPactOwnerThisRoundRef.value = 1;
		int attackEvents = 0;
		RegisterEventCallback(GameEventStorage.onAnyCardAttacked, () => attackEvents++);

		EffectChainManager.MakeANewEffectRecorder(card, atk.gameObject);
		atk.AttackTimes(2);
		EffectChainManager.Me.CloseOpenedChain();

		Assert.AreEqual(100, EnemyStatus.hp, "Dry swing deals no HP damage under blood pact");
		Assert.AreEqual(0, CountDeckCards("JU_ON"), "Dry swing does not trigger blood-pact curse enhancement/creation");
		Assert.AreEqual(2, attackEvents, "Dry swing still raises attack events under blood pact");
	}

	[Test]
	public void AttackTimes_DrySwingLeavesShieldUntouched()
	{
		var card = CreateCard(true, "ShieldTester");
		card.GetComponent<CardScript>().printedAttack = 0;
		EnemyStatus.shield = 10;
		var atk = CreateEffect<AttackEffect>(card);

		EffectChainManager.MakeANewEffectRecorder(card, atk.gameObject);
		atk.Attack();
		EffectChainManager.Me.CloseOpenedChain();

		Assert.AreEqual(10, EnemyStatus.shield, "Dry swing does not absorb through shield");
		Assert.AreEqual(100, EnemyStatus.hp, "Dry swing does not touch HP");
	}

	[Test]
	public void AttackTimes_ExtraDmgRescuesZeroPrintedAttack()
	{
		var card = CreateCard(true, "ExtraDmgAttacker");
		card.GetComponent<CardScript>().printedAttack = 0;
		var atk = CreateEffect<AttackEffect>(card);
		atk.extraDmg = 2;
		int attackEvents = 0;
		RegisterEventCallback(GameEventStorage.onAnyCardAttacked, () => attackEvents++);

		EffectChainManager.MakeANewEffectRecorder(card, atk.gameObject);
		atk.Attack();
		var requests = CollectAttackRequests();
		EffectChainManager.Me.CloseOpenedChain();

		Assert.AreEqual(98, EnemyStatus.hp, "extraDmg > 0 makes ComputeTotalDamage() positive -> normal hit");
		Assert.AreEqual(1, attackEvents, "Normal hit raises 1 attack event");
		Assert.AreEqual(1, requests.Count);
		Assert.IsNotNull(requests[0].onHit, "Positive total damage uses normal damage request path");
	}

	[Test]
	public void AttackSelf_DrySwingEnemyFactionDeliversToEnemyListenersOnly()
	{
		var card = CreateCard(false, "EnemySelfAttacker");
		card.GetComponent<CardScript>().printedAttack = 0;
		var atk = CreateEffect<AttackEffect>(card);
		int ownerFriendly = 0;
		int enemyAny = 0;
		int enemyFriendly = 0;
		RegisterEventCallback(GameEventStorage.onAnyFriendlyCardAttacked, () => ownerFriendly++);
		RegisterEventCallback(GameEventStorage.onAnyCardAttacked, () => enemyAny++, EnemyStatus);
		RegisterEventCallback(GameEventStorage.onAnyFriendlyCardAttacked, () => enemyFriendly++, EnemyStatus);

		EffectChainManager.MakeANewEffectRecorder(card, atk.gameObject);
		atk.AttackSelfTimes(2);
		var requests = CollectAttackRequests();
		EffectChainManager.Me.CloseOpenedChain();

		Assert.AreEqual(0, ownerFriendly, "Enemy self dry swing does not reach owner listeners");
		Assert.AreEqual(2, enemyAny, "Enemy self dry swing raises onAnyCardAttacked on enemy side per segment");
		Assert.AreEqual(2, enemyFriendly, "Enemy self dry swing raises onAnyFriendlyCardAttacked on enemy side per segment");
		Assert.AreEqual(2, requests.Count);
		Assert.IsTrue(requests.TrueForAll(r => r.isAttackingEnemy && r.onHit == null),
			"Enemy self dry swing matches DecreaseMyHp isAttackingEnemy=true and captures no HP commit");
		Assert.AreEqual(100, EnemyStatus.hp);
		Assert.AreEqual(100, OwnerStatus.hp);
	}

	[Test]
	public void GraveRobber_EmptyGrave_FullContainerProducesExactlyOneDrySwing()
	{
		GameObject robber = null;
		GameObject start = null;
		GameObject stale = null;
		try
		{
			robber = InstantiatePrefabCard("Assets/Prefabs/Cards/4.0/1_Uncommon/GRAVE_ROBBER.prefab", OwnerStatus, 301);
			var robberCs = robber.GetComponent<CardScript>();
			robberCs.cardType = EnumStorage.CardType.Creature;
			robberCs.attackGrowth = 4; // must be ignored by forced dry swing on miss
			start = CreateStartCard();
			CombatManager.combinedDeckZone.Add(start);
			stale = CreateCard(false, "StaleRevivedEnemy");
			stale.GetComponent<CardScript>().printedAttack = 7;
			CombatManager.lastCardRevived = stale.GetComponent<CardScript>();

			var container = FindRobberContainer(robber);
			Assert.IsNotNull(container, "GRAVE_ROBBER prefab container exists");

			int attackEvents = 0;
			RegisterEventCallback(GameEventStorage.onAnyCardAttacked, () => attackEvents++);
			int dmgEvents = 0;
			RegisterDamageEventListeners(() => dmgEvents++);

			EffectChainManager.MakeANewEffectRecorder(robber, container.gameObject);
			container.InvokeEffectEventVoid();
			EffectChainManager.Me.CloseOpenedChain();
			var requests = CollectAttackRequests();

			Assert.IsNull(CombatManager.lastCardRevived, "Empty-grave revive clears stale lastCardRevived");
			Assert.AreEqual(-1, robberCs.attackSnapshotValue, "Miss must not snapshot stale card's attack (7)");
			Assert.AreEqual(100, EnemyStatus.hp, "Miss dry swing deals 0 damage even with robber attackGrowth=4 and stale attack 7");
			Assert.AreEqual(100, OwnerStatus.hp);
			Assert.AreEqual(0, dmgEvents, "Miss dry swing raises no damage events");
			Assert.AreEqual(1, requests.Count, "Container chain produces exactly 1 dry-swing Attack request (no double swing)");
			Assert.AreEqual(robber, requests[0].attackerCard);
			Assert.IsTrue(requests[0].isAttackingEnemy);
			Assert.IsNull(requests[0].onHit);
			Assert.AreEqual(1, attackEvents, "Miss produces exactly 1 attack event");
		}
		finally
		{
			EffectChainManager.Me.CloseOpenedChain();
			EffectChainManager.Me.ResetGenerationGuards();
			CombatManager.combinedDeckZone.Clear();
			if (robber != null) UnityEngine.Object.DestroyImmediate(robber);
			if (start != null) UnityEngine.Object.DestroyImmediate(start);
			if (stale != null) UnityEngine.Object.DestroyImmediate(stale);
		}
	}

	[Test]
	public void GraveRobber_MissForcedDrySwingDoesNotLeakIntoNextAttack()
	{
		GameObject robber = null;
		GameObject start = null;
		try
		{
			robber = CreateCard(true, "RobberDirect");
			var robberCs = robber.GetComponent<CardScript>();
			robberCs.cardType = EnumStorage.CardType.Creature;
			robberCs.printedAttack = 0;
			start = CreateStartCard();
			CombatManager.combinedDeckZone.Add(start);

			var rev = CreateEffect<ReviveEffect>(robber);
			rev.targetSelector.sort = CardSelector.SelectorSort.MaxAttack;
			var effect = CreateEffect<GraveRobberEffect>(robber);
			effect.reviveEngine = rev;
			var atk = robber.GetComponentInChildren<AttackEffect>(true);
			if (atk == null) atk = CreateEffect<AttackEffect>(robber);

			int attackEvents = 0;
			RegisterEventCallback(GameEventStorage.onAnyCardAttacked, () => attackEvents++);

			effect.ReviveStrongestEnemyAndSnapshot();
			int beforeMiss = CountAttackRequests();
			EffectChainManager.MakeANewEffectRecorder(robber, atk.gameObject);
			atk.Attack();
			EffectChainManager.Me.CloseOpenedChain();
			var afterMissAll = CollectAttackRequests();
			var missRequests = afterMissAll.GetRange(beforeMiss, afterMissAll.Count - beforeMiss);
			Assert.AreEqual(1, missRequests.Count, "Miss arms 1 forced dry swing consumed by the paired Attack()");
			Assert.IsNull(missRequests[0].onHit);
			Assert.AreEqual(100, EnemyStatus.hp);

			robberCs.printedAttack = 3;
			int beforeNormal = CountAttackRequests();
			EffectChainManager.MakeANewEffectRecorder(robber, atk.gameObject);
			atk.Attack();
			EffectChainManager.Me.CloseOpenedChain();
			var afterNormalAll = CollectAttackRequests();
			var normalRequests = afterNormalAll.GetRange(beforeNormal, afterNormalAll.Count - beforeNormal);

			Assert.AreEqual(1, normalRequests.Count);
			Assert.IsNotNull(normalRequests[0].onHit, "Following normal Attack is not a forced dry swing");
			Assert.AreEqual(97, EnemyStatus.hp, "Following normal Attack deals 3 damage");
			Assert.AreEqual(2, attackEvents);
		}
		finally
		{
			EffectChainManager.Me.CloseOpenedChain();
			EffectChainManager.Me.ResetGenerationGuards();
			CombatManager.combinedDeckZone.Clear();
			if (robber != null) UnityEngine.Object.DestroyImmediate(robber);
			if (start != null) UnityEngine.Object.DestroyImmediate(start);
		}
	}

	[Test]
	public void GraveRobber_WithEnemyGraveCreature_RevivesMaxAttackSnapshotsAndAttacks()
	{
		GameObject robber = null;
		GameObject start = null;
		GameObject victim = null;
		GameObject weaker = null;
		try
		{
			robber = InstantiatePrefabCard("Assets/Prefabs/Cards/4.0/1_Uncommon/GRAVE_ROBBER.prefab", OwnerStatus, 302);
			var robberCs = robber.GetComponent<CardScript>();
			robberCs.cardType = EnumStorage.CardType.Creature;

			victim = CreateCard(false, "StrongEnemyGraveCard");
			var victimCs = victim.GetComponent<CardScript>();
			victimCs.cardType = EnumStorage.CardType.Creature;
			victimCs.printedAttack = 5;
			weaker = CreateCard(false, "WeakEnemyGraveCard");
			var weakCs = weaker.GetComponent<CardScript>();
			weakCs.cardType = EnumStorage.CardType.Creature;
			weakCs.printedAttack = 2;
			start = CreateStartCard();
			CombatManager.combinedDeckZone.Add(victim);
			CombatManager.combinedDeckZone.Add(weaker);
			CombatManager.combinedDeckZone.Add(start);
			CombatManager.lastCardRevived = weakCs;

			var container = FindRobberContainer(robber);
			Assert.IsNotNull(container);

			int attackEvents = 0;
			RegisterEventCallback(GameEventStorage.onAnyCardAttacked, () => attackEvents++);

			EffectChainManager.MakeANewEffectRecorder(robber, container.gameObject);
			container.InvokeEffectEventVoid();
			EffectChainManager.Me.CloseOpenedChain();
			var requests = CollectAttackRequests();

			Assert.AreSame(victimCs, CombatManager.lastCardRevived, "Strongest enemy (atk 5) revived over atk 2 and stale");
			Assert.AreEqual(5, robberCs.attackSnapshotValue, "Snapshot holds revived card's live attack");
			Assert.AreEqual(5, robberCs.GetAttack(), "GetAttack reads snapshot");
			Assert.AreEqual(0, robberCs.attackGrowth, "Pre-snapshot growth residue cleared");
			Assert.AreEqual(95, EnemyStatus.hp, "Robber attacks for snapshotted 5");
			Assert.AreEqual(1, attackEvents, "Successful revive attacks once");
			Assert.AreEqual(1, requests.Count, "One Attack request on normal attack");
			Assert.IsNotNull(requests[0].onHit, "Normal attack has HP-commit callback (not dry swing)");
		}
		finally
		{
			EffectChainManager.Me.CloseOpenedChain();
			EffectChainManager.Me.ResetGenerationGuards();
			CombatManager.combinedDeckZone.Clear();
			if (robber != null) UnityEngine.Object.DestroyImmediate(robber);
			if (start != null) UnityEngine.Object.DestroyImmediate(start);
			if (victim != null) UnityEngine.Object.DestroyImmediate(victim);
			if (weaker != null) UnityEngine.Object.DestroyImmediate(weaker);
		}
	}

	[Test]
	public void ReviveTheirCards_EmptyGraveClearsStaleLastCardRevived()
	{
		var reviver = CreateCard(true, "Reviver");
		var rev = CreateEffect<ReviveEffect>(reviver);
		var start = CreateStartCard();
		var liveAboveStart = CreateCard(false, "LiveEnemyAboveStart");
		liveAboveStart.GetComponent<CardScript>().cardType = EnumStorage.CardType.Creature;
		liveAboveStart.GetComponent<CardScript>().printedAttack = 6;
		CombatManager.combinedDeckZone.Add(start);
		CombatManager.combinedDeckZone.Add(liveAboveStart);

		var stale = CreateCard(true, "StaleCard");
		stale.GetComponent<CardScript>().printedAttack = 9;
		CombatManager.lastCardRevived = stale.GetComponent<CardScript>();

		rev.ReviveTheirCards(1);

		Assert.IsNull(CombatManager.lastCardRevived, "Failed ReviveTheirCards clears stale lastCardRevived");
	}

	[Test]
	public void ReviveTheirCards_WithRevivableEnemyStillSetsLastCardRevived()
	{
		var reviver = CreateCard(true, "Reviver");
		var rev = CreateEffect<ReviveEffect>(reviver);
		var enemyGrave = CreateCard(false, "EnemyGraveCreature");
		var enemyCs = enemyGrave.GetComponent<CardScript>();
		enemyCs.cardType = EnumStorage.CardType.Creature;
		enemyCs.printedAttack = 4;
		var start = CreateStartCard();
		CombatManager.combinedDeckZone.Add(enemyGrave);
		CombatManager.combinedDeckZone.Add(start);

		var other = CreateCard(true, "OtherCard");
		CombatManager.lastCardRevived = other.GetComponent<CardScript>();

		rev.ReviveTheirCards(1);

		Assert.AreSame(enemyCs, CombatManager.lastCardRevived, "Successful revive writes lastCardRevived after clearing");
	}

	[Test]
	public void DrySwingPrefabCleanup_RiftAcolyteAndSacrificialSpiritHaveNoAttackLeftovers()
	{
		string[] paths =
		{
			"Assets/Prefabs/Cards/4.0/0_Common/RIFT_ACOLYTE.prefab",
			"Assets/Prefabs/Cards/4.0/0_Common/SACRIFICIAL_SPIRIT.prefab"
		};
		foreach (string path in paths)
		{
			var prefab = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>(path);
			Assert.IsNotNull(prefab, path);
			Assert.AreEqual(0, prefab.GetComponentsInChildren<AttackEffect>(true).Length, path + " has no leftover AttackEffect");

			foreach (var listener in prefab.GetComponentsInChildren<GameEventListener>(true))
			{
				Assert.GreaterOrEqual(listener.response.GetPersistentEventCount(), 1, path + " has no empty dead GameEventListener");
				AssertPersistentCallsValid(listener.response, path);
			}
			foreach (var container in prefab.GetComponentsInChildren<CostNEffectContainer>(true))
			{
				AssertPersistentCallsValid(container.effectEvent, path);
			}

			foreach (var warning in CardBenchDiagnostics.Inspect(prefab))
			{
				StringAssert.DoesNotContain(CardBenchDiagnostics.PrefixUnboundAttackEffect, warning, path);
				StringAssert.DoesNotContain(CardBenchDiagnostics.PrefixDescAttackNoEffect, warning, path);
				StringAssert.DoesNotContain(CardBenchDiagnostics.PrefixPrintedAttackNoEffect, warning, path);
			}
		}

		var acolyte = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>(paths[0]);
		Assert.AreEqual(2, acolyte.GetComponentsInChildren<GameEventListener>(true).Length, "RIFT_ACOLYTE keeps exactly its two real listeners");
		foreach (var listener in acolyte.GetComponentsInChildren<GameEventListener>(true))
		{
			Assert.IsNotNull(new UnityEditor.SerializedObject(listener).FindProperty("event").objectReferenceValue, "RIFT_ACOLYTE listener GameEvent wired");
			Assert.AreEqual(1, listener.response.GetPersistentEventCount(), "each RIFT_ACOLYTE listener invokes its own container once");
			Assert.AreEqual("InvokeEffectEventVoid", listener.response.GetPersistentMethodName(0));
			var targetContainer = listener.response.GetPersistentTarget(0) as CostNEffectContainer;
			Assert.IsNotNull(targetContainer, "listener target is a CostNEffectContainer");
			Assert.AreNotEqual(acolyte, targetContainer.gameObject, "no listener targets a root attack container");
		}
		Assert.AreEqual(2, CountContainerEffectMethodCalls(acolyte, "AddCardToMe"), "RIFT_ACOLYTE keeps both believer-grant container effect calls");
		var spirit = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>(paths[1]);
		Assert.AreEqual(1, spirit.GetComponentsInChildren<GameEventListener>(true).Length, "SACRIFICIAL_SPIRIT keeps its single OnMeRevealed listener");
		var spiritListener = spirit.GetComponentsInChildren<GameEventListener>(true)[0];
		Assert.AreEqual(2, spiritListener.response.GetPersistentEventCount(), "spirit listener invokes bury + enhance containers (dead attack call removed)");
		for (int i = 0; i < spiritListener.response.GetPersistentEventCount(); i++)
		{
			Assert.AreEqual("InvokeEffectEventVoid", spiritListener.response.GetPersistentMethodName(i));
			Assert.IsNotNull(spiritListener.response.GetPersistentTarget(i) as CostNEffectContainer);
		}
		Assert.AreEqual(1, CountContainerEffectMethodCalls(spirit, "BuryMyCards"), "SACRIFICIAL_SPIRIT keeps BuryMyCards");
		Assert.AreEqual(1, CountContainerEffectMethodCalls(spirit, "EnhanceCurse"), "SACRIFICIAL_SPIRIT keeps EnhanceCurse");
	}

	[Test]
	public void GraveRobberPrefabAudit_ReviveAndAttackWired()
	{
		var prefab = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>(
			"Assets/Prefabs/Cards/4.0/1_Uncommon/GRAVE_ROBBER.prefab");
		Assert.IsNotNull(prefab);
		Assert.AreEqual(1, prefab.GetComponentsInChildren<GraveRobberEffect>(true).Length);
		Assert.AreEqual(1, prefab.GetComponentsInChildren<AttackEffect>(true).Length);
		Assert.AreEqual(1, prefab.GetComponentsInChildren<ReviveEffect>(true).Length);
		var gr = prefab.GetComponentInChildren<GraveRobberEffect>(true);
		Assert.IsNotNull(gr.reviveEngine, "GRAVE_ROBBER reviveEngine wired in prefab");
		Assert.AreSame(prefab.GetComponentInChildren<AttackEffect>(true), gr.attackEffect, "GRAVE_ROBBER attackEffect explicitly wired in prefab");
		foreach (var warning in CardBenchDiagnostics.Inspect(prefab))
		{
			StringAssert.DoesNotContain(CardBenchDiagnostics.PrefixUnboundAttackEffect, warning);
		}
	}

	private List<AnimationRequest> CollectAttackRequests()
	{
		var result = new List<AnimationRequest>();
		var seenRecorders = new HashSet<GameObject>();
		if (EffectChainManager.Me == null) return result;
		foreach (var recorderGo in EffectChainManager.closedEffectRecorders)
		{
			if (recorderGo == null || !seenRecorders.Add(recorderGo)) continue;
			var rec = recorderGo.GetComponent<EffectRecorder>();
			if (rec == null || rec.animationRequests == null) continue;
			foreach (var req in rec.animationRequests)
			{
				if (req != null && req.type == AnimationRequestType.Attack) result.Add(req);
			}
		}
		var currentGo = EffectChainManager.currentEffectRecorder;
		if (currentGo != null && seenRecorders.Add(currentGo))
		{
			var rec = currentGo.GetComponent<EffectRecorder>();
			if (rec != null && rec.animationRequests != null)
			{
				foreach (var req in rec.animationRequests)
				{
					if (req != null && req.type == AnimationRequestType.Attack) result.Add(req);
				}
			}
		}
		return result;
	}

	private int CountAttackRequests()
	{
		return CollectAttackRequests().Count;
	}

	private void RegisterDamageEventListeners(System.Action onDamageEvent)
	{
		RegisterEventCallback(GameEventStorage.onTheirPlayerTookDmg, onDamageEvent, OwnerStatus);
		RegisterEventCallback(GameEventStorage.onTheirPlayerTookDmg, onDamageEvent, EnemyStatus);
		RegisterEventCallback(GameEventStorage.onMyPlayerTookDmg, onDamageEvent, OwnerStatus);
		RegisterEventCallback(GameEventStorage.onMyPlayerTookDmg, onDamageEvent, EnemyStatus);
	}

	private CostNEffectContainer FindRobberContainer(GameObject robber)
	{
		foreach (var container in robber.GetComponentsInChildren<CostNEffectContainer>(true))
		{
			if (container.GetComponent<GraveRobberEffect>() != null) return container;
		}
		return null;
	}

	private static void AssertPersistentCallsValid(UnityEngine.Events.UnityEvent unityEvent, string path)
	{
		Assert.IsNotNull(unityEvent, path + " UnityEvent non-null");
		for (int i = 0; i < unityEvent.GetPersistentEventCount(); i++)
		{
			Assert.IsNotNull(unityEvent.GetPersistentTarget(i), path + " has no dangling persistent call target at index " + i);
			Assert.IsFalse(string.IsNullOrEmpty(unityEvent.GetPersistentMethodName(i)), path + " persistent method name non-empty");
		}
	}

	private static int CountContainerEffectMethodCalls(GameObject root, string methodName)
	{
		int count = 0;
		foreach (var container in root.GetComponentsInChildren<CostNEffectContainer>(true))
		{
			for (int i = 0; i < container.effectEvent.GetPersistentEventCount(); i++)
			{
				if (container.effectEvent.GetPersistentMethodName(i) == methodName) count++;
			}
		}
		return count;
	}
}
