using System.Collections.Generic;
using DefaultNamespace.Managers;
using TMPro;
using UnityEngine;

public partial class ShopSettleMode
{
	private const string SettleRerollButtonName = "SettleRerollButton";
	private const float SettleRerollCounterGap = 0.2f;

	private PhysButton _settleRerollButton;
	private TMP_Text _settleRerollLabel;
	private PaletteTint _settleRerollLabelTint;
	private bool? _settleRerollLastDisabled;
	private Vector2 _settleRerollFaceSize = new Vector2(1.84f, 0.64f);

	public static string SettleRerollLabel(int remaining)
	{
		return "重掷 x" + Mathf.Max(0, remaining);
	}

	public static bool SettleRerollButtonShouldShow(bool panelShown, bool showCounter, bool obtained, bool endState, bool hasUnclaimedPicks)
	{
		return panelShown && showCounter && obtained && !endState && hasUnclaimedPicks;
	}

	public static Vector3 SettleRerollButtonLocalPosition(float counterUsedLeftX, float gap, Vector2 visualFaceSize, float headerY, float localZ)
	{
		return new Vector3(counterUsedLeftX - gap - visualFaceSize.x * 0.5f, headerY, localZ);
	}

	private bool EnsureSettleRerollButton()
	{
		if (_stage == null) return false;
		if (_settleRerollButton != null && _settleRerollButton.transform.parent == _stage) return true;

		if (_settleRerollButton != null) Destroy(_settleRerollButton.gameObject);
		_settleRerollButton = null;
		_settleRerollLabel = null;
		_settleRerollLabelTint = null;
		_settleRerollLastDisabled = null;

		ShopUXManager ux = ShopUXManager.Instance;
		GameObject prefab = ux != null ? ux.rerollButtonPrefab : null;
		if (prefab != null)
		{
			GameObject go = Instantiate(prefab, _stage, false);
			go.name = SettleRerollButtonName;
			go.transform.localPosition = Vector3.zero;
			go.transform.localRotation = Quaternion.identity;

			PhysButton button = go.GetComponent<PhysButton>();
			if (button == null) button = go.AddComponent<PhysButton>();
			TextMeshPro label = go.GetComponentInChildren<TextMeshPro>(true);
			Transform faceTr = go.transform.Find("Visual/Face");
			SpriteRenderer face = faceTr != null ? faceTr.GetComponent<SpriteRenderer>() : null;
			Vector2 visualFaceSize = Vector2.Scale(button.WorldFaceSize, faceTr != null ? faceTr.localScale : Vector3.one);
			if (visualFaceSize.x <= 0f) visualFaceSize = new Vector2(1.84f, 0.64f);

			// Apply palette tint before SetWorldFace captures _faceColor so disable/enable restores
			// the real face color (VISUAL-FIX(2026-09-29) ordering rule in ShopSectionPanels).
			PaletteTint faceTint = face != null ? face.GetComponent<PaletteTint>() : null;
			if (faceTint != null) faceTint.Apply();
			button.SetWorldFace(face);

			button.label = label;
			button.SetWorldAction(OnSettleReroll);
			// Empty hoverText keeps PhysButton from swapping 重掷 x N for hover copy on hover.
			button.hoverText = string.Empty;

			// VISUAL-FIX(2027-01-02): Settle reroll label rendered smaller than the shop reroll button
			//   Cause:    This prefab branch overrode the RerollButton.prefab TMP label at runtime
			//             (auto-sizing 2..5 + a narrower rect), shrinking the font from the prefab's
			//             fixed 5 to ~4.1; the shop panel reroll never overrides and renders fontSize 5
			//   Affects:  ShopSettleMode.EnsureSettleRerollButton prefab branch — label style now fully
			//             inherits RerollButton.prefab (fixed fontSize 5, rect 1.55x0.52, NoWrap and
			//             Overflow, Midline alignment); only label/PaletteTint references are cached here
			//   Regress:  EditMode ShopSettleModeTests.SettleRerollButton_PrefabLabel_InheritsShopPrefabStyle
			//             plus RC-20270102-g5-settle-reroll-label-match-shop
			//   Related:  ShopSectionPanels.CreateRerollButton (style authority), RerollButton.prefab
			_settleRerollLabelTint = label != null ? label.GetComponent<PaletteTint>() : null;
			_settleRerollLabel = label;
			_settleRerollFaceSize = visualFaceSize;
			_settleRerollButton = button;
			return true;
		}

		TMP_FontAsset font = FontOf();
		if (font == null) font = TMP_Settings.defaultFontAsset;
		if (font == null) return false;
		PhysButton fallbackButton = ShopWorldWidgets.CreateWorldButton(
			_stage, SettleRerollButtonName, font, SpriteOf(), SettleRerollLabel(1),
			// Unified world-button standard (fontSize 5 / restShadow 0.075 / denyShift 0.1628),
			// matching the Tpl_WorldButton prefab style; face size stays 2.3x0.8.
			0f, 0f, 2.3f, 0.8f, 5f, 0.075f, 0.1628f, out TextMeshPro tmp);
		fallbackButton.SetWorldAction(OnSettleReroll);
		fallbackButton.hoverText = string.Empty;
		fallbackButton.transform.localRotation = Quaternion.identity;
		if (tmp != null) tmp.textWrappingMode = TextWrappingModes.NoWrap;
		_settleRerollButton = fallbackButton;
		_settleRerollLabel = tmp;
		_settleRerollLabelTint = tmp != null ? tmp.GetComponent<PaletteTint>() : null;
		_settleRerollFaceSize = new Vector2(2.3f, 0.8f);
		_settleRerollLastDisabled = null;
		return _settleRerollButton != null;
	}

