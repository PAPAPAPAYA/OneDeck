using System;
using System.Collections.Generic;
using DG.Tweening;
using TMPro;
using UnityEngine;

// Self-pick slot 0 presentation (stars + 自选 button), purchase-lock refresh and the
// landing flight handoff for G5/G7/G9 session-0 picks.
public partial class ShopUXManager
{
	private const float SelfPickFlightDuration = 0.32f;
	private const float SelfPickStarFontSize = 6.5f;
	private const float SelfPickStarWidth = 3f;
	private const float SelfPickStarHeight = 1.2f;
	private const float SelfPickFacePadWorldX = 0.25f;
	private const float SelfPickFaceMinWorldWidth = 2f;

	private TextMeshPro _selfPickDeckStar;
	private TextMeshPro _selfPickUpgradeStar;
	private GameObject _selfPickDeckButtonRoot;
	private GameObject _selfPickUpgradeButtonRoot;
	private PhysButton _selfPickDeckButton;
	private PhysButton _selfPickUpgradeButton;
	private GameObject _selfPickFlyingCard;
	private Tween _selfPickFlightMove;
	private Tween _selfPickFlightScale;

	/// <summary>
	/// Shows/hides the session-0 pick slot decorations and syncs the buy/reroll lock visuals.
	/// Safe to call from any layout/state-change hook.
	/// </summary>
	public void RefreshSelfPickSlotUI()
	{
		ShopManager shop = ShopManager.me;
		int sessionNum = shop != null ? shop.GetSessionNum() : 0;
		ShopSelfPickService.EnsureSynced(sessionNum);
		bool shopPhase = _phaseManager != null && _phaseManager.currentGamePhaseRef != null
			&& _phaseManager.currentGamePhaseRef.Value() == EnumStorage.GamePhase.Shop;
		bool visible = shopPhase && !ShopSettleMode.Active && !GamePause.GameplayBlocked;
		EnsureSelfPickSlotVisual(ShopSelfPickTrack.Deck, visible && ShopSelfPickService.IsSlotPending(ShopSelfPickTrack.Deck));
		EnsureSelfPickSlotVisual(ShopSelfPickTrack.Upgrade, visible && ShopSelfPickService.IsSlotPending(ShopSelfPickTrack.Upgrade));
		RefreshSelfPickPurchaseLockVisuals();
	}

	/// <summary>Re-syncs shelf buy buttons and the reroll button against the self-pick lock.</summary>
	public void RefreshSelfPickPurchaseLockVisuals()
	{
		for (int i = 0; i < _spawnedShopCards.Count; i++)
		{
			GameObject card = _spawnedShopCards[i];
			if (card == null) continue;
			ShopCardView view = card.GetComponent<ShopCardView>();
			if (view != null) view.RefreshPriceDisplayNow();
		}
		if (ShopSectionPanels.Instance != null) ShopSectionPanels.Instance.RefreshSelfPickRerollLock();
	}

	/// <summary>World-space slot-0 position for the given pick track.</summary>
	public Vector3 GetSelfPickSlotWorldPosition(ShopSelfPickTrack track)
	{
		return track == ShopSelfPickTrack.Deck ? GetPlayerDeckSlotPosition(0) : GetUtilityPanelSlotPosition(0);
	}

	/// <summary>Normal rest scale of a physical card once it lives in the given track's panel.</summary>
	public Vector3 GetSelfPickNormalCardScale(ShopSelfPickTrack track)
	{
		return physCardSize * (track == ShopSelfPickTrack.Deck ? 1f : utilityPanelCardScale);
	}

	/// <summary>Layer used by live shop physical cards (for moving the detached compendium visual in).</summary>
	public int ResolveShopCardLayer()
	{
		if (_spawnedPlayerCards != null)
		{
			for (int i = 0; i < _spawnedPlayerCards.Count; i++)
			{
				if (_spawnedPlayerCards[i] != null) return _spawnedPlayerCards[i].layer;
			}
		}
		if (_spawnedShopCards != null)
		{
			for (int i = 0; i < _spawnedShopCards.Count; i++)
			{
				if (_spawnedShopCards[i] != null) return _spawnedShopCards[i].layer;
			}
		}
		return gameObject.layer;
	}

