using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;

/// <summary>
/// EditMode tests for CombatPerCardStatsTracker: aggregation, creator-side attribution,
/// neutral guard, power stack semantics, sorting, deck composition counts, and session reset.
/// </summary>
public class CombatPerCardStatsTrackerTests : HeadlessCombatTestFixture
{
	private CombatPerCardStatsTracker _tracker;

	[SetUp]
	public override void SetUp()
	{
		base.SetUp();
		var obj = CreateGameObject("TestCombatPerCardStatsTracker");
		_tracker = obj.AddComponent<CombatPerCardStatsTracker>();
		CombatPerCardStatsTracker.Me = _tracker; // Awake does not fire in Edit Mode
		_tracker.BeginSession(); // mirrors GatherDecks: session reset + round-0 initial HP sample
	}

	[TearDown]
	public override void TearDown()
	{
		CombatPerCardStatsTracker.Me = null;
		base.TearDown();
	}

	[Test]
	public void RecordDamage_AggregatesCopiesOfSameCardType()
	{
		var copyA = CreateCard(true, "FireImp A", "fire_imp").GetComponent<CardScript>();
		var copyB = CreateCard(true, "FireImp B", "fire_imp").GetComponent<CardScript>();

		_tracker.RecordDamage(copyA, 3f, CardFaction.Enemy);
		_tracker.RecordDamage(copyB, 4f, CardFaction.Enemy);

		var rows = _tracker.GetSessionRows();
		Assert.AreEqual(1, rows.Count, "Two copies of the same cardTypeID from the same creator side should aggregate into one row");
		Assert.AreEqual(7f, rows[0].GetValue(CombatStatType.DamageDealtToOpponent));
	}

	[Test]
	public void SameCardType_OnBothFactions_ProducesTwoRows()
	{
		var playerCopy = CreateCard(true, "FireImp (Player)", "fire_imp").GetComponent<CardScript>();
		var enemyCopy = CreateCard(false, "FireImp (Enemy)", "fire_imp").GetComponent<CardScript>();

		_tracker.RecordDamage(playerCopy, 5f, CardFaction.Enemy);
		_tracker.RecordDamage(enemyCopy, 2f, CardFaction.Player);

		var rows = _tracker.GetSessionRows();
		Assert.AreEqual(2, rows.Count, "Same cardTypeID created by both sides must produce two separate rows");

		var playerRow = rows.Find(r => r.faction == CardFaction.Player);
		var enemyRow = rows.Find(r => r.faction == CardFaction.Enemy);
		Assert.IsNotNull(playerRow);
		Assert.IsNotNull(enemyRow);
		Assert.AreEqual(5f, playerRow.GetValue(CombatStatType.DamageDealtToOpponent));
		Assert.AreEqual(2f, enemyRow.GetValue(CombatStatType.DamageDealtToOpponent));
	}

	[Test]
	public void PlayerGeneratedEnemyCard_DamagingEnemy_IsEnemySelfDamage_OwnerSideRow()
	{
		// 12-12 ruling (overturns the 2026-07-23 creator-side ruling): a generated card's row
		// is keyed by the deck it ENTERS — a curse generated into the enemy deck afflicts the
		// enemy, so its damage is the ENEMY's self-damage. Generation credit stays with the
		// creator (CardsGenerated).
		var generatedCard = CreateCard(false, "Curse", "curse").GetComponent<CardScript>();
		var creator = CreateCard(true, "CurseGiver", "curse_giver").GetComponent<CardScript>();
		_tracker.RegisterGeneratedCard(generatedCard, creator);

		_tracker.RecordDamage(generatedCard, 5f, CardFaction.Enemy);

		var rows = _tracker.GetSessionRows();
		var curseRow = rows.Find(r => r.cardTypeID == "curse");
		Assert.IsNotNull(curseRow);
		Assert.AreEqual(CardFaction.Enemy, curseRow.faction, "Row is keyed by the deck the generated card enters");
		Assert.AreEqual(5f, curseRow.GetValue(CombatStatType.DamageDealtToSelf), "damage to the entered deck = that side's self-damage");
		Assert.AreEqual(0f, curseRow.GetValue(CombatStatType.DamageDealtToOpponent));
		var creatorRow = rows.Find(r => r.cardTypeID == "curse_giver");
		Assert.AreEqual(1f, creatorRow.GetValue(CombatStatType.CardsGenerated), "generation credit stays with the creator");
	}

