using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

/// <summary>
/// One chart line: a (cardTypeID, creatorSide) record rendered as a cumulative polyline.
/// cumulative[r] = total contributed through display round r+1 (axis is 1..roundCount);
/// total = the side-column headline number; displayName already carries the "(N)" copies
/// suffix when the initial-deck copy count is 2+ (migrated from the old table panel).
/// </summary>
public class ChartSeries
{
	public string displayName;
	public int copies;
	public float total;
	public float[] cumulative;
}

/// <summary>
/// One metric group inside a chart tab: the same stat rendered as 我方/敌方 dual columns.
/// sharedYMax is the shared-scale maximum (both columns), youOwnYMax/enemyOwnYMax are the
/// per-side maxima for the own-scale toggle (one global button flips every group at once).
/// </summary>
public class ChartMetricGroup
{
	public string label;
	public List<ChartSeries> you = new List<ChartSeries>();
	public List<ChartSeries> enemy = new List<ChartSeries>();
	public float youTotal;
	public float enemyTotal;
	public float sharedYMax;
	public float youOwnYMax;
	public float enemyOwnYMax;
}

/// <summary>One tab of the Result stats page: label, footnote line, and its metric groups.</summary>
public class ChartTab
{
	public string tabLabel;
	public string footnote;
	public List<ChartMetricGroup> groups = new List<ChartMetricGroup>();
}

/// <summary>
/// The full chart payload for the Result stats page (plan-result-stats-port-2026-12-08 §2.3).
/// Tab order and group labels are the user-ruled contract: 伤害(主组无标签,自伤) /
/// 埋葬(埋葬,被葬) / 复活(复活,被复活) / 频率(揭晓,生成) / 强化(强化,被强化) — every tab
/// carries exactly two groups (four chart columns); labels never carry "×N" or parentheticals.
/// </summary>
public class ResultChartPack
{
	public List<ChartTab> tabs = new List<ChartTab>();
	/// <summary>Chart x-axis length = the largest round any stat was stamped with (tracker maxRoundSeen).</summary>
	public int roundCount;
	/// <summary>Σ TriggerCount across all rows — the 频率 tab footnote's session total.</summary>
	public float revealFooterTotal;
	/// <summary>HP trajectory samples (round 0 = combat start, boundary samples, final sample).</summary>
	public List<HpSample> trajectory = new List<HpSample>();
	public int youHpMax;
	public int enemyHpMax;
}

/// <summary>
/// Pure-static builder turning tracker session rows + HP trajectory into the Result page's
/// chart pack (ShopBoardPipeline precedent: no MonoBehaviour, no singleton reads, plain
/// inputs — trivially unit-testable). All groups filter to contributors > 0 (dealers-only
/// semantics; zero rows collapse into tab footnotes instead of lines) and sort by total
/// descending. Accumulation mirrors the demo's cumFill: sparse per-round buckets expand to
/// per-round cumulative totals through roundCount.
/// </summary>
public static class CombatChartPackBuilder
{
	/// <summary>Per-tab group definitions: (tab label, footnote, groups). Keep in sync with plan §2.3.</summary>
	public static ResultChartPack Build(List<PerCardStatRecord> rows, IReadOnlyList<HpSample> trajectory, int maxRoundSeen)
	{
		int roundCount = Mathf.Max(1, maxRoundSeen);
		var pack = new ResultChartPack
		{
			roundCount = roundCount,
			trajectory = trajectory != null ? trajectory.ToList() : new List<HpSample>(),
			revealFooterTotal = SumStat(rows, CombatStatType.TriggerCount)
		};
		if (pack.trajectory.Count > 0)
		{
			pack.youHpMax = pack.trajectory[0].youMax;
			pack.enemyHpMax = pack.trajectory[0].enemyMax;
		}

		var youRows = FilterSide(rows, CardFaction.Player);
		var enemyRows = FilterSide(rows, CardFaction.Enemy);

		// 伤害: dealers-only damage to opponent (unlabeled main group) + self-damage group.
		var damageTab = new ChartTab
		{
			tabLabel = "伤害",
			footnote = "",
			groups =
			{
				BuildGroup("", youRows, enemyRows, r => GetValue(r, CombatStatType.DamageDealtToOpponent),
					r => BucketsOf(r, CombatStatType.DamageDealtToOpponent), roundCount),
				BuildGroup("自伤", youRows, enemyRows, r => GetValue(r, CombatStatType.DamageDealtToSelf),
					r => BucketsOf(r, CombatStatType.DamageDealtToSelf), roundCount)
			}
		};
		pack.tabs.Add(damageTab);

		// 强化: attack given / received — every enhancement event, giver vs receiver.
		var enhanceTab = new ChartTab
		{
			tabLabel = "强化",
			footnote = "",
			groups =
			{
				BuildGroup("强化", youRows, enemyRows, r => GetValue(r, CombatStatType.AttackGiven),
					r => BucketsOf(r, CombatStatType.AttackGiven), roundCount),
				BuildGroup("被强化", youRows, enemyRows, r => GetValue(r, CombatStatType.AttackReceived),
					r => BucketsOf(r, CombatStatType.AttackReceived), roundCount)
			}
		};
		pack.tabs.Add(enhanceTab);

		// 埋葬: caused-by (friendly + enemy victims merged into one line) + suffered.
		var burialTab = new ChartTab
		{
			tabLabel = "埋葬",
			footnote = "", // explanatory attribution note ruled out 12-12
			groups =
			{
				BuildGroup("埋葬", youRows, enemyRows,
					r => GetValue(r, CombatStatType.FriendlyBuried) + GetValue(r, CombatStatType.EnemyBuried),
					r => MergedBuckets(r, CombatStatType.FriendlyBuried, CombatStatType.EnemyBuried), roundCount),
				BuildGroup("被葬", youRows, enemyRows, r => GetValue(r, CombatStatType.TimesBuried),
					r => BucketsOf(r, CombatStatType.TimesBuried), roundCount)
			}
		};
		pack.tabs.Add(burialTab);

		// 复活: revive triggers by source side + times revived by victim side.
		var reviveTab = new ChartTab
		{
			tabLabel = "复活",
			footnote = "",
			groups =
			{
				BuildGroup("复活", youRows, enemyRows, r => GetValue(r, CombatStatType.RevivesTriggered),
					r => BucketsOf(r, CombatStatType.RevivesTriggered), roundCount),
				BuildGroup("被复活", youRows, enemyRows, r => GetValue(r, CombatStatType.TimesRevived),
					r => BucketsOf(r, CombatStatType.TimesRevived), roundCount)
			}
		};
		pack.tabs.Add(reviveTab);

		// 频率: trigger counts (every contributor, no top-N cut) + generation by creator.
		var freqTab = new ChartTab
		{
			tabLabel = "频率",
			footnote = "",
			groups =
			{
				BuildGroup("揭晓", youRows, enemyRows, r => GetValue(r, CombatStatType.TriggerCount),
					r => BucketsOf(r, CombatStatType.TriggerCount), roundCount),
				BuildGroup("生成", youRows, enemyRows, r => GetValue(r, CombatStatType.CardsGenerated),
					r => BucketsOf(r, CombatStatType.CardsGenerated), roundCount)
			}
		};
		pack.tabs.Add(freqTab);

		return pack;
	}

