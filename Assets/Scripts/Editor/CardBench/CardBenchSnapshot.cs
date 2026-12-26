using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

/// <summary>Serializable-looking DTO used by the window for before/after comparison.</summary>
public sealed class CardBenchCardState
{
	public int InstanceId;
	public string Label = "";
	public string DisplayName = "";
	public string Side = "";
	public string Zone = "";
	public int DeckIndex = -1;
	public int Attack;
	public int AttackTimes;
	public string CardType = "";
	public bool HasAttackEffect;
	public int LifeCurrent;
	public int LifeMax;
	public readonly List<string> Statuses = new List<string>();
	public readonly List<string> Tags = new List<string>();
}

public sealed class CardBenchCounterState
{
	public string Name = "";
	public int Value;
}

/// <summary>Values read back from the real headless objects, never inferred from the input.</summary>
public sealed class CardBenchSnapshot
{
	public int Round;
	public int CardsRevealedThisRound;
	public int TotalCardsRevealed;
	public int OwnerHp;
	public int OwnerHpMax;
	public int OwnerShield;
	public int EnemyHp;
	public int EnemyHpMax;
	public int EnemyShield;
	public int ClosedRecorderCount;
	public readonly List<CardBenchCardState> Cards = new List<CardBenchCardState>();
	public readonly List<CardBenchCounterState> Counters = new List<CardBenchCounterState>();

	public string ToText()
	{
		var sb = new StringBuilder();
		sb.AppendLine("Round " + Round + "  |  reveal counts " + CardsRevealedThisRound + " this round, "
			+ TotalCardsRevealed + " total  |  closed recorders " + ClosedRecorderCount);
		sb.AppendLine("Owner HP " + OwnerHp + "/" + OwnerHpMax + " (+" + OwnerShield + " shield)  |  Enemy HP "
			+ EnemyHp + "/" + EnemyHpMax + " (+" + EnemyShield + " shield)");
		sb.AppendLine("Cards (" + Cards.Count + "):");
		foreach (CardBenchCardState card in Cards)
		{
			string zone = card.Zone == "Deck" ? "Deck[" + card.DeckIndex + "]" : card.Zone;
			string life = card.LifeMax > 0 ? "  Life " + card.LifeCurrent + "/" + card.LifeMax : "";
			sb.Append("  " + zone + "  " + card.DisplayName + " [" + card.Label + "]  ATK " + card.Attack
				+ " x" + card.AttackTimes + life + "  type=" + card.CardType
				+ "  atkEffect=" + (card.HasAttackEffect ? "yes" : "no"));
			if (card.Statuses.Count > 0) sb.Append("  status=[" + string.Join(",", card.Statuses) + "]");
			if (card.Tags.Count > 0) sb.Append("  tags=[" + string.Join(",", card.Tags) + "]");
			sb.AppendLine();
		}
		List<CardBenchCounterState> nonZero = Counters.Where(c => c.Value != 0).ToList();
		sb.AppendLine(nonZero.Count == 0 ? "Counters: all zero" : "Counters:");
		foreach (CardBenchCounterState counter in nonZero) sb.AppendLine("  " + counter.Name + " = " + counter.Value);
		return sb.ToString();
	}
}