	[Test]
	public void DamageToCreatorsOwnSide_CountsAsSelfDamage()
	{
		var card = CreateCard(true, "SelfHarmer", "self_harmer").GetComponent<CardScript>();

		_tracker.RecordDamage(card, 3f, CardFaction.Player);

		var rows = _tracker.GetSessionRows();
		Assert.AreEqual(1, rows.Count);
		Assert.AreEqual(3f, rows[0].GetValue(CombatStatType.DamageDealtToSelf));
		Assert.AreEqual(0f, rows[0].GetValue(CombatStatType.DamageDealtToOpponent));
	}

	[Test]
	public void NeutralCard_IsExcluded()
	{
		var startCard = CreateStartCard().GetComponent<CardScript>();

		_tracker.RecordTrigger(startCard);
		_tracker.RecordDamage(startCard, 10f, CardFaction.Enemy);
		_tracker.RecordPowerGiven(startCard, 2);

		Assert.AreEqual(0, _tracker.GetSessionRows().Count, "Neutral/start cards must never produce rows");
	}

	[Test]
	public void RecordTrigger_CountsEveryInvocation()
	{
		var card = CreateCard(true, "Ticker", "ticker").GetComponent<CardScript>();

		_tracker.RecordTrigger(card);
		_tracker.RecordTrigger(card);
		_tracker.RecordTrigger(card);

		var rows = _tracker.GetSessionRows();
		Assert.AreEqual(1, rows.Count);
		Assert.AreEqual(3f, rows[0].GetValue(CombatStatType.TriggerCount));
	}

	[Test]
	public void PowerGivenAndReceived_RecordStacksNotGrantCount()
	{
		var giver = CreateCard(true, "Buffer", "buffer").GetComponent<CardScript>();
		var receiver = CreateCard(true, "Buffee", "buffee").GetComponent<CardScript>();

		_tracker.RecordPowerGiven(giver, 3); // one grant of 3 stacks must count 3, not 1
		_tracker.RecordPowerReceived(receiver, 3);

		var rows = _tracker.GetSessionRows();
		var giverRow = rows.Find(r => r.cardTypeID == "buffer");
		var receiverRow = rows.Find(r => r.cardTypeID == "buffee");
		Assert.AreEqual(3f, giverRow.GetValue(CombatStatType.PowerGiven));
		Assert.AreEqual(3f, receiverRow.GetValue(CombatStatType.PowerReceived));
	}

	[Test]
	public void RecordDamage_IgnoresNonPositiveAmounts()
	{
		var card = CreateCard(true, "ZeroHit", "zero_hit").GetComponent<CardScript>();

		_tracker.RecordDamage(card, 0f, CardFaction.Enemy);
		_tracker.RecordDamage(card, -2f, CardFaction.Player);

		Assert.AreEqual(0, _tracker.GetSessionRows().Count, "Zero/negative damage must not create a row");
	}

	[Test]
	public void GetSessionRows_SortsByDamageDescThenFactionPlayerFirst()
	{
		var lowPlayer = CreateCard(true, "Low", "low").GetComponent<CardScript>();
		var highEnemy = CreateCard(false, "High", "high").GetComponent<CardScript>();
		var midEnemy = CreateCard(false, "Mid", "mid").GetComponent<CardScript>();
		var midPlayer = CreateCard(true, "Mid", "mid").GetComponent<CardScript>();

		_tracker.RecordDamage(lowPlayer, 1f, CardFaction.Enemy);
		_tracker.RecordDamage(highEnemy, 9f, CardFaction.Player);
		_tracker.RecordDamage(midEnemy, 5f, CardFaction.Player);
		_tracker.RecordDamage(midPlayer, 5f, CardFaction.Enemy);

		var rows = _tracker.GetSessionRows();
		Assert.AreEqual(4, rows.Count);
		Assert.AreEqual("high", rows[0].cardTypeID, "Highest damage first");
		Assert.AreEqual(CardFaction.Player, rows[1].faction, "On damage tie, Player row comes before Enemy row");
		Assert.AreEqual(CardFaction.Enemy, rows[2].faction);
		Assert.AreEqual("low", rows[3].cardTypeID);
	}

	[Test]
	public void BeginSession_ClearsAllRecords()
	{
		var card = CreateCard(true, "Ticker", "ticker").GetComponent<CardScript>();
		_tracker.RecordTrigger(card);
		Assert.AreEqual(1, _tracker.GetSessionRows().Count);

		_tracker.BeginSession();

		Assert.AreEqual(0, _tracker.GetSessionRows().Count, "BeginSession must wipe the previous combat's records");
	}

