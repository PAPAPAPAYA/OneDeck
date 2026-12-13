using System.Linq;
using NUnit.Framework;
using UnityEngine;

/// <summary>
/// Tracker -> Builder contract. CombatPerCardStatsTracker produces the rows and HP trajectory
/// that CombatChartPackBuilder consumes, but both sides are unit-tested separately with
/// hand-built records. A field or semantic drift between them would leave both suites green
/// while the real Result page renders empty or wrong charts. This test feeds the tracker's own
/// output straight into the builder.
/// </summary>
public class CombatChartPackIntegrationTests : HeadlessCombatTestFixture
{
	private CombatPerCardStatsTracker _tracker;

	[SetUp]
	public void TrackerSetup()
	{
		var go = CreateGameObject("ContractTracker");
		_tracker = go.AddComponent<CombatPerCardStatsTracker>();
		CombatPerCardStatsTracker.Me = _tracker;
		_tracker.BeginSession();
	}

	[Test]
	public void TrackerRows_AndTrajectory_FeedTheBuilderContract()
	{
		var copyA = CreateCard(true, "ContractCard", "contract_card").GetComponent<CardScript>();
		var copyB = CreateCard(true, "ContractCard", "contract_card").GetComponent<CardScript>();
		CombatManager.combinedDeckZone.Add(copyA.gameObject);
		CombatManager.combinedDeckZone.Add(copyB.gameObject);
		_tracker.RegisterDeckComposition(CombatManager.combinedDeckZone);

		CombatManager.roundNumRef.value = 1;
		_tracker.RecordTrigger(copyA);
		_tracker.RecordTrigger(copyB);
		_tracker.RecordDamage(copyA, 3f, CardFaction.Enemy);
		_tracker.RecordDamage(copyB, 4f, CardFaction.Enemy);

		var pack = CombatChartPackBuilder.Build(
			_tracker.GetSessionRows(), _tracker.HpTrajectory, _tracker.MaxRoundSeen);

		Assert.AreEqual(1, pack.roundCount, "the tracker's maxRoundSeen drives the axis length");
		Assert.AreEqual(2f, pack.revealFooterTotal, "TriggerCount rows feed the reveal footer total");

		var damageSeries = pack.tabs[0].groups[0].you.Single(s => s.displayName.StartsWith("ContractCard"));
		Assert.AreEqual("ContractCard (2)", damageSeries.displayName,
			"RegisterDeckComposition's instanceCount must survive into the builder's copies suffix");
		Assert.AreEqual(7f, damageSeries.total, "RecordDamage rows must land in the damage tab total");
		Assert.AreEqual(7f, damageSeries.cumulative[damageSeries.cumulative.Length - 1],
			"the builder's cumulative expansion must end at the tracker's total");

		var frequencySeries = pack.tabs[4].groups[0].you.Single(s => s.displayName.StartsWith("ContractCard"));
		Assert.AreEqual(2f, frequencySeries.total, "RecordTrigger rows must land in the 频率 tab");
		Assert.AreEqual(100, pack.trajectory[0].youMax,
			"the tracker's initial HP sample carries hpMax into the chart");
	}
}
