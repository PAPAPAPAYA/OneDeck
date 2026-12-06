using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;

/// <summary>
/// EditMode tests for step 2 of plans/plan-utility-panel-topright-2026-12-05.md: the
/// roll-outcome recording at the pipeline's four roll sites. Draw counts are asserted
/// against hand-computed expectations so "recording must not skip or add a draw" is pinned
/// (an RNG-stream shift would change every later Shop draw for the same seed).
/// </summary>
public class ShopRollOutcomeTests : HeadlessCombatTestFixture
{
	private readonly List<GameObject> _created = new List<GameObject>();

	/// <summary>Random stub with a prescribed NextDouble queue plus draw counting.
	/// Next(min,max) (reserved candidate picker) always answers 0 = first candidate.</summary>
	private class StubRandom : System.Random
	{
		public readonly Queue<double> Doubles = new Queue<double>();
		public int DrawCount;

		public StubRandom(params double[] doubles)
		{
			foreach (double d in doubles) Doubles.Enqueue(d);
		}

		public override double NextDouble()
		{
			DrawCount++;
			return Doubles.Count > 0 ? Doubles.Dequeue() : 0.5;
		}

		public override int Next(int maxValue)
		{
			DrawCount++;
			return 0;
		}
	}

	[TearDown]
	public void TearDownCreatedCards()
	{
		foreach (var go in _created)
		{
			if (go != null)
			{
				Object.DestroyImmediate(go);
			}
		}
		_created.Clear();
	}

	private CardScript MakePoolCard(EnumStorage.UtilityKind kind, EnumStorage.CardType cardType = EnumStorage.CardType.None)
	{
		var card = CreateCard(true, "ro_pool_" + _created.Count);
		_created.Add(card);
		var script = card.GetComponent<CardScript>();
		script.isPassive = true;
		script.utilityKind = kind;
		script.cardType = cardType;
		return script;
	}

	private static UtilityShopBonus.Bonus MakeBonus()
	{
		return new UtilityShopBonus.Bonus();
	}

	private ShopBoardPipeline.BoardResult RunBoard(UtilityShopBonus.Bonus bonus, StubRandom rng, int combatSlots = 1, int boardIndex = 0)
	{
		return ShopBoardPipeline.GenerateBoard(_created, null, bonus, boardIndex, -1f, combatSlots, 0, true, false, rng);
	}

	[Test]
	public void WaveHit_RecordsCreatureOnly_NoSpellAttempt()
	{
		MakePoolCard(EnumStorage.UtilityKind.None, EnumStorage.CardType.Creature);
		MakePoolCard(EnumStorage.UtilityKind.None);
		var bonus = MakeBonus();
		bonus.creatureWaveChancePercent = 25f;
		var rng = new StubRandom(0.10);
		var board = RunBoard(bonus, rng);
		Assert.AreEqual(1, board.rollOutcomes.Count);
		Assert.AreEqual(EnumStorage.UtilityKind.RerollCreatureWave, board.rollOutcomes[0].kind);
		Assert.IsTrue(board.rollOutcomes[0].attempted);
		Assert.IsTrue(board.rollOutcomes[0].fired);
		// 1 wave draw (creature hit ends the wave block before the spell roll) + 1 slot draw
		Assert.AreEqual(2, rng.DrawCount);
	}

	[Test]
	public void WaveMiss_SpellHit_RecordsBothInOrder()
	{
		MakePoolCard(EnumStorage.UtilityKind.None, EnumStorage.CardType.Creature);
		MakePoolCard(EnumStorage.UtilityKind.None);
		var bonus = MakeBonus();
		bonus.creatureWaveChancePercent = 25f;
		bonus.spellWaveChancePercent = 25f;
		var rng = new StubRandom(0.90, 0.10);
		var board = RunBoard(bonus, rng);
		Assert.AreEqual(2, board.rollOutcomes.Count);
		Assert.AreEqual(EnumStorage.UtilityKind.RerollCreatureWave, board.rollOutcomes[0].kind);
		Assert.IsFalse(board.rollOutcomes[0].fired);
		Assert.AreEqual(EnumStorage.UtilityKind.RerollSpellWave, board.rollOutcomes[1].kind);
		Assert.IsTrue(board.rollOutcomes[1].fired);
		Assert.AreEqual(3, rng.DrawCount);
	}

