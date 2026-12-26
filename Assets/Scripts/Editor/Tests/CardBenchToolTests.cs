using System.Collections.Generic;
using System.Reflection;
using DefaultNamespace;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Pilot coverage for Card Bench's real-prefab headless session. These tests are intentionally
/// narrow: one static attack card, one live attack-resolver card on each side, and one card with
/// reveal and burial listener groups. Full combat flow remains outside this tool's contract.
/// </summary>
public class CardBenchToolTests
{
	[Test]
	public void Catalog_ScansActivePool_AndExposesPrefabWiring()
	{
		CardBenchCatalog.Refresh();
		IReadOnlyList<CardBenchCardInfo> cards = CardBenchCatalog.ActiveCards;
		Assert.GreaterOrEqual(cards.Count, 3, "the active 4.0 prefab pool should be visible to the bench");

		CardBenchCardInfo info = CardBenchCatalog.Find("QUAD_STRIKER");
		Assert.IsNotNull(info, "QUAD_STRIKER must be in the active pool");
		StringAssert.Contains("Assets/Prefabs/Cards/4.0/", info.AssetPath.Replace('\\', '/'));
		Assert.IsFalse(info.AssetPath.Contains("/-1_Test/"), "test-only prefabs are not real card candidates");
		Assert.AreEqual(1, info.PrintedAttack);
		Assert.AreEqual(3, info.ExtraAttackTimes);
		Assert.GreaterOrEqual(info.Listeners.Count, 1, "the catalog should expose real GameEventListener rows");
		Assert.GreaterOrEqual(info.EffectWiring.Count, 1, "the catalog should expose container effectEvent rows");

		bool foundReveal = false;
		foreach (CardBenchWiringEntry entry in info.Listeners)
		{
			if (entry.EventName == "OnMeRevealed") foundReveal = true;
		}
		Assert.IsTrue(foundReveal, "QUAD_STRIKER's prefab should declare OnMeRevealed");
	}

	[Test]
	public void QuadStriker_RevealTrigger_DealsFourSegments()
	{
		using (var bench = CardBenchSession.Launch("QUAD_STRIKER", new CardBenchOptions { Seed = 1 }))
		{
			Assert.AreEqual(30, bench.Current.EnemyHp, "the sandbox starts from the requested HP");
			Assert.AreEqual(0, bench.Current.CardsRevealedThisRound);

			CardBenchActionResult reveal = bench.RevealNext();
			Assert.AreEqual("", reveal.Error);
			Assert.AreEqual(1, bench.Current.CardsRevealedThisRound);
			Assert.AreEqual(30, bench.Current.EnemyHp, "revealing without triggering is not an attack");

			CardBenchActionResult trigger = bench.TriggerRevealed();
			Assert.AreEqual("", trigger.Error);
			Assert.AreEqual(26, bench.Current.EnemyHp, "1 printed ATK across 4 segments deals 4");
			Assert.GreaterOrEqual(bench.Current.ClosedRecorderCount, 1);
			Assert.IsTrue(Contains(trigger.Diff, "Enemy HP: 30 -> 26"), trigger.ToReport());
			Assert.IsFalse(bench.CanTriggerRevealed, "a revealed card can only be triggered once");
		}
	}

	[Test]
	public void Reanimator_UsesOwnerReviveCounter_NotPrintedAttack()
	{
		using (var bench = CardBenchSession.Launch("REANIMATOR", new CardBenchOptions { Seed = 1 }))
		{
			Assert.IsTrue(Contains(bench.DeclaredEventFields, "onMeRevealed"));
			Assert.AreEqual(0, bench.Info.PrintedAttack);
			CardBenchActionResult reveal = bench.RevealNext();
			Assert.AreEqual("", reveal.Error);

			bench.SetIntCounter("ownerRevivedCountThisRoundRef", 99);
			bench.SetIntCounter("friendlyRevivedByOwnerThisRoundRef", 2);
			CardBenchCardState state = FindCard(bench.Current, "REANIMATOR");
			Assert.IsNotNull(state);
			Assert.AreEqual(2, state.Attack, "the live resolver reads friendly owner-caused revives, not legacy victim totals");

			CardBenchActionResult trigger = bench.TriggerRevealed();
			Assert.AreEqual("", trigger.Error);
			Assert.AreEqual(28, bench.Current.EnemyHp, "a 2-attack REANIMATOR deals 2");
		}
	}

