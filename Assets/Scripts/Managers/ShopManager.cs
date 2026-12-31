using System;
using System.Collections.Generic;
using DefaultNamespace.Managers;
using UnityEngine;
using Random = UnityEngine.Random;

public class ShopManager : MonoBehaviour
{
	#region singleton
	public static ShopManager me;
	private void Awake()
	{
		me = this;
		if (phaseManager == null) phaseManager = FindFirstObjectByType<PhaseManager>(FindObjectsInactive.Include);
	}
	#endregion

	[Serializable]
	public class SessionRarityWeightEntry
	{
		[Tooltip("This entry takes effect from this session number onward (inclusive).")]
		public int startSession;
		public ShopRarityWeightSO rarityWeightRef;
	}

	[Serializable]
	public class SessionBoardChanceEntry
	{
		[Tooltip("This entry takes effect from this session number onward (inclusive).")]
		public int startSession;
		[Tooltip("Chance percent (0-100) that a generated board is a utility board.")]
		public float utilityBoardChancePercent = 10f;
	}

	[Header("flow ref")]
	public GamePhaseSO gamePhaseRef;
	public IntSO sessionNum;
	[Tooltip("Run-shape owner (concluded runs / milestone ladders). Null keeps the legacy uncapped-by-tier slot formula.")]
	public PhaseManager phaseManager;

	[Header("player ref")]
	public DeckSO playerDeckRef;
	public IntSO deckSize;
	public IntSO maxDeckSize;
	[Tooltip("ON: copies sharing a cardTypeID take a single deck slot (first copy only) and stack in the shop display.")]
	public BoolSO duplicateCopiesShareSlotRef;
	public IntSO purse;

	public bool DuplicateCopiesShareSlot
	{
		get { return duplicateCopiesShareSlotRef != null && duplicateCopiesShareSlotRef.value; }
	}

	[Header("shop")]
	public DeckSO shopPoolRef;
	[Tooltip("Economy doc 11 hard rule: the board pool = ShopPoolRef INTERSECT unlocked. FLIP ON with the settle loop (plan E); off keeps the full pool so the pre-meta builds stay playable.")]
	public bool useUnlockedPool;
	public DeckSO currentShopItemDeckRef;
	public ShopRarityWeightSO rarityWeightRef;
	[Tooltip("Session-based rarity weight overrides. Matches the entry with the highest startSession <= current sessionNum. Falls back to rarityWeightRef if none match.")]
	public List<SessionRarityWeightEntry> sessionRarityWeights;
	[Range(1, 6)]
	public int shopItemAmount;
	public IntSO payCheck;
	public IntSO RerollPriceRef;
	[Tooltip("Each paid reroll in one shop visit adds this much to the next reroll price. Resets on shop entry.")]
	public int rerollPriceStep = 1;
	[Tooltip("Price for Common rarity cards, resolved from CardScript.rarity")]
	public IntSO CommonPriceRef;
	[Tooltip("Price for Uncommon rarity cards, resolved from CardScript.rarity")]
	public IntSO UncommonPriceRef;
	[Tooltip("Price for Rare rarity cards, resolved from CardScript.rarity")]
	public IntSO RarePriceRef;
	[Header("Rare Pity (plan-shop-rare-pity-2026-12-06)")]
	[Tooltip("Consecutive board generations without a rare offer before the next board forces one. 0 = off.")]
	public int rarePityAfterBoards = 8;
	[Tooltip("Added to the pity threshold for every board this run that offered a rare. 0 = fixed threshold.")]
	public int rarePityEscalationPerRareOffer = 2;
	private readonly RarePityCounter _rarePity = new RarePityCounter();

	[TextArea]
	[Tooltip("button prompts and other general info")]
	public string phaseInfo;
	public bool sellMode = false; // if it's not sell mode then its buy mode

