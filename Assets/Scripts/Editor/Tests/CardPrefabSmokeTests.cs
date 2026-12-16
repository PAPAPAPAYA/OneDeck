using System;
using System.Collections.Generic;
using System.Linq;
using DefaultNamespace;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Pool-wide prefab smoke: every active 4.0 card prefab is instantiated with its REAL serialized
/// listener/container wiring, bridged through HeadlessCardBridge, and driven through the mounted
/// GameEventListener responses. This is the wiring layer the per-effect unit tests bypass:
/// broken listener events, missing persistent targets/methods, and effects that throw on a real
/// card. A listener response must reach an EffectRecorder, so a silently inert chain fails.
/// Cards without listeners (utility passives driven directly by code) keep a direct-container
/// fallback for exception coverage only; that fallback is not listener-wiring proof.
/// </summary>
public class CardPrefabSmokeTests : HeadlessCombatTestFixture
{
	private const string CardPoolFolder = "Assets/Prefabs/Cards/4.0";
	private const string TestPrefabFolderMarker = "/-1_Test/";

	private static List<GameObject> LoadActivePrefabs()
	{
		var prefabs = new List<GameObject>();
		foreach (string guid in AssetDatabase.FindAssets("t:Prefab", new[] { CardPoolFolder }))
		{
			string path = AssetDatabase.GUIDToAssetPath(guid);
			if (path.Contains(TestPrefabFolderMarker)) continue;
			var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
			if (prefab == null || prefab.GetComponent<CardScript>() == null) continue;
			prefabs.Add(prefab);
		}
		return prefabs;
	}

	[Test]
	public void AllPrefabListenerEvents_HaveAFixtureMapping()
	{
		var failures = new List<string>();
		int listenersChecked = 0;

		foreach (var prefab in LoadActivePrefabs())
		{
			foreach (var listener in prefab.GetComponentsInChildren<GameEventListener>(true))
			{
				if (listener.@event == null)
				{
					failures.Add(prefab.name + " -> GameEventListener has no event");
					continue;
				}
				listenersChecked++;
				if (!HeadlessCardBridge.HasFixtureMapping(listener.@event))
				{
					failures.Add(prefab.name + " -> " + listener.@event.name);
					continue;
				}
				var mapped = HeadlessCardBridge.MapRealEventToFixtureEvent(listener.@event, GameEventStorage);
				if (mapped == null && !listener.@event.name.Contains("SentToGrave"))
				{
					failures.Add(prefab.name + " -> " + listener.@event.name + " (fixture event missing)");
				}

				int responseCount = listener.response != null ? listener.response.GetPersistentEventCount() : 0;
				if (responseCount == 0)
				{
					failures.Add(prefab.name + " -> " + listener.@event.name + " listener has no persistent response");
					continue;
				}
				for (int i = 0; i < responseCount; i++)
				{
					var target = listener.response.GetPersistentTarget(i);
					string method = listener.response.GetPersistentMethodName(i);
					if (target == null)
					{
						failures.Add(prefab.name + " -> " + listener.@event.name + " response[" + i + "] has a null target");
					}
					else if (!(target is CostNEffectContainer))
					{
						failures.Add(prefab.name + " -> " + listener.@event.name + " response[" + i
							+ "] targets " + target.GetType().Name + " instead of CostNEffectContainer");
					}
					else if (string.IsNullOrEmpty(method))
					{
						failures.Add(prefab.name + " -> " + listener.@event.name + " response[" + i + "] has no method");
					}
				}
			}

			foreach (var container in prefab.GetComponentsInChildren<CostNEffectContainer>(true))
			{
				int effectCount = container.effectEvent != null ? container.effectEvent.GetPersistentEventCount() : 0;
				if (effectCount == 0)
				{
					failures.Add(prefab.name + " -> " + container.name + " effectEvent has no persistent call");
					continue;
				}
				for (int i = 0; i < effectCount; i++)
				{
					if (container.effectEvent.GetPersistentTarget(i) == null)
					{
						failures.Add(prefab.name + " -> " + container.name + " effectEvent[" + i + "] has a null target");
					}
					if (string.IsNullOrEmpty(container.effectEvent.GetPersistentMethodName(i)))
					{
						failures.Add(prefab.name + " -> " + container.name + " effectEvent[" + i + "] has no method");
					}
				}
			}
		}

		Assert.Greater(listenersChecked, 0, "the prefab glob must find listener-bearing cards");
		Assert.IsEmpty(failures,
			"listener events without a fixture mapping would silently stay inert:\n" + string.Join("\n", failures));
	}

