using System;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// S2 advance control (plan D1): the explicit [继续] / [查看结算] button at the bottom-left of the
/// Result hero band, under the outcome glyph (2026-12-29 revision). Runtime-built inside HeroBand
/// (no prefab/scene wiring) and reusing the tab pill's physics, so the page keeps ONE button language
/// and the button rides PageBody's entrance fade/scale. It arms after a short delay so the click that
/// ended the combat cannot dismiss the page by itself.
/// </summary>
public class ResultAdvanceButton : MonoBehaviour
{
	private ResultPillButton _pill;
	private Action _onPress;
	private float _armAt;

	public bool IsArmed => Time.unscaledTime >= _armAt;

	public static ResultAdvanceButton Build(RectTransform heroBandRect, ResultStatsPanelLayoutV2 layout, bool terminal, Action onPress)
	{
		if (heroBandRect == null) return null;
		var go = new GameObject("ResultAdvanceButton", typeof(RectTransform));
		go.transform.SetParent(heroBandRect, false);
		var component = go.AddComponent<ResultAdvanceButton>();
		component.Init(heroBandRect, layout ?? new ResultStatsPanelLayoutV2(), terminal, onPress);
		return component;
	}

	private void Init(RectTransform heroBandRect, ResultStatsPanelLayoutV2 layout, bool terminal, Action onPress)
	{
		_onPress = onPress;
		float pageH = layout.referenceResolution.y;
		var size = new Vector2(layout.advanceButtonHeroWidthFraction * pageH, layout.advanceButtonHeightFraction * pageH);
		_pill = ResultPillButton.Create(heroBandRect, terminal ? "查看结算" : "继续", size, null, Press);

		var rect = (RectTransform)_pill.root.transform;
		rect.anchorMin = Vector2.zero;
		rect.anchorMax = Vector2.zero;
		rect.pivot = Vector2.zero;
		rect.anchoredPosition = new Vector2(layout.advanceButtonHeroLeftMargin, layout.advanceButtonHeroBottomMargin);

		_armAt = Time.unscaledTime + layout.advanceButtonArmDelay;
		_pill.SetDisabled(true);
	}

	private void Update()
	{
		if (_pill == null || _pill.button == null) return;
		bool armed = IsArmed && !GamePause.GameplayBlocked;
		// SetDisabled is a same-state no-op on the pill, so per-frame calls stay cheap and the
		// unified disabled visuals apply (arm delay + pause block soften the label too).
		_pill.SetDisabled(!armed);
	}

	/// <summary>The button's click entry point; ignored until armed.</summary>
	public void Press()
	{
		if (!IsArmed || GamePause.GameplayBlocked) return;
		if (_onPress != null) _onPress();
	}

	public void Clear()
	{
		if (_pill != null && _pill.root != null) DestroyNow(_pill.root);
		_pill = null;
		DestroyNow(gameObject);
	}

	// EditMode tests build this page directly, where Object.Destroy logs an error; mirror
	// ResultStatsPanel.Clear's policy.
	private static void DestroyNow(UnityEngine.Object target)
	{
		if (target == null) return;
		if (Application.isPlaying) UnityEngine.Object.Destroy(target);
		else UnityEngine.Object.DestroyImmediate(target);
	}
}
