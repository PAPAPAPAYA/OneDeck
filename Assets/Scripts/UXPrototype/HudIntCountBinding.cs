using TMPro;
using UnityEngine;

/// <summary>
/// Animated integer text binding shared by the shop's top-bar counters (money, income and the
/// three rarity chips; the money chip was the first user, user ruling 2026-12-13: the shop runs
/// in fixed real time, and all shop counters share one count-up duration). The key selects which
/// shop stat ShopHudBinder pushes into this counter. The value counts to its new target across
/// the shared HudCountUp window (OutQuad, the HP pill's curve). First push snaps; a changed push
/// restarts the count from the last shown value (HudCountBinding semantics); OnDisable stops the
/// count and keeps _shown, so a page re-show rolls from the last shown value. Combat-only money
/// feedback (shake / land pop / zero-out / odometer strips) is not ported — the chips roll plain
/// text only.
/// </summary>
public class HudIntCountBinding : MonoBehaviour
{
	/// <summary>Which shop stat this counter shows; ShopHudBinder routes pushed values by this key.</summary>
	public HudTextBinding.BindingKey key = HudTextBinding.BindingKey.Money;

	/// <summary>Optional format override; empty = the sibling HudTextBinding's format.</summary>
	[TextArea] public string format;
	/// <summary>Optional target override; null = the sibling HudTextBinding's target.</summary>
	public TMP_Text target;

	private HudTextBinding _textBinding;
	private bool _hasInitialized;
	private bool _counting;
	private float _elapsed;
	private int _from;
	private int _target;
	private int _shown;

	/// <summary>Pushes a new value; first push snaps, later changes count toward it.</summary>
	public void SetTarget(int value)
	{
		if (ResolveTarget() == null) return;
		if (!_hasInitialized)
		{
			_hasInitialized = true;
			SetInstant(value);
			return;
		}
		// Settled same-value push: no restart, no rewrite (the binder polls on refresh ticks).
		if (!_counting && _shown == value) return;
		_target = value;
		if (_shown == value)
		{
			_counting = false;
			_elapsed = 0f;
			return;
		}
		// Restart from the last shown value — the same restart-from-shown the HP pill's
		// killed-and-restarted tween performs on a mid-count retarget.
		_from = _shown;
		_elapsed = 0f;
		_counting = true;
		Write();
	}

	private void Update()
	{
		if (_counting) Tick(Time.deltaTime);
	}

	/// <summary>Test seam: advances the count-up by real-time seconds.</summary>
	public void Tick(float deltaTime)
	{
		if (!_counting) return;
		_elapsed += deltaTime;
		float t = Mathf.Clamp01(_elapsed / HudCountUp.Seconds);
		_shown = HudCountUp.LerpInt(_from, _target, t);
		if (t >= 1f)
		{
			_shown = _target;
			_counting = false;
			_elapsed = 0f;
		}
		Write();
	}

	private void SetInstant(int value)
	{
		_shown = value;
		_target = value;
		_from = value;
		_counting = false;
		_elapsed = 0f;
		Write();
	}

	private void Write()
	{
		TMP_Text destination = ResolveTarget();
		if (destination == null) return;
		destination.text = string.Format(ResolveFormat(), _shown);
	}

	private TMP_Text ResolveTarget()
	{
		if (target != null) return target;
		HudTextBinding binding = SiblingBinding();
		return binding != null ? binding.target : null;
	}

	private string ResolveFormat()
	{
		if (!string.IsNullOrEmpty(format)) return format;
		HudTextBinding binding = SiblingBinding();
		return binding != null ? binding.format : "{0}";
	}

	private HudTextBinding SiblingBinding()
	{
		if (_textBinding == null) _textBinding = GetComponent<HudTextBinding>();
		return _textBinding;
	}

	private void OnDisable()
	{
		// The page deactivates on shop exit / mid-travel; a running count would keep mutating
		// the text invisibly. _shown is kept so the next visible SetTarget resumes from it
		// (same contract as HudCountBinding's tween kill).
		_counting = false;
		_elapsed = 0f;
	}
}