	private static List<PerCardStatRecord> FilterSide(List<PerCardStatRecord> rows, CardFaction faction)
	{
		return rows != null ? rows.Where(r => r.faction == faction).ToList() : new List<PerCardStatRecord>();
	}

	private static float GetValue(PerCardStatRecord row, CombatStatType stat)
	{
		return row != null ? row.GetValue(stat) : 0f;
	}

	private static float SumStat(List<PerCardStatRecord> rows, CombatStatType stat)
	{
		float total = 0f;
		if (rows != null)
		{
			foreach (var row in rows) total += row.GetValue(stat);
		}
		return total;
	}

	private static int ZeroContributorCount(List<PerCardStatRecord> rows, CombatStatType stat)
	{
		int count = 0;
		if (rows != null)
		{
			foreach (var row in rows)
			{
				if (row.GetValue(stat) <= 0f) count++;
			}
		}
		return count;
	}

	private static List<RoundBucket> BucketsOf(PerCardStatRecord row, CombatStatType stat)
	{
		if (row == null) return null;
		return row.roundBuckets.TryGetValue(stat, out var buckets) ? buckets : null;
	}

	/// <summary>Merge two stats' buckets into one sparse list (round keys unique across the pair).</summary>
	private static List<RoundBucket> MergedBuckets(PerCardStatRecord row, CombatStatType a, CombatStatType b)
	{
		var merged = new List<RoundBucket>();
		foreach (var buckets in new[] { BucketsOf(row, a), BucketsOf(row, b) })
		{
			if (buckets == null) continue;
			foreach (var bucket in buckets)
			{
				var existing = merged.Find(m => m.round == bucket.round);
				if (existing != null) existing.amount += bucket.amount;
				else merged.Add(new RoundBucket { round = bucket.round, amount = bucket.amount });
			}
		}
		return merged;
	}

	private static ChartMetricGroup BuildGroup(string label, List<PerCardStatRecord> youRows, List<PerCardStatRecord> enemyRows,
		Func<PerCardStatRecord, float> totalOf, Func<PerCardStatRecord, List<RoundBucket>> bucketsOf, int roundCount)
	{
		var group = new ChartMetricGroup { label = label };
		group.you = BuildSide(youRows, totalOf, bucketsOf, roundCount);
		group.enemy = BuildSide(enemyRows, totalOf, bucketsOf, roundCount);
		group.youTotal = group.you.Sum(s => s.total);
		group.enemyTotal = group.enemy.Sum(s => s.total);
		group.youOwnYMax = MaxCumulative(group.you);
		group.enemyOwnYMax = MaxCumulative(group.enemy);
		group.sharedYMax = Mathf.Max(group.youOwnYMax, group.enemyOwnYMax);
		return group;
	}

	private static List<ChartSeries> BuildSide(List<PerCardStatRecord> rows, Func<PerCardStatRecord, float> totalOf,
		Func<PerCardStatRecord, List<RoundBucket>> bucketsOf, int roundCount)
	{
		return rows.Where(r => totalOf(r) > 0f)
			.OrderByDescending(totalOf)
			.Select(r => new ChartSeries
			{
				displayName = r.instanceCount >= 2 ? r.displayName + " (" + r.instanceCount + ")" : r.displayName,
				copies = r.instanceCount,
				total = totalOf(r),
				cumulative = Cumulative(bucketsOf(r), roundCount)
			})
			.ToList();
	}

	private static float MaxCumulative(List<ChartSeries> series)
	{
		float max = 0f;
		foreach (var s in series)
		{
			foreach (var value in s.cumulative)
			{
				if (value > max) max = value;
			}
		}
		return max;
	}

	/// <summary>Sparse [[round, amount], ...] → cumulative total through each display round (1..roundCount).</summary>
	private static float[] Cumulative(List<RoundBucket> buckets, int roundCount)
	{
		var result = new float[Mathf.Max(1, roundCount)];
		float acc = 0f;
		for (int round = 1; round <= roundCount; round++)
		{
			if (buckets != null)
			{
				foreach (var bucket in buckets)
				{
					if (bucket.round == round) acc += bucket.amount;
				}
			}
			result[round - 1] = acc;
		}
		return result;
	}
}
