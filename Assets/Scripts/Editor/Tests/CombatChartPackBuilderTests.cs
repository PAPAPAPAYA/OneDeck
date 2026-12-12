using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEngine;

/// <summary>
/// EditMode tests for CombatChartPackBuilder: tab/group label contract, dealers-only
/// filtering, cumulative expansion, buried-side merge, shared/own y-maxima, copies suffix,
/// footnotes, and empty-input guards. Pure static builder — records and buckets are
/// constructed directly, no scene rig needed.
/// </summary>
public class CombatChartPackBuilderTests
{
	private static PerCardStatRecord MakeRow(CardFaction faction, string name, string typeID, int copies = 1)
	{
		return new PerCardStatRecord
		{
			cardTypeID = typeID,
			displayName = name,
			faction = faction,
			instanceCount = copies
		};
	}

	private static void SetStat(PerCardStatRecord row, CombatStatType stat, params (int round, float amount)[] buckets)
	{
		float total = 0f;
		var list = new List<RoundBucket>();
		foreach (var (round, amount) in buckets)
		{
			list.Add(new RoundBucket { round = round, amount = amount });
			total += amount;
		}
		row.values[stat] = total;
		if (list.Count > 0) row.roundBuckets[stat] = list;
	}

	private static ResultChartPack Build(List<PerCardStatRecord> rows, int maxRoundSeen, List<HpSample> trajectory = null)
	{
		return CombatChartPackBuilder.Build(rows, trajectory, maxRoundSeen);
	}

	[Test]
	public void Build_ProducesFiveTabs_WithRuledGroupLabels()
	{
		var pack = Build(new List<PerCardStatRecord>(), 3);

		CollectionAssert.AreEqual(new[] { "伤害", "强化", "埋葬", "复活", "频率" },
			pack.tabs.Select(t => t.tabLabel).ToList(), "tab order/labels are the user-ruled contract (12-12: 强化 between 伤害 and 埋葬)");
		CollectionAssert.AreEqual(new[] { "", "自伤" }, pack.tabs[0].groups.Select(g => g.label).ToList());
		CollectionAssert.AreEqual(new[] { "强化", "被强化" }, pack.tabs[1].groups.Select(g => g.label).ToList());
		CollectionAssert.AreEqual(new[] { "埋葬", "被葬" }, pack.tabs[2].groups.Select(g => g.label).ToList());
		CollectionAssert.AreEqual(new[] { "复活", "被复活" }, pack.tabs[3].groups.Select(g => g.label).ToList());
		CollectionAssert.AreEqual(new[] { "揭晓", "生成" }, pack.tabs[4].groups.Select(g => g.label).ToList());
		Assert.IsTrue(pack.tabs.All(t => t.groups.Count == 2), "every tab carries exactly two groups (four chart columns)");
	}

	[Test]
	public void DealersOnly_FiltersZeroRows_AndFootnoteCountsThem()
	{
		var dealer = MakeRow(CardFaction.Player, "司悼人", "mourner");
		SetStat(dealer, CombatStatType.DamageDealtToOpponent, (2, 2), (3, 2));
		var zero = MakeRow(CardFaction.Player, "未触发", "idle");
		var enemyDealer = MakeRow(CardFaction.Enemy, "血祭", "blood_pact");
		SetStat(enemyDealer, CombatStatType.DamageDealtToOpponent, (1, 4));

		var pack = Build(new List<PerCardStatRecord> { dealer, zero, enemyDealer }, 3);
		var main = pack.tabs[0].groups[0];

		Assert.AreEqual(1, main.you.Count, "zero-damage rows collapse out of the chart");
		Assert.AreEqual("司悼人", main.you[0].displayName);
		Assert.AreEqual(4f, main.enemy[0].total);
		Assert.AreEqual("", pack.tabs[0].footnote, "footnotes ruled out entirely (12-12)");
	}

	[Test]
	public void Cumulative_ExpandsSparseBuckets_ThroughRoundCount()
	{
		var row = MakeRow(CardFaction.Player, "Climber", "climber");
		SetStat(row, CombatStatType.DamageDealtToOpponent, (2, 2), (4, 3));

		var pack = Build(new List<PerCardStatRecord> { row }, 5);
		var series = pack.tabs[0].groups[0].you[0];

		Assert.AreEqual(5, series.cumulative.Length, "axis length = maxRoundSeen");
		CollectionAssert.AreEqual(new[] { 0f, 2f, 2f, 5f, 5f }, series.cumulative, "cumulative total holds between events");
		Assert.AreEqual(5f, series.total);
		Assert.AreEqual(5f, pack.tabs[0].groups[0].sharedYMax);
	}

