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
	private const float SelfPickFacePadX = 0.22f;
	private const float SelfPickFacePadY = 0.14f;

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
		button.label.text = "自选";
		button.label.ForceMeshUpdate(false, false);
		Bounds bounds = button.label.textBounds;
		float labelScale = button.label.transform.localScale.x;
		Vector2 size = new Vector2(bounds.size.x * labelScale + SelfPickFacePadX, bounds.size.y * labelScale + SelfPickFacePadY);
		Vector2 center = new Vector2(bounds.center.x * labelScale, bounds.center.y * labelScale);
		button.ConfigureWorldFaceSize(size, center);
		button.hoverText = "自选被动";
		ShopSelfPickTrack capturedTrack = track;
		button.SetWorldAction(() => OpenSelfPickCompendium(capturedTrack));
		if (isDeck) _selfPickDeckButton = button; else _selfPickUpgradeButton = button;
		return root;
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