	[Test]
	public void BeginSession_ClearsDeckCountsAndCreatorSides()
	{
		var copyA = CreateCard(true, "FireImp A", "fire_imp");
		var copyB = CreateCard(true, "FireImp B", "fire_imp");
		_tracker.RegisterDeckComposition(new List<GameObject> { copyA, copyB });

		var generated = CreateCard(false, "Curse", "curse").GetComponent<CardScript>();
		var creator = CreateCard(true, "Giver", "giver").GetComponent<CardScript>();
		_tracker.RegisterGeneratedCard(generated, creator);

		_tracker.BeginSession();

		// Copy count forgotten: new rows default to instanceCount 1
		_tracker.RecordTrigger(copyA.GetComponent<CardScript>());
		var row = _tracker.GetSessionRows().Find(r => r.cardTypeID == "fire_imp");
		Assert.AreEqual(1, row.instanceCount, "BeginSession must wipe the deck composition snapshot");

		// Creator side forgotten: the enemy-owned card falls back to its owner faction
		_tracker.RecordDamage(generated, 5f, CardFaction.Enemy);
		var curseRow = _tracker.GetSessionRows().Find(r => r.cardTypeID == "curse");
		Assert.AreEqual(CardFaction.Enemy, curseRow.faction);
		Assert.AreEqual(5f, curseRow.GetValue(CombatStatType.DamageDealtToSelf));
	}

	[Test]
	public void EmptyCardTypeID_FallsBackToGameObjectName()
	{
		var card = CreateCard(true, "NamelessCard").GetComponent<CardScript>();

		_tracker.RecordTrigger(card);

		var rows = _tracker.GetSessionRows();
		Assert.AreEqual(1, rows.Count);
		Assert.AreEqual("NamelessCard", rows[0].cardTypeID);
	}

	[Test]
	public void RegisterDeckComposition_CountsCopiesPerTypeAndFaction()
	{
		var copyA = CreateCard(true, "FireImp A", "fire_imp");
		var copyB = CreateCard(true, "FireImp B", "fire_imp");
		var enemyCopy = CreateCard(false, "FireImp (Enemy)", "fire_imp");
		var startCard = CreateStartCard(); // neutral: must be skipped by the snapshot

		_tracker.RegisterDeckComposition(new List<GameObject> { copyA, copyB, enemyCopy, startCard });

		_tracker.RecordTrigger(copyA.GetComponent<CardScript>());
		_tracker.RecordTrigger(enemyCopy.GetComponent<CardScript>());

		var playerRow = _tracker.GetSessionRows().Find(r => r.faction == CardFaction.Player);
		var enemyRow = _tracker.GetSessionRows().Find(r => r.faction == CardFaction.Enemy);
		Assert.AreEqual(2, playerRow.instanceCount, "Two same-type player cards in the initial deck must count 2");
		Assert.AreEqual(1, enemyRow.instanceCount);
	}

	[Test]
	public void RegisterDeckComposition_CreatorSideLockedToDeckOwner()
	{
		// An initial-deck enemy card keeps the Enemy creator side even when it damages the enemy.
		var enemyCard = CreateCard(false, "Backfire", "backfire");
		_tracker.RegisterDeckComposition(new List<GameObject> { enemyCard });

		_tracker.RecordDamage(enemyCard.GetComponent<CardScript>(), 4f, CardFaction.Enemy);

		var rows = _tracker.GetSessionRows();
		Assert.AreEqual(1, rows.Count);
		Assert.AreEqual(CardFaction.Enemy, rows[0].faction);
		Assert.AreEqual(4f, rows[0].GetValue(CombatStatType.DamageDealtToSelf));
	}

	[Test]
	public void RegisterDeckComposition_PreCreatesZeroRowsForEveryDeckCard()
	{
		var copyA = CreateCard(true, "FireImp A", "fire_imp");
		var copyB = CreateCard(true, "FireImp B", "fire_imp");
		var enemyCard = CreateCard(false, "Spider", "spider");
		var startCard = CreateStartCard();

		_tracker.RegisterDeckComposition(new List<GameObject> { copyA, copyB, enemyCard, startCard });

		var rows = _tracker.GetSessionRows();
		Assert.AreEqual(2, rows.Count, "Every non-neutral deck card type shows even without any recorded stat");
		var playerRow = rows.Find(r => r.cardTypeID == "fire_imp");
		var enemyRow = rows.Find(r => r.cardTypeID == "spider");
		Assert.AreEqual(2, playerRow.instanceCount, "Copy count snapshot still applies to pre-created rows");
		Assert.AreEqual(0f, playerRow.GetValue(CombatStatType.TriggerCount));
		Assert.AreEqual(0f, enemyRow.GetValue(CombatStatType.DamageDealtToOpponent));
	}