	[Test]
	public void EveryActiveCard_RevealsWithoutThrowing_AndSuccessfulEffectProducesARecorder()
	{
		var failures = new List<string>();
		var prefabs = LoadActivePrefabs();
		Assert.GreaterOrEqual(prefabs.Count, 80,
			"the card-pool glob returned too few prefabs; a folder/import failure must not turn this smoke into a no-op");

		foreach (var prefab in prefabs)
		{
			GameObject card = null;
			var bridgedListeners = new List<(GameEventListener listener, GameEvent fixtureEvent)>();
			try
			{
				card = UnityEngine.Object.Instantiate(prefab, CombatManager.playerDeckParent.transform);
				var cardScript = card.GetComponent<CardScript>();
				cardScript.myStatusRef = OwnerStatus;
				cardScript.theirStatusRef = EnemyStatus;
				if (cardScript.myStatusEffects == null) cardScript.myStatusEffects = new List<EnumStorage.StatusEffect>();
				if (cardScript.myTags == null) cardScript.myTags = new List<EnumStorage.Tag>();

				OwnerStatus.hp = 100;
				OwnerStatus.hpMax = 100;
				OwnerStatus.shield = 0;
				EnemyStatus.hp = 100;
				EnemyStatus.hpMax = 100;
				EnemyStatus.shield = 0;

				CombatManager.combinedDeckZone.Add(card);
				BridgeCard(card);
				foreach (var listener in card.GetComponentsInChildren<GameEventListener>(true))
				{
					if (listener != null && listener.@event != null)
					{
						bridgedListeners.Add((listener, listener.@event));
					}
				}

				var revealed = RevealTopCard();
				Assert.AreSame(card, revealed != null ? revealed.gameObject : null,
					"the card under test must be the revealed card");

				int closedBefore = EffectChainManager.closedEffectRecorders.Count;
				var listeners = card.GetComponentsInChildren<GameEventListener>(true);
				var containers = card.GetComponentsInChildren<CostNEffectContainer>(true);
				if (listeners.Length > 0)
				{
					foreach (var listener in listeners)
					{
						if (listener == null) break;
						Assert.IsNotNull(listener.@event, prefab.name + ": listener event is null");
						listener.OnEventRaised();
					}
					EffectChainManager.Me.CloseOpenedChain();
					Assert.Greater(EffectChainManager.closedEffectRecorders.Count, closedBefore,
						prefab.name + ": real listener responses must reach at least one EffectRecorder");
				}
				else if (containers.Length > 0)
				{
					bool anySuccess = false;
					foreach (var container in containers)
					{
						var result = container.InvokeEffectEvent();
						anySuccess |= result.success;
					}
					EffectChainManager.Me.CloseOpenedChain();
					if (anySuccess)
					{
						Assert.Greater(EffectChainManager.closedEffectRecorders.Count, closedBefore,
							prefab.name + ": successful direct-container fallback must capture an EffectRecorder");
					}
				}
				else
				{
					continue;
				}
			}
			catch (Exception ex)
			{
				failures.Add(prefab.name + ": " + ex.GetType().Name + ": " + ex.Message);
			}
			finally
			{
				// EditMode's DestroyImmediate does not reliably run OnDisable, so manually bridged
				// listeners would otherwise stay in the fixture event lists and contaminate the
				// next prefab with MissingReferenceExceptions.
				foreach (var bridged in bridgedListeners)
				{
					if (bridged.fixtureEvent != null) bridged.fixtureEvent.UnregisterListener(bridged.listener);
				}
				CombatManager.revealZone = null;
				EffectChainManager.Me.CloseOpenedChain();
				EffectChainManager.Me.ResetGenerationGuards();
				if (card != null) UnityEngine.Object.DestroyImmediate(card);
				foreach (var remaining in CombatManager.combinedDeckZone.ToList())
				{
					if (remaining != null) UnityEngine.Object.DestroyImmediate(remaining);
				}
				CombatManager.combinedDeckZone.Clear();
			}
		}

		Assert.IsEmpty(failures, "prefab smoke failures:\n" + string.Join("\n", failures));
	}

