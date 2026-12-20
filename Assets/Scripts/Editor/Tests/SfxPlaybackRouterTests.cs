using System;
using NUnit.Framework;

public class SfxPlaybackRouterTests
{
	[Test]
	public void Constructor_RequiresAtLeastOneVoice()
	{
		Assert.Throws<ArgumentOutOfRangeException>(() => new SfxPlaybackRouter(0));
		Assert.Throws<ArgumentOutOfRangeException>(() => new SfxPlaybackRouter(-1));
	}

	[Test]
	public void TryRoute_AssignsFirstFreeVoiceAndNeverUsesBusyOnes()
	{
		var router = new SfxPlaybackRouter(3);
		bool[] busy = { true, false, false };
		Assert.IsTrue(router.TryRoute(SfxCue.CA04, 10, busy, out int first));
		Assert.AreEqual(1, first);
		Assert.IsTrue(router.TryRoute(SfxCue.CA04, 10, busy, out int second));
		Assert.AreEqual(1, second, "Cues without a rate limit may share the first idle voice");
		busy[1] = true;
		Assert.IsTrue(router.TryRoute(SfxCue.CA04, 10, busy, out int third));
		Assert.AreEqual(2, third);
	}

	[Test]
	public void TryRoute_ReturnsFalseAndConsumesNothingWhenAllVoicesAreBusy()
	{
		var router = new SfxPlaybackRouter(2);
		bool[] busy = { true, false };
		Assert.IsTrue(router.TryRoute(SfxCue.BHover, 5, busy, out _));
		busy[0] = true;
		busy[1] = true;
		Assert.IsFalse(router.TryRoute(SfxCue.CA04, 5, busy, out int blockedVoice));
		Assert.AreEqual(-1, blockedVoice);
		busy[0] = false;
		Assert.IsTrue(router.TryRoute(SfxCue.CA04, 5, busy, out int next), "A rejected call must not consume the cooldown");
		Assert.AreEqual(0, next);
	}

	[Test]
	public void TryRoute_RejectsSameCueInsideCooldownButAllowsBoundaryAndOtherCues()
	{
		const SfxCue cue = SfxCue.BHover;
		double gap = SfxCatalog.Get(cue).MinIntervalSeconds;
		var router = new SfxPlaybackRouter(2);
		bool[] busy = new bool[2];
		Assert.IsTrue(router.TryRoute(cue, 100.0, busy, out _));
		Assert.IsFalse(router.TryRoute(cue, 100.0 + gap * 0.5, busy, out _));
		Assert.IsFalse(router.TryRoute(cue, 100.0 + gap - 0.0001, busy, out _));
		Assert.IsTrue(router.TryRoute(SfxCue.CHover, 100.0 + gap * 0.5, busy, out _), "Cooldown is per cue");
		Assert.IsTrue(router.TryRoute(cue, 100.0 + gap, busy, out _), "The boundary is inclusive as allowed");
	}

	[Test]
	public void TryRoute_UnthrottledCueCanRepeatImmediately()
	{
		var router = new SfxPlaybackRouter(1);
		bool[] busy = new bool[1];
		Assert.IsTrue(router.TryRoute(SfxCue.CA04, 1, busy, out _));
		Assert.IsTrue(router.TryRoute(SfxCue.CA04, 1, busy, out _));
	}

	[Test]
	public void TryRoute_RejectsUnknownCuesAndInvalidTime()
	{
		var router = new SfxPlaybackRouter(1);
		bool[] busy = new bool[1];
		Assert.IsFalse(router.TryRoute((SfxCue)(-1), 1, busy, out _));
		Assert.IsFalse(router.TryRoute((SfxCue)999, 1, busy, out _));
		Assert.IsFalse(router.TryRoute(SfxCue.CA04, double.NaN, busy, out _));
		Assert.IsFalse(router.TryRoute(SfxCue.CA04, double.PositiveInfinity, busy, out _));
	}

	[Test]
	public void TryRoute_ValidatesTheBusyMapShape()
	{
		var router = new SfxPlaybackRouter(2);
		Assert.Throws<ArgumentNullException>(() => router.TryRoute(SfxCue.CA04, 1, null, out _));
		Assert.Throws<ArgumentException>(() => router.TryRoute(SfxCue.CA04, 1, new bool[1], out _));
		Assert.IsTrue(router.TryRoute(SfxCue.CA04, 1, new bool[3], out _), "A larger map is harmless");
	}

	[Test]
	public void Reset_ClearsCooldowns()
	{
		var router = new SfxPlaybackRouter(1);
		bool[] busy = new bool[1];
		Assert.IsTrue(router.TryRoute(SfxCue.BHover, 50, busy, out _));
		Assert.IsFalse(router.TryRoute(SfxCue.BHover, 50.001, busy, out _));
		router.Reset();
		Assert.IsTrue(router.TryRoute(SfxCue.BHover, 50.001, busy, out _));
	}
}
