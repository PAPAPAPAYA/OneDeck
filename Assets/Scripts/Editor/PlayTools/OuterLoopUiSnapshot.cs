using System;
using System.Collections.Generic;
using System.Text;
using DefaultNamespace.Managers;
using TMPro;
using UnityEngine;

namespace OneDeckPlayTools
{
	[Serializable]
	public sealed class OuterLoopRect
	{
		public float xMin;
		public float yMin;
		public float xMax;
		public float yMax;
		public bool valid;

		public static OuterLoopRect Invalid()
		{
			return new OuterLoopRect();
		}

		public static OuterLoopRect FromBounds(Bounds b)
		{
			return new OuterLoopRect
			{
				xMin = b.min.x,
				yMin = b.min.y,
				xMax = b.max.x,
				yMax = b.max.y,
				valid = true
			};
		}

		public float Width { get { return valid ? xMax - xMin : 0f; } }
		public float Height { get { return valid ? yMax - yMin : 0f; } }
		public float CenterX { get { return valid ? (xMin + xMax) * 0.5f : 0f; } }
		public float CenterY { get { return valid ? (yMin + yMax) * 0.5f : 0f; } }

		public bool Overlaps(OuterLoopRect other, float padding = 0f)
		{
			if (!valid || other == null || !other.valid) return false;
			return xMin < other.xMax - padding && xMax > other.xMin + padding
				&& yMin < other.yMax - padding && yMax > other.yMin + padding;
		}

		public bool Contains(OuterLoopRect inner, float tolerance = 0.001f)
		{
			if (!valid || inner == null || !inner.valid) return false;
			return inner.xMin >= xMin - tolerance && inner.xMax <= xMax + tolerance
				&& inner.yMin >= yMin - tolerance && inner.yMax <= yMax + tolerance;
		}

		public override string ToString()
		{
			return valid
				? "[" + xMin.ToString("0.###") + "," + yMin.ToString("0.###") + " .. " + xMax.ToString("0.###") + "," + yMax.ToString("0.###") + "]"
				: "[invalid]";
		}
	}

	[Serializable]
	public sealed class OuterLoopNamedRect
	{
		public string name;
		public OuterLoopRect rect;
		public bool active;
		public bool onScreen;
	}

	[Serializable]
	public sealed class OuterLoopPackSnapshot
	{
		public string restLabel;
		public string currentLabel;
		public string hoverText;
		public OuterLoopRect faceRect;
		public OuterLoopRect authoredFaceRect;
		public OuterLoopRect labelRect;
		public OuterLoopRect buttonRect;
		// Session row data behind this pack button (offer kind / upgrade-pack ids) so probes can
		// assert what the row holds without reaching into the session separately.
		public int offerKind = -1;
		public string metaIds = "";
		// First MetaCardFaceView under the pack (face-down packs have none; kept for spread reuse).
		public bool metaFacePresent;
		public string metaTileName = "";
		public string metaTileCaption = "";
		public string metaTileEffect = "";
		public string metaTileArt = "";
	}

	[Serializable]
	public sealed class OuterLoopSpreadSnapshot
	{
		public string kind;
		public string objectName;
		public bool flipped;
		public bool faceUp;
		public OuterLoopRect rect;
		public bool active;
		// MetaCardFaceView face-up copy (upgrade tiles and fixed-unlock tiles); empty for card spreads.
		public bool metaFacePresent;
		public string metaTileName = "";
		public string metaTileCaption = "";
		public string metaTileEffect = "";
		public string metaTileArt = "";
	}

	[Serializable]
	public sealed class OuterLoopSellSnapshot
	{
		public string group;
		public int index;
		public string typeId;
		public bool hasPriceButton;
		public bool disabled;
		public bool inputSuppressed;
		public string priceText;
		public bool enlarged;
	}

