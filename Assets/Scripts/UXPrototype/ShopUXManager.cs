using System.Collections.Generic;
using DefaultNamespace.Managers;
using TMPro;
using UnityEngine;
using DG.Tweening;

// partial: shelf empty-slot frames live in ShopUXManager.ShelfSlots.cs (plan-shop-shelf-empty-slot-frames-2026-12-21).
public partial class ShopUXManager : MonoBehaviour
{
	#region Singleton
	public static ShopUXManager Instance;

	private void Awake()
	{
		Instance = this;
	}
	#endregion

	/// <summary>
	/// Deck panel's pinned top edge while the settle mode runs (world Y); null = authored
	/// playerDeckPos. Set once by ShopSettleMode.Activate before the deck band spawns, cleared
	/// by Exit / OnDisable so it cannot outlive the mode.
	/// </summary>
	public static float? SettleDeckPanelTopY;

	/// <summary>
	/// 商店升级 panel's pinned top edge (world Y) while settle mode runs; null = authored
	/// utilityPanelPos. Pinned with the pack panel while it is shown and with the deck panel
	/// when it is hidden; cleared by Exit / OnDisable.
	/// </summary>
	public static float? SettleUpgradesPanelTopY;

	/// <summary>
	/// Exact inverse of ShopSectionPanels.FitPanel's top edge (panel top = content max.y +
	/// topPadding + headerHeight, above-half from cardScale): the deck band centre Y whose top
	/// card row puts the panel's top edge at panelTop.
	/// </summary>
	public static float DeckBandCenterYForPanelTop(float panelTop, float cardScale, float topPadding, float headerHeight)
	{
		return panelTop - (ShopSectionPanels.FaceAboveHalfHeightFactor * cardScale + topPadding + headerHeight);
	}

	// VISUAL-FIX(2026-12-17): during a settle reveal the 商店升级 panel stayed anchored to LV/XP.
	//   Cause:    the utility grid always used authored utilityPanelPos; only deck cards consulted
	//             a settle pin.
	//   Affects:  UtilityPanelOriginForTop / CurrentUtilityPanelOrigin / utility frames and cards
	//   Regress:  Play: enter settle with packs — Upgrades' top is level with 卡包 panel; at a
	//             zero-pack end state its top is level with 卡组 panel; exit restores both.
	//   Related:  ShopSettleMode.ApplyPackRowLayout; ShopSectionPanels.FitPanel
	/// <summary>Top-left grid origin whose first row puts the Upgrades panel's top edge at panelTop.</summary>
	public static Vector3 UtilityPanelOriginForTop(Vector3 authored, float panelTop, float cardScale, float topPadding, float headerHeight)
	{
		return new Vector3(authored.x, DeckBandCenterYForPanelTop(panelTop, cardScale, topPadding, headerHeight), authored.z);
	}
	
	public float xOffset;
	public float yOffset;
	public int objPerRow;
	public float physCardEnlargeSize;
	
	[Header("Enlarge Settings")]
	[Tooltip("Target position after enlargement")]
	public Vector3 enlargedPosition = Vector3.zero;
	[Tooltip("SortingOrder bump given to EVERY renderer under the enlarged preview's card so it draws above the world chrome band (top-bar chips sit at z -98 and win the distance sort against the preview's z -1). Applied uniformly so the card's internal z layering stays intact. 0 disables the boost.")]
	public int enlargedSortingOrder = 50;
	
	[Header("Spawn Settings")]
	public GameObject physicalCardPrefab;
	[Tooltip("Meta settlement face variant of physicalCardPrefab; the scene swaps only its copy and square art.")]
	public GameObject metaCardPrefab;
	public GameObject emptyCardSpacePrefab;
	public Vector3 physCardSize = Vector3.one;
	public Transform spawnParent;
	
	[Header("shop item")]
	public DeckSO shopItems;
	public Vector3 shopItemPos = Vector3.zero;
	public Transform shopItemStartPos;
	
	[Header("player deck")]
	public DeckSO playerDeck;
	public Vector3 playerDeckPos;
	public Transform playerDeckStartPos;

	[Header("Utility Panel (right column)")]
	[Tooltip("Origin slot (top-left card center) of the utility panel grid. The Upgrades panel sprite auto-fits around the spawned utility cards (ShopSectionPanels.FitPanel), so only this grid needs configuring. plans/plan-utility-panel-parity-2026-12-06.md")]
	public Vector3 utilityPanelPos = new Vector3(2.9f, -0.2f, 0f);
	[Tooltip("Grid columns inside the utility panel; rows wrap downward (3 = deck-panel parity)")]
	public int utilityPanelColumns = 3;
	[Tooltip("Column pitch inside the utility panel (world units; matches the deck grid)")]
	public float utilityPanelXOffset = 2.9f;
	[Tooltip("Row pitch inside the utility panel (world units; matches the deck grid)")]
	public float utilityPanelYOffset = 4.5f;
	[Tooltip("Uniform scale multiplier for utility cards inside the panel (1 = full size, deck-panel parity). Applied on spawn and on buy.")]
	public float utilityPanelCardScale = 1f;
	// VISUAL-FIX(2026-12-15): granted upgrade slots above 9 were not drawn - the N/M counter
	// could read 11/12 while the panel showed 9 frames.
	//   Cause:    utilityPanelMaxSlots (9, the 3x3 visible capacity of the 09-30 panel) stayed
	//             below the ceilings the slot rule reaches from G8 on (12-14); frames =
	//             min(upgradeCap, this).
	//   Affects:  ShopUXManager.utilityPanelMaxSlots (code default + the GameScene value)
	//   Regress:  shop visit with upgradeCap > 9 (G8+ account, or a raised cap through 添龛): the
	//             Upgrades panel draws one frame per granted slot (5 rows at 14) and the counter
	//             agrees with the frame count; with upgradeCap <= 9 nothing changes. The deck
	//             band has no such cap: it wraps by objPerRow (13-14 slots = 5 rows).
	//   Related:  plans/plan-settle-mode-left-column-2026-12-14.md (R19), SlotGrowthRuleTests
	[Tooltip("Maximum recessed utility-panel frames drawn. Frames = min(upgradeCap, this); the N/M counter still reads the true cap. Must cover the highest ceiling of the slot rule (base 10 + the 4-rung ladder = 14).")]
	public int utilityPanelMaxSlots = 14;

	[Header("Utility Roll Feedback")]
	[Tooltip("Master switch for the shop roll-feedback animations (plans/plan-utility-panel-topright-2026-12-05.md step 2): hit = emphasize, miss = combat-style custom shake, staggered per card.")]
	public bool utilityRollFeedbackEnabled = true;
	[Tooltip("Emphasize peak scale (combat PlayEmphasizeAnimation uses 1.2)")]
	public float emphasizeScale = 1.2f;
	[Tooltip("Emphasize half duration in seconds up AND down (combat uses 0.25 OutQuad each; shop plays unscaled)")]
	public float emphasizeHalfDuration = 0.25f;
	[Tooltip("Stagger between simultaneously triggering cards (seconds)")]
	public float utilityFeedbackStagger = 0.1f;
	[Tooltip("Entry playback: always waits at least this long (the bypass path has no transition and the deck cards are still at zero scale on the spawn frame), then keeps waiting while the phase transition runs (backstop +3 s)")]
	public float utilityRollFeedbackEntryDelay = 0.6f;
	// Ticket that invalidates a pending playback coroutine whenever a newer one starts
	// (entry call mid-stagger followed by a reroll must not keep playing stale outcomes).
	private int _rollFeedbackTicket;
	// Backstop for a transition latch that never clears (the shipped transDur is 0.8 s).
	private const float EntryTransitionSafetyCap = 3f;

	[Header("Duplicate Stacking")]
	[Tooltip("Per-copy offset for stacked duplicate cards (negative x = left, positive y = up)")]
	public Vector3 duplicateStackOffset = new Vector3(-0.12f, 0.12f, -0.02f);
	[Tooltip("Max copy index used for the stack offset; extra copies clamp to this offset")]
	public int duplicateStackMaxOffsetCount = 5;
	
	[Header("Empty Slot Settings")]
	[Tooltip("Z offset placing persistent empty slots behind the cards (positive z = further from camera)")]
	public float emptySlotZOffset = 0.1f;
	[Tooltip("Duration of the empty-slot spawn pop (scale 0 -> overshoot -> normal)")]
	public float emptySlotSpawnDuration = 0.35f;
	[Tooltip("Per-slot delay for the spawn pop; 0 = all slots pop simultaneously")]
	public float emptySlotSpawnStagger = 0.04f;

	[Header("Reroll Flip (plan-shop-reroll-flip-2026-09-30)")]
	[Tooltip("Total duration of one flip (face-down or face-up) during a reroll; shop phase is never combat-speed scaled")]
	public float rerollFlipDuration = 0.3f;
	[Tooltip("Per-card delay between the staggered face-up flips; 0 = all cards flip up simultaneously")]
	public float rerollFlipStagger = 0.04f;
	[Tooltip("Hold beat between the face-down flip landing and the first face-up flip")]
	public float rerollFlipHold = 0f;

	[Header("Card Hover Lift (plan-shop-card-hover-lift-2026-10-01)")]
	[Tooltip("商店页卡片 hover 弹起总开关（货架 + 牌库 + 升级区）")]
	public bool hoverLiftEnabled = true;
	[Tooltip("hover 时卡片朝左上光源斜向弹起的等量位移（-x/+y，PhysButton.HoverVector 同约定；价签与大影子钉在原地不随卡面）")]
	public float hoverLift = 0.25f;
	[Tooltip("弹起/落下单程时长（秒）；OutBack 弹起 / OutQuad 落下，与 PhysButton 手感一致")]
	public float hoverLiftDuration = 0.16f;
	[Range(1f, 3f)]
	[Tooltip("Bounce overshoot of the lift-up tween (Ease.OutBack amplitude; 1.7 = UIKitDemo default, >2 keeps the rebound visible on this small travel)")]
	public float hoverLiftOvershoot = 2.2f;
	[Tooltip("hover 保留区在卡片静止 bounds 四周外扩的世界单位（防抬起后光标在卡缘抖动循环；网格间距若变密需调小）")]
	public float hoverRetentionMargin = 0.25f;

	[Header("Camera Scroll Settings")]
	[Tooltip("Whether to enable mouse wheel to control camera up/down movement")]
	public bool enableCameraScroll = true;
	[Tooltip("Camera scroll speed")]
	public float cameraScrollSpeed = 5f;
	[Tooltip("Camera minimum Y position (downward scroll limit)")]
	public float cameraMinY = -5f;
	[Tooltip("Camera maximum Y position (upward scroll limit)")]
	public float cameraMaxY = 5f;
	[Tooltip("Derive the downward scroll limit from the actual deck row count instead of the fixed cameraMinY")]
	public bool useDynamicScrollBounds = true;
	[Tooltip("World-space gap kept below the bottom deck row when the dynamic bound is computed")]
	public float scrollBottomPadding = 1f;
	[Tooltip("Block wheel scroll while a card is enlarged so the centered preview cannot drift. Turn off to let the enlarged preview follow the scroll delta instead (ShopCardView.NotifyScrollDelta).")]
	public bool blockScrollWhileEnlarged = true;
	
