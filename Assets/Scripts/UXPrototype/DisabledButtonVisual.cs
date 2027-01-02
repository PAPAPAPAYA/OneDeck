using System.Collections.Generic;
using TMPro;
using UnityEngine;

// VISUAL-FIX(2027-01-02): disabled buttons kept a bright label 鈥?the face dimmed but the text
//   still read as available, and callers hand-rolled label dimming (shop/settle reroll) or
//   bypassed SetDisabled entirely (pause exit confirm, result advance), leaving two visual
//   truths for the same state.
//   Cause:    PhysButton.ApplyDisabledVisual only tinted the face; label color handling was
//             left to each caller, and the pill wrote CardTextSoft raw without a baseline.
//   Affects:  every truly-disabled button (PhysButton + ResultPillButton): the label reads
//             CardTextSoft while disabled and returns to its exact pre-disable baseline on
//             re-enable; call sites only call SetDisabled. SetInputSuppressed and mask
//             dimming stay outside this rule on purpose.
//   Regress:  EditMode ButtonDisabledVisualTests
//   Related:  RC-20270102-disabled-button-soft-label, PhysButton.ApplyDisabledVisual,
//             ResultPillButton.SetDisabled
/// <summary>
/// Shared disabled-label visual for PhysButton and ResultPillButton: while a button is truly
/// disabled its label reads CardTextSoft; re-enabling restores the exact baseline captured
/// before the first disable 鈥?the original PaletteTint slot + Apply (so palette hot-changes
/// keep working) or the raw color for runtime-built labels without a tint. Callers only call
/// SetDisabled; they never hand-write label dimming.
/// </summary>
public static class DisabledButtonVisual
{
	private sealed class Baseline
	{
		public PaletteTint Tint;
		public PaletteTint.Slot OriginalSlot;
		public bool HadTint;
		public Color OriginalColor;
		public bool Disabled;
	}

	// Keyed by label instance; an entry exists only while that label is disabled, so every
	// disable cycle re-captures the live baseline instead of a stale one.
	private static readonly Dictionary<TMP_Text, Baseline> Baselines = new Dictionary<TMP_Text, Baseline>();

	public static void ApplyDisabled(TMP_Text label)
	{
		if (label == null) return;
		if (Baselines.TryGetValue(label, out Baseline baseline))
		{
			if (baseline.Disabled) return;
		}
		else
		{
			baseline = new Baseline();
			Baselines[label] = baseline;
		}
		baseline.Disabled = true;
		baseline.Tint = label.GetComponent<PaletteTint>();
		baseline.HadTint = baseline.Tint != null;
		if (baseline.HadTint)
		{
			baseline.OriginalSlot = baseline.Tint.slot;
			baseline.Tint.slot = PaletteTint.Slot.CardTextSoft;
			baseline.Tint.Apply();
		}
		else
		{
			baseline.OriginalColor = label.color;
			label.color = GameColorPalette.CardTextSoftColor;
		}
	}

	public static void RestoreEnabled(TMP_Text label)
	{
		if (label == null) return;
		if (!Baselines.TryGetValue(label, out Baseline baseline) || !baseline.Disabled) return;
		Baselines.Remove(label);
		if (baseline.HadTint)
		{
			baseline.Tint.slot = baseline.OriginalSlot;
			baseline.Tint.Apply();
		}
		else
		{
			label.color = baseline.OriginalColor;
		}
	}
}
