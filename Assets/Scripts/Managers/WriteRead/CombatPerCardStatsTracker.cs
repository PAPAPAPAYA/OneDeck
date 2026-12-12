using System.Collections.Generic;
using System.Linq;
using UnityEngine;

/// <summary>
/// Stat types tracked per card during one combat, shown on the Result screen.
/// Adding a new stat = one enum entry + one CombatStatRegistry entry + one Record*() call at the hook site.
/// </summary>
public enum CombatStatType
{
	DamageDealtToOpponent,
	DamageDealtToSelf,
	TriggerCount,
	PowerGiven,
	PowerReceived,
	/// <summary>Permanent attack granted by this card (attack-attribute redesign; supersedes PowerGiven).</summary>
	AttackGiven,
	/// <summary>Permanent attack gained by this card (supersedes PowerReceived).</summary>
	AttackReceived,
	/// <summary>Cards this card generated mid-combat (via the RegisterGeneratedCard entry point).</summary>
	CardsGenerated,
	/// <summary>Friendly cards this card buried (friendly = same owner as the burying card).</summary>
	FriendlyBuried,
	/// <summary>Enemy cards this card buried.</summary>
	EnemyBuried,
	/// <summary>How many times this card itself was buried.</summary>
	TimesBuried,
	/// <summary>Revives this card triggered, regardless of the revived card's owner.</summary>
	RevivesTriggered,
	/// <summary>How many times this card itself was revived.</summary>
	TimesRevived
}

/// <summary>
/// Which side of the combat CREATED a card. Rows are keyed by (cardTypeID, creatorSide),
/// so the same card type created by both sides produces two separate rows.
/// </summary>
public enum CardFaction
{
	Player,
	Enemy
}

/// <summary>
/// Column definition for one stat. columnSortPriority controls COLUMN order only;
/// row sorting is defined separately in CombatPerCardStatsTracker.GetSessionRows().
/// </summary>
public class CombatStatDef
{
	public CombatStatType type;
	public string columnHeader;
	public int columnSortPriority;

	/// <summary>
	/// When true, the Result panel appends the value's share of the column total
	/// (e.g. "12 (34%)") — the card's contribution to this half's sum of this stat.
	/// </summary>
	public bool showPercentageOfTotal;

	/// <summary>When false, the stat is still recorded but hidden from the Result panel columns.</summary>
	public bool showInResultPanel = true;

	/// <summary>Rich-text hex color for this column, sourced from the central palette. Falls back to white.</summary>
	public string ColorHex
	{
		get
		{
			var palette = GameColorPalette.Me;
			if (palette == null) return "#FFFFFF";
			ColorSO so = type switch
			{
				CombatStatType.DamageDealtToOpponent => palette.damage,
				CombatStatType.DamageDealtToSelf => palette.damage,
				CombatStatType.PowerGiven => palette.powerTint,
				CombatStatType.PowerReceived => palette.powerTint,
				CombatStatType.AttackGiven => palette.powerTint,
				CombatStatType.AttackReceived => palette.powerTint,
				_ => null
			};
			return so != null ? so.Hex : "#FFFFFF";
		}
	}
}

/// <summary>
/// Static registry of all per-card combat stats. Data, report, and UI columns all derive from this list.
/// </summary>
public static class CombatStatRegistry
{
	public static readonly List<CombatStatDef> Stats = new List<CombatStatDef>
	{
		new CombatStatDef { type = CombatStatType.DamageDealtToOpponent, columnHeader = "Dmg>Opp", columnSortPriority = 0, showPercentageOfTotal = true },
		new CombatStatDef { type = CombatStatType.DamageDealtToSelf, columnHeader = "Dmg>Self", columnSortPriority = 1, showPercentageOfTotal = true, showInResultPanel = false },
		new CombatStatDef { type = CombatStatType.TriggerCount, columnHeader = "Trig", columnSortPriority = 2 },
		new CombatStatDef { type = CombatStatType.PowerGiven, columnHeader = "PowGive", columnSortPriority = 3, showInResultPanel = false },
		new CombatStatDef { type = CombatStatType.PowerReceived, columnHeader = "PowRecv", columnSortPriority = 4, showInResultPanel = false },
		new CombatStatDef { type = CombatStatType.AttackGiven, columnHeader = "AtkGive", columnSortPriority = 3 },
		new CombatStatDef { type = CombatStatType.AttackReceived, columnHeader = "AtkRecv", columnSortPriority = 4 },
		new CombatStatDef { type = CombatStatType.CardsGenerated, columnHeader = "Gen", columnSortPriority = 5 },
		new CombatStatDef { type = CombatStatType.FriendlyBuried, columnHeader = "Bury>F", columnSortPriority = 6 },
		new CombatStatDef { type = CombatStatType.EnemyBuried, columnHeader = "Bury>E", columnSortPriority = 7 },
		new CombatStatDef { type = CombatStatType.TimesBuried, columnHeader = "Buried", columnSortPriority = 8 },
		new CombatStatDef { type = CombatStatType.RevivesTriggered, columnHeader = "Revive", columnSortPriority = 9 },
		new CombatStatDef { type = CombatStatType.TimesRevived, columnHeader = "Revived", columnSortPriority = 10 }
	};

