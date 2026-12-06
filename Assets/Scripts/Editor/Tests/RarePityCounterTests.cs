using NUnit.Framework;

/// <summary>
/// EditMode tests for the pure run-scoped rare-pity state
/// (plans/plan-shop-rare-pity-2026-12-06.md): base threshold + escalation per rare-offer board.
/// </summary>
public class RarePityCounterTests
{
	[Test]
	public void ShouldForce_FiresAfterBaseThreshold()
	{
		var counter = new RarePityCounter();
		for (int i = 0; i < 8; i++)
		{
			Assert.IsFalse(counter.ShouldForce(8, 2), "board " + (i + 1) + " must not force yet");
			counter.Observe(false);
		}
		Assert.IsTrue(counter.ShouldForce(8, 2));
	}

	[Test]
	public void Observe_RareOfferResetsAndEscalatesThreshold()
	{
		var counter = new RarePityCounter();
		for (int i = 0; i < 8; i++) counter.Observe(false);
		Assert.IsTrue(counter.ShouldForce(8, 2));

		counter.Observe(true);
		Assert.AreEqual(0, counter.ConsecutiveBoardsWithoutRare);
		Assert.AreEqual(1, counter.RareOfferBoards);

		for (int i = 0; i < 10; i++)
		{
			Assert.IsFalse(counter.ShouldForce(8, 2), "effective threshold is 10 after one rare offer");
			counter.Observe(false);
		}
		Assert.IsTrue(counter.ShouldForce(8, 2));
	}

	[Test]
	public void Observe_FailedForceDoesNotEscalate()
	{
		var counter = new RarePityCounter();
		for (int i = 0; i < 8; i++) counter.Observe(false);
		Assert.IsTrue(counter.ShouldForce(8, 2));

		counter.Observe(false); // forced board found no rare candidate
		Assert.AreEqual(9, counter.ConsecutiveBoardsWithoutRare);
		Assert.AreEqual(0, counter.RareOfferBoards);
		Assert.IsTrue(counter.ShouldForce(8, 2), "the charged pity retries on the next board");
	}

	[Test]
	public void Reset_ClearsBothCounters()
	{
		var counter = new RarePityCounter();
		counter.Observe(false);
		counter.Observe(true);
		counter.Reset();
		Assert.AreEqual(0, counter.ConsecutiveBoardsWithoutRare);
		Assert.AreEqual(0, counter.RareOfferBoards);
	}

	[Test]
	public void ZeroBase_DisablesPity()
	{
		var counter = new RarePityCounter();
		for (int i = 0; i < 100; i++) counter.Observe(false);
		Assert.IsFalse(counter.ShouldForce(0, 2));
	}

	[Test]
	public void ZeroEscalation_KeepsFixedThreshold()
	{
		var counter = new RarePityCounter();
		counter.Observe(true);
		for (int i = 0; i < 8; i++) counter.Observe(false);
		Assert.IsTrue(counter.ShouldForce(8, 0));
	}
}
