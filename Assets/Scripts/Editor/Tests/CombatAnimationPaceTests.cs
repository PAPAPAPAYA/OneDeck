using NUnit.Framework;
using UnityEngine;

/// <summary>
/// CombatAnimationPace (plan 2026-12-13): effective speed = base speed x per-round ramp
/// multiplier, capped at maxMultiplier; firstRampRound is the first roundNumRef value whose
/// speed exceeds base; base pushes keep the active ramp (TestManager speed knob), and
/// ResetToBase clears it at combat enter/exit.
/// </summary>
public class CombatAnimationPaceTests
{
	private CombatAnimationPaceConfigSO _config;

	[SetUp]
	public void SetUp()
	{
		GamePause.ResetForTests();
		CombatAnimationPace.ResetToBase(1f);
		_config = ScriptableObject.CreateInstance<CombatAnimationPaceConfigSO>();
		_config.enabled = true;
		_config.firstRampRound = 1;
		_config.perRoundAdd = 0.15f;
		_config.maxMultiplier = 2f;
		CombatAnimationPace.SetConfigForTests(_config);
		CombatAnimationPace.ResetToBase(1f);
	}

	[TearDown]
	public void TearDown()
	{
		GamePause.ResetForTests();
		CombatAnimationPace.ClearConfigForTests();
		CombatAnimationPace.ResetToBase(1f);
		if (_config != null) Object.DestroyImmediate(_config);
		_config = null;
	}

	[Test]
	public void MissingConfig_LeavesBaseSpeed()
	{
		CombatAnimationPace.SetConfigForTests(null);
		CombatAnimationPace.ResetToBase(2f);
		CombatAnimationPace.ApplyRound(9);
		Assert.AreEqual(2f, CombatAnimationSpeed.SpeedScale, 0.0001f);
	}

	[Test]
	public void DisabledConfig_IgnoresRounds()
	{
		_config.enabled = false;
		CombatAnimationPace.ResetToBase(1f);
		CombatAnimationPace.ApplyRound(9);
		Assert.AreEqual(1f, CombatAnimationSpeed.SpeedScale, 0.0001f);
	}

	[Test]
	public void RoundZero_StaysAtBase()
	{
		CombatAnimationPace.ApplyRound(0);
		Assert.AreEqual(1f, CombatAnimationSpeed.SpeedScale, 0.0001f);
		Assert.AreEqual(1f, CombatAnimationPace.CurrentMultiplier, 0.0001f);
	}

	[Test]
	public void RampsLinearlyPerRound()
	{
		CombatAnimationPace.ApplyRound(1);
		Assert.AreEqual(1.15f, CombatAnimationSpeed.SpeedScale, 0.0001f);
		CombatAnimationPace.ApplyRound(2);
		Assert.AreEqual(1.30f, CombatAnimationSpeed.SpeedScale, 0.0001f);
		CombatAnimationPace.ApplyRound(3);
		Assert.AreEqual(1.45f, CombatAnimationSpeed.SpeedScale, 0.0001f);
	}

	[Test]
	public void CapsAtMaxMultiplier()
	{
		CombatAnimationPace.ApplyRound(20);
		Assert.AreEqual(2f, CombatAnimationSpeed.SpeedScale, 0.0001f);
		Assert.AreEqual(2f, CombatAnimationPace.CurrentMultiplier, 0.0001f);
	}

	[Test]
	public void ComposesWithBaseScale()
	{
		CombatAnimationPace.SetBaseScale(3f);
		CombatAnimationPace.ApplyRound(1);
		Assert.AreEqual(3.45f, CombatAnimationSpeed.SpeedScale, 0.0001f);
		CombatAnimationPace.ApplyRound(20);
		Assert.AreEqual(6f, CombatAnimationSpeed.SpeedScale, 0.0001f);
	}