	/// <summary>Read-only snapshot of the live settle page; plain serializable data for the window and probes.</summary>
	[Serializable]
	public sealed class OuterLoopUiSnapshot
	{
		public int frame;
		public float unscaledTime;
		public bool modeActive;
		public bool stageOk;
		public bool panelShown;
		public bool endState;
		public bool forwardReady;
		public bool exitScheduled;
		public int currentPick;
		public int pickCount;
		public int firstPickIndex;
		public int games;
		public int spreadTotal;
		public int flipped;
		public string headerRaw = "";
		public string headerPlain = "";
		public bool headerActive;
		public string lvText = "";
		public float xpBar01;
		public float paintedXpFill01;
		public float xpTrackWidth;
		public bool xpCapEnabled;
		public bool xpBodyEnabled;
		public bool entryAnimRunning;
		public int entryCrossed;
		public string leaveButtonLabel = "";
		public string leaveRestLabel = "";
		public bool leaveButtonDisabled;
		public bool leaveButtonInputSuppressed;
		public bool confirmButtonActive;
		public string confirmButtonLabel = "";
		public bool confirmButtonDisabled;
		public int confirmButtonMaxSortingOrder;
		public bool leavePointerOver;
		public Vector3 leaveVisualOffset;
		public bool revealDimVisible;
		public bool settleRerollUnlocked;
		public bool settleRerollButtonPresent;
		public bool settleRerollButtonActive;
		public bool settleRerollButtonDisabled;
		public string settleRerollButtonLabel = "";
		public Vector3 settleRerollButtonLocalPos;
		public Vector3 settleRerollButtonWorldPos;
		public bool settleRerollSpacingValid;
		// Stage-local X gap: counter used label's left edge minus the reroll face's right edge.
		public float settleRerollButtonRightToCounterLeft;
		public bool settleRerollUsed;
		public bool allClaimed;
		public string offerRowOpenId = "";
		public string offerRowBaseOpenId = "";
		public int rowRevision;
		public int offerRowWidth;
		public bool dimActive;
		public bool shopPanelActive;
		public bool deckPanelActive;
		public bool upgradesPanelActive;
		public bool rerollVisible;
		public bool rerollActive;
		public bool deckHeaderActive;
		public bool upgradesHeaderActive;
		public bool deckCounterActive;
		public bool upgradeCounterActive;
		public string deckHeaderText = "";
		public string upgradeHeaderText = "";
		public string deckCounterText = "";
		public string upgradeCounterText = "";
		public int shopBoardCount;
		public int shopPhysCount;
		public int playerPhysCount;
		public int deckSlotFrameCount;
		public int utilityPhysCount;
		public int utilitySlotFrameCount;
		public int deckSlotRowCount;
		public int utilitySlotRowCount;
		public int utilityPanelMaxSlots;
		public int deckSize;
		public int maxDeckSize;
		public int upgradeCap;
		public int maxUpgradeSlots;
		public int purse;
		public int hp;
		public int hpMax;
		public int concludedRuns;
		public int sessionNum;
		public bool isRunEnded;
		public bool pendingSettlement;
		public bool pendingSettlementAllClaimed;
		public int pendingFixedUnlockRemaining;
		public string currentPhase = "";
		public bool resultAdvancePresent;
		public bool resultAdvanceArmed;
		public int ownedCount;
		public int progressPicksGranted;
		public float careerXp;
		public float scrollOffsetY;
		public float scrollMinY;
		public float scrollMaxY;
		public int playerCardsOnScreen;
		public bool shopInputGateBlocked;
		public List<OuterLoopPackSnapshot> packs = new List<OuterLoopPackSnapshot>();
		public List<OuterLoopSpreadSnapshot> spread = new List<OuterLoopSpreadSnapshot>();
		public List<OuterLoopNamedRect> rects = new List<OuterLoopNamedRect>();
		public List<OuterLoopSellSnapshot> sells = new List<OuterLoopSellSnapshot>();
		public List<string> deckTypeIds = new List<string>();
		public List<string> utilityTypeIds = new List<string>();
		public string selfPickDeckState = "";
		public string selfPickUpgradeState = "";
		public bool selfPickDeckIncludesRare;
		public string selfPickDeckStarText = "";
		public string selfPickUpgradeStarText = "";
		public bool selfPickDeckStarActive;
		public bool selfPickUpgradeStarActive;
		public bool selfPickDeckButtonActive;
		public bool selfPickUpgradeButtonActive;
		public string selfPickDeckButtonLabel = "";
		public string selfPickUpgradeButtonLabel = "";
		public bool selfPickBuyRerollBlocked;
		public bool selfPickHasSelectableDeckPool;
		public bool selfPickHasSelectableUpgradePool;
		public bool selfPickFlyingCardPresent;
		public bool selfPickCompendiumOpen;
		public string selfPickCompendiumHeader = "";
		public bool selfPickCompendiumShowFilters;
		public bool selfPickCompendiumSelectVisible;
		public int selfPickCompendiumViewCount;
		public int selfPickCompendiumLockedCount;
		public int selfPickCompendiumUnlockedCount;
		public int selfPickPendingGiftsCount;
		public string selfPickDeckGiftId = "";
		public string selfPickUpgradeGiftId = "";
		public bool selfPickDeckGiftGranted;
		public bool selfPickUpgradeGiftGranted;

		public OuterLoopNamedRect FindRect(string name)
		{
			for (int i = 0; i < rects.Count; i++)
				if (rects[i].name == name) return rects[i];
			return null;
		}

		public OuterLoopRect Rect(string name)
		{
			OuterLoopNamedRect found = FindRect(name);
			return found != null && found.rect != null ? found.rect : OuterLoopRect.Invalid();
		}

		public string ToJson()
		{
			return JsonUtility.ToJson(this, true);
		}

		public string ToSummary()
		{
			var sb = new StringBuilder();
			sb.AppendLine("frame=" + frame + " modeActive=" + modeActive + " stageOk=" + stageOk + " panelShown=" + panelShown
				+ " pick=" + currentPick + "/" + pickCount + " endState=" + endState + " forwardReady=" + forwardReady
				+ " phase=" + currentPhase + " pendingSettlement=" + pendingSettlement
				+ " resultButton=" + (resultAdvancePresent ? (resultAdvanceArmed ? "armed" : "wait") : "none"));
			sb.AppendLine("header=[" + headerPlain + "] lv=[" + lvText + "] xp=" + xpBar01.ToString("0.###")
				+ " paintXp=" + paintedXpFill01.ToString("0.###") + (xpCapEnabled || xpBodyEnabled ? "" : "(hidden)")
				+ " entryAnim=" + (entryAnimRunning ? "on" : "off") + " m=" + entryCrossed
				+ " leave=[" + leaveButtonLabel + "] disabled=" + leaveButtonDisabled);
			sb.AppendLine("packs=" + packs.Count + " spread=" + spreadTotal + " flipped=" + flipped
				+ " shopBoard=" + shopBoardCount + " shopPhys=" + shopPhysCount + " playerPhys=" + playerPhysCount
				+ " deckSlots=" + deckSlotFrameCount + " utilityPhys=" + utilityPhysCount + " utilitySlots=" + utilitySlotFrameCount);
			sb.AppendLine("deckSize=" + deckSize + "/" + maxDeckSize + " upgradeCap=" + upgradeCap + "/" + maxUpgradeSlots
				+ " panelMax=" + utilityPanelMaxSlots + " deckCounter=[" + deckCounterText + "] upgradeCounter=[" + upgradeCounterText + "]");
			sb.AppendLine("purse=" + purse + " hp=" + hp + "/" + hpMax + " concludedRuns=" + concludedRuns + " isRunEnded=" + isRunEnded
				+ " scroll=" + scrollOffsetY.ToString("0.###") + " min=" + scrollMinY.ToString("0.###") + " max=" + scrollMaxY.ToString("0.###")
				+ " deckOnScreen=" + playerCardsOnScreen);
			sb.AppendLine("settleReroll unlocked=" + settleRerollUnlocked + " present=" + settleRerollButtonPresent
				+ " active=" + settleRerollButtonActive + " disabled=" + settleRerollButtonDisabled
				+ " label=[" + settleRerollButtonLabel + "] used=" + settleRerollUsed
				+ " gap=" + (settleRerollSpacingValid ? settleRerollButtonRightToCounterLeft.ToString("0.###") : "n/a")
				+ " local=" + settleRerollButtonLocalPos.x.ToString("0.###") + "," + settleRerollButtonLocalPos.y.ToString("0.###"));
			sb.AppendLine("row open=" + offerRowOpenId + " base=" + offerRowBaseOpenId + " rev=" + rowRevision
				+ " width=" + offerRowWidth + " allClaimed=" + allClaimed + " revealDim=" + revealDimVisible);
			sb.AppendLine("selfPick: deck=" + selfPickDeckState + " upg=" + selfPickUpgradeState
				+ " incR=" + selfPickDeckIncludesRare + " star=[" + selfPickDeckStarText + "/" + selfPickUpgradeStarText + "]"
				+ " starAct=" + selfPickDeckStarActive + "/" + selfPickUpgradeStarActive
				+ " btnAct=" + selfPickDeckButtonActive + "/" + selfPickUpgradeButtonActive
				+ " lock=" + selfPickBuyRerollBlocked + " selPool=" + selfPickHasSelectableDeckPool + "/" + selfPickHasSelectableUpgradePool
				+ " fly=" + selfPickFlyingCardPresent + " comp=" + selfPickCompendiumOpen
				+ " views=" + selfPickCompendiumViewCount + "(u" + selfPickCompendiumUnlockedCount + "/l" + selfPickCompendiumLockedCount + ")"
				+ " gifts=" + selfPickPendingGiftsCount + " giftIds=[" + selfPickDeckGiftId + "/" + selfPickUpgradeGiftId + "]");
			return sb.ToString();
		}
	}