	[Header("Shop Chrome (world)")]
	[Tooltip("Authored shop top-bar page prefab (2026-09-24 prefab port — plan-shop-hud-prefab-widgets); consumed by ShopChrome.Bootstrap")]
	public GameObject hudPagePrefab;
	[Tooltip("Authored reroll button prefab (2026-09-29 prefab port — plan-shop-reroll-button-prefab); a Tpl_WorldButton variant, style authority for ShopSectionPanels")]
	public GameObject rerollButtonPrefab;
	[Tooltip("Authored buy/sell price button prefab (2026-09-29 prefab port — plan-shop-price-button-prefab); a Tpl_WorldButton variant, style authority for ShopCardView.EnsurePriceButton")]
	public GameObject priceButtonPrefab;
	[Tooltip("Card-local X/Y of the buy/sell price button on shop/deck cards, offset from the card center (2026-10-01: replaces the CardPrice print anchor removed from PhysicalCard.prefab). Live-tunable in Play — ShopCardView re-asserts it on every price display pass. Z stays -0.02, code-owned.")]
	public Vector2 priceButtonPosition = new Vector2(-0.27f, -3.51f);
	[Tooltip("Sliced sprite for the section panels (ShopSectionPanels; the card face sprite keeps them consistent with price buttons)")]
	public Sprite chromeSprite;
	[Tooltip("Font asset for section panel headers / deck counter (world-space TMP; ShopSectionPanels)")]
	public TMP_FontAsset chromeFont;

	[Header("Shop Section Panels (live tuning)")]
	[Tooltip("Shared appearance of the Shop/Deck/Upgrades panels; any Inspector edit on this component re-fits the panels on the next frame")]
	public PanelsTuning panels = new PanelsTuning();

	/// <summary>
	/// Shared appearance tuning for the runtime-built ShopSectionPanels
	/// (plan-shop-sectionpanels-live-tuning-2026-09-22). Defaults equal the former in-code
	/// constants; the panels resolve these at RefreshLayout time (never snapshotted), so
	/// Play-mode Inspector edits apply on the next frame via the _layoutDirty channel.
	/// Lives here — a persistent scene component — because tuned values on the runtime-built
	/// panel object itself could neither survive exit nor be saved into the scene.
	/// </summary>
	[System.Serializable]
	public class PanelsTuning
	{
		public float headerHeight = 1.2f;
		public float sidePadding = 0.55f;
		public float topPadding = 0.35f;
		public float bottomPadding = 0.5f;
		public float fitTweenDuration = 0.3f;
		public float headerFontSize = 3.2f;
		public float headerLeftMargin = 0.25f;
		public float headerRightMargin = 0.25f;
		[Tooltip("Deck counter used side (\"03/\") TMP point size — the used label's base size")]
		public float counterUsedFontSize = 10f;
		[Tooltip("Deck counter total side (\"05\") TMP point size")]
		public float counterTotalFontSize = 5f;
		[Tooltip("Deck counter used label position, offset from the panel's top-right header anchor")]
		public Vector2 counterUsedOffset = new Vector2(-1.0f, 0f);
		[Tooltip("Deck counter total label position, offset from the panel's top-right header anchor")]
		public Vector2 counterTotalOffset = Vector2.zero;
		[Tooltip("Bold the panel headers and deck counters (the reroll label's style is owned by its prefab since the 2026-09-29 port); applies live like the other tuning fields")]
		public bool fontBold = false;
		[Tooltip("Bold SDF the fontBold toggle swaps in (real Latin weights from its atlas, real CJK weights via its SourceHanSansCN-Bold fallback); unwired = legacy TMP synthetic bold on the regular asset")]
		public TMP_FontAsset boldFont;
	}

	private List<GameObject> _spawnedShopCards = new List<GameObject>();
	private List<GameObject> _spawnedPlayerCards = new List<GameObject>();
	// Owned utility passives (occupiesDeckSlot = false) rendered in the right-column
	// utility panel (ex deck-band trailing row, plans/plan-utility-panel-topright-2026-12-05.md).
	private List<GameObject> _spawnedUtilityCards = new List<GameObject>();
	// Persistent empty slots, one per deckSize grid slot, rendered behind the cards.
	// Never consumed by buy/sell; only created on shop entry and deckSize increase.
	private List<GameObject> _spawnedEmptySlots = new List<GameObject>();
	// Recessed slot frames for the utility panel (deck-panel parity): min(upgradeCap,
	// utilityPanelMaxSlots) frames, never consumed by buy/sell; entry + cap increase only.
	private List<GameObject> _spawnedUtilitySlots = new List<GameObject>();

	public IReadOnlyList<GameObject> SpawnedShopCards => _spawnedShopCards;
	public IReadOnlyList<GameObject> SpawnedPlayerCards => _spawnedPlayerCards;
	public IReadOnlyList<GameObject> SpawnedUtilityCards => _spawnedUtilityCards;
	public IReadOnlyList<GameObject> SpawnedEmptySlots => _spawnedEmptySlots;
	public IReadOnlyList<GameObject> SpawnedUtilitySlots => _spawnedUtilitySlots;
	
	private Camera _mainCamera;
	private float _cameraInitialY;
	private PhaseManager _phaseManager;
	// Scroll writes go on the camera's parent rig: the camera's localPosition is owned
	// per-frame by MilkShake Shaker, which would clobber any offset written directly.
	private Transform _scrollTarget;

	public void InstantiateShopPhysCards()
	{
		ClearSpawnedShopCards();

		if (shopItems == null || shopItems.deck == null || shopItems.deck.Count == 0)
		{
			return;
		}

		if (physicalCardPrefab == null)
		{
			return;
		}

		for (int i = 0; i < shopItems.deck.Count; i++)
		{
			GameObject cardPrefab = shopItems.deck[i];
			if (cardPrefab == null)
			{
				continue;
			}

			CardScript cardScript = cardPrefab.GetComponent<CardScript>();
			if (cardScript == null)
			{
				continue;
			}

			Vector3 spawnPosition = GetShopItemSlotPosition(i);

			Vector3 initialPosition = shopItemStartPos.position;
			GameObject physicalCard = Instantiate(physicalCardPrefab, initialPosition, Quaternion.identity, spawnParent);

			CardPhysObjScript physObjScript = physicalCard.GetComponent<CardPhysObjScript>();
			physicalCard.AddComponent<ShopCardView>();
			if (physObjScript != null)
			{
				physObjScript.cardImRepresenting = cardScript;
				physObjScript.shopItemIndex = i;
				physObjScript.shopSlotIndex = i;
				physObjScript.SetPositionImmediate(initialPosition);
				physObjScript.SetTargetPosition(spawnPosition);
				physObjScript.SetScaleImmediate(Vector3.zero);
				physObjScript.SetTargetScale(physCardSize);

				// VISUAL-FIX(2026-06-30): Shop cards show raw <dmg> placeholders instead of damage numbers
				//   Cause:    ShopUXManager initialized cardDescPrint.text with raw cardDesc,
				//             bypassing CardScript.GetCardDescForDisplay() used in combat
				//   Affects:  ShopUXManager, CardPhysObjScript, CardScript
				//   Regress:  Enter Shop phase and check that cards with <dmg> show numeric damage
				//   Related:  GOBLIN_CHARGE_TEAM, any card with <dmg> or <dmg:key>
				SetShopCardDescription(physObjScript, cardScript);
			}
			else
			{
				// Debug.LogWarning($"[ShopUXManager] Physical card prefab does not have CardPhysObjScript component!");
				physicalCard.transform.localScale = physCardSize;
			}

			_spawnedShopCards.Add(physicalCard);
		}

		// Shelf frames follow the board count so the Shop panel keeps its full-visit bounds
		// while cards get bought (plan-shop-shelf-empty-slot-frames-2026-12-21); before the
		// band relayout so the same-frame refit sees them.
		RebuildShelfSlots(shopItems.deck.Count);

		// DIAG-LOG(2026-09-06): physical shelf contents (pairs with [ShopBoard] board list)
		LogSpawnedShopCardIds();

		// Wrapped shelf (4+ cards) pushes the deck band down via CurrentDeckPos; a single-row shelf
		// restores it. Deck-only relayout keeps the shelf entry animation intact (RelayoutAll would
		// snap the shelf cards to their slots).
		RelayoutDeckBand();
	}

	/// <summary>
	/// DIAG-LOG(2026-09-06): logs the typeIDs of the cards physically on the shop shelf,
	/// so console output pairs 1:1 with the [ShopBoard] board-generation list.
	/// </summary>
	private void LogSpawnedShopCardIds()
	{
		var ids = new List<string>();
		foreach (var card in _spawnedShopCards)
		{
			var phys = card != null ? card.GetComponent<CardPhysObjScript>() : null;
			var represented = phys != null ? phys.cardImRepresenting : null;
			ids.Add(represented != null ? represented.cardTypeID : "null");
		}
		TestManager.Log("[ShopBoard] physical shelf=[" + string.Join(", ", ids) + "]");
	}
	
	public void ClearSpawnedShopCards()
	{
		// The transition driver keeps the whole shop page alive while the camera travels away
		// (OwnsDeckCards); the cards are cleared for real on the next shop entry instead.
		if (PhaseTransitionDriver.OwnsDeckCards) return;
		foreach (var card in _spawnedShopCards)
		{
			if (card != null)
			{
				Destroy(card);
			}
		}
		_spawnedShopCards.Clear();
		// Shelf frames share the cards' lifecycle (plan-shop-shelf-empty-slot-frames-2026-12-21),
		// so a suppressed settle board also stays frame-free.
		ClearSpawnedShopSlots();
	}
	
	public void ClearSpawnedPlayerCards()
	{
		// The panel is leaving the shop either way: stop a pending entry/reroll ripple before
		// its captured card references can go stale.
		_rollFeedbackTicket++;
		if (PhaseTransitionDriver.OwnsDeckCards) return;
		ResetDeckSlotOccupancy();
		foreach (var card in _spawnedPlayerCards)
		{
			if (card != null)
			{
				Destroy(card);
			}
		}
		_spawnedPlayerCards.Clear();
		foreach (var card in _spawnedUtilityCards)
		{
			if (card != null)
			{
				Destroy(card);
			}
		}
		_spawnedUtilityCards.Clear();
		foreach (var slot in _spawnedEmptySlots)
		{
			if (slot != null)
			{
				Destroy(slot);
			}
		}
		_spawnedEmptySlots.Clear();
		foreach (var slot in _spawnedUtilitySlots)
		{
			if (slot != null)
			{
				Destroy(slot);
			}
		}
		_spawnedUtilitySlots.Clear();
		ClearSlotFrameChromeCache();
	}

	/// <summary>
	/// Hands the player-deck physical cards to PhaseTransitionDriver for the combat-page flight
	/// (plan-phase-transition-world-camera-2026-09-21 §6): copies the list and clears it WITHOUT
	/// destroying, transferring ownership. The driver destroys the dummies after the landing swap.
	/// </summary>
	public List<GameObject> ReleasePlayerDeckCardsToDriver()
	{
		var copy = new List<GameObject>(_spawnedPlayerCards);
		_spawnedPlayerCards.Clear();
		return copy;
	}
	
	public void ClearSpawnedCards()
	{
		ClearSpawnedShopCards();
		ClearSpawnedPlayerCards();
	}

	private bool DuplicateStackingEnabled
	{
		get { return ShopManager.me != null && ShopManager.me.DuplicateCopiesShareSlot; }
	}