	[Test]
	public void WaveZeroChance_DrawsStillRun_NoOutcome()
	{
		MakePoolCard(EnumStorage.UtilityKind.None, EnumStorage.CardType.Creature);
		MakePoolCard(EnumStorage.UtilityKind.None);
		var bonus = MakeBonus();
		var rng = new StubRandom();
		var board = RunBoard(bonus, rng);
		Assert.AreEqual(0, board.rollOutcomes.Count);
		Assert.AreEqual(3, rng.DrawCount);
	}

	[Test]
	public void WaveGuaranteedChance_DrawRuns_NoOutcome()
	{
		MakePoolCard(EnumStorage.UtilityKind.None, EnumStorage.CardType.Creature);
		MakePoolCard(EnumStorage.UtilityKind.None);
		var bonus = MakeBonus();
		bonus.creatureWaveChancePercent = 100f;
		var rng = new StubRandom(0.10);
		var board = RunBoard(bonus, rng);
		Assert.AreEqual(0, board.rollOutcomes.Count);
		Assert.AreEqual(2, rng.DrawCount);
	}

	[Test]
	public void ExtraSlots_GrantedZero_NeverDraws()
	{
		MakePoolCard(EnumStorage.UtilityKind.None, EnumStorage.CardType.Creature);
		var bonus = MakeBonus();
		bonus.extraBoardSlots = 0;
		bonus.extraBoardSlotsChancePercent = 25;
		var rng = new StubRandom();
		var board = RunBoard(bonus, rng);
		Assert.AreEqual(0, board.rollOutcomes.Count);
		// 2 wave draws + 1 slot draw; the extra-slot roll short-circuits (no draw, no outcome)
		Assert.AreEqual(3, rng.DrawCount);
	}

	[Test]
	public void ExtraSlots_Hit_RecordsOutcome()
	{
		MakePoolCard(EnumStorage.UtilityKind.None, EnumStorage.CardType.Creature);
		var bonus = MakeBonus();
		bonus.extraBoardSlots = 2;
		bonus.extraBoardSlotsChancePercent = 25;
		var rng = new StubRandom(0.90, 0.90, 0.10);
		var board = RunBoard(bonus, rng);
		Assert.AreEqual(1, board.rollOutcomes.Count);
		Assert.AreEqual(EnumStorage.UtilityKind.ShopOptionChance, board.rollOutcomes[0].kind);
		Assert.IsTrue(board.rollOutcomes[0].attempted);
		Assert.IsTrue(board.rollOutcomes[0].fired);
		// 2 wave draws (miss/miss) + 1 extra draw + 3 slot draws (1 generic + 2 granted)
		Assert.AreEqual(6, rng.DrawCount);
	}

	[Test]
	public void Reserved_Miss_RecordedFiredFalse()
	{
		MakePoolCard(EnumStorage.UtilityKind.None, EnumStorage.CardType.Creature);
		MakePoolCard(EnumStorage.UtilityKind.ShopOption);
		var bonus = MakeBonus();
		bonus.reservedSlots.Add(new UtilityShopBonus.ReservedSlotSpec
		{
			kind = EnumStorage.UtilityKind.OddsUtility,
			wantsUtilityCard = true,
			chancePercent = 25,
			sourceCardTypeId = "OWN_ODDS",
		});
		var rng = new StubRandom(0.90, 0.90, 0.90);
		var board = RunBoard(bonus, rng, combatSlots: 0);
		Assert.AreEqual(1, board.rollOutcomes.Count);
		Assert.AreEqual("OWN_ODDS", board.rollOutcomes[0].sourceCardTypeId);
		Assert.IsTrue(board.rollOutcomes[0].attempted);
		Assert.IsFalse(board.rollOutcomes[0].fired);
		// 2 wave draws + 1 reserved chance draw; no candidate draw on a miss (0 generic slots)
		Assert.AreEqual(3, rng.DrawCount);
	}

	[Test]
	public void Reserved_HitWithCandidate_FiredTrue()
	{
		MakePoolCard(EnumStorage.UtilityKind.None, EnumStorage.CardType.Creature);
		MakePoolCard(EnumStorage.UtilityKind.ShopOption);
		var bonus = MakeBonus();
		bonus.reservedSlots.Add(new UtilityShopBonus.ReservedSlotSpec
		{
			kind = EnumStorage.UtilityKind.OddsUtility,
			wantsUtilityCard = true,
			chancePercent = 25,
			sourceCardTypeId = "OWN_ODDS",
		});
		var rng = new StubRandom(0.90, 0.90, 0.10);
		var board = RunBoard(bonus, rng, combatSlots: 0);
		Assert.AreEqual(1, board.rollOutcomes.Count);
		Assert.IsTrue(board.rollOutcomes[0].fired);
		Assert.AreEqual(1, board.cards.Count);
		// 2 wave draws + 1 reserved chance draw + 1 candidate picker draw
		Assert.AreEqual(4, rng.DrawCount);
	}