	public static List<CombatStatDef> GetColumnsSorted()
	{
		return Stats.Where(d => d.showInResultPanel).OrderBy(d => d.columnSortPriority).ToList();
	}
}

/// <summary>
/// One result-screen row: all stats of one card type created by one faction, aggregated over the combat.
/// faction = the CREATING side (initial deck cards: their deck's owner; mid-combat cards: the effect
/// source's faction), so a player-generated enemy-owned curse lands on the Player row.
/// instanceCount = copies of this card type in that faction's initial deck snapshot (display only).
/// </summary>
public class PerCardStatRecord
{
	public string cardTypeID;
	public string displayName;
	public CardFaction faction;
	public int instanceCount = 1;
	public readonly Dictionary<CombatStatType, float> values = new Dictionary<CombatStatType, float>();

	/// <summary>
	/// Sparse per-round amounts per stat (display-round keys, unique — same-round amounts
	/// accumulate into one bucket). Stamp point: tracker Add(); consumer: CombatChartPackBuilder.
	/// </summary>
	public readonly Dictionary<CombatStatType, List<RoundBucket>> roundBuckets = new Dictionary<CombatStatType, List<RoundBucket>>();

	public float GetValue(CombatStatType stat)
	{
		return values.TryGetValue(stat, out var v) ? v : 0f;
	}
}

/// <summary>
/// One sparse per-round amount for a (record, statType) pair. Buckets are keyed by display
/// round (= roundNumRef.value, 1-based) and same-round amounts accumulate into one bucket so
/// round keys stay unique. Consumed by CombatChartPackBuilder's cumulative expansion.
/// </summary>
public class RoundBucket
{
	public int round;
	public float amount;
}

/// <summary>
/// One HP-trajectory sample: both sides' displayed HP (+ their caps) at a round boundary.
/// round 0 = combat-start full HP; boundary samples are labeled with the round that just
/// ended; the final sample is labeled maxRoundSeen.
/// </summary>
public class HpSample
{
	public int round;
	public int youHp;
	public int enemyHp;
	public int youMax;
	public int enemyMax;
}

/// <summary>
/// Tracks per-card statistics (damage, triggers, power) for the current combat only.
/// Session-scoped: BeginSession() wipes the store at every combat start; no persistence.
/// Survives card destruction because it is a plain C# store keyed by (cardTypeID, creatorSide).
/// Singleton is auto-created by CombatManager.Awake() if missing from the scene.
/// </summary>
public class CombatPerCardStatsTracker : MonoBehaviour
{
	#region SINGLETON
	public static CombatPerCardStatsTracker Me;

	private void Awake()
	{
		Me = this;
	}
	#endregion

	private readonly Dictionary<string, PerCardStatRecord> _records = new Dictionary<string, PerCardStatRecord>();

	/// <summary>Copy count per (cardTypeID, faction) in the initial merged deck, captured at GatherDecks.</summary>
	private readonly Dictionary<string, int> _deckCounts = new Dictionary<string, int>();

	/// <summary>Which faction created each card instance (initial deck = deck owner; mid-combat = effect source's faction).</summary>
	private readonly Dictionary<CardScript, CardFaction> _creatorSides = new Dictionary<CardScript, CardFaction>();