	[Header("Utility Baseline Growth (plan v2)")]
	[Tooltip("Payday growth added per completed growth step.")]
	public int incomeGrowthPerStep = 2;
	[Min(1)]
	[Tooltip("Sessions per payday growth step. 1 = grow every session (legacy). A step lands at session N, 2N, ...")]
	public int sessionsPerIncomeStep = 1;
	[Tooltip("hpMax growth added per completed growth step, applied on top of hpMaxOg at shop entry.")]
	public int hpMaxGrowthPerStep = 2;
	[Min(1)]
	[Tooltip("Sessions per hpMax growth step.")]
	public int sessionsPerHpMaxStep = 1;
	[Tooltip("Deck size growth added per completed growth step, applied on top of deckSizeOg at shop entry.")]
	public int deckSizeGrowthPerStep = 1;
	[Min(1)]
	[Tooltip("Sessions per deck-size growth step.")]
	public int sessionsPerDeckSizeStep = 1;
	[Tooltip("Price of the first deck-slot purchase of a run; each prior purchase adds deckSlotPriceStep.")]
	public int deckSlotBasePrice = 4;
	[Tooltip("Price increase per already-made deck-slot purchase this run.")]
	public int deckSlotPriceStep = 2;
	[Tooltip("Run-persistent deck slot purchase counter (meter price + deckSize formula). Reset at run start.")]
	public IntSO deckSlotPurchasesRef;
	[Header("Upgrade-Slot Cap (plan-upgrade-slot-cap-2026-09-30)")]
	[Tooltip("Dynamic upgrade-slot cap (utility passive limit): base + growth per step + meter purchases, clamped to maxUpgradeSlots.")]
	public IntSO upgradeCap;
	[Tooltip("Static upgrade-slot ceiling. Mirrors maxDeckSize.")]
	public IntSO maxUpgradeSlots;
	[Tooltip("Upgrade cap growth added per completed growth step, applied on top of upgradeCap.valueOg at shop entry.")]
	public int upgradeCapGrowthPerStep = 1;
	[Min(1)]
	[Tooltip("Sessions per upgrade-cap growth step.")]
	public int sessionsPerUpgradeCapStep = 2;
	[Tooltip("Price of the first upgrade-slot purchase of a run; each prior purchase adds upgradeSlotPriceStep.")]
	public int upgradeSlotBasePrice = 4;
	[Tooltip("Price increase per already-made upgrade-slot purchase this run.")]
	public int upgradeSlotPriceStep = 2;
	[Tooltip("Run-persistent upgrade slot purchase counter (meter price + upgradeCap formula). Reset at run start.")]
	public IntSO upgradeSlotPurchasesRef;
	[Header("HP Max Meter (2026-12-05)")]
	[Tooltip("Run-persistent accumulated max-HP bonus from 增强 purchases (shop-entry formula + live value). Reset at run start.")]
	public IntSO hpMaxPurchaseBonusRef;
	[Header("Utility Board Split (plan v2)")]
	[Tooltip("True = legacy board-type split (combat vs utility board roll). False (default, 2026-09-11) = mixed pool: utility and combat cards share one pool, no board-type roll (utilityBoardSlotCount and sessionUtilityBoardChances dormant).")]
	public bool splitUtilityCombatBoards = false;
	[Tooltip("Session-based utility board chance (board split roll per generation). Matches the entry with the highest startSession <= current sessionNum. No match = pipeline built-in default (10%).")]
	public List<SessionBoardChanceEntry> sessionUtilityBoardChances = new List<SessionBoardChanceEntry>
	{
		new SessionBoardChanceEntry { startSession = 1, utilityBoardChancePercent = 10f },
		new SessionBoardChanceEntry { startSession = 3, utilityBoardChancePercent = 15f },
		new SessionBoardChanceEntry { startSession = 5, utilityBoardChancePercent = 20f },
	};
	[Tooltip("Generic offer slots on a utility board (before extraShopOptions). Combat boards keep using shopItemAmount.")]
	public int utilityBoardSlotCount = 3;
	private UtilityShopBonus.Bonus _utilityBonus;
	private int _freeRerollsUsedThisVisit;
	private int _paidRerollsThisVisit;
	private int _boardsGeneratedThisVisit;
	private bool _currentBoardIsUtility;
	private readonly Dictionary<CardScript, int> _boardDiscounts = new Dictionary<CardScript, int>();

	/// <summary>True when the most recently generated board is a utility board (shop UX visual marker reads this).</summary>
	public bool CurrentBoardIsUtility => _currentBoardIsUtility;

	/// <summary>
	/// Roll attempts/resolves of the most recently generated board (pipeline waves/extra
	/// slots/reserved + the board discounts appended by ApplyBoardDiscount). Read by the
	/// shop UX roll feedback at its two playback hooks (shop entry + reroll landing);
	/// plans/plan-utility-panel-topright-2026-12-05.md step 2.
	/// </summary>
	public List<ShopBoardPipeline.RollOutcome> LastRollOutcomes { get; private set; } = new List<ShopBoardPipeline.RollOutcome>();

	[Tooltip("Store instantiated cards when purchased, destroy uniformly when exiting shop")]
	private List<GameObject> _boughtCardInstances = new List<GameObject>();

	private ShopRarityWeightSO GetActiveRarityWeightRef()
	{
		if (sessionRarityWeights != null && sessionRarityWeights.Count > 0 && sessionNum != null)
		{
			ShopRarityWeightSO bestMatch = null;
			int bestStart = int.MinValue;
			foreach (var entry in sessionRarityWeights)
			{
				if (entry.rarityWeightRef == null) continue;
				if (entry.startSession <= sessionNum.value && entry.startSession > bestStart)
				{
					bestMatch = entry.rarityWeightRef;
					bestStart = entry.startSession;
				}
			}
			if (bestMatch != null) return bestMatch;
		}
		return rarityWeightRef;
	}

	/// <summary>
	/// Roll odds (percent) of the active rarity weight table, for the shop chrome
	/// rarity chips. Owned RarityWeight utility multipliers are part of the effective
	/// roll weights (GenerateShopItems), so the displayed percentages include them.
	/// Zero total (or no table) yields 0/0/0.
	/// </summary>
	public void GetRarityOddsPercents(out float commonPct, out float uncommonPct, out float rarePct)
	{
		// S4: percentages describe the pool the board actually rolls from, so the chips stay honest
		// once the unlocked-set filter is on (recomputed here; callers refresh at EnterShop and, once
		// the settle mode exists, again after its ResetRun).
		ShopRarityOdds.Compute(EffectiveShopPool(), GetActiveRarityWeightRef(),
			_utilityBonus != null ? _utilityBonus.rarityWeightMults : null,
			out commonPct, out uncommonPct, out rarePct);
	}

	/// <summary>The pool the board rolls from: ShopPoolRef, filtered by the unlocked set when enabled.</summary>
	public List<GameObject> EffectiveShopPool()
	{
		var pool = shopPoolRef != null ? shopPoolRef.deck : null;
		return useUnlockedPool ? PlayerMetaCache.FilterPool(pool) : pool;
	}

