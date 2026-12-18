using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;

public class GamePauseTests
{
	[SetUp]
	public void SetUp()
	{
		GamePause.ResetForTests();
	}

	[TearDown]
	public void TearDown()
	{
		GamePause.ResetForTests();
	}

	[Test]
	public void OpenAndClose_AreIdempotentAndPublishOnlyTransitions()
	{
		var states = new List<bool>();
		void OnPauseChanged(bool open) => states.Add(open);
		GamePause.PauseChanged += OnPauseChanged;
		try
		{
			GamePause.Open();
			GamePause.Open();
			Assert.IsTrue(GamePause.IsOpen);
			Assert.IsTrue(GamePause.GameplayBlocked);

			GamePause.Close();
			GamePause.Close();
			Assert.IsFalse(GamePause.IsOpen);

			GamePause.Toggle();
			Assert.IsTrue(GamePause.IsOpen);
		}
		finally
		{
			GamePause.PauseChanged -= OnPauseChanged;
		}

		CollectionAssert.AreEqual(new[] { true, false, true }, states);
	}

	[Test]
	public void SpeedOptions_AreClampedAndOnlyChangedValuesRaiseEvent()
	{
		var changes = new List<int>();
		void OnSpeedChanged(int index) => changes.Add(index);
		GamePause.AnimationSpeedIndexChanged += OnSpeedChanged;
		try
		{
			Assert.AreEqual(1, GamePause.AnimationSpeedIndex);
			Assert.AreEqual(1f, GamePause.AnimationSpeed, 0.0001f);
			CollectionAssert.AreEqual(new[] { 0.5f, 1f, 1.5f, 2f }, GamePause.AnimationSpeedOptions);

			GamePause.SetAnimationSpeedIndex(3, false);
			GamePause.SetAnimationSpeedIndex(3, false);
			Assert.AreEqual(3, GamePause.AnimationSpeedIndex);
			Assert.AreEqual(2f, GamePause.AnimationSpeed, 0.0001f);

			GamePause.SetAnimationSpeedIndex(-10, false);
			Assert.AreEqual(0, GamePause.AnimationSpeedIndex);
			Assert.AreEqual(0.5f, GamePause.AnimationSpeed, 0.0001f);

			GamePause.SetAnimationSpeedIndex(99, false);
			Assert.AreEqual(3, GamePause.AnimationSpeedIndex);
		}
		finally
		{
			GamePause.AnimationSpeedIndexChanged -= OnSpeedChanged;
		}

		CollectionAssert.AreEqual(new[] { 3, 0, 3 }, changes);
	}

	[Test]
	public void SetAnimationSpeedIndex_PersistsWhenRequested()
	{
		string key = GamePause.AnimationSpeedPreferenceKey;
		bool hadValue = PlayerPrefs.HasKey(key);
		int oldValue = PlayerPrefs.GetInt(key, 0);
		try
		{
			GamePause.SetAnimationSpeedIndex(2, true);
			Assert.AreEqual(2, PlayerPrefs.GetInt(key, -1));
		}
		finally
		{
			if (hadValue) PlayerPrefs.SetInt(key, oldValue);
			else PlayerPrefs.DeleteKey(key);
			PlayerPrefs.Save();
		}
	}

	[Test]
	public void ResetForTests_RestoresDefaultLatchAndClearsSubscribers()
	{
		int calls = 0;
		GamePause.PauseChanged += _ => calls++;
		GamePause.Open();
		GamePause.SetAnimationSpeedIndex(0, false);
		Assert.AreEqual(1, calls);

		GamePause.ResetForTests();

		Assert.IsFalse(GamePause.IsOpen);
		Assert.IsFalse(GamePause.GameplayBlocked);
		Assert.AreEqual(1, GamePause.AnimationSpeedIndex);
		GamePause.Open();
		Assert.AreEqual(1, calls, "subscriber should have been cleared by reset");
		GamePause.Close();
	}
}