	private void RefreshSettleRerollButton(bool panelShown, bool showCounter)
	{
		if (_stage == null) return;

		bool obtained = MetaFixedUnlockCatalog.IsActive(
			MetaFixedUnlockCatalog.SettleRerollId, MetaProgressStore.Current.fixedUnlocks);
		bool hasUnclaimed = _session != null && !_session.AllClaimed;
		bool visible = SettleRerollButtonShouldShow(panelShown, showCounter, obtained, _endState, hasUnclaimed)
			&& !_exitScheduled;
		if (!visible)
		{
			if (_settleRerollButton != null) _settleRerollButton.gameObject.SetActive(false);
			return;
		}

		if (!EnsureSettleRerollButton()) return;
		_settleRerollButton.gameObject.SetActive(true);
		_settleRerollButton.transform.localRotation = Quaternion.identity;

		int remaining = (_session != null && !_session.SettleRerollUsed) ? 1 : 0;
		if (_settleRerollLabel != null && _settleRerollLabel.text != SettleRerollLabel(remaining))
			_settleRerollLabel.text = SettleRerollLabel(remaining);

		bool canUse = remaining > 0 && !_revealDimVisible && !_exitScheduled;
		if (_settleRerollLastDisabled != !canUse)
		{
			_settleRerollButton.SetDisabled(!canUse);
			if (_settleRerollLabelTint != null)
			{
				_settleRerollLabelTint.slot = !canUse ? PaletteTint.Slot.CardTextSoft : PaletteTint.Slot.OwnerText;
				_settleRerollLabelTint.Apply();
			}
			else if (_settleRerollLabel != null)
			{
				_settleRerollLabel.color = !canUse ? GameColorPalette.CardTextSoftColor : GameColorPalette.OwnerTextColor;
			}
			_settleRerollLastDisabled = !canUse;
		}

		float headerHeight = PanelHeaderHeight();
		float headerY = -layout.lvRowHeight - layout.panelTopGap - headerHeight * 0.5f;
		float counterLeftX;
		if (_headerCounterUsed != null)
		{
			// Measure the rendered text, never GetPreferredValues(string) which mutates TMP text arrays.
			_headerCounterUsed.ForceMeshUpdate();
			float cw = _headerCounterUsed.renderedWidth;
			counterLeftX = _headerCounterUsed.transform.localPosition.x - Mathf.Max(cw, 0.5f);
		}
		else
		{
			counterLeftX = ColumnHalfWidth() - PanelHeaderRightMargin() - 2.0f;
		}
		_settleRerollButton.transform.localPosition = SettleRerollButtonLocalPosition(
			counterLeftX, SettleRerollCounterGap, _settleRerollFaceSize, headerY, HeaderZ - 0.05f);
	}

	private void OnSettleReroll()
	{
		if (!Active || GamePause.GameplayBlocked) return;
		// _panelShown is set once at Activate and stays true on non-pick routes; a live counter or
		// built pack buttons confirms the pick-selection screen is what is currently rendered.
		bool onPickScreen = _packButtons.Count > 0
			|| (_headerCounterUsed != null && _headerCounterUsed.gameObject.activeSelf);
		if (_exitScheduled || _revealDimVisible || !_panelShown || !onPickScreen) return;
		if (_session == null || _session.AllClaimed) return;

		bool ok = MetaSettleService.TryRerollCurrentRow(
			_session, MetaProgressStore.Current, MetaPoolProvider.Build(_pool), _cfg, Rng.Channel(RngChannel.Meta));
		if (!ok) return;

		// Redraw only the current row's packs: routing, entry animation and forward chrome stay untouched.
		ClearPacks();
		List<MetaOffer> row = _session.Picks[_session.CurrentPick].Row;
		ApplyPackRowLayout(row != null ? row.Count : 0);
		BuildPacks(row);
		RefreshSettleRerollButton(true, true);
	}
}
