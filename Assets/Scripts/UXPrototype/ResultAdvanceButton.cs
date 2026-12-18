using System;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// S2 advance control (plan D1): the explicit [继续] / [查看结算] button at the bottom of the Result
/// page. Runtime-built on the page's own canvas (no prefab/scene wiring) and reusing the tab pill's
/// physics, so the page keeps ONE button language. It arms after a short delay so the click that
/// ended the combat cannot dismiss the page by itself.
/// </summary>
public class ResultAdvanceButton : MonoBehaviour
{
	private ResultPillButton _pill;
	private Action _onPress;
	private float _armAt;

	public bool IsArmed => Time.unscaledTime >= _armAt;

	public static ResultAdvanceButton Build(RectTransform pageRoot, ResultStatsPanelLayoutV2 layout, bool terminal, Action onPress)
	{
		if (pageRoot == null) return null;
		var go = new GameObject("ResultAdvanceButton");
		var component = go.AddComponent<ResultAdvanceButton>();
		component.Init(pageRoot, layout ?? new ResultStatsPanelLayoutV2(), terminal, onPress);
		return component;
	}

	private void Init(RectTransform pageRoot, ResultStatsPanelLayoutV2 layout, bool terminal, Action onPress)
	{
		_onPress = onPress;
		float pageH = layout.referenceResolution.y;
		var size = new Vector2(layout.advanceButtonWidthFraction * pageH, layout.advanceButtonHeightFraction * pageH);
		_pill = ResultPillButton.Create(pageRoot, terminal ? "查看结算" : "继续", size, null, Press);

		var rect = (RectTransform)_pill.root.transform;
		rect.anchorMin = new Vector2(0.5f, 0f);
		rect.anchorMax = new Vector2(0.5f, 0f);
		rect.pivot = new Vector2(0.5f, 0f);
		rect.anchoredPosition = new Vector2(0f, layout.advanceButtonBottomFraction * pageH);

		_armAt = Time.unscaledTime + layout.advanceButtonArmDelay;
		_pill.button.interactable = false;
	}

	private void Update()
	{
		if (_pill == null || _pill.button == null) return;
		bool armed = IsArmed && !GamePause.GameplayBlocked;
		if (_pill.button.interactable != armed) _pill.button.interactable = armed;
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