	/// <summary>
	/// Deck-grid membership of a card: slot-free cards (utility passives) render in the
	/// right-column utility panel; everything else occupies the deck grid. Null defaults to
	/// occupying (matches the pre-split behavior for unbound cards).
	/// </summary>
	private static bool OccupiesSlot(CardScript cardScript)
	{
		return cardScript == null || cardScript.occupiesDeckSlot;
	}

	/// <summary>
	/// Grid position for a player-deck slot index (shared row/column math for cards and empty slots).
	/// </summary>
	private Vector3 GetPlayerDeckSlotPosition(int slotIndex)
	{
		int row = slotIndex / objPerRow;
		int col = slotIndex % objPerRow;
		return CurrentDeckPos() + new Vector3((col - 1) * xOffset, -row * yOffset, 0f);
	}

	/// <summary>
	/// Grid position for a utility panel slot index (right column, N-column wrap downward;
	/// plans/plan-utility-panel-topright-2026-12-05.md step 1). Independent anchor - the
	/// panel grid no longer trails the deck band, so the Upgrades panel sprite (auto-fitted
	/// around these card centers by ShopSectionPanels.FitPanel) lives beside the shelf,
	/// visible at shop entry and reroll when the roll feedback plays.
	/// </summary>
	private Vector3 GetUtilityPanelSlotPosition(int slotIndex)
	{
		return ComputeUtilityPanelSlotPosition(CurrentUtilityPanelOrigin(), utilityPanelColumns, utilityPanelXOffset, utilityPanelYOffset, slotIndex);
	}

	private Vector3 CurrentUtilityPanelOrigin()
	{
		if (!SettleUpgradesPanelTopY.HasValue) return utilityPanelPos;
		float topPadding = panels != null ? panels.topPadding : 0.35f;
		float headerHeight = panels != null ? panels.headerHeight : 1.2f;
		return UtilityPanelOriginForTop(utilityPanelPos, SettleUpgradesPanelTopY.Value, physCardSize.x, topPadding, headerHeight);
	}

	/// <summary>Pure panel-grid math (public for the EditMode tests; mirrors the DeckCascadeLayout testability precedent).</summary>
	public static Vector3 ComputeUtilityPanelSlotPosition(Vector3 origin, int columns, float xOffset, float yOffset, int slotIndex)
	{
		int colCount = Mathf.Max(1, columns);
		int row = slotIndex / colCount;
		int col = slotIndex % colCount;
		return origin + new Vector3(col * xOffset, -row * yOffset, 0f);
	}

	/// <summary>
	/// Stable capable-first partition for the utility panel feed: cards that can play the
	/// roll-feedback animation (UtilityShopBonus.IsRollFeedbackCapable) take the front slots
	/// in original order, everything else keeps its original order behind them - so the
	/// always-visible front of the panel holds exactly the cards the feedback animates, and
	/// deterministic passives sink into the (accepted-overflow) back rows. Public for the
	/// EditMode tests (no asmdef).
	/// </summary>
	public static List<GameObject> OrderUtilityCapableFirst(List<GameObject> cards)
	{
		GameObject pinned = ShopSelfPickService.UtilitySlotZeroPrefab;
		if (pinned != null && cards != null && cards.Contains(pinned))
		{
			// A self-picked upgrade card must stay in logical slot 0 after landing; pin it ahead
			// of the capable-first partition for this one layout pass.
			var pinnedOrder = new List<GameObject> { pinned };
			foreach (GameObject card in cards)
			{
				if (card != null && card != pinned) pinnedOrder.Add(card);
			}
			cards = pinnedOrder;
		}
		List<GameObject> capable = new List<GameObject>();
		List<GameObject> rest = new List<GameObject>();
		foreach (GameObject card in cards)
		{
			if (card == null) continue;
			var script = card.GetComponent<CardScript>();
			if (script != null && UtilityShopBonus.IsRollFeedbackCapable(script))
			{
				capable.Add(card);
			}
			else
			{
				rest.Add(card);
			}
		}
		capable.AddRange(rest);
		return capable;
	}

	// VISUAL-FIX(2026-09-10): The 4th shelf card (初魇 RaritySlotU first-board guarantee) fell off the
	//   right screen edge
	//   Cause:    GetShopItemSlotPosition was a single un-wrapping row (x = (index-1) * xOffset), so a
	//             board count above objPerRow ran past the visible width; the player-deck grid had
	//             row/col wrap all along and the shelf never did.
	//   Affects:  ShopUXManager shelf layout (spawn, RelayoutAll, hover restore), deck band position
	//             (CurrentDeckPos), scroll lower bound (ComputeDynamicMinY).
	//   Regress:  Own 初魇, enter Shop (first board = 3+1): the guaranteed ✦✦ card sits on shelf row 2
	//             fully on screen and the deck band slides down one pitch; reroll (3 cards) slides the
	//             band back up; buying a shelf card reflows the shelf with no holes.
	//   Related:  UTILITY_SLOT_U_1 (初魇), UTILITY_OPTION_1 (魇市新摊 extraShopOptions)
	/// <summary>
	/// Shelf position for a shop item index (single source for the shelf layout formula).
	/// Rows wrap on objPerRow with the deck grid's rhythm: indices 0..objPerRow-1 form row 0,
	/// the next objPerRow cards land on row 2 one pitch below.
	/// </summary>
	private Vector3 GetShopItemSlotPosition(int shopIndex)
	{
		int row = shopIndex / objPerRow;
		int col = shopIndex % objPerRow;
		return shopItemPos + new Vector3((col - 1) * xOffset, -row * yOffset, 0f);
	}

	/// <summary>
	/// Deck band origin. A single-row shelf keeps the deck at playerDeckPos (today's layout);
	/// a wrapped shelf shifts the whole band down by one pitch per extra shelf row, keeping a
	/// constant gap between the lowest shelf row and the top deck row. The settle-mode pin
	/// overrides the Y wholesale: the mode owns the panel stack above the deck, so the shelf
	/// push does not apply while it runs.
	/// </summary>
	private Vector3 CurrentDeckPos()
	{
		if (SettleDeckPanelTopY.HasValue)
		{
			float topPadding = panels != null ? panels.topPadding : 0.35f;
			float headerHeight = panels != null ? panels.headerHeight : 1.2f;
			float y = DeckBandCenterYForPanelTop(SettleDeckPanelTopY.Value, physCardSize.x, topPadding, headerHeight);
			return new Vector3(playerDeckPos.x, y, playerDeckPos.z);
		}
		int perRow = Mathf.Max(1, objPerRow);
		// Shelf rows follow the visit's SLOT count, not the remaining cards: a purchase leaves
		// the frames (and the wrapped band) in place (plan-shop-shelf-empty-slot-frames-2026-12-21).
		// The Max keeps pre-rebuild transients and old test fixtures overlap-free.
		int shelfSlotCount = Mathf.Max(_spawnedShopSlots.Count, _spawnedShopCards.Count);
		int shelfRows = Mathf.CeilToInt((float)shelfSlotCount / perRow);
		return playerDeckPos + new Vector3(0f, -Mathf.Max(0, shelfRows - 1) * yOffset, 0f);
	}

	/// <summary>
	/// Assigns player-deck grid slots in two tracks. Slot-occupying cards take the main grid
	/// (0..deckSize-1, where the persistent empty-slot frames live); slot-free cards
	/// (occupiesDeckSlot = false, utility passives) take the trailing utility track, which
	/// starts after the deck band and renders inside the Upgrades panel (2026-09-18 port).
	/// With DuplicateStackingEnabled, the first card of each cardTypeID takes the next slot
	/// of its own track and further copies stack toward the upper-left of that slot.
	/// </summary>
	private class StackSlotAssigner
	{
		private class Track
		{
			public int NextSlot;
			public readonly Dictionary<string, int> SlotByType = new Dictionary<string, int>();
			public readonly Dictionary<string, int> CopyCountByType = new Dictionary<string, int>();
		}

		private readonly ShopUXManager _owner;
		private readonly Track _occupyingTrack = new Track();
		private readonly Track _utilityTrack = new Track();

		public StackSlotAssigner(ShopUXManager owner, bool reserveOccupyingSlotZero = false, bool reserveUtilitySlotZero = false)
		{
			_owner = owner;
			// Self-pick session 0 reserves logical slot 0 of a pending track so the persistent
			// empty-slot frame there doubles as the pick slot and every real card starts at 1.
			if (reserveOccupyingSlotZero) _occupyingTrack.NextSlot = 1;
			if (reserveUtilitySlotZero) _utilityTrack.NextSlot = 1;
		}

		public Vector3 Assign(string cardTypeID, bool occupiesDeckSlot, out bool isStackedCopy, out int slotIndex)
		{
			Track track = occupiesDeckSlot ? _occupyingTrack : _utilityTrack;
			isStackedCopy = false;
			if (!_owner.DuplicateStackingEnabled || string.IsNullOrEmpty(cardTypeID))
			{
				slotIndex = track.NextSlot++;
				return SlotPosition(occupiesDeckSlot, slotIndex);
			}
			int slot;
			if (!track.SlotByType.TryGetValue(cardTypeID, out slot))
			{
				slot = track.NextSlot++;
				track.SlotByType[cardTypeID] = slot;
				track.CopyCountByType[cardTypeID] = 0;
				slotIndex = slot;
				return SlotPosition(occupiesDeckSlot, slot);
			}
			int copyIndex = Mathf.Min(track.CopyCountByType[cardTypeID] + 1, _owner.duplicateStackMaxOffsetCount);
			track.CopyCountByType[cardTypeID] = copyIndex;
			isStackedCopy = true;
			slotIndex = slot;
			return SlotPosition(occupiesDeckSlot, slot) + _owner.duplicateStackOffset * copyIndex;
		}

		/// <summary>Deck grid for occupying cards, right-column utility panel grid for slot-free ones.</summary>
		private Vector3 SlotPosition(bool occupiesDeckSlot, int slotIndex)
		{
			return occupiesDeckSlot
				? _owner.GetPlayerDeckSlotPosition(slotIndex)
				: _owner.GetUtilityPanelSlotPosition(slotIndex);
		}
	}

	/// <summary>
	/// Recompute target positions for every player-deck card:
	/// unique cardTypeIDs take grid slots, duplicates stack upper-left.
	/// Slot-free cards (occupiesDeckSlot = false) land on the right-column utility panel
	/// grid (see StackSlotAssigner), fed capable-first so feedback-animating cards own the
	/// always-visible front slots (plans/plan-utility-panel-topright-2026-12-05.md).
	/// Empty slots are persistent background objects and never move.
	/// Ends with a ShopSectionPanels refit (single choke point for panel layout).
	/// </summary>
	private void RelayoutPlayerDeckCards()
	{
		ResetDeckSlotOccupancy();
		var assigner = new StackSlotAssigner(this,
			reserveOccupyingSlotZero: ShopSelfPickService.IsSlotPending(ShopSelfPickTrack.Deck),
			reserveUtilitySlotZero: ShopSelfPickService.IsSlotPending(ShopSelfPickTrack.Upgrade));
		foreach (var card in _spawnedPlayerCards)
		{
			RetargetDeckCard(card, assigner);
		}
		// Slot-free utility passives live in the right-column utility panel; the shared
		// assigner routes them to the utility track via occupiesDeckSlot = false, fed
		// capable-first (stable) so the panel front slots hold the animating cards.
		foreach (var card in OrderUtilityCapableFirst(_spawnedUtilityCards))
		{
			RetargetDeckCard(card, assigner);
		}

		// VISUAL-FIX(2027-01-02): the slot frame belongs to empty slots only; occupied deck/utility
		// slots hide LockedWell/LockedShadow so a hover lift exposes nothing underneath (RC-20270102).
		RefreshSlotFrameVisibility();

		// Section panels re-fit: single choke point — every flow that moves a deck/utility
		// card or an empty slot ends up here (RelayoutDeckBand, buys, sells, deckSize growth).
		ShopSectionPanels.Instance?.RefreshLayout();
		RefreshSelfPickSlotUI();
	}