	[Test]
	public void BuriedGroup_MergesFriendlyAndEnemyVictimBuckets()
	{
		var row = MakeRow(CardFaction.Player, "群葬者", "mass_sacrifice");
		SetStat(row, CombatStatType.FriendlyBuried, (1, 2), (3, 1));
		SetStat(row, CombatStatType.EnemyBuried, (2, 4));
		SetStat(row, CombatStatType.TimesBuried, (2, 1));

		var pack = Build(new List<PerCardStatRecord> { row }, 3);
		var buried = pack.tabs[2].groups[0].you[0];
		var suffered = pack.tabs[2].groups[1].you[0];

		Assert.AreEqual(7f, buried.total, "埋葬 line = FriendlyBuried + EnemyBuried merged");
		CollectionAssert.AreEqual(new[] { 2f, 6f, 7f }, buried.cumulative);
		Assert.AreEqual(1f, suffered.total);
	}

	[Test]
	public void SharedAndOwnYMax_FollowSideMaxima()
	{
		var big = MakeRow(CardFaction.Player, "Big", "big");
		SetStat(big, CombatStatType.DamageDealtToOpponent, (1, 10));
		var small = MakeRow(CardFaction.Enemy, "Small", "small");
		SetStat(small, CombatStatType.DamageDealtToOpponent, (1, 4));

		var pack = Build(new List<PerCardStatRecord> { big, small }, 2);
		var group = pack.tabs[0].groups[0];

		Assert.AreEqual(10f, group.sharedYMax, "shared scale = max across both sides");
		Assert.AreEqual(10f, group.youOwnYMax);
		Assert.AreEqual(4f, group.enemyOwnYMax);
		Assert.AreEqual(10f, group.youTotal, "column headers carry the FULL side total");
		Assert.AreEqual(4f, group.enemyTotal);
	}

	[Test]
	public void CopiesSuffix_AppendsParenthetical_OnlyForTwoPlus()
	{
		var single = MakeRow(CardFaction.Player, "司悼人", "mourner_a");
		SetStat(single, CombatStatType.TriggerCount, (1, 1));
		var twin = MakeRow(CardFaction.Player, "司悼人", "mourner_b", copies: 2);
		SetStat(twin, CombatStatType.TriggerCount, (1, 2));

		var pack = Build(new List<PerCardStatRecord> { single, twin }, 1);
		var names = pack.tabs[4].groups[0].you.Select(s => s.displayName).ToList();

		CollectionAssert.AreEqual(new[] { "司悼人 (2)", "司悼人" }, names, "(N) suffix only for 2+ copies; higher total sorts first");
	}

	[Test]
	public void RevealFooterTotal_SumsTriggerCountAcrossSides()
	{
		var you = MakeRow(CardFaction.Player, "A", "a");
		SetStat(you, CombatStatType.TriggerCount, (1, 30));
		var enemy = MakeRow(CardFaction.Enemy, "B", "b");
		SetStat(enemy, CombatStatType.TriggerCount, (1, 15));

		var pack = Build(new List<PerCardStatRecord> { you, enemy }, 1);

		Assert.AreEqual(45f, pack.revealFooterTotal);
		Assert.AreEqual("", pack.tabs[4].footnote, "footnotes ruled out entirely (12-12)");
	}

	[Test]
	public void Trajectory_AndHpMax_PassThrough_FromFirstSample()
	{
		var trajectory = new List<HpSample>
		{
			new HpSample { round = 0, youHp = 50, enemyHp = 50, youMax = 50, enemyMax = 50 },
			new HpSample { round = 1, youHp = 44, enemyHp = 47, youMax = 50, enemyMax = 50 }
		};

		var pack = Build(new List<PerCardStatRecord>(), 1, trajectory);

		Assert.AreEqual(2, pack.trajectory.Count);
		Assert.AreEqual(50, pack.youHpMax);
		Assert.AreEqual(50, pack.enemyHpMax);
	}

	[Test]
	public void EmptyRows_BuildsEmptyPack_WithAtLeastOneRound()
	{
		var pack = Build(null, 0);

		Assert.AreEqual(1, pack.roundCount, "axis floor of 1 round even with no data");
		Assert.IsTrue(pack.tabs.All(t => t.groups.All(g => g.you.Count == 0 && g.enemy.Count == 0)));
		Assert.AreEqual(0f, pack.tabs[0].groups[0].sharedYMax);
	}
}
