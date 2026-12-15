using System;
using System.Collections.Generic;
using System.Linq;
using DefaultNamespace;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Pool-wide prefab smoke: every active 4.0 card prefab is instantiated with its REAL serialized
/// listener/container wiring, bridged through HeadlessCardBridge, and its effect containers are
/// invoked once. Purpose is the wiring layer the per-effect unit tests bypass: broken listener
/// event references, missing container back-references, and effects that throw on a real card.
/// A successful container must produce at least one EffectRecorder, so a silent no-op fails.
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
				if (listener.@event == null) continue;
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

				var revealed = RevealTopCard();
				Assert.AreSame(card, revealed != null ? revealed.gameObject : null,
					"the card under test must be the revealed card");

				var containers = card.GetComponentsInChildren<CostNEffectContainer>(true);
				if (containers.Length == 0) continue;

				int closedBefore = EffectChainManager.closedEffectRecorders.Count;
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
						prefab.name + ": a successful container invocation must capture at least one EffectRecorder");
				}
			}
			catch (Exception ex)
			{
				failures.Add(prefab.name + ": " + ex.GetType().Name + ": " + ex.Message);
			}
			finally
			{
				CombatManager.revealZone = null;
				EffectChainManager.Me.CloseOpenedChain();
				EffectChainManager.Me.ResetGenerationGuards();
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