	/// <summary>HP samples so far (round 0 = combat start); consumed by the Result hero HP line.</summary>
	private readonly List<HpSample> _hpTrajectory = new List<HpSample>();

	/// <summary>Display-round stamp override while inside the round-end window (-1 = no window).</summary>
	private int _roundEndWindowRound = -1;

	/// <summary>Largest display round any stat was stamped with this session (chart x-axis length).</summary>
	private int _maxRoundSeen;

	/// <summary>True once the final HP sample is captured this session (idempotent across panel rebuilds).</summary>
	private bool _finalHpCaptured;

	/// <summary>Called at combat start (CombatManager.GatherDecks). Clears all records from the previous combat.</summary>
	public void BeginSession()
	{
		_records.Clear();
		_deckCounts.Clear();
		_creatorSides.Clear();
		_hpTrajectory.Clear();
		_maxRoundSeen = 0;
		_roundEndWindowRound = -1;
		_finalHpCaptured = false;
		SampleHp(0);
	}

	/// <summary>
	/// Snapshot of the initial merged deck, called once from CombatManager.GatherDecks after BeginSession.
	/// Registers each card's creator side (= its deck's owner), counts copies per (cardTypeID, faction),
	/// and pre-creates an all-zero row for every deck card so untriggered cards still show on the Result
	/// screen. Neutral/start cards are excluded. Cards created mid-combat are not part of this snapshot.
	/// </summary>
	public void RegisterDeckComposition(IEnumerable<GameObject> cards)
	{
		if (cards == null) return;
		foreach (var cardGo in cards)
		{
			if (cardGo == null) continue;
			var card = cardGo.GetComponent<CardScript>();
			// Utility passives would only ever be all-zero rows (no combat effect chain): skip
			// both the row pre-create and the deck-count snapshot (plan step 6).
			if (card == null || card.IsNeutralCard || card.IsUtilityPassive) continue;

			var faction = ResolveFaction(card);
			_creatorSides[card] = faction;

			string key = ResolveTypeID(card) + "|" + faction;
			_deckCounts.TryGetValue(key, out var count);
			_deckCounts[key] = count + 1;

			var record = EnsureRecord(card);
			if (record != null) record.instanceCount = count + 1;
		}
	}

	/// <summary>
	/// Register a card created mid-combat (AddTempCard/CurseEffect). 12-12 ruling: the row is
	/// keyed by the generated card's OWN faction — the deck it enters — so a curse generated
	/// into the opponent's deck counts as THAT side's self-damage/enhancement-received on the
	/// Result page (it afflicts the deck it lives in; matches the sim/demo semantics where
	/// 诅咒(B) dmgSelf=25). Generation CREDIT (CardsGenerated) still goes to the creator's row.
	/// Also pre-creates the new card's all-zero row, so generated cards show on the Result
	/// screen even without further stats.
	/// </summary>
	public void RegisterGeneratedCard(CardScript newCard, CardScript creator)
	{
		if (newCard == null || creator == null) return;
		if (newCard.IsNeutralCard) return;
		_creatorSides[newCard] = ResolveFaction(newCard);
		EnsureRecord(newCard);
		Add(creator, CombatStatType.CardsGenerated, 1f);
	}

	/// <summary>
	/// Record raw pre-shield damage dealt by a card. victimSide is the faction that LOST the HP.
	/// Damage to the side opposing the card's ROW side counts as DamageDealtToOpponent; damage
	/// to the row's own side counts as DamageDealtToSelf. Row side = creator side for deck
	/// cards, = the entered deck's side for generated cards (12-12 ruling: a curse afflicts
	/// the deck it lives in, so its damage is that side's self-damage).
	/// </summary>
	public void RecordDamage(CardScript source, float amount, CardFaction victimSide)
	{
		if (amount <= 0f) return;
		var creatorSide = ResolveCreatorSide(source);
		var stat = victimSide != creatorSide ? CombatStatType.DamageDealtToOpponent : CombatStatType.DamageDealtToSelf;
		Add(source, stat, amount);
	}

	public void RecordTrigger(CardScript source)
	{
		Add(source, CombatStatType.TriggerCount, 1f);
	}