	/// <summary>
	/// The ONE reflection/geometry adapter for the settle page. Reads the rendered scene (world
	/// bounds from live renderers), not Layout defaults. A missing member throws so probes fail loud.
	/// </summary>
	public static class OuterLoopUiSnapshotReader
	{
		/// <summary>
		/// Measures the rendered cap/body width against the track width (not the static career value),
		/// so live animation frames and zero-fill hidden states are visible in the snapshot.
		/// </summary>
		public static float MeasurePaintedXpFill01(SpriteRenderer cap, SpriteRenderer body, float trackLeft, float trackWidth)
		{
			if (trackWidth <= 0f) return 0f;
			float leftEdge = trackLeft;
			float rightEdge = trackLeft;
			bool any = false;
			if (cap != null && cap.enabled)
			{
				float capW = cap.size.x;
				float capLeft = cap.transform.localPosition.x - capW * 0.5f;
				leftEdge = capLeft;
				rightEdge = capLeft + capW;
				any = true;
			}
			if (body != null && body.enabled && body.sprite != null)
			{
				float bodyW = body.sprite.bounds.size.x * body.transform.localScale.x;
				float bodyLeft = body.transform.localPosition.x - bodyW * 0.5f;
				if (!any)
				{
					leftEdge = bodyLeft;
					rightEdge = bodyLeft + bodyW;
				}
				else
				{
					leftEdge = Mathf.Min(leftEdge, bodyLeft);
					rightEdge = Mathf.Max(rightEdge, bodyLeft + bodyW);
				}
				any = true;
			}
			return any ? Mathf.Clamp01(Mathf.Max(0f, rightEdge - leftEdge) / trackWidth) : 0f;
		}

		private static int PendingFixedUnlockCount(MetaSettleSession session, MetaProgress progress)
		{
			if (session == null || session.FixedUnlockIds == null) return 0;
			int count = 0;
			var seen = new HashSet<string>();
			for (int i = 0; i < session.FixedUnlockIds.Count; i++)
			{
				string id = session.FixedUnlockIds[i];
				if (string.IsNullOrEmpty(id) || !seen.Add(id) || !MetaFixedUnlockCatalog.IsKnown(id)) continue;
				if (progress != null && progress.fixedUnlocks.Contains(id)) continue;
				count++;
			}
			return count;
		}