	/// <summary>
	/// One deck/utility card through the assigner. Hover-lifted cards sync their lift base to
	/// the new slot instead of being retargeted flat, so the lift survives the reflow
	/// (plan-shop-card-hover-lift-2026-10-01). The assigner is stateful — the
	/// occupying-then-utility loop order decides slot allocation and must stay as-is.
	/// </summary>
	private void RetargetDeckCard(GameObject card, StackSlotAssigner assigner)
	{
		if (card == null) return;
		var physObj = card.GetComponent<CardPhysObjScript>();
		if (physObj == null || physObj.cardImRepresenting == null) return;
		bool occupiesDeckSlot = physObj.cardImRepresenting.occupiesDeckSlot;
		Vector3 slotPosition = assigner.Assign(physObj.cardImRepresenting.cardTypeID, occupiesDeckSlot, out bool isStackedCopy, out int slotIndex);
		MarkDeckSlotOccupied(occupiesDeckSlot, slotIndex);
		var view = card.GetComponent<ShopCardView>();
		if (view != null && view.IsHoverLifted)
		{
			view.NotifySlotMoved(slotPosition);
		}
		else
		{
			physObj.SetTargetPosition(slotPosition);
		}
		SetPriceSuppressed(card, isStackedCopy);
	}

	/// <summary>
	/// Live Inspector tuning: recompute every position driven by xOffset / yOffset / shopItemPos /
	/// playerDeckPos — shop shelf cards, persistent empty slots and player-deck cards.
	/// Applied immediately (tweens killed) so Inspector edits track in real time; hover-enlarged
	/// shop cards are skipped so the enlarge state is not fought (RestoreCard owns their position).
	/// </summary>
	public void RelayoutAll()
	{
		foreach (var card in _spawnedShopCards)
		{
			if (card == null) continue;
			var physObj = card.GetComponent<CardPhysObjScript>();
			// Guard stays on shopItemIndex ("is on the shelf"); positions read the fixed
			// shopSlotIndex so live tuning never re-flows a partially bought shelf.
			if (physObj == null || physObj.shopItemIndex < 0) continue;
			var view = card.GetComponent<ShopCardView>();
			if (view != null && view.IsEnlarged) continue;
			if (view != null && view.IsHoverLifted)
			{
				// Snap would yank the lifted card back mid-hover; sync its base and keep the lift.
				view.NotifySlotMoved(GetShopItemSlotPosition(physObj.shopSlotIndex));
				continue;
			}
			physObj.SetPositionImmediate(GetShopItemSlotPosition(physObj.shopSlotIndex));
		}

		RelayoutDeckBand();
	}

	/// <summary>
	/// Recompute the deck band: empty slots snap to their grid slots and deck cards tween to
	/// theirs. Also fires when the shelf row count crosses the objPerRow threshold — a wrapped
	/// shelf (4+ cards) pushes the band down via CurrentDeckPos, a single-row shelf restores it.
	/// </summary>
	private void RelayoutDeckBand()
	{
		// Shelf frames sit on fixed shelf grid slots and snap (like the utility frames) so
		// live Inspector tuning of shopItemPos / xOffset / yOffset moves them with the cards;
		// on entry / reroll they are born on their slots and the snap is a no-op.
		for (int i = 0; i < _spawnedShopSlots.Count; i++)
		{
			GameObject slot = _spawnedShopSlots[i];
			if (slot == null) continue;
			Vector3 slotPosition = GetShopItemSlotPosition(i) + new Vector3(0f, 0f, emptySlotZOffset);
			var physObj = slot.GetComponent<CardPhysObjScript>();
			if (physObj != null)
			{
				physObj.SetPositionImmediate(slotPosition);
			}
			else
			{
				slot.transform.position = slotPosition;
			}
		}

		// List order equals slot index (slots are appended sequentially by SpawnEmptySlots).
		for (int i = 0; i < _spawnedEmptySlots.Count; i++)
		{
			GameObject slot = _spawnedEmptySlots[i];
			if (slot == null) continue;
			Vector3 slotPosition = GetPlayerDeckSlotPosition(i) + new Vector3(0f, 0f, emptySlotZOffset);
			var physObj = slot.GetComponent<CardPhysObjScript>();
			if (physObj != null)
			{
				// VISUAL-FIX(2026-09-11): tween so the band glides when a purchase crosses the
				// objPerRow threshold; on entry/reroll slots already sit on their slot, so the
				// zero-distance tween is a no-op. Snapping put an empty-slot frame under the
				// shelf card still tweening up to row 0.
				physObj.SetTargetPosition(slotPosition);
			}
			else
			{
				slot.transform.position = slotPosition;
			}
		}

		// Utility frames live on their own grid: snap them to the current origin so Play-mode
		// Inspector tuning of utilityPanelPos/columns/offsets moves frames with the cards.
		Vector3 utilityOrigin = CurrentUtilityPanelOrigin();
		for (int i = 0; i < _spawnedUtilitySlots.Count; i++)
		{
			GameObject slot = _spawnedUtilitySlots[i];
			if (slot == null) continue;
			Vector3 slotPosition = ComputeUtilityPanelSlotPosition(
				utilityOrigin, utilityPanelColumns, utilityPanelXOffset, utilityPanelYOffset, i)
				+ new Vector3(0f, 0f, emptySlotZOffset);
			var physObj = slot.GetComponent<CardPhysObjScript>();
			if (physObj != null)
			{
				physObj.SetPositionImmediate(slotPosition);
			}
			else
			{
				slot.transform.position = slotPosition;
			}
		}

		RelayoutPlayerDeckCards();
	}

	/// <summary>
	/// Show the price print only on the base card of a duplicate stack; stacked copies hide it.
	/// </summary>
	private static void SetPriceSuppressed(GameObject card, bool suppressed)
	{
		var view = card.GetComponent<ShopCardView>();
		if (view != null)
		{
			view.suppressPriceDisplay = suppressed;
		}
	}

	/// <summary>
	/// Find the last player-deck card whose CardScript has the given cardTypeID, or -1.
	/// </summary>
	private int FindLastPlayerCardIndexOfType(string cardTypeID)
	{
		int index = -1;
		for (int i = 0; i < _spawnedPlayerCards.Count; i++)
		{
			var physObj = _spawnedPlayerCards[i].GetComponent<CardPhysObjScript>();
			if (physObj != null && physObj.cardImRepresenting != null
				&& physObj.cardImRepresenting.cardTypeID == cardTypeID)
			{
				index = i;
			}
		}
		return index;
	}

	// VISUAL-FIX(2026-09-11): Buying a first-row shelf card made the deck band's first row overlap it
	//   Cause:    RemoveFromShopCards re-indexed remaining shelf cards' shopItemIndex but never
	//             retargeted their physical positions; the formerly wrapped row-2 card stayed at its
	//             old slot (y = 2.2 - 4.5 = -2.3) while RelayoutDeckBand saw a single-row shelf
	//             (count <= objPerRow) and slid the deck band back up, landing deck row 0 at -2.5.
	//   Affects:  ShopUXManager.RemoveFromShopCards (shelf reflow), RelayoutDeckBand (empty slots
	//             tween with the band instead of snapping), ShopCardView.NotifySlotMoved (hover
	//             enlarged card keeps its captured restore position on its NEW slot)
	//   Regress:  objPerRow=3 shelf with 4 cards, buy a row-0 card: the row-1 card tweens up to
	//             row 0 (no holes), the deck band glides up and never overlaps a shelf card; buy a
	//             mid-row card on a 5+ card shelf: cards shift left/up with no holes; a hover
	//             enlarged card during a purchase restores to its new slot on release.
	//   Related:  VISUAL-FIX(2026-09-10) shelf wrap + band push-down (GetShopItemSlotPosition /
	//             CurrentDeckPos) — wrapping was added but the purchase reflow was never wired.
	//   (2026-12-21: the purchase reflow this block describes was REMOVED — cards now keep
	//   their slot for the whole visit; see the VISUAL-FIX(2026-12-21) block below.)
	// VISUAL-FIX(2026-12-21): buying a shelf card reflowed the shelf, and an emptied shelf hid
	//   the Shop panel trio
	//   Cause:    RemoveFromShopCards retargeted the remaining cards to their re-indexed list
	//             slots (the reflow), and RefreshLayout's shop bounds came from cards only, so
	//             a bought-out shelf hit the zero-bounds branch and SetActive(false) hid panel
	//             + header + reroll button
	//   Affects:  ShopUXManager.RemoveFromShopCards (reflow removed; this block supersedes the
	//             2026-09-11 one above), CurrentDeckPos (shelf rows follow the slot frames, not
	//             the remaining card count), RelayoutDeckBand (shelf frames sync here),
	//             RelayoutAll (cards position by shopSlotIndex), OnCardPurchased (shopSlotIndex
	//             cleared with shopItemIndex), ShopSectionPanels.RefreshLayout (shop targets =
	//             cards + shelf frames), SpawnShopCardsInternal / InstantiateShopPhysCards /
	//             SpawnNewShopCardsAfterDelay / ClearSpawnedShopCards (frame lifecycle)
	//   Regress:  buy any card: other cards do not move and the bought slot shows its frame;
	//             buy all: frames remain and the trio stays active; a hover/enlarged card
	//             restores to its ORIGINAL slot; reroll to a new count rebuilds the frames and
	//             re-fits the deck-band rows; a settle visit keeps the trio hidden
	//   Related:  plan-shop-shelf-empty-slot-frames-2026-12-21, ShopUXManager.ShelfSlots.cs
	//             VISUAL-FIX(2026-12-21), docs/RegressionChecklist.md rows 91/92 (reflow
	//             assertions marked obsolete 2026-12-21)
	/// <summary>
	/// Remove a purchased card from the shop list and re-index the remaining shop cards.
	/// Remaining cards keep their fixed shelf slots (shopSlotIndex, layout); only the list
	/// index (shopItemIndex, what BuyFunc consumes) renumbers.
	/// </summary>
	private void RemoveFromShopCards(int purchasedCardIndex)
	{
		_spawnedShopCards.RemoveAt(purchasedCardIndex);
		for (int i = 0; i < _spawnedShopCards.Count; i++)
		{
			CardPhysObjScript physObj = _spawnedShopCards[i].GetComponent<CardPhysObjScript>();
			if (physObj != null)
			{
				physObj.shopItemIndex = i;
			}
		}

		// No shelf reflow: cards stay on their fixed slots (shopSlotIndex) and the bought
		// slot shows its persistent frame (plan-shop-shelf-empty-slot-frames-2026-12-21).
		// The band relayout still runs for the panels refit and the frame sync.
		RelayoutDeckBand();
	}

