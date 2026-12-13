using TMPro;
using UnityEngine;

/// <summary>
/// Animated money chip text binding: the purse rolls with the SAME tick math as the
/// combat HP numeric — HPNumericCounter.StepSizeFor/StepDelay (fast bulk inside
/// targetCountMs, then the <=easeOutPoints-point decelerating tail), driven by an
/// Update accumulator exactly like HPNumericDisplay's SetCounterTarget/TickCounter/
/// StepCounter trio. ShopHudBinder pushes the purse on the usual shop refresh ticks.
/// First push snaps; a mid-count push only updates the target (HP retarget semantics);
/// OnDisable stops stepping and keeps _shown, so a page re-show rolls from the last
/// shown value (user rulings 2026-12-13: follow the HP pill on re-entry, HPNumericCounter
/// feel). Combat-only feedback (shake / land pop / zero-out / odometer strips) is not
/// ported — the money chip rolls plain text only.
/// </summary>
public class HudMoneyBinding : MonoBehaviour
{
	[Header("Counting (HPNumericCounter demo constants)")]
	public int stepMs = HPNumericCounter.DefaultStepMs;
	public int targetCountMs = HPNumericCounter.DefaultTargetCountMs;
	public int easeOutPoints = HPNumericCounter.DefaultEaseOutPoints;
	public int easeOutExtraMs = HPNumericCounter.DefaultEaseOutExtraMs;
	public bool easeOutFinish = true;

	[TextArea] public string format = "${0}";
	public TMP_Text target;

	private bool _hasInitialized;
	private bool _counting;
	private int _target;
	private int _shown;
	private float _elapsed;

	/// <summary>Pushes a new purse value; first push snaps, later changes roll toward it (HPNumericDisplay.SetCounterTarget semantics).</summary>
	public void SetTarget(int value)
	{
		if (target == null) return;
		if (!_hasInitialized)
		{
			_hasInitialized = true;
			SetInstant(value);
			return;
		}
		bool settled = !_counting && _shown == value;
		_target = value;
		if (settled) return;
		// First step runs synchronously so the number starts moving in the same frame
		// as the purse change, not one tick behind it (HPNumericDisplay demo fix). The
		// !_counting restart also resumes an OnDisable-interrupted count (see OnDisable).
		if (!_counting)
		{
			_counting = true;
			_elapsed = 0f;
			Step();
		}
	}

	private void Update()
	{
		Tick(Time.deltaTime * CombatAnimationSpeed.SpeedScale);
	}

	/// <summary>Test seam for EditMode determinism: advances the accumulator exactly like Update does.</summary>
	public void Tick(float deltaTime)
	{
		if (!_counting) return;
		_elapsed += deltaTime;
		int guard = 0;
		while (_counting && guard < 20)
		{
			int remaining = Mathf.Abs(_target - _shown);
			float delaySec = HPNumericCounter.StepDelay(remaining, easeOutFinish, stepMs, easeOutPoints, easeOutExtraMs) / 1000f;
			if (_elapsed < delaySec) break;
			_elapsed -= delaySec;
			Step();
			guard++;
		}
	}

	private void Step()
	{
		if (_shown == _target)
		{
			_counting = false;
			_elapsed = 0f;
			return;
		}
		int direction = _shown < _target ? 1 : -1;
		int remaining = Mathf.Abs(_target - _shown);
		int step = Mathf.Min(remaining, HPNumericCounter.StepSizeFor(remaining, stepMs, targetCountMs, easeOutPoints));
		_shown += direction * step;
		Write();
		if (_shown == _target)
		{
			_counting = false;
			_elapsed = 0f;
		}
	}

	private void SetInstant(int value)
	{
		_shown = value;
		_target = value;
		_counting = false;
		_elapsed = 0f;
		Write();
	}

	private void Write()
	{
		if (target != null) target.text = string.Format(format, _shown);
	}

	private void OnDisable()
	{
		// HPNumericDisplay.CleanupVisuals semantics: stop stepping, keep _shown — the
		// next visible SetTarget resumes toward its target from the last shown value.
		_counting = false;
		_elapsed = 0f;
	}
}