		public static OuterLoopUiSnapshot Capture()
		{
			var s = new OuterLoopUiSnapshot
			{
				frame = Time.frameCount,
				unscaledTime = Time.unscaledTime,
				shopInputGateBlocked = ShopInputGate.Blocked
			};
			Camera cam = Camera.main;
			ShopManager shop = ShopManager.me;
			ShopUXManager ux = ShopUXManager.Instance;
			PhaseManager phase = UnityEngine.Object.FindFirstObjectByType<PhaseManager>(FindObjectsInactive.Include);
			MetaProgress progress = MetaProgressStore.Current;

			if (progress != null)
			{
				s.ownedCount = progress.owned.Count;
				s.progressPicksGranted = progress.picksGranted;
				s.careerXp = progress.careerXp;
			}
			MetaSettleSession pendingSession = MetaProgressStore.PendingSettlement;
			s.pendingSettlement = pendingSession != null;
			s.pendingSettlementAllClaimed = pendingSession != null && pendingSession.AllClaimed;
			s.pendingFixedUnlockRemaining = PendingFixedUnlockCount(pendingSession, progress);

			if (phase != null)
			{
				s.isRunEnded = phase.IsRunEnded;
				s.concludedRuns = phase.ConcludedRuns;
				s.sessionNum = phase.sessionNum != null ? phase.sessionNum.value : 0;
				s.purse = phase.purseRef != null ? phase.purseRef.value : 0;
				s.currentPhase = phase.currentGamePhaseRef != null ? phase.currentGamePhaseRef.Value().ToString() : "";
				ResultAdvanceButton advance = OuterLoopPlayReflection.GetField<ResultAdvanceButton>(phase, "_advanceButton");
				s.resultAdvancePresent = advance != null && advance.gameObject.activeInHierarchy;
				s.resultAdvanceArmed = s.resultAdvancePresent && advance.IsArmed;
				if (phase.playerStatusRef != null)
				{
					s.hp = phase.playerStatusRef.hp;
					s.hpMax = phase.playerStatusRef.hpMax;
				}
				if (ShopSettleMode.Me != null && phase.metaConfig != null && progress != null)
					s.xpBar01 = ShopSettleMode.XpBar01(progress, phase.metaConfig);
			}

			if (shop != null)
			{
				s.shopBoardCount = shop.currentShopItemDeckRef != null && shop.currentShopItemDeckRef.deck != null
					? shop.currentShopItemDeckRef.deck.Count : 0;
				s.deckSize = shop.deckSize != null ? shop.deckSize.value : 0;
				s.maxDeckSize = shop.maxDeckSize != null ? shop.maxDeckSize.value : 0;
				s.upgradeCap = shop.upgradeCap != null ? shop.upgradeCap.value : 0;
				s.maxUpgradeSlots = shop.maxUpgradeSlots != null ? shop.maxUpgradeSlots.value : 0;
				if (shop.playerDeckRef != null && shop.playerDeckRef.deck != null)
				{
					for (int i = 0; i < shop.playerDeckRef.deck.Count; i++)
					{
						GameObject go = shop.playerDeckRef.deck[i];
						CardScript cs = go != null ? go.GetComponent<CardScript>() : null;
						s.deckTypeIds.Add(cs != null ? cs.cardTypeID : "null");
					}
				}
			}

			if (ux != null)
			{
				s.shopPhysCount = ux.SpawnedShopCards.Count;
				s.playerPhysCount = ux.SpawnedPlayerCards.Count;
				s.deckSlotFrameCount = ux.SpawnedEmptySlots.Count;
				s.utilityPhysCount = ux.SpawnedUtilityCards.Count;
				s.utilitySlotFrameCount = ux.SpawnedUtilitySlots.Count;
				s.deckSlotRowCount = CountRows(ux.SpawnedEmptySlots);
				s.utilitySlotRowCount = CountRows(ux.SpawnedUtilitySlots);
				s.utilityPanelMaxSlots = ux.utilityPanelMaxSlots;
				s.scrollOffsetY = ux.CameraScrollOffsetY;
				s.scrollMaxY = ux.cameraMaxY;
				s.scrollMinY = (float)OuterLoopPlayReflection.Call(ux, "ComputeDynamicMinY");
				for (int i = 0; i < ux.SpawnedPlayerCards.Count; i++)
					if (IsOnScreen(ux.SpawnedPlayerCards[i], cam)) s.playerCardsOnScreen++;
				for (int i = 0; i < ux.SpawnedUtilityCards.Count; i++)
				{
					CardPhysObjScript phys = ux.SpawnedUtilityCards[i] != null
						? ux.SpawnedUtilityCards[i].GetComponent<CardPhysObjScript>() : null;
					CardScript cs = phys != null ? phys.cardImRepresenting : null;
					if (cs != null) s.utilityTypeIds.Add(cs.cardTypeID);
				}
				AddSells(s, "deck", ux.SpawnedPlayerCards);
				AddSells(s, "upgrades", ux.SpawnedUtilityCards);

				TextMeshPro deckStar = OuterLoopPlayReflection.GetField<TextMeshPro>(ux, "_selfPickDeckStar");
				TextMeshPro upStar = OuterLoopPlayReflection.GetField<TextMeshPro>(ux, "_selfPickUpgradeStar");
				GameObject deckBtnRoot = OuterLoopPlayReflection.GetField<GameObject>(ux, "_selfPickDeckButtonRoot");
				GameObject upBtnRoot = OuterLoopPlayReflection.GetField<GameObject>(ux, "_selfPickUpgradeButtonRoot");
				PhysButton deckBtn = OuterLoopPlayReflection.GetField<PhysButton>(ux, "_selfPickDeckButton");
				PhysButton upBtn = OuterLoopPlayReflection.GetField<PhysButton>(ux, "_selfPickUpgradeButton");
				s.selfPickDeckStarActive = deckStar != null && deckStar.gameObject.activeInHierarchy;
				s.selfPickUpgradeStarActive = upStar != null && upStar.gameObject.activeInHierarchy;
				s.selfPickDeckButtonActive = deckBtnRoot != null && deckBtnRoot.activeInHierarchy;
				s.selfPickUpgradeButtonActive = upBtnRoot != null && upBtnRoot.activeInHierarchy;
				if (deckBtn != null && deckBtn.label != null) s.selfPickDeckButtonLabel = deckBtn.label.text;
				if (upBtn != null && upBtn.label != null) s.selfPickUpgradeButtonLabel = upBtn.label.text;
				s.selfPickFlyingCardPresent = OuterLoopPlayReflection.GetField<GameObject>(ux, "_selfPickFlyingCard") != null;
			}

			s.selfPickDeckState = ShopSelfPickService.GetState(ShopSelfPickTrack.Deck).ToString();
			s.selfPickUpgradeState = ShopSelfPickService.GetState(ShopSelfPickTrack.Upgrade).ToString();
			s.selfPickDeckIncludesRare = ShopSelfPickService.DeckIncludesRare;
			s.selfPickDeckStarText = ShopSelfPickService.StarTextFor(ShopSelfPickTrack.Deck);
			s.selfPickUpgradeStarText = ShopSelfPickService.StarTextFor(ShopSelfPickTrack.Upgrade);
			s.selfPickBuyRerollBlocked = ShopSelfPickService.IsBuyOrRerollBlocked;
			s.selfPickHasSelectableDeckPool = ShopSelfPickService.HasSelectablePool(ShopSelfPickTrack.Deck);
			s.selfPickHasSelectableUpgradePool = ShopSelfPickService.HasSelectablePool(ShopSelfPickTrack.Upgrade);

			PauseMenu pm = PauseMenu.Instance;
			if (pm != null)
			{
				CompendiumPage page = pm.CompendiumPage;
				s.selfPickCompendiumOpen = pm.IsSelfPickCompendiumOpen;
				if (page != null)
				{
					s.selfPickCompendiumHeader = page.SelfPickHeaderText ?? "";
					s.selfPickCompendiumShowFilters = page.SelfPickShowTagFilters;
					s.selfPickCompendiumSelectVisible = page.SelfPickSelectButton != null
						&& page.SelfPickSelectButton.gameObject.activeInHierarchy;
					s.selfPickCompendiumViewCount = page.Views != null ? page.Views.Count : 0;
					if (page.Views != null)
					{
						for (int i = 0; i < page.Views.Count; i++)
						{
							CompendiumCardView v = page.Views[i];
							if (v == null || v.Entry == null) continue;
							if (v.Entry.IsUnlocked) s.selfPickCompendiumUnlockedCount++;
							else s.selfPickCompendiumLockedCount++;
						}
					}
				}
			}

			MetaSettleSession selfPickSession = MetaProgressStore.PendingSettlement;
			if (selfPickSession != null)
			{
				s.selfPickDeckGiftId = selfPickSession.SelfPickDeckGiftId ?? "";
				s.selfPickUpgradeGiftId = selfPickSession.SelfPickUpgradeGiftId ?? "";
				s.selfPickDeckGiftGranted = selfPickSession.SelfPickDeckGiftGranted;
				s.selfPickUpgradeGiftGranted = selfPickSession.SelfPickUpgradeGiftGranted;
				s.selfPickPendingGiftsCount = ShopSelfPickService.PendingGifts(selfPickSession).Count;
			}

			ShopSectionPanels panels = ShopSectionPanels.Instance;
			if (panels != null)
			{
				SpriteRenderer shopPanel = OuterLoopPlayReflection.GetField<SpriteRenderer>(panels, "_shopPanel");
				SpriteRenderer deckPanel = OuterLoopPlayReflection.GetField<SpriteRenderer>(panels, "_deckPanel");
				SpriteRenderer upgradesPanel = OuterLoopPlayReflection.GetField<SpriteRenderer>(panels, "_upgradesPanel");
				TextMeshPro shopHeader = OuterLoopPlayReflection.GetField<TextMeshPro>(panels, "_shopHeader");
				TextMeshPro deckHeader = OuterLoopPlayReflection.GetField<TextMeshPro>(panels, "_deckHeader");
				TextMeshPro upgradesHeader = OuterLoopPlayReflection.GetField<TextMeshPro>(panels, "_upgradesHeader");
				TextMeshPro deckUsed = OuterLoopPlayReflection.GetField<TextMeshPro>(panels, "_deckCounterUsed");
				TextMeshPro deckTotal = OuterLoopPlayReflection.GetField<TextMeshPro>(panels, "_deckCounterTotal");
				TextMeshPro upUsed = OuterLoopPlayReflection.GetField<TextMeshPro>(panels, "_upgradeCounterUsed");
				TextMeshPro upTotal = OuterLoopPlayReflection.GetField<TextMeshPro>(panels, "_upgradeCounterTotal");
				PhysButton reroll = OuterLoopPlayReflection.GetField<PhysButton>(panels, "_rerollButton");

				AddRect(s, "ShopPanel", shopPanel != null ? shopPanel.gameObject : null, cam);
				AddRect(s, "DeckPanel", deckPanel != null ? deckPanel.gameObject : null, cam);
				AddRect(s, "UpgradesPanel", upgradesPanel != null ? upgradesPanel.gameObject : null, cam);
				AddRect(s, "ShopHeader", shopHeader != null ? shopHeader.gameObject : null, cam);
				AddRect(s, "DeckHeader", deckHeader != null ? deckHeader.gameObject : null, cam);
				AddRect(s, "UpgradesHeader", upgradesHeader != null ? upgradesHeader.gameObject : null, cam);
				AddRect(s, "DeckCounterUsed", deckUsed != null ? deckUsed.gameObject : null, cam);
				AddRect(s, "DeckCounterTotal", deckTotal != null ? deckTotal.gameObject : null, cam);
				AddRect(s, "UpgradeCounterUsed", upUsed != null ? upUsed.gameObject : null, cam);
				AddRect(s, "UpgradeCounterTotal", upTotal != null ? upTotal.gameObject : null, cam);
				AddRect(s, "RerollButton", reroll != null ? reroll.gameObject : null, cam);

				s.shopPanelActive = shopPanel != null && shopPanel.gameObject.activeInHierarchy;
				s.deckPanelActive = deckPanel != null && deckPanel.gameObject.activeInHierarchy;
				s.upgradesPanelActive = upgradesPanel != null && upgradesPanel.gameObject.activeInHierarchy;
				s.rerollVisible = reroll != null && reroll.gameObject.activeInHierarchy;
				s.rerollActive = s.rerollVisible && !reroll.IsDisabled;
				s.deckHeaderActive = deckHeader != null && deckHeader.gameObject.activeInHierarchy;
				s.upgradesHeaderActive = upgradesHeader != null && upgradesHeader.gameObject.activeInHierarchy;
				s.deckCounterActive = deckUsed != null && deckUsed.gameObject.activeInHierarchy;
				s.upgradeCounterActive = upUsed != null && upUsed.gameObject.activeInHierarchy;
				s.deckHeaderText = deckHeader != null ? deckHeader.text : "";
				s.upgradeHeaderText = upgradesHeader != null ? upgradesHeader.text : "";
				s.deckCounterText = (deckUsed != null ? deckUsed.text : "") + (deckTotal != null ? deckTotal.text : "");
				s.upgradeCounterText = (upUsed != null ? upUsed.text : "") + (upTotal != null ? upTotal.text : "");
			}

			PhysButton leave = ShopChrome.FindLeaveShopButton();
			if (leave != null)
			{
				s.leaveButtonLabel = leave.label != null ? leave.label.text : "";
				s.leaveButtonDisabled = leave.IsDisabled;
				s.leaveButtonInputSuppressed = leave.IsInputSuppressed;
				s.leavePointerOver = leave.IsPointerOver;
				Transform visual = OuterLoopPlayReflection.GetField<Transform>(leave, "_visualGroup");
				if (visual != null) s.leaveVisualOffset = visual.localPosition;
				AddRect(s, "LeaveButton", leave.gameObject, cam);
			}

			ShopSettleMode mode = ShopSettleMode.Me;
			if (mode != null)
			{
				s.modeActive = ShopSettleMode.Active;
				s.stageOk = OuterLoopPlayReflection.GetField<bool>(mode, "_stageOk");
				s.panelShown = OuterLoopPlayReflection.GetField<bool>(mode, "_panelShown");
				s.entryAnimRunning = OuterLoopPlayReflection.GetField<bool>(mode, "_entryAnimRunning");
				s.entryCrossed = OuterLoopPlayReflection.GetField<int>(mode, "_entryCrossed");
				SpriteRenderer xpCap = OuterLoopPlayReflection.GetField<SpriteRenderer>(mode, "_xpCap");
				SpriteRenderer xpBody = OuterLoopPlayReflection.GetField<SpriteRenderer>(mode, "_xpBody");
				s.xpTrackWidth = OuterLoopPlayReflection.GetField<float>(mode, "_xpTrackW");
				s.xpCapEnabled = xpCap != null && xpCap.enabled;
				s.xpBodyEnabled = xpBody != null && xpBody.enabled;
				s.paintedXpFill01 = MeasurePaintedXpFill01(xpCap, xpBody,
					OuterLoopPlayReflection.GetField<float>(mode, "_xpTrackLeft"), s.xpTrackWidth);
				s.endState = OuterLoopPlayReflection.GetField<bool>(mode, "_endState");
				s.forwardReady = OuterLoopPlayReflection.GetField<bool>(mode, "_forwardReady");
				s.exitScheduled = OuterLoopPlayReflection.GetField<bool>(mode, "_exitScheduled");
				s.spreadTotal = OuterLoopPlayReflection.GetField<int>(mode, "_spreadTotal");
				s.flipped = OuterLoopPlayReflection.GetField<int>(mode, "_flipped");
				PhysButton confirm = OuterLoopPlayReflection.GetField<PhysButton>(mode, "_confirmButton");
				s.confirmButtonActive = confirm != null && confirm.gameObject.activeInHierarchy;
				s.confirmButtonLabel = confirm != null && confirm.label != null ? confirm.label.text : "";
				s.confirmButtonDisabled = confirm == null || confirm.IsDisabled;
				if (confirm != null)
				{
					foreach (Renderer r in confirm.GetComponentsInChildren<Renderer>(true))
						if (r != null && r.sortingOrder > s.confirmButtonMaxSortingOrder)
							s.confirmButtonMaxSortingOrder = r.sortingOrder;
					AddRect(s, "ConfirmButton", confirm.gameObject, cam);
				}
				MetaSettleSession session = OuterLoopPlayReflection.GetField<MetaSettleSession>(mode, "_session");
				if (session != null)
				{
					s.currentPick = session.CurrentPick;
					s.pickCount = session.Picks.Count;
					s.firstPickIndex = session.FirstPickIndex;
					s.games = session.Games;
					s.settleRerollUsed = session.SettleRerollUsed;
					s.allClaimed = session.AllClaimed;
					s.offerRowOpenId = session.OpenId ?? "";
					s.offerRowBaseOpenId = session.BaseOpenId ?? "";
					s.rowRevision = session.RowRevision;
					if (session.Picks != null && session.CurrentPick >= 0 && session.CurrentPick < session.Picks.Count
						&& session.Picks[session.CurrentPick].Row != null)
						s.offerRowWidth = session.Picks[session.CurrentPick].Row.Count;
				}

				Transform stage = OuterLoopPlayReflection.GetField<Transform>(mode, "_stage");
				TextMeshPro header = OuterLoopPlayReflection.GetField<TextMeshPro>(mode, "_header");
				TextMeshPro headerUsed = OuterLoopPlayReflection.GetField<TextMeshPro>(mode, "_headerCounterUsed");
				TextMeshPro headerTotal = OuterLoopPlayReflection.GetField<TextMeshPro>(mode, "_headerCounterTotal");
				s.headerActive = header != null && header.gameObject.activeInHierarchy;
				if (header != null)
				{
					bool countersOn = s.headerActive && headerUsed != null && headerTotal != null
						&& headerUsed.gameObject.activeInHierarchy && headerTotal.gameObject.activeInHierarchy;
					string plain = ComposeHeaderPlain(StripTags(header.text),
						countersOn ? StripTags(headerUsed.text) : "", countersOn ? StripTags(headerTotal.text) : "");
					s.headerRaw = plain;
					s.headerPlain = plain;
					AddRect(s, "PackHeader", header.gameObject, cam);
				}
				SpriteRenderer packPanel = OuterLoopPlayReflection.GetField<SpriteRenderer>(mode, "_packPanel");
				AddRect(s, "PackPanel", packPanel != null ? packPanel.gameObject : null, cam);
				s.revealDimVisible = OuterLoopPlayReflection.GetField<bool>(mode, "_revealDimVisible");
				s.settleRerollUnlocked = MetaFixedUnlockCatalog.IsActive(MetaFixedUnlockCatalog.SettleRerollId,
					progress != null ? progress.fixedUnlocks : null);
				PhysButton settleReroll = OuterLoopPlayReflection.GetField<PhysButton>(mode, "_settleRerollButton");
				TMP_Text settleRerollLabel = OuterLoopPlayReflection.GetField<TMP_Text>(mode, "_settleRerollLabel");
				s.settleRerollButtonPresent = stage != null && FindChild(stage, "SettleRerollButton") != null;
				s.settleRerollButtonActive = settleReroll != null && settleReroll.gameObject.activeInHierarchy;
				s.settleRerollButtonDisabled = settleReroll != null && settleReroll.IsDisabled;
				s.settleRerollButtonLabel = settleRerollLabel != null ? StripTags(settleRerollLabel.text) : "";
				if (settleReroll != null)
				{
					Transform buttonTransform = settleReroll.transform;
					Vector3 buttonWorld = buttonTransform.position;
					Vector3 buttonLocal = stage != null ? stage.InverseTransformPoint(buttonWorld) : buttonTransform.localPosition;
					s.settleRerollButtonWorldPos = buttonWorld;
					s.settleRerollButtonLocalPos = buttonLocal;
					AddRect(s, "SettleRerollButton", settleReroll.gameObject, cam);
					Vector2 faceSize = OuterLoopPlayReflection.GetField<Vector2>(mode, "_settleRerollFaceSize");
					if (headerUsed != null && headerUsed.gameObject.activeInHierarchy)
					{
						headerUsed.ForceMeshUpdate();
						Vector3 counterWorld = headerUsed.transform.position;
						Vector3 counterLocal = stage != null ? stage.InverseTransformPoint(counterWorld) : headerUsed.transform.localPosition;
						s.settleRerollButtonRightToCounterLeft = SettleRerollRightToCounterLeft(
							buttonLocal, faceSize, counterLocal, headerUsed.renderedWidth);
						s.settleRerollSpacingValid = true;
					}
				}
				HudChip lv = OuterLoopPlayReflection.GetField<HudChip>(mode, "_lvChip");
				if (lv != null)
				{
					TMP_Text label = lv.GetComponentInChildren<TMP_Text>(true);
					s.lvText = label != null ? label.text : "";
					AddRect(s, "LvChip", lv.gameObject, cam);
				}
				if (stage != null)
				{
					AddRect(s, "XpTrack", FindChild(stage, "XpTrack"), cam);
					AddRect(s, "XpCap", FindChild(stage, "XpCap"), cam);
					GameObject dim = FindChild(stage, "Dim");
					s.dimActive = dim != null && dim.activeInHierarchy;
				}

				List<PhysButton> packButtons = OuterLoopPlayReflection.GetField<List<PhysButton>>(mode, "_packButtons");
				List<TextMeshPro> packLabels = OuterLoopPlayReflection.GetField<List<TextMeshPro>>(mode, "_packLabels");
				List<string> packNames = OuterLoopPlayReflection.GetField<List<string>>(mode, "_packNames");
				if (packButtons != null)
				{
					for (int i = 0; i < packButtons.Count; i++)
					{
						PhysButton button = packButtons[i];
						TextMeshPro label = packLabels != null && i < packLabels.Count ? packLabels[i] : null;
						GameObject pack = stage != null ? FindChild(stage, "Pack" + i) : null;
						Transform face = pack != null ? pack.transform.Find("Visual/Face") : null;
						int offerKind = -1;
						string metaIds = "";
						if (session != null && session.Picks != null && session.CurrentPick >= 0 && session.CurrentPick < session.Picks.Count)
						{
							List<MetaOffer> row = session.Picks[session.CurrentPick].Row;
							if (row != null && i < row.Count && row[i] != null)
							{
								offerKind = (int)row[i].Kind;
								if (row[i].MetaIds != null) metaIds = string.Join("|", row[i].MetaIds);
							}
						}
						MetaCardFaceView packFace = pack != null ? pack.GetComponentInChildren<MetaCardFaceView>(true) : null;
						string packTileName, packTileCaption, packTileEffect, packTileArt;
						ReadMetaFace(packFace, out packTileName, out packTileCaption, out packTileEffect, out packTileArt);
						var packs = new OuterLoopPackSnapshot
						{
							restLabel = packNames != null && i < packNames.Count ? packNames[i] : "",
							currentLabel = label != null ? label.text : "",
							hoverText = button != null ? button.hoverText : "",
							buttonRect = RectOf(button != null ? button.gameObject : null),
							labelRect = RectOf(label != null ? label.gameObject : null),
							// faceRect includes the peeking card backs; authoredFaceRect isolates the
							// actual face for size and grid checks (a stack grows the union by design).
							faceRect = RectOf(pack),
							authoredFaceRect = RectOf(face != null ? face.gameObject : null),
							offerKind = offerKind,
							metaIds = metaIds,
							metaFacePresent = packFace != null,
							metaTileName = packTileName,
							metaTileCaption = packTileCaption,
							metaTileEffect = packTileEffect,
							metaTileArt = packTileArt
						};
						s.packs.Add(packs);
						AddRect(s, "PackFace[" + i + "]", GetByPath(stage, "Pack" + i), cam);
						AddRect(s, "PackLabel[" + i + "]", label != null ? label.gameObject : null, cam);
					}
				}

				List<GameObject> cards = OuterLoopPlayReflection.GetField<List<GameObject>>(mode, "_cards");
				List<GameObject> tiles = OuterLoopPlayReflection.GetField<List<GameObject>>(mode, "_tiles");
				AddSpread(s, "card", cards, cam);
				AddSpread(s, "tile", tiles, cam);
			}

			if (mode == null || !s.modeActive)
			{
				// After Exit() the stage is destroyed. Do not leave stale names claiming a live stage.
				s.headerActive = false;
				s.headerRaw = "";
				s.headerPlain = "";
			}
			return s;
		}

