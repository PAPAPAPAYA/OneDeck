using System.Collections.Generic;
using TMPro;
using UnityEngine;

/// <summary>
/// Reveal-window dim & forward chrome (plan-settle-reveal-confirm-2026-12-27): while the dim is active
/// the whole shop (top chrome, panels, deck, shelf leftovers) sits under the dim, with only the
/// spread cards/tiles, the ❚❚ options button and the bottom confirm button left bright.
/// Forward during the reveal window goes exclusively through that confirm button
/// (下一卡包 / 开始新局); the borrowed top-left button keeps its rest label and ignores input until
/// the dim finishes fading out. The NoPack end state has no dim and keeps top-left forward unchanged.
/// </summary>
public partial class ShopSettleMode
{
	// Above default-sortOrder shop sprites/TMP (chrome at z -98, panels, deck) and below spread
	// (ShopUXManager.enlargedSortingOrder). Camera-distance z alone cannot dim z -98 chrome.
	private const int RevealDimSortingOrder = 20;
	private const string RevealConfirmButtonName = "RevealConfirmButton";

	private PhysButton _confirmButton;
	private bool _confirmActive;
	private Vector3 _revealCenter;
	private float _revealOrthoSize = 6.06f;
	private float _revealSpreadScale;

	private readonly List<Renderer> _optionsSortRenderers = new List<Renderer>();
	private readonly List<int> _optionsSortSavedOrders = new List<int>();

	private static int BrightRevealSortingOrder
	{
		get
		{
			var ux = ShopUXManager.Instance;
			return ux != null ? Mathf.Max(RevealDimSortingOrder + 1, ux.enlargedSortingOrder)
				: RevealDimSortingOrder + 20;
		}
	}

	private string ResolveForwardText()
	{
		return _endState ? StartNewRunText : ForwardLabel(HasNextPickToWalk(), !IsExhausted());
	}

	public static float ConfirmSlotWorldY(float spreadCenterY, float spreadScale, float confirmHeight,
		float gapBelowSpread, float viewportBottomY, float bottomMargin)
	{
		float halfSpreadH = Mathf.Max(0f, spreadScale) * CardFaceHeightFactor * 0.5f;
		float belowSpreadY = spreadCenterY - halfSpreadH - Mathf.Max(0f, gapBelowSpread) - confirmHeight * 0.5f;
		float minInsideViewportY = viewportBottomY + Mathf.Max(0f, bottomMargin) + confirmHeight * 0.5f;
		return Mathf.Max(belowSpreadY, minInsideViewportY);
	}

	private void BeginDimChrome(Vector3 center, float orthographicSize)
	{
		_revealCenter = center;
		_revealOrthoSize = Mathf.Max(0.1f, orthographicSize);
		_confirmActive = true;
		BoostOptionsButtonSorting();
		SetForward(false);
	}

	private void EndDimChrome()
	{
		_confirmActive = false;
		HideRevealConfirmButton();
		RestoreOptionsButtonSorting();
		ApplyNonDimLeaveButton();
		// VISUAL-FIX(2026-12-30): the dim-close RenderPick ran while the fade still held
		// _revealDimVisible true, so its RefreshSettleRerollButton left the G5 settle reroll
		// button disabled; re-sync it once the dim reports closed.
		RefreshSettleRerollButton(_panelShown, _headerCounterUsed != null && _headerCounterUsed.gameObject.activeSelf);
	}

	// Fly-away hides confirm while the dim is still fading out; _revealDimVisible stays true.
	private void HideRevealConfirmButton()
	{
		_confirmActive = false;
		if (_confirmButton != null)
			_confirmButton.gameObject.SetActive(false);
	}

	private void ApplyRevealConfirmState(bool ready)
	{
		if (!EnsureRevealConfirmButton()) return;
		PositionRevealConfirmButton();
		_confirmButton.gameObject.SetActive(true);
		_confirmButton.hoverText = string.Empty;
		if (_confirmButton.label != null)
			_confirmButton.label.text = ResolveForwardText();
		_confirmButton.SetDisabled(!ready);
	}