	[Test]
	public void Reanimator_OwnedByEnemy_ReadsEnemyReviveCounter()
	{
		using (var bench = CardBenchSession.Launch("REANIMATOR",
			new CardBenchOptions { Seed = 1, MainOnEnemySide = true }))
		{
			bench.SetIntCounter("ownerRevivedCountThisRoundRef", 99);
			bench.SetIntCounter("enemyRevivedCountThisRoundRef", 99);
			bench.SetIntCounter("friendlyRevivedByOwnerThisRoundRef", 2);
			bench.SetIntCounter("friendlyRevivedByEnemyThisRoundRef", 5);
			CardBenchCardState state = FindCard(bench.Current, "REANIMATOR");
			Assert.IsNotNull(state);
			Assert.AreEqual("Enemy", state.Side);
			Assert.AreEqual(5, state.Attack, "an enemy-owned resolver reads the enemy's actor-side counter");

			CardBenchActionResult reveal = bench.RevealNext();
			Assert.AreEqual("", reveal.Error);
			CardBenchActionResult trigger = bench.TriggerRevealed();
			Assert.AreEqual("", trigger.Error);
			Assert.AreEqual(25, bench.Current.OwnerHp, "the enemy-owned 5-attack REANIMATOR hits the owner");
			Assert.AreEqual(30, bench.Current.EnemyHp);
		}
	}

	[Test]
	public void DeathbedPorter_RevealAndBurialEvents_RunTheirListenerGroups()
	{
		using (var bench = CardBenchSession.Launch("DEATHBED_PORTER", new CardBenchOptions { Seed = 1 }))
		{
			Assert.IsTrue(Contains(bench.DeclaredEventFields, "onMeRevealed"));
			Assert.IsTrue(Contains(bench.DeclaredEventFields, "onMeBuried"));

			CardBenchActionResult reveal = bench.RevealNext();
			Assert.AreEqual("", reveal.Error);
			CardBenchActionResult revealed = bench.TriggerRevealed();
			Assert.AreEqual("", revealed.Error);
			Assert.AreEqual(28, bench.Current.EnemyHp, "the reveal attack deals the printed 2");

			CardBenchActionResult place = bench.PlaceRevealedAtBottom();
			Assert.AreEqual("", place.Error);
			CardBenchActionResult buried = bench.RaiseEvent("onMeBuried");
			Assert.AreEqual("", buried.Error);
			Assert.AreEqual(26, bench.Current.EnemyHp, "the buried response deals another 2");
			Assert.Greater(bench.Current.ClosedRecorderCount, 0);
		}
	}

	[Test]
	public void EventRoutes_AreExplicit_ForEveryGameEventStorageField()
	{
		var routes = new Dictionary<string, CardBenchEventRoute>();
		foreach (FieldInfo field in typeof(GameEventStorage).GetFields(BindingFlags.Public | BindingFlags.Instance))
		{
			if (field.FieldType != typeof(GameEvent)) continue;
			Assert.IsTrue(CardBenchSession.TryGetEventRoute(field.Name, out CardBenchEventRoute route),
				"missing Card Bench route for GameEventStorage." + field.Name);
			routes.Add(field.Name, route);
		}

		Assert.GreaterOrEqual(routes.Count, 40);
		Assert.AreEqual(CardBenchEventRoute.MainCardSide, routes["onAnyCardAttacked"],
			"production raises this with RaiseOwner/RaiseOpponent from the attacker's side");
		Assert.AreEqual(CardBenchEventRoute.MainCardSide, routes["onAnyFriendlyCardAttacked"]);
		Assert.AreEqual(CardBenchEventRoute.Global, routes["onAnyCardRevealed"]);
		Assert.AreEqual(CardBenchEventRoute.Global, routes["afterShuffle"]);
		Assert.AreEqual(CardBenchEventRoute.Self, routes["onMeRevealed"]);
		Assert.AreEqual(CardBenchEventRoute.Self, routes["onThisTagResolverAttached"]);
		Assert.IsFalse(CardBenchSession.TryGetEventRoute("onAnyImaginary", out _));
		Assert.IsFalse(CardBenchSession.TryGetEventRoute(null, out _));
	}