		// Snapshot consumers (OLM-3b / probe logs) read the combined "卡包 2/3" form; compose it from
		// the three split header labels so the zero-padded counter labels keep their legacy readout.
		private static string ComposeHeaderPlain(string title, string usedRaw, string totalRaw)
		{
			if (string.IsNullOrEmpty(title)) return "";
			string usedDigits = (usedRaw ?? "").TrimEnd('/');
			string totalDigits = (totalRaw ?? "").Trim();
			int used;
			int total;
			if (int.TryParse(usedDigits, out used) && int.TryParse(totalDigits, out total))
				return title + " " + used + "/" + total;
			return title;
		}

		private static void AddSells(OuterLoopUiSnapshot s, string group, IReadOnlyList<GameObject> cards)
		{
			if (cards == null) return;
			for (int i = 0; i < cards.Count; i++)
			{
				GameObject go = cards[i];
				if (go == null) continue;
				ShopCardView view = go.GetComponent<ShopCardView>();
				PhysButton price = view != null ? OuterLoopPlayReflection.GetField<PhysButton>(view, "_priceButton") : null;
				CardPhysObjScript phys = go.GetComponent<CardPhysObjScript>();
				CardScript script = phys != null ? phys.cardImRepresenting : null;
				s.sells.Add(new OuterLoopSellSnapshot
				{
					group = group,
					index = i,
					typeId = script != null ? script.cardTypeID : "",
					hasPriceButton = price != null,
					disabled = price != null && price.IsDisabled,
					inputSuppressed = price != null && price.IsInputSuppressed,
					priceText = price != null && price.label != null ? price.label.text : "",
					enlarged = view != null && view.IsEnlarged
				});
			}
		}

