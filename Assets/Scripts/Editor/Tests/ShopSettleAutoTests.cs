using NUnit.Framework;

public class ShopSettleAutoTests
{
	[Test]
	public void NextAutoSettleStep_RespectsAutoPauseAndEntryGates()
	{
		Assert.AreEqual(ShopSettleMode.AutoSettleStep.None, ShopSettleMode.NextAutoSettleStep(
			false, false, false, false, 3, 0, 0, true));
		Assert.AreEqual(ShopSettleMode.AutoSettleStep.None, ShopSettleMode.NextAutoSettleStep(
			true, true, false, false, 3, 0, 0, true));
		Assert.AreEqual(ShopSettleMode.AutoSettleStep.None, ShopSettleMode.NextAutoSettleStep(
			true, false, true, false, 3, 0, 0, true));
	}

	[Test]
	public void NextAutoSettleStep_PrefersChoosingTheFirstPack()
	{
		Assert.AreEqual(ShopSettleMode.AutoSettleStep.ChooseFirstPack, ShopSettleMode.NextAutoSettleStep(
			true, false, false, false, 3, 2, 1, true));
	}

	[Test]
	public void NextAutoSettleStep_RevealsUntilEverySpreadCardFlipped()
	{
		Assert.AreEqual(ShopSettleMode.AutoSettleStep.RevealSpread, ShopSettleMode.NextAutoSettleStep(
			true, false, false, false, 0, 3, 2, false));
		Assert.AreEqual(ShopSettleMode.AutoSettleStep.None, ShopSettleMode.NextAutoSettleStep(
			true, false, false, false, 0, 3, 3, false));
	}

	[Test]
	public void NextAutoSettleStep_ForwardsOnlyWhenReadyAndNotAlreadyExiting()
	{
		Assert.AreEqual(ShopSettleMode.AutoSettleStep.Forward, ShopSettleMode.NextAutoSettleStep(
			true, false, false, false, 0, 3, 3, true));
		Assert.AreEqual(ShopSettleMode.AutoSettleStep.None, ShopSettleMode.NextAutoSettleStep(
			true, false, false, true, 0, 3, 3, true));
		Assert.AreEqual(ShopSettleMode.AutoSettleStep.None, ShopSettleMode.NextAutoSettleStep(
			true, false, false, false, 0, 3, 3, false));
	}

	[Test]
	public void NextAutoSettleStep_NoPackEndState_UsesReadyForward()
	{
		Assert.AreEqual(ShopSettleMode.AutoSettleStep.Forward, ShopSettleMode.NextAutoSettleStep(
			true, false, false, false, 0, 0, 0, true));
		Assert.AreEqual(ShopSettleMode.AutoSettleStep.None, ShopSettleMode.NextAutoSettleStep(
			true, true, false, false, 0, 0, 0, true));
	}
}