	public void InstantiatePlayerDeckPhysCards()
	{
		ClearSpawnedPlayerCards();

		if (playerDeck == null || playerDeck.deck == null)
		{
			return;
		}

		if (physicalCardPrefab == null)
		{
			// Debug.LogWarning("[ShopUXManager] physicalCardPrefab is not assigned!");
			return;
		}

		// Two passes over the deck: the assigner's tracks allocate independently, so pass
		// order is cosmetic for the deck grid; the utility pass feeds its cards capable-first
		// and the utility track allocates in feed order - the feed order IS the slot order.
		var slotAssigner = new StackSlotAssigner(this);
		for (int i = 0; i < playerDeck.deck.Count; i++)
		{
			GameObject cardPrefab = playerDeck.deck[i];
			CardScript cardScript = cardPrefab != null ? cardPrefab.GetComponent<CardScript>() : null;
			if (cardScript != null && cardScript.physicalDeckCard && cardScript.occupiesDeckSlot)
			{
				SpawnDeckCardInstance(cardPrefab, cardScript, slotAssigner);
			}
		}

		List<GameObject> utilityPrefabs = new List<GameObject>();
		for (int i = 0; i < playerDeck.deck.Count; i++)
		{
			GameObject cardPrefab = playerDeck.deck[i];
			CardScript cardScript = cardPrefab != null ? cardPrefab.GetComponent<CardScript>() : null;
			if (cardScript != null && cardScript.physicalDeckCard && !cardScript.occupiesDeckSlot)
			{
				utilityPrefabs.Add(cardPrefab);
			}
		}
		foreach (GameObject cardPrefab in OrderUtilityCapableFirst(utilityPrefabs))
		{
			SpawnDeckCardInstance(cardPrefab, cardPrefab.GetComponent<CardScript>(), slotAssigner);
		}

		if (ShopManager.me != null && ShopManager.me.deckSize != null && emptyCardSpacePrefab != null)
		{
			SpawnEmptySlots(_spawnedEmptySlots.Count, ShopManager.me.deckSize.value - _spawnedEmptySlots.Count, true);
		}

		if (ShopManager.me != null && ShopManager.me.upgradeCap != null && emptyCardSpacePrefab != null)
		{
			int utilityFrameCount = Mathf.Min(ShopManager.me.upgradeCap.value, utilityPanelMaxSlots);
			SpawnUtilitySlots(0, utilityFrameCount, true);
		}

		// Entry roll feedback (plan-utility-panel-topright step 2): GenerateShopItems ran
		// before this spawn (scene event order), so LastRollOutcomes is current; the coroutine
		// waits out the phase transition (capped) before the staggered playback.
		PlayUtilityRollFeedbackEntry(ShopManager.me != null ? ShopManager.me.LastRollOutcomes : null);

		// VISUAL-FIX(2026-12-15): in settle mode the section panels stayed at their pre-settle
		// position (the deck panel under the card-back packs) or stayed hidden (the upgrades panel)
		// while the deck cards already sat on the pinned band.
		//   Cause:    the only refit after the deck band spawns rides the SHELF spawn's trailing
		//             RelayoutDeckBand, and a settle visit has no shelf: InstantiateShopPhysCards
		//             returns on the empty board before reaching it.
		//   Affects:  ShopUXManager.InstantiatePlayerDeckPhysCards, ShopSectionPanels.RefreshLayout,
		//             the settle-mode deck pin (SettleDeckPanelTopY)
		//   Regress:  run-end with >= 1 pick: the deck header band sits below the pack panel and the
		//             upgrades panel + header + N/M counter are drawn around their frames; 0-pack
		//             run-end: the deck panel sits directly under the XP bar; after start-new-run the
		//             panels return to the shelf layout.
		//   Related:  plans/plan-settle-mode-left-column-2026-12-14.md (deck pin)
		if (SettleDeckPanelTopY.HasValue) RelayoutDeckBand();
		RefreshSelfPickSlotUI();
	}

	/// <summary>
	/// One deck-grid / utility-panel card instance: slot assignment, spawn flight from the
	/// deck start position, price suppression for stacked duplicates, panel scale for
	/// slot-free cards. Guards (null prefab / missing CardScript / non-physical) skip.
	/// </summary>
	private void SpawnDeckCardInstance(GameObject cardPrefab, CardScript cardScript, StackSlotAssigner assigner)
	{
		if (cardPrefab == null || cardScript == null || !cardScript.physicalDeckCard) return;

		Vector3 spawnPosition = assigner.Assign(cardScript.cardTypeID, cardScript.occupiesDeckSlot, out bool isStackedCopy, out int slotIndex);
		MarkDeckSlotOccupied(cardScript.occupiesDeckSlot, slotIndex);

		Vector3 initialPosition = playerDeckStartPos != null ? playerDeckStartPos.position : CurrentDeckPos();
		GameObject physicalCard = Instantiate(physicalCardPrefab, initialPosition, Quaternion.identity, spawnParent);

		CardPhysObjScript physObjScript = physicalCard.GetComponent<CardPhysObjScript>();
		physicalCard.AddComponent<ShopCardView>();
		// Stacked duplicate copies hide their price; only the base card of a stack shows it
		SetPriceSuppressed(physicalCard, isStackedCopy);
		Vector3 targetScale = physCardSize * (cardScript.occupiesDeckSlot ? 1f : utilityPanelCardScale);
		if (physObjScript != null)
		{
			physObjScript.cardImRepresenting = cardScript;
			physObjScript.SetPositionImmediate(initialPosition);
			physObjScript.SetTargetPosition(spawnPosition);
			physObjScript.SetScaleImmediate(Vector3.zero);
			physObjScript.SetTargetScale(targetScale);

			// VISUAL-FIX(2026-06-30): Shop cards show raw <dmg> placeholders instead of damage numbers
			//   Cause:    ShopUXManager initialized cardDescPrint.text with raw cardDesc,
			//             bypassing CardScript.GetCardDescForDisplay() used in combat
			//   Affects:  ShopUXManager, CardPhysObjScript, CardScript
			//   Regress:  Enter Shop phase and check that cards with <dmg> show numeric damage
			//   Related:  GOBLIN_CHARGE_TEAM, any card with <dmg> or <dmg:key>
			SetShopCardDescription(physObjScript, cardScript);
		}
		else
		{
			physicalCard.transform.localScale = targetScale;
		}

		if (cardScript.occupiesDeckSlot)
		{
			_spawnedPlayerCards.Add(physicalCard);
		}
		else
		{
			_spawnedUtilityCards.Add(physicalCard);
		}
	}

	private void Start()
	{
		ShopChrome.Bootstrap(hudPagePrefab);
		ShopSectionPanels.Bootstrap(chromeSprite, chromeFont, rerollButtonPrefab);
		_mainCamera = Camera.main;
		if (_mainCamera == null) return;
		_phaseManager = FindFirstObjectByType<PhaseManager>();

		// VISUAL-FIX(2026-09-08): Camera scroll snapped back instantly after each wheel tick
		//   Cause:    MilkShake Shaker sits on Main Camera and overwrites its localPosition every
		//             Update (Shaker.cs Update), clobbering the scroll offset written on the camera.
		//   Affects:  ShopUXManager (scroll target is now the camera's parent rig, "Camera Man")
		//   Regress:  Enter Shop, wheel-scroll down: camera holds position while scrolling;
		//             combat hit shakes still work (Shaker keeps owning camera localPosition)
		//   Related:  Assets/MilkShake/Scripts/Shaker.cs Update(), dynamic scroll bounds (ComputeDynamicMinY)
		_scrollTarget = _mainCamera.transform.parent != null ? _mainCamera.transform.parent : _mainCamera.transform;
		_cameraInitialY = _scrollTarget.position.y;
	}

	// Live Inspector tuning: OnValidate (editor-only) flags a relayout and Update applies it on
	// the next frame, so Inspector edits to xOffset / yOffset / shopItemPos / playerDeckPos take
	// effect at once instead of waiting for the next buy / sell / reroll. The ShopSectionPanels
	// re-fit (shared PanelsTuning, plan-shop-sectionpanels-live-tuning-2026-09-22) rides the same
	// flag — OnValidate fires for ANY field edit here, and the extra refit is a few transform
	// writes. Skipped mid-travel; landing ShowIfActive re-fits with the current values.
	private bool _layoutDirty = false;

	private void Update()
	{
		if (_layoutDirty)
		{
			_layoutDirty = false;
			RelayoutAll();
			if (!PhaseTransitionDriver.IsTransitioning) ShopSectionPanels.RefitIfBuilt();
		}
		HandleCameraScroll();
	}

	private void OnValidate()
	{
		_layoutDirty = true;
	}
	
	/// <summary>
	/// Dynamic downward scroll limit: derived from the lowest actually-laid-out content
	/// (player-deck cards + persistent empty slots, logical TargetPosition so in-flight
	/// tweens do not skew it). Scanning real positions keeps the bound correct through
	/// shelf wrapping, deck-band shifts and card counts exceeding deckSize slots.
	/// Falls back to the deckSize row formula when nothing is laid out yet, then to
	/// the fixed cameraMinY.
	/// </summary>
	private float ComputeDynamicMinY()
	{
		// Utility frames join the bound: a 3-column panel grows to 4 rows, and the lower
		// frame rows must stay reachable even when the deck band is short.
		float lowestContentY = Mathf.Min(
			GetLaidOutLowestY(_spawnedPlayerCards),
			Mathf.Min(
				GetLaidOutLowestY(_spawnedEmptySlots),
				Mathf.Min(
					GetLaidOutLowestY(_spawnedUtilityCards),
					GetLaidOutLowestY(_spawnedUtilitySlots))));

		if (lowestContentY == float.MaxValue)
		{
			int slotCount = ShopManager.me != null && ShopManager.me.deckSize != null ? ShopManager.me.deckSize.value : 0;
			if (slotCount <= 0 || objPerRow <= 0)
			{
				return cameraMinY;
			}
			int rows = (slotCount + objPerRow - 1) / objPerRow;
			lowestContentY = CurrentDeckPos().y - (rows - 1) * yOffset;
		}

		if (_mainCamera == null)
		{
			return cameraMinY;
		}
		float viewHalfHeight = _mainCamera.orthographic
			? _mainCamera.orthographicSize
			: Mathf.Tan(_mainCamera.fieldOfView * 0.5f * Mathf.Deg2Rad) * Mathf.Abs(_mainCamera.transform.position.z);
		// Camera center rests ABOVE the lowest content by (viewHalfHeight - padding), so at the
		// floor the bottom row sits scrollBottomPadding above the view's bottom edge.
		float dynamicBound = (lowestContentY + viewHalfHeight - scrollBottomPadding) - _cameraInitialY;
		// A shallow board could push the bound above the upward limit and invert the clamp range.
		return Mathf.Min(dynamicBound, cameraMaxY);
	}

	/// <summary>
	/// Lowest logical target Y among spawned card objects (skips nulls and objects without
	/// CardPhysObjScript). Returns float.MaxValue when the list carries no measurable content.
	/// </summary>
	private static float GetLaidOutLowestY(List<GameObject> cards)
	{
		float lowestY = float.MaxValue;
		foreach (var card in cards)
		{
			if (card == null) continue;
			var physObj = card.GetComponent<CardPhysObjScript>();
			if (physObj == null) continue;
			lowestY = Mathf.Min(lowestY, physObj.TargetPosition.y);
		}
		return lowestY;
	}