	private bool EnsureRevealConfirmButton()
	{
		if (_stage == null) return false;
		if (_confirmButton != null) return true;

		TMP_FontAsset labelFont;
		FontStyles labelStyle;
		ResolveLabelFont(FontOf(), out labelFont, out labelStyle);
		if (labelFont == null) labelFont = BoldFontOf();
		if (labelFont == null) return false;
		PhysButton button = ShopWorldWidgets.CreateWorldButton(
			_stage, RevealConfirmButtonName, labelFont, ResolveConfirmSprite(), ResolveForwardText(),
			0f, 0f, layout.confirmWidth, layout.confirmHeight, layout.confirmFontSize,
			layout.confirmRestShadow, layout.confirmDenyShift, out TextMeshPro labelTmp);
		button.label = labelTmp;
		if (labelTmp != null) labelTmp.fontStyle = labelStyle;
		button.SetWorldAction(OnForward);
		button.hoverText = string.Empty;
		// Uniform step keeps shadow < face < label deltas while putting all three above the dim.
		ShopWorldWidgets.AddSortingOrder(button.gameObject, BrightRevealSortingOrder);
		_confirmButton = button;
		return true;
	}

	private static Sprite _fallbackConfirmSprite;

	private static Sprite ResolveConfirmSprite()
	{
		if (SpriteOf() != null) return SpriteOf();
		if (_fallbackConfirmSprite == null)
			_fallbackConfirmSprite = Sprite.Create(Texture2D.whiteTexture, new Rect(0f, 0f, 4f, 4f),
				new Vector2(0.5f, 0.5f), 4f, 0, SpriteMeshType.FullRect, new Vector4(1f, 1f, 1f, 1f));
		return _fallbackConfirmSprite;
	}

	private void PositionRevealConfirmButton()
	{
		if (_confirmButton == null || _stage == null) return;
		var ux = ShopUXManager.Instance;
		float fallbackScale = ux != null && ux.physCardEnlargeSize > 0f ? ux.physCardEnlargeSize : _sz.x;
		float spreadScale = _revealSpreadScale > 0f ? _revealSpreadScale : fallbackScale;
		float viewportBottomY = _revealCenter.y - _revealOrthoSize;
		float worldY = ConfirmSlotWorldY(_revealCenter.y, spreadScale, layout.confirmHeight,
			layout.confirmGapBelowSpread, viewportBottomY, layout.confirmBottomMargin);
		_confirmButton.transform.localPosition = new Vector3(
			_revealCenter.x - _stage.position.x,
			worldY - _stage.position.y,
			DimZ - 0.05f);
	}

	private void BoostOptionsButtonSorting()
	{
		ApplyOptionsSortingBoost(ShopChrome.FindOptionsButton());
	}

	public void ApplyOptionsSortingBoost(Transform root)
	{
		RestoreOptionsButtonSorting();
		if (root == null) return;
		// Strictly above spread/enlarge order too so flying cards never cover ❚❚ mid-flight.
		int step = BrightRevealSortingOrder + 10;
		foreach (Renderer r in root.GetComponentsInChildren<Renderer>(true))
		{
			if (r == null) continue;
			_optionsSortRenderers.Add(r);
			_optionsSortSavedOrders.Add(r.sortingOrder);
			r.sortingOrder += step;
		}
	}

	public void RestoreOptionsButtonSorting()
	{
		for (int i = 0; i < _optionsSortRenderers.Count; i++)
		{
			Renderer r = _optionsSortRenderers[i];
			if (r != null) r.sortingOrder = _optionsSortSavedOrders[i];
		}
		_optionsSortRenderers.Clear();
		_optionsSortSavedOrders.Clear();
	}
}