	[Test]
	public void FriendlyCardAttacked_OnlyReachesListenersOnTheAttackersSide()
	{
		using (var bench = CardBenchSession.Launch("RELIC_HIVE",
			new CardBenchOptions { Seed = 1, SupportingCardIds = "enemy:RELIC_HIVE" }))
		{
			Assert.IsTrue(Contains(bench.DeclaredEventFields, "onAnyFriendlyCardAttacked"));
			var beforeIds = new HashSet<int>();
			foreach (CardBenchCardState card in bench.Current.Cards) beforeIds.Add(card.InstanceId);

			CardBenchActionResult fired = bench.RaiseEvent("onAnyFriendlyCardAttacked");
			Assert.AreEqual("", fired.Error);

			var newcomers = new List<CardBenchCardState>();
			foreach (CardBenchCardState card in bench.Current.Cards)
			{
				if (!beforeIds.Contains(card.InstanceId)) newcomers.Add(card);
			}
			Assert.AreEqual(1, newcomers.Count,
				"only the owner's RELIC_HIVE should respond; a global Raise would also fire the enemy copy");
			Assert.AreEqual("RIFT", newcomers[0].Label);
			Assert.AreEqual("Owner", newcomers[0].Side);
		}
	}

	[Test]
	public void SnapshotDiff_CoversMaxLifeAndMaxHp()
	{
		var before = new CardBenchSnapshot
		{
			OwnerHp = 30, OwnerHpMax = 30, EnemyHp = 30, EnemyHpMax = 30,
		};
		before.Cards.Add(new CardBenchCardState
		{
			InstanceId = 1, Label = "CARD", DisplayName = "Card", Side = "Owner", Zone = "Deck", DeckIndex = 0,
			LifeCurrent = 3, LifeMax = 3,
		});
		var after = new CardBenchSnapshot
		{
			OwnerHp = 30, OwnerHpMax = 35, EnemyHp = 30, EnemyHpMax = 30,
		};
		after.Cards.Add(new CardBenchCardState
		{
			InstanceId = 1, Label = "CARD", DisplayName = "Card", Side = "Owner", Zone = "Deck", DeckIndex = 0,
			LifeCurrent = 3, LifeMax = 5,
		});
		after.Cards.Add(new CardBenchCardState
		{
			InstanceId = 2, Label = "RIFT", DisplayName = "RIFT", Side = "Owner", Zone = "Deck", DeckIndex = 0,
			LifeCurrent = 2, LifeMax = 2,
		});

		List<string> diff = CardBenchSnapshotDiff.Between(before, after);
		string report = string.Join("\n", diff);
		Assert.IsTrue(Contains(diff, "Owner max HP: 30 -> 35"), report);
		Assert.IsTrue(Contains(diff, "max Life: 3 -> 5"), report);
		Assert.IsTrue(Contains(diff, "Life 2/2"), report);
		StringAssert.Contains("Owner HP 30/35", after.ToText());
	}

	[Test]
	public void Launch_CopiesOptions_SoCallerEditsCannotRetargetALiveSandbox()
	{
		var options = new CardBenchOptions { Seed = 1 };
		using (var bench = CardBenchSession.Launch("REANIMATOR", options))
		{
			options.MainOnEnemySide = true;
			Assert.IsFalse(bench.Options.MainOnEnemySide);
			CardBenchCardState state = FindCard(bench.Current, "REANIMATOR");
			Assert.IsNotNull(state);
			Assert.AreEqual("Owner", state.Side);
		}
	}