	/// <summary>
	/// Resolves the utility board chance for the current session (mirrors GetActiveRarityWeightRef).
	/// Returns -1 when the table is empty or no entry matches, so ShopBoardPipeline applies its
	/// built-in default - scene deserialization wipes the list's field initializer, therefore the
	/// fallback must live in the pipeline, not here.
	/// </summary>
	private float GetUtilityBoardChancePercent()
	{
		if (sessionUtilityBoardChances != null && sessionUtilityBoardChances.Count > 0 && sessionNum != null)
		{
			float bestChance = 0f;
			int bestStart = int.MinValue;
			foreach (var entry in sessionUtilityBoardChances)
			{
				if (entry == null) continue;
				if (entry.startSession <= sessionNum.value && entry.startSession > bestStart)
				{
					bestChance = entry.utilityBoardChancePercent;
					bestStart = entry.startSession;
				}
			}
			if (bestStart != int.MinValue) return bestChance;
		}
		return -1f;
	}

	/// <summary>
	/// Resolves a card's shop price from its prefab rarity (Common/Uncommon/Rare price refs).
	/// Deck-slot meter cards override this with the escalating meter price
	/// (base + step per already-made purchase this run). Returns 0 with a warning if the
	/// matching ref is not wired. Display (ShopCardView), buy and sell prices all funnel here.
	/// </summary>
	public int GetCardPrice(CardScript cardScript)
	{
		if (cardScript != null && cardScript.GetComponentInChildren<UpgradeCapIncreaseEffect>(true) != null)
		{
			int upgradePurchases = upgradeSlotPurchasesRef != null ? upgradeSlotPurchasesRef.value : 0;
			return UtilityShopBonus.GetUpgradeSlotPrice(upgradeSlotBasePrice, upgradeSlotPriceStep, upgradePurchases);
		}
		return GetCardPrice(cardScript, cardScript != null ? cardScript.GetComponentInChildren<DeckSizeIncreaseEffect>(true) : null);
	}

	/// <summary>Overload for callers that cache the slot-effect probe (per-frame price displays).</summary>
	public int GetCardPrice(CardScript cardScript, DeckSizeIncreaseEffect slotEffect)
	{
		if (cardScript != null && slotEffect != null)
		{
			int purchases = deckSlotPurchasesRef != null ? deckSlotPurchasesRef.value : 0;
			return UtilityShopBonus.GetDeckSlotPrice(deckSlotBasePrice, deckSlotPriceStep, purchases);
		}
		IntSO priceRef = cardScript.rarity switch
		{
			EnumStorage.Rarity.Uncommon => UncommonPriceRef,
			EnumStorage.Rarity.Rare => RarePriceRef,
			_ => CommonPriceRef,
		};
		if (priceRef == null)
		{
			Debug.LogWarning($"[ShopManager] {cardScript.rarity}PriceRef not wired; returning price 0 for card '{cardScript.GetDisplayName()}'", this);
			return 0;
		}
		return priceRef.value;
	}

	/// <summary>Upgrade-slot meter price: base + step per already-made purchase this run
	/// (mirror of the deck-slot meter price path). Read by ShopCardView's cached probe and
	/// funneled by the single-arg GetCardPrice.</summary>
	public int GetUpgradeCapMeterPrice(UpgradeCapIncreaseEffect capEffect)
	{
		if (capEffect == null) return 0;
		int purchases = upgradeSlotPurchasesRef != null ? upgradeSlotPurchasesRef.value : 0;
		return UtilityShopBonus.GetUpgradeSlotPrice(upgradeSlotBasePrice, upgradeSlotPriceStep, purchases);
	}

	private void Update()
	{
		if (gamePhaseRef.currentGamePhase != EnumStorage.GamePhase.Shop) return;

		if (Input.GetKeyDown(KeyCode.S))
		{
		}

		if (Input.GetKeyDown(KeyCode.R))
		{
		}

	}