	[Test]
	public void RegisterGeneratedCard_CountsGenerationOnCreator_AndPreCreatesZeroRow()
	{
		var creator = CreateCard(true, "Giver", "giver").GetComponent<CardScript>();
		var generated = CreateCard(false, "Curse", "curse").GetComponent<CardScript>();

		_tracker.RegisterGeneratedCard(generated, creator);
		_tracker.RegisterGeneratedCard(CreateCard(false, "Curse2", "curse").GetComponent<CardScript>(), creator);

		var rows = _tracker.GetSessionRows();
		Assert.AreEqual(2, rows.Count);
		var creatorRow = rows.Find(r => r.cardTypeID == "giver");
		var generatedRow = rows.Find(r => r.cardTypeID == "curse");
		Assert.AreEqual(2f, creatorRow.GetValue(CombatStatType.CardsGenerated), "Each generation counts once on the creator");
		Assert.AreEqual(CardFaction.Enemy, generatedRow.faction, "Row keyed by the deck the generated card enters (12-12 ruling)");
		Assert.AreEqual(0f, generatedRow.GetValue(CombatStatType.TriggerCount), "Generated card shows even with zero stats");
	}

	[Test]
	public void RecordBury_SplitsSourceSideByOwnerRelativeToSource_AndCountsVictim()
	{
		var source = CreateCard(true, "Undertaker", "undertaker").GetComponent<CardScript>();
		var friendlyVictim = CreateCard(true, "Ally", "ally").GetComponent<CardScript>();
		var enemyVictim = CreateCard(false, "Foe", "foe").GetComponent<CardScript>();

		_tracker.RecordBury(source, friendlyVictim);
		_tracker.RecordBury(source, enemyVictim);

		var rows = _tracker.GetSessionRows();
		var sourceRow = rows.Find(r => r.cardTypeID == "undertaker");
		Assert.AreEqual(1f, sourceRow.GetValue(CombatStatType.FriendlyBuried));
		Assert.AreEqual(1f, sourceRow.GetValue(CombatStatType.EnemyBuried));
		Assert.AreEqual(1f, rows.Find(r => r.cardTypeID == "ally").GetValue(CombatStatType.TimesBuried));
		Assert.AreEqual(1f, rows.Find(r => r.cardTypeID == "foe").GetValue(CombatStatType.TimesBuried));
	}

	[Test]
	public void RecordBury_EnemySourceBuryingEnemyCard_CountsAsFriendlyForSource()
	{
		var enemySource = CreateCard(false, "EnemyUndertaker", "enemy_undertaker").GetComponent<CardScript>();
		var enemyVictim = CreateCard(false, "EnemyAlly", "enemy_ally").GetComponent<CardScript>();

		_tracker.RecordBury(enemySource, enemyVictim);

		var sourceRow = _tracker.GetSessionRows().Find(r => r.cardTypeID == "enemy_undertaker");
		Assert.AreEqual(1f, sourceRow.GetValue(CombatStatType.FriendlyBuried), "Friendly/enemy is relative to the burying card's owner");
		Assert.AreEqual(0f, sourceRow.GetValue(CombatStatType.EnemyBuried));
	}

	[Test]
	public void RecordRevive_CountsEveryTriggeredRevive_SourceSideRegardlessOfVictimOwner()
	{
		var source = CreateCard(true, "Necromancer", "necromancer").GetComponent<CardScript>();
		var friendly = CreateCard(true, "Ally", "ally").GetComponent<CardScript>();
		var enemy = CreateCard(false, "Foe", "foe").GetComponent<CardScript>();

		_tracker.RecordRevive(source, friendly);
		_tracker.RecordRevive(source, enemy);

		var rows = _tracker.GetSessionRows();
		var sourceRow = rows.Find(r => r.cardTypeID == "necromancer");
		Assert.AreEqual(2f, sourceRow.GetValue(CombatStatType.RevivesTriggered), "Every triggered revive counts source-side, including enemy-owner victims (ReviveTheirCards)");
		Assert.AreEqual(1f, rows.Find(r => r.cardTypeID == "ally").GetValue(CombatStatType.TimesRevived));
		Assert.AreEqual(1f, rows.Find(r => r.cardTypeID == "foe").GetValue(CombatStatType.TimesRevived), "Victim side counts even when the revived card is enemy-owned");
	}