		private static void AddSpread(OuterLoopUiSnapshot s, string kind, List<GameObject> list, Camera cam)
		{
			if (list == null) return;
			for (int i = 0; i < list.Count; i++)
			{
				GameObject go = list[i];
				if (go == null) continue;
				ShopSettleFlipCard flip = go.GetComponent<ShopSettleFlipCard>();
				CardPhysObjScript phys = go.GetComponent<CardPhysObjScript>();
				MetaCardFaceView metaView = go.GetComponentInChildren<MetaCardFaceView>(true);
				string tileName, tileCaption, tileEffect, tileArt;
				ReadMetaFace(metaView, out tileName, out tileCaption, out tileEffect, out tileArt);
				s.spread.Add(new OuterLoopSpreadSnapshot
				{
					kind = kind,
					objectName = go.name,
					flipped = flip != null && flip.Flipped,
					faceUp = phys != null && phys.isFaceUp,
					rect = RectOf(go),
					active = go.activeInHierarchy,
					metaFacePresent = metaView != null,
					metaTileName = tileName,
					metaTileCaption = tileCaption,
					metaTileEffect = tileEffect,
					metaTileArt = tileArt
				});
				AddRect(s, "Spread[" + kind + i + "]", go, cam);
			}
		}

		private static void AddRect(OuterLoopUiSnapshot s, string name, GameObject go, Camera cam)
		{
			if (go == null) return;
			s.rects.Add(new OuterLoopNamedRect
			{
				name = name,
				rect = RectOf(go),
				active = go.activeInHierarchy,
				onScreen = IsOnScreen(go, cam)
			});
		}