	public void BuyFunc(int itemIndex)
	{
		// Session-0 self-pick lock: shelf purchases stay closed until every pending self-pick slot
		// has been chosen (or the run moved past session 0). Selling is intentionally not gated.
		if (ShopSelfPickService.IsBuyOrRerollBlocked) return;
		if (currentShopItemDeckRef.deck.Count - 1 < itemIndex) return;
		var cardToBuy = currentShopItemDeckRef.deck[itemIndex];
		var cardToBuyScript = cardToBuy.GetComponent<CardScript>();

		// Deck-slot meter card (v2): ceiling reached = stop selling (pipeline stops offering too;
		// this guards copies already sitting on the current board).
		bool isDeckSlotCard = cardToBuyScript.GetComponentInChildren<DeckSizeIncreaseEffect>(true) != null;
		if (isDeckSlotCard && deckSize != null && maxDeckSize != null && deckSize.value >= maxDeckSize.value)
		{
			return;
		}

		// Upgrade-slot meter card: same ceiling guard, against the static maxUpgradeSlots
		// ceiling (plans/plan-upgrade-slot-cap-2026-09-30.md).
		bool isUpgradeCapCard = cardToBuyScript.GetComponentInChildren<UpgradeCapIncreaseEffect>(true) != null;
		if (isUpgradeCapCard && upgradeCap != null && maxUpgradeSlots != null && upgradeCap.value >= maxUpgradeSlots.value)
		{
			return;
		}

		// HP-max meter card (2026-12-05): repeatable purchase, no ceiling - each copy adds its
		// amount to the run-persistent HP purchase bonus and the live max, then self-exiles.
		bool isHpMaxCard = cardToBuyScript.GetComponentInChildren<HpMaxIncreaseEffect>(true) != null;

		// Upgrade-slot cap: independent limit that only applies to utility passives (each copy
		// counts 1). Reads the dynamic upgradeCap, not the static ceiling — buying the upgrade
		// meter card raises the cap and reopens upgrade purchases.
		if (cardToBuyScript.IsUtilityPassive && upgradeCap != null
			&& UtilityFuncManagerScript.CountUpgradeCards(playerDeckRef) >= upgradeCap.value)
		{
			return;
		}

		if (cardToBuyScript.occupiesDeckSlot)
		{
			bool isFreeDuplicate = DuplicateCopiesShareSlot
				&& !string.IsNullOrEmpty(cardToBuyScript.cardTypeID)
				&& UtilityFuncManagerScript.DeckContainsCardType(playerDeckRef, cardToBuyScript.cardTypeID);
			if (!isFreeDuplicate)
			{
				int actualSize = UtilityFuncManagerScript.CountSlotOccupyingCards(playerDeckRef, DuplicateCopiesShareSlot);
				if (actualSize >= deckSize.value) return;
			}
		}
		int buyPrice = GetEffectiveBuyPrice(cardToBuyScript);
		if (purse.value < buyPrice) return;
		purse.value -= buyPrice;
		// Purchase is committed here: the SH-06 beat is the money/deck state change itself,
		// once per order regardless of amount or copies (v6 manifest §4).
		Sfx.Play(SfxCue.SH06);

		// Deck-slot meter card never enters the deck (self-exile): its onMeBought effect bumps the
		// run purchase counter + deckSize; the shop-entry formula reproduces the same deck size.
		// The upgrade-slot meter card self-exiles the same way (its onMeBought effect bumps the
		// upgrade-slot purchase counter + upgradeCap). The HP-max meter card follows the same
		// pattern via hpMaxPurchaseBonusRef + the live hpMax.
		if (!isDeckSlotCard && !isUpgradeCapCard && !isHpMaxCard)
		{
			// Add the card to player deck regardless of whether it takes up space
			playerDeckRef.deck.Add(cardToBuy);
			RefreshUtilityBonus();
			ApplyHpMaxFromDeck();
		}

		currentShopItemDeckRef.deck.Remove(cardToBuy); // remove it from current shop item list

		// Instantiate a temporary copy to fire onMeBought effects (e.g. IncreaseHpMax).
		// Non-space cards will still be destroyed on shop exit and skipped in combat.
		var cardToBuyInst = Instantiate(cardToBuy, transform);
		cardToBuyInst.GetComponent<CardScript>().myStatusRef = CombatManager.Me.ownerPlayerStatusRef;
		GameEventStorage.me?.onMeBought?.RaiseSpecific(cardToBuyInst); // buy timepoint: instantiate so it register as a listener
		_boughtCardInstances.Add(cardToBuyInst);

		if (ShopStatsManager.Me != null)
		{
			var cardScript = cardToBuy.GetComponent<CardScript>();
			var cardTypeID = cardScript?.cardTypeID;
			if (!string.IsNullOrEmpty(cardTypeID))
			{
				ShopStatsManager.Me.RecordCardBought(cardTypeID, cardScript.GetDisplayName(), _currentBoardIsUtility);
				RunRecorder.OnCardBought(cardTypeID); // Async-PvP run journal (plan §2.6)
			}
		}
		ShopChrome.RefreshIfActive();
		ShopSectionPanels.RefreshIfActive();

		// Utility passives: the panel instance only exists after OnCardPurchased inserts it,
		// so the emphasize pulse must run AFTER that (the pre-insertion call was a no-op and
		// its double SetTargetScale pattern self-killed the tween - see ShopUXManager
		// PulsePlayerCard VISUAL-FIX). Deterministic passives pulse here on every (re)apply;
		// probabilistic ones get the roll feedback instead.
		ShopUXManager.Instance?.OnCardPurchased(itemIndex);
		if (cardToBuyScript.isPassive && cardToBuyScript.utilityKind != EnumStorage.UtilityKind.None)
		{
			ShopUXManager.Instance?.PulsePlayerCard(cardToBuyScript);
		}
	}
	public void SellFunc(int cardIndex, GameObject physicalCardInstance = null)
	{
		if (playerDeckRef.deck.Count - 1 < cardIndex) return;
		var cardToSell = playerDeckRef.deck[cardIndex];
		var cardScript = cardToSell.GetComponent<CardScript>();
		if (!cardScript.physicalDeckCard) return;
		purse.value += GetCardPrice(cardScript) / 2;
		playerDeckRef.deck.Remove(cardToSell);
		RefreshUtilityBonus();
		ApplyHpMaxFromDeck();
		// Refund + removal are committed: SH-12 rides this state transition, once per sale.
		Sfx.Play(SfxCue.SH12);
		
		if (physicalCardInstance != null)
		{
			ShopUXManager.Instance?.OnCardSold(physicalCardInstance, cardIndex);
		}

		ShopChrome.RefreshIfActive();
		ShopSectionPanels.RefreshIfActive();
	}

	/// <summary>Per-visit Shop stream seed, shared by EnterShop and the settle exit: Rng.NewRun
	/// drops the stream and its cold start ignores the -odseed override.</summary>
	private void InitShopStreamForThisVisit()
	{
		int shopSeedOverride = TestManager.Me != null ? TestManager.Me.overrideCombatSeed : 0;
		Rng.InitShop(Rng.ShopSeedForSession(GetSessionNum(), shopSeedOverride));
	}