	[Test]
	public void SacrificeWeakest_Tie_BuriesAndBuffsTheSameCard()
	{
		// Regression: the old lowest-attack friendly picker could boost a different tied minimum
		// than the one just buried (TWIN buried, QUAD boosted). The boost now reads lastCardBuried.
		using (var bench = CardBenchSession.Launch("SACRIFICE_WEAKEST", new CardBenchOptions
		{
			Seed = 1,
			SupportingCardIds = "owner:TWIN_STRIKER;owner:GRAVE_FIST;owner:QUAD_STRIKER;owner:HEXER;owner:WEAKENING_FIELD;owner:RIFT_INSECT_4.0;owner:RIFT_ACOLYTE;enemy:GRAVE_FIST;enemy:TWIN_STRIKER;enemy:WEAKENING_FIELD;enemy:CURSE_GARDENER;enemy:HEXER",
		}))
		{
			Assert.AreEqual("", bench.RevealNext().Error);

			CardBenchActionResult trigger = bench.TriggerRevealed();
			Assert.AreEqual("", trigger.Error);
			AssertBuriedCardIsTheOnlyBoostedCard(trigger, "trigger");

			Assert.AreEqual("", bench.PlaceRevealedAtBottom().Error);
			CardBenchActionResult fire = bench.RaiseEvent("onMeRevealed");
			Assert.AreEqual("", fire.Error);
			AssertBuriedCardIsTheOnlyBoostedCard(fire, "second onMeRevealed: tied 1-attack minimums");
		}
	}

	[Test]
	public void SacrificeWeakest_NoBuryTarget_DoesNotBoostAStaleBuriedCard()
	{
		// owner:HEXER is the only friendly creature: the trigger buries and boosts it. After the
		// place, HEXER sits on the grave side, so the second onMeRevealed has no bury target. The
		// stale lastCardBuried from the trigger must not be boosted again.
		using (var bench = CardBenchSession.Launch("SACRIFICE_WEAKEST", new CardBenchOptions
		{
			Seed = 1,
			SupportingCardIds = "owner:HEXER",
		}))
		{
			Assert.AreEqual("", bench.RevealNext().Error);
			CardBenchActionResult trigger = bench.TriggerRevealed();
			Assert.AreEqual("", trigger.Error);
			CardBenchCardState hexer = FindCard(bench.Current, "HEXER");
			Assert.IsNotNull(hexer);
			Assert.AreEqual(1, hexer.Attack, "trigger: the 0-attack HEXER is buried and boosted to 1");
			Assert.IsTrue(Contains(trigger.Diff, "HEXER (Owner) at Deck[0] position: Deck[1] -> Deck[0]"));

			Assert.AreEqual("", bench.PlaceRevealedAtBottom().Error);
			CardBenchActionResult fire = bench.RaiseEvent("onMeRevealed");
			Assert.AreEqual("", fire.Error);
			hexer = FindCard(bench.Current, "HEXER");
			Assert.IsNotNull(hexer);
			Assert.AreEqual(1, hexer.Attack, "no bury target -> no boost; stale lastCardBuried must not leak");
			Assert.IsFalse(Contains(fire.Diff, "ATK:"));
		}
	}

	[Test]
	public void SacrificeWeakest_NoFriendlyCreature_LeavesEnemyAttackUntouched()
	{
		using (var bench = CardBenchSession.Launch("SACRIFICE_WEAKEST", new CardBenchOptions
		{
			Seed = 1,
			SupportingCardIds = "enemy:GRAVE_FIST;enemy:HEXER",
		}))
		{
			Assert.AreEqual("", bench.RevealNext().Error);
			CardBenchActionResult trigger = bench.TriggerRevealed();
			Assert.AreEqual("", trigger.Error);
			Assert.IsFalse(Contains(trigger.Diff, "ATK:"));
			Assert.AreEqual(4, FindCard(bench.Current, "GRAVE_FIST").Attack);
			Assert.AreEqual(0, FindCard(bench.Current, "HEXER").Attack);

			Assert.AreEqual("", bench.PlaceRevealedAtBottom().Error);
			CardBenchActionResult fire = bench.RaiseEvent("onMeRevealed");
			Assert.AreEqual("", fire.Error);
			Assert.IsFalse(Contains(fire.Diff, "ATK:"));
		}
	}