		private static GameObject FindChild(Transform parent, string name)
		{
			if (parent == null) return null;
			Transform child = parent.Find(name);
			return child != null ? child.gameObject : null;
		}

		/// <summary>
		/// Stage-local X gap from the reroll button face's right edge to the pack counter's left edge
		/// (both derived the same way ShopSettleMode.Reroll.cs lays the button out). Positive = clear
		/// space; negative = overlap.
		/// </summary>
		public static float SettleRerollRightToCounterLeft(Vector3 buttonLocalPos, Vector2 faceSize,
			Vector3 counterUsedLocalPos, float counterRenderedWidth)
		{
			float buttonRight = buttonLocalPos.x + faceSize.x * 0.5f;
			float counterLeft = counterUsedLocalPos.x - Mathf.Max(counterRenderedWidth, 0.5f);
			return counterLeft - buttonRight;
		}

		private static void ReadMetaFace(MetaCardFaceView view, out string tileName, out string tileCaption,
			out string tileEffect, out string tileArt)
		{
			tileName = "";
			tileCaption = "";
			tileEffect = "";
			tileArt = "";
			if (view == null) return;
			TMP_Text nameLabel = OuterLoopPlayReflection.GetField<TMP_Text>(view, "nameLabel");
			TMP_Text captionLabel = OuterLoopPlayReflection.GetField<TMP_Text>(view, "captionLabel");
			TMP_Text effectLabel = OuterLoopPlayReflection.GetField<TMP_Text>(view, "effectLabel");
			SpriteRenderer art = OuterLoopPlayReflection.GetField<SpriteRenderer>(view, "artRenderer");
			tileName = nameLabel != null ? nameLabel.text : "";
			tileCaption = captionLabel != null ? captionLabel.text : "";
			tileEffect = effectLabel != null ? effectLabel.text : "";
			tileArt = art != null && art.sprite != null ? art.sprite.name : "";
		}