	public void EnterShop()
	{
		// Per-visit Shop seed (2026-12-06): the Shop channel is no longer re-seeded at combat
		// start. Re-seeding here makes Shop N independent of Shop N-1; rerolls continue this
		// stream. -odseed repros keep per-session variation via hash(override, session).
		InitShopStreamForThisVisit();
		ShopSelfPickService.EnsureSynced(GetSessionNum());
		if (GetSessionNum() == 0) _rarePity.Reset(); // fresh-run safety net; ResetRun also clears

		// Clean up possible residual instances (just in case)
		if (_boughtCardInstances.Count > 0)
		{
			foreach (var cardInst in _boughtCardInstances)
			{
				if (cardInst != null)
				{
					Destroy(cardInst);
				}
			}
			_boughtCardInstances.Clear();
		}
		
		// payday + baseline growth (utility recompute first: deckSize, hpMax, then payday)
		RunRecorder.OnShopEnter(purse.value); // Async-PvP: goldEnter snapshot before payday (plan §2.6)
		ResetVisitCounters();
		RefreshUtilityBonus();
		ApplyBaselineGrowth();
		FillStarterDeckAtNewRunStart();
		purse.value += GetCurrentPayday();
		RunRecorder.OnPayday(purse.value); // Async-PvP: goldAfterPayday snapshot before spending (plan §2.6)
		// S1 (plan E2): a run-end landing enters the settle mode and suppresses the shelf.
		ShopSettleMode.TryActivate(this);
		GenerateShopItems();
		ApplyBoardDiscount(); // initial board rolls discounts too (2026-09-11 probability rework)
		// show + refresh the world chrome (payday / baseline growth are final by here)
		ShopChrome.ShowIfActive();
		ShopSectionPanels.ShowIfActive();
		if (ShopStatsManager.Me != null)
		{
			ShopStatsManager.Me.RecordShopVisit();
		}
		// Note: No need to Flush here, Flush when exiting shop
	}

	/// <summary>
	/// Settle-mode exit (plan S1): ResetRun already ran, so this is the new run's FIRST shop entry
	/// in state terms. The visit stays open (no second EnterShop call, no second visit record), so
	/// the state steps EnterShop runs after a reset must run here, or the new run starts on stale
	/// values: the per-visit Shop stream, the baseline growth (slot caps + hpMax recompute) and the
	/// first shop's payday (user ruling 2026-12-15).
	/// </summary>
	public void RebuildShelfAfterSettle()
	{
		// The scene's shop-enter event offers the new run's starting card ahead of EnterShop; the
		// exit bypasses that event, so the offer must be made here.
		StartingCardManager.Me?.TryGiveStartingCard();
		InitShopStreamForThisVisit();
		// ResetRun already replaced the deck/slots with their defaults: recompute the utility bonus
		// from the NEW deck before rolling, and respawn the deck band (cards + empty slots) with it.
		RefreshUtilityBonus();
		ApplyBaselineGrowth();
		FillStarterDeckAtNewRunStart();
		RunRecorder.OnShopEnter(purse.value);
		purse.value += GetCurrentPayday();
		RunRecorder.OnPayday(purse.value);
		GenerateShopItems();
		ApplyBoardDiscount();
		ShopUXManager.Instance?.InstantiatePlayerDeckPhysCards();
		// The scene's onEnterShopPhase spawn is the only shelf spawn; a settle exit happens
		// outside that event, so spawn the new board's visuals here (same call the entry uses).
		ShopUXManager.Instance?.InstantiateShopPhysCards();
		ShopSectionPanels.RefreshIfActive();
		ShopChrome.ShowIfActive();
	}

	public void ExitShop()
	{
		// DIAG-LOG(2026-08-08): tracing why the shop Exit button may appear dead
		TestManager.Log("[ShopButton] ExitShop() called. phase=" + (gamePhaseRef != null ? gamePhaseRef.currentGamePhase.ToString() : "null"));
		if (ShopStatsManager.Me != null)
		{
			ShopStatsManager.Me.Flush();
		}

		foreach (var cardInst in _boughtCardInstances)
		{
			if (cardInst != null)
			{
				Destroy(cardInst);
			}
		}
		_boughtCardInstances.Clear();

		// 2026-10-02 re-audit fix 4a (docs/PhaseTransition.md): while the transition driver
		// owns the travel, the chrome + section panels are world PAGE content and scroll away
		// with the camera — hiding them here made the departing page go bare while its cards
		// were still flying (the demo keeps shelf/prices/chips scrolling out). The legacy hard
		// cut (driver off: headless/seed/bypass — the camera never moves) keeps today's hide,
		// otherwise the shop chrome would overlap the combat page.
		if (!PhaseTransitionDriver.IsTransitioning)
		{
			ShopChrome.HideIfActive();
			ShopSectionPanels.HideIfActive();
		}
	}