	private void EnsureSelfPickSlotVisual(ShopSelfPickTrack track, bool visible)
	{
		bool isDeck = track == ShopSelfPickTrack.Deck;
		TextMeshPro star = isDeck ? _selfPickDeckStar : _selfPickUpgradeStar;
		GameObject buttonRoot = isDeck ? _selfPickDeckButtonRoot : _selfPickUpgradeButtonRoot;
		if (!visible)
		{
			if (star != null && star.gameObject.activeSelf) star.gameObject.SetActive(false);
			if (buttonRoot != null && buttonRoot.activeSelf) buttonRoot.SetActive(false);
			return;
		}

		Transform parent = spawnParent != null ? spawnParent : transform;
		Vector3 slotPos = GetSelfPickSlotWorldPosition(track);
		if (star == null)
		{
			star = ShopWorldWidgets.CreateWorldLabel(parent,
				isDeck ? "SelfPickDeckStars" : "SelfPickUpgradeStars", chromeFont,
				ShopSelfPickService.StarTextFor(track), SelfPickStarFontSize, GameColorPalette.ChipTextColor,
				TextAlignmentOptions.Center, new Vector2(SelfPickStarWidth, SelfPickStarHeight),
				new Vector2(0.5f, 0.5f), Vector3.zero);
			if (isDeck) _selfPickDeckStar = star; else _selfPickUpgradeStar = star;
		}
		star.text = ShopSelfPickService.StarTextFor(track);
		star.transform.position = slotPos + new Vector3(0f, 0f, -0.05f);
		if (!star.gameObject.activeSelf) star.gameObject.SetActive(true);

		if (buttonRoot == null)
		{
			buttonRoot = BuildSelfPickButton(track, parent);
			if (isDeck) _selfPickDeckButtonRoot = buttonRoot; else _selfPickUpgradeButtonRoot = buttonRoot;
		}
		if (buttonRoot == null) return;
		buttonRoot.transform.position = slotPos;
		if (!buttonRoot.activeSelf) buttonRoot.SetActive(true);
	}

	private GameObject BuildSelfPickButton(ShopSelfPickTrack track, Transform parent)
	{
		if (priceButtonPrefab == null) return null;
		bool isDeck = track == ShopSelfPickTrack.Deck;
		GameObject root = new GameObject(isDeck ? "SelfPickDeckButton" : "SelfPickUpgradeButton");
		root.transform.SetParent(parent, false);
		root.transform.localRotation = Quaternion.identity;
		root.transform.localScale = physCardSize;

		GameObject buttonGo = Instantiate(priceButtonPrefab, root.transform, false);
		buttonGo.transform.localRotation = Quaternion.identity;
		buttonGo.transform.localScale = Vector3.one;
		buttonGo.transform.localPosition = new Vector3(priceButtonPosition.x, priceButtonPosition.y, -0.02f);

		// Same prefab wiring as ShopCardView.EnsurePriceButton (palette-tint face capture first so
		// the disabled restore path has a live color).
		PhysButton button = buttonGo.GetComponent<PhysButton>();
		if (button == null || button.label == null)
		{
			Destroy(root);
			return null;
		}
		Transform faceTr = buttonGo.transform.Find("Visual/Face");
		SpriteRenderer faceSr = faceTr != null ? faceTr.GetComponent<SpriteRenderer>() : null;
		PaletteTint faceTint = faceSr != null ? faceSr.GetComponent<PaletteTint>() : null;
		if (faceTint != null) faceTint.Apply();
		button.SetWorldFace(faceSr);
		// VISUAL-FIX(2027-01-01): self-pick face overflowed its white back plate.
		//   Cause:    ConfigureWorldFaceSize is a play-mode no-op at authoredFaceSize == 1 and assumes unit
		//             local scales, so the authored 1.5x0.8 face (~0.96 world units) never covered the fixed label.
		//   Affects:  ShopUXManager.SelfPick.BuildSelfPickButton (deck + upgrade tracks share this builder).
		//   Regress:  RC-20270101-self-pick-face-fit
		//   Related:  docs/VisualBugPrevention_Guide.md; PhysButton.ConfigureWorldFaceSize untouched (shared price buttons).
		button.label.text = "自选被动";
		button.label.ForceMeshUpdate(false, false);
		// Fixed label + fixed-length plate: measure the settled label once, then widen face/shadow/collider.
		// Empty hoverText keeps PhysButton.UpdateLabelSwap from swapping text on hover/press.
		button.hoverText = string.Empty;
		Transform shadowTr = buttonGo.transform.Find("Shadow");
		SpriteRenderer shadowSr = shadowTr != null ? shadowTr.GetComponent<SpriteRenderer>() : null;
		BoxCollider2D buttonCollider = buttonGo.GetComponent<BoxCollider2D>();
		if (faceSr != null && shadowSr != null && buttonCollider != null)
		{
			FitSelfPickFace(button, buttonGo, faceSr, shadowTr, shadowSr, buttonCollider);
		}
		ShopSelfPickTrack capturedTrack = track;
		button.SetWorldAction(() => OpenSelfPickCompendium(capturedTrack));
		if (isDeck) _selfPickDeckButton = button; else _selfPickUpgradeButton = button;
		return root;
	}