		private static GameObject GetByPath(Transform parent, string name)
		{
			return FindChild(parent, name);
		}

		public static OuterLoopRect RectOf(GameObject go)
		{
			if (go == null) return OuterLoopRect.Invalid();
			Renderer[] renderers = go.GetComponentsInChildren<Renderer>(true);
			bool any = false;
			Bounds bounds = default(Bounds);
			for (int i = 0; i < renderers.Length; i++)
			{
				Renderer r = renderers[i];
				if (r == null || !r.enabled || !r.gameObject.activeInHierarchy) continue;
				if (!any)
				{
					bounds = r.bounds;
					any = true;
				}
				else
				{
					bounds.Encapsulate(r.bounds);
				}
			}
			return any ? OuterLoopRect.FromBounds(bounds) : OuterLoopRect.Invalid();
		}

		private static bool IsOnScreen(GameObject go, Camera cam)
		{
			if (go == null || cam == null || !go.activeInHierarchy) return false;
			Renderer[] renderers = go.GetComponentsInChildren<Renderer>(true);
			for (int i = 0; i < renderers.Length; i++)
			{
				Renderer r = renderers[i];
				if (r == null || !r.enabled || !r.gameObject.activeInHierarchy) continue;
				Bounds b = r.bounds;
				Vector3 p = cam.WorldToViewportPoint(b.center);
				if (p.z > 0f && p.x >= 0f && p.x <= 1f && p.y >= 0f && p.y <= 1f) return true;
			}
			return false;
		}

		private static int CountRows(IReadOnlyList<GameObject> objects)
		{
			if (objects == null) return 0;
			var rows = new HashSet<int>();
			for (int i = 0; i < objects.Count; i++)
			{
				if (objects[i] == null) continue;
				rows.Add(Mathf.RoundToInt(objects[i].transform.position.y * 10f));
			}
			return rows.Count;
		}

		private static string StripTags(string raw)
		{
			if (string.IsNullOrEmpty(raw)) return "";
			var sb = new StringBuilder(raw.Length);
			bool inTag = false;
			for (int i = 0; i < raw.Length; i++)
			{
				char c = raw[i];
				if (c == '<')
				{
					inTag = true;
					continue;
				}
				if (c == '>')
				{
					inTag = false;
					continue;
				}
				if (!inTag) sb.Append(c);
			}
			return sb.ToString();
		}
	}
}