	[Test]
	public void SetBaseScaleMidRamp_RecomputesFromBase()
	{
		CombatAnimationPace.ApplyRound(2);
		Assert.AreEqual(1.30f, CombatAnimationSpeed.SpeedScale, 0.0001f);
		CombatAnimationPace.SetBaseScale(2f);
		Assert.AreEqual(2.60f, CombatAnimationSpeed.SpeedScale, 0.0001f);
	}

	[Test]
	public void ResetToBase_ClearsRamp()
	{
		CombatAnimationPace.ApplyRound(5);
		Assert.AreEqual(1.75f, CombatAnimationSpeed.SpeedScale, 0.0001f);
		CombatAnimationPace.ResetToBase(1f);
		Assert.AreEqual(1f, CombatAnimationSpeed.SpeedScale, 0.0001f);
		Assert.AreEqual(0, CombatAnimationPace.CurrentRound);
	}

	[Test]
	public void ScaleDuration_UsesEffectiveScale()
	{
		CombatAnimationPace.ApplyRound(1);
		Assert.AreEqual(1f / 1.15f, CombatAnimationSpeed.ScaleDuration(1f), 0.0001f);
	}

	[Test]
	public void FirstRampRoundZero_RampsFirstCycle()
	{
		_config.firstRampRound = 0;
		CombatAnimationPace.ResetToBase(1f);
		CombatAnimationPace.ApplyRound(0);
		Assert.AreEqual(1.15f, CombatAnimationSpeed.SpeedScale, 0.0001f);
	}

	[Test]
	public void FirstRampRoundTwo_DelaysOneRound()
	{
		_config.firstRampRound = 2;
		CombatAnimationPace.ResetToBase(1f);
		CombatAnimationPace.ApplyRound(1);
		Assert.AreEqual(1f, CombatAnimationSpeed.SpeedScale, 0.0001f);
		CombatAnimationPace.ApplyRound(2);
		Assert.AreEqual(1.15f, CombatAnimationSpeed.SpeedScale, 0.0001f);
	}

	[Test]
	public void InvalidValues_AreClamped()
	{
		_config.perRoundAdd = -1f;
		_config.maxMultiplier = 0.5f;
		CombatAnimationPace.ResetToBase(1f);
		CombatAnimationPace.ApplyRound(5);
		Assert.AreEqual(1f, CombatAnimationSpeed.SpeedScale, 0.0001f);
	}

	[Test]
	public void UserSpeed_AppliesOnlyAfterCommitAtNextSegment()
	{
		CombatAnimationPace.ApplyRound(0);
		Assert.AreEqual(1f, CombatAnimationSpeed.SpeedScale, 0.0001f);

		GamePause.SetAnimationSpeedIndex(3, false);
		Assert.AreEqual(1f, CombatAnimationSpeed.SpeedScale, 0.0001f,
			"changing the slider must not alter the segment already playing");

		CombatAnimationPace.ApplyRound(1);
		Assert.AreEqual(1.15f, CombatAnimationSpeed.SpeedScale, 0.0001f,
			"round bookkeeping inside the active segment keeps the old user speed");

		CombatAnimationPace.CommitUserSpeedPreference();
		Assert.AreEqual(2.30f, CombatAnimationSpeed.SpeedScale, 0.0001f);
	}

	[Test]
	public void UserSpeed_ComposesWithBaseAndRoundThenReset()
	{
		GamePause.SetAnimationSpeedIndex(0, false);
		CombatAnimationPace.ResetToBase(1f);
		Assert.AreEqual(0.5f, CombatAnimationSpeed.SpeedScale, 0.0001f);

		CombatAnimationPace.ApplyRound(1);
		Assert.AreEqual(0.575f, CombatAnimationSpeed.SpeedScale, 0.0001f);

		CombatAnimationPace.SetBaseScale(2f);
		Assert.AreEqual(1.15f, CombatAnimationSpeed.SpeedScale, 0.0001f);

		CombatAnimationPace.ResetToBase(1f);
		Assert.AreEqual(0.5f, CombatAnimationSpeed.SpeedScale, 0.0001f);
		Assert.AreEqual(0, CombatAnimationPace.CurrentRound);
	}
}