	[Test]
	public void SacrificeWeakest_BoostContainer_IsWiredToGiveAttackToLastBuried()
	{
		UnityEngine.GameObject prefab = UnityEditor.AssetDatabase.LoadAssetAtPath<UnityEngine.GameObject>(
			"Assets/Prefabs/Cards/4.0/1_Uncommon/SACRIFICE_WEAKEST.prefab");
		Assert.IsNotNull(prefab, "SACRIFICE_WEAKEST prefab missing");
		bool foundBoost = false;
		foreach (CostNEffectContainer container in prefab.GetComponentsInChildren<CostNEffectContainer>(true))
		{
			if (container.name != "boost it") continue;
			Assert.IsNotNull(container.effectEvent, "boost container has no effectEvent");
			Assert.AreEqual(1, container.effectEvent.GetPersistentEventCount());
			Assert.AreEqual("GiveAttackToLastBuried", container.effectEvent.GetPersistentMethodName(0));
			foundBoost = true;
		}
		Assert.IsTrue(foundBoost, "SACRIFICE_WEAKEST 'boost it' container not found");
	}

	[Test]
	public void SlimeClone_ListenersAreRebridged_ByInstanceIdentity()
	{
		// Regression: a cloned GameEventListener copied a fixture GameEvent with an empty name, so the
		// name-only bridge mapping dropped it and the clone never registered on the fixture event.
		using (var bench = CardBenchSession.Launch("SLIME_4.0", new CardBenchOptions { Seed = 1 }))
		{
			Assert.AreEqual("", bench.RevealNext().Error);
			Assert.AreEqual("", bench.TriggerRevealed().Error);
			Assert.AreEqual("", bench.PlaceRevealedAtBottom().Error);

			CardBenchActionResult first = bench.RaiseEvent("onMeBuried");
			Assert.AreEqual("", first.Error);
			Assert.AreEqual(2, CountCards(bench.Current, "SLIME_4.0"),
				"the burial response adds one SLIME clone: " + first.ToReport());
			Assert.AreEqual(2, GameEventStorage.me.onMeBuried.ReturnAmountOfListeners(),
				"the original and the clone are both registered on the onMeBuried fixture event");

			// Card Bench's RaiseEvent targets only the main card, so raise the burial directly on the
			// clone: its copied listener must fire once and spawn one more SLIME.
			UnityEngine.GameObject clone = CombatManager.Me.combinedDeckZone[0];
			Assert.AreEqual("SLIME_4.0", clone.GetComponent<CardScript>().cardTypeID, "the fresh clone sits at Deck[0]");
			GameEventStorage.me.onMeBuried.RaiseSpecific(clone);
			int slimesAfterCloneBurial = 0;
			foreach (UnityEngine.GameObject cardObject in CombatManager.Me.combinedDeckZone)
			{
				CardScript card = cardObject.GetComponent<CardScript>();
				if (card != null && card.cardTypeID == "SLIME_4.0") slimesAfterCloneBurial++;
			}
			Assert.AreEqual(3, slimesAfterCloneBurial, "the bridged clone's onMeBuried listener must run");

			CardBenchActionResult second = bench.RaiseEvent("onMeBuried");
			Assert.AreEqual("", second.Error);
			foreach (CardBenchLogEntry log in second.Logs)
			{
				Assert.IsFalse(log.IsProblem, "a bridged clone must not log an unmapped-event error: " + log.ToDisplay());
			}
			Assert.AreEqual(4, CountCards(bench.Current, "SLIME_4.0"),
				"the main card still answers its own onMeBuried after the clone joined the fixture event: " + second.ToReport());
		}
	}