	private void GenerateShopItems()
	{
		// Clear first: the scene's onEnterShopPhase calls InstantiateShopPhysCards right after
		// EnterShop, so a suppressed board must leave an empty list or the previous shelf spawns.
		currentShopItemDeckRef.deck.Clear();
		// Settle mode is a presentation state of this page: no board while it is active (plan S1).
		if (ShopSettleMode.Active) return;
		_boardsGeneratedThisVisit++;
		int boardIndex = _boardsGeneratedThisVisit - 1;

		var bonus = _utilityBonus;
		var activeRarityWeightRef = GetActiveRarityWeightRef();

		// Weight layer: session table (this rarity) x shopRollWeightMultiplier x owned RarityWeight utility mults.
		float WeightOf(CardScript cardScript)
		{
			float sessionWeight = activeRarityWeightRef != null ? activeRarityWeightRef.GetWeight(cardScript.rarity) : 1f;
			float utilityMult = 1f;
			if (bonus != null && bonus.rarityWeightMults != null && bonus.rarityWeightMults.TryGetValue(cardScript.rarity, out float mult))
			{
				utilityMult = mult;
			}
			return sessionWeight * cardScript.shopRollWeightMultiplier * utilityMult;
		}

		int extraOptions = bonus != null ? bonus.extraShopOptions : 0;
		int ceiling = maxDeckSize != null ? maxDeckSize.value : int.MaxValue;
		bool deckSizeAtCeiling = deckSize != null && deckSize.value >= ceiling;
		int upgradeCeiling = maxUpgradeSlots != null ? maxUpgradeSlots.value : int.MaxValue;
		bool upgradeCapAtCeiling = upgradeCap != null && upgradeCap.value >= upgradeCeiling;
		bool forceRare = _rarePity.ShouldForce(rarePityAfterBoards, rarePityEscalationPerRareOffer);

		// Full pipeline; reroll reruns all of it (board type re-rolled, reserved/chance rolls
		// re-rolled per board). Mixed pool (splitUtilityCombatBoards = false) skips the
		// board-type roll entirely.
		var board = ShopBoardPipeline.GenerateBoard(
			EffectiveShopPool(),
			WeightOf,
			bonus,
			boardIndex,
			GetUtilityBoardChancePercent(),
			shopItemAmount + extraOptions,
			utilityBoardSlotCount + extraOptions,
			!splitUtilityCombatBoards,
			deckSizeAtCeiling,
			Rng.Channel(RngChannel.Shop),
			upgradeCapAtCeiling,
			forceRare,
			PlayerMetaCache.HasStableTargets);
		_currentBoardIsUtility = board.isUtilityBoard;
		LastRollOutcomes = board.rollOutcomes;

		bool boardHasRare = false;
		var boardIds = new List<string>();
		foreach (var card in board.cards)
		{
			currentShopItemDeckRef.deck.Add(card);
			var cardScript = card != null ? card.GetComponent<CardScript>() : null;
			var cardTypeID = cardScript?.cardTypeID;
			boardIds.Add(cardTypeID ?? "null");
			if (cardScript != null && cardScript.rarity == EnumStorage.Rarity.Rare) boardHasRare = true;
			if (ShopStatsManager.Me != null && !string.IsNullOrEmpty(cardTypeID))
			{
				ShopStatsManager.Me.RecordCardAppeared(cardTypeID, cardScript.GetDisplayName(), _currentBoardIsUtility);
				RunRecorder.OnCardOffered(cardTypeID, _currentBoardIsUtility); // Async-PvP run journal (plan §2.6)
			}
		}
		_rarePity.Observe(boardHasRare);
		if (forceRare || board.pityForced)
		{
			TestManager.Log("[ShopPity] force=" + forceRare + " forced=" + board.pityForced
				+ " since=" + _rarePity.ConsecutiveBoardsWithoutRare
				+ " offers=" + _rarePity.RareOfferBoards
				+ " board=[" + string.Join(",", boardIds.ToArray()) + "]");
		}
	}

	/// <summary>Granted free rerolls per visit: utility passive bonus plus 转运 (sreroll) meta tiers.</summary>
	private int GrantedFreeRerolls => (_utilityBonus != null ? _utilityBonus.freeRerolls : 0) + MetaBonuses.ShopFreeRerolls();

	/// <summary>Free rerolls left this visit (granted bonus minus the ones used).</summary>
	public int FreeRerollsLeft => GrantedFreeRerolls - _freeRerollsUsedThisVisit;

	/// <summary>Paid rerolls already used this visit; drives the reroll price escalation
	/// (plans/plan-reroll-price-escalation-2026-12-06.md) and resets on shop entry.</summary>
	public int PaidRerollsThisVisit => _paidRerollsThisVisit;

	/// <summary>Paid reroll price: base + rerollPriceStep per paid reroll already used this
	/// visit (0 when the ref is unwired — free-reroll-only edge, stays free).</summary>
	public int RerollPrice => RerollPriceRef != null ? UtilityShopBonus.GetRerollPrice(RerollPriceRef.value, rerollPriceStep, _paidRerollsThisVisit) : 0;

	public void Reroll()
	{
		if (ShopSelfPickService.IsBuyOrRerollBlocked) return;
		// DIAG-LOG(2026-08-08): tracing why the shop Reroll button may appear dead
		TestManager.Log("[ShopButton] Reroll() clicked. phase=" + (gamePhaseRef != null ? gamePhaseRef.currentGamePhase.ToString() : "null") + " purse=" + (purse != null ? purse.value : -1) + " price=" + RerollPrice + " paidThisVisit=" + _paidRerollsThisVisit);
		int freeLeft = GrantedFreeRerolls - _freeRerollsUsedThisVisit;
		bool isFree = freeLeft > 0;
		if (!isFree && (RerollPriceRef == null || purse.value < RerollPrice))
		{
			TestManager.Log("[ShopButton] Reroll() early return: cost not met (free left=" + freeLeft + "). purse=" + (purse != null ? purse.value : -1) + " price=" + RerollPrice);
			return;
		}

		// Free rerolls are consumed first and still count toward discount / reserved-slot rolls.
		if (isFree)
		{
			_freeRerollsUsedThisVisit++;
		}
		else
		{
			purse.value -= RerollPrice;
			_paidRerollsThisVisit++;
		}
		ShopChrome.RefreshIfActive();
		ShopSectionPanels.RefreshIfActive();

		GenerateShopItems();
		ApplyBoardDiscount();
		if (ShopStatsManager.Me != null)
		{
			ShopStatsManager.Me.RecordReroll();
		}
		RunRecorder.OnReroll(); // Async-PvP run journal (plan §2.6)
		TestManager.Log("[ShopButton] Reroll() succeeded (free=" + isFree + "). shopItems=" + (currentShopItemDeckRef != null ? currentShopItemDeckRef.deck.Count : -1) + " ShopUXManager.Instance=" + (ShopUXManager.Instance != null ? "exists" : "NULL"));

		ShopUXManager.Instance?.OnReroll();
	}