	public void RecordPowerGiven(CardScript giver, int amount)
	{
		if (amount <= 0) return;
		Add(giver, CombatStatType.PowerGiven, amount);
	}

	public void RecordPowerReceived(CardScript receiver, int amount)
	{
		if (amount <= 0) return;
		Add(receiver, CombatStatType.PowerReceived, amount);
	}

	/// <summary>
	/// Record permanent attack granted by giver (attack-attribute redesign).
	/// Hooks live in EffectScript.ApplyAttackCore, so every attack gain (including
	/// curse enhancement and transfers) is counted with the effect source as giver.
	/// </summary>
	public void RecordAttackGiven(CardScript giver, int amount)
	{
		if (amount <= 0) return;
		Add(giver, CombatStatType.AttackGiven, amount);
	}

	public void RecordAttackReceived(CardScript receiver, int amount)
	{
		if (amount <= 0) return;
		Add(receiver, CombatStatType.AttackReceived, amount);
	}

	/// <summary>
	/// Record one bury performed by source. The buried card's own TimesBuried always increments;
	/// source-side the count splits by the buried card's owner relative to the SOURCE's owner
	/// (same owner = FriendlyBuried, different = EnemyBuried).
	/// </summary>
	public void RecordBury(CardScript source, CardScript buriedCard)
	{
		if (buriedCard == null || buriedCard.IsNeutralCard) return; // neutral victims count on neither side
		Add(buriedCard, CombatStatType.TimesBuried, 1f);
		if (source == null) return;
		bool friendly = buriedCard.myStatusRef != null && buriedCard.myStatusRef == source.myStatusRef;
		Add(source, friendly ? CombatStatType.FriendlyBuried : CombatStatType.EnemyBuried, 1f);
	}

	/// <summary>
	/// Record one revive performed by source. The revived card's own TimesRevived always increments;
	/// source-side every triggered revive counts (RevivesTriggered), regardless of the victim's owner
	/// — enemy-owner victims (ReviveTheirCards) are included by design.
	/// </summary>
	public void RecordRevive(CardScript source, CardScript revivedCard)
	{
		if (revivedCard == null || revivedCard.IsNeutralCard) return; // neutral victims count on neither side
		Add(revivedCard, CombatStatType.TimesRevived, 1f);
		if (source == null) return;
		Add(source, CombatStatType.RevivesTriggered, 1f);
	}

	/// <summary>
	/// Central add: resolves the (cardTypeID, creatorSide) key and aggregates the amount.
	/// Neutral/start cards are excluded here — the single exclusion point.
	/// </summary>
	public void Add(CardScript card, CombatStatType stat, float amount)
	{
		var record = EnsureRecord(card);
		if (record == null) return;

		record.values.TryGetValue(stat, out var current);
		record.values[stat] = current + amount;
		StampRoundBucket(record, stat, amount);
	}

	#region ROUND BUCKETS & HP TRAJECTORY (Result chart data layer, plan-result-stats-port-2026-12-08 §2)

	/// <summary>HP samples so far; round 0 = combat start. Read-only view for the chart builder.</summary>
	public IReadOnlyList<HpSample> HpTrajectory => _hpTrajectory;

	/// <summary>Largest display round any stat was stamped with this session; the chart x-axis length.</summary>
	public int MaxRoundSeen => _maxRoundSeen;

	/// <summary>
	/// Open the round-end window: records made until EndRoundEndWindow stamp the round that
	/// just ENDED (= value - 1), because onRoundEnd listeners run after the counter already
	/// advanced; the window also captures the round-boundary HP sample. The combat-opening
	/// shuffle (value == 1, no completed round) skips the window and the sample.
	/// </summary>
	public void BeginRoundEndWindow()
	{
		var cm = CombatManager.Me;
		if (cm == null || cm.roundNumRef == null) return;
		int endedRound = cm.roundNumRef.value - 1;
		if (endedRound < 1) return;
		_roundEndWindowRound = endedRound;
		SampleHp(endedRound);
	}

	/// <summary>Close the round-end window (always safe, paired with BeginRoundEndWindow).</summary>
	public void EndRoundEndWindow()
	{
		_roundEndWindowRound = -1;
	}