	[Test]
	public void RiftReaper_BoostHalf_ReadsTheSessionExileCounter()
	{
		// Regression: the boost prefab field pointed at the persistent tracking asset while the rig
		// counted exiles on a fresh IntSO; the rebind makes both sides share the session counter.
		using (var bench = CardBenchSession.Launch("RIFT_REAPER",
			new CardBenchOptions { Seed = 1, SupportingCardIds = "owner:SWARM_QUEEN" }))
		{
			Assert.AreEqual("", bench.RevealNext().Error);
			Assert.AreEqual("", bench.TriggerRevealed().Error);
			Assert.AreEqual("", bench.PlaceRevealedAtBottom().Error);
			Assert.AreEqual("", bench.RevealNext().Error);
			Assert.AreEqual("", bench.TriggerRevealed().Error);
			Assert.AreEqual("", bench.PlaceRevealedAtBottom().Error);

			CardBenchActionResult fire = bench.RaiseEvent("onMeRevealed");
			Assert.AreEqual("", fire.Error);
			foreach (CardBenchLogEntry log in fire.Logs)
			{
				Assert.IsFalse(log.IsProblem, log.ToDisplay());
			}

			Assert.AreEqual(2, CounterValue(bench.Current, "friendlyExiledByOwnerThisRoundRef"));
			CardBenchCardState queen = FindCard(bench.Current, "SWARM_QUEEN");
			Assert.IsNotNull(queen);
			Assert.AreEqual(4, queen.Attack,
				"two exiled RIFT tokens must give the friendly creature +2 attack: " + fire.ToReport());
		}
	}

	[Test]
	public void Deterioration_CurseCoefficient_ReadsTheSessionCounter()
	{
		using (var bench = CardBenchSession.Launch("DETERIORATION_4.0", new CardBenchOptions { Seed = 1 }))
		{
			Assert.AreEqual("", bench.RevealNext().Error);
			Assert.AreEqual("", bench.TriggerRevealed().Error);
			Assert.AreEqual("", bench.PlaceRevealedAtBottom().Error);
			Assert.AreEqual(2, FindCard(bench.Current, "JU_ON").Attack, "the reveal creates the 2-attack curse");

			CardBenchActionResult fire = bench.RaiseEvent("onMeRevealed");
			Assert.AreEqual("", fire.Error);
			Assert.AreEqual(5, FindCard(bench.Current, "JU_ON").Attack,
				"enhance 2 (2 -> 4) then the 4/3 coefficient adds 1: " + fire.ToReport());
		}
	}

	[Test]
	public void BloodPact_Arming_ReachesTheSessionSideCounter()
	{
		// Regression: afterShuffle wrote the persistent tracking asset, so the damage-to-curse
		// conversion never saw the armed flag.
		using (var bench = CardBenchSession.Launch("RELIC_BLOOD_PACT",
			new CardBenchOptions { Seed = 1, SupportingCardIds = "owner:TWIN_STRIKER" }))
		{
			Assert.AreEqual("", bench.RevealNext().Error);
			Assert.AreEqual("", bench.TriggerRevealed().Error);
			Assert.AreEqual("", bench.PlaceRevealedAtBottom().Error);

			CardBenchActionResult armed = bench.RaiseEvent("afterShuffle");
			Assert.AreEqual("", armed.Error);
			Assert.AreEqual(1, CounterValue(bench.Current, "bloodPactOwnerThisRoundRef"));

			Assert.AreEqual("", bench.RevealNext().Error);
			CardBenchActionResult trigger = bench.TriggerRevealed();
			Assert.AreEqual("", trigger.Error);
			Assert.AreEqual(30, bench.Current.EnemyHp, "armed: the attack becomes a curse instead of damage");
			CardBenchCardState curse = FindCard(bench.Current, "JU_ON");
			Assert.IsNotNull(curse, "the converted attack should create the enemy curse: " + trigger.ToReport());
			Assert.AreEqual("Enemy", curse.Side);
			Assert.AreEqual(2, curse.Attack);
		}
	}

	[TestCase("攻击", true)]
	[TestCase("攻击;埋葬自身", true)]
	[TestCase("每回合一次,复活 1 友方;攻击", true)]
	[TestCase("敌方诅咒揭晓时:复活自身;攻击", true)]
	[TestCase("攻击 2 次", true)]
	[TestCase("攻击<b>2</b>次,回复", true)]
	[TestCase("攻击x2", true)]
	[TestCase("攻击力最高敌方 +2", false)]
	[TestCase("攻击力 +1", false)]
	[TestCase("攻击次数最多的友方 +1", false)]
	[TestCase("友方攻击时,使其+1", false)]
	[TestCase("使全体友方攻击时获得庇护", false)]
	[TestCase("", false)]
	public void CardBench_SelfAttackClause_IgnoresAttackMentionsOfOthers(string desc, bool expected)
	{
		Assert.AreEqual(expected, CardBenchDiagnostics.HasSelfAttackClause(desc), desc);
	}