	/// <summary>Sizing outcome for the self-pick back plate; local sizes are per each transform's own space.</summary>
	public struct SelfPickFaceSizing
	{
		public Vector2 FaceLocalSize;
		public Vector2 ShadowLocalSize;
		public Vector2 ColliderLocalSize;
		public float WorldFaceWidth;
		public float WorldFaceHeight;
	}

	/// <summary>
	/// Pure sizing math for the self-pick back plate: measured world quantities in, SpriteRenderer/BoxCollider2D
	/// local sizes out. Static so EditMode tests can verify the fit without a prefab instance.
	/// </summary>
	public static SelfPickFaceSizing ComputeSelfPickFaceSizing(float textWorldWidth, float faceWorldHeight,
		float faceLossyScale, float shadowLossyScale, float rootLossyScale,
		float shadowOffsetWorldX, float shadowOffsetWorldY, float faceExcursionWorld)
	{
		float worldWidth = Mathf.Max(textWorldWidth + SelfPickFacePadWorldX * 2f, SelfPickFaceMinWorldWidth);
		// Shadow is a grounded sibling of Visual: it never shifts on hover/press/deny while the face moves by
		// at most its excursion, so padding a symmetric box by max(shadow offset, excursion) covers both rects.
		float envelope = Mathf.Max(shadowOffsetWorldX, shadowOffsetWorldY, faceExcursionWorld);
		SelfPickFaceSizing sizing;
		sizing.WorldFaceWidth = worldWidth;
		sizing.WorldFaceHeight = faceWorldHeight;
		sizing.FaceLocalSize = new Vector2(worldWidth / faceLossyScale, faceWorldHeight / faceLossyScale);
		sizing.ShadowLocalSize = new Vector2(worldWidth / shadowLossyScale, faceWorldHeight / shadowLossyScale);
		sizing.ColliderLocalSize = new Vector2(
			(worldWidth * 0.5f + envelope) * 2f / rootLossyScale,
			(faceWorldHeight * 0.5f + envelope) * 2f / rootLossyScale);
		return sizing;
	}

	private static void FitSelfPickFace(PhysButton button, GameObject buttonGo, SpriteRenderer faceSr,
		Transform shadowTr, SpriteRenderer shadowSr, BoxCollider2D buttonCollider)
	{
		float faceLossyScale = faceSr.transform.lossyScale.x;
		float shadowLossyScale = shadowTr.lossyScale.x;
		float rootLossyScale = button.transform.lossyScale.x;
		float textWorldWidth = button.label.textBounds.size.x * button.label.transform.lossyScale.x;
		float faceWorldHeight = faceSr.size.y * faceLossyScale;
		float excursion = Mathf.Max(button.restShadow, button.denyShift, button.hoverLift);
		SelfPickFaceSizing sizing = ComputeSelfPickFaceSizing(textWorldWidth, faceWorldHeight,
			faceLossyScale, shadowLossyScale, rootLossyScale,
			Mathf.Abs(shadowTr.localPosition.x) * rootLossyScale,
			Mathf.Abs(shadowTr.localPosition.y) * rootLossyScale,
			excursion);
		faceSr.size = sizing.FaceLocalSize;
		shadowSr.size = sizing.ShadowLocalSize;
		// Center the widened plate on the text center so side padding stays even; face and shadow shift by
		// the same delta, preserving the shadow's authored relative ground offset.
		Vector3 faceCenterGo = buttonGo.transform.InverseTransformPoint(faceSr.transform.position);
		Vector3 textCenterGo = buttonGo.transform.InverseTransformPoint(
			button.label.transform.TransformPoint(button.label.textBounds.center));
		Vector2 centerShift = new Vector2(textCenterGo.x - faceCenterGo.x, textCenterGo.y - faceCenterGo.y);
		faceSr.transform.localPosition += (Vector3)centerShift;
		shadowTr.localPosition += (Vector3)centerShift;
		// Symmetric fixed box pinned to the plate center; it never follows the hover/press visual shift.
		buttonCollider.size = sizing.ColliderLocalSize;
		buttonCollider.offset = new Vector2(textCenterGo.x, textCenterGo.y);
	}

	private void OpenSelfPickCompendium(ShopSelfPickTrack track)
	{
		if (ShopInputGate.Blocked || GamePause.GameplayBlocked) return;
		if (!ShopSelfPickService.IsSlotPending(track)) return;
		if (PauseMenu.Instance != null) PauseMenu.Instance.OpenSelfPickCompendium(track);
	}