	[Test]
	public void RecordRevive_SelfRevive_CountsOnBothColumns()
	{
		var self = CreateCard(true, "Phoenix", "phoenix").GetComponent<CardScript>();

		_tracker.RecordRevive(self, self);

		var selfRow = _tracker.GetSessionRows().Find(r => r.cardTypeID == "phoenix");
		Assert.AreEqual(1f, selfRow.GetValue(CombatStatType.RevivesTriggered));
		Assert.AreEqual(1f, selfRow.GetValue(CombatStatType.TimesRevived));
	}

	[Test]
	public void RecordBuryAndRevive_SkipNeutralParticipants()
	{
		var startCard = CreateStartCard().GetComponent<CardScript>();
		var normal = CreateCard(true, "Ally", "ally").GetComponent<CardScript>();

		_tracker.RecordBury(startCard, normal);   // neutral source: no source-side count
		_tracker.RecordBury(normal, startCard);   // neutral victim: neither side counts
		_tracker.RecordRevive(startCard, normal);
		_tracker.RecordRevive(normal, startCard);

		var rows = _tracker.GetSessionRows();
		Assert.AreEqual(1, rows.Count, "Only the normal card may appear");
		Assert.AreEqual("ally", rows[0].cardTypeID);
		Assert.AreEqual(1f, rows[0].GetValue(CombatStatType.TimesBuried), "Victim side still counts when the source is neutral");
		Assert.AreEqual(1f, rows[0].GetValue(CombatStatType.TimesRevived));
		Assert.AreEqual(0f, rows[0].GetValue(CombatStatType.FriendlyBuried), "Burying the neutral start card counts on neither side");
		Assert.AreEqual(0f, rows[0].GetValue(CombatStatType.EnemyBuried));
		Assert.AreEqual(0f, rows[0].GetValue(CombatStatType.RevivesTriggered));
	}
	// ------------------------------------------------------------------
	// Round buckets + HP trajectory + round-end window (plan-result-stats-port §2)

	[Test]
	public void Add_StampsBucketWithCurrentRound_AccumulatingSameRound()
	{
		var card = CreateCard(true, "Bucketeer", "bucketeer").GetComponent<CardScript>();
		CombatManager.roundNumRef.value = 3;

		_tracker.RecordTrigger(card);
		_tracker.RecordTrigger(card);
		CombatManager.roundNumRef.value = 4;
		_tracker.RecordTrigger(card);

		Assert.IsTrue(_tracker.GetSessionRows()[0].roundBuckets.TryGetValue(CombatStatType.TriggerCount, out var buckets));
		Assert.AreEqual(2, buckets.Count, "same-round amounts must accumulate into one bucket (round keys unique)");
		Assert.AreEqual(3, buckets[0].round);
		Assert.AreEqual(2f, buckets[0].amount);
		Assert.AreEqual(4, buckets[1].round);
		Assert.AreEqual(1f, buckets[1].amount);
		Assert.AreEqual(4, _tracker.MaxRoundSeen, "maxRoundSeen tracks the largest stamped round");
	}

	[Test]
	public void Add_WithoutCombatManager_StampsRoundOne()
	{
		var card = CreateCard(true, "NoCm", "no_cm").GetComponent<CardScript>();
		var saved = CombatManager.Me;
		CombatManager.Me = null;
		_tracker.RecordTrigger(card);
		CombatManager.Me = saved;

		Assert.IsTrue(_tracker.GetSessionRows()[0].roundBuckets.TryGetValue(CombatStatType.TriggerCount, out var buckets));
		Assert.AreEqual(1, buckets[0].round, "headless/no-manager fallback stamps display round 1");
	}