	[Test]
	public void PassiveValueSetter_Prefabs_ArmTheOwnersSideThroughRealAfterShuffleListener()
	{
		var cases = new (string path, string ownerRefName, string enemyRefName)[]
		{
			("Assets/Prefabs/Cards/4.0/2_Rare/RELIC_BLOOD_PACT.prefab", "BloodPactOwnerThisRoundRef", "BloodPactEnemyThisRoundRef"),
			("Assets/Prefabs/Cards/4.0/1_Uncommon/RELIC_GRAVE_CURSE.prefab", "CurseAttackOverrideOwnerThisRoundRef", "CurseAttackOverrideEnemyThisRoundRef"),
			("Assets/Prefabs/Cards/4.0/2_Rare/RELIC_RIFT_OVERRIDE.prefab", "RiftOverrideOwnerThisRoundRef", "RiftOverrideEnemyThisRoundRef"),
			("Assets/Prefabs/Cards/4.0/2_Rare/RELIC_GRAVE_LORD.prefab", "GraveCreatureAuraOwnerThisRoundRef", "GraveCreatureAuraEnemyThisRoundRef"),
		};

		var created = new List<GameObject>();
		var records = new List<(string label, IntSO ownerRef, IntSO enemyRef, bool isOwner)>();
		int nextCardID = 1;
		try
		{
			foreach (var c in cases)
			{
				var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(c.path);
				Assert.IsNotNull(prefab, "missing prefab: " + c.path);
				foreach (bool isOwner in new[] { true, false })
				{
					var card = UnityEngine.Object.Instantiate(prefab, CombatManager.playerDeckParent.transform);
					created.Add(card);
					card.name = prefab.name + (isOwner ? "_Owner" : "_Enemy");
					var cardScript = card.GetComponent<CardScript>();
					cardScript.cardID = nextCardID++;
					cardScript.myStatusRef = isOwner ? OwnerStatus : EnemyStatus;
					cardScript.theirStatusRef = isOwner ? EnemyStatus : OwnerStatus;
					if (cardScript.myStatusEffects == null) cardScript.myStatusEffects = new List<EnumStorage.StatusEffect>();
					if (cardScript.myTags == null) cardScript.myTags = new List<EnumStorage.Tag>();

					var setter = card.GetComponentInChildren<ValueSetterEffect>(true);
					Assert.IsNotNull(setter, prefab.name + " has no ValueSetterEffect");
					Assert.AreEqual(c.ownerRefName, setter.targetIntSO != null ? setter.targetIntSO.name : "<null>",
						prefab.name + " owner-side flag target");
					Assert.AreEqual(c.enemyRefName, setter.enemySideIntSO != null ? setter.enemySideIntSO.name : "<null>",
						prefab.name + " enemy-side flag target");
					Assert.IsTrue(AssetDatabase.GetAssetPath(setter.targetIntSO)
							.EndsWith("/" + c.ownerRefName + ".asset", StringComparison.Ordinal),
						prefab.name + " owner-side flag target must be the named combat-ref asset");
					Assert.IsTrue(AssetDatabase.GetAssetPath(setter.enemySideIntSO)
							.EndsWith("/" + c.enemyRefName + ".asset", StringComparison.Ordinal),
						prefab.name + " enemy-side flag target must be the named combat-ref asset");

					var ownerRef = CreateScriptableObject<IntSO>();
					var enemyRef = CreateScriptableObject<IntSO>();
					setter.targetIntSO = ownerRef;
					setter.enemySideIntSO = enemyRef;
					CombatManager.combinedDeckZone.Add(card);
					BridgeCard(card);
					records.Add((prefab.name + (isOwner ? "/owner" : "/enemy"), ownerRef, enemyRef, isOwner));
				}
			}

			GameEventStorage.afterShuffle.Raise();
			EffectChainManager.Me.CloseOpenedChain();
			EffectChainManager.Me.ResetGenerationGuards();

			foreach (var r in records)
			{
				Assert.AreEqual(r.isOwner ? 1 : 0, r.ownerRef.value, r.label + " owner-side flag");
				Assert.AreEqual(r.isOwner ? 0 : 1, r.enemyRef.value, r.label + " enemy-side flag");
			}
		}
		finally
		{
			EffectChainManager.Me.CloseOpenedChain();
			EffectChainManager.Me.ResetGenerationGuards();
			foreach (var card in created)
			{
				if (card != null) UnityEngine.Object.DestroyImmediate(card);
			}
			CombatManager.combinedDeckZone.Clear();
		}
	}