	[Test]
	public void CardBench_Inspect_FlagsMissingAttackAndUnboundAttackEffect()
	{
		var go = new GameObject("SyntheticCardBenchDiag");
		try
		{
			var card = go.AddComponent<CardScript>();
			card.cardTypeID = "SYNTH_DIAG";
			card.printedAttack = 3;
			card.cardDesc = "攻击";

			List<string> warnings = CardBenchDiagnostics.Inspect(go);
			Assert.AreEqual(1, CountPrefix(warnings, CardBenchDiagnostics.PrefixPrintedAttackNoEffect), string.Join("\n", warnings));
			Assert.AreEqual(1, CountPrefix(warnings, CardBenchDiagnostics.PrefixDescAttackNoEffect), string.Join("\n", warnings));

			var atkGo = new GameObject("attack");
			atkGo.transform.SetParent(go.transform, false);
			var atk = atkGo.AddComponent<AttackEffect>();

			warnings = CardBenchDiagnostics.Inspect(go);
			Assert.AreEqual(0, CountPrefix(warnings, CardBenchDiagnostics.PrefixPrintedAttackNoEffect), string.Join("\n", warnings));
			Assert.AreEqual(0, CountPrefix(warnings, CardBenchDiagnostics.PrefixDescAttackNoEffect), string.Join("\n", warnings));
			Assert.AreEqual(1, CountPrefix(warnings, CardBenchDiagnostics.PrefixUnboundAttackEffect), string.Join("\n", warnings));

			var container = go.AddComponent<CostNEffectContainer>();
			container.effectEvent = new UnityEngine.Events.UnityEvent();
			UnityEditor.Events.UnityEventTools.AddPersistentListener(container.effectEvent,
				new UnityEngine.Events.UnityAction(atk.Attack));
			warnings = CardBenchDiagnostics.Inspect(go);
			Assert.AreEqual(0, warnings.Count, string.Join("\n", warnings));

			container.effectEvent = new UnityEngine.Events.UnityEvent();
			var listener = go.AddComponent<GameEventListener>();
			UnityEditor.Events.UnityEventTools.AddPersistentListener(listener.response,
				new UnityEngine.Events.UnityAction(atk.Attack));
			warnings = CardBenchDiagnostics.Inspect(go);
			Assert.AreEqual(0, warnings.Count, "GameEventListener.response binding must count as referenced: " + string.Join("\n", warnings));
		}
		finally
		{
			Object.DestroyImmediate(go);
		}
	}

	[Test]
	public void CardBench_ActivePool_HasZeroAttackWiringDiagnostics()
	{
		CardBenchCatalog.Refresh();
		var allWarnings = new List<string>();
		foreach (CardBenchCardInfo info in CardBenchCatalog.ActiveCards)
		{
			GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(info.AssetPath);
			Assert.IsNotNull(prefab, "missing prefab asset at " + info.AssetPath);
			foreach (string warning in CardBenchDiagnostics.Inspect(prefab))
			{
				allWarnings.Add(info.CardTypeId + ": " + warning);
			}
		}
		Assert.AreEqual(0, allWarnings.Count,
			"Active pool attack wiring diagnostics should be clean:\n" + string.Join("\n", allWarnings.ToArray()));
	}