	/// <summary>
	/// Brings a detached compendium card visual into the shop world and flies it to the target
	/// slot-0 pose; on completion the real deck card materializes at the same pose and the
	/// temporary flying visual is destroyed.
	/// </summary>
	public void LaunchSelfPickCardFlight(GameObject flyingCard, Vector3 startWorldPosition,
		Vector3 startWorldScale, int startSortingOrder, ShopSelfPickTrack track, string cardTypeID, Action onLanded = null)
	{
		if (flyingCard == null)
		{
			CompleteSelfPickFlight(null, track, cardTypeID, onLanded);
			return;
		}
		Transform flightRoot = spawnParent != null ? spawnParent : transform;
		flyingCard.transform.SetParent(flightRoot, false);
		flyingCard.transform.position = startWorldPosition;
		flyingCard.transform.rotation = Quaternion.identity;
		flyingCard.transform.localScale = startWorldScale;
		SetLayerRecursively(flyingCard, ResolveShopCardLayer());
		if (startSortingOrder != 0) ShopWorldWidgets.AddSortingOrder(flyingCard, startSortingOrder);
		_selfPickFlyingCard = flyingCard;
		Vector3 targetPos = GetSelfPickSlotWorldPosition(track);
		Vector3 targetScale = GetSelfPickNormalCardScale(track);
		_selfPickFlightMove = flyingCard.transform.DOMove(targetPos, SelfPickFlightDuration).SetEase(Ease.OutCubic);
		_selfPickFlightScale = flyingCard.transform.DOScale(targetScale, SelfPickFlightDuration).SetEase(Ease.OutCubic);
		_selfPickFlightScale.OnComplete(() => CompleteSelfPickFlight(flyingCard, track, cardTypeID, onLanded));
	}

	private void CompleteSelfPickFlight(GameObject flyingCard, ShopSelfPickTrack track, string cardTypeID, Action onLanded)
	{
		_selfPickFlightMove = null;
		_selfPickFlightScale = null;
		GameObject prefab = FindSelfPickPoolPrefab(cardTypeID);
		if (ShopManager.me != null && prefab != null)
		{
			// GrantSelfPickedCardToDeck materializes the real card at slot 0 this same frame.
			ShopManager.me.GrantSelfPickedCardToDeck(prefab);
		}
		if (flyingCard != null) Destroy(flyingCard);
		_selfPickFlyingCard = null;
		RefreshSelfPickSlotUI();
		onLanded?.Invoke();
	}

	private static GameObject FindSelfPickPoolPrefab(string cardTypeID)
	{
		IList<GameObject> pool = ShopSelfPickService.ResolvePoolPrefabs();
		if (pool == null || string.IsNullOrEmpty(cardTypeID)) return null;
		for (int i = 0; i < pool.Count; i++)
		{
			GameObject prefab = pool[i];
			if (prefab == null) continue;
			CardScript script = prefab.GetComponent<CardScript>();
			if (script != null && script.cardTypeID == cardTypeID) return prefab;
		}
		return null;
	}

	private static void SetLayerRecursively(GameObject go, int layer)
	{
		if (go == null) return;
		go.layer = layer;
		for (int i = 0; i < go.transform.childCount; i++)
		{
			SetLayerRecursively(go.transform.GetChild(i).gameObject, layer);
		}
	}

	/// <summary>
	/// Spawns the picked card's physical instance at slot 0 without replaying the entry flight for
	/// the rest of the deck band (existing cards simply slide over by one slot).
	/// </summary>
	public GameObject SpawnSelfPickedCardPhysical(GameObject cardPrefab)
	{
		if (cardPrefab == null || physicalCardPrefab == null) return null;
		CardScript cardScript = cardPrefab.GetComponent<CardScript>();
		if (cardScript == null) return null;
		bool isUtility = !cardScript.occupiesDeckSlot;
		Vector3 slotPos = GetSelfPickSlotWorldPosition(isUtility ? ShopSelfPickTrack.Upgrade : ShopSelfPickTrack.Deck);
		Transform parent = spawnParent != null ? spawnParent : transform;
		GameObject physicalCard = Instantiate(physicalCardPrefab, slotPos, Quaternion.identity, parent);
		CardPhysObjScript physObjScript = physicalCard.GetComponent<CardPhysObjScript>();
		physicalCard.AddComponent<ShopCardView>();
		Vector3 targetScale = physCardSize * (isUtility ? utilityPanelCardScale : 1f);
		if (physObjScript != null)
		{
			physObjScript.cardImRepresenting = cardScript;
			physObjScript.SetPositionImmediate(slotPos);
			physObjScript.SetScaleImmediate(targetScale);
			SetShopCardDescription(physObjScript, cardScript);
		}
		else
		{
			physicalCard.transform.localScale = targetScale;
		}
		if (isUtility)
		{
			_spawnedUtilityCards.Insert(0, physicalCard);
		}
		else
		{
			_spawnedPlayerCards.Insert(0, physicalCard);
		}
		RelayoutPlayerDeckCards();
		return physicalCard;
	}
}