	private void HandleCameraScroll()
	{
		ApplyScrollDelta(Input.GetAxis("Mouse ScrollWheel"));
	}

	/// <summary>
	/// Shared scroll path: the real wheel and the editor-only probe seam both come here, so the
	/// gates, dynamic clamp, camera write and enlarged-card notify are exercised identically.
	/// Returns the actually applied camera-rig delta (zero when a gate, the enlarged lock or the clamp rejected it).
	/// </summary>
	private float ApplyScrollDelta(float scrollInput)
	{
		if (GamePause.GameplayBlocked) return 0f;
		if (!enableCameraScroll || _mainCamera == null || _scrollTarget == null)
			return 0f;
		// Scroll owns the camera only on the shop page, and never while the transition driver
		// does (it tweens the same rig). Pre-transition this was ungated, so wheel input during
		// combat yanked the camera back toward the shop clamp range (plan §4 arbitration).
		if (PhaseTransitionDriver.IsTransitioning)
			return 0f;
		// VISUAL-FIX(2026-12-16): the settle reveal dim and centered spread were placed from the
		//   live camera captured at claim, so a wheel mid-reveal slid them off that viewport.
		//   Cause:    ApplyScrollDelta had no settle-reveal guard; the dim is world-space geometry
		//             built for the captured viewport and the spread slots do not follow scroll.
		//   Affects:  ShopUXManager.ApplyScrollDelta; ShopSettleMode.RevealDimVisible
		//   Regress:  Play: pick a pack then wheel — the camera holds until fade-out completes (or
		//             Exit / OnDisable), then wheel works again; deck-card enlarge stays available
		//             during the reveal (this lock must not hold ShopInputGate).
		if (ShopSettleMode.RevealDimVisible)
			return 0f;
		if (_phaseManager != null && _phaseManager.currentGamePhaseRef != null
			&& _phaseManager.currentGamePhaseRef.Value() != EnumStorage.GamePhase.Shop)
			return 0f;
		
		if (Mathf.Abs(scrollInput) < 0.001f)
			return 0f;

		// VISUAL-FIX(2026-10-02): Wheel scroll during an enlarge preview left the centered card
		//   Cause:    EnlargeCard tweened to the fixed world enlargedPosition once and nothing
		//             re-anchored it while HandleCameraScroll moved the rig, so the preview
		//             drifted off the screen center as soon as the wheel moved. Scrolling
		//             BEFORE enlarging had the same flaw — the card flew to the authored
		//             center of the rest view, not the current one.
		//   Affects:  ShopUXManager.HandleCameraScroll (gate + delta follower + VISUAL-FIX
		//             block), ShopCardView.EnlargeCard (target = authored center + scroll
		//             offset) + NotifyScrollDelta, ShopUXManager.CameraScrollOffsetY
		//   Regress:  blockScrollWhileEnlarged on (default): enlarge a card, wheel up/down —
		//             the camera holds and the preview stays centered; off: the preview
		//             follows the wheel 1:1 with zero lag; scroll anywhere first, then
		//             enlarge — the card lands on the CURRENT screen center; restore after
		//             scrolling lands the card back on its world-fixed slot.
		//   Related:  ShopCardView.NotifyScrollDelta, CardPhysObjScript.UpdateTargetPositionOnly
		_enlargedScrollScratch.Clear();
		CollectEnlargedViews(_enlargedScrollScratch);
		if (_enlargedScrollScratch.Count > 0 && blockScrollWhileEnlarged)
			return 0f;
		
		float minYOffset = useDynamicScrollBounds ? ComputeDynamicMinY() : cameraMinY;
		Vector3 cameraPos = _scrollTarget.position;
		// Wheel up (positive input) moves the camera up toward the shop row; wheel down dives into the deck
		cameraPos.y += scrollInput * cameraScrollSpeed;
		cameraPos.y = Mathf.Clamp(cameraPos.y, _cameraInitialY + minYOffset, _cameraInitialY + cameraMaxY);
		// Delta actually applied after clamping — the follower must consume the same value
		// or it accumulates drift at the scroll bounds.
		float appliedDelta = cameraPos.y - _scrollTarget.position.y;

		if (_enlargedScrollScratch.Count > 0 && !Mathf.Approximately(appliedDelta, 0f))
		{
			foreach (var view in _enlargedScrollScratch)
			{
				view.NotifyScrollDelta(appliedDelta);
			}
		}
		
		_scrollTarget.position = cameraPos;
		return appliedDelta;
	}

#if UNITY_EDITOR
	/// <summary>
	/// Editor-only probe seam (plans/plan-outer-loop-play-matrix-tooling-2026-12-15.md §6.1):
	/// feeds a synthetic wheel delta through ApplyScrollDelta, the same path the real wheel uses.
	/// T2 evidence only - the OS Mouse ScrollWheel read stays the T1 manual check.
	/// </summary>
	public float ApplyScrollDeltaForProbe(float scrollInput)
	{
		return ApplyScrollDelta(scrollInput);
	}
#endif
	
	public void ResetCameraPosition()
	{
		if (_scrollTarget == null) return;
		// The transition driver owns the rig Y from the CURRENT scroll position; resetting here
		// would snap the camera before the travel starts.
		if (PhaseTransitionDriver.IsTransitioning) return;

		Vector3 cameraPos = _scrollTarget.position;
		cameraPos.y = _cameraInitialY;
		_scrollTarget.position = cameraPos;
	}

	/// <summary>
	/// How far the scroll rig has traveled from its authored rest Y (positive = scrolled up).
	/// The shop enlarge preview adds this to the authored enlargedPosition so a preview
	/// started from a scrolled view lands on the CURRENT screen center.
	/// </summary>
	public float CameraScrollOffsetY
	{
		get { return _scrollTarget != null ? _scrollTarget.position.y - _cameraInitialY : 0f; }
	}

	// Scratch buffer for the enlarge-vs-scroll arbitration in HandleCameraScroll (no per-frame alloc).
	private readonly List<ShopCardView> _enlargedScrollScratch = new List<ShopCardView>();

	/// <summary>
	/// Collect every currently enlarged shop card view across the spawned card lists.
	/// Empty slots are persistent background objects without a view, so they are skipped.
	/// </summary>
	private void CollectEnlargedViews(List<ShopCardView> results)
	{
		CollectEnlargedViews(_spawnedShopCards, results);
		CollectEnlargedViews(_spawnedPlayerCards, results);
		CollectEnlargedViews(_spawnedUtilityCards, results);
	}

	private static void CollectEnlargedViews(List<GameObject> cards, List<ShopCardView> results)
	{
		foreach (var card in cards)
		{
			if (card == null) continue;
			var view = card.GetComponent<ShopCardView>();
			if (view != null && view.IsEnlarged)
			{
				results.Add(view);
			}
		}
	}

	/// <summary>
	/// Transition-start dismiss (2026-10-02 audit F2): restore every currently enlarged
	/// preview to its slot. RestoreCard releases each modal's ShopInputGate hold and
	/// retargets the card, so a transition started while a preview is up (PhaseManager's
	/// Space shortcut bypasses the gate) leaves balanced gate bookkeeping and no enlarged
	/// card lingering on the abandoned page. RestoreCard early-returns on non-enlarged views.
	/// </summary>
	public void RestoreAllEnlargedCards()
	{
		var enlarged = new List<ShopCardView>();
		CollectEnlargedViews(enlarged);
		foreach (var view in enlarged)
		{
			view.RestoreCard();
		}
	}
	
	public void OnCardPurchased(int purchasedCardIndex)
	{
		if (purchasedCardIndex < 0 || purchasedCardIndex >= _spawnedShopCards.Count)
		{
			return;
		}
		
		GameObject purchasedCard = _spawnedShopCards[purchasedCardIndex];
		CardPhysObjScript purchasedCardPhys = purchasedCard.GetComponent<CardPhysObjScript>();
		CardScript cardScript = purchasedCardPhys != null ? purchasedCardPhys.cardImRepresenting : null;

		// Hover-lift handoff (plan-shop-card-hover-lift-2026-10-01): the purchase flight owns
		// the target from here — end the lift without writing the target back.
		purchasedCard.GetComponent<ShopCardView>()?.NotifyTargetTaken();
		
		if (cardScript != null && !cardScript.physicalDeckCard)
		{
			RemoveFromShopCards(purchasedCardIndex);
			Destroy(purchasedCard);
			return;
		}

		// Panel scale is applied at spawn (SpawnDeckCardInstance) and again after purchase;
		// a utility bought from the shelf would otherwise keep the shelf scale until the next shop entry.
		if (!OccupiesSlot(cardScript) && purchasedCardPhys != null)
		{
			purchasedCardPhys.SetScaleImmediate(physCardSize * utilityPanelCardScale);
		}
		
		// 3. Duplicate-slot rule: copies of an already-owned cardTypeID stack onto it.
		// Grid slots no longer match list indices, so positions come from RelayoutPlayerDeckCards.
		if (DuplicateStackingEnabled && cardScript != null && !string.IsNullOrEmpty(cardScript.cardTypeID))
		{
			RemoveFromShopCards(purchasedCardIndex);
			if (purchasedCardPhys != null)
			{
				purchasedCardPhys.shopItemIndex = -1;
				purchasedCardPhys.shopSlotIndex = -1;
			}

			List<GameObject> targetList = OccupiesSlot(cardScript) ? _spawnedPlayerCards : _spawnedUtilityCards;
			int lastCopyIndex = FindLastPlayerCardIndexOfType(cardScript.cardTypeID);
			if (lastCopyIndex >= 0)
			{
				targetList.Insert(lastCopyIndex + 1, purchasedCard);
			}
			else
			{
				targetList.Add(purchasedCard);
			}
			RelayoutPlayerDeckCards();
			return;
		}

		RemoveFromShopCards(purchasedCardIndex);

		if (OccupiesSlot(cardScript))
		{
			_spawnedPlayerCards.Add(purchasedCard);
		}
		else
		{
			_spawnedUtilityCards.Add(purchasedCard);
		}

		if (purchasedCardPhys != null)
		{
			purchasedCardPhys.shopItemIndex = -1;
			purchasedCardPhys.shopSlotIndex = -1;
		}

		RelayoutPlayerDeckCards();
	}
	
	public void OnCardSold(GameObject soldCardInstance, int cardIndex)
	{
		if (soldCardInstance == null) return;

		int spawnedIndex = _spawnedPlayerCards.IndexOf(soldCardInstance);
		List<GameObject> ownerList = _spawnedPlayerCards;
		if (spawnedIndex < 0)
		{
			spawnedIndex = _spawnedUtilityCards.IndexOf(soldCardInstance);
			ownerList = _spawnedUtilityCards;
		}
		if (spawnedIndex < 0)
		{
			Destroy(soldCardInstance);
			return;
		}

		// Hover-lift handoff (plan-shop-card-hover-lift-2026-10-01): the sell flight owns the
		// target from here — end the lift without writing the target back.
		soldCardInstance.GetComponent<ShopCardView>()?.NotifyTargetTaken();

		CardPhysObjScript soldCardPhys = soldCardInstance.GetComponent<CardPhysObjScript>();
		if (DuplicateStackingEnabled)
		{
			ownerList.RemoveAt(spawnedIndex);

			if (soldCardPhys != null)
			{
				Vector3 shopStartPosition = shopItemStartPos != null ? shopItemStartPos.position : shopItemPos;
				soldCardPhys.SetTargetPosition(shopStartPosition);
				soldCardPhys.SetTargetScale(Vector3.zero);

				StartCoroutine(DestroySoldCardAfterAnimation(soldCardInstance));
			}
			else
			{
				Destroy(soldCardInstance);
			}
			RelayoutPlayerDeckCards();
			return;
		}

		ownerList.RemoveAt(spawnedIndex);

		if (soldCardPhys != null)
		{
			Vector3 shopStartPosition = shopItemStartPos != null ? shopItemStartPos.position : shopItemPos;
			soldCardPhys.SetTargetPosition(shopStartPosition);
			soldCardPhys.SetTargetScale(Vector3.zero);

			StartCoroutine(DestroySoldCardAfterAnimation(soldCardInstance));
		}
		else
		{
			Destroy(soldCardInstance);
		}

		RelayoutPlayerDeckCards();
	}
	
