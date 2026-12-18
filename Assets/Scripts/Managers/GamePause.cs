using System;
using UnityEngine;

/// <summary>
/// Process-wide pause latch and the player's combat animation-speed preference.
/// Pause is deliberately separate from CombatManager.BlockInput and ShopInputGate's
/// reference count: in-flight animations call ResetInputBlock/Unblock when they finish,
/// which would otherwise erase a pause stored in either counter.
/// </summary>
public static class GamePause
{
	public const string AnimationSpeedPreferenceKey = "OneDeck.Pause.AnimationSpeedIndex";
	public static readonly float[] AnimationSpeedOptions = { 0.5f, 1f, 1.5f, 2f };
	public const int DefaultAnimationSpeedIndex = 1;

	private static bool _isOpen;
	private static int _blockedFrame = -1;
	private static int _animationSpeedIndex = DefaultAnimationSpeedIndex;

	public static bool IsOpen => _isOpen;

	/// <summary>
	/// True while open and on the frame that opened or closed the pause. The frame stamp
	/// keeps the same click/key edge from reaching gameplay when script Update order puts
	/// a gameplay consumer before the pause UI.
	/// </summary>
	public static bool GameplayBlocked => _isOpen || _blockedFrame == Time.frameCount;

	public static int AnimationSpeedIndex => _animationSpeedIndex;
	public static float AnimationSpeed => AnimationSpeedOptions[_animationSpeedIndex];

	public static event Action<bool> PauseChanged;
	public static event Action<int> AnimationSpeedIndexChanged;

	[RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
	private static void ResetRuntimeState()
	{
		_isOpen = false;
		_blockedFrame = -1;
		_animationSpeedIndex = Mathf.Clamp(
			PlayerPrefs.GetInt(AnimationSpeedPreferenceKey, DefaultAnimationSpeedIndex),
			0, AnimationSpeedOptions.Length - 1);
		PauseChanged = null;
		AnimationSpeedIndexChanged = null;
		CombatAnimationPace.SetUserSpeedPreference(AnimationSpeed);
	}

	public static void Open()
	{
		if (_isOpen) return;
		_isOpen = true;
		_blockedFrame = Time.frameCount;
		PauseChanged?.Invoke(true);
	}

	public static void Close()
	{
		if (!_isOpen) return;
		_isOpen = false;
		_blockedFrame = Time.frameCount;
		PauseChanged?.Invoke(false);
	}

	public static void Toggle()
	{
		if (_isOpen) Close();
		else Open();
	}

	/// <summary>
	/// Changes the speed for the next animation segment. The active segment deliberately
	/// keeps its old effective speed; CombatAnimationPace commits the pending value at
	/// the next segment boundary.
	/// </summary>
	public static void SetAnimationSpeedIndex(int index, bool persist = true)
	{
		index = Mathf.Clamp(index, 0, AnimationSpeedOptions.Length - 1);
		bool changed = _animationSpeedIndex != index;
		_animationSpeedIndex = index;
		CombatAnimationPace.SetUserSpeedPreference(AnimationSpeed);
		if (persist)
		{
			PlayerPrefs.SetInt(AnimationSpeedPreferenceKey, index);
			PlayerPrefs.Save();
		}
		if (changed) AnimationSpeedIndexChanged?.Invoke(index);
	}

	/// <summary>Test seam: resets the latch and speed without reading or writing PlayerPrefs.</summary>
	public static void ResetForTests()
	{
		_isOpen = false;
		_blockedFrame = -1;
		_animationSpeedIndex = DefaultAnimationSpeedIndex;
		PauseChanged = null;
		AnimationSpeedIndexChanged = null;
		CombatAnimationPace.SetUserSpeedPreference(AnimationSpeed);
		CombatAnimationPace.ResetToBase(1f);
	}
}