	/// <summary>
	/// Recomputes utility contributions from the current player deck. Call after any deck change.
	/// </summary>
	private void RefreshUtilityBonus()
	{
		_utilityBonus = UtilityShopBonus.Compute(playerDeckRef != null ? playerDeckRef.deck : null);
	}

	public int GetSessionNum()
	{
		return sessionNum != null ? sessionNum.value : 0;
	}

	/// <summary>
	/// Paycheck the shop pays on entry: base payCheck + baseline growth + Income utility.
	/// Same formula as the EnterShop payday; shared by the payday and the live income display.
	/// </summary>
	public int GetCurrentPayday()
	{
		return UtilityShopBonus.ComputePayday(payCheck.value, GetSessionNum(), incomeGrowthPerStep, sessionsPerIncomeStep, _utilityBonus, MetaBonuses.IncomeBonus());
	}

	/// <summary>
	/// Applies baseline growth at shop entry: deckSize formula (deckSizeOg + milestone grant +
	/// per-session + purchases, clamped to the tiered maxDeckSize ceiling) and the hpMax recompute.
	/// Without a wired phaseManager the legacy formula and ceilings are kept exactly.
	/// </summary>
	private void ApplyBaselineGrowth()
	{
		int session = GetSessionNum();
		int grantBonus = phaseManager != null ? phaseManager.SlotGrantBonus() : 0;
		int ceilingBonus = phaseManager != null ? phaseManager.SlotCeilingBonus() : 0;
		if (deckSize != null)
		{
			if (phaseManager != null && maxDeckSize != null)
			{
				// The tiered ceiling must land on the LIVE IntSO: every consumer (meter-card
				// gates, DeckSizeIncreaseEffect / UpgradeCapIncreaseEffect clamps, board
				// generation) reads max*.value, never the formula argument (user ruling 2026-12-15).
				maxDeckSize.value = maxDeckSize.valueOg + ceilingBonus;
			}
			int purchases = deckSlotPurchasesRef != null ? deckSlotPurchasesRef.value : 0;
			int ceiling = maxDeckSize != null ? maxDeckSize.value : 16;
			deckSize.value = UtilityShopBonus.ComputeDeckSize(deckSize.valueOg, session, deckSizeGrowthPerStep, sessionsPerDeckSizeStep, purchases, ceiling, grantBonus);
			ShopUXManager.Instance?.SpawnAdditionalEmptySpaces();
		}
		if (upgradeCap != null)
		{
			if (phaseManager != null && maxUpgradeSlots != null)
			{
				maxUpgradeSlots.value = maxUpgradeSlots.valueOg + ceilingBonus;
			}
			int upgradePurchases = upgradeSlotPurchasesRef != null ? upgradeSlotPurchasesRef.value : 0;
			int upgradeCeiling = maxUpgradeSlots != null ? maxUpgradeSlots.value : 16;
			upgradeCap.value = UtilityShopBonus.ComputeUpgradeCap(upgradeCap.valueOg, session, upgradeCapGrowthPerStep, sessionsPerUpgradeCapStep, upgradePurchases, upgradeCeiling, grantBonus);
		}
		ApplyHpMaxFromDeck();
	}

	/// <summary>
	/// Must run after ApplyBaselineGrowth: deckSize only includes SlotGrantBonus() after that step.
	/// Kept out of ResetToDefault because ResetRun reads deckSize.valueOg before grants apply.
	/// </summary>
	private void FillStarterDeckAtNewRunStart()
	{
		if (GetSessionNum() != 0 || playerDeckRef?.defaultDeck?.deck == null || deckSize == null) return;
		GameObject template = null;
		foreach (GameObject card in playerDeckRef.defaultDeck.deck)
		{
			if (card != null)
			{
				template = card;
				break;
			}
		}
		if (template == null) return;
		int fillTarget = ShopSelfPickService.StarterDeckTargetSlots(deckSize.value);
		if (StarterDeckFiller.FillToSlotLimit(playerDeckRef, template, fillTarget, DuplicateCopiesShareSlot) > 0)
		{
			RefreshUtilityBonus();
			ApplyHpMaxFromDeck();
		}
	}

