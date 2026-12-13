using DefaultNamespace.Managers;
using NUnit.Framework;

/// <summary>
/// E2 (plan S1): the two predicates that guard the settle mode. They must stay identical in inputs -
/// a flagged-but-bypassed run-end that deferred the reset but never activated the mode would strand
/// ResetRun (12-09 review P1).
/// </summary>
public class ShopSettleModeTests
{
	[Test]
	public void Activation_NeedsFlagDriverAndAPendingSession()
	{
		Assert.IsTrue(ShopSettleMode.ShouldActivate(true, true, true));
		Assert.IsFalse(ShopSettleMode.ShouldActivate(false, true, true), "flag off -> no mode");
		Assert.IsFalse(ShopSettleMode.ShouldActivate(true, false, true), "bypass -> no mode");
		Assert.IsFalse(ShopSettleMode.ShouldActivate(true, true, false), "no granted picks -> no mode");
	}

	[Test]
	public void ResetDeferral_OnlyOnARunEnd_WithFlagAndDriver()
	{
		Assert.IsTrue(PhaseManager.ShouldDeferResetToSettleMode(true, true, true));
		Assert.IsFalse(PhaseManager.ShouldDeferResetToSettleMode(false, true, true), "mid-run battles keep the inline reset");
		Assert.IsFalse(PhaseManager.ShouldDeferResetToSettleMode(true, false, true), "flag off -> inline reset");
		Assert.IsFalse(PhaseManager.ShouldDeferResetToSettleMode(true, true, false), "bypass -> inline reset");
	}

	[Test]
	public void DeferralAndActivation_Agree_OnEveryInputCombination()
	{
		// Deferral adds `isRunEnded`; activation adds `hasPendingSession`. Whenever both are true the
		// two must agree, and a deferred reset implies the mode will run (flag + driver).
		foreach (bool flag in new[] { false, true })
		{
			foreach (bool driver in new[] { false, true })
			{
				bool defer = PhaseManager.ShouldDeferResetToSettleMode(true, flag, driver);
				bool activate = ShopSettleMode.ShouldActivate(flag, driver, true);
				Assert.AreEqual(defer, activate,
					"defer/activate must agree for flag=" + flag + " driver=" + driver);
			}
		}
	}
}