	[Test]
	public void RoundEndWindow_StampsEndedRound_AndSkipsOpeningShuffle()
	{
		var card = CreateCard(true, "WindowCard", "window_card").GetComponent<CardScript>();

		// Opening shuffle: value == 1 means no completed round yet — window skipped entirely.
		CombatManager.roundNumRef.value = 1;
		_tracker.BeginRoundEndWindow();
		_tracker.RecordTrigger(card);
		_tracker.EndRoundEndWindow();
		Assert.AreEqual(1, _tracker.HpTrajectory.Count, "opening-shuffle window must not add a boundary HP sample (round-0 initial only)");

		// Round 2 start: value == 2 → ended round 1; records inside the window stamp round 1.
		OwnerStatus.hp = 80;
		EnemyStatus.hp = 70;
		CombatManager.roundNumRef.value = 2;
		_tracker.BeginRoundEndWindow();
		_tracker.RecordTrigger(card);
		_tracker.EndRoundEndWindow();
		CombatManager.roundNumRef.value = 3;
		_tracker.RecordTrigger(card);

		var buckets = _tracker.GetSessionRows()[0].roundBuckets[CombatStatType.TriggerCount];
		Assert.AreEqual(2, buckets.Count, "window record stamps the ended round, post-window record stamps the new round");
		Assert.AreEqual(1, buckets[0].round);
		Assert.AreEqual(3, buckets[1].round);

		Assert.AreEqual(2, _tracker.HpTrajectory.Count, "round 0 initial sample + round 1 boundary sample");
		Assert.AreEqual(0, _tracker.HpTrajectory[0].round);
		Assert.AreEqual(100, _tracker.HpTrajectory[0].youHp);
		Assert.AreEqual(1, _tracker.HpTrajectory[1].round);
		Assert.AreEqual(80, _tracker.HpTrajectory[1].youHp);
		Assert.AreEqual(70, _tracker.HpTrajectory[1].enemyHp);
		Assert.AreEqual(100, _tracker.HpTrajectory[1].youMax, "samples carry hpMax for the chart's cap dashed line");
	}

	[Test]
	public void CaptureFinalHpSample_LabelsMaxRoundSeen_AndIsIdempotent()
	{
		var card = CreateCard(true, "FinalCard", "final_card").GetComponent<CardScript>();
		CombatManager.roundNumRef.value = 5;
		_tracker.RecordTrigger(card);
		OwnerStatus.hp = 42;

		_tracker.CaptureFinalHpSample();
		_tracker.CaptureFinalHpSample(); // panel rebuild must not duplicate the sample

		Assert.AreEqual(2, _tracker.HpTrajectory.Count, "round 0 initial + final sample only");
		var last = _tracker.HpTrajectory[_tracker.HpTrajectory.Count - 1];
		Assert.AreEqual(5, last.round);
		Assert.AreEqual(42, last.youHp);
	}

}

/// <summary>
/// EditMode smoke tests for the runtime-built Result stats panel UI (two creator-side halves).
/// </summary>
public class ResultStatsPanelTests : HeadlessCombatTestFixture
{
	private ResultStatsPanel _panel;

	[TearDown]
	public void TearDownPanel()
	{
		// The page root is created in the ACTIVE scene; a failed assert before Clear() would
		// otherwise leak it into GameScene and the next run's mandatory SaveOpenScenes.
		if (_panel != null) _panel.Clear();
	}

	[Test]
	public void BuildChartPage_Scaffold_RootCanvasMirrorsDonor_AndClearDestroys()
	{
		var canvasGo = CreateGameObject("TestCanvas");
		var canvas = canvasGo.AddComponent<Canvas>();

		var panelGo = CreateGameObject("TestResultStatsPanel");
		var panel = panelGo.AddComponent<ResultStatsPanel>();
		_panel = panel;

		var pack = CombatChartPackBuilder.Build(new List<PerCardStatRecord>(), null, 0);
		panel.BuildChartPage(canvas, pack, CombatOutcome.Win, null);

		// Root canvas contract (2026-09-09 fix, carried over from the v1 table Build): the page
		// is a scene-root canvas so its own CanvasScaler is authoritative, mirroring the donor's
		// render path.
		var root = GameObject.Find("ResultStatsPanelRoot");
		Assert.IsNotNull(root, "Panel root must exist as a scene-root object");
		var rootCanvas = root.GetComponent<Canvas>();
		Assert.IsTrue(rootCanvas.isRootCanvas, "Panel must be a root canvas so its own CanvasScaler drives the scale");
		Assert.AreEqual(canvas.renderMode, rootCanvas.renderMode, "Render mode must mirror the donor canvas (same rendering path)");
		Assert.AreEqual(canvas.worldCamera, rootCanvas.worldCamera, "World camera must mirror the donor canvas");

		panel.Clear();
		Assert.IsNull(GameObject.Find("ResultStatsPanelRoot"), "Clear must destroy the panel root");
	}
}