	[TestCase(true)]
	[TestCase(false)]
	public void BloodPact_RealPassiveAndAttacker_ConvertDamage_ThenRoundResetRestoresIt(bool attackerIsOwner)
	{
		const string passivePath = "Assets/Prefabs/Cards/4.0/2_Rare/RELIC_BLOOD_PACT.prefab";
		const string attackerPath = "Assets/Prefabs/Cards/4.0/0_Common/RIFT_SHEPHERD.prefab";
		const string cursePath = "Assets/Prefabs/Cards/3.0 no cost (current)/_DONT INCLUDE/Token/JU_ON.prefab";

		var passivePrefab = AssetDatabase.LoadAssetAtPath<GameObject>(passivePath);
		var attackerPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(attackerPath);
		var cursePrefab = AssetDatabase.LoadAssetAtPath<GameObject>(cursePath);
		Assert.IsNotNull(passivePrefab, "missing prefab: " + passivePath);
		Assert.IsNotNull(attackerPrefab, "missing prefab: " + attackerPath);
		Assert.IsNotNull(cursePrefab, "missing prefab: " + cursePath);

		var created = new List<GameObject>();
		try
		{
			GameEventStorage.curseCardTypeID.value = "JU_ON";
			var attackerSide = attackerIsOwner ? OwnerStatus : EnemyStatus;
			var targetSide = attackerIsOwner ? EnemyStatus : OwnerStatus;

			var passive = UnityEngine.Object.Instantiate(passivePrefab, CombatManager.playerDeckParent.transform);
			var attacker = UnityEngine.Object.Instantiate(attackerPrefab, CombatManager.playerDeckParent.transform);
			var curse = UnityEngine.Object.Instantiate(cursePrefab, CombatManager.playerDeckParent.transform);
			created.Add(passive);
			created.Add(attacker);
			created.Add(curse);

			var passiveScript = passive.GetComponent<CardScript>();
			var attackerScript = attacker.GetComponent<CardScript>();
			var curseScript = curse.GetComponent<CardScript>();
			passiveScript.cardID = 101;
			attackerScript.cardID = 102;
			curseScript.cardID = 103;
			passiveScript.myStatusRef = attackerSide;
			passiveScript.theirStatusRef = targetSide;
			attackerScript.myStatusRef = attackerSide;
			attackerScript.theirStatusRef = targetSide;
			curseScript.myStatusRef = targetSide;
			curseScript.theirStatusRef = attackerSide;
			if (passiveScript.myStatusEffects == null) passiveScript.myStatusEffects = new List<EnumStorage.StatusEffect>();
			if (passiveScript.myTags == null) passiveScript.myTags = new List<EnumStorage.Tag>();
			if (attackerScript.myStatusEffects == null) attackerScript.myStatusEffects = new List<EnumStorage.StatusEffect>();
			if (attackerScript.myTags == null) attackerScript.myTags = new List<EnumStorage.Tag>();
			if (curseScript.myStatusEffects == null) curseScript.myStatusEffects = new List<EnumStorage.StatusEffect>();
			if (curseScript.myTags == null) curseScript.myTags = new List<EnumStorage.Tag>();

			var setter = passive.GetComponentInChildren<ValueSetterEffect>(true);
			Assert.IsNotNull(setter, "RELIC_BLOOD_PACT has no ValueSetterEffect");
			setter.targetIntSO = ValueTrackerManager.bloodPactOwnerThisRoundRef;
			setter.enemySideIntSO = ValueTrackerManager.bloodPactEnemyThisRoundRef;

			CombatManager.combinedDeckZone.Add(passive);
			CombatManager.combinedDeckZone.Add(curse);
			CombatManager.combinedDeckZone.Add(attacker);
			BridgeCard(passive);
			BridgeCard(curse);
			BridgeCard(attacker);

			int attackEvents = 0;
			RegisterEventCallback(GameEventStorage.onAnyCardAttacked, () => attackEvents++, attackerSide);

			GameEventStorage.afterShuffle.Raise();
			EffectChainManager.Me.CloseOpenedChain();
			EffectChainManager.Me.ResetGenerationGuards();
			Assert.AreEqual(attackerIsOwner ? 1 : 0, ValueTrackerManager.bloodPactOwnerThisRoundRef.value,
				"real afterShuffle listener arms the owner-side flag only for an owner passive");
			Assert.AreEqual(attackerIsOwner ? 0 : 1, ValueTrackerManager.bloodPactEnemyThisRoundRef.value,
				"real afterShuffle listener arms the enemy-side flag only for an enemy passive");

			Assert.AreSame(attacker, RevealTopCard().gameObject, "the real attacker is the revealed card");
			int attack = attackerScript.GetAttack();
			int segments = attackerScript.GetAttackTimes();
			Assert.Greater(attack, 0, "attacker must have attack for conversion to be observable");
			Assert.Greater(segments, 0, "attacker must resolve at least one segment");
			int hpBefore = targetSide.hp;
			int curseGrowthBefore = curseScript.attackGrowth;

			TriggerRevealedCard();
			EffectChainManager.Me.CloseOpenedChain();
			EffectChainManager.Me.ResetGenerationGuards();
			Assert.AreEqual(hpBefore, targetSide.hp, "armed pact converts every segment instead of dealing damage");
			Assert.AreEqual(curseGrowthBefore + attack * segments, curseScript.attackGrowth,
				"armed pact enhances the opposing curse by the resolved attack of every segment");
			Assert.AreEqual(segments, attackEvents, "each converted segment still raises the attack event");

			CombatManager.OnStartCardShuffleAnimationComplete();
			EffectChainManager.Me.CloseOpenedChain();
			EffectChainManager.Me.ResetGenerationGuards();
			Assert.AreEqual(0, ValueTrackerManager.bloodPactOwnerThisRoundRef.value,
				"real round boundary clears the owner-side flag");
			Assert.AreEqual(0, ValueTrackerManager.bloodPactEnemyThisRoundRef.value,
				"real round boundary clears the enemy-side flag");

			int normalAttack = attackerScript.GetAttack();
			int normalSegments = attackerScript.GetAttackTimes();
			int eventsBeforeNormalAttack = attackEvents;
			TriggerRevealedCard();
			EffectChainManager.Me.CloseOpenedChain();
			EffectChainManager.Me.ResetGenerationGuards();
			Assert.AreEqual(hpBefore - normalAttack * normalSegments, targetSide.hp,
				"after the production reset the same real attacker deals damage again");
			Assert.AreEqual(eventsBeforeNormalAttack + normalSegments, attackEvents,
				"unarmed attacks keep raising their per-segment attack events");
		}
		finally
		{
			CombatManager.revealZone = null;
			EffectChainManager.Me.CloseOpenedChain();
			EffectChainManager.Me.ResetGenerationGuards();
			foreach (var card in created)
			{
				if (card != null) UnityEngine.Object.DestroyImmediate(card);
			}
			CombatManager.combinedDeckZone.Clear();
		}
	}

	[Test]
	public void RelicBloodPact_Description_MatchesRuledText_AndStaysWithinPoolCeiling()
	{
		var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Cards/4.0/2_Rare/RELIC_BLOOD_PACT.prefab");
		Assert.IsNotNull(prefab, "RELIC_BLOOD_PACT prefab missing");
		var cardScript = prefab.GetComponent<CardScript>();
		Assert.AreEqual("被动:友方攻击敌方时不再造成伤害,而是强化等量敌方诅咒", cardScript.cardDesc,
			"RELIC_BLOOD_PACT cardDesc");
		string visible = System.Text.RegularExpressions.Regex.Replace(cardScript.cardDesc, "<.*?>", string.Empty);
		Assert.LessOrEqual(visible.Length, 30, "4.0 pool visible-description ceiling (30 chars)");
	}
}