	/// <summary>
	/// Coroutine: Wait for sell animation to complete, then destroy the card.
	/// Empty slots are persistent background objects, so nothing is respawned.
	/// </summary>
	private System.Collections.IEnumerator DestroySoldCardAfterAnimation(GameObject soldCard)
	{
		float waitTime = 0.35f;
		if (soldCard != null)
		{
			var physObj = soldCard.GetComponent<CardPhysObjScript>();
			if (physObj != null)
			{
				waitTime = physObj.moveDuration + 0.05f;
			}
		}
		yield return new WaitForSeconds(waitTime);
		// The sale already happened; defer only the destructive cleanup so a paused
		// shop is not mutated by an in-flight presentation coroutine.
		while (GamePause.GameplayBlocked) yield return null;

		if (soldCard != null)
		{
			Destroy(soldCard);
		}
	}

	public void SpawnAdditionalEmptySpaces()
	{
		if (emptyCardSpacePrefab == null || ShopManager.me == null || ShopManager.me.deckSize == null)
			return;

		SpawnEmptySlots(_spawnedEmptySlots.Count, ShopManager.me.deckSize.value - _spawnedEmptySlots.Count, true);
		// The utility track base (= deckSize) moved with the new slots: re-slot the deck cards
		// so slot-free cards stay behind the empty slots instead of overlapping the new row.
		RelayoutPlayerDeckCards();
	}

	private void SpawnEmptySlots(int fromSlot, int count, bool animate)
	{
		if (emptyCardSpacePrefab == null || count <= 0) return;

		// SH-23: only the mid-visit growth spawn (fromSlot > 0) counts — shop-entry rebuilds
		// respawn the whole band from 0 with no purchase behind them (slots clear on teardown).
		if (animate && fromSlot > 0) Sfx.Play(SfxCue.SH23);

		for (int i = 0; i < count; i++)
		{
			Vector3 slotPosition = GetPlayerDeckSlotPosition(fromSlot + i) + new Vector3(0f, 0f, emptySlotZOffset);

			GameObject emptySpace = Instantiate(emptyCardSpacePrefab, slotPosition, Quaternion.identity, spawnParent);

			CardPhysObjScript physObjScript = emptySpace.GetComponent<CardPhysObjScript>();
			if (physObjScript != null)
			{
				physObjScript.SetPositionImmediate(slotPosition);
				if (animate)
				{
					physObjScript.SetScaleImmediate(Vector3.zero);
					physObjScript.SetTargetScale(physCardSize, Ease.OutBack, emptySlotSpawnDuration, i * emptySlotSpawnStagger);
				}
				else
				{
					physObjScript.SetScaleImmediate(physCardSize);
				}
			}
			else
			{
				emptySpace.transform.localScale = physCardSize;
			}

			_spawnedEmptySlots.Add(emptySpace);
		}
		RefreshSlotFrameVisibility();
	}

	public void SpawnAdditionalUtilitySlots()
	{
		if (emptyCardSpacePrefab == null || ShopManager.me == null || ShopManager.me.upgradeCap == null)
			return;

		int target = Mathf.Min(ShopManager.me.upgradeCap.value, utilityPanelMaxSlots);
		SpawnUtilitySlots(_spawnedUtilitySlots.Count, target - _spawnedUtilitySlots.Count, true);
		// New frames extend the panel's content bounds; the counter refresh alone
		// (ShopSectionPanels.Refresh) does not refit the sprite.
		if (ShopSectionPanels.Instance != null) ShopSectionPanels.Instance.RefreshLayout();
	}

	/// <summary>
	/// Recessed frames for the utility panel, mirroring SpawnEmptySlots: list order equals the
	/// grid index; frame scale matches the panel cards (physCardSize * utilityPanelCardScale).
	/// </summary>
	private void SpawnUtilitySlots(int fromSlot, int count, bool animate)
	{
		if (emptyCardSpacePrefab == null || count <= 0) return;

		// SH-23: same mid-visit growth discriminator as the deck band (v6 manifest §4).
		if (animate && fromSlot > 0) Sfx.Play(SfxCue.SH23);

		Vector3 frameScale = physCardSize * utilityPanelCardScale;
		Vector3 utilityOrigin = CurrentUtilityPanelOrigin();
		for (int i = 0; i < count; i++)
		{
			Vector3 slotPosition = ComputeUtilityPanelSlotPosition(
				utilityOrigin, utilityPanelColumns, utilityPanelXOffset, utilityPanelYOffset, fromSlot + i)
				+ new Vector3(0f, 0f, emptySlotZOffset);

			GameObject emptySpace = Instantiate(emptyCardSpacePrefab, slotPosition, Quaternion.identity, spawnParent);

			CardPhysObjScript physObjScript = emptySpace.GetComponent<CardPhysObjScript>();
			if (physObjScript != null)
			{
				physObjScript.SetPositionImmediate(slotPosition);
				if (animate)
				{
					physObjScript.SetScaleImmediate(Vector3.zero);
					physObjScript.SetTargetScale(frameScale, Ease.OutBack, emptySlotSpawnDuration, i * emptySlotSpawnStagger);
				}
				else
				{
					physObjScript.SetScaleImmediate(frameScale);
				}
			}
			else
			{
				emptySpace.transform.localScale = frameScale;
			}

			_spawnedUtilitySlots.Add(emptySpace);
		}
		RefreshSlotFrameVisibility();
	}

	public void OnReroll()
	{
		if (GamePause.GameplayBlocked) return;
		// DIAG-LOG(2026-08-08): tracing why the shop Reroll button may appear dead
		TestManager.Log("[ShopButton] ShopUXManager.OnReroll() called. existingCards=" + _spawnedShopCards.Count + " startPos=" + (shopItemStartPos != null ? shopItemStartPos.name : "null"));
		// Roll guard (plan-world-entity-shop-chrome): gate the whole shop and deny the
		// reroll button until the new board has spawned — a queued second click can't roll twice.
		ShopInputGate.Block();
		ShopSectionPanels.SetRerollRolling(true);
		FlipShopCardsFaceDown();
		
		StartCoroutine(SpawnNewShopCardsAfterDelay());
	}
	
	/// <summary>
	/// Reroll phase 1: flip the existing shop cards face-down in place. The reroll re-hides
	/// the board (same rationale as the combat shuffle force-cover), so the cover is forced:
	/// cards flipped up by a PREVIOUS reroll carry everRevealed=true and the never-cover
	/// guard would silently eat the plain cover, skipping the flip-down entirely.
	/// </summary>
	private void FlipShopCardsFaceDown()
	{
		foreach (var card in _spawnedShopCards)
		{
			if (card == null) continue;
			CardPhysObjScript physObj = card.GetComponent<CardPhysObjScript>();
			if (physObj == null) continue;
			physObj.flipDuration = rerollFlipDuration;
			// VISUAL-FIX(2026-09-30): every reroll after the first skipped the face-down flip
			//   Cause:    The reroll's own face-up flip sets everRevealed=true on the new board
			//             (CardPhysObjScript.SetFaceUp). On the NEXT reroll those cards are the
			//             "old" ones, and the plain (non-forced) cover early-returns on the
			//             never-cover guard, so the old board stayed face-up until destroy —
			//             only the first reroll (entry-spawned cards, everRevealed=false)
			//             showed the flip-down.
			//   Affects:  ShopUXManager.FlipShopCardsFaceDown (the project's second
			//             SetFaceUp(force:true) site after the combat shuffle)
			//   Regress:  Reroll twice in a row: the second reroll must flip the old board
			//             face-down before the new cards flip up. Shop entry spawn unchanged.
			//   Related:  plan-shop-reroll-flip-2026-09-30 §3.2
			physObj.SetFaceUp(false, true, true);
		}
	}
	
	private System.Collections.IEnumerator SpawnNewShopCardsAfterDelay()
	{
		// DIAG-LOG(2026-08-08): probe 1 - coroutine entered
		TestManager.Log("[ShopButton] Coroutine entered. waitTime=" + ((_spawnedShopCards.Count > 0 && _spawnedShopCards[0] != null && _spawnedShopCards[0].GetComponent<CardPhysObjScript>() != null) ? rerollFlipDuration + rerollFlipHold : rerollFlipHold) + " timeScale=" + Time.timeScale);
		float waitTime = rerollFlipHold;
		if (_spawnedShopCards.Count > 0 && _spawnedShopCards[0] != null
			&& _spawnedShopCards[0].GetComponent<CardPhysObjScript>() != null)
		{
			waitTime = rerollFlipDuration + rerollFlipHold;
		}
		yield return new WaitForSeconds(waitTime);
		// The flip is an in-flight animation and may finish behind the pause overlay.
		// Replacing the board (and unlocking the gate) waits for resume.
		while (GamePause.GameplayBlocked) yield return null;
		// DIAG-LOG(2026-08-08): probe 2 - past the wait
		TestManager.Log("[ShopButton] Coroutine past WaitForSeconds. elapsed=" + Time.time);
		
		foreach (var card in _spawnedShopCards)
		{
			if (card != null)
			{
				Destroy(card);
			}
		}
		_spawnedShopCards.Clear();
		// Frames die with the old board; SpawnShopCardsInternal rebuilds them for the new one
		// (plan-shop-shelf-empty-slot-frames-2026-12-21).
		ClearSpawnedShopSlots();

		SpawnShopCardsInternal();
		// DIAG-LOG(2026-08-08): tracing whether the reroll visual refresh completed
		TestManager.Log("[ShopButton] Reroll visual refresh done. newCards=" + _spawnedShopCards.Count);
		
		// Flip the new cards face-up one by one; unblock only after the last flip lands.
		yield return FlipSpawnedCardsFaceUpStaggered();
		// Roll feedback lands with the new board (plan-utility-panel-topright step 2): the
		// utility panel plays its hit/miss ripple right before input unblocks.
		PlayUtilityRollFeedback(ShopManager.me != null ? ShopManager.me.LastRollOutcomes : null);
		ShopInputGate.Unblock();
		ShopSectionPanels.SetRerollRolling(false);
	}
	
