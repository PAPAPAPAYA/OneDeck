using NUnit.Framework;

/// <summary>
/// EditMode regression for per-visit Shop seeding (2026-12-06 fix). ShopManager.EnterShop calls
/// Rng.InitShop(Rng.ShopSeedForSession(sessionNum, override)); CombatManager no longer seeds the
/// Shop channel. These tests pin (a) different visits get different streams and (b) InitCombat
/// does not reset the Shop stream.
/// </summary>
public class ShopRngSeedingTests
{
	private const int Draws = 16;
	private const int MaxValue = 100000;

	private static int[] DrawShopSequence(int sessionNumber)
	{
		Rng.InitShop(Rng.ShopSeedForSession(sessionNumber, 0));
		var rng = Rng.Channel(RngChannel.Shop);
		var draws = new int[Draws];
		for (int i = 0; i < Draws; i++)
		{
			draws[i] = rng.Next(MaxValue);
		}
		return draws;
	}

	[TearDown]
	public void TearDown()
	{
		// Leave a fresh run behind; NewRun also drops the per-visit Shop stream.
		Rng.NewRun();
	}

	[Test]
	public void ShopChannel_EachVisit_ProducesDifferentSequences()
	{
		Rng.NewRun();
		var first = DrawShopSequence(0);

		// First-visit rerolls consume the rest of that visit's stream; the next visit is
		// re-seeded from its own session.
		var shop = Rng.Channel(RngChannel.Shop);
		for (int i = 0; i < 24; i++)
		{
			shop.Next(MaxValue);
		}

		var second = DrawShopSequence(1);
		CollectionAssert.AreNotEqual(first, second,
			"per-visit Shop seeds must differ. runSeed=" + Rng.RunSeed
			+ " first=[" + string.Join(",", first) + "] second=[" + string.Join(",", second) + "]");
	}

	[Test]
	public void InitCombat_DoesNotResetTheShopChannel()
	{
		Rng.NewRun();
		int shopSeed = Rng.ShopSeedForSession(3, 0);

		Rng.InitShop(shopSeed);
		var reference = new int[Draws];
		var rng = Rng.Channel(RngChannel.Shop);
		for (int i = 0; i < Draws; i++)
		{
			reference[i] = rng.Next(MaxValue);
		}

		Rng.InitShop(shopSeed);
		var combined = new int[Draws];
		var rng2 = Rng.Channel(RngChannel.Shop);
		for (int i = 0; i < 8; i++)
		{
			combined[i] = rng2.Next(MaxValue);
		}

		// Combat start re-seeds Deck/Target only; the Shop stream must continue, not restart.
		Rng.InitCombat(Rng.ComputeCombatSeed(0));
		for (int i = 8; i < Draws; i++)
		{
			combined[i] = rng2.Next(MaxValue);
		}

		CollectionAssert.AreEqual(reference, combined,
			"InitCombat must not re-seed the Shop channel (Shop is per-visit). runSeed=" + Rng.RunSeed);
	}
}