	/// <summary>
	/// hpMax = hpMaxOg + per-session baseline + deck HP passives + accumulated HP-meter purchases.
	/// Shop invariant: the player is always at full HP during the shop phase, so hp is set to the
	/// new max on every recompute (shop entry / buy / sell). Never lethal: hpMaxOg >= 1, bonuses >= 0.
	/// </summary>
	private void ApplyHpMaxFromDeck()
	{
		var status = CombatManager.Me != null ? CombatManager.Me.ownerPlayerStatusRef : null;
		if (status == null) return;
		int purchaseBonus = hpMaxPurchaseBonusRef != null ? hpMaxPurchaseBonusRef.value : 0;
		status.hpMax = UtilityShopBonus.ComputeHpMax(status.hpMaxOg, GetSessionNum(), hpMaxGrowthPerStep, sessionsPerHpMaxStep, _utilityBonus, purchaseBonus, MetaBonuses.HpBonus());
		status.hp = status.hpMax;
	}

	private void ResetVisitCounters()
	{
		_freeRerollsUsedThisVisit = 0;
		_paidRerollsThisVisit = 0;
		_boardsGeneratedThisVisit = 0;
		_boardDiscounts.Clear();
	}

	/// <summary>Resets run-scoped pity state at run start. Per-visit counters live in
	/// ResetVisitCounters; the pity spans shops so it is reset here instead.</summary>
	public void ResetRunScopedState()
	{
		_rarePity.Reset();
		ShopSelfPickService.InitializeNewRun();
	}

	/// <summary>
	/// Applies a session-0 self-pick directly to the run deck. The chosen passive bypasses shelf
	/// purchase caps (it is an out-of-run unlock reward) and then follows the same post-add
	/// refresh path BuyFunc uses so utility bonuses, HP max and physical cards stay consistent.
	/// </summary>
	public void GrantSelfPickedCardToDeck(GameObject cardPrefab)
	{
		if (cardPrefab == null || playerDeckRef == null || playerDeckRef.deck == null) return;
		CardScript script = cardPrefab.GetComponent<CardScript>();
		if (script == null) return;
		// Meter cards are deck modifiers that never sit in a slot; the self-pick pools only hold
		// slot cards, so a meter prefab would be a caller bug - ignore it rather than self-exile.
		if (script.GetComponentInChildren<DeckSizeIncreaseEffect>(true) != null
			|| script.GetComponentInChildren<UpgradeCapIncreaseEffect>(true) != null
			|| script.GetComponentInChildren<HpMaxIncreaseEffect>(true) != null) return;
		if (!playerDeckRef.deck.Contains(cardPrefab))
		{
			// Prepending makes the picked card the first feed for its track, so a fresh layout
			// after the slot reservation is released puts it back in logical slot 0.
			playerDeckRef.deck.Insert(0, cardPrefab);
		}
		// Utility passives are reordered capable-first at spawn; flag the pick so slot 0 stays
		// its landing spot instead of sorting behind capable passives.
		ShopSelfPickService.UtilitySlotZeroPrefab = script.occupiesDeckSlot ? null : cardPrefab;
		RefreshUtilityBonus();
		ApplyHpMaxFromDeck();
		ShopChrome.RefreshIfActive();
		ShopSectionPanels.RefreshIfActive();
		ShopUXManager ux = ShopUXManager.Instance;
		if (ux != null)
		{
			if (ux.SpawnSelfPickedCardPhysical(cardPrefab) == null) ux.InstantiatePlayerDeckPhysCards();
		}
		ShopSelfPickService.UtilitySlotZeroPrefab = null;
		ux?.RefreshSelfPickSlotUI();
	}

	/// <summary>
	/// Settles board discounts onto the freshly generated board (probability model 2026-09-11):
	/// every discount spec rolls its chance once per generated board - initial board included,
	/// EnterShop and Reroll both settle - and the summed percent-off lands on ONE random board
	/// card as a HALF PRICE ROUNDS UP gold-off. Discounts never accumulate across rerolls
	/// (board regenerates, dict cleared).
	/// </summary>
	private void ApplyBoardDiscount()
	{
		_boardDiscounts.Clear();
		if (_utilityBonus == null || currentShopItemDeckRef == null) return;
		// Discount outcomes join the pipeline's list so the shop roll feedback sees one
		// merged attempt record per board (plan-utility-panel-topright step 2).
		if (LastRollOutcomes == null) LastRollOutcomes = new List<ShopBoardPipeline.RollOutcome>();
		int percentOff = UtilityShopBonus.RollBoardDiscountOffPercent(_utilityBonus, Rng.Channel(RngChannel.Shop), LastRollOutcomes);
		if (percentOff <= 0 || currentShopItemDeckRef.deck.Count == 0) return;
		int index = Rng.Next(RngChannel.Shop, currentShopItemDeckRef.deck.Count);
		var script = currentShopItemDeckRef.deck[index] != null ? currentShopItemDeckRef.deck[index].GetComponent<CardScript>() : null;
		if (script != null)
		{
			int off = UtilityShopBonus.GoldOffForPercent(GetCardPrice(script), percentOff);
			if (off > 0)
			{
				_boardDiscounts[script] = off;
			}
		}
	}

	/// <summary>Active board discount (gold off) for this card, 0 when none. Read by ShopCardView for the struck-through price display; buy settlement uses GetEffectiveBuyPrice.</summary>
	public int GetBoardDiscount(CardScript cardScript)
	{
		return cardScript != null && _boardDiscounts.TryGetValue(cardScript, out int off) ? off : 0;
	}

	/// <summary>Buy price with any active board discount applied.</summary>
	public int GetEffectiveBuyPrice(CardScript cardScript)
	{
		int price = GetCardPrice(cardScript);
		if (cardScript != null && _boardDiscounts.TryGetValue(cardScript, out int off))
		{
			price = Mathf.Max(0, price - off);
		}
		return price;
	}
}