	/// <summary>
	/// Reroll phase 2: flip the freshly spawned face-down cards face-up, starting the next
	/// card rerollFlipStagger after the previous one; waits out the last flip before
	/// returning so the caller unblocks input only when every card is face-up.
	/// </summary>
	private System.Collections.IEnumerator FlipSpawnedCardsFaceUpStaggered()
	{
		for (int i = 0; i < _spawnedShopCards.Count; i++)
		{
			var card = _spawnedShopCards[i];
			if (card == null) continue;
			CardPhysObjScript physObj = card.GetComponent<CardPhysObjScript>();
			if (physObj == null) continue;
			if (i > 0 && rerollFlipStagger > 0f)
			{
				yield return new WaitForSeconds(rerollFlipStagger);
			}
			physObj.flipDuration = rerollFlipDuration;
			physObj.SetFaceUp(true, true);
		}
		yield return new WaitForSeconds(rerollFlipDuration);
	}
	
	private void SpawnShopCardsInternal()
	{
		if (shopItems == null || shopItems.deck == null || shopItems.deck.Count == 0)
		{
			return;
		}
		
		if (physicalCardPrefab == null)
		{
			return;
		}
		
		for (int i = 0; i < shopItems.deck.Count; i++)
		{
			GameObject cardPrefab = shopItems.deck[i];
			if (cardPrefab == null)
			{
				continue;
			}
			
			CardScript cardScript = cardPrefab.GetComponent<CardScript>();
			if (cardScript == null)
			{
				continue;
			}
			
			Vector3 spawnPosition = GetShopItemSlotPosition(i);
			
			// Reroll flip reveal: cards are born face-down in place on their slots (no entry
			// flight); the staggered face-up flip is driven by FlipSpawnedCardsFaceUpStaggered.
			GameObject physicalCard = Instantiate(physicalCardPrefab, spawnPosition, Quaternion.identity, spawnParent);
			
			CardPhysObjScript physObjScript = physicalCard.GetComponent<CardPhysObjScript>();
			physicalCard.AddComponent<ShopCardView>();
			if (physObjScript != null)
			{
				physObjScript.cardImRepresenting = cardScript;
				physObjScript.shopItemIndex = i;
				physObjScript.shopSlotIndex = i;
				physObjScript.flipDuration = rerollFlipDuration;
				physObjScript.SetPositionImmediate(spawnPosition);
				physObjScript.SetScaleImmediate(physCardSize);
				physObjScript.SetFaceUp(false, false);
				
				// VISUAL-FIX(2026-06-30): Shop cards show raw <dmg> placeholders instead of damage numbers
				//   Cause:    ShopUXManager initialized cardDescPrint.text with raw cardDesc,
				//             bypassing CardScript.GetCardDescForDisplay() used in combat
				//   Affects:  ShopUXManager, CardPhysObjScript, CardScript
				//   Regress:  Enter Shop phase and check that cards with <dmg> show numeric damage
				//   Related:  GOBLIN_CHARGE_TEAM, any card with <dmg> or <dmg:key>
				SetShopCardDescription(physObjScript, cardScript);
			}
			else
			{
				physicalCard.transform.localScale = physCardSize;
			}
			
			_spawnedShopCards.Add(physicalCard);
		}
		
		// DIAG-LOG(2026-09-06): physical shelf contents after reroll respawn (pairs with [ShopBoard] board list)
		LogSpawnedShopCardIds();

		// Frames follow the new board count so a reroll that changes the count re-fits the
		// panel and deck-band rows (plan-shop-shelf-empty-slot-frames-2026-12-21); the old
		// frames were cleared by the reroll coroutine before this call.
		RebuildShelfSlots(shopItems.deck.Count);

		// Reroll can cross the objPerRow threshold (4->3): slide the deck band back to the single-row position.
		RelayoutDeckBand();
		// Layout contract (plan-world-entity-shop-chrome): the shelf must stay below the chrome band.
		ShopChrome.CheckShelfClearance(_spawnedShopCards);
	}

	private void SetShopCardDescription(CardPhysObjScript physObjScript, CardScript cardScript)
	{
		if (physObjScript == null || physObjScript.cardDescPrint == null || cardScript == null) return;
		physObjScript.cardDescPrint.text = cardScript.GetCardDescForDisplay();
	}

	// VISUAL-FIX(2026-12-06): the buy-time utility pulse never played - two stacked causes.
	//   Cause:    (1) PulseMatchingCard drove the motion through two SetTargetScale calls;
	//             StartScaleTween (CardPhysObjScript.cs) KILLS the previous scale tween at
	//             scheduling time, so the second call (back-to-base) killed the first
	//             (scale-up) within the same frame and the card never moved. (2) BuyFunc
	//             called PulsePlayerCard BEFORE OnCardPurchased, so the bought instance was
	//             not yet in _spawnedUtilityCards and the cardImRepresenting scan found
	//             nothing - utility passives are own-once, so there is no second-buy path
	//             that could ever have had a target.
	//   Affects:  ShopUXManager.PulsePlayerCard (rewrite: bare transform DOScale sequence in
	//             combat-emphasize motion; call site moved after OnCardPurchased in BuyFunc);
	//             PulseMatchingCard deleted.
	//   Regress:  Buy a utility passive: its panel instance pops 1.2x OutQuad up+down (0.25s
	//             per half, tunable); deterministic passives pulse on every purchase.
	//   Related:  plans/plan-utility-panel-topright-2026-12-05.md step 2 (P1-4 audit fix)
	public void PulsePlayerCard(CardScript cardScript)
	{
		if (!utilityRollFeedbackEnabled || cardScript == null) return;
		GameObject instance = ResolvePanelInstance(_spawnedUtilityCards, cardScript);
		if (instance == null) instance = ResolvePanelInstance(_spawnedPlayerCards, cardScript);
		if (instance == null) return;
		PlayEmphasize(instance);
	}

	/// <summary>
	/// Combat-identical emphasize motion (RecorderAnimationPlayer.PlayEmphasizeAnimation:
	/// scale-only x1.2 OutQuad up + down; shop phase plays at authored speed). Bare transform
	/// tween - TargetScale stays untouched, so an enlarge/restore captured mid-pulse keeps
	/// its own base scale.
	/// </summary>
	private void PlayEmphasize(GameObject physicalCard)
	{
		if (physicalCard == null) return;
		// C-Focus: same cue as the combat emphasize pulse this motion mirrors.
		Sfx.Play(SfxCue.CFocus);
		Vector3 original = physicalCard.transform.localScale;
		DG.Tweening.Sequence seq = DG.Tweening.DOTween.Sequence();
		seq.Append(physicalCard.transform.DOScale(original * emphasizeScale, emphasizeHalfDuration).SetEase(DG.Tweening.Ease.OutQuad));
		seq.Append(physicalCard.transform.DOScale(original, emphasizeHalfDuration).SetEase(DG.Tweening.Ease.OutQuad));
	}

	/// <summary>
	/// Newest-instance resolver: scans BACK to front because freshly inserted/bought cards
	/// are appended at the tail, so a duplicate purchase resolves to the card that actually
	/// moved (12-06 audit P3). One contract for the buy pulse and the roll feedback.
	/// </summary>
	private static GameObject ResolvePanelInstance(List<GameObject> cards, CardScript cardScript)
	{
		if (cardScript == null) return null;
		for (int i = cards.Count - 1; i >= 0; i--)
		{
			GameObject card = cards[i];
			if (card == null) continue;
			var phys = card.GetComponent<CardPhysObjScript>();
			if (phys != null && phys.cardImRepresenting == cardScript) return card;
		}
		return null;
	}

	/// <summary>Reroll playback hook: called as the new board lands (reroll coroutine, before input unblocks).</summary>
	public void PlayUtilityRollFeedback(List<ShopBoardPipeline.RollOutcome> outcomes)
	{
		StartRollFeedback(outcomes, false);
	}

	/// <summary>
	/// Shop-entry playback hook: waits for the phase transition to end, capped by
	/// utilityRollFeedbackEntryDelay (the bypass path has no transition, so the cap doubles
	/// as the settle wait) before the staggered playback starts.
	/// </summary>
	public void PlayUtilityRollFeedbackEntry(List<ShopBoardPipeline.RollOutcome> outcomes)
	{
		StartRollFeedback(outcomes, true);
	}

	private void StartRollFeedback(List<ShopBoardPipeline.RollOutcome> outcomes, bool fromEntry)
	{
		if (!utilityRollFeedbackEnabled || outcomes == null || outcomes.Count == 0) return;
		_rollFeedbackTicket++;
		StartCoroutine(PlayRollFeedbackRoutine(_rollFeedbackTicket, outcomes, fromEntry));
	}

	private System.Collections.IEnumerator PlayRollFeedbackRoutine(int ticket, List<ShopBoardPipeline.RollOutcome> outcomes, bool fromEntry)
	{
		if (fromEntry)
		{
			// Always settle at least the configured delay (the bypass path has no transition and
			// the deck cards are still at zero scale on the spawn frame), then keep waiting
			// while a phase transition runs, with a backstop for a latch that never clears.
			float settle = Mathf.Max(0f, utilityRollFeedbackEntryDelay);
			float safetyCap = settle + EntryTransitionSafetyCap;
			float waited = 0f;
			while (waited < safetyCap && (waited < settle || PhaseTransitionDriver.IsTransitioning))
			{
				if (ticket != _rollFeedbackTicket) yield break;
				waited += Time.deltaTime;
				yield return null;
			}
		}

		// Resolve outcome -> owned panel instance(s). Per-card outcomes (reserved/discount)
		// match by sourceCardTypeId; per-kind sums (waves, extra slots) match every owned
		// passive of the kind - they jointly own the one combined roll. The same instance
		// resolving for two outcomes is deduped.
		var plays = new List<(GameObject phys, bool fired)>();
		var seen = new HashSet<GameObject>();
		foreach (var outcome in outcomes)
		{
			if (outcome == null || !outcome.attempted) continue;
			foreach (var card in _spawnedUtilityCards)
			{
				if (card == null) continue;
				var phys = card.GetComponent<CardPhysObjScript>();
				var script = phys != null ? phys.cardImRepresenting : null;
				if (script == null) continue;
				bool matches = outcome.sourceCardTypeId != null
					? script.cardTypeID == outcome.sourceCardTypeId
					: script.utilityKind == outcome.kind;
				if (!matches) continue;
				if (!seen.Add(card)) continue;
				var view = card.GetComponent<ShopCardView>();
				if (view != null && view.IsEnlarged) continue;
				plays.Add((card, outcome.fired));
			}
		}
		// A sold/cleared card must not break the sort or the stagger below.
		plays.RemoveAll(p => p.phys == null);
		if (plays.Count == 0) yield break;

		// Panel spatial order (top row first, left to right) so the stagger reads as a ripple.
		plays.Sort((x, y) =>
		{
			Vector3 px = x.phys.GetComponent<CardPhysObjScript>().TargetPosition;
			Vector3 py = y.phys.GetComponent<CardPhysObjScript>().TargetPosition;
			int byY = py.y.CompareTo(px.y);
			return byY != 0 ? byY : px.x.CompareTo(py.x);
		});

		for (int i = 0; i < plays.Count; i++)
		{
			if (ticket != _rollFeedbackTicket) yield break;
			GameObject cardObject = plays[i].phys;
			if (cardObject == null) continue;
			if (plays[i].fired)
			{
				PlayEmphasize(cardObject);
			}
			else
			{
				var physScript = cardObject.GetComponent<CardPhysObjScript>();
				if (physScript != null) physScript.PlayCustomShake();
			}
			if (i < plays.Count - 1 && utilityFeedbackStagger > 0f)
			{
				yield return new WaitForSeconds(utilityFeedbackStagger);
			}
		}
	}
}