	/// <summary>
	/// Append the final HP sample labeled maxRoundSeen. Called once per combat by
	/// PhaseManager.ShowStatsPanel (HP stays stable until the shop-phase reset); the captured
	/// flag keeps panel rebuilds from duplicating the sample.
	/// </summary>
	public void CaptureFinalHpSample()
	{
		if (_finalHpCaptured) return;
		_finalHpCaptured = true;
		SampleHp(Mathf.Max(1, _maxRoundSeen));
	}

	private void StampRoundBucket(PerCardStatRecord record, CombatStatType stat, float amount)
	{
		int round = CurrentStampRound();
		if (round > _maxRoundSeen) _maxRoundSeen = round;
		if (!record.roundBuckets.TryGetValue(stat, out var buckets))
		{
			buckets = new List<RoundBucket>();
			record.roundBuckets[stat] = buckets;
		}
		var existing = buckets.Find(b => b.round == round);
		if (existing != null)
		{
			existing.amount += amount;
		}
		else
		{
			buckets.Add(new RoundBucket { round = round, amount = amount });
		}
	}

	private int CurrentStampRound()
	{
		if (_roundEndWindowRound >= 0) return _roundEndWindowRound;
		var cm = CombatManager.Me;
		int value = (cm != null && cm.roundNumRef != null) ? cm.roundNumRef.value : 1;
		return Mathf.Max(1, value);
	}

	private void SampleHp(int round)
	{
		var cm = CombatManager.Me;
		if (cm == null || cm.ownerPlayerStatusRef == null || cm.enemyPlayerStatusRef == null) return;
		_hpTrajectory.Add(new HpSample
		{
			round = round,
			youHp = cm.ownerPlayerStatusRef.hp,
			enemyHp = cm.enemyPlayerStatusRef.hp,
			youMax = cm.ownerPlayerStatusRef.hpMax,
			enemyMax = cm.enemyPlayerStatusRef.hpMax
		});
	}

	#endregion

	/// <summary>
	/// Get-or-create the row for a card. Returns null for null/neutral cards (the single exclusion
	/// point). Rows are created with all-zero stats so deck/generated cards show on the Result
	/// screen even when they never recorded anything.
	/// </summary>
	private PerCardStatRecord EnsureRecord(CardScript card)
	{
		if (card == null) return null;
		if (card.IsNeutralCard) return null;
		if (card.IsUtilityPassive) return null; // no combat effect chain: would be an all-zero row

		var faction = ResolveCreatorSide(card);
		string typeID = ResolveTypeID(card);
		string key = typeID + "|" + faction;

		if (!_records.TryGetValue(key, out var record))
		{
			record = new PerCardStatRecord
			{
				cardTypeID = typeID,
				displayName = card.GetDisplayName(),
				faction = faction,
				instanceCount = _deckCounts.TryGetValue(key, out var count) ? count : 1
			};
			_records[key] = record;
		}
		return record;
	}

	private static string ResolveTypeID(CardScript card)
	{
		return string.IsNullOrEmpty(card.cardTypeID) ? card.gameObject.name : card.cardTypeID;
	}

	/// <summary>Creator side of a card: the registered value if known, otherwise its current owner faction.</summary>
	private CardFaction ResolveCreatorSide(CardScript card)
	{
		if (card != null && _creatorSides.TryGetValue(card, out var side)) return side;
		return ResolveFaction(card);
	}

	private static CardFaction ResolveFaction(CardScript card)
	{
		var cm = CombatManager.Me;
		if (cm != null && card.myStatusRef == cm.ownerPlayerStatusRef)
		{
			return CardFaction.Player;
		}
		return CardFaction.Enemy;
	}

	/// <summary>
	/// Rows for the Result screen, sorted by DamageDealtToOpponent desc, then faction (Player first).
	/// Row sort is independent of the registry's columnSortPriority (which orders columns).
	/// </summary>
	public List<PerCardStatRecord> GetSessionRows()
	{
		return _records.Values
			.OrderByDescending(r => r.GetValue(CombatStatType.DamageDealtToOpponent))
			.ThenBy(r => r.faction)
			.ToList();
	}
}