/// <summary>Human-readable state diff; covers the mutable state shown by the bench snapshot.</summary>
public static class CardBenchSnapshotDiff
{
	public static List<string> Between(CardBenchSnapshot before, CardBenchSnapshot after)
	{
		var diffs = new List<string>();
		AddInt(diffs, "Round", before.Round, after.Round);
		AddInt(diffs, "Owner HP", before.OwnerHp, after.OwnerHp);
		AddInt(diffs, "Owner max HP", before.OwnerHpMax, after.OwnerHpMax);
		AddInt(diffs, "Owner shield", before.OwnerShield, after.OwnerShield);
		AddInt(diffs, "Enemy HP", before.EnemyHp, after.EnemyHp);
		AddInt(diffs, "Enemy max HP", before.EnemyHpMax, after.EnemyHpMax);
		AddInt(diffs, "Enemy shield", before.EnemyShield, after.EnemyShield);
		AddInt(diffs, "Reveals this round", before.CardsRevealedThisRound, after.CardsRevealedThisRound);
		AddInt(diffs, "Total reveals", before.TotalCardsRevealed, after.TotalCardsRevealed);
		AddInt(diffs, "Closed effect recorders", before.ClosedRecorderCount, after.ClosedRecorderCount);

		Dictionary<int, CardBenchCardState> beforeCards = before.Cards.ToDictionary(c => c.InstanceId);
		Dictionary<int, CardBenchCardState> afterCards = after.Cards.ToDictionary(c => c.InstanceId);
		foreach (CardBenchCardState next in after.Cards)
		{
			if (!beforeCards.TryGetValue(next.InstanceId, out CardBenchCardState previous))
			{
				diffs.Add("+ " + DescribeCard(next) + ": ATK " + next.Attack + " x" + next.AttackTimes
					+ ", Life " + LifeText(next) + ExtraText(next));
				continue;
			}
			if (previous.Attack != next.Attack)
				diffs.Add(DescribeCard(next) + " ATK: " + previous.Attack + " -> " + next.Attack);
			if (previous.AttackTimes != next.AttackTimes)
				diffs.Add(DescribeCard(next) + " attack segments: " + previous.AttackTimes + " -> " + next.AttackTimes);
			if (previous.LifeCurrent != next.LifeCurrent)
				diffs.Add(DescribeCard(next) + " Life: " + previous.LifeCurrent + " -> " + next.LifeCurrent);
			if (previous.LifeMax != next.LifeMax)
				diffs.Add(DescribeCard(next) + " max Life: " + previous.LifeMax + " -> " + next.LifeMax);
			if (previous.Zone != next.Zone || previous.DeckIndex != next.DeckIndex)
				diffs.Add(DescribeCard(next) + " position: " + Position(previous) + " -> " + Position(next));
			if (!string.Equals(previous.CardType, next.CardType, StringComparison.Ordinal))
				diffs.Add(DescribeCard(next) + " cardType: " + previous.CardType + " -> " + next.CardType);
			if (previous.HasAttackEffect != next.HasAttackEffect)
				diffs.Add(DescribeCard(next) + " AttackEffect present: " + previous.HasAttackEffect + " -> " + next.HasAttackEffect);
			if (!previous.Statuses.SequenceEqual(next.Statuses))
				diffs.Add(DescribeCard(next) + " statuses: [" + string.Join(",", previous.Statuses) + "] -> ["
					+ string.Join(",", next.Statuses) + "]");
			if (!previous.Tags.SequenceEqual(next.Tags))
				diffs.Add(DescribeCard(next) + " tags: [" + string.Join(",", previous.Tags) + "] -> ["
					+ string.Join(",", next.Tags) + "]");
		}
		foreach (CardBenchCardState old in before.Cards)
		{
			if (!afterCards.ContainsKey(old.InstanceId)) diffs.Add("- " + DescribeCard(old));
		}

		Dictionary<string, int> beforeCounters = before.Counters.ToDictionary(c => c.Name, c => c.Value);
		Dictionary<string, int> afterCounters = after.Counters.ToDictionary(c => c.Name, c => c.Value);
		foreach (KeyValuePair<string, int> pair in afterCounters)
		{
			int old = beforeCounters.TryGetValue(pair.Key, out int value) ? value : 0;
			if (old != pair.Value) diffs.Add(pair.Key + ": " + old + " -> " + pair.Value);
		}
		return diffs;
	}

	private static void AddInt(List<string> diffs, string name, int before, int after)
	{
		if (before != after) diffs.Add(name + ": " + before + " -> " + after);
	}

	private static string Position(CardBenchCardState card)
	{
		return card.Zone == "Deck" ? "Deck[" + card.DeckIndex + "]" : card.Zone;
	}

	private static string LifeText(CardBenchCardState card)
	{
		return card.LifeMax > 0 ? card.LifeCurrent + "/" + card.LifeMax : card.LifeCurrent.ToString();
	}

	private static string ExtraText(CardBenchCardState card)
	{
		var sb = new StringBuilder();
		if (card.Statuses.Count > 0) sb.Append("  status=[" + string.Join(",", card.Statuses) + "]");
		if (card.Tags.Count > 0) sb.Append("  tags=[" + string.Join(",", card.Tags) + "]");
		return sb.ToString();
	}

	private static string DescribeCard(CardBenchCardState card)
	{
		return card.Label + " (" + card.Side + ") at " + Position(card);
	}
}

public sealed class CardBenchLogEntry
{
	public string Type = "";
	public string Message = "";
	public string StackTrace = "";

	public bool IsProblem
	{
		get { return Type == "Error" || Type == "Exception" || Type == "Assert"; }
	}

	public string ToDisplay()
	{
		return IsProblem && !string.IsNullOrEmpty(StackTrace) ? Type + ": " + Message + "\n" + StackTrace : Type + ": " + Message;
	}
}

/// <summary>What one bench action did, including the snapshots' diff and its captured logs.</summary>
public sealed class CardBenchActionResult
{
	public string Action = "";
	public string Error = "";
	public int DroppedLogCount;
	public readonly List<string> Diff = new List<string>();
	public readonly List<CardBenchLogEntry> Logs = new List<CardBenchLogEntry>();
	public readonly List<string> Warnings = new List<string>();

	public string ToReport()
	{
		var sb = new StringBuilder();
		sb.AppendLine("Action: " + Action);
		if (!string.IsNullOrEmpty(Error)) sb.AppendLine("ERROR: " + Error);
		foreach (string warning in Warnings) sb.AppendLine("WARNING: " + warning);
		if (Diff.Count == 0) sb.AppendLine("Observed state: no change.");
		else
		{
			sb.AppendLine("Observed changes:");
			foreach (string line in Diff) sb.AppendLine("  " + line);
		}
		foreach (CardBenchLogEntry log in Logs) sb.AppendLine("[" + log.Type + "] " + log.Message);
		if (DroppedLogCount > 0) sb.AppendLine("... " + DroppedLogCount + " more log(s) dropped (256-entry cap).");
		return sb.ToString();
	}
}