	[Test]
	public void CardBench_SnapshotReportsCardTypeAndAttackEffectAndWarnings()
	{
		using (var bench = CardBenchSession.Launch("WAR_TRAINER", new CardBenchOptions { Seed = 1 }))
		{
			Assert.AreEqual(0, bench.StaticWarnings.Count, string.Join("\n", bench.StaticWarnings));
			CardBenchCardState main = FindCard(bench.Current, "WAR_TRAINER");
			Assert.IsNotNull(main);
			Assert.AreEqual("Creature", main.CardType);
			Assert.IsTrue(main.HasAttackEffect);
			StringAssert.Contains("type=Creature  atkEffect=yes", bench.Current.ToText());
		}

		var result = new CardBenchActionResult { Action = "synthetic" };
		result.Warnings.Add("w-sample");
		StringAssert.Contains("WARNING: w-sample", result.ToReport());

		var before = new CardBenchSnapshot();
		before.Cards.Add(new CardBenchCardState { InstanceId = 1, Label = "C", CardType = "None", HasAttackEffect = false });
		var after = new CardBenchSnapshot();
		after.Cards.Add(new CardBenchCardState { InstanceId = 1, Label = "C", CardType = "Creature", HasAttackEffect = true });
		List<string> diff = CardBenchSnapshotDiff.Between(before, after);
		Assert.IsTrue(Contains(diff, "cardType: None -> Creature"), string.Join("\n", diff));
		Assert.IsTrue(Contains(diff, "AttackEffect present: False -> True"), string.Join("\n", diff));
	}

	private static int CountPrefix(List<string> lines, string prefix)
	{
		int count = 0;
		foreach (string line in lines)
		{
			if (line.StartsWith(prefix, System.StringComparison.Ordinal)) count++;
		}
		return count;
	}

	private static int CountCards(CardBenchSnapshot snapshot, string label)
	{
		int count = 0;
		foreach (CardBenchCardState card in snapshot.Cards)
		{
			if (card.Label == label) count++;
		}
		return count;
	}

	private static int CounterValue(CardBenchSnapshot snapshot, string name)
	{
		foreach (CardBenchCounterState counter in snapshot.Counters)
		{
			if (counter.Name == name) return counter.Value;
		}
		Assert.Fail("counter '" + name + "' is missing from the snapshot");
		return 0;
	}

	private static bool Contains<T>(IReadOnlyList<T> values, T expected)
	{
		foreach (T value in values)
		{
			if (EqualityComparer<T>.Default.Equals(value, expected)) return true;
		}
		return false;
	}

	private static bool Contains(List<string> lines, string fragment)
	{
		foreach (string line in lines)
		{
			if (line.IndexOf(fragment, System.StringComparison.Ordinal) >= 0) return true;
		}
		return false;
	}

	private static void AssertBuriedCardIsTheOnlyBoostedCard(CardBenchActionResult action, string step)
	{
		string buriedLabel = null;
		foreach (string line in action.Diff)
		{
			if (line.IndexOf(" position: ", System.StringComparison.Ordinal) >= 0
				&& line.EndsWith("-> Deck[0]", System.StringComparison.Ordinal))
			{
				buriedLabel = DiffLineLabel(line);
				break;
			}
		}
		Assert.IsNotNull(buriedLabel, step + ": expected a card buried to Deck[0]\n" + action.ToReport());

		var boostedLabels = new List<string>();
		foreach (string line in action.Diff)
		{
			if (line.IndexOf(" ATK: ", System.StringComparison.Ordinal) >= 0) boostedLabels.Add(DiffLineLabel(line));
		}
		CollectionAssert.AreEqual(new[] { buriedLabel }, boostedLabels,
			step + ": only the just-buried card should be boosted\n" + action.ToReport());
	}

	private static string DiffLineLabel(string diffLine)
	{
		int mark = diffLine.IndexOf(" (Owner) at ", System.StringComparison.Ordinal);
		if (mark < 0) mark = diffLine.IndexOf(" (Enemy) at ", System.StringComparison.Ordinal);
		if (mark < 0) mark = diffLine.IndexOf(" (Neutral) at ", System.StringComparison.Ordinal);
		return mark < 0 ? diffLine : diffLine.Substring(0, mark);
	}

	private static CardBenchCardState FindCard(CardBenchSnapshot snapshot, string label)
	{
		foreach (CardBenchCardState card in snapshot.Cards)
		{
			if (card.Label == label) return card;
		}
		return null;
	}
}