	[Test]
	public void Reserved_FirstBoardOnly_NeverRecorded()
	{
		MakePoolCard(EnumStorage.UtilityKind.None, EnumStorage.CardType.Creature);
		MakePoolCard(EnumStorage.UtilityKind.ShopOption);
		var bonus = MakeBonus();
		bonus.reservedSlots.Add(new UtilityShopBonus.ReservedSlotSpec
		{
			kind = EnumStorage.UtilityKind.OddsUtility,
			wantsUtilityCard = true,
			chancePercent = 100,
			firstBoardOnly = true,
			sourceCardTypeId = "OWN_ODDS",
		});
		var rng0 = new StubRandom();
		var board0 = RunBoard(bonus, rng0, combatSlots: 0, boardIndex: 0);
		Assert.AreEqual(0, board0.rollOutcomes.Count);
		Assert.AreEqual(1, board0.cards.Count);
		Assert.AreEqual(3, rng0.DrawCount); // 2 wave draws + candidate picker; NO chance draw

		var rng1 = new StubRandom();
		var board1 = RunBoard(bonus, rng1, combatSlots: 0, boardIndex: 1);
		Assert.AreEqual(0, board1.rollOutcomes.Count);
		Assert.AreEqual(0, board1.cards.Count);
		Assert.AreEqual(2, rng1.DrawCount); // 2 wave draws only; spec skipped entirely
	}

	[Test]
	public void Reserved_TagNone_HitButFiredFalse()
	{
		MakePoolCard(EnumStorage.UtilityKind.None, EnumStorage.CardType.Creature);
		var bonus = MakeBonus();
		bonus.reservedSlots.Add(new UtilityShopBonus.ReservedSlotSpec
		{
			kind = EnumStorage.UtilityKind.ReservedTag,
			tag = EnumStorage.Tag.None,
			chancePercent = 25,
			sourceCardTypeId = "OWN_TAG",
		});
		var rng = new StubRandom(0.90, 0.90, 0.10);
		var board = RunBoard(bonus, rng, combatSlots: 0);
		Assert.AreEqual(1, board.rollOutcomes.Count);
		Assert.IsTrue(board.rollOutcomes[0].attempted);
		Assert.IsFalse(board.rollOutcomes[0].fired);
		Assert.AreEqual(3, rng.DrawCount); // candidate picker short-circuits on tag None
	}

	[Test]
	public void Discount_PerSpecRecording_SkipsGuaranteed()
	{
		var bonus = MakeBonus();
		bonus.boardDiscounts.Add(new UtilityShopBonus.BoardDiscountSpec { chancePercent = 25, percentOff = 50, sourceCardTypeId = "D1" });
		bonus.boardDiscounts.Add(new UtilityShopBonus.BoardDiscountSpec { chancePercent = 100, percentOff = 50, sourceCardTypeId = "D2" });

		var outcomes = new List<ShopBoardPipeline.RollOutcome>();
		int total = UtilityShopBonus.RollBoardDiscountOffPercent(bonus, new StubRandom(0.10, 0.10), outcomes);
		Assert.AreEqual(100, total); // both specs hit (100% always does); 50+50 clamps to 100
		Assert.AreEqual(1, outcomes.Count); // the 100% spec is never recorded
		Assert.AreEqual(EnumStorage.UtilityKind.RerollDiscount, outcomes[0].kind);
		Assert.AreEqual("D1", outcomes[0].sourceCardTypeId);
		Assert.IsTrue(outcomes[0].fired);

		var missOutcomes = new List<ShopBoardPipeline.RollOutcome>();
		int missTotal = UtilityShopBonus.RollBoardDiscountOffPercent(bonus, new StubRandom(0.90, 0.90), missOutcomes);
		Assert.AreEqual(50, missTotal); // D1 misses, the 100% spec still lands
		Assert.AreEqual(1, missOutcomes.Count);
		Assert.IsFalse(missOutcomes[0].fired);
	}
}
