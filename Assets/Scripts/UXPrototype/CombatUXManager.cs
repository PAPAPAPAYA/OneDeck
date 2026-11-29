using System;
using System.Collections;
using System.Collections.Generic;
using DefaultNamespace;
using DG.Tweening;
using UnityEngine;
using DefaultNamespace.Managers;

public class CombatUXManager : MonoBehaviour, ICombatVisuals
{
	#region SINGLETON
	public static CombatUXManager me;
	/// <summary>
	/// Interface reference for decoupled access from logic layer.
	/// Logic scripts should use this instead of 'me'.
	/// </summary>
	public static ICombatVisuals visuals;
	void Awake()
	{
		me = this;
		visuals = this;

		_deckOffsetProvider = new DeckLayoutOffsetProvider
		{
			PositionOffsetRange = randomDeckPositionOffsetRange,
			RotationOffsetRange = randomDeckRotationOffsetRange
		};
	}
	#endregion

	[Header("REFERENCES")]
	[SerializeField] private CombatManager combatManager;
	public float zOffset;

	[Header("DECK LAYOUT OFFSET")]
	[Tooltip("Random position offset range for cards in the deck (XY = plane, Z = depth)")]
	[SerializeField] private Vector3 randomDeckPositionOffsetRange = new Vector3(0.05f, 0.05f, 0f);
	[Tooltip("Random rotation offset range for cards in the deck (mainly Z-axis in degrees)")]
	[SerializeField] private Vector3 randomDeckRotationOffsetRange = new Vector3(0f, 0f, 5f);
	[Tooltip("Re-randomize offsets after Start Card shuffle")]
	[SerializeField] private bool randomizeOffsetOnShuffle = true;
	[Tooltip("Re-randomize offset when a revealed card returns to the bottom of the deck")]
	[SerializeField] private bool randomizeOffsetOnReturnFromReveal = false;


	[Header("ANIMATION SETTINGS")]
	[Tooltip("Whether shuffle animation uses random staggered timing")]
	public bool useStaggeredShuffleAnimation = true;
	[Tooltip("Maximum random delay for shuffle animation (seconds)")]
	public float shuffleStaggerMaxDelay = 0.3f;
	[Tooltip("Deck card X-axis offset (rightward offset per card)")]
	public float xOffset;
	[Tooltip("Deck card Y-axis offset (upward offset per card)")]
	public float yOffset;

	[Header("CASCADE DECK LAYOUT")]
	[Tooltip("Demo px to world unit conversion; tune so the 150px demo card matches the current physical card width")]
	public float cascadePxToWorld = 0.01f;
	[Tooltip("Front segment length in cards (demo: 6)")]
	public int cascadeShrinkCount = 6;
	[Tooltip("Smallest card scale at the tail (demo: 0.55)")]
	public float cascadeMinScale = 0.55f;
	[Tooltip("Scale falloff steepness (demo: 2)")]
	public float cascadeScalePower = 2f;
	[Tooltip("Front spacing in demo px (demo: 60, 70)")]
	public Vector2 cascadeStartSpacing = new Vector2(60f, 70f);
	[Tooltip("Tail spacing in demo px (demo: 8, 12)")]
	public Vector2 cascadeMinSpacing = new Vector2(8f, 12f);
	[Tooltip("Spacing falloff steepness (demo: 2)")]
	public float cascadeSpacingPower = 2f;
	[Tooltip("Tail return strength (demo curveWidth: 0.55)")]
	[Range(0f, 1f)] public float cascadeTailReturn = 0.55f;
	[Tooltip("Per-component sign mirror of the canonical curve; (-1, +1) = front up-left (demo)")]
	public Vector2 cascadeDirection = new Vector2(-1f, 1f);
	[Tooltip("Mirror = tail bends toward the opposite side (demo); Same = tail keeps the front direction")]
	public CascadeTailBend cascadeTailBend = CascadeTailBend.Mirror;
	[Tooltip("Scale the position jitter by the card's cascade scale so the tail stays clean")]
	public bool cascadeScaleJitterWithCard = true;
	[Tooltip("Coverage normalization (Plan B): stretch per-card steps so small decks still reach the curve's hook")]
	public bool cascadeCoverageNormalize = true;
	[Tooltip("Target walk coverage of the curve; ~0.62 keeps the 20-card layout unchanged")]
	[Range(0.3f, 1f)] public float cascadeCoverageTarget = 0.62f;
	[Tooltip("Max step stretch factor for small decks (demo: 2.5)")]
	[Range(1f, 4f)] public float cascadeCoverageCap = 2.5f;
	[Tooltip("Reveal-zone card counts as the cascade front card (cascadeIndex 0); deck cards sit one cascade step deeper while a card is revealed")]
	public bool revealCardCountsAsDeckFront = true;

	[Header("ARC LOOP DECK LAYOUT")]
	[Tooltip("Demo px to world unit conversion for the arc loop")]
	public float arcLoopPxToWorld = 0.01f;
	[Tooltip("Loop radii in demo px (demo: 195, 155)")]
	public Vector2 arcLoopRadii = new Vector2(195f, 155f);
	[Tooltip("Superellipse exponent: 2 = true ellipse, higher = squarer (demo: 2)")]
	[Range(1.5f, 5f)] public float arcLoopExponent = 2f;
	[Tooltip("Rigid in-plane tilt in degrees; positive = left half lower, right half higher (demo: 45)")]
	[Range(-45f, 45f)] public float arcLoopTiltDeg = 45f;
	[Tooltip("Curvature weight: 0 = uniform arc length, higher = bends pack denser (demo: 3)")]
	[Range(0f, 3f)] public float arcLoopCurveDensity = 3f;
	[Tooltip("Scale of the highest/back-most card (demo: 0.7)")]
	[Range(0.3f, 1f)] public float arcLoopMinScale = 0.7f;
	[Tooltip("Height-scale falloff steepness (demo: 1)")]
	[Range(0.5f, 3f)] public float arcLoopScalePower = 1f;
	[Tooltip("Deck bottom slot left of the deck top (mirrored loop)")]
	public bool arcLoopMirror = false;
	[Tooltip("Arc-length/curvature table resolution (demo: 720)")]
	public int arcLoopSamples = 720;

	[Header("DECK LAYOUT MODE")]
	// VISUAL-FIX(2026-08-15): deckLayoutMode is now the single layout selector; the legacy
	//   toggles enableCascadeDeckLayout / enableArcLoopDeckLayout were removed.
	//   Cause:    The raw toggles leaked into BuildCascadeConfig / GetCascadeDeckCount /
	//             GetDeckScaleAtIndex / GetCascadeJitterScale, so the enum's Linear value
	//             never took effect (cascade kept rendering) and enableArcLoopDeckLayout
	//             was fully redundant with deckLayoutMode = ArcLoop.
	//   Affects:  All combat deck layout selection (positions, scales, jitter, reveal-front count).
	//   Regress:  Set deckLayoutMode to each of Linear / Cascade / ArcLoop / FloatStack; each
	//             mode must render its own layout and the legacy toggles no longer exist.
	[Tooltip("Combat deck layout selector. Single source of truth: Linear = legacy fan, Cascade = smooth curve, ArcLoop = elliptical loop, FloatStack = direct stack with floating reveal.")]
	public DeckLayoutMode deckLayoutMode = DeckLayoutMode.Cascade;

	[Header("FLOAT STACK REVEAL LAYOUT")]
	[Tooltip("demo px -> world conversion factor. Every px-unit float-stack param is multiplied by this; scales the whole layout uniformly without changing proportions. Plans: plans/plan-float-stack-reveal-layout-2026-08-13.md, plans/plan-float-stack-center-scale-2026-08-15.md; demo: docs/demo/CardStackRevealDemo.html")]
	public float floatStackPxToWorld = 0.01f;
	[Tooltip("Fixed y step per stack slot, demo px. Positive = stack grows upward (next-to-reveal card lowest); negative = downward stack (skips compression and the bottom limit). (demo: 14)")]
	public float floatStackStepY = 14f;
	[Tooltip("Revealed card scale multiplier over the deck card size (the bound shadow matches it). Stacks with the global compress scale. (demo: 1.07)")]
	public float floatStackRevealScale = 1.07f;
	[Tooltip("Revealed card left offset from the shadow home (slot 0 = one step below the lowest stack card), demo px. (demo: 16)")]
	public float floatStackRevealFloatX = 16f;
	[Tooltip("Revealed card up offset from the shadow home (slot 0), demo px. Negative sinks the card below the stack base = lowest element of the composition (shipped look); positive floats it upward. (demo: -14)")]
	public float floatStackRevealUpY = -14f;
	[Tooltip("Compression trigger height, demo px. When stepY*deckCount exceeds this, globalScale = maxHeightPx/(stepY*deckCount) shrinks cards AND the step together (compress-only; small decks are never stretched). 0 = off. (demo: 250)")]
	public float floatStackMaxHeightPx = 250f;
	[Tooltip("Floor of the global compress scale. Once floored, extra cards only grow the stack upward (until the bottom limit pins). Sizing rule: maxHeightPx / (stepY * hardCapCount). (demo: 0.55)")]
	public float floatStackMinScale = 0.55f;
	[Tooltip("Max px any card face (the lower of deck bottom edge / revealed card bottom edge) may sink below the anchor before the whole stack lifts and only grows upward; the soft shadow may bleed past. 0 = off. (demo: 270)")]
	public float floatStackBottomLimitPx = 270f;
	[Tooltip("Card-face half height in demo px, used by the bottom-limit edge math (= card prefab face world height at scale 1 / 2 / pxToWorld). (demo: 105)")]
	public float floatStackCardHalfHeightPx = 105f;
	[Tooltip("Extra offset of the driven big shadow from slot 0, demo px (canvas y-down: +Y = downward). (demo: 0, 30)")]
	public Vector2 floatStackShadowOffset = new Vector2(0f, 30f);
	[Tooltip("Driven big shadow target alpha (0-1). The shadow is bound to the revealed card at a constant offset. (demo: 0.85)")]
	[Range(0f, 1f)] public float floatStackShadowOpacity = 0.85f;
	[Tooltip("Float Stack: the driven big shadow copies the revealed card's z rotation (attack tilt). Off = shadow stays axis-aligned while following. (plan-float-stack-shadow-follow-2026-08-16)")]
	public bool floatStackShadowFollowRotation = true;
	[Tooltip("Float Stack: anti-light direction of the attack-lift shadow offset, world xy (normalized at use). Default (1,-1) = screen right-down, from the prefab's PhysicalCardBigShadow local offset (0.15,-0.15). Tune in play mode.")]
	public Vector2 floatStackShadowFollowLiftDir = new Vector2(1f, -1f);
	[Tooltip("Float Stack: attack-lift shadow offset distance at full lift, world units. Ramps in with the attack wind-up, holds through the charge/overshoot, eases back on the return. Tune in play mode.")]
	public float floatStackShadowFollowLiftDistance = 0.3f;

	[Header("DYNAMIC ARC MIDPOINT")]
	[Tooltip("Compute the arc midpoint (showPos) dynamically from the current cascade deck shape. Off = legacy fixed showPos behavior byte-for-byte.")]
	public bool useDynamicArcMidpoint = true;
	[Tooltip("Normalized position along the cascade walk: 0 = front card, 1 = deepest tail")]
	[Range(0f, 1f)] public float arcMidpointCurveT = 0.5f;
	[Tooltip("World-space x/y offset added after the curve point (replaces hand-placing showPos)")]
	public Vector2 arcMidpointOffset = Vector2.zero;
	[Tooltip("Two-phase arc scale: current -> mid -> landing scale. Off = legacy single joined scale tween.")]
	public bool arcMidScaleEnabled = true;
	[Tooltip("Mid-arc display scale = physicalCardDeckSize * this multiplier")]
	public float arcMidScaleMultiplier = 1.2f;

	[Header("NEW CARD")]
	public Transform physicalCardNewTempCardPos;
	public Vector3 physicalCardNewTempCardSize;

	[Header("STATUS EFFECT CONSUME")]
	[Tooltip("World position where the consumed status effect projectile should fly to. Used by ConsumeOwnStatusEffect.")]
	public Transform statusEffectConsumePos;
	[Tooltip("Duration for new card to fly in from temp pos to peak position")]
	public float newCardFlyInDuration = 0.25f;

	[Header("DECK")]
	public GameObject physicalCardPrefab;
	public GameObject startCardPhysicalPrefab; // Start Card physical prefab (different appearance)
	public GameObject minionPhysicalPrefab; // Minion card physical prefab (different appearance)
	public Transform physicalCardDeckPos;
	public Vector3 physicalCardDeckSize;

	[Header("REVEAL")]
	public Transform physicalCardRevealPos;
	public Vector3 physicalCardRevealSize;
	[Tooltip("Min z gap the reveal-zone card keeps in front of the deck's front-most card (smaller z = closer to camera). 0 = auto: uses |zOffset|.")]
	public float revealZoneZGap = 0f;
	
	[Header("REVEAL TO DECK ANIMATION")]
	[Tooltip("Midpoint when card goes from reveal zone to deck bottom (arc trajectory)")]
	public Transform showPos;
	[Tooltip("Arc trajectory animation duration")]
	public float revealToDeckAnimDuration = 0.5f;
	[Tooltip("Arc trajectory ease type")]
	public Ease revealToDeckEase = Ease.InOutQuad;
	
	[Header("DECK MOVE")]
	[Tooltip("Arc fly duration for bury/stage deck-move animations")]
	public float deckMoveArcDuration = 0.5f;
	
	[Header("DESTROY")]
	[Tooltip("Target position for card destroy animation (graveyard position)")]
	public Transform gravePosition;
	[Tooltip("Card destroy animation duration")]
	public float cardDestroyAnimDuration = 0.3f;
	[Tooltip("Target size when card is destroyed")]
	public Vector3 cardDestroyTargetSize = new Vector3(0.1f, 0.1f, 0.1f);

	[Header("POP UP / SLOT IN")]
	[Tooltip("Vertical lift distance for Pop Up animation (world units)")]
	public float popUpYOffset = 1.5f;
	[Tooltip("Horizontal offset added to the Pop Up peak (world units, positive = right)")]
	public float popUpXOffset = 0f;
	[Tooltip("Z offset toward camera for Pop Up (negative = closer/frontmost)")]
	public float popUpZBoost = -1.0f;
	[Tooltip("Seconds between batch move launches (scaled by CombatAnimationSpeed). Desynchronizes parallel batch flights so z-crossings never coincide on screen (VISUAL-FIX 2026-08-29).")]
	public float batchMoveStagger = 0.06f;
	[Tooltip("Scale multiplier at Pop Up peak, relative to the card's resting scale (deck depth scale or reveal size, never the previous peak). Default 1.0 = pop up does not rescale, matching the reveal-zone card experience (reveal pop up scale / reveal card scale).")]
	public float popUpScaleMultiplier = 1f;
	[Tooltip("Time to reach Pop Up peak position")]
	public float popUpDuration = 0.25f;
	[Tooltip("Time to hold at Pop Up peak position before onComplete fires")]
	public float popUpHoldDuration = 0.25f;
	[Tooltip("Easing for Pop Up movement")]
	public Ease popUpEase = Ease.OutQuad;
	[Range(1f, 3f)]
	[Tooltip("Bounce overshoot of the reveal pop / new-card fly-in (Ease.OutBack amplitude; 1.7 = DOTween default, >2 makes the rebound visible on large travels; ignored by non-Back eases)")]
	public float popUpOvershoot = 2.2f;
	[Tooltip("Time to return to deck position in Slot In")]
	public float slotInDuration = 0.35f;
	[Tooltip("Easing for Slot In movement")]
	public Ease slotInEase = Ease.InOutQuad;
	[Tooltip("Optional custom curve for Slot In. If assigned, overrides slotInEase.")]
	public AnimationCurve slotInCurve;
	[Tooltip("Delay after hover before the card pops up (seconds). Not scaled by combat animation speed. 0 = pop up on the next frame after hover.")]
	public float hoverPopUpDelay = 0.1f;

	[Header("HOVER READ (pop-up inspection)")]
	[Tooltip("Half-width (world units) of the X retention band around the hovered deck card's SLOT centre. The hover survives while the cursor stays in the slot's Y band AND within slot.x +/- this value. <= 0 = legacy behaviour (X ignored: the whole screen row of that slot retains the hover). Derivation for the shipped scene: the band must reach the popped card's far edge = |popUpXOffset| (4) + card half width (about 0.85 at floatStackMinScale 0.55 .. 1.55 at scale 1) + margin => about 5.5-6.2, so 6 keeps the pop-up readable at every slot scale; go below about 5.5 and drifting onto the popped card releases the hover (still finite, never a loop). Plan: plans/plan-hover-retention-x-band-2026-09-14.md")]
	public float hoverRetentionXHalfWidth = 6f;
	[Tooltip("Hover spread: world-unit X displacement of the NEAREST neighbouring deck card, decaying with distance up to hoverSpreadReach. Neighbours part on both sides of the hovered card. 0 = off. FloatStack starting point: the pop slides the hovered card |popUpXOffset| = 4 to one side, so the neighbour on that side must clear 4 + both half widths (about 1.55 each) => about 7-8, otherwise the parted neighbour sits under the popped card. Plan: plans/plan-hover-card-spread-2026-09-14.md")]
	public float hoverSpreadX = 0f;
	[Tooltip("Hover spread on Y (the FloatStack stack axis): opens a vertical gap at the hovered slot instead of parting the stack sideways. 0 = off.")]
	public float hoverSpreadY = 0f;
	[Tooltip("Hover spread: how many neighbours per side are displaced. 1 = only the immediate neighbours, at full amount; 2 adds the next ones out at half amount. 0 = feature off.")]
	public int hoverSpreadReach = 1;

	[Header("DECK FOCUS / PEEL")]
	[Tooltip("Deprecated: the focus card moves to the cascade front slot (physicalCardDeckPos anchor). Kept for scene serialization compatibility only.")]
	public Transform deckFocusTargetPos;
	public float peelSlideDistance = 4f;
	public float deckShiftDuration = 0.3f;
	public float peelCardDuration = 0.18f;
	public float peelStaggerDelay = 0.04f;
	[Tooltip("Distance to move reveal zone card downward out of screen when peeling starts")]
	public float revealCardExitDistance = 6f;

	[Tooltip("Enable PeelDeck focus animation during attack")]
	public bool enablePeelDeck = true;

	// Physical card list (synced with combined deck zone updates)
	public List<GameObject> physicalCardsInDeck = new();
	
	// Physical card in reveal zone (stored separately to avoid confusion with deck)
	public GameObject physicalCardInRevealZone;

	// Dictionary mapping CardScript to Physical Card (maintain this mapping)
	private Dictionary<CardScript, GameObject> _cardScriptToPhysicalCache = new();
	private bool _cardScriptCacheDirty = true;

	// Deck focus runtime state
	private bool _isDeckFocused = false;
	private CardScript _currentFocusCard = null;
	// Focused segment count (0 = not focused). While peel-focused, the layout seams
	// (CalculatePositionAtIndex / GetDeckScaleAtIndex / GetCascadeJitterScale) use this
	// count instead of GetCascadeDeckCount(), so the focus card (unity index
	// _focusSegmentCount - 1) maps to cascadeIndex 0: the cascade front slot at the
	// physicalCardDeckPos anchor with the maximum cascade scale.
	private int _focusSegmentCount = 0;

	// Deck layout offset provider: keeps messy-deck decisions separate from pure position calculation.
	private DeckLayoutOffsetProvider _deckOffsetProvider;
	private List<GameObject> _peeledCards = new List<GameObject>();
	public bool IsDeckFocused => _isDeckFocused;

	// Hover spread anchor: the PHYSICAL card whose hover currently opens a gap in the deck
	// (see SetHoverSpreadAnchor). null = no spread. The centre index is resolved live from this
	// reference on every query, so deck reordering (ApplyAnimationResult, bury/stage, temp-card
	// inserts) can never leave a stale centre index behind.
	private GameObject _hoverSpreadAnchor;

	private void OnEnable()
	{
		if (combatManager == null)
			combatManager = CombatManager.Me;
		
	}

	#region Responsibility 1: Update physical card list based on logical zone

	/// <summary>
	/// Update physicalCardsInDeck order based on combined deck zone
	/// Note: Cards in revealZone are not added to this list, managed separately by physicalCardInRevealZone
	/// </summary>
	public void SyncPhysicalCardsWithCombinedDeck()
	{
		if (physicalCardsInDeck.Count == 0 && physicalCardInRevealZone == null)
		{
			// Debug.Log("[CombatUXManager] SyncPhysicalCardsWithCombinedDeck SKIPPED (empty)");
			return;
		}

		string deckBefore = "";
		for (int i = 0; i < physicalCardsInDeck.Count; i++)
		{
			deckBefore += "[" + i + "]" + physicalCardsInDeck[i].name + " ";
		}
		TestManager.Log("[CombatUXManager] SyncPhysicalCardsWithCombinedDeck START deckBefore=" + deckBefore);

		// Rebuild dictionary (includes cards from deck and reveal zone)
		BuildCardScriptToPhysicalDictionary();

		// Reorder physicalCardsInDeck based on combinedDeckZone
		physicalCardsInDeck.Clear();
		foreach (var logicalCard in combatManager.combinedDeckZone)
		{
			var cardScript = logicalCard.GetComponent<CardScript>();
			if (cardScript != null && _cardScriptToPhysicalCache.TryGetValue(cardScript, out var physicalCard))
			{
				physicalCardsInDeck.Add(physicalCard);
			}
		}

		// Note: Cards in reveal zone are not added to physicalCardsInDeck
		// It is managed separately by physicalCardInRevealZone, position controlled by separate reveal logic

		// FIX: If a card is in logical revealZone but not in physical reveal zone, sync it
		// (e.g. StageEffect sets revealZone directly without notifying UXManager)
		if (combatManager.revealZone != null)
		{
			var revealCardScript = combatManager.revealZone.GetComponent<CardScript>();
			if (revealCardScript != null && _cardScriptToPhysicalCache.TryGetValue(revealCardScript, out var revealPhysicalCard))
			{
				physicalCardsInDeck.Remove(revealPhysicalCard);
				physicalCardInRevealZone = revealPhysicalCard;
			}
		}

		string deckList = "";
		for (int i = 0; i < physicalCardsInDeck.Count; i++)
		{
			deckList += "[" + i + "]" + physicalCardsInDeck[i].name + " ";
		}
		TestManager.Log("[CombatUXManager] SyncPhysicalCardsWithCombinedDeck done. deckCount=" + physicalCardsInDeck.Count + " revealZone=" + (physicalCardInRevealZone != null ? physicalCardInRevealZone.name : "null") + " deck=" + deckList);
	}

	/// <summary>
	/// Move card from deck to reveal zone
	/// </summary>
	public void MovePhysicalCardToRevealZone(GameObject physicalCard, Action onComplete = null)
	{
		var physScript = physicalCard != null ? physicalCard.GetComponent<CardPhysObjScript>() : null;

		// Debug.Log("[CombatUXManager] MovePhysicalCardToRevealZone physical=" + (physicalCard != null ? physicalCard.name : "null") + " deckCountBefore=" + physicalCardsInDeck.Count);
		
		// Remove from deck
		physicalCardsInDeck.Remove(physicalCard);
		InvalidateCardScriptCache();

		// Store to reveal zone
		physicalCardInRevealZone = physicalCard;

		// Set reveal position
		if (physScript != null)
		{
			// If card is playing special animation, set pending reveal zone move
			// so that when special animation finishes, it goes directly to reveal zone
			// Reveal zone cards should be displayed cleanly without deck layout offset
			physScript.SetRotationImmediate(Quaternion.identity);
			// Face-down rule: entering the reveal zone flips the card face-up
			physScript.SetFaceUp(true, true);

			if (physScript.isPlayingSpecialAnimation)
			{
				physScript.pendingRevealZoneMove = true;
				physScript.pendingRevealPosition = GetRevealZonePosition();
				physScript.pendingRevealScale = GetRevealZoneScale();
				onComplete?.Invoke();
			}
			else
			{
				// VISUAL-FIX(2026-06-19): Block input and auto-reveal during reveal-zone flight
				//   Cause:    When a card in reveal zone is exiled, the next card is auto-revealed.
				//             If autoReveal is enabled, the card could be triggered while still
				//             tweening to the reveal zone, causing visual mismatch.
				//   Fix:      Treat reveal-zone movement like effect animations: block input and
				//             set isPlayingEffectAnimations until the card reaches reveal zone.
				//   Affects:  CombatUXManager, CombatManager, RevealCards flow
				//   Regress:  Exile the revealed card with autoReveal enabled; verify the next card
				//             reaches reveal zone before its effect triggers. Also verify normal
				//             reveal and Round Start Start Card shuffle still work.
				//   Related:  PRD exile-reveal-zone-lock-2026-06-19
				bool wasAlreadyLocked = combatManager != null && combatManager.isPlayingEffectAnimations;
				if (!wasAlreadyLocked && combatManager != null)
				{
					BlockInput(this);
					combatManager.isPlayingEffectAnimations = true;
				}

				Action wrappedOnComplete = () =>
				{
					// A2 (VISUAL-FIX 2026-07-18): re-clamp reveal z on landing. The entry z may have
					// been computed against a transient deck state, and the deck-layout tracking in
					// UpdateAllPhysicalCardTargets skips this tween while it plays. The tween is
					// finished here, so restarting the position tween inside the re-clamp is safe.
					ReClampRevealZoneTargetZ();
					// [RevealZDiag] temporary reproduction instrumentation (see LogRevealZoneZViolation)
					LogRevealZoneZViolation("RevealEntryLanded");
					if (!wasAlreadyLocked && combatManager != null)
					{
						UnblockInput(this);
						combatManager.isPlayingEffectAnimations = false;
					}
					onComplete?.Invoke();
				};

				physScript.SetTargetPosition(GetRevealZonePosition(), wrappedOnComplete);
				physScript.SetTargetScale(GetRevealZoneScale());
				physScript.SetTargetRotation(Quaternion.identity);
				// Float Stack: the card's own big shadow starts at its in-deck pose and
				// tweens to the deck anchor in sync with this reveal flight.
				TryDriveRevealBigShadow(physScript);
			}
		}
		else
		{
			onComplete?.Invoke();
		}
		// Update positions of remaining cards in deck
		UpdateAllPhysicalCardTargets();
	}

	/// <summary>
	/// Wait for special animation to finish, then move card to reveal zone
	/// </summary>
	private System.Collections.IEnumerator MoveToRevealZoneWhenReady(CardPhysObjScript physScript)
	{
		float timeout = 2f;
		float timer = 0f;
		while (physScript.isPlayingSpecialAnimation && timer < timeout)
		{
			yield return null;
			timer += Time.deltaTime;
		}
		physScript.SetTargetPosition(GetRevealZonePosition());
		physScript.SetTargetScale(GetRevealZoneScale());
	}

	/// <summary>
	/// Move card from reveal zone back to bottom of deck
	/// Use arc trajectory through showPos
	/// </summary>
	/// <param name="card">Logical card GameObject</param>
	/// <param name="onComplete">Animation complete callback (optional)</param>
	/// <summary>
	/// Move the card currently in reveal zone back to the deck at a specific index.
	/// index 0 = bottom (current behavior); the life-system bounce uses the queue-tail index
	/// (just above the Start Card).
	/// </summary>
	public void MoveRevealedCardToIndex(GameObject card, int index, Action onComplete = null)
	{
		GameObject physicalCard;

		// Determine if input is physical or logical card
		var cardScript = card.GetComponent<CardScript>();
		if (cardScript == null)
		{
			// Debug.LogWarning($"MoveRevealedCardToBottom: Card {card.name} has no CardScript");
			onComplete?.Invoke();
			return;
		}

		// Find physical card from logical card
		BuildCardScriptToPhysicalDictionary();
		physicalCard = GetPhysicalCardFromLogicalCard(cardScript);
		if (physicalCard == null)
		{
			// Debug.LogWarning($"MoveRevealedCardToBottom: Could not find physical card for {card.name}");
			onComplete?.Invoke();
			return;
		}

		// Face-down rule: returning to the deck covers the card (skipped for ever-revealed cards)
		var physForFlip = physicalCard.GetComponent<CardPhysObjScript>();
		if (physForFlip != null) physForFlip.SetFaceUp(false, true);

		// Clear reveal zone reference
		if (physicalCardInRevealZone == physicalCard)
		{
			physicalCardInRevealZone = null;
		}

		// Float Stack: the revealed card returns into the deck — fade its driven big
		// shadow out during the return flight.
		ReleaseDrivenBigShadow(false);

		// Add to deck at the requested index
		// VISUAL-FIX(2026-09-11): reveal-card return flight parked a staged card at the deck front forever
		//   Cause:    When a deferred round-start stage animation played after its staged card had
		//             already been revealed, ApplyAnimationResult (MoveToTopPopUpBatch) re-inserted
		//             the reveal-zone physical into physicalCardsInDeck while physicalCardInRevealZone
		//             still pointed at it. This method then Inserted the same physical AGAIN at the
		//             requested index without removing the earlier entry, so the list held the card
		//             twice; every UpdateAllPhysicalCardTargets gave the transform two conflicting
		//             targets and the duplicate's higher index (deck front) won last — the card sat
		//             parked at the staged slot while its logical card sat at the deck bottom, until
		//             the next shuffle's RebuildPhysicalDeckFromShuffledList silently purged it.
		//   Fix:      Remove before Insert so a stale re-insert can never duplicate the entry (a
		//             no-op in the normal flow, where the reveal-zone card is never in the list);
		//             ApplyAnimationResult's MoveToTop-family branches now clear the reveal
		//             reference before claiming the card, and CombatManager flushes round-start
		//             recorders before the reveal so the deferred-stage scenario cannot arise.
		//   Affects:  CombatUXManager.MoveRevealedCardToIndex, ApplyAnimationResult
		//             (MoveToTopBatch / MoveToTopPopUpBatch / MoveToTop), CombatManager
		//             (round-start flush in RevealCards).
		//   Regress:  WHITE_BANNER deck: trigger the Start Card shuffle; the banner stages a
		//             creature which then reveals next. The creature must return to its bottom
		//             slot on the following click and never re-appear parked at the deck front.
		//             Also regress any Stage card mid-round (StageSelf / FINAL_ESCORT armed
		//             round-end stage): staged card arcs to the deck front and is revealed first.
		physicalCardsInDeck.Remove(physicalCard);
		physicalCardsInDeck.Insert(Mathf.Clamp(index, 0, physicalCardsInDeck.Count), physicalCard);
		InvalidateCardScriptCache();
		// Debug.Log("[CombatUXManager] MoveRevealedCardToBottom inserted " + physicalCard.name + " at index 0 deckCount=" + physicalCardsInDeck.Count);

		var physScript = physicalCard.GetComponent<CardPhysObjScript>();

		// If an arc midpoint source exists (dynamic cascade midpoint or legacy showPos), use universal animation system
		if (showPos != null || IsDynamicArcMidpointActive(null))
		{
			// [Key Fix] When calculating target position, consider that one card will be revealed
			// At this time physicalCardsInDeck contains the card about to be revealed, but it will be removed when animation completes
			// So effectiveCount = physicalCardsInDeck.Count - 1 is needed to calculate correct position
			int effectiveCount = physicalCardsInDeck.Count - 1;
			if (effectiveCount < 1) effectiveCount = 1; // At least 1 to avoid calculation errors
			// Cascade + reveal-front counting: the -1 above (next card leaving for the reveal zone)
			// and the +1 from that card occupying the cascade front slot cancel out,
			// so the returned card lands at the deepest slot of the unchanged curve.
			if ((deckLayoutMode == DeckLayoutMode.Cascade || deckLayoutMode == DeckLayoutMode.ArcLoop) && revealCardCountsAsDeckFront)
				effectiveCount = physicalCardsInDeck.Count;
			// Float Stack: the returned card lands at the stack back slot (count = post-insert).
			// VISUAL-FIX(2026-09-12): FloatStack return-to-bottom landed one stack step too high
			//   Cause:    This branch used the raw post-insert count, but at this instant the NEXT
			//             card (revealed by the same click, right after PutRevealedCardToBottom) is
			//             still in physicalCardsInDeck and leaves it in MoveCardToRevealZone, while
			//             the FloatStack layout count never includes the reveal-zone card. The
			//             snapshot therefore predicted one slot deeper than the steady-state seam
			//             (repro: snapshot y=2.53 at count 14 vs seam y=2.23 at count 13): the return
			//             arc landed ~one stack step too high, and MoveCardWithAnimation's OnComplete
			//             SetTargetPosition re-pinned the stale value over the correct target the
			//             reveal flight's UpdateAllPhysicalCardTargets had already recorded, until
			//             the next full relayout (end of the next card's effect playback) corrected
			//             it. The Cascade branch's -1/+1 cancel above is only valid for
			//             Cascade/ArcLoop, whose layout count includes the reveal card as the front
			//             slot; FloatStack's does not.
			//   Fix:      Subtract the about-to-be-revealed card whenever a next reveal will
			//             actually pop one (combinedDeckZone.Count > 1 after the insert); a
			//             single-card deck keeps the raw count (no card leaves for the reveal).
			//   Affects:  CombatUXManager.MoveRevealedCardToIndex (FloatStack branch: arc target
			//             position, landing scale and jitter scale all derive from effectiveCount).
			//   Regress:  FloatStack deck: reveal a card, click again — the returned card must land
			//             exactly on the slot the next full relayout computes for its index (no
			//             visible downward correction when the next card's effect finishes).
			//             Cascade / ArcLoop / Linear unchanged. Single-card-deck edge keeps raw count.
			if (IsFloatStackLayoutActive)
				effectiveCount = combatManager != null && combatManager.combinedDeckZone != null && combatManager.combinedDeckZone.Count > 1
					? physicalCardsInDeck.Count - 1
					: physicalCardsInDeck.Count;
			
			// VISUAL-FIX(2026-07-17): Reveal-to-bottom must land on the cascade curve, not the raw linear fan.
			//   Cause:    This site duplicated the linear formula inline (xOffset*(effectiveCount-1)),
			//             bypassing the DeckPositionCalculator seam. Rerouted through the calculator
			//             (index 0 = deck bottom); legacy path is numerically identical.
			//   Affects:  MoveRevealedCardToBottom (second-click reveal-to-bottom arc).
			//   Regress:  Reveal a card and click again; the card arcs to the cascade tail end
			//             (or the legacy linear bottom when deckLayoutMode = Linear).
			Vector3 targetPos = DeckPositionCalculator.CalculatePositionAtIndex(
				index, effectiveCount, physicalCardDeckPos.position, xOffset, yOffset, zOffset, BuildCascadeConfig(), BuildArcLoopConfig(), BuildFloatStackConfig());

			// Apply per-card layout offset (scaled down for deep cascade cards)
			if (physScript != null)
			{
				if (randomizeOffsetOnReturnFromReveal)
				{
					_deckOffsetProvider.AssignOffset(physScript);
				}
				targetPos += _deckOffsetProvider.GetPositionOffset(physScript) * GetCascadeJitterScale(index, effectiveCount);
			}
			// [ReturnYDiag] compare against the UpdateAllPhysicalCardTargets seam at the same deck state
			TestManager.Log("[CombatUXManager][ReturnYDiag] snapshot card=" + physicalCard.name + " index=" + index + " count=" + physicalCardsInDeck.Count + " effectiveCount=" + effectiveCount + " layoutCount=" + GetLayoutDeckCount() + " curPos=" + physicalCard.transform.position + " targetPos=" + targetPos);

			Action wrappedOnComplete = () =>
			{
				if (physScript != null)
				{
					physScript.SetTargetRotation(GetFinalDeckRotationForCard(physScript));
				}
				onComplete?.Invoke();
			};

			var config = new CardMoveConfig
			{
				moveType = CardMoveType.ToPosition, // Use ToPosition to apply the corrected position
				customTarget = targetPos,
				duration = CombatAnimationSpeed.ScaleDuration(revealToDeckAnimDuration),
				useArc = true,
				// arcMidpoint left null: the seam resolves the dynamic cascade midpoint (or legacy showPos fallback)
				ease = revealToDeckEase,
				// Cascade: land at the deepest tail scale (uniform deck size when the flag is off)
				targetScaleOverride = GetDeckScaleAtIndex(index, effectiveCount),
				onComplete = wrappedOnComplete
			};
			// VISUAL-FIX(2026-08-30): Reveal-to-bottom return flight ignores the in-flight peel-deck restore
			//   Cause:    ReleaseDeckFocus starts RestoreDeckFocusCoroutine fire-and-forget and input
			//             unblocks the same frame while the restore tweens (raw transform.DOMove/DOScale)
			//             still run. The next click's PutRevealedCardToBottom -> MoveRevealedCardToIndex
			//             then started the return arc immediately: no IsDeckFocused guard (unlike
			//             PlayRequestCoroutine's deck-move guard) and no pendingRevealZoneMove-style
			//             deferral (unlike the reveal flight); MoveCardWithAnimation's KillTweens only
			//             kills physScript-tracked tweens, so the restore's delayed reveal-card DOMove
			//             fought the arc and dragged the card back toward the reveal position after it
			//             had landed at the deck bottom.
			//   Fix:      Bookkeeping (deck insert / reveal-zone clear / cover flip / target snapshot)
			//             stays immediate; only MoveCardWithAnimation is deferred until _isDeckFocused
			//             clears (restore finished its tweens and its final UpdateAllPhysicalCardTargets),
			//             so at flight start no restore tween is left on the card to fight.
			//   Affects:  CombatUXManager.MoveRevealedCardToIndex (reveal-card return-to-bottom and the
			//             life-bounce MoveRevealedCardToIndex call)
			//   Regress:  Deck with an off-reveal attack card (e.g. SPIKE_SKELETON): after the attack
			//             batch ends, click again within the restore window (~0.2-0.8s). The returned
			//             card waits face-down at the reveal position until the deck finishes restoring,
			//             then arcs once to the bottom slot with no bounce back to the reveal position.
			//             Non-focused reveals unchanged (immediate arc).
			if (_isDeckFocused)
			{
				// [ReturnYDiag] proves/disproves the deferred-flight window is involved
				TestManager.Log("[CombatUXManager][ReturnYDiag] return flight DEFERRED (deck focused) card=" + physicalCard.name + " curPos=" + physicalCard.transform.position);
				StartCoroutine(PlayRevealedCardReturnFlightWhenRestoreCompletes(card, physicalCard, config, onComplete));
				return;
			}
			MoveCardWithAnimation(card, config);
		}
		else
		{
			// showPos not configured, use normal animation
			UpdateAllPhysicalCardTargets();
			onComplete?.Invoke();
		}
	}

	/// <summary>
	/// Move the card currently in reveal zone back to bottom of deck.
	/// </summary>
	public void MoveRevealedCardToBottom(GameObject card, Action onComplete = null)
	{
		MoveRevealedCardToIndex(card, 0, onComplete);
	}

	/// <summary>
	/// Deferred reveal-card return flight: waits until the in-flight peel-deck restore
	/// (RestoreDeckFocusCoroutine) has finished, then starts the snapshotted arc.
	/// ReleaseDeckFocus always starts the restore before input unblocks, so !_isDeckFocused
	/// here means the restore tweens completed and its final UpdateAllPhysicalCardTargets ran;
	/// no restore tween can remain on the card to fight the flight. Only the visual flight
	/// is deferred — MoveRevealedCardToIndex already applied the bookkeeping and the target
	/// snapshot at call time, keeping the effectiveCount arithmetic order-dependent-correct.
	/// </summary>
	private IEnumerator PlayRevealedCardReturnFlightWhenRestoreCompletes(GameObject card, GameObject physicalCard, CardMoveConfig config, Action onComplete)
	{
		yield return new WaitUntil(() => !_isDeckFocused);
		if (card == null || physicalCard == null)
		{
			onComplete?.Invoke();
			yield break;
		}
		MoveCardWithAnimation(card, config);
	}

	#endregion

	#region Universal card move animation system

	/// <summary>
	/// Universal card move method - move card based on configuration
	/// </summary>
	/// <param name="logicalCard">Logical card GameObject</param>
	/// <param name="config">Move config</param>
	public void MoveCardWithAnimation(GameObject logicalCard, CardMoveConfig config)
	{
		if (logicalCard == null || config == null) return;

		var cardScript = logicalCard.GetComponent<CardScript>();
		if (cardScript == null) return;

		// Get physical card
		BuildCardScriptToPhysicalDictionary();
		var physicalCard = GetPhysicalCardFromLogicalCard(cardScript);
		if (physicalCard == null)
		{
			// Debug.LogWarning("[CombatUXManager] MoveCardWithAnimation physicalCard NOT FOUND for " + logicalCard.name);
			return;
		}

		var physScript = physicalCard.GetComponent<CardPhysObjScript>();
		if (physScript == null) return;

		// Face-down rule: moves that land in the deck cover the card (stage popup / reveal paths
		// flip up separately). The ToTop subcase heading to the reveal zone stays face-up.
		bool landsInRevealZone = config.moveType == CardMoveType.ToTop
			&& physScript.cardImRepresenting != null
			&& combatManager.revealZone == physScript.cardImRepresenting.gameObject;
		if (!landsInRevealZone
			&& (config.moveType == CardMoveType.ToBottom || config.moveType == CardMoveType.ToIndex || config.moveType == CardMoveType.ToTop))
		{
			physScript.SetFaceUp(false, true);
		}

		// Kill existing tweens from UpdateAllPhysicalCardTargets to prevent conflict with special animation
		physScript.KillTweens();

		// Calculate target position
		Vector3 targetPosition;
		switch (config.moveType)
		{
			case CardMoveType.ToTop:
				// if reveal zone is me, move to reveal zone instead of deck top
				if (combatManager.revealZone == physScript.cardImRepresenting.gameObject)
				{
					targetPosition = GetRevealZonePosition();
				}
				else
				{
					targetPosition = GetFinalDeckPositionForCard(physScript, physicalCardsInDeck.Count - 1);
				}
				break;
			case CardMoveType.ToBottom:
			{
				targetPosition = GetFinalDeckPositionForCard(physScript, 0);
				break;
			}
			case CardMoveType.ToIndex:
				targetPosition = GetFinalDeckPositionForCard(physScript, config.targetIndex);
				break;
			case CardMoveType.ToPosition:
				targetPosition = config.customTarget ?? physicalCard.transform.position;
				break;
			case CardMoveType.ToGrave:
				targetPosition = gravePosition != null ? gravePosition.position : physicalCard.transform.position;
				break;
			default:
				targetPosition = physicalCard.transform.position;
				break;
		}

		// Determine arc midpoint: dynamic cascade-curve point, explicit override, or legacy showPos
		bool dynamicArc = IsDynamicArcMidpointActive(config.arcMidpoint);
		Vector3 arcMidpoint = Vector3.zero;
		bool shouldUseArc = config.useArc && config.moveType != CardMoveType.ToGrave
			&& TryGetArcMidpointPosition(config.arcMidpoint, physicalCard.transform.position, targetPosition, out arcMidpoint);
		// VISUAL-FIX(2026-08-29): Batch cards bleed text through each other at the shared arc apex
		//   Cause:    With useDynamicArcMidpoint off, every arc apex = showPos x/y (shared by all
		//             cards) + z = (start.z + target.z) / 2. Batch cards launch simultaneously, and
		//             two cards whose relative deck order reverses compute the SAME midpoint z, so
		//             they fully overlap at the apex. Card text children sit at local z -0.02..-0.06
		//             in front of their face, so the back card's text bleeds through the front card's
		//             face whenever the z gap shrinks below ~0.06 (an exact tie always bleeds).
		//   Fix:      CardMoveConfig.apexZOffset lets batch callers keep a strict per-card z order
		//             at the apex (zOffset step per final deck index rank), and
		//             CardMoveConfig.startDelay staggers batch launches so cards never converge
		//             on the apex at the same moment.
		//   Affects:  MoveCardWithAnimation (Bury/Stage/Delay ToIndex moves), RecorderAnimationPlayer batch handlers
		//   Regress:  Bury/Stage 2+ cards in one batch (e.g. BuryNextXCards); mid-arc the batch
		//             cards must stay strictly z-ordered with no text bleed-through, still land at
		//             their correct deck slots, and take off staggered instead of in one clump.
		if (shouldUseArc)
		{
			arcMidpoint.z += config.apexZOffset;
		}

		// Callback: Animation start
		config.onStart?.Invoke();

		// Mark that special animation is playing
		physScript.BeginSpecialAnimation(true);

		// Block input during effect animation
		BlockInput(this);

		AnimationStateTracker.me?.RegisterAnimation();

		int actualPhysIndex = physicalCardsInDeck.IndexOf(physicalCard);
		TestManager.Log("[CombatUXManager] MoveCardWithAnimation START logical=" + logicalCard.name + " moveType=" + config.moveType + " targetIndex=" + config.targetIndex + " targetPos=" + targetPosition + " physical=" + physicalCard.name + " actualPhysIndex=" + actualPhysIndex + " deckCount=" + physicalCardsInDeck.Count + " physCurrentPos=" + physicalCard.transform.position + " isPending=" + physScript.isPendingSlotIn);

		// Create animation sequence
		Sequence moveSequence = DOTween.Sequence();
		float scaledDuration = CombatAnimationSpeed.ScaleDuration(config.duration);

		if (shouldUseArc)
		{
			// Arc trajectory: Current -> Midpoint -> Target
			// VISUAL-FIX(2026-06-14): showPos z was fixed at -80, causing cards to jump far away mid-arc.
			//   Fix: use midpoint z between current card and target, keep showPos x/y.
			//   Affects: MoveCardToTop, MoveCardToBottom, MoveCardToIndex, MoveRevealedCardToBottom.
			//   Regress: Stage/Bury/Reveal-to-bottom animations should remain visible and land in correct order.
			float halfDuration = scaledDuration * 0.5f;
			moveSequence.Append(
				physicalCard.transform.DOMove(arcMidpoint, halfDuration).SetEase(config.ease)
			);
			moveSequence.Append(
				physicalCard.transform.DOMove(targetPosition, halfDuration).SetEase(config.ease)
			);
		}
		else
		{
			// Straight trajectory
			moveSequence.Append(
				physicalCard.transform.DOMove(targetPosition, scaledDuration).SetEase(config.ease)
			);
		}

		// VISUAL-FIX(2026-07-17): Deck-bound moves must land at the card's cascade depth scale.
		//   Cause:    Every move tweened scale to the uniform physicalCardDeckSize, stomping the
		//             per-index cascade scale (card visibly "breathes" after landing).
		//   Affects:  MoveCardWithAnimation (Bury/Stage/Delay ToTop/ToBottom/ToIndex), ToPosition override.
		//   Regress:  With cascade on, Bury/Stage a card; its scale lands at its depth scale directly.
		Vector3 targetScale;
		switch (config.moveType)
		{
			case CardMoveType.ToGrave:
				targetScale = cardDestroyTargetSize;
				break;
			case CardMoveType.ToTop:
				// Reveal-zone bound subcase keeps the legacy uniform deck size;
				// the completion handler swaps in pendingRevealScale anyway.
				targetScale = (combatManager.revealZone == physScript.cardImRepresenting.gameObject)
					? physicalCardDeckSize
					: GetDeckScaleAtIndex(physicalCardsInDeck.Count - 1);
				break;
			case CardMoveType.ToBottom:
				targetScale = GetDeckScaleAtIndex(0);
				break;
			case CardMoveType.ToIndex:
				targetScale = GetDeckScaleAtIndex(config.targetIndex);
				break;
			default: // ToPosition
				targetScale = config.targetScaleOverride ?? physicalCardDeckSize;
				break;
		}
		// Dynamic arc: two-phase scale (current -> mid-arc display scale -> landing scale).
		// Legacy/explicit-override paths keep the single joined scale tween byte-for-byte.
		if (dynamicArc && arcMidScaleEnabled && shouldUseArc)
		{
			float halfDuration = scaledDuration * 0.5f;
			moveSequence.Insert(0f, physicalCard.transform.DOScale(GetArcMidScale(), halfDuration).SetEase(config.ease));
			moveSequence.Insert(halfDuration, physicalCard.transform.DOScale(targetScale, halfDuration).SetEase(config.ease));
		}
		else
		{
			moveSequence.Join(
				physicalCard.transform.DOScale(targetScale, scaledDuration).SetEase(config.ease)
			);
		}

		// Animation complete callback
		// [ReturnYDiag] seqCompleted lets the OnKill probe distinguish natural completion from a mid-flight kill.
		bool seqCompleted = false;
		moveSequence.OnComplete(() =>
		{
			seqCompleted = true;
			TestManager.Log("[CombatUXManager][ReturnYDiag] moveSequence COMPLETE logical=" + logicalCard.name + " moveType=" + config.moveType + " targetIndex=" + config.targetIndex + " finalPos=" + physicalCard.transform.position + " finalTargetPos=" + targetPosition);
			AnimationStateTracker.me?.CompleteAnimation();
			UnblockInput(this);

			physScript.isPlayingSpecialAnimation = false;
			physScript.isPoppedUp = false;

			// If pending reveal zone move, go directly to reveal zone instead of default target
			if (physScript.pendingRevealZoneMove)
			{
				physScript.SetTargetPosition(physScript.pendingRevealPosition);
				physScript.SetTargetScale(physScript.pendingRevealScale);
				physScript.pendingRevealZoneMove = false;
			}
			else
			{
				physScript.SetTargetPosition(targetPosition);
				physScript.SetTargetScale(targetScale);
				// Apply deck layout rotation only when landing back in the deck
				bool landingInRevealZone = combatManager.revealZone == physScript.cardImRepresenting.gameObject;
				if (config.moveType != CardMoveType.ToGrave
				    && config.moveType != CardMoveType.ToPosition
				    && !landingInRevealZone)
				{
					physScript.SetTargetRotation(GetFinalDeckRotationForCard(physScript));
				}
			}

			if (config.destroyAfterMove)
			{
				Destroy(physicalCard);
			}

			config.onComplete?.Invoke();
		});
		// [ReturnYDiag] fires only when the sequence was killed before completing naturally.
		moveSequence.OnKill(() =>
		{
			if (!seqCompleted)
				TestManager.LogWarning("[CombatUXManager][ReturnYDiag] moveSequence KILLED MID-FLIGHT logical=" + logicalCard.name + " moveType=" + config.moveType + " pos=" + physicalCard.transform.position + " target=" + targetPosition);
		});

		// Batch launch stagger: hold the card at its current pose for startDelay seconds before
		// the flight starts. PrependInterval is applied last so it pushes the whole timeline
		// (move + Joined/Inserted scale tweens stay in sync with each other).
		if (config.startDelay > 0f)
		{
			moveSequence.PrependInterval(config.startDelay);
		}

		moveSequence.Play();
	}

	/// <summary>
	/// Move card to top of deck
	/// </summary>
	public void MoveCardToTop(GameObject logicalCard, float duration = 0.5f, bool useArc = true, Action onComplete = null)
	{
		MoveCardWithAnimation(logicalCard, CardMoveConfig.ToTop(duration, useArc, onComplete));
	}

	/// <summary>
	/// Move card to bottom of deck
	/// </summary>
	public void MoveCardToBottom(GameObject logicalCard, float duration = 0.5f, bool useArc = true, Action onComplete = null)
	{
		MoveCardWithAnimation(logicalCard, CardMoveConfig.ToBottom(duration, useArc, onComplete));
	}

	/// <summary>
	/// Move card to specified index position
	/// </summary>
	public void MoveCardToIndex(GameObject logicalCard, int index, float duration = 0.5f, bool useArc = true, Action onComplete = null, float apexZOffset = 0f, float startDelay = 0f)
	{
		// Debug.Log("[CombatUXManager] MoveCardToIndex called logical=" + (logicalCard != null ? logicalCard.name : "null") + " requestedIndex=" + index + " deckCount=" + physicalCardsInDeck.Count);
		MoveCardWithAnimation(logicalCard, CardMoveConfig.ToIndex(index, duration, useArc, onComplete, apexZOffset, startDelay));
	}

	/// <summary>
	/// Returns showPos's x/y but with z set to the midpoint between start and target.
	/// Used for arc trajectory so cards don't fly to the fixed scene z of showPos.
	/// </summary>
	/// <summary>
	/// Returns a midpoint whose x/y come from baseMidpointPosition but z is the midpoint
	/// between startPosition and targetPosition. Used for arc trajectory so cards don't fly
	/// to the fixed scene z of showPos.
	/// </summary>
	private Vector3 GetArcMidpoint(Vector3 baseMidpointPosition, Vector3 startPosition, Vector3 targetPosition)
	{
		Vector3 mid = baseMidpointPosition;
		mid.z = (startPosition.z + targetPosition.z) * 0.5f;
		return mid;
	}

	/// <summary>
	/// True when the dynamic arc midpoint path is active for this move: cascade layout on,
	/// useDynamicArcMidpoint on, and no explicit CardMoveConfig.arcMidpoint override.
	/// </summary>
	private bool IsDynamicArcMidpointActive(Transform explicitOverride)
	{
		return explicitOverride == null && useDynamicArcMidpoint && deckLayoutMode != DeckLayoutMode.Linear;
	}

	/// <summary>
	/// Arc midpoint for deck-bound flights. Dynamic path: point at arcMidpointCurveT along the
	/// cascade walk (same anchor, direction mirror and pxToWorld as the layout seam, so
	/// revealCardCountsAsDeckFront carries over) plus arcMidpointOffset;
	/// z = midpoint of start/target z (same rule as GetArcMidpoint). explicitOverride always wins
	/// for back-compat; otherwise falls back to the legacy showPos-based midpoint. Returns false
	/// when no arc point exists (caller then flies straight).
	/// </summary>
	private bool TryGetArcMidpointPosition(Transform explicitOverride, Vector3 startPosition, Vector3 targetPosition, out Vector3 midpoint)
	{
		if (explicitOverride != null)
		{
			midpoint = GetArcMidpoint(explicitOverride.position, startPosition, targetPosition);
			return true;
		}
		if (IsDynamicArcMidpointActive(null))
		{
			int count = IsFloatStackLayoutActive ? physicalCardsInDeck.Count : GetCascadeDeckCount();
			Vector3 basePos = physicalCardDeckPos.position;
			float midX;
			float midY;
			if (IsFloatStackLayoutActive)
			{
				// Float Stack: arc midpoint above the stack back slot (one step beyond it).
				midX = basePos.x;
				midY = basePos.y + DeckFloatStackLayout.ComputeArcMidYPx(count, BuildFloatStackLayoutParams()) * floatStackPxToWorld;
			}
			else if (IsArcLoopLayoutActive)
			{
				// Arc Loop: slot offsets are already final (tilt/mirror baked in), no direction mirror.
				Vector2 offset = DeckArcLoopLayout.ComputeOffsetAtCurveT(count, arcMidpointCurveT, BuildArcLoopLayoutParams(), arcLoopPxToWorld);
				midX = basePos.x + offset.x;
				midY = basePos.y + offset.y;
			}
			else
			{
				Vector2 offset = DeckCascadeLayout.ComputeOffsetAtCurveT(count, arcMidpointCurveT, BuildCascadeLayoutParams(), cascadePxToWorld);
				float signX = cascadeDirection.x >= 0f ? 1f : -1f;
				float signY = cascadeDirection.y >= 0f ? 1f : -1f;
				midX = basePos.x + offset.x * signX;
				midY = basePos.y + offset.y * signY;
			}
			midpoint = new Vector3(
				midX + arcMidpointOffset.x,
				midY + arcMidpointOffset.y,
				(startPosition.z + targetPosition.z) * 0.5f);
			return true;
		}
		if (showPos != null)
		{
			midpoint = GetArcMidpoint(showPos.position, startPosition, targetPosition);
			return true;
		}
		midpoint = Vector3.zero;
		return false;
	}

	/// <summary>
	/// Mid-arc display scale for two-phase arc tweens: physicalCardDeckSize * arcMidScaleMultiplier.
	/// </summary>
	private Vector3 GetArcMidScale()
	{
		return physicalCardDeckSize * arcMidScaleMultiplier;
	}

	/// <summary>
	/// Scene-view aid: draws the dynamic arc midpoint for the current deck count so
	/// arcMidpointCurveT / arcMidpointOffset can be tuned visually.
	/// </summary>
	private void OnDrawGizmosSelected()
	{
		if (!useDynamicArcMidpoint || deckLayoutMode == DeckLayoutMode.Linear) return;
		if (physicalCardDeckPos == null) return;
		int count = IsFloatStackLayoutActive ? physicalCardsInDeck.Count : GetCascadeDeckCount();
		if (count < 1) return;
		Vector3 pos = physicalCardDeckPos.position;
		if (IsFloatStackLayoutActive)
		{
			// Float Stack: midpoint above the stack back slot (see TryGetArcMidpointPosition).
			pos.y += DeckFloatStackLayout.ComputeArcMidYPx(count, BuildFloatStackLayoutParams()) * floatStackPxToWorld + arcMidpointOffset.y;
			pos.x += arcMidpointOffset.x;
		}
		else if (IsArcLoopLayoutActive)
		{
			// Arc Loop: slot offsets are already final (tilt/mirror baked in).
			Vector2 offset = DeckArcLoopLayout.ComputeOffsetAtCurveT(count, arcMidpointCurveT, BuildArcLoopLayoutParams(), arcLoopPxToWorld);
			pos.x += offset.x + arcMidpointOffset.x;
			pos.y += offset.y + arcMidpointOffset.y;
		}
		else
		{
			Vector2 offset = DeckCascadeLayout.ComputeOffsetAtCurveT(count, arcMidpointCurveT, BuildCascadeLayoutParams(), cascadePxToWorld);
			float signX = cascadeDirection.x >= 0f ? 1f : -1f;
			float signY = cascadeDirection.y >= 0f ? 1f : -1f;
			pos.x += offset.x * signX + arcMidpointOffset.x;
			pos.y += offset.y * signY + arcMidpointOffset.y;
		}
		Gizmos.color = Color.cyan;
		Gizmos.DrawWireSphere(pos, 0.25f);
	}


	/// <summary>
	/// Batch animation: arc via showPos to pop-up peak, then slot in to deck top.
	/// Phase 1: all cards arc in parallel to their pop-up peaks.
	/// Phase 2: all cards slot in in parallel to their final deck top positions.
	/// </summary>
	/// <remarks>
	/// targetIndices here are the FINAL deck indices (computed by RecorderAnimationPlayer
	/// after ApplyAnimationResult). This method cannot resolve indices itself because
	/// Phase 1 needs every card's final position up-front to calculate pop-up peaks.
	/// </remarks>
	public void MoveCardToTopPopUpBatch(List<GameObject> logicalCards, List<int> targetIndices,
	    float duration, Action onComplete = null)
	{
		if (logicalCards == null || logicalCards.Count == 0)
		{
			onComplete?.Invoke();
			return;
		}

		int totalCount = logicalCards.Count;
		int phase1Done = 0;
		int phase2Done = 0;

		// VISUAL-FIX(2026-06-09): MoveCardToTopPopUpBatch registers N animations but only completes 1
		//   Cause:    RegisterAnimation and BlockInput were inside the Phase 1 loop (called per card),
		//             but CompleteAnimation and UnblockInput were only called once when the whole batch finished.
		//             This caused AnimationStateTracker.pending to grow and IsInputBlocked to stay true forever.
		//   Affects:  MoveCardToTopPopUpBatch, AnimationStateTracker, CombatManager.IsInputBlocked
		//   Regress:  Stage 2+ cards (e.g. BOOSTER afterShuffle→Stage); verify pending returns to 0
		//             and input is unblocked after animation completes.
		// Register a single animation batch for the entire pop-up + slot-in operation.
		// Do NOT call per-card: RegisterAnimation/BlockInput must balance with CompleteAnimation/UnblockInput.
		AnimationStateTracker.me?.RegisterAnimation();
		BlockInput(this);

		// VISUAL-FIX(2026-08-29): Stage batch cards bleed text through each other at the shared arc apex
		//   Cause:    All Phase 1 arcs launch together and converge on the shared arc apex
		//             (showPos x/y, z = (start.z + peak.z) / 2). When two cards' peak z difference
		//             cancels their start z difference, they hit the apex at the SAME z and fully
		//             overlap; the back card's text child (local z -0.02..-0.06 in front of its
		//             face) bleeds through the front card's face.
		//   Fix:      (1) Apex z keeps a strict per-card order: one zOffset step per finalIndex
		//             rank (same sign convention as the deck layout z formula); (2) launches are
		//             staggered by batchMoveStagger so cards pass the apex at different times.
		//   Affects:  MoveCardToTopPopUpBatch (StageEffect batch stage)
		//   Regress:  Stage 2+ cards in one batch; mid-arc they must never fully overlap and no
		//             text may bleed through the front card; every card still reaches its peak,
		//             and Phase 2 slot-in lands each card at its final deck top index.
		int minFinalIndex = int.MaxValue;
		for (int i = 0; i < totalCount; i++)
		{
			minFinalIndex = Mathf.Min(minFinalIndex, targetIndices[i]);
		}
		float scaledLaunchStagger = CombatAnimationSpeed.ScaleDuration(batchMoveStagger);

		// Phase 1: Arc to pop-up peak (parallel)
		for (int i = 0; i < totalCount; i++)
		{
			var logicalCard = logicalCards[i];
			int finalIndex = targetIndices[i];

			var cardScript = logicalCard.GetComponent<CardScript>();
			if (cardScript == null) { phase1Done++; phase2Done++; continue; }

			BuildCardScriptToPhysicalDictionary();
			var physicalCard = GetPhysicalCardFromLogicalCard(cardScript);
			if (physicalCard == null) { phase1Done++; phase2Done++; continue; }

			var physScript = physicalCard.GetComponent<CardPhysObjScript>();
			if (physScript == null) { phase1Done++; phase2Done++; continue; }

			physScript.KillTweens();
			physScript.BeginSpecialAnimation(true);
			// Face-down rule: staged cards flip face-up during the arc and stay up on deck top
			physScript.SetFaceUp(true, true);

			// Compute peak from FINAL deck position
			Vector3 deckPos = CalculateAnimationPositionAtIndex(finalIndex);
			Vector3 peakPos = deckPos + Vector3.up * popUpYOffset;
			peakPos.x += popUpXOffset;
			peakPos.z += popUpZBoost;
			Vector3 peakScale = GetPopUpPeakScale(physScript);

			// Arc via the dynamic cascade midpoint (or legacy showPos fallback)
			Sequence arcSeq = DOTween.Sequence();
			float scaledDuration = CombatAnimationSpeed.ScaleDuration(duration);
			float halfDuration = scaledDuration * 0.5f;
			bool dynamicArc = IsDynamicArcMidpointActive(null);

			if (TryGetArcMidpointPosition(null, physicalCard.transform.position, peakPos, out Vector3 arcMidpoint))
			{
				// VISUAL-FIX(2026-06-14): showPos z fixed at -80 caused Stage arc to jump far away.
				//   Fix: arc midpoint z = midpoint of current card z and peak z.
				// VISUAL-FIX(2026-08-29): offset the apex z by finalIndex rank so batch cards keep
				//   a strict z order at the shared apex (higher finalIndex = front = smaller z).
				arcMidpoint.z -= zOffset * (finalIndex - minFinalIndex);
				arcSeq.Append(physicalCard.transform.DOMove(arcMidpoint, halfDuration).SetEase(Ease.OutQuad));
				arcSeq.Append(physicalCard.transform.DOMove(peakPos, halfDuration).SetEase(Ease.InOutQuad));
			}
			else
			{
				// No arc midpoint source: straight line to peak
				arcSeq.Append(physicalCard.transform.DOMove(peakPos, scaledDuration).SetEase(Ease.OutQuad));
			}

			// Dynamic arc: two-phase scale (current -> mid-arc display scale -> peak scale).
			if (dynamicArc && arcMidScaleEnabled)
			{
				arcSeq.Insert(0f, physicalCard.transform.DOScale(GetArcMidScale(), halfDuration).SetEase(Ease.OutQuad));
				arcSeq.Insert(halfDuration, physicalCard.transform.DOScale(peakScale, halfDuration).SetEase(Ease.OutQuad));
			}
			else
			{
				arcSeq.Join(physicalCard.transform.DOScale(peakScale, scaledDuration).SetEase(Ease.OutQuad));
			}

			arcSeq.OnComplete(() =>
			{
				phase1Done++;
				if (phase1Done >= totalCount)
				{
					// All cards reached peak — start Phase 2
					StartSlotInPhase();
				}
			});
			// VISUAL-FIX(2026-08-29): launch stagger. PrependInterval is applied after all
			// Appends/Inserts so it pushes the whole timeline (arc move + scale tweens stay in sync).
			if (i > 0 && scaledLaunchStagger > 0f)
			{
				arcSeq.PrependInterval(i * scaledLaunchStagger);
			}
			arcSeq.Play();
		}

		void StartSlotInPhase()
		{
			for (int i = 0; i < totalCount; i++)
			{
				var logicalCard = logicalCards[i];
				int finalIndex = targetIndices[i];

				var cardScript = logicalCard.GetComponent<CardScript>();
				if (cardScript == null) { phase2Done++; continue; }

				var physicalCard = GetPhysicalCardFromLogicalCard(cardScript);
				if (physicalCard == null) { phase2Done++; continue; }

				var physScript = physicalCard.GetComponent<CardPhysObjScript>();
				if (physScript == null) { phase2Done++; continue; }

				// Cascade: GetFinalDeckPositionForCard consolidates layout + scale-aware jitter;
				// slot-in must land at the card's cascade depth scale, not the uniform deck size.
				Vector3 targetPos = GetFinalDeckPositionForCard(physScript, finalIndex);
				Quaternion targetRot = GetFinalDeckRotationForCard(physScript);
				Vector3 targetScale = GetDeckScaleAtIndex(finalIndex);
				float scaledSlotInDuration = CombatAnimationSpeed.ScaleDuration(slotInDuration);

				Sequence slotSeq = DOTween.Sequence();
				slotSeq.Append(ApplySlotInEase(physicalCard.transform.DOMove(targetPos, scaledSlotInDuration)));
				slotSeq.Join(ApplySlotInEase(physicalCard.transform.DOScale(targetScale, scaledSlotInDuration)));
				slotSeq.Join(ApplySlotInEase(physicalCard.transform.DOLocalRotate(targetRot.eulerAngles, scaledSlotInDuration)));
				slotSeq.OnComplete(() =>
				{
					physScript.isPlayingSpecialAnimation = false;
					physScript.isPoppedUp = false;
					physScript.SetTargetPosition(targetPos);
					physScript.SetTargetScale(targetScale);
					physScript.SetTargetRotation(targetRot);

					phase2Done++;
					if (phase2Done >= totalCount)
					{
						AnimationStateTracker.me?.CompleteAnimation();
						UnblockInput(this);
						onComplete?.Invoke();
					}
				});
				slotSeq.Play();
			}
		}
	}

	#region Cascade Deck Layout helpers

	/// <summary>
	/// Build the pure-math cascade params from the serialized Inspector fields.
	/// </summary>
	private DeckCascadeLayout.Params BuildCascadeLayoutParams()
	{
		return new DeckCascadeLayout.Params
		{
			shrinkCount = cascadeShrinkCount,
			minScale = cascadeMinScale,
			scalePower = cascadeScalePower,
			startSpacingX = cascadeStartSpacing.x,
			startSpacingY = cascadeStartSpacing.y,
			minSpacingX = cascadeMinSpacing.x,
			minSpacingY = cascadeMinSpacing.y,
			spacingPower = cascadeSpacingPower,
			tailReturn = cascadeTailReturn,
			tailBendSign = cascadeTailBend == CascadeTailBend.Mirror ? 1f : -1f,
			arcSamples = 300,
			coverageNormalize = cascadeCoverageNormalize,
			coverageTarget = cascadeCoverageTarget,
			coverageCap = cascadeCoverageCap
		};
	}

	/// <summary>
	/// Build the cascade config carrier for DeckPositionCalculator. Null-safe:
	/// when the mode is not Cascade the calculator runs the legacy linear formula.
	/// </summary>
	private DeckPositionCalculator.CascadeConfig BuildCascadeConfig()
	{
		return new DeckPositionCalculator.CascadeConfig
		{
			enabled = deckLayoutMode == DeckLayoutMode.Cascade,
			pxToWorld = cascadePxToWorld,
			direction = cascadeDirection,
			layoutParams = BuildCascadeLayoutParams()
		};
	}

	private bool IsArcLoopLayoutActive => deckLayoutMode == DeckLayoutMode.ArcLoop;
	private bool IsFloatStackLayoutActive => deckLayoutMode == DeckLayoutMode.FloatStack;

	private DeckArcLoopLayout.Params BuildArcLoopLayoutParams()
	{
		return new DeckArcLoopLayout.Params
		{
			radiusX = arcLoopRadii.x,
			radiusY = arcLoopRadii.y,
			exponent = arcLoopExponent,
			tiltDeg = arcLoopTiltDeg,
			curveDensity = arcLoopCurveDensity,
			minScale = arcLoopMinScale,
			scalePower = arcLoopScalePower,
			mirror = arcLoopMirror,
			arcSamples = arcLoopSamples
		};
	}

	/// <summary>
	/// Build the arc loop config carrier for DeckPositionCalculator. Disabled (skipped)
	/// unless the deck layout mode is ArcLoop.
	/// </summary>
	private DeckPositionCalculator.ArcLoopConfig BuildArcLoopConfig()
	{
		return new DeckPositionCalculator.ArcLoopConfig
		{
			enabled = IsArcLoopLayoutActive,
			pxToWorld = arcLoopPxToWorld,
			layoutParams = BuildArcLoopLayoutParams()
		};
	}

	private DeckFloatStackLayout.Params BuildFloatStackLayoutParams()
	{
		return new DeckFloatStackLayout.Params
		{
			stepY = floatStackStepY,
			revealScale = floatStackRevealScale,
			revealFloatX = floatStackRevealFloatX,
			revealUpY = floatStackRevealUpY,
			maxHeightPx = floatStackMaxHeightPx,
			minScale = floatStackMinScale,
			bottomLimitPx = floatStackBottomLimitPx,
			cardHalfHeightPx = floatStackCardHalfHeightPx
		};
	}

	/// <summary>
	/// Build the float stack config carrier for DeckPositionCalculator. Enabled only when
	/// the effective deck layout mode is FloatStack.
	/// </summary>
	private DeckPositionCalculator.FloatStackConfig BuildFloatStackConfig()
	{
		return new DeckPositionCalculator.FloatStackConfig
		{
			enabled = IsFloatStackLayoutActive,
			pxToWorld = floatStackPxToWorld,
			layoutParams = BuildFloatStackLayoutParams()
		};
	}

	/// <summary>
	/// Effective cascade deck count. With revealCardCountsAsDeckFront on, the reveal-zone card
	/// occupies cascadeIndex 0 (the front slot), so every deck card sits one cascade step deeper.
	/// Legacy linear path is unaffected: all cascade helpers early-return when cascade is disabled.
	/// </summary>
	// VISUAL-FIX(2026-07-17): Deck re-laid out (slide + curve reshape) on every reveal/return cycle.
	//   Cause:    Cascade count excluded the reveal-zone card; revealing dropped the count by 1,
	//             recomputing the whole curve and shifting every remaining card one step forward.
	//   Affects:  All cascade position/scale/jitter callers (layout, popup peaks, slot-in, peel focus).
	//   Regress:  With the toggle on, revealing a card must NOT move the rest of the deck;
	//             returning it to the bottom slides the deck forward exactly one step.
	//             Toggle revealCardCountsAsDeckFront off to restore the legacy per-reveal re-layout.
	private int GetCascadeDeckCount()
	{
		int count = physicalCardsInDeck.Count;
		if ((deckLayoutMode == DeckLayoutMode.Cascade || deckLayoutMode == DeckLayoutMode.ArcLoop) && revealCardCountsAsDeckFront && physicalCardInRevealZone != null)
			count++;
		return count;
	}

	/// <summary>
	/// Deck count used by the position/scale/jitter layout seams. While the deck is
	/// peel-focused this is the focused segment count (focus card = cascade front slot
	/// at the physicalCardDeckPos anchor); otherwise the full cascade count.
	/// </summary>
	private int GetLayoutDeckCount()
	{
		if (_isDeckFocused && _focusSegmentCount > 0)
			return _focusSegmentCount;
		// Float Stack: the reveal +1 does NOT apply — the stack always starts one step
		// above the anchor (slot 0 is the shadow's home), so the raw count is used.
		if (IsFloatStackLayoutActive)
			return physicalCardsInDeck.Count;
		return GetCascadeDeckCount();
	}

	/// <summary>
	/// Deck scale for the card at the given unity deck index (0 = bottom, count-1 = top).
	/// Cascade mode: physicalCardDeckSize * per-depth cascade scale. Legacy mode: uniform physicalCardDeckSize.
	/// </summary>
	public Vector3 GetDeckScaleAtIndex(int unityIndex)
	{
		return GetDeckScaleAtIndex(unityIndex, GetLayoutDeckCount());
	}

	/// <summary>
	/// Count-parameterized overload for callers computing against a future deck size
	/// (e.g. MoveRevealedCardToBottom uses effectiveCount before the reveal resolves;
	/// PhaseTransitionDriver's entrance dummies tween to the scale the real layout will
	/// compute once the deck holds the full combinedDeckZone count).
	/// </summary>
	public Vector3 GetDeckScaleAtIndex(int unityIndex, int count)
	{
		if (deckLayoutMode == DeckLayoutMode.Linear) return physicalCardDeckSize;
		if (count <= 0) return physicalCardDeckSize;
		int clamped = Mathf.Clamp(unityIndex, 0, count - 1);
		// Float Stack mode: uniform deck size scaled by the global compress scale (ComputeFrame).
		if (IsFloatStackLayoutActive)
			return physicalCardDeckSize * DeckFloatStackLayout.ComputeFrame(count, BuildFloatStackLayoutParams()).globalScale;
		// Arc Loop mode: height-normalized depth scale from the loop layout.
		if (IsArcLoopLayoutActive)
			return physicalCardDeckSize * DeckArcLoopLayout.ComputeScale(clamped, count, BuildArcLoopLayoutParams(), arcLoopPxToWorld);
		int cascadeIndex = count - 1 - clamped;
		return physicalCardDeckSize * DeckCascadeLayout.ComputeScale(cascadeIndex, count, BuildCascadeLayoutParams());
	}

	/// <summary>
	/// Pop Up peak scale: popUpScaleMultiplier over the card's RESTING scale — the layout scale at
	/// its current deck index for deck cards, or the saved popUpOriginalScale for non-deck cards
	/// (reveal zone etc.), falling back to physicalCardDeckSize. Deliberately NOT TargetScale:
	/// PopUpCard stores the peak back into TargetScale and interrupted slot-ins never restore it,
	/// so a peak derived from TargetScale multiplied popUpScaleMultiplier on every interrupted
	/// re-popup (VISUAL-FIX 2026-09-09, mirrors the 2026-07-31 position fix).
	/// </summary>
	// VISUAL-FIX(2026-09-09): Pop-up scale grew on every interrupted re-popup (1.1x -> 1.21x -> ...)
	//   Cause:    GetPopUpPeakScale derived the peak from physScript.TargetScale, but PopUpCard
	//             itself stores the peak back into TargetScale (SetTargetScale(peakScale)). A normal
	//             slot-in restores the resting scale on completion, but an INTERRUPTED slot-in
	//             (InterruptActivePopUpSlotIn) never runs the seq's restore callback, and a re-popup
	//             during the pop-up hold window reads the still-parked peak as "resting". Each such
	//             cycle multiplied popUpScaleMultiplier again. Interrupts became frequent once hover
	//             pop-ups persisted (slot-anchor/pure-Y hover, reclaim handovers).
	//   Affects:  CombatUXManager.GetPopUpPeakScale (callers: PopUpCard, MoveCardToTopPopUpBatch,
	//             MoveCardToPopUpPosition)
	//   Regress:  In Combat with popUpScaleMultiplier > 1, rapidly hover A -> B -> A across slot
	//             bands (interrupting slot-ins), and let a recorder pop a card that is hover-held:
	//             every pop-up must peak at resting scale x multiplier (no growth across repeats).
	//   Related:  VISUAL-FIX(2026-07-31) pop-up position stacking (same pattern, position axis)
	private Vector3 GetPopUpPeakScale(CardPhysObjScript physScript)
	{
		Vector3 baseScale = Vector3.zero;
		if (physScript != null)
		{
			int deckIndex = physicalCardsInDeck != null ? physicalCardsInDeck.IndexOf(physScript.gameObject) : -1;
			if (deckIndex >= 0)
				baseScale = GetDeckScaleAtIndex(deckIndex);
			else if (physScript.popUpOriginalScale != Vector3.zero)
				baseScale = physScript.popUpOriginalScale;
		}
		if (baseScale == Vector3.zero) baseScale = physicalCardDeckSize;
		return baseScale * popUpScaleMultiplier;
	}

	/// <summary>
	/// Jitter amplitude multiplier for a deck index. Cascade mode scales the position jitter
	/// by the card's cascade scale so the tight tail spacing does not look ragged.
	/// </summary>
	private float GetCascadeJitterScale(int unityIndex, int count)
	{
		if (deckLayoutMode == DeckLayoutMode.Linear || count <= 1) return 1f;
		// Float Stack mode: jitter decays with the global compress scale.
		if (IsFloatStackLayoutActive)
			return DeckFloatStackLayout.ComputeFrame(count, BuildFloatStackLayoutParams()).globalScale;
		if (!cascadeScaleJitterWithCard) return 1f;
		int clamped = Mathf.Clamp(unityIndex, 0, count - 1);
		// Arc Loop mode: jitter scales with the loop's height-normalized depth scale.
		if (IsArcLoopLayoutActive)
			return DeckArcLoopLayout.ComputeScale(clamped, count, BuildArcLoopLayoutParams(), arcLoopPxToWorld);
		int cascadeIndex = count - 1 - clamped;
		return DeckCascadeLayout.ComputeScale(cascadeIndex, count, BuildCascadeLayoutParams());
	}

	#endregion

	/// <summary>
	/// Calculate position coordinates at specified index using the layout deck count.
	/// Use this for global deck layout updates (UpdateAllPhysicalCardTargets, shuffle, focus).
	/// Pending cards are included because they still physically occupy space in the deck.
	/// While peel-focused, the count is the focused segment count, so segment cards keep
	/// their own unity index and the focus card lands on the cascade front slot.
	/// </summary>
	public Vector3 CalculatePositionAtIndex(int index)
	{
		var count = GetLayoutDeckCount();
		var basePos = physicalCardDeckPos.position;
		Vector3 result = DeckPositionCalculator.CalculatePositionAtIndex(
			index, count, basePos, xOffset, yOffset, zOffset, BuildCascadeConfig(), BuildArcLoopConfig(), BuildFloatStackConfig());
		TestManager.Log("[CombatUXManager] CalculatePositionAtIndex index=" + index + " count=" + count + " result=" + result);
		return result;
	}

	/// <summary>
	/// Calculate position coordinates at specified index for animation target positions.
	/// Uses full deck count because pending cards still occupy slots in the final layout.
	/// All callers pass logical indices based on combinedDeckZone.Count, so deckCount
	/// must match that full count to avoid index/count mismatch. Deliberately NOT
	/// focus-segment aware: RecorderAnimationPlayer restores deck focus before any
	/// deck-move request, so this seam never runs mid-focus.
	/// </summary>
	// VISUAL-FIX(2026-05-24): Stage/Bury peak and slot-in position offset when pending cards exist
	//   Cause:    CalculateAnimationPositionAtIndex used activeCount excluding pending cards,
	//             but callers pass logical indices based on full deck size. This caused
	//             index/count mismatch: e.g. index=2 with deckCount=2 produced wrong position.
	//   Affects:  MoveCardToTopPopUpBatch, MoveCardToIndex, MoveCardToBottom, MoveCardWithAnimation
	//   Regress:  Reveal sacrificial_spirit (creates pending JU_ON) then soldier_skeleton (StageSelf);
	//             verify SOLDIER_SKELETON's peak and slot-in positions match its logical top index.
	//   Related:  sacrificial_spirit + soldier_skeleton, any card that creates pending then stages
	private Vector3 CalculateAnimationPositionAtIndex(int index)
	{
		// Float Stack: raw physical count (see GetLayoutDeckCount).
		int fullCount = IsFloatStackLayoutActive ? physicalCardsInDeck.Count : GetCascadeDeckCount();
		var basePos = physicalCardDeckPos.position;
		Vector3 result = DeckPositionCalculator.CalculatePositionAtIndex(
			index, fullCount, basePos, xOffset, yOffset, zOffset, BuildCascadeConfig(), BuildArcLoopConfig(), BuildFloatStackConfig());
		TestManager.Log("[CombatUXManager] CalculateAnimationPositionAtIndex index=" + index + " fullCount=" + fullCount + " result=" + result);
		return result;
	}

	/// <summary>
	/// Calculate position for a pending card (e.g. PopUp / SlotIn).
	/// Uses full deck count because pending cards still occupy slots in the final layout.
	/// </summary>
	// VISUAL-FIX(2026-05-24): Pending cards (RIFT/AddTempCard) have wrong pop-up peak and slot-in position
	//   Cause:    CalculateAnimationPositionAtIndex uses activeCount which excludes pending cards.
	//             Pending cards need full deck count to reflect their actual position in final layout.
	//   Affects:  AddTempCard, PopUp, SlotIn, MoveToPopUpPosition, CalculatePositionForPendingCard
	//   Regress:  Play RIFT_INSECT or BLACKSMITH; verify new card's pop-up peak and slot-in
	//             target match its logical deck index within the complete deck.
	//   Related:  RIFT_INSECT, BLACKSMITH

	/// <summary>
	/// Get the final deck position for a specific card, including its layout offset.
	/// Cascade mode scales the position jitter by the card's cascade scale (cascadeScaleJitterWithCard).
	/// Public since VISUAL-FIX(2026-09-09): also the stable hover hit-test anchor (TryGetDeckSlotPosition).
	/// Also carries the hover spread offset (display-only: the logical layout math in
	/// CalculatePositionAtIndex is deliberately untouched, so effect-driven deck moves keep
	/// targeting the un-spread slot). Plan: plans/plan-hover-card-spread-2026-09-14.md
	/// </summary>
	public Vector3 GetFinalDeckPositionForCard(CardPhysObjScript physScript, int index)
	{
		Vector3 basePos = CalculatePositionAtIndex(index);
		if (physScript == null) return basePos;
		return basePos
			+ _deckOffsetProvider.GetPositionOffset(physScript) * GetCascadeJitterScale(index, GetLayoutDeckCount())
			+ GetHoverSpreadOffset(index);
	}

	/// <summary>
	/// True while hover spread can actually displace anything: a reach of at least one neighbour
	/// and at least one non-zero axis. Both false → the whole feature is inert (no relayouts, no
	/// offsets), which is the shipped default.
	/// </summary>
	public bool IsHoverSpreadEnabled => hoverSpreadReach > 0 && (hoverSpreadX != 0f || hoverSpreadY != 0f);

	/// <summary>
	/// Display-only offset that opens a gap around the hovered deck card: neighbours within
	/// hoverSpreadReach slots part away from the anchor, the amount decaying linearly with
	/// distance (nearest neighbour = full hoverSpreadX/hoverSpreadY). The hovered card's own
	/// offset is 0, which is what keeps its pop-up peak and its hover retention band anchored on
	/// its real slot. Plan: plans/plan-hover-card-spread-2026-09-14.md (ratified revision section)
	/// </summary>
	private Vector3 GetHoverSpreadOffset(int index)
	{
		if (_hoverSpreadAnchor == null || !IsHoverSpreadEnabled) return Vector3.zero;
		// Resolve the centre live (see _hoverSpreadAnchor): deck reordering cannot stale it.
		int center = physicalCardsInDeck.IndexOf(_hoverSpreadAnchor);
		if (center < 0) return Vector3.zero;
		int dist = index - center;
		if (dist == 0) return Vector3.zero;
		int abs = Mathf.Abs(dist);
		if (abs > hoverSpreadReach) return Vector3.zero;
		float falloff = 1f - (abs - 1) / (float)hoverSpreadReach;
		// VISUAL-FIX(2026-09-14): spread directions were index-signed on BOTH axes
		//   Cause:    FloatStack (floatStackStepY = +14) maps a HIGHER deck index to LOWER on
		//             screen (DeckFloatStackLayout.ComputeSlotOffset), so the shared index sign
		//             pushed visually-lower neighbours UP and visually-upper ones DOWN — the
		//             stack SQUEEZED toward the hovered card instead of parting — and X parted
		//             sideways where the ratified design wants a one-sided corridor.
		//   Affects:  CombatUXManager.GetHoverSpreadOffset (display offsets via GetFinalDeckPositionForCard)
		//   Fix:      Ratified revision 2026-09-14: X is ONE-SIDED toward screen right (+X, enemy
		//             side — the same direction popUpXOffset = +4 slides), sign term removed for
		//             X; Y parts in SCREEN space, its sign taken from comparing the two slots'
		//             LAYOUT base Y (jitter-free, log-free via GetLayoutSlotBaseY), which is
		//             layout-agnostic. Falloff and hoverSpreadReach semantics unchanged.
		//   Regress:  FloatStack, spread on: hovering a mid-stack card moves neighbours ABOVE it
		//             further up and neighbours BELOW it further down (the gap opens at the
		//             hovered row) while every affected neighbour drifts RIGHT; the hovered card
		//             itself never leaves its slot. Edge: Cascade slots share one base Y, so
		//             Mathf.Sign(0) = +1 pushes every neighbour up — harmless (Y spread targets
		//             FloatStack). Checklist row 100.
		float ySign = Mathf.Sign(GetLayoutSlotBaseY(index) - GetLayoutSlotBaseY(center));
		return new Vector3(hoverSpreadX * falloff, hoverSpreadY * falloff * ySign, 0f);
	}

	/// <summary>
	/// Layout base POSITION of a deck slot computed against a FUTURE deck size (jitter and
	/// spread excluded, log-free — same semantics as GetLayoutSlotBaseY with the live count
	/// replaced by layoutCount). Public since the Part D entrance fix (2026-10-05): the phase
	/// transition's flight dummies must land on the slots the real layout will compute once
	/// InstantiateAllPhysicalCards fills the deck to the full combinedDeckZone count — the
	/// live-count path would read 0 mid-transition and collapse the FloatStack centering onto
	/// the anchor. plan-transition-entrance-and-shadow-audit-2026-10-04.md Part D.
	/// Deliberately jitter/spread-free: DeckLayoutOffsetProvider.GetPositionOffset auto-assigns
	/// a random offset for a phys it has never seen, so the driver must not route a dummy phys
	/// through GetFinalDeckPositionForCard (the real card's fresh landing jitter cannot be
	/// matched anyway; the landing swap + opening shuffle mask the residual).
	/// </summary>
	public Vector3 GetLayoutSlotBasePosition(int index, int layoutCount)
	{
		return DeckPositionCalculator.CalculatePositionAtIndex(
			index, layoutCount, physicalCardDeckPos.position, xOffset, yOffset, zOffset,
			BuildCascadeConfig(), BuildArcLoopConfig(), BuildFloatStackConfig());
	}

	/// <summary>
	/// Layout base Y of a deck slot: CalculatePositionAtIndex minus its logging wrapper (the
	/// spread math runs per card per relayout AND per hover frame, so it must stay log-free).
	/// Mirrors CalculatePositionAtIndex's exact arguments; jitter and spread excluded.
	/// </summary>
	private float GetLayoutSlotBaseY(int index)
	{
		return GetLayoutSlotBasePosition(index, GetLayoutDeckCount()).y;
	}

	/// <summary>
	/// Anchor the hover spread on a hovered PHYSICAL deck card and relayout (the card that owns
	/// the hover calls this from BeginHover). Idempotent: re-anchoring the same card does nothing,
	/// so the ownership-transfer path can set the winner's anchor before the loser releases it and
	/// still get exactly one relayout per handover (no collapse-then-reopen flicker).
	/// No-op when the feature is inert or the card is not in the deck (reveal zone, minions).
	/// </summary>
	public void SetHoverSpreadAnchor(GameObject physicalCard)
	{
		if (physicalCard == null) return;
		if (!IsHoverSpreadEnabled) return;
		if (_hoverSpreadAnchor == physicalCard) return;
		if (physicalCardsInDeck == null || !physicalCardsInDeck.Contains(physicalCard)) return;
		TestManager.Log("[CombatUXManager] SetHoverSpreadAnchor card=" + physicalCard.name);
		_hoverSpreadAnchor = physicalCard;
		UpdateAllPhysicalCardTargets();
	}

	/// <summary>
	/// Release the hover spread (EndHover calls this). Identity-guarded: when the stored anchor is
	/// a different card the call is ignored, so a stale release from the outgoing card cannot drop
	/// the incoming card's spread during an ownership transfer. Pass null to force a clear (used by
	/// the shuffle reset so an anchor can never survive a shuffle even if the owner reference was
	/// lost).
	/// </summary>
	public void ClearHoverSpreadAnchor(GameObject physicalCard)
	{
		if (_hoverSpreadAnchor == null) return;
		if (physicalCard != null && _hoverSpreadAnchor != physicalCard) return;
		TestManager.Log("[CombatUXManager] ClearHoverSpreadAnchor card=" + _hoverSpreadAnchor.name);
		_hoverSpreadAnchor = null;
		UpdateAllPhysicalCardTargets();
	}

	/// <summary>
	/// VISUAL-FIX(2026-09-09): stable hover hit-test anchor. Returns the card's deck slot position
	/// (layout + per-card jitter, identical formula to PopUpCard's peak base) while the card is in
	/// physicalCardsInDeck. Pop-up/slot-in displacement must not change what the cursor "hits", so
	/// hover tests deck cards against this anchor instead of the live transform. Returns false for
	/// cards outside the deck (reveal zone, minions, shop) — those keep live-collider testing.
	/// deckIndex is the card's current index in physicalCardsInDeck (valid only when returning true),
	/// for callers that need the slot's resting scale (e.g. the hover Y band).
	/// </summary>
	public bool TryGetDeckSlotPosition(CardPhysObjScript physScript, out Vector3 slotPos, out int deckIndex)
	{
		slotPos = Vector3.zero;
		deckIndex = -1;
		if (physScript == null || physicalCardsInDeck == null) return false;
		deckIndex = physicalCardsInDeck.IndexOf(physScript.gameObject);
		if (deckIndex < 0) return false;
		slotPos = GetFinalDeckPositionForCard(physScript, deckIndex);
		return true;
	}



	/// <summary>
	/// Re-randomize layout offsets for every card currently in the deck.
	/// </summary>
	private void RandomizeDeckLayoutOffsetsForAllCards()
	{
		for (int i = 0; i < physicalCardsInDeck.Count; i++)
		{
			var card = physicalCardsInDeck[i];
			if (card == null) continue;
			var physScript = card.GetComponent<CardPhysObjScript>();
			if (physScript == null) continue;
			_deckOffsetProvider.AssignOffset(physScript);
		}
	}
	/// <summary>
	/// Apply the current deck layout rotation to every card in the deck.
	/// Called after shuffle or any other full-deck reset.
	/// </summary>
	private void ApplyDeckLayoutRotationToAllCards()
	{
		for (int i = 0; i < physicalCardsInDeck.Count; i++)
		{
			var card = physicalCardsInDeck[i];
			if (card == null) continue;
			var physScript = card.GetComponent<CardPhysObjScript>();
			if (physScript == null) continue;
			physScript.SetTargetRotation(GetFinalDeckRotationForCard(physScript));
		}
	}
	/// <summary>
	/// Get the final deck rotation for a specific card, including its layout offset.
	/// </summary>
	private Quaternion GetFinalDeckRotationForCard(CardPhysObjScript physScript)
	{
		if (physScript == null) return Quaternion.identity;
		return _deckOffsetProvider.GetRotationOffset(physScript);
	}
	// VISUAL-FIX(2026-09-10): Pending-card popup peak fell back to the legacy linear fan in
	//   Arc Loop / Float Stack layouts
	//   Cause:    Only BuildCascadeConfig() was passed, so the arc/float branches in
	//             DeckPositionCalculator were skipped; the peak also used GetCascadeDeckCount()
	//             (reveal +1) while Float Stack layouts use the raw physical count.
	//   Affects:  CalculatePositionForPendingCard, MoveCardToPopUpPosition (AddTempCard new-card peak)
	//   Regress:  Float Stack mode: play a card that adds temp cards (e.g. RIFT_INSECT) with a
	//             card in the reveal zone; the new card's peak x must match its slot-in x base.
	//   Related:  CalculateAnimationPositionAtIndex, GetLayoutDeckCount
	private Vector3 CalculatePositionForPendingCard(int index)
	{
		// Float Stack: raw physical count (see GetLayoutDeckCount).
		int fullCount = IsFloatStackLayoutActive ? physicalCardsInDeck.Count : GetCascadeDeckCount();
		var basePos = physicalCardDeckPos.position;
		Vector3 result = DeckPositionCalculator.CalculatePositionAtIndex(
			index, fullCount, basePos, xOffset, yOffset, zOffset, BuildCascadeConfig(), BuildArcLoopConfig(), BuildFloatStackConfig());
		TestManager.Log("[CombatUXManager] CalculatePositionForPendingCard index=" + index + " fullCount=" + fullCount + " result=" + result);
		return result;
	}

	public void PlayStartCardShuffleAnimation(GameObject startCard, List<GameObject> shuffledCards, Action onComplete)
	{
		// Block player input
		BlockInput(this);
		TestManager.Log("[CombatUXManager] PlayStartCardShuffleAnimation START cards=" + (shuffledCards != null ? shuffledCards.Count : -1) + " time=" + Time.time);
		// VISUAL-FIX(2026-08-16): suspend + reset hover state around the shuffle — the flight
		// sweeps face-up cards under a stationary cursor and the pending-hover queue would pop
		// them after the shuffle (see ResetAllCombatHovers in CardPhysObjScript).
		CardPhysObjScript.ResetAllCombatHovers(true);
			
		// Get Start Card physical card
		BuildCardScriptToPhysicalDictionary();
		var startPhysicalCard = GetPhysicalCardFromLogicalCard(startCard.GetComponent<CardScript>());
		
		// Remove Start Card from reveal zone
		if (physicalCardInRevealZone == startPhysicalCard)
		{
			physicalCardInRevealZone = null;
		}

		// VISUAL-FIX(2026-08-15): Start Card's driven big shadow was never released on the
		//   shuffle path, leaving a ghost shadow at the shadow home during/after the shuffle.
		//   Cause:    Every other reveal-zone exit releases the driven shadow
		//             (MoveRevealedCardToBottom, destroy-while-revealed, ClearAllPhysicalCards,
		//             mode switch), but PlayStartCardShuffleAnimation cleared
		//             physicalCardInRevealZone without releasing; the shadow stayed driven
		//             (suppression skips driven shadows) until the next reveal's safety release.
		//   Affects:  PlayStartCardShuffleAnimation (Start Card shuffle in Float Stack mode).
		//   Regress:  Reveal the Start Card and trigger the shuffle: its shadow must fade out
		//             as the shuffle flight begins; no shadow lingers at the shadow home
		//             (slot 0) after the Start Card lands in the deck.
		ReleaseDrivenBigShadow(false);

		// 1. Calculate target position for each card (based on known shuffle result)
		var shuffleTargets = CalculateShuffleTargets(shuffledCards, out var shuffleIndices);

		// 2. Play move animations for all cards simultaneously
		// Start Card flies from Reveal Zone directly to new position
		// Other cards fly from current position to new position
		PlayShuffleAnimationInternal(shuffleTargets, shuffleIndices, () =>
		{
			// 3. After animation completes, rebuild physical card list to match logical order
			RebuildPhysicalDeckFromShuffledList(shuffledCards);

			// Re-randomize messy-deck offsets if configured, then sync rotations
			if (randomizeOffsetOnShuffle)
			{
				RandomizeDeckLayoutOffsetsForAllCards();
			}
			ApplyDeckLayoutRotationToAllCards();
			UpdateAllPhysicalCardTargets();

			// Restore player input
			UnblockInput(this);
			// Resume hover: the deck has fully re-laid out; no pending hover may survive
			// (VISUAL-FIX 2026-08-16, see ResetAllCombatHovers in CardPhysObjScript).
			CardPhysObjScript.ResetAllCombatHovers(false);
			TestManager.Log("[CombatUXManager] PlayStartCardShuffleAnimation DONE time=" + Time.time);
			onComplete?.Invoke();
		});
	}

	/// <summary>
	/// Rebuild physical card list based on shuffled logical list
	/// </summary>
	private void RebuildPhysicalDeckFromShuffledList(List<GameObject> shuffledCards)
	{
		physicalCardsInDeck.Clear();
		
		foreach (var logicalCard in shuffledCards)
		{
			var cardScript = logicalCard.GetComponent<CardScript>();
			if (cardScript != null && _cardScriptToPhysicalCache.TryGetValue(cardScript, out var physicalCard))
			{
				physicalCardsInDeck.Add(physicalCard);
			}
		}
		InvalidateCardScriptCache();
	}

	/// <summary>
	/// Calculate target position for each card after Shuffle.
	/// Also outputs each card's shuffled deck index so the animation can tween
	/// to the card's cascade depth scale (uniform when cascade is disabled).
	/// </summary>
	/// <param name="shuffledCards">Card order after shuffle</param>
	/// <param name="shuffleIndices">Output: shuffled deck index per physical card</param>
	/// <returns>Target position for each physical card</returns>
	private Dictionary<GameObject, Vector3> CalculateShuffleTargets(List<GameObject> shuffledCards, out Dictionary<GameObject, int> shuffleIndices)
	{
		var targets = new Dictionary<GameObject, Vector3>();
		shuffleIndices = new Dictionary<GameObject, int>();

		for (int i = 0; i < shuffledCards.Count; i++)
		{
			var logicalCard = shuffledCards[i].GetComponent<CardScript>();
			if (logicalCard == null) continue;

			var physicalCard = GetPhysicalCardFromLogicalCard(logicalCard);
			if (physicalCard == null) continue;

			var physScript = physicalCard.GetComponent<CardPhysObjScript>();
			targets[physicalCard] = GetFinalDeckPositionForCard(physScript, i);
			shuffleIndices[physicalCard] = i;
		}

		return targets;
	}

	/// <summary>
	/// Internal method: Play Shuffle move animation
	/// </summary>
	/// <param name="shuffleTargets">Target position for each physical card</param>
	/// <param name="shuffleIndices">Shuffled deck index per physical card (for cascade scale)</param>
	/// <param name="onComplete">Callback after animation completes</param>
	private void PlayShuffleAnimationInternal(Dictionary<GameObject, Vector3> shuffleTargets, Dictionary<GameObject, int> shuffleIndices, Action onComplete)
	{
		if (shuffleTargets.Count == 0)
		{
			onComplete?.Invoke();
			return;
		}

		AnimationStateTracker.me?.RegisterAnimation();

		int completedCount = 0;
		int totalCount = shuffleTargets.Count;
		float shuffleDuration = CombatAnimationSpeed.ScaleDuration(0.5f); // Shuffle Animation duration
		float scaledShuffleStaggerMaxDelay = CombatAnimationSpeed.ScaleDuration(shuffleStaggerMaxDelay);

		// Generate random delay time for each card
		var cardDelays = new Dictionary<GameObject, float>();
		foreach (var kvp in shuffleTargets)
		{
			float delay = useStaggeredShuffleAnimation ? UnityEngine.Random.Range(0f, scaledShuffleStaggerMaxDelay) : 0f;
			cardDelays[kvp.Key] = delay;
		}

		foreach (var kvp in shuffleTargets)
		{
			var physicalCard = kvp.Key;
			var targetPos = kvp.Value;
			float delay = cardDelays[physicalCard];

			if (physicalCard == null) 
			{
				completedCount++;
				if (completedCount >= totalCount)
					onComplete?.Invoke();
				continue;
			}

			var physScript = physicalCard.GetComponent<CardPhysObjScript>();
			if (physScript != null)
			{
				physScript.BeginSpecialAnimation(true);
			}

			// Use arc trajectory or direct move
			Sequence moveSequence = DOTween.Sequence();

			// Add random delay (if using staggered animation)
			if (delay > 0)
			{
				moveSequence.AppendInterval(delay);
			}

			bool dynamicArc = IsDynamicArcMidpointActive(null);
			if (TryGetArcMidpointPosition(null, physicalCard.transform.position, targetPos, out Vector3 arcMidpoint))
			{
				// Use arc trajectory through the dynamic cascade midpoint (or legacy showPos fallback)
				// VISUAL-FIX(2026-06-14): showPos z fixed at -80 caused shuffle arc to jump far away.
				//   Fix: arc midpoint z = midpoint of current card z and target z.
				moveSequence.Append(
					physicalCard.transform.DOMove(arcMidpoint, shuffleDuration * 0.5f).SetEase(Ease.OutQuad)
				);
				moveSequence.Append(
					physicalCard.transform.DOMove(targetPos, shuffleDuration * 0.5f).SetEase(Ease.InQuad)
				);
			}
			else
			{
				// Direct move
				moveSequence.Append(
					physicalCard.transform.DOMove(targetPos, shuffleDuration).SetEase(Ease.InOutQuad)
				);
			}

			// Sync scale: cascade mode tweens each card to its own depth scale (uniform when disabled)
			Vector3 targetScale = (shuffleIndices != null && shuffleIndices.TryGetValue(physicalCard, out int deckIndex))
				? GetDeckScaleAtIndex(deckIndex)
				: physicalCardDeckSize;
			// Dynamic arc: two-phase scale (current -> mid-arc display scale -> depth scale).
			// Insert times are absolute, so include the stagger delay.
			if (dynamicArc && arcMidScaleEnabled)
			{
				moveSequence.Insert(delay, physicalCard.transform.DOScale(GetArcMidScale(), shuffleDuration * 0.5f).SetEase(Ease.OutQuad));
				moveSequence.Insert(delay + shuffleDuration * 0.5f, physicalCard.transform.DOScale(targetScale, shuffleDuration * 0.5f).SetEase(Ease.InQuad));
			}
			else
			{
				moveSequence.Join(
					physicalCard.transform.DOScale(targetScale, shuffleDuration).SetEase(Ease.InOutQuad)
				);
			}

			// VISUAL-FIX(2026-07-24): Cards stayed face-up for the whole shuffle flight and only
			//   flipped face-down on landing, exposing faces (and shuffle order) mid-animation.
			//   Cause:    Flip-down ran in the move sequence's OnComplete (after landing).
			//   Fix:      Trigger the flip at the arc midpoint via InsertCallback so each card
			//             flips while airborne and lands already face-down.
			//   Affects:  PlayShuffleAnimationInternal (Start Card shuffle / overtime re-shuffle)
			//   Regress:  Reach the Start Card shuffle; every non-Start card must be face-down
			//             around the arc midpoint and land face-down; Start Card keeps its face.
			// VISUAL-FIX(2026-09-10): 4.0 passive cards (isPassive) stayed face-down for the whole
			//   combat even though they sit below the Start Card and are never revealed.
			//   Cause:    The blanket rule below covers every non-Start deck card with force=true and
			//             clears the revealed memory; passives were not exempt, so the opening shuffle
			//             hid them and every later shuffle re-cleared the everRevealed protection that
			//             the never-cover rule needs (plan-4.0-passive-cards open question #2).
			//   Fix:      Passives take the opposite branch at the same airborne flip time: flip UP and
			//             KEEP the revealed memory, so every later non-forced cover (SlotInCard,
			//             MoveCardWithAnimation, AddPhysicalCardToDeck) is skipped. The flip animation
			//             therefore plays once per combat only — later shuffles early-return on the
			//             already-face-up state and the card just flies to its slot.
			//   Affects:  PlayShuffleAnimationInternal (the only SetFaceUp(force:true) and the only
			//             ClearRevealedMemory call site in the project); Start Card branch unchanged.
			//   Regress:  Enter combat with passives in the deck: after the opening shuffle each passive
			//             shows its face and stays face-up across rounds (later shuffles must not
			//             animate it); hover pop-up then slot-in leaves it face-up; normal cards still
			//             flip face-down mid-flight and land covered; Start Card unchanged.
			if (physScript != null && !physScript.isPhysicalStartCard)
			{
				// InsertCallback time counts from sequence start, so include the stagger delay.
				float flipTime = delay + shuffleDuration * 0.5f;
				bool isPassiveCard = physScript.cardImRepresenting != null && physScript.cardImRepresenting.isPassive;
				moveSequence.InsertCallback(flipTime, () =>
				{
					if (isPassiveCard)
					{
						// Passive: no hidden info — show the face and keep it (see VISUAL-FIX 2026-09-10).
						physScript.SetFaceUp(true, true);
						return;
					}
					// Shuffle rule: every deck card flips face-down and forgets it was revealed
					// (force bypasses the everRevealed cover guard). Start Card keeps its face.
					physScript.SetFaceUp(false, true, true);
					physScript.ClearRevealedMemory();
				});
			}

			moveSequence.OnComplete(() =>
			{
				if (physScript != null)
				{
					physScript.isPlayingSpecialAnimation = false;
					physScript.isPoppedUp = false;
					physScript.SetTargetPosition(targetPos);
					physScript.SetTargetScale(targetScale);
				}

				completedCount++;
				if (completedCount >= totalCount)
				{
					AnimationStateTracker.me?.CompleteAnimation();
					onComplete?.Invoke();
				}
			});

			moveSequence.Play();
		}
	}

	#endregion

	#region Responsibility 1 extension: Card reset and sync

	/// <summary>
	/// Reset all cards (used for new round start)
	/// </summary>
	public void ReviveAllPhysicalCards()
	{
		// If any card is still in reveal zone, first move back to bottom of deck (index 0)
		if (physicalCardInRevealZone != null)
		{
			physicalCardsInDeck.Insert(0, physicalCardInRevealZone);
			physicalCardInRevealZone = null;
			InvalidateCardScriptCache();
		}

		// Only update target positions, do not sort (sorting is handled by SyncPhysicalCardsWithCombinedDeck during shuffle)
		UpdateAllPhysicalCardTargets();
	}

	#endregion

	#region Responsibility 2: Maintain CardScript to Physical Card dictionary

	/// <summary>
	/// Build CardScript -> Physical Card mapping from deck.
	/// Skips rebuild if cache is still valid.
	/// </summary>
	public void BuildCardScriptToPhysicalDictionary()
	{
		if (!_cardScriptCacheDirty) return;
		_cardScriptCacheDirty = false;
		_cardScriptToPhysicalCache.Clear();

		foreach (var physicalCard in physicalCardsInDeck)
		{
			var physCardScript = physicalCard.GetComponent<CardPhysObjScript>();
			if (physCardScript?.cardImRepresenting != null)
			{
				_cardScriptToPhysicalCache[physCardScript.cardImRepresenting] = physicalCard;
			}
		}

		// Include card in reveal zone
		if (physicalCardInRevealZone != null)
		{
			var physCardScript = physicalCardInRevealZone.GetComponent<CardPhysObjScript>();
			if (physCardScript?.cardImRepresenting != null)
			{
				_cardScriptToPhysicalCache[physCardScript.cardImRepresenting] = physicalCardInRevealZone;
			}
		}
	}

	/// <summary>
	/// Mark the CardScript -> Physical Card cache as needing a rebuild.
	/// Call this after any modification to physicalCardsInDeck or physicalCardInRevealZone.
	/// </summary>
	private void InvalidateCardScriptCache()
	{
		_cardScriptCacheDirty = true;
	}

	/// <summary>
	/// Get physical card from logical card.
	/// Automatically rebuilds cache if it is dirty.
	/// </summary>
	public GameObject GetPhysicalCardFromLogicalCard(CardScript logicalCard)
	{
		if (_cardScriptCacheDirty)
			BuildCardScriptToPhysicalDictionary();
		
		if (_cardScriptToPhysicalCache.TryGetValue(logicalCard, out var physicalCard))
			return physicalCard;
		return null;
	}

	#endregion

	#region Responsibility 3: Tell Physical Card target position based on list order

	// VISUAL-FIX(2026-07-18): Reveal-zone card occluded by the deck once deck count grows large
	//   Cause:    Deck z = basePos.z - zOffset*index (smaller z = closer to camera), so the deck
	//             front card moves toward the camera as deck count grows, while the reveal-zone
	//             position z was a fixed transform value. The first version of this fix scanned
	//             live TargetPosition values, but staggered deck animations (shuffle landing,
	//             initial layout) made the scan transient: the true front card was mid-flight and
	//             excluded, so the clamp used a shallower card and baked in a wrong z
	//             (play-mode trace: excluded=1 produced -6.0 instead of -6.5). Front z is now
	//             computed analytically from the same formula DeckPositionCalculator uses,
	//             which is immune to animation state.
	//   Affects:  GetRevealZonePosition, all reveal-zone position callers,
	//             UpdateAllPhysicalCardTargets (continuous tracking half of this fix),
	//             MovePhysicalCardToRevealZone (re-clamp on entry-tween completion),
	//             AttackAnimationManager (attack return flight + post-attack target)
	//   Regress:  Small deck: reveal card sits exactly at physicalCardRevealPos (z unchanged).
	//             Large deck (30+ cards, or grown mid-combat via AddTempCard): reveal card stays
	//             revealZoneZGap in front of the deck front card, including the round-start
	//             re-reveal right after the Start Card shuffle. Peel focus exit/restore unchanged.
	/// <summary>
	/// Reveal zone position with z clamped in front of the deck's front-most card (smallest z).
	/// Min-clamp only: small decks keep the configured z byte-for-byte; large decks stay
	/// revealZoneZGap in front of the front card. Front z is analytic
	/// (basePos.z - zOffset * frontIndex, same formula as DeckPositionCalculator), so it is
	/// exact even while deck cards are mid-animation. |randomDeckPositionOffsetRange.z| is
	/// subtracted as a jitter safety margin (0 in the current scene).
	/// </summary>
	public Vector3 GetRevealZonePosition()
	{
		Vector3 revealPos = physicalCardRevealPos.position;
		// Float Stack: the reveal pose is layout-driven (anchor + float offset); the
		// legacy physicalCardRevealPos only provides the unclamped z.
		if (IsFloatStackLayoutActive)
		{
			Vector2 floatOffset = DeckFloatStackLayout.ComputeRevealOffset(physicalCardsInDeck.Count, BuildFloatStackLayoutParams(), floatStackPxToWorld);
			revealPos.x = physicalCardDeckPos.position.x + floatOffset.x;
			revealPos.y = physicalCardDeckPos.position.y + floatOffset.y;
		}
		if (physicalCardsInDeck.Count == 0)
			return revealPos; // Deck empty: no occlusion possible

		// Front card = last list entry (index Count-1); z formula matches DeckPositionCalculator.
		float frontMostZ = physicalCardDeckPos.position.z
			- zOffset * (physicalCardsInDeck.Count - 1);
		float gap = revealZoneZGap > 0.0001f ? revealZoneZGap : Mathf.Abs(zOffset);
		float jitterMargin = Mathf.Abs(randomDeckPositionOffsetRange.z);
		revealPos.z = Mathf.Min(revealPos.z, frontMostZ - gap - jitterMargin);
		return revealPos;
	}

	/// <summary>
	/// Reveal-zone card scale. Float Stack: layout-driven (deck size × revealScale).
	/// All other modes: the configured physicalCardRevealSize, byte-for-byte.
	/// Also used by the attack return path (AttackAnimationManager) so a reveal-zone
	/// attacker rests at the correct enlarged size after its animation.
	/// </summary>
	public Vector3 GetRevealZoneScale()
	{
		if (IsFloatStackLayoutActive)
			return physicalCardDeckSize * floatStackRevealScale
				* DeckFloatStackLayout.ComputeFrame(physicalCardsInDeck.Count, BuildFloatStackLayoutParams()).globalScale;
		return physicalCardRevealSize;
	}

	// Float Stack: the revealed card whose big shadow is currently driven to the deck anchor.
	private CardPhysObjScript _floatStackShadowCard;

	/// <summary>
	/// Float Stack mode: drive the revealed card's own big shadow to its home (slot 0: one step below the lowest stack slot).
	/// The shadow starts from the card's in-deck follow pose and tweens to its slot-0 home pose
	/// in sync with the reveal flight (see CardPhysObjScript.DriveBigShadowToPose).
	/// </summary>
	public void TryDriveRevealBigShadow(CardPhysObjScript physScript)
	{
		if (!IsFloatStackLayoutActive || physScript == null) return;
		if (physScript.bigShadowRenderer == null) return;
		if (_floatStackShadowCard == physScript) return; // already driving this one
		ReleaseDrivenBigShadow(true); // safety: instantly restore any previously driven shadow
		// z: just in front of the deck's front-most stack card (behind the revealed card).
		int count = physicalCardsInDeck.Count;
		float frontGap = Mathf.Abs(zOffset) * 0.5f + 0.001f;
		float localZ = count > 0 ? -zOffset * (count - 1) - frontGap : 0f;
		Vector3 targetLocalPos = new Vector3(
			floatStackShadowOffset.x * floatStackPxToWorld,
			(DeckFloatStackLayout.ComputeShadowHomeYPx(count, BuildFloatStackLayoutParams()) - floatStackShadowOffset.y) * floatStackPxToWorld,
			localZ);
		// Stable size base: the reveal card's own target scale, not the card's live scale —
		// see VISUAL-FIX(2026-08-16) in DriveBigShadowToPose. The shadow renders at this
		// scale times its baked local scale, so it matches the reveal card on every re-drive.
		Vector3 revealScale = GetRevealZoneScale();
		// Follow offset = shadow home minus reveal home, both at their rest poses (bound pair;
		// count-invariant — liftPx and effectiveStepY*(count+1)/2 cancel out of the difference).
		Vector3 followOffsetWorld = physicalCardDeckPos.TransformPoint(targetLocalPos) - GetRevealZonePosition();
		Vector2 liftDir = floatStackShadowFollowLiftDir;
		if (liftDir.sqrMagnitude < 0.0001f) liftDir = new Vector2(1f, -1f); // never a zero vector
		Vector3 liftOffsetWorld = liftDir.normalized * floatStackShadowFollowLiftDistance;
		physScript.DriveBigShadowToPose(physicalCardDeckPos, targetLocalPos, revealScale, floatStackShadowOpacity, followOffsetWorld, floatStackShadowFollowRotation, liftOffsetWorld);
		_floatStackShadowCard = physScript;
	}

	/// <summary>
	/// Release the currently driven big shadow (fade out, then restore to its card);
	/// instant = true restores without the fade. Idempotent.
	/// </summary>
	private void ReleaseDrivenBigShadow(bool instant)
	{
		if (_floatStackShadowCard == null) return;
		var card = _floatStackShadowCard;
		_floatStackShadowCard = null;
		card.RestoreBigShadowFromDrive(instant);
	}

	/// <summary>
	/// Float Stack mode shows the big shadow only on the revealed card; every deck card's
	/// big shadow is suppressed. Also releases any driven shadow when the mode was switched
	/// away mid-reveal. Idempotent — safe to call on every deck layout update.
	/// </summary>
	private void ApplyFloatStackShadowSuppression()
	{
		bool suppress = IsFloatStackLayoutActive;
		if (!suppress && _floatStackShadowCard != null)
			ReleaseDrivenBigShadow(true);
		for (int i = 0; i < physicalCardsInDeck.Count; i++)
		{
			var card = physicalCardsInDeck[i];
			if (card == null) continue;
			var phys = card.GetComponent<CardPhysObjScript>();
			if (phys == null) continue;
			phys.SetBigShadowSuppressed(suppress);
		}
	}

	/// <summary>
	/// Play Mode live retune: Inspector edits re-layout the deck and re-pose the
	/// reveal-zone card + driven big shadow immediately (mirrors the
	/// ResultStatsPanelLayout OnValidate workflow). Works for every layout mode;
	/// the float-stack knobs (stepY / maxHeightPx / minScale / bottomLimitPx ...)
	/// are the primary tuning target.
	/// </summary>
	private void OnValidate()
	{
		if (!Application.isPlaying) return;
		if (physicalCardDeckPos == null || physicalCardsInDeck == null) return;
		UpdateAllPhysicalCardTargets();
		if (physicalCardInRevealZone != null)
		{
			var revealPhys = physicalCardInRevealZone.GetComponent<CardPhysObjScript>();
			if (revealPhys != null)
			{
				revealPhys.SetTargetPosition(GetRevealZonePosition());
				revealPhys.SetTargetScale(GetRevealZoneScale());
			}
		}
		var driven = _floatStackShadowCard;
		if (driven != null)
		{
			ReleaseDrivenBigShadow(true);
			TryDriveRevealBigShadow(driven);
		}
	}


	/// <summary>
	/// Front-only re-clamp of the reveal-zone card's target z (never pushes back).
	/// Callers must ensure no in-flight position tween carries a completion callback they still
	/// need: SetTargetPosition restarts the tween and a restart kills the old tween without
	/// firing its callback. TryReClampRevealZoneTargetZ enforces this (defers only to
	/// callback-carrying tweens, VISUAL-FIX 2026-09-11); the reveal-entry landing callback calls
	/// this after its own tween has finished. Cards whose special animation OWNS the position
	/// (pop-up peak, Stage arc, attack, peel exit — CardPhysObjScript.SpecialAnimationPinsPosition)
	/// are skipped; a scale-only animate pulse does not own it, so the re-clamp keeps working
	/// through the emphasize pulse (VISUAL-FIX 2026-09-12).
	/// </summary>
	private void ReClampRevealZoneTargetZ()
	{
		if (physicalCardInRevealZone == null) return;
		var revealPhys = physicalCardInRevealZone.GetComponent<CardPhysObjScript>();
		if (revealPhys == null) return;
		if (revealPhys.SpecialAnimationPinsPosition)
		{
			// [RevealZDiag] temporary reproduction instrumentation (see LogRevealZoneZViolation)
			TestManager.Log("[CombatUXManager][RevealZDiag] ReClamp SKIP specialAnimationPinsPosition card=" + physicalCardInRevealZone.name
				+ " tag=" + revealPhys.lastSpecialAnimationTag
				+ " poppedUp=" + revealPhys.isPoppedUp
				+ " revealTargetZ=" + revealPhys.TargetPosition.z);
			return;
		}
		float clampedZ = GetRevealZonePosition().z;
		Vector3 revealTarget = revealPhys.TargetPosition;
		bool clamped = clampedZ < revealTarget.z - 0.0001f;
		// [RevealZDiag] temporary reproduction instrumentation (see LogRevealZoneZViolation)
		TestManager.Log("[CombatUXManager][RevealZDiag] ReClamp deckCount=" + physicalCardsInDeck.Count + " clampedZ=" + clampedZ + " revealTargetZ(before)=" + revealTarget.z + " applied=" + clamped);
		if (clamped)
		{
			revealTarget.z = clampedZ;
			revealPhys.SetTargetPosition(revealTarget);
		}
	}

	// [RevealZDiag] Temporary reproduction instrumentation for the reported bug: a deck card's
	// text renders in front of the revealed card when the deck grows (suspected stale reveal z).
	// Read-only detector, no state changes. Compares the reveal-zone card against every deck card
	// on two levels:
	//   TARGET level — a deck card whose rest TargetPosition.z is in front of the reveal card's
	//     target means some re-clamp path was skipped or used a stale deck count.
	//   ACTUAL level — same comparison on live transform positions while neither card is
	//     tweening/animating means the card never reached its (correct) target.
	// Offenders with isPlayingSpecialAnimation are excluded (pop-up peaks legitimately sit in
	// front of the reveal card); the actual-level check also excludes in-flight tweens.
	// Call sites: UpdateAllPhysicalCardTargets, AddPhysicalCardToDeck, reveal-entry landing.
	private void LogRevealZoneZViolation(string context)
	{
		if (physicalCardInRevealZone == null) return;
		if (_isDeckFocused) return;
		var revealPhys = physicalCardInRevealZone.GetComponent<CardPhysObjScript>();
		if (revealPhys == null) return;
		if (revealPhys.isPlayingSpecialAnimation || revealPhys.IsPositionTweenPlaying) return;

		float revealTargetZ = revealPhys.TargetPosition.z;
		float revealActualZ = physicalCardInRevealZone.transform.position.z;
		GameObject targetOffender = null;
		GameObject actualOffender = null;
		float targetOffenderZ = float.MaxValue;
		float actualOffenderZ = float.MaxValue;
		// Smaller z = closer to camera = renders in front; deck card in front of reveal = violation.
		for (int i = 0; i < physicalCardsInDeck.Count; i++)
		{
			var card = physicalCardsInDeck[i];
			if (card == null) continue;
			var phys = card.GetComponent<CardPhysObjScript>();
			if (phys == null || phys.isPlayingSpecialAnimation) continue;
			if (phys.TargetPosition.z < revealTargetZ - 0.0001f && phys.TargetPosition.z < targetOffenderZ)
			{
				targetOffenderZ = phys.TargetPosition.z;
				targetOffender = card;
			}
			if (phys.IsPositionTweenPlaying) continue;
			if (card.transform.position.z < revealActualZ - 0.0001f && card.transform.position.z < actualOffenderZ)
			{
				actualOffenderZ = card.transform.position.z;
				actualOffender = card;
			}
		}
		if (targetOffender == null && actualOffender == null) return;
		string offenderDesc = "";
		if (targetOffender != null)
			offenderDesc += " | TARGET offender=" + targetOffender.name + " targetZ=" + targetOffenderZ;
		if (actualOffender != null)
			offenderDesc += " | ACTUAL offender=" + actualOffender.name + " actualZ=" + actualOffenderZ;
		TestManager.LogWarning("[CombatUXManager][RevealZDiag] REVEAL-Z VIOLATION context=" + context
			+ " deckCount=" + physicalCardsInDeck.Count
			+ " revealCard=" + physicalCardInRevealZone.name
			+ " revealTargetZ=" + revealTargetZ
			+ " revealActualZ=" + revealActualZ
			+ " idealRevealZ=" + GetRevealZonePosition().z
			+ offenderDesc);
	}

	/// <summary>
	/// Probe sample fired by CardPhysObjScript when the reveal-zone card's position tween
	/// completes (VISUAL-FIX 2026-09-11). Every static LogRevealZoneZViolation call site runs
	/// while the reveal card may still be tweening — a state the probe skips — so inversions
	/// that only existed at landed/rest moments were never logged (the 2026-09-11 batch-insert
	/// reproduction produced zero warnings while the bleed was on screen). Completion time
	/// passes the probe's IsPositionTweenPlaying guard.
	/// </summary>
	public void NotifyRevealCardPositionTweenLanded()
	{
		LogRevealZoneZViolation("RevealTweenLanded");
		ScheduleSettledStateDump();
	}

	// [RevealZDiag] temporary: schedule rest-state snapshots after deck mutations / tween
	// landings. The 2026-09-11 "fixed cover" state exists only AFTER all tweens settle, which
	// no existing probe call site samples (they all run mid-motion and early-return).
	private void ScheduleSettledStateDump()
	{
		Invoke(nameof(DumpSettledRevealZState), 1.0f);
		Invoke(nameof(DumpSettledRevealZState), 3.0f);
	}

	// [RevealZDiag] temporary: rest-state snapshot + near-tie detector. Logs only. The strict
	// inversion probe stays silent for root z gaps in (0, 0.06) — the text-slab band — and for
	// coverers outside physicalCardsInDeck; this dump shows the full picture at rest.
	public void DumpSettledRevealZState()
	{
		if (!Application.isPlaying) return;
		if (physicalCardInRevealZone == null && physicalCardsInDeck.Count == 0) return;
		var sb = new System.Text.StringBuilder();
		sb.Append("[CombatUXManager][RevealZDiag] SETTLED deckCount=" + physicalCardsInDeck.Count);
		var reveal = physicalCardInRevealZone;
		if (reveal != null)
		{
			var rp = reveal.GetComponent<CardPhysObjScript>();
			sb.Append(" | reveal=" + reveal.name
				+ " pos=" + reveal.transform.position.ToString("F3")
				+ " target=" + rp.TargetPosition.ToString("F3")
				+ " tween=" + rp.IsPositionTweenPlaying
				+ " cb=" + rp.PositionTweenHasCompletionCallback
				+ " special=" + rp.isPlayingSpecialAnimation
				+ " pending=" + rp.isPendingSlotIn
				+ " alsoInDeckIdx=" + physicalCardsInDeck.IndexOf(reveal));
		}
		else
		{
			sb.Append(" | reveal=null");
		}
		if (physicalCardsInDeck.Count > 0)
		{
			var front = physicalCardsInDeck[physicalCardsInDeck.Count - 1];
			if (front != null)
			{
				var fp = front.GetComponent<CardPhysObjScript>();
				sb.Append(" | front=[" + (physicalCardsInDeck.Count - 1) + "] " + front.name
					+ " pos=" + front.transform.position.ToString("F3")
					+ " target=" + fp.TargetPosition.ToString("F3")
					+ " tween=" + fp.IsPositionTweenPlaying
					+ " special=" + fp.isPlayingSpecialAnimation
					+ " pending=" + fp.isPendingSlotIn);
			}
		}
		TestManager.Log(sb.ToString());
		// Near-tie detector: text slabs span 0.06 in front of each card face, so any rest pair
		// closer than this bleeds without tripping the strict-inversion probe above.
		var physCards = new System.Collections.Generic.List<CardPhysObjScript>();
		foreach (var c in physicalCardsInDeck)
		{
			if (c == null) continue;
			var p = c.GetComponent<CardPhysObjScript>();
			if (p != null) physCards.Add(p);
		}
		if (physicalCardInRevealZone != null)
		{
			var p = physicalCardInRevealZone.GetComponent<CardPhysObjScript>();
			if (p != null) physCards.Add(p);
		}
		for (int i = 0; i < physCards.Count; i++)
		{
			for (int j = i + 1; j < physCards.Count; j++)
			{
				var a = physCards[i];
				var b = physCards[j];
				if (a.isPlayingSpecialAnimation || b.isPlayingSpecialAnimation) continue;
				if (a.IsPositionTweenPlaying || b.IsPositionTweenPlaying) continue;
				float gap = Mathf.Abs(a.transform.position.z - b.transform.position.z);
				if (gap < 0.07f)
					TestManager.LogWarning("[CombatUXManager][RevealZDiag] NEAR-TIE gap=" + gap.ToString("F4")
						+ " A=" + a.name + " posZ=" + a.transform.position.z.ToString("F3") + " targetZ=" + a.TargetPosition.z.ToString("F3")
						+ " | B=" + b.name + " posZ=" + b.transform.position.z.ToString("F3") + " targetZ=" + b.TargetPosition.z.ToString("F3"));
			}
		}
	}

	// [RevealZDiag] Temporary: PER-FRAME cover monitor for the reveal-zone occlusion bug.
	// Every existing probe (LogRevealZoneZViolation, SETTLED, NEAR-TIE) is either sampled at
	// discrete moments or early-returns while a card is animating/tweening, so the actual cover
	// frames were never captured. This runs in LateUpdate (after DOTween, which updates in
	// Update), scans every physical card, and reports the exact frame on which another card's
	// plane crosses in FRONT of the reveal card's plane while the two overlap on screen. That
	// names the coverer, its driving state and its special-animation source tag at the moment it
	// happens, with no inference. Reads state only; writes nothing. Remove with the rest of the
	// [RevealZDiag] tooling (docs/RevealZCover_Handoff.md §6).
	private float _coverEpisodeStart = -1f;
	private GameObject _coverEpisodeCard;
	private float _coverEpisodeWorstGap;
	private int _coverEpisodeFrames;
	private float _coverEpisodeLastLogTime;

	/// <summary>Reveal-zone card plane vs another card's plane: this much in front is a hard cover,
	/// less is the text-slab band (a card's text child sits 0.06 in front of its own face).</summary>
	private const float CoverTextSlab = 0.06f;

	private void LateUpdate()
	{
		if (!Application.isPlaying) return;
		MonitorRevealZoneCover();
	}

	private void MonitorRevealZoneCover()
	{
		var reveal = physicalCardInRevealZone;
		var revealPhys = reveal != null ? reveal.GetComponent<CardPhysObjScript>() : null;
		if (revealPhys == null || revealPhys.cardFace == null)
		{
			EndCoverEpisode("noRevealCard");
			return;
		}
		Bounds revealFace = revealPhys.cardFace.bounds;
		float revealZ = reveal.transform.position.z;

		GameObject worst = null;
		float worstGap = 0f;
		CardPhysObjScript worstPhys = null;
		var all = CardPhysObjScript.AllPhysicalCards;
		for (int i = 0; i < all.Count; i++)
		{
			var p = all[i];
			if (p == null || p == revealPhys) continue;
			if (p.transform.IsChildOf(reveal.transform)) continue;
			if (p.cardFace == null) continue;
			// Bigger z = further from the camera. Only a card with SMALLER z can be in front.
			float gap = revealZ - p.transform.position.z;
			if (gap <= 0.001f) continue;
			if (!OverlapsOnScreen(revealFace, p.cardFace.bounds)) continue;
			if (gap > worstGap)
			{
				worstGap = gap;
				worst = p.gameObject;
				worstPhys = p;
			}
		}

		if (worst == null)
		{
			EndCoverEpisode("clear");
			return;
		}
		if (_coverEpisodeStart < 0f || _coverEpisodeCard != worst)
		{
			EndCoverEpisode("covererChanged");
			_coverEpisodeStart = Time.time;
			_coverEpisodeCard = worst;
			_coverEpisodeWorstGap = worstGap;
			_coverEpisodeFrames = 1;
			_coverEpisodeLastLogTime = Time.time;
			int deckIndex = physicalCardsInDeck.IndexOf(worst);
			TestManager.LogWarning("[CombatUXManager][RevealZDiag] COVER-START t=" + Time.time.ToString("F2")
				+ " penetration=" + worstGap.ToString("F3") + " (" + (worstGap > CoverTextSlab ? "HARD" : "text-slab band") + ")"
				+ " deckCount=" + physicalCardsInDeck.Count
				+ " deckFocused=" + _isDeckFocused
				+ " effectAnims=" + (combatManager != null && combatManager.isPlayingEffectAnimations)
				+ "\n    coverer=[" + deckIndex + "] " + DescribeCardForCover(worstPhys, deckIndex)
				+ "\n    reveal=" + DescribeCardForCover(revealPhys, physicalCardsInDeck.IndexOf(reveal))
				+ "\n    idealRevealZ=" + GetRevealZonePosition().z.ToString("F3"));
			return;
		}
		_coverEpisodeFrames++;
		_coverEpisodeWorstGap = Mathf.Max(_coverEpisodeWorstGap, worstGap);
		// Heartbeat so a long cover shows whether it is static or drifting (1 Hz cap).
		if (Time.time - _coverEpisodeLastLogTime >= 1f)
		{
			_coverEpisodeLastLogTime = Time.time;
			TestManager.LogWarning("[CombatUXManager][RevealZDiag] COVER-CONTINUE t=" + Time.time.ToString("F2")
				+ " frames=" + _coverEpisodeFrames + " penetration=" + worstGap.ToString("F3")
				+ " covererZ=" + worst.transform.position.z.ToString("F3")
				+ " covererTargetZ=" + worstPhys.TargetPosition.z.ToString("F3")
				+ " revealZ=" + revealZ.ToString("F3")
				+ " revealTargetZ=" + revealPhys.TargetPosition.z.ToString("F3"));
		}
	}

	private void EndCoverEpisode(string reason)
	{
		if (_coverEpisodeStart < 0f) return;
		float duration = Time.time - _coverEpisodeStart;
		// Always reported, blips included: the END line carries the duration/frame count that
		// distinguishes a real cover (tens of frames) from single-frame z-fighting noise, so no
		// COVER-START is ever left unexplained.
		TestManager.LogWarning("[CombatUXManager][RevealZDiag] COVER-END reason=" + reason
			+ " coverer=" + (_coverEpisodeCard != null ? _coverEpisodeCard.name : "null")
			+ " duration=" + duration.ToString("F3") + " frames=" + _coverEpisodeFrames
			+ " worstPenetration=" + _coverEpisodeWorstGap.ToString("F3")
			+ (_coverEpisodeFrames <= 2 && _coverEpisodeWorstGap <= CoverTextSlab ? " (blip)" : ""));
		_coverEpisodeStart = -1f;
		_coverEpisodeCard = null;
		_coverEpisodeWorstGap = 0f;
		_coverEpisodeFrames = 0;
	}

	private static string DescribeCardForCover(CardPhysObjScript p, int deckIndex)
	{
		if (p == null) return "null";
		return p.name
			+ " pos=" + p.transform.position.ToString("F3")
			+ " targetZ=" + p.TargetPosition.z.ToString("F3")
			+ " tween=" + p.IsPositionTweenPlaying
			+ " cb=" + p.PositionTweenHasCompletionCallback
			+ " special=" + p.isPlayingSpecialAnimation
			+ " specialTag=" + (string.IsNullOrEmpty(p.lastSpecialAnimationTag) ? "-" : p.lastSpecialAnimationTag)
			+ " drivesPos=" + p.specialAnimationDrivesPosition
			+ " pinsPos=" + p.SpecialAnimationPinsPosition
			+ " poppedUp=" + p.isPoppedUp
			+ " pending=" + p.isPendingSlotIn
			+ " faceUp=" + p.isFaceUp
			+ " inDeckIdx=" + deckIndex;
	}

	/// <summary>Screen-space (XY) overlap of two card faces; a sliver does not count as a cover.</summary>
	private static bool OverlapsOnScreen(Bounds a, Bounds b)
	{
		float minX = Mathf.Max(a.min.x, b.min.x);
		float maxX = Mathf.Min(a.max.x, b.max.x);
		float minY = Mathf.Max(a.min.y, b.min.y);
		float maxY = Mathf.Min(a.max.y, b.max.y);
		if (maxX <= minX || maxY <= minY) return false;
		float overlapArea = (maxX - minX) * (maxY - minY);
		float revealArea = a.size.x * a.size.y;
		return revealArea <= 0.0001f || overlapArea >= 0.08f * revealArea;
	}

	/// <summary>
	/// Guarded re-clamp of the reveal-zone card's target z against the analytic deck front z.
	/// VISUAL-FIX(2026-09-11): reveal card fell a full tween duration behind batch deck inserts.
	///   Cause:    This guard deferred while ANY position tween played. Deck cards have no such
	///             guard and retarget immediately, so the 2nd+ card of a batch insert
	///             (RIFT_PRIEST generating 2+ believers) shifted the deck +zOffset while the
	///             reveal card's matching shift waited for its previous (plain, callback-less)
	///             re-clamp tween to finish: the deck front card landed on its new slot and sat
	///             IN FRONT of the still-chasing reveal card for the rest of its flight (text
	///             slab pokes through first — see docs/RenderLayering.md). A single insert never
	///             deferred, which is why only N>=2 batches reproduced.
	///   Fix:      Defer only to tweens that CARRY a completion callback (the reveal-entry
	///             tween: a restart would kill its input-unblock; it re-clamps itself on landing
	///             via wrappedOnComplete in MovePhysicalCardToRevealZone). Plain re-clamp flights
	///             restart immediately, in the same frame/duration/ease as the deck retarget
	///             batch — equal 0.5 z steps plus an identical progress curve keep the reveal
	///             card in front of the deck front card at every point of the flight.
	///   Affects:  CardPhysObjScript (PositionTweenHasCompletionCallback, StartPositionTween
	///             completion wiring + landed probe sample), this method, new
	///             NotifyRevealCardPositionTweenLanded.
	///   Regress:  RIFT_PRIEST-style batch generation of 2+ tokens: the revealed card stays in
	///             front of the deck front card between and after the inserts (no back-card text
	///             over it). Reveal entry still unblocks input exactly once on landing;
	///             single-token insert, shuffle, reveal-to-bottom and row 86 hover unregressed.
	/// </summary>
	private void TryReClampRevealZoneTargetZ()
	{
		if (physicalCardInRevealZone == null) return;
		var revealPhys = physicalCardInRevealZone.GetComponent<CardPhysObjScript>();
		if (revealPhys == null) return;
		if (!revealPhys.IsPositionTweenPlaying)
		{
			ReClampRevealZoneTargetZ();
			return;
		}
		if (!revealPhys.PositionTweenHasCompletionCallback)
		{
			// Plain (callback-less) tween — e.g. a previous re-clamp flight: restarting it
			// immediately keeps the reveal card's z shift in the same frame/duration/ease batch
			// as the deck retarget (equal 0.5 z steps + identical progress curve keep it in
			// front of the deck front card at every point of the flight).
			ReClampRevealZoneTargetZ();
			return;
		}
		// VISUAL-FIX(2026-09-11): the reveal-ENTRY tween carries the input unblock. Deferring
		//   the re-clamp until it landed let batch inserts move the deck front card first, and
		//   the landing chase then crossed the already-occupied slot (transient cover, RIFT_PRIEST
		//   double-token repro). Instead: retake the callback and restart the tween onto the
		//   latest reveal z right now — the flight stays deck-batch-synchronized, and the unblock
		//   fires exactly once on the restarted tween's landing.
		float clampedZ = GetRevealZonePosition().z;
		if (clampedZ < revealPhys.TargetPosition.z - 0.0001f)
		{
			var entryCallback = revealPhys.RetakePositionTweenCompletionCallback();
			revealPhys.SetTargetPosition(
				new Vector3(revealPhys.TargetPosition.x, revealPhys.TargetPosition.y, clampedZ),
				entryCallback);
			// [RevealZDiag] temporary reproduction instrumentation (see LogRevealZoneZViolation)
			TestManager.Log("[CombatUXManager][RevealZDiag] TryReClamp RESTART entryTweenWithCallback card=" + physicalCardInRevealZone.name + " clampedZ=" + clampedZ);
		}
	}

	/// <summary>
	/// Update all cards' target positions based on physicalCardsInDeck order
	/// </summary>
	public void UpdateAllPhysicalCardTargets()
	{
		// Guard: skip update when deck is focused to prevent interference
		if (_isDeckFocused)
		{
			return;
		}
		TestManager.Log("[CombatUXManager] UpdateAllPhysicalCardTargets START deckCount=" + physicalCardsInDeck.Count + " layoutCount=" + GetLayoutDeckCount());
		// Update card positions in deck
		for (int i = 0; i < physicalCardsInDeck.Count; i++)
		{
			var card = physicalCardsInDeck[i];
			var physScript = card.GetComponent<CardPhysObjScript>();
			if (physScript == null) continue;

			// Calculate target position including per-card layout offset
			Vector3 targetPos = GetFinalDeckPositionForCard(physScript, i);
			Quaternion targetRot = GetFinalDeckRotationForCard(physScript);

			TestManager.Log("[CombatUXManager] UpdateAllPhysicalCardTargets card=" + card.name + " index=" + i + " isPending=" + physScript.isPendingSlotIn + " currentPos=" + card.transform.position + " targetPos=" + targetPos);

			// Set target position, rotation and scale (card handles animation in its own Update)
			// Cascade mode: per-index depth scale (uniform physicalCardDeckSize when disabled)
			physScript.SetTargetPosition(targetPos);
			physScript.SetTargetScale(GetDeckScaleAtIndex(i));
			physScript.SetTargetRotation(targetRot);
		}
		// Float Stack mode: deck cards never show their big shadow (only the revealed card's,
		// driven to the anchor). Idempotent per-card guarded toggle.
		ApplyFloatStackShadowSuppression();
		// VISUAL-FIX(2026-07-18): continuous half of the reveal-zone occlusion fix (see
		// GetRevealZonePosition). Deck count changes mid-combat (AddTempCard, Stage, Bury...),
		// so the reveal card's target z is re-clamped on every deck layout update. Skipped while
		// a position tween plays: a restart kills the in-flight tween without firing its
		// completion callback (the reveal-entry tween carries the input unblock). The entry
		// tween re-clamps itself on landing via wrappedOnComplete.
		TryReClampRevealZoneTargetZ();
		// [RevealZDiag] temporary reproduction instrumentation (see LogRevealZoneZViolation)
		LogRevealZoneZViolation("UpdateAllPhysicalCardTargets");
		ScheduleSettledStateDump();
		TestManager.Log("[CombatUXManager] UpdateAllPhysicalCardTargets END");
	}

	/// <summary>
	/// Apply animation result to physical deck ordering so subsequent animations
	/// see the correct intermediate state.
	/// </summary>
	public void ApplyAnimationResult(AnimationRequest request)
	{
		if (request == null) return;

		string deckBefore = "";
		for (int i = 0; i < physicalCardsInDeck.Count; i++)
		{
			var p = physicalCardsInDeck[i].GetComponent<CardPhysObjScript>();
			deckBefore += "[" + i + "]" + physicalCardsInDeck[i].name + "(pending=" + (p != null && p.isPendingSlotIn) + ") ";
		}
		string targetIndicesStr = request.targetIndices != null ? string.Join(",", request.targetIndices) : "null";
		TestManager.Log("[CombatUXManager] ApplyAnimationResult START type=" + request.type + " targetIndices=" + targetIndicesStr + " snapshotDeckSize=" + request.snapshotDeckSize + " deckBefore=" + deckBefore);

		switch (request.type)
		{
			case AnimationRequestType.MoveToBottomBatch:
				if (request.targetCards == null) break;
				foreach (var card in request.targetCards)
				{
					var phys = GetPhysicalCard(card);
					if (phys != null)
					{
						physicalCardsInDeck.Remove(phys);
						// VISUAL-FIX(2026-05-24): ApplyAnimationResult inserts moved cards before pending slot-in cards
						//   Cause:    Pending cards from AddTempCard (later chain) are still in physicalCardsInDeck
						//             but must be skipped when inserting cards moved by bury/stage/apply.
						//   Affects:  ApplyAnimationResult, MoveToBottomBatch, MoveToTopBatch, MoveToBottom, MoveToTop
						//   Regress:  Chain AddTempCard then Bury in same combat; verify buried card lands after pending cards
						//   Related:  RIFT_INSECT + any Bury card
						int insertIndex = 0;
						for (int i = 0; i < physicalCardsInDeck.Count; i++)
						{
							var pendingPhys = physicalCardsInDeck[i].GetComponent<CardPhysObjScript>();
							if (pendingPhys != null && !pendingPhys.isPendingSlotIn)
							{
								break;
							}
							insertIndex = i + 1;
						}
						physicalCardsInDeck.Insert(insertIndex, phys);
						// Debug.Log("[CombatUXManager] ApplyAnimationResult MoveToBottomBatch inserted " + phys.name + " at index=" + insertIndex + " (skipped " + insertIndex + " pending cards)");
					}
					else
					{
						// Debug.LogWarning("[CombatUXManager] ApplyAnimationResult MoveToBottomBatch physical not found for " + card.name);
					}
				}
				break;
			case AnimationRequestType.MoveToTopBatch:
				if (request.targetCards == null) break;
				foreach (var card in request.targetCards)
				{
					var phys = GetPhysicalCard(card);
					if (phys != null)
					{
						// VISUAL-FIX(2026-09-11) hardening: a card the reveal zone still owns must never
						// be double-tracked — clear the reveal reference before the deck list claims it
						// (see MoveRevealedCardToIndex for the failure mode).
						if (physicalCardInRevealZone == phys)
						{
							physicalCardInRevealZone = null;
						}
						physicalCardsInDeck.Remove(phys);
						// VISUAL-FIX(2026-05-24): ApplyAnimationResult appends moved cards before pending slot-in cards
						//   Cause:    Same as MoveToBottomBatch skip logic: pending cards must not block append position.
						//   Affects:  ApplyAnimationResult, MoveToTopBatch, MoveToTop
						//   Regress:  Same as MoveToBottomBatch skip logic
						//   Related:  RIFT_INSECT + any Stage card
						int appendIndex = physicalCardsInDeck.Count;
						for (int i = physicalCardsInDeck.Count - 1; i >= 0; i--)
						{
							var pendingPhys = physicalCardsInDeck[i].GetComponent<CardPhysObjScript>();
							if (pendingPhys != null && !pendingPhys.isPendingSlotIn)
							{
								appendIndex = i + 1;
								break;
							}
						}
						physicalCardsInDeck.Insert(appendIndex, phys);
						// Debug.Log("[CombatUXManager] ApplyAnimationResult MoveToTopBatch inserted " + phys.name + " at index=" + appendIndex + " (skipped " + (physicalCardsInDeck.Count - 1 - appendIndex) + " pending cards)");
					}
					else
					{
						// Debug.LogWarning("[CombatUXManager] ApplyAnimationResult MoveToTopBatch physical not found for " + card.name);
					}
				}
				break;
			case AnimationRequestType.MoveToTopPopUpBatch:
				// Same as MoveToTopBatch: remove each target card and append after non-pending cards
				// VISUAL-FIX(2026-09-11): a deferred stage (round-start effect playing after its staged
				//   card was already revealed) resolved the target physical THROUGH the reveal-zone
				//   cache and re-inserted it into physicalCardsInDeck while physicalCardInRevealZone
				//   still pointed at it — double-tracked. Clear the reveal reference before the deck
				//   list claims the card (full VISUAL-FIX block at MoveRevealedCardToIndex).
				if (request.targetCards == null) break;
				foreach (var card in request.targetCards)
				{
					var phys = GetPhysicalCard(card);
					if (phys != null)
					{
						if (physicalCardInRevealZone == phys)
						{
							physicalCardInRevealZone = null;
						}
						physicalCardsInDeck.Remove(phys);
						int appendIndex = physicalCardsInDeck.Count;
						for (int i = physicalCardsInDeck.Count - 1; i >= 0; i--)
						{
							var pendingPhys = physicalCardsInDeck[i].GetComponent<CardPhysObjScript>();
							if (pendingPhys != null && !pendingPhys.isPendingSlotIn)
							{
								appendIndex = i + 1;
								break;
							}
						}
						physicalCardsInDeck.Insert(appendIndex, phys);
					}
				}
				break;
			case AnimationRequestType.MoveToBottom:
				if (request.targetCard != null)
				{
					var phys = GetPhysicalCard(request.targetCard);
					if (phys != null)
					{
						physicalCardsInDeck.Remove(phys);
						// Skip over cards pending their own slot-in animation
						int insertIndex = 0;
						for (int i = 0; i < physicalCardsInDeck.Count; i++)
						{
							var pendingPhys = physicalCardsInDeck[i].GetComponent<CardPhysObjScript>();
							if (pendingPhys != null && !pendingPhys.isPendingSlotIn)
							{
								break;
							}
							insertIndex = i + 1;
						}
						physicalCardsInDeck.Insert(insertIndex, phys);
						// Debug.Log("[CombatUXManager] ApplyAnimationResult MoveToBottom inserted " + phys.name + " at index=" + insertIndex);
					}
				}
				break;
			case AnimationRequestType.MoveToTop:
				if (request.targetCard != null)
				{
					var phys = GetPhysicalCard(request.targetCard);
					if (phys != null)
					{
						// VISUAL-FIX(2026-09-11) hardening: clear reveal ownership before the deck list
						// claims the card (see MoveRevealedCardToIndex for the failure mode).
						if (physicalCardInRevealZone == phys)
						{
							physicalCardInRevealZone = null;
						}
						physicalCardsInDeck.Remove(phys);
						// Append after all non-special-animation cards
						int appendIndex = physicalCardsInDeck.Count;
						for (int i = physicalCardsInDeck.Count - 1; i >= 0; i--)
						{
							var pendingPhys = physicalCardsInDeck[i].GetComponent<CardPhysObjScript>();
							if (pendingPhys != null && !pendingPhys.isPendingSlotIn)
							{
								appendIndex = i + 1;
								break;
							}
						}
						physicalCardsInDeck.Insert(appendIndex, phys);
						// Debug.Log("[CombatUXManager] ApplyAnimationResult MoveToTop inserted " + phys.name + " at index=" + appendIndex);
					}
				}
				break;
			case AnimationRequestType.MoveToIndex:
				if (request.targetCard != null)
				{
					var phys = GetPhysicalCard(request.targetCard);
					if (phys != null)
					{
						physicalCardsInDeck.Remove(phys);
						int idx = Mathf.Clamp(request.targetIndex, 0, physicalCardsInDeck.Count);
						physicalCardsInDeck.Insert(idx, phys);
						// Debug.Log("[CombatUXManager] ApplyAnimationResult MoveToIndex inserted " + phys.name + " at index=" + idx + " requested=" + request.targetIndex);
					}
				}
				break;
			case AnimationRequestType.Destroy:
				if (request.targetCard != null)
				{
					var phys = GetPhysicalCard(request.targetCard);
					if (phys != null)
					{
						physicalCardsInDeck.Remove(phys);
						// Debug.Log("[CombatUXManager] ApplyAnimationResult Destroy removed " + phys.name);
					}
				}
				break;
			case AnimationRequestType.Shuffle:
				// Update physicalCardsInDeck order to match shuffled logical order.
				// Actual transform movement is handled by PlayShuffleAnimationInternal.
				RebuildPhysicalDeckFromShuffledList(request.targetCards);
				break;
		}

		InvalidateCardScriptCache();

		string deckAfter = "";
		for (int i = 0; i < physicalCardsInDeck.Count; i++)
		{
			var p = physicalCardsInDeck[i].GetComponent<CardPhysObjScript>();
			deckAfter += "[" + i + "]" + physicalCardsInDeck[i].name + "(pending=" + (p != null && p.isPendingSlotIn) + ") ";
		}
		TestManager.Log("[CombatUXManager] ApplyAnimationResult END deckCount=" + physicalCardsInDeck.Count + " deckAfter=" + deckAfter);
	}

	#endregion

	#region Deck Focus / Peel System

	/// <summary>
	/// Focus on a card in the deck by peeling cards in front of it
	/// </summary>
	public IEnumerator FocusOnCardCoroutine(CardScript targetCard)
	{

		if (!enablePeelDeck)
		{

			yield break;
		}
		if (targetCard == null)
		{

			yield break;
		}

		// Get physical card
		BuildCardScriptToPhysicalDictionary();
		GameObject physicalCard = GetPhysicalCardFromLogicalCard(targetCard);
		if (physicalCard == null)
		{
			// Debug.LogWarning("[CombatUXManager] FocusOnCardCoroutine: No physical card found for " + targetCard.name);
			yield break;
		}

		int targetIndex = GetPhysicalCardDeckIndex(physicalCard);
		if (targetIndex < 0)
		{

			yield break;
		}

		// Already focused on this card
		if (_isDeckFocused && _currentFocusCard == targetCard)
		{

			yield break;
		}

		TestManager.Log("[CombatUXManager] FocusOnCardCoroutine START target=" + targetCard.name + " targetIndex=" + targetIndex + " isFocused=" + _isDeckFocused + " currentFocus=" + (_currentFocusCard != null ? _currentFocusCard.name : "null") + " time=" + Time.time);

		if (!_isDeckFocused)
		{

			// Start new peel
			yield return StartCoroutine(StartPeelCoroutine(targetIndex));
		}
		else
		{
			// Transition focus to different card
			GameObject currentPhysical = GetPhysicalCardFromLogicalCard(_currentFocusCard);
			int currentIndex = currentPhysical != null ? GetPhysicalCardDeckIndex(currentPhysical) : -1;

			if (currentIndex < 0)
			{
				// Current focus card no longer in deck, start fresh

				yield return StartCoroutine(StartPeelCoroutine(targetIndex));
			}
			else
			{

				yield return StartCoroutine(TransitionFocusCoroutine(targetIndex, currentIndex));
			}
		}

		_currentFocusCard = targetCard;
		_isDeckFocused = true;

		TestManager.Log("[CombatUXManager] FocusOnCardCoroutine END target=" + targetCard.name + " time=" + Time.time);

	}

	/// <summary>
	/// Start peeling deck to expose target card at specified index.
	/// Cards in front (index > targetIndex) slide down off-screen from their CURRENT
	/// positions; the remaining segment [0..targetIndex] re-layouts through the cascade
	/// seam with _focusSegmentCount = targetIndex + 1, so the focus card lands on the
	/// cascade front slot (physicalCardDeckPos anchor, maximum cascade scale).
	/// </summary>
	private IEnumerator StartPeelCoroutine(int targetIndex)
	{

		TestManager.Log("[CombatUXManager] StartPeelCoroutine START targetIndex=" + targetIndex + " time=" + Time.time);

		var count = physicalCardsInDeck.Count;
		if (count == 0 || targetIndex < 0 || targetIndex >= count)
			yield break;

		// Mark deck as focused early to prevent UpdateAllPhysicalCardTargets from interfering
		// during peel. The segment count drives the layout seams; the exiting reveal-zone card
		// does NOT occupy a cascade slot, so the +1 from revealCardCountsAsDeckFront must not
		// leak into the segment count.
		_isDeckFocused = true;
		_focusSegmentCount = targetIndex + 1;

		AnimationStateTracker.me?.RegisterAnimation();

		// Animate all cards to their final positions (parallel) including reveal zone exit
		int animCompletedCount = 0;
		int animTotalCount = 0;

		// Move reveal zone card out of screen downward
		if (physicalCardInRevealZone != null)
		{

			var revealPhysScript = physicalCardInRevealZone.GetComponent<CardPhysObjScript>();
			if (revealPhysScript != null)
			{
				revealPhysScript.BeginSpecialAnimation(true);
				revealPhysScript.SetRotationImmediate(Quaternion.identity);
			}

			Vector3 exitPos = GetRevealZonePosition() + Vector3.down * revealCardExitDistance;
			animTotalCount++;
			physicalCardInRevealZone.transform.DOMove(exitPos, CombatAnimationSpeed.ScaleDuration(peelCardDuration))
				.SetEase(Ease.InOutQuad)
				.OnComplete(() =>
				{
					animCompletedCount++;
				});
		}

		_peeledCards.Clear();

		for (int i = 0; i < count; i++)
		{
			var card = physicalCardsInDeck[i];
			if (card == null) continue;
			var physScript = card.GetComponent<CardPhysObjScript>();
			if (physScript == null) continue;

			bool willPeel = i > targetIndex;

			if (willPeel)
			{
				// Peel this card: straight down from its CURRENT transform position. Never
				// route through the layout seam — out-of-segment indices would clamp onto
				// the focus slot and peel from the wrong origin.
				_peeledCards.Add(card);

				Vector3 peelPos = card.transform.position + Vector3.down * peelSlideDistance;

				float peelDelay = CombatAnimationSpeed.ScaleDuration((count - i) * peelStaggerDelay);
				animTotalCount++;
				physScript.BeginSpecialAnimation(true);
				card.transform.DOMove(peelPos, CombatAnimationSpeed.ScaleDuration(peelCardDuration))
					.SetEase(Ease.InOutQuad)
					.SetDelay(peelDelay)
					.OnComplete(() =>
					{
						animCompletedCount++;
						// Ensure TargetPosition is synced to peelPos before releasing special animation flag
						physScript.SetTargetPosition(peelPos);
						physScript.SetTargetRotation(GetFinalDeckRotationForCard(physScript));
						physScript.isPlayingSpecialAnimation = false;
					});
			}
			else
			{
				// Segment card: shift to its cascade position inside the focused segment and
				// scale to the segment depth scale (focus card grows to the front-slot scale).
				Vector3 finalPos = GetFinalDeckPositionForCard(physScript, i);
				Vector3 finalScale = GetDeckScaleAtIndex(i, _focusSegmentCount);
				animTotalCount++;
				physScript.BeginSpecialAnimation(true);
				physScript.SetTargetPosition(finalPos);
				physScript.SetTargetScale(finalScale);
				physScript.SetTargetRotation(GetFinalDeckRotationForCard(physScript));
				card.transform.DOMove(finalPos, CombatAnimationSpeed.ScaleDuration(deckShiftDuration))
					.SetEase(Ease.OutQuad)
					.OnComplete(() =>
					{
						animCompletedCount++;
						physScript.isPlayingSpecialAnimation = false;
					});
				card.transform.DOScale(finalScale, CombatAnimationSpeed.ScaleDuration(deckShiftDuration))
					.SetEase(Ease.OutQuad);
			}
		}

		yield return new WaitUntil(() => animCompletedCount >= animTotalCount);

		AnimationStateTracker.me?.CompleteAnimation();

		TestManager.Log("[CombatUXManager] StartPeelCoroutine END targetIndex=" + targetIndex + " time=" + Time.time);
	}

	/// <summary>
	/// Transition focus from one card to another. Recomputes the focused segment count
	/// (newTargetIndex + 1) and diffs the peeled set: cards leaving the segment peel
	/// down from their current position, cards entering/staying in the segment tween
	/// to the new segment cascade layout (position + scale). Already-peeled cards that
	/// stay peeled are left untouched (peeling them again would double the slide).
	/// </summary>
	private IEnumerator TransitionFocusCoroutine(int newTargetIndex, int currentTargetIndex)
	{

		TestManager.Log("[CombatUXManager] TransitionFocusCoroutine START newIndex=" + newTargetIndex + " currentIndex=" + currentTargetIndex + " time=" + Time.time);

		var count = physicalCardsInDeck.Count;
		if (count == 0 || newTargetIndex < 0 || newTargetIndex >= count)
			yield break;

		AnimationStateTracker.me?.RegisterAnimation();

		// Recompute the focused segment count; the layout seams pick it up immediately.
		_focusSegmentCount = newTargetIndex + 1;

		// Determine which cards should be peeled at the end
		var shouldBePeeled = new HashSet<GameObject>();
		for (int i = newTargetIndex + 1; i < count; i++)
		{
			if (physicalCardsInDeck[i] != null)
				shouldBePeeled.Add(physicalCardsInDeck[i]);
		}

		// Animate all cards to their final positions (parallel)
		int animCompletedCount = 0;
		int animTotalCount = 0;

		var newPeeledCards = new List<GameObject>();

		for (int i = 0; i < count; i++)
		{
			var card = physicalCardsInDeck[i];
			if (card == null) continue;
			var physScript = card.GetComponent<CardPhysObjScript>();
			if (physScript == null) continue;

			if (shouldBePeeled.Contains(card))
			{
				newPeeledCards.Add(card);

				if (_peeledCards.Contains(card))
				{
					// Already peeled and stays peeled: leave it off-screen untouched.
					continue;
				}

				// Newly peeled: straight down from its CURRENT position (never through
				// the layout seam — out-of-segment indices would clamp onto the focus slot).
				Vector3 peelPos = card.transform.position + Vector3.down * peelSlideDistance;

				float transDelay = CombatAnimationSpeed.ScaleDuration((count - 1 - i) * peelStaggerDelay);
				animTotalCount++;
				physScript.BeginSpecialAnimation(true);
				card.transform.DOMove(peelPos, CombatAnimationSpeed.ScaleDuration(peelCardDuration))
					.SetEase(Ease.InOutQuad)
					.SetDelay(transDelay)
					.OnComplete(() =>
					{
						animCompletedCount++;
						// Ensure TargetPosition is synced to peelPos before releasing special animation flag
						physScript.SetTargetPosition(peelPos);
						physScript.SetTargetRotation(GetFinalDeckRotationForCard(physScript));
						physScript.isPlayingSpecialAnimation = false;
					});
			}
			else
			{
				// Segment card: tween to the new segment cascade layout (position + scale).
				Vector3 finalPos = GetFinalDeckPositionForCard(physScript, i);
				Vector3 finalScale = GetDeckScaleAtIndex(i, _focusSegmentCount);
				animTotalCount++;
				physScript.BeginSpecialAnimation(true);
				physScript.SetTargetPosition(finalPos);
				physScript.SetTargetScale(finalScale);
				physScript.SetTargetRotation(GetFinalDeckRotationForCard(physScript));
				card.transform.DOMove(finalPos, CombatAnimationSpeed.ScaleDuration(deckShiftDuration))
					.SetEase(Ease.OutQuad)
					.OnComplete(() =>
					{
						animCompletedCount++;
						physScript.isPlayingSpecialAnimation = false;
					});
				card.transform.DOScale(finalScale, CombatAnimationSpeed.ScaleDuration(deckShiftDuration))
					.SetEase(Ease.OutQuad);
			}
		}

		yield return new WaitUntil(() => animCompletedCount >= animTotalCount);

		AnimationStateTracker.me?.CompleteAnimation();

		// Update peeled state
		_peeledCards = newPeeledCards;

		TestManager.Log("[CombatUXManager] TransitionFocusCoroutine END newIndex=" + newTargetIndex + " currentIndex=" + currentTargetIndex + " time=" + Time.time);
	}

	/// <summary>
	/// Restore deck focus: return all peeled cards and re-layout the full cascade.
	/// Clears the focused segment count first so the layout seams hand out full-deck
	/// cascade positions/scales, then tweens every card (position AND scale) to that
	/// layout; peeled cards return from below with stagger.
	/// </summary>
	public IEnumerator RestoreDeckFocusCoroutine()
	{
		if (!enablePeelDeck)
			yield break;
		if (!_isDeckFocused)
			yield break;

		AnimationStateTracker.me?.RegisterAnimation();

		// Clear the segment count so the layout seams return full-deck cascade
		// positions/scales. _isDeckFocused stays true until the end to keep the
		// UpdateAllPhysicalCardTargets guard active during the restore.
		_focusSegmentCount = 0;

		int completedCount = 0;
		int totalCount = 0;

		// Animate all deck cards to their final normal positions in parallel
		for (int i = 0; i < physicalCardsInDeck.Count; i++)
		{
			var card = physicalCardsInDeck[i];
			if (card == null) continue;
			var physScript = card.GetComponent<CardPhysObjScript>();
			if (physScript == null) continue;

			Vector3 finalPos = GetFinalDeckPositionForCard(physScript, i);
			Vector3 finalScale = GetDeckScaleAtIndex(i);
			physScript.BeginSpecialAnimation(true);
			physScript.SetTargetPosition(finalPos);
			physScript.SetTargetScale(finalScale);
			physScript.SetTargetRotation(GetFinalDeckRotationForCard(physScript));

			if (_peeledCards.Contains(card))
			{
				// Peeled card: return from peel position with stagger
				float delay = CombatAnimationSpeed.ScaleDuration(i * peelStaggerDelay);
				totalCount++;
				card.transform.DOMove(finalPos, CombatAnimationSpeed.ScaleDuration(peelCardDuration))
					.SetEase(Ease.InOutQuad)
					.SetDelay(delay)
					.OnComplete(() =>
					{
						completedCount++;
						physScript.isPlayingSpecialAnimation = false;
					});
				card.transform.DOScale(finalScale, CombatAnimationSpeed.ScaleDuration(peelCardDuration))
					.SetEase(Ease.InOutQuad)
					.SetDelay(delay);
			}
			else
			{
				// Normal card: shift back to normal position
				totalCount++;
				card.transform.DOMove(finalPos, CombatAnimationSpeed.ScaleDuration(deckShiftDuration))
					.SetEase(Ease.OutQuad)
					.OnComplete(() =>
					{
						completedCount++;
						physScript.isPlayingSpecialAnimation = false;
					});
				card.transform.DOScale(finalScale, CombatAnimationSpeed.ScaleDuration(deckShiftDuration))
					.SetEase(Ease.OutQuad);
			}
		}

		// Calculate when the last deck card starts its reset animation
		float lastDeckCardStartDelay = 0f;
		if (physicalCardsInDeck.Count > 0)
		{
			int lastIndex = physicalCardsInDeck.Count - 1;
			var lastCard = physicalCardsInDeck[lastIndex];
			if (lastCard != null)
			{
				var lastPhysScript = lastCard.GetComponent<CardPhysObjScript>();
				if (lastPhysScript != null && _peeledCards.Contains(lastCard))
				{
					lastDeckCardStartDelay = lastIndex * peelStaggerDelay;
				}
			}
		}
		float revealCardDelay = CombatAnimationSpeed.ScaleDuration(lastDeckCardStartDelay + peelStaggerDelay);

		// Restore reveal zone card back to reveal position after last deck card starts + stagger
		if (physicalCardInRevealZone != null)
		{
			Vector3 revealPos = GetRevealZonePosition();
			var revealPhysScript = physicalCardInRevealZone.GetComponent<CardPhysObjScript>();
			if (revealPhysScript != null)
			{
				revealPhysScript.BeginSpecialAnimation(true);
			}

			totalCount++;
			physicalCardInRevealZone.transform.DOMove(revealPos, CombatAnimationSpeed.ScaleDuration(peelCardDuration))
				.SetEase(Ease.InOutQuad)
				.SetDelay(revealCardDelay)
				.OnComplete(() =>
				{
					completedCount++;
					if (revealPhysScript != null)
					{
						revealPhysScript.SetTargetPosition(revealPos);
						revealPhysScript.SetTargetScale(GetRevealZoneScale());
						revealPhysScript.SetTargetRotation(Quaternion.identity);
						revealPhysScript.isPlayingSpecialAnimation = false;
					}
				});
		}

		if (totalCount > 0)
		{
			yield return new WaitUntil(() => completedCount >= totalCount);
		}

		AnimationStateTracker.me?.CompleteAnimation();

		// Clear focus state
		_isDeckFocused = false;
		_currentFocusCard = null;
		_peeledCards.Clear();

		// Update all physical card targets to ensure they are in sync
		UpdateAllPhysicalCardTargets();
	}

	/// <summary>
	/// Get index of physical card in physicalCardsInDeck, or -1
	/// </summary>
	public int GetPhysicalCardDeckIndex(GameObject physicalCard)
	{
		if (physicalCard == null)
			return -1;
		return physicalCardsInDeck.IndexOf(physicalCard);
	}

	#endregion

	#region Cleanup

	/// <summary>
	/// Destroy all physical cards and clear lists
	/// </summary>
	public void ClearAllPhysicalCards()
	{
		// Float Stack: restore any driven big shadow to its card first so it is
		// destroyed together with the card below (it is re-parented away while driven).
		ReleaseDrivenBigShadow(true);

		// Stop all special animations that may be playing
		StopAllSpecialAnimations();
		
		// Destroy physical cards in deck
		foreach (var physicalCard in physicalCardsInDeck)
		{
			if (physicalCard != null)
			{
				Destroy(physicalCard);
			}
		}
		physicalCardsInDeck.Clear();

		// Destroy physical cards in reveal zone
		if (physicalCardInRevealZone != null)
		{
			Destroy(physicalCardInRevealZone);
			physicalCardInRevealZone = null;
		}

		// Clear dictionary cache
		_cardScriptToPhysicalCache.Clear();

		// Clear deck layout offsets
		_deckOffsetProvider?.Clear();
	}

	/// <summary>
	/// Uniformly destroy card (with animation): move to gravePosition and shrink, then destroy physical and logical card
	/// </summary>
	/// <param name="logicalCard">Logical card GameObject</param>
	/// <param name="onComplete">Animation complete callback</param>
	public void DestroyCardWithAnimation(GameObject logicalCard, System.Action onComplete = null)
	{
		if (logicalCard == null)
		{
			onComplete?.Invoke();
			return;
		}

		// Get CardScript
		var cardScript = logicalCard.GetComponent<CardScript>();
		if (cardScript == null)
		{
			// No CardScript, destroy logical card directly
			Destroy(logicalCard);
			onComplete?.Invoke();
			return;
		}

		// Get corresponding physical card
		BuildCardScriptToPhysicalDictionary();
		var physicalCard = GetPhysicalCardFromLogicalCard(cardScript);

		// Fallback: card may have been removed from deck by SyncPhysicalCardsWithCombinedDeck before animation phase
		if (physicalCard == null)
		{
			var allPhysScripts = UnityEngine.Object.FindObjectsByType<CardPhysObjScript>(FindObjectsSortMode.None);
			foreach (var physScript in allPhysScripts)
			{
				if (physScript.cardImRepresenting == cardScript)
				{
					physicalCard = physScript.gameObject;
					break;
				}
			}
		}

		// Debug.Log("[CombatUXManager] DestroyCardWithAnimation logical=" + logicalCard.name + " physicalFound=" + (physicalCard != null ? physicalCard.name : "NULL") + " inDeck=" + physicalCardsInDeck.Contains(physicalCard) + " inReveal=" + (physicalCardInRevealZone == physicalCard));
		
		// Remove logical card from combined deck
		if (combatManager != null && combatManager.combinedDeckZone.Contains(logicalCard))
		{
			combatManager.combinedDeckZone.Remove(logicalCard);
		}

		// If no physical card, destroy logical card directly
		if (physicalCard == null)
		{
			// Debug.LogWarning("[CombatUXManager] DestroyCardWithAnimation: no physical card found for " + logicalCard.name + ", destroying immediately");
			Destroy(logicalCard);
			onComplete?.Invoke();
			return;
		}

		// Remove from deck list and cache (prevent use by other logic during animation)
		physicalCardsInDeck.Remove(physicalCard);
		_cardScriptToPhysicalCache.Remove(cardScript);

		// Clear reveal zone reference if this card is currently revealed
		if (physicalCardInRevealZone == physicalCard)
		{
			physicalCardInRevealZone = null;
			// Float Stack: an exiled/destroyed-while-revealed card's driven big shadow
			// fades out and restores before the card is destroyed.
			var destroyedPhys = physicalCard.GetComponent<CardPhysObjScript>();
			if (destroyedPhys != null && destroyedPhys == _floatStackShadowCard)
				ReleaseDrivenBigShadow(false);
		}

		AnimationStateTracker.me?.RegisterAnimation();

		// Create exit animation
		Sequence destroySequence = DOTween.Sequence();
		float scaledDestroyDuration = CombatAnimationSpeed.ScaleDuration(cardDestroyAnimDuration);

		// Move to grave position (if set)
		if (gravePosition != null)
		{
			destroySequence.Append(
				physicalCard.transform.DOMove(gravePosition.position, scaledDestroyDuration)
					.SetEase(Ease.InQuad)
			);
		}

		// Shrink
		destroySequence.Join(
			physicalCard.transform.DOScale(cardDestroyTargetSize, scaledDestroyDuration)
				.SetEase(Ease.InQuad)
		);

		// Destroy after animation completes
		destroySequence.OnComplete(() =>
		{
			AnimationStateTracker.me?.CompleteAnimation();
			Destroy(physicalCard);
			Destroy(logicalCard);
			onComplete?.Invoke();
		});
	}

	/// <summary>
	/// Stop all special animations on physical cards
	/// </summary>
	public void StopAllSpecialAnimations()
	{
		// Stop all DOTween delayed calls belonging to this object
		DOTween.Kill(this);
		
		// Restore player input
		combatManager?.ResetInputBlock();
		
		foreach (var physicalCard in physicalCardsInDeck)
		{
			if (physicalCard != null)
			{
				var physScript = physicalCard.GetComponent<CardPhysObjScript>();
				physScript?.StopSpecialAnimation();
			}
		}
	}

	#endregion
	

	/// <summary>
	/// Create corresponding physical card for logical card and insert into deck
	/// </summary>
	public void AddPhysicalCardToDeck(GameObject logicalCard)
	{
		CardScript cardScript = logicalCard.GetComponent<CardScript>();

		// Choose prefab based on card type
		GameObject prefabToUse = physicalCardPrefab;
		if (cardScript != null)
		{
			if (cardScript.isMinion)
				prefabToUse = minionPhysicalPrefab;
		}

		// Create physical card
		GameObject newPhysicalCard = Instantiate(prefabToUse);
		CardPhysObjScript physScript = newPhysicalCard.GetComponent<CardPhysObjScript>();
		newPhysicalCard.AddComponent<CombatCardView>();

		physScript.cardImRepresenting = cardScript;
		newPhysicalCard.name = logicalCard.name + "'s physical card";
		physScript.cardNamePrint.text = cardScript != null ? cardScript.GetDisplayName() : logicalCard.name;
		physScript.cardDescPrint.text = cardScript != null ? cardScript.GetCardDescForDisplay() : string.Empty;

		// Face-down rule: mid-combat additions enter covered; their PopUp/SlotIn requests flip them up/down
		physScript.SetFaceUp(false, false);

		// Set initial scale
		physScript.SetScaleImmediate(physicalCardDeckSize);

		// Assign deck layout offset so SlotIn lands with the correct messy-deck pose
		_deckOffsetProvider.AssignOffset(physScript);

		// Insert into physical card list
		physicalCardsInDeck.Insert(0, newPhysicalCard);
		InvalidateCardScriptCache();

		// Set initial position (new card appears at physical card new temp card pos)
		Vector3 startPos = physicalCardNewTempCardPos.position;

		// z is smaller towards the camera (front), larger away from camera (back).
		// New cards must spawn BEHIND all existing cards, so we find the largest Z
		// (furthest from camera) among existing cards and place the new card even further back.
		float backMostZ = float.MinValue;
		foreach (var card in physicalCardsInDeck)
		{
			if (card == newPhysicalCard) continue;
			var phys = card.GetComponent<CardPhysObjScript>();
			if (phys != null)
				backMostZ = Mathf.Max(backMostZ, phys.TargetPosition.z);
		}
		if (backMostZ == float.MinValue)
			backMostZ = physicalCardDeckPos.position.z;

		float zBump = Mathf.Abs(zOffset) > 0.001f ? Mathf.Abs(zOffset) : 0.5f;
		startPos.z = backMostZ + zBump * 2f;

		physScript.SetPositionImmediate(startPos);
		// [RevealZDiag] temporary reproduction instrumentation (see LogRevealZoneZViolation)
		TestManager.Log("[CombatUXManager][RevealZDiag] AddPhysicalCardToDeck newCard=" + newPhysicalCard.name
			+ " spawnZ=" + startPos.z
			+ " deckCount(afterInsert)=" + physicalCardsInDeck.Count
			+ " revealCard=" + (physicalCardInRevealZone != null ? physicalCardInRevealZone.name : "null"));
		// set initial size
		Vector3 startSize = physicalCardNewTempCardSize;
		physScript.SetScaleImmediate(startSize);

		string deckAfterInsert = "";
		for (int i = 0; i < physicalCardsInDeck.Count; i++)
		{
			deckAfterInsert += "[" + i + "]" + physicalCardsInDeck[i].name + " pos=" + physicalCardsInDeck[i].transform.position + " ";
		}
		// Debug.Log("[CombatUXManager] AddPhysicalCardToDeck logical=" + logicalCard.name + " deckCountAfterInsert=" + physicalCardsInDeck.Count + " insertedAtIndex=0 deck=" + deckAfterInsert);

		// VISUAL-FIX(2026-05-17): AddPhysicalCardToDeck pre-moves existing cards causing distance-zero tweens
		//   Cause:    UpdateAllPhysicalCardTargets in logic phase starts tweens for all existing cards.
		//             When bury/stage animation plays, cards are already at final positions (distance=0).
		//   Affects:  AddPhysicalCardToDeck, AddTempCard, UpdateAllPhysicalCardTargets, ApplyAnimationResult
		//   Regress:  Play a card that adds temp cards (e.g. RIFT_INSECT) then Bury; verify existing cards
		//             animate with visible movement instead of snapping instantly.
		//   Related:  RIFT_INSECT, BLACKSMITH
		for (int i = 0; i < physicalCardsInDeck.Count; i++)
		{
			var cardAtIndex = physicalCardsInDeck[i];
			var cardPhys = cardAtIndex.GetComponent<CardPhysObjScript>();
			if (cardPhys == null) continue;

			Vector3 targetPos = GetFinalDeckPositionForCard(cardPhys, i);
			Quaternion targetRot = GetFinalDeckRotationForCard(cardPhys);
			if (cardAtIndex == newPhysicalCard)
			{
				// If inside an active effect chain, do NOT auto-tween the new card.
				// The effect will capture PopUp + SlotIn AnimationRequests instead.
				bool insideEffectChain = EffectChainManager.Me != null && EffectChainManager.Me.currentEffectRecorder != null;
				if (!insideEffectChain)
				{
					// New card: start tween immediately so it enters the deck visually.
					// Place it behind all existing cards so later spawns never overlap earlier ones.
					targetPos.z = backMostZ + zBump;
					cardPhys.SetTargetPosition(targetPos);
					cardPhys.SetTargetScale(GetDeckScaleAtIndex(i));
					cardPhys.SetTargetRotation(targetRot);
					// Debug.Log("[CombatUXManager] AddPhysicalCardToDeck new card tween START card=" + cardAtIndex.name + " index=" + i + " targetPos=" + targetPos);
				}
				else
				{
					// Debug.Log("[CombatUXManager] AddPhysicalCardToDeck new card inside effect chain, skipping auto-tween card=" + cardAtIndex.name);
					// Prevent UpdateAllPhysicalCardTargets from prematurely tweening this card into the deck
					// before its MoveToPopUpPosition + SlotIn recorder animation plays.
					cardPhys.BeginSpecialAnimation(true);
					cardPhys.isPendingSlotIn = true;

				}
			}
			else
			{
				// Existing card: keep its messy-deck rotation in sync
				cardPhys.SetTargetPosition(targetPos);
				cardPhys.SetTargetRotation(targetRot);
			}
		}

		// VISUAL-FIX(2026-08-02): Reveal-zone card z not updated when cards are generated into the deck
		//   Cause:    AddPhysicalCardToDeck shifts every deck card one cascade step toward the
		//             camera, but the reveal-zone card lives outside physicalCardsInDeck and was
		//             only re-clamped at the end of PlayRecorderAnimationsAndWait — the deck front
		//             card could slide in front of the reveal card for the whole animation phase.
		//   Affects:  AddPhysicalCardToDeck, CardFactory.SpawnCardToDeck (AddTempCard),
		//             TryReClampRevealZoneTargetZ, UpdateAllPhysicalCardTargets
		//   Regress:  Play a card that adds temp cards (e.g. RIFT_INSECT) with a card in the
		//             reveal zone and a near-capacity deck; verify the reveal-zone card stays in
		//             front of the deck front card during the PopUp/SlotIn animation, not only
		//             after it.
		TryReClampRevealZoneTargetZ();
		// [RevealZDiag] temporary reproduction instrumentation (see LogRevealZoneZViolation)
		LogRevealZoneZViolation("AddPhysicalCardToDeck");
		ScheduleSettledStateDump();
	}

	#region Initialization

	/// <summary>
	/// Instantiate all physical cards (including Start Card)
	/// </summary>
	public void InstantiateAllPhysicalCards()
	{
		if (physicalCardsInDeck.Count > 0) return;

		foreach (var card in combatManager.combinedDeckZone)
		{
			CardScript cardScript = card.GetComponent<CardScript>();
			
			// Choose prefab based on card type
			GameObject prefabToUse = physicalCardPrefab;
			if (cardScript != null)
			{
				if (cardScript.isStartCard)
					prefabToUse = startCardPhysicalPrefab;
				else if (cardScript.isMinion)
					prefabToUse = minionPhysicalPrefab;
			}
			
			GameObject newPhysicalCard = Instantiate(prefabToUse);
			CardPhysObjScript physScript = newPhysicalCard.GetComponent<CardPhysObjScript>();
			newPhysicalCard.AddComponent<CombatCardView>();

			physScript.cardImRepresenting = cardScript;
			newPhysicalCard.name = card.name + "'s physical card";
			
			// Normal cards: set name and description
			if (cardScript != null && !cardScript.isStartCard)
			{
				physScript.cardNamePrint.text = cardScript != null ? cardScript.GetDisplayName() : card.name;
				physScript.cardDescPrint.text = cardScript.GetCardDescForDisplay();
			}

			// Set initial position and scale immediately
			physScript.SetScaleImmediate(physicalCardDeckSize);

			// Face-down rule: combat deck cards enter covered; the Start Card keeps its face (no hidden info)
			if (cardScript == null || !cardScript.isStartCard)
			{
				physScript.SetFaceUp(false, false);
			}

			physicalCardsInDeck.Add(newPhysicalCard);
		}
		InvalidateCardScriptCache();

		// Set initial position and rotation, including per-card layout offset
		for (int i = 0; i < physicalCardsInDeck.Count; i++)
		{
			var physScript = physicalCardsInDeck[i].GetComponent<CardPhysObjScript>();
			if (physScript == null) continue;
			_deckOffsetProvider.AssignOffset(physScript);
			Vector3 pos = GetFinalDeckPositionForCard(physScript, i);
			Quaternion rot = GetFinalDeckRotationForCard(physScript);
			physScript.SetPositionImmediate(pos);
			physScript.SetRotationImmediate(rot);
			// Cascade: per-depth scale immediately so the deck never opens with a uniform-scale frame
			physScript.SetScaleImmediate(GetDeckScaleAtIndex(i));
		}

		// Rebuild dictionary mapping
		BuildCardScriptToPhysicalDictionary();
	}

	#endregion

	#region Status Effect Projectile System

	[Header("STATUS EFFECT PROJECTILE")]
	[Tooltip("Status effect projectile prefab (can be Sprite, particle system, or simple GameObject)")]
	public GameObject statusEffectProjectilePrefab;
	[Tooltip("Projectile flight duration")]
	public float projectileDuration = 0.4f;
	[Tooltip("Arc height")]
	public float projectileArcHeight = 2f;
	[Tooltip("Projectile start position offset")]
	public Vector3 projectileStartOffset = new Vector3(0, 0.5f, 0);
	[Tooltip("Projectile end position offset")]
	public Vector3 projectileEndOffset = new Vector3(0, 0.5f, 0);
	[Tooltip("Stagger delay between multiple projectiles (seconds)")]
	public float projectileStaggerDelay = 0.05f;
	[Tooltip("Default random XY offset range applied to each projectile start position")]
	public Vector2 projectileStartRandomOffsetRange = new Vector2(0.2f, 0.2f);
	[Tooltip("Default random delay range for staggering projectile launches (x=min, y=max)")]
	public Vector2 projectileStartTimeStaggerRange = new Vector2(0f, 0.1f);
	[Tooltip("Maximum total projectiles allowed per request (safety cap for high stacks)")]
	public int maxProjectilesPerRequest = 30;

	/// <summary>
	/// Play parabolic projectile effect of status effect flying from giver to receiver
	/// onComplete callback is executed after the effect reaches the target
	/// </summary>
	/// <param name="giverCard">Giver logical card</param>
	/// <param name="receiverCard">Receiver logical card</param>
	/// <param name="onComplete">Effect complete callback (executed after effect reaches target)</param>
	public void PlayStatusEffectProjectile(GameObject giverCard, GameObject receiverCard, Action onComplete = null)
	{
		TestManager.Log("[CombatUXManager] PlayStatusEffectProjectile for receiver=" + (receiverCard?.name ?? "null") + " — NO PopUp here, only parabolic projectile.");
		if (statusEffectProjectilePrefab == null || giverCard == null || receiverCard == null)
		{
			TestManager.Log("[CombatUXManager] PlayStatusEffectProjectile early return: prefab=" + (statusEffectProjectilePrefab != null) + " giver=" + (giverCard != null) + " receiver=" + (receiverCard != null));
			onComplete?.Invoke();
			return;
		}

		// Get physical card positions
		BuildCardScriptToPhysicalDictionary();

		Vector3 startPos = GetCardWorldPosition(giverCard) + projectileStartOffset;
		Vector3 endPos = GetCardWorldPosition(receiverCard) + projectileEndOffset;

		SpawnProjectile(startPos, endPos, onComplete);
	}

	/// <summary>
	/// Play multiple status effect projectile animations, supports staggered playback
	/// Execute corresponding callback after effect reaches each target, final callback after all complete
	/// </summary>
	/// <param name="giverCard">Giver logical card (or receiver when reverseDirection is true)</param>
	/// <param name="targetCards">Target card list (CardScript)</param>
	/// <param name="onEachComplete">Callback when each effect completes (parameter is target CardScript)</param>
	/// <param name="onAllComplete">Callback after all effects complete</param>
	/// <param name="customStaggerDelay">Custom stagger delay (null uses default value)</param>
	/// <param name="reverseDirection">If true, projectiles fly from each target back to the giver card (absorb).</param>
	/// <param name="customEndPosition">Optional override for the projectile end position. When reverseDirection is true,
	/// projectiles fly from each target to this position instead of to the giver card.</param>
	/// <param name="projectileCountsPerTarget">Optional per-target projectile counts. When null, projectileCount is used for every target.</param>
	public void PlayMultiStatusEffectProjectile(
		GameObject giverCard,
		List<CardScript> targetCards,
		System.Action<CardScript> onEachComplete,
		System.Action onAllComplete = null,
		float? customStaggerDelay = null,
		int projectileCount = 1,
		Vector2? projectileStartRandomOffsetRange = null,
		Vector2? projectileStartTimeStaggerRange = null,
		bool reverseDirection = false,
		Vector3? customEndPosition = null,
		List<int> projectileCountsPerTarget = null)
	{
		TestManager.Log("[CombatUXManager] PlayMultiStatusEffectProjectile START — REAL-TIME path, " + (targetCards?.Count ?? 0) + " targets. reverseDirection=" + reverseDirection + ". NO PopUp/SlotIn here!");
		if (targetCards == null || targetCards.Count == 0)
		{
			TestManager.Log("[CombatUXManager] PlayMultiStatusEffectProjectile early return: no targetCards");
			onAllComplete?.Invoke();
			return;
		}

		// Resolve per-target projectile counts. Fall back to projectileCount uniformly when not provided.
		var effectiveCounts = new List<int>();
		for (int i = 0; i < targetCards.Count; i++)
		{
			int count = (projectileCountsPerTarget != null && i < projectileCountsPerTarget.Count)
				? projectileCountsPerTarget[i]
				: projectileCount;
			effectiveCounts.Add(Mathf.Max(0, count));
		}

		int totalProjectiles = 0;
		foreach (var c in effectiveCounts) totalProjectiles += c;
		if (totalProjectiles <= 0)
		{
			TestManager.Log("[CombatUXManager] PlayMultiStatusEffectProjectile early return: totalProjectiles <= 0");
			onAllComplete?.Invoke();
			return;
		}

		// If prefab is not configured, execute effect directly (no animation)
		if (statusEffectProjectilePrefab == null || giverCard == null)
		{
			TestManager.Log("[CombatUXManager] PlayMultiStatusEffectProjectile early return: prefab=" + (statusEffectProjectilePrefab != null) + " giver=" + (giverCard != null));
			for (int t = 0; t < targetCards.Count; t++)
			{
				var target = targetCards[t];
				if (target == null) continue;
				for (int i = 0; i < effectiveCounts[t]; i++)
				{
					onEachComplete?.Invoke(target);
				}
			}
			onAllComplete?.Invoke();
			return;
		}

		Vector2 effectiveOffsetRange = projectileStartRandomOffsetRange ?? this.projectileStartRandomOffsetRange;
		Vector2 effectiveStaggerRange = projectileStartTimeStaggerRange ?? this.projectileStartTimeStaggerRange;
		// Fallback to legacy fixed stagger if no random range was provided explicitly.
		if (projectileStartTimeStaggerRange == null && customStaggerDelay.HasValue)
		{
			effectiveStaggerRange = new Vector2(0f, customStaggerDelay.Value);
		}
		float minStagger = CombatAnimationSpeed.ScaleDuration(Mathf.Min(effectiveStaggerRange.x, effectiveStaggerRange.y));
		float maxStagger = CombatAnimationSpeed.ScaleDuration(Mathf.Max(effectiveStaggerRange.x, effectiveStaggerRange.y));

		// Safety cap: high stack counts can spawn an excessive number of projectiles.
		if (totalProjectiles > maxProjectilesPerRequest)
		{
			float scale = (float)maxProjectilesPerRequest / totalProjectiles;
			for (int i = 0; i < effectiveCounts.Count; i++)
			{
				if (effectiveCounts[i] > 0)
				{
					effectiveCounts[i] = Mathf.Max(1, Mathf.RoundToInt(effectiveCounts[i] * scale));
				}
			}
			totalProjectiles = 0;
			foreach (var c in effectiveCounts) totalProjectiles += c;
		}

		// VISUAL-FIX(2026-06-14): Disable projectile start randomness for single-layer status effects
		//   Cause:    When an effect only gives/absorbs/consumes 1 status effect layer, the single
		//             projectile should fly straight from the source card; random offset makes it
		//             look off-center or miss the target.
		//   Affects:  CombatUXManager, all status-effect giver/consumers, RecorderAnimationPlayer
		//   Regress:  Reveal a card that gives/consumes exactly 1 status effect layer
		//             Check: projectile starts at the center of the source card and lands cleanly.
		if (totalProjectiles == 1)
		{
			effectiveOffsetRange = Vector2.zero;
		}

		TestManager.Log("[CombatUXManager] PlayMultiStatusEffectProjectile spawning " + totalProjectiles + " projectiles for giver=" + giverCard.name);
		BlockInput(this);
		AnimationStateTracker.me?.RegisterAnimation();

		int completedCount = 0;

		for (int t = 0; t < targetCards.Count; t++)
		{
			var targetCardScript = targetCards[t];
			if (targetCardScript == null) continue;

			int countForTarget = effectiveCounts[t];
			for (int p = 0; p < countForTarget; p++)
			{
				var capturedTarget = targetCardScript;
				float delay = UnityEngine.Random.Range(minStagger, maxStagger);

				DOVirtual.DelayedCall(delay, () =>
				{
					// Defensive: giver or target may have been destroyed (e.g. exiled) during the delay.
					if (giverCard == null || capturedTarget == null || capturedTarget.gameObject == null)
					{
						completedCount++;
						TryCompleteAll();
						return;
					}

					BuildCardScriptToPhysicalDictionary();
					Vector3 startPos;
					Vector3 endPos;
					if (reverseDirection)
					{
						startPos = GetCardWorldPosition(capturedTarget.gameObject) + projectileStartOffset + GetRandomProjectileStartOffset(effectiveOffsetRange);
						endPos = customEndPosition.HasValue
							? customEndPosition.Value + projectileEndOffset
							: GetCardWorldPosition(giverCard) + projectileEndOffset;
					}
					else
					{
						startPos = GetCardWorldPosition(giverCard) + projectileStartOffset + GetRandomProjectileStartOffset(effectiveOffsetRange);
						endPos = GetCardWorldPosition(capturedTarget.gameObject) + projectileEndOffset;
					}

					SpawnProjectile(startPos, endPos, () =>
					{
						// Single effect complete, execute effect for this target
						onEachComplete?.Invoke(capturedTarget);

						completedCount++;
						TryCompleteAll();
					});
				});
			}
		}

		void TryCompleteAll()
		{
			if (completedCount >= totalProjectiles)
			{
				UnblockInput(this);
				AnimationStateTracker.me?.CompleteAnimation();
				onAllComplete?.Invoke();
			}
		}
	}

	/// <summary>
	/// Play status effect projectile(s) from giver card to a custom world position.
	/// Used when the projectile target is not a card (e.g. fly to newCardPos).
	/// </summary>
	public void PlayStatusEffectProjectileToPosition(
		GameObject giverCard,
		Vector3 endPosition,
		Action onComplete = null,
		int projectileCount = 1,
		Vector2? projectileStartRandomOffsetRange = null,
		Vector2? projectileStartTimeStaggerRange = null)
	{
		TestManager.Log("[CombatUXManager] PlayStatusEffectProjectileToPosition to " + endPosition + " count=" + projectileCount + " — NO PopUp here, only parabolic projectile.");
		if (projectileCount <= 0)
		{
			TestManager.Log("[CombatUXManager] PlayStatusEffectProjectileToPosition early return: projectileCount <= 0");
			onComplete?.Invoke();
			return;
		}
		if (statusEffectProjectilePrefab == null || giverCard == null)
		{
			TestManager.Log("[CombatUXManager] PlayStatusEffectProjectileToPosition early return: prefab=" + (statusEffectProjectilePrefab != null) + " giver=" + (giverCard != null));
			onComplete?.Invoke();
			return;
		}

		Vector2 effectiveOffsetRange = projectileStartRandomOffsetRange ?? this.projectileStartRandomOffsetRange;
		Vector2 effectiveStaggerRange = projectileStartTimeStaggerRange ?? this.projectileStartTimeStaggerRange;
		float minStagger = CombatAnimationSpeed.ScaleDuration(Mathf.Min(effectiveStaggerRange.x, effectiveStaggerRange.y));
		float maxStagger = CombatAnimationSpeed.ScaleDuration(Mathf.Max(effectiveStaggerRange.x, effectiveStaggerRange.y));

		int cappedProjectileCount = Mathf.Min(projectileCount, maxProjectilesPerRequest);
		if (cappedProjectileCount <= 0) cappedProjectileCount = 1;

		// Single-layer status effect: do not randomize projectile start position.
		if (cappedProjectileCount == 1)
		{
			effectiveOffsetRange = Vector2.zero;
		}

		// Single projectile: keep the old simple path (one AnimationStateTracker registration).
		if (cappedProjectileCount == 1)
		{
			TestManager.Log("[CombatUXManager] PlayStatusEffectProjectileToPosition spawning 1 projectile");
			BuildCardScriptToPhysicalDictionary();
			Vector3 startPos = GetCardWorldPosition(giverCard) + projectileStartOffset + GetRandomProjectileStartOffset(effectiveOffsetRange);
			Vector3 endPos = endPosition + projectileEndOffset;
			SpawnProjectile(startPos, endPos, onComplete);
			return;
		}

		// Multiple projectiles: block input and wait for all to finish.
		TestManager.Log("[CombatUXManager] PlayStatusEffectProjectileToPosition spawning " + cappedProjectileCount + " projectiles");
		BlockInput(this);
		AnimationStateTracker.me?.RegisterAnimation();

		int completedCount = 0;
		int totalCount = cappedProjectileCount;

		for (int i = 0; i < cappedProjectileCount; i++)
		{
			float delay = UnityEngine.Random.Range(minStagger, maxStagger);
			DOVirtual.DelayedCall(delay, () =>
			{
				// Defensive: giver may have been destroyed during the delay.
				if (giverCard == null)
				{
					completedCount++;
					TryCompleteAll();
					return;
				}

				BuildCardScriptToPhysicalDictionary();
				Vector3 startPos = GetCardWorldPosition(giverCard) + projectileStartOffset + GetRandomProjectileStartOffset(effectiveOffsetRange);
				Vector3 endPos = endPosition + projectileEndOffset;

				SpawnProjectile(startPos, endPos, () =>
				{
					completedCount++;
					TryCompleteAll();
				});
			});
		}

		void TryCompleteAll()
		{
			if (completedCount >= totalCount)
			{
				UnblockInput(this);
				AnimationStateTracker.me?.CompleteAnimation();
				onComplete?.Invoke();
			}
		}
	}

	/// <summary>
	/// Spawn a single parabolic projectile from startPos to endPos and invoke onComplete when done.
	/// Handles one AnimationStateTracker registration/complete pair.
	/// </summary>
	private void SpawnProjectile(Vector3 startPos, Vector3 endPos, Action onComplete)
	{
		TestManager.Log("[CombatUXManager] SpawnProjectile START startPos=" + startPos + " endPos=" + endPos + " distance=" + Vector3.Distance(startPos, endPos));
		GameObject projectile = Instantiate(statusEffectProjectilePrefab, startPos, Quaternion.identity);

		// Calculate parabolic midpoint
		Vector3 midPoint = Vector3.Lerp(startPos, endPos, 0.5f) + Vector3.up * projectileArcHeight;

		AnimationStateTracker.me?.RegisterAnimation();

		// Create parabolic animation
		Sequence projectileSequence = DOTween.Sequence();
		float scaledProjectileDuration = CombatAnimationSpeed.ScaleDuration(projectileDuration);

		// Phase 1: From start to midpoint (ascending)
		projectileSequence.Append(
			projectile.transform.DOMove(midPoint, scaledProjectileDuration * 0.5f)
				.SetEase(Ease.OutQuad)
		);

		// Phase 2: From midpoint to end (descending)
		projectileSequence.Append(
			projectile.transform.DOMove(endPos, scaledProjectileDuration * 0.5f)
				.SetEase(Ease.InQuad)
		);

		// Sync rotation: keep effect facing target
		projectile.transform.LookAt(endPos);

		// Safety kill: if the projectile GameObject is destroyed externally before the tween finishes,
		// DOTween would throw a missing-Transform warning. Kill the sequence gracefully instead.
		projectileSequence.OnUpdate(() =>
		{
			if (projectile == null)
			{
				projectileSequence.Kill(true);
			}
		});

		// Animation complete: destroy effect and execute callback
		projectileSequence.OnComplete(() =>
		{
			TestManager.Log("[CombatUXManager] SpawnProjectile COMPLETE startPos=" + startPos + " endPos=" + endPos);
			AnimationStateTracker.me?.CompleteAnimation();
			Destroy(projectile);
			onComplete?.Invoke();
		});

		projectileSequence.Play();
	}

	/// <summary>
	/// Returns a random XY offset in the given range. Z is always 0.
	/// </summary>
	private Vector3 GetRandomProjectileStartOffset(Vector2 range)
	{
		if (range == Vector2.zero) return Vector3.zero;
		return new Vector3(UnityEngine.Random.Range(-range.x, range.x), UnityEngine.Random.Range(-range.y, range.y), 0f);
	}

	/// <summary>
	/// Get actual world position of card (prefer physical card)
	/// </summary>
	private Vector3 GetCardWorldPosition(GameObject card)
	{
		var cardScript = card.GetComponent<CardScript>();
		if (cardScript != null)
		{
			var physicalCard = GetPhysicalCardFromLogicalCard(cardScript);
			if (physicalCard != null)
			{
				return physicalCard.transform.position;
			}
		}
		return card.transform.position;
	}

	#endregion

	#region ICombatVisuals Implementation

	/// <summary>
	/// ICombatVisuals: Get physical card from logical card GameObject.
	/// </summary>
	public GameObject GetPhysicalCard(GameObject logicalCard)
	{
		if (logicalCard == null) return null;
		var cardScript = logicalCard.GetComponent<CardScript>();
		if (cardScript == null) return null;
		BuildCardScriptToPhysicalDictionary();
		return GetPhysicalCardFromLogicalCard(cardScript);
	}

	/// <summary>
	/// ICombatVisuals: Refresh the attack-attribute print on the physical card face.
	/// </summary>
	public void RefreshCardAttackDisplay(CardScript targetCard)
	{
		if (targetCard == null) return;
		BuildCardScriptToPhysicalDictionary();
		var physicalCard = GetPhysicalCardFromLogicalCard(targetCard);
		if (physicalCard == null) return;
		var physScript = physicalCard.GetComponent<CardPhysObjScript>();
		if (physScript != null) physScript.RefreshAttackDisplay();
	}

	/// <summary>
	/// ICombatVisuals: Move logical card to reveal zone.
	/// </summary>
	public void MoveCardToRevealZone(GameObject logicalCard, Action onComplete = null)
	{
		if (logicalCard == null)
		{
			onComplete?.Invoke();
			return;
		}
		var cardScript = logicalCard.GetComponent<CardScript>();
		if (cardScript == null)
		{
			onComplete?.Invoke();
			return;
		}
		BuildCardScriptToPhysicalDictionary();
		var physicalCard = GetPhysicalCardFromLogicalCard(cardScript);
		if (physicalCard != null)
		{
			MovePhysicalCardToRevealZone(physicalCard, onComplete);
		}
		else
		{
			onComplete?.Invoke();
		}
	}

	/// <summary>
	/// ICombatVisuals: Request attack animation (delegates to AttackAnimationManager).
	/// </summary>
	public void PlayAttackAnimation(GameObject attackerCard, bool isAttackingEnemy, Action onHit = null, Action onComplete = null)
	{
		if (AttackAnimationManager.me != null)
		{
			AttackAnimationManager.me.RequestAttackAnimation(attackerCard, isAttackingEnemy, onHit, onComplete);
		}
		else
		{
			// No animation manager available, execute callbacks immediately
			onHit?.Invoke();
			onComplete?.Invoke();
		}
	}

	/// <summary>
	/// ICombatVisuals: Stop all playing and pending animations immediately.
	/// </summary>
	public void StopAllAnimations()
	{
		AttackAnimationManager.me?.StopAllAttackAnimations();
	}

	/// <summary>
	/// ICombatVisuals: Check if an attack animation is currently playing.
	/// </summary>
	public bool IsPlayingAttackAnimation()
	{
		return AttackAnimationManager.me != null && AttackAnimationManager.me.isPlayingAttackAnimation;
	}

	/// <summary>
	/// ICombatVisuals: Check if there are pending animations in the queue.
	/// </summary>
	public bool HasPendingAnimations()
	{
		return AttackAnimationManager.me != null && AttackAnimationManager.me.HasPendingAnimations();
	}

	/// <summary>
	/// ICombatVisuals: Apply status effect tint to the target card.
	/// </summary>
	public void ApplyStatusTint(CardScript targetCard, EnumStorage.StatusEffect effect)
	{
		if (effect != EnumStorage.StatusEffect.Infected && effect != EnumStorage.StatusEffect.Power) return;
		BuildCardScriptToPhysicalDictionary();
		var physicalCard = GetPhysicalCardFromLogicalCard(targetCard);
		if (physicalCard != null)
		{
			var cardPhysObj = physicalCard.GetComponent<CardPhysObjScript>();
			if (cardPhysObj != null) cardPhysObj.TriggerTintForStatusEffect(effect);
		}
	}

	/// <summary>
	/// ICombatVisuals: Play particle effect for a status effect applied to a card.
	/// </summary>
	public void PlayStatusEffectParticle(CardScript targetCard, ParticleSystem particlePrefab, float particleYOffset, int amount)
	{
		if (particlePrefab == null || targetCard == null) return;
		BuildCardScriptToPhysicalDictionary();
		var physicalCard = GetPhysicalCardFromLogicalCard(targetCard);
		Vector3 basePosition = physicalCard != null ? physicalCard.transform.position : targetCard.transform.position;
		for (int i = 0; i < amount; i++)
		{
			Vector3 spawnPosition = basePosition + Vector3.up * particleYOffset;
			ParticleSystem particleInstance = Instantiate(particlePrefab, spawnPosition, Quaternion.identity, targetCard.transform);
			particleInstance.Play();
		}
	}

	/// <summary>
	/// ICombatVisuals: Add physical card for a logical card inserted mid-combat.
	/// </summary>
	public void AddCardToDeckVisual(GameObject logicalCard)
	{
		AddPhysicalCardToDeck(logicalCard);
	}

	/// <summary>
	/// ICombatVisuals: Play Start Card shuffle animation.
	/// </summary>
	public void PlayShuffleAnimation(GameObject startCard, List<GameObject> shuffledCards, Action onComplete)
	{
		PlayStartCardShuffleAnimation(startCard, shuffledCards, onComplete);
	}

	/// <summary>
	/// ICombatVisuals: Pop Up a card from its current position so the player can see it clearly.
	/// Sets isPlayingSpecialAnimation=true and isPoppedUp=true. Card remains at peak until SlotIn is called.
	/// </summary>
	public void PopUpCard(GameObject logicalCard, Action onComplete = null)
	{
		if (logicalCard == null) { onComplete?.Invoke(); return; }

		var cardScript = logicalCard.GetComponent<CardScript>();
		if (cardScript == null) { onComplete?.Invoke(); return; }

		BuildCardScriptToPhysicalDictionary();
		var physicalCard = GetPhysicalCardFromLogicalCard(cardScript);
		if (physicalCard == null) { onComplete?.Invoke(); return; }

		var physScript = physicalCard.GetComponent<CardPhysObjScript>();
		if (physScript == null) { onComplete?.Invoke(); return; }

		// VISUAL-FIX(2026-09-11): fast-forward an in-flight callback-less position tween BEFORE
		//   KillTweens/capture below.
		//   Cause:    PopUpCard captured the transform as pop-up base AND restore point while the
		//             card was mid re-clamp flight (reveal-zone card during its own effect's
		//             source-card pop-up): KillTweens froze it at the captured z — behind the
		//             deck front card for the whole pop-up + slot-in (transient cover; the
		//             permanent-freeze variant is fixed by ReconvergeToTargetPosition).
		//   Affects:  PopUpCard capture path; CardPhysObjScript.CompleteInFlightPositionTween.
		//   Regress:  RIFT_PRIEST-style batch generation with the revealed card as source: the
		//             pop-up must rise from (and slot back to) the reveal pose, never covering
		//             behind the deck front card. Hover pop-up on a tweening deck card pops from
		//             its slot. Reveal-entry input unblock timing unchanged (callback tweens
		//             untouched).
		physScript.CompleteInFlightPositionTween();

		// Interrupt a still-running SlotInCard seq on this card (VISUAL-FIX 2026-07-31).
		bool interrupted = InterruptActivePopUpSlotIn(physScript, "PopUpCard");
		physScript.popUpFollowsDeckSlot = false; // follow re-arms when this pop's flight lands
		// Kill existing tweens to prevent conflicts
		physScript.KillTweens();
		// Face-down rule: popping a card up shows its face
		physScript.SetFaceUp(true, true);

		// Save original transform so SlotIn can restore it for reveal-zone cards.
		// Skipped after a mid-flight interrupt: the first pop-up's restore point is still the
		// correct one — overwriting it with a mid-air position would corrupt the fallback restore.
		if (!interrupted)
		{
			physScript.popUpOriginalPosition = physicalCard.transform.position;
			physScript.popUpOriginalScale = physicalCard.transform.localScale;
		}

		// VISUAL-FIX(2026-07-31): Re-pop-up made the card climb forever
		//   Cause:    The peak was computed as current position + popUpYOffset. Once hover
		//             re-entry became possible mid pop-up/slot-in (parallel pop-up fix above),
		//             each re-pop-up stacked another YOffset on a card that was already airborne.
		//   Affects:  CombatUXManager.PopUpCard (deck cards)
		//   Regress:  Wiggle the cursor on/off a face-up deck card repeatedly: the card must
		//             always rise to the same peak above its deck slot, never higher.
		// Compute peak from the card's LOGICAL deck slot so a re-pop-up can never stack
		// popUpYOffset on itself; non-deck cards (reveal zone) keep legacy current-pos math.
		// 2026-09-18: the deck-slot branch delegates to TryGetPopUpPeakForCard so the initial
		// flight and the hold-time live-follow (CardPhysObjScript.UpdatePopUpFollow) share one
		// peak formula.
		Vector3 peakPos;
		if (TryGetPopUpPeakForCard(physScript, out peakPos))
		{
			// Deck card: peak anchored on its live deck slot; while held, UpdatePopUpFollow
			// keeps re-anchoring the peak as buries reorder physicalCardsInDeck.
		}
		else
		{
			// VISUAL-FIX(2026-09-12): a reveal-zone card has no deck slot, so its pop-up base was the
			//   live transform — a mid-shift pose. If the deck grows while the card is held at the peak
			//   (batch generation) the peak stays behind the deck front card and the deck covers the
			//   card for the whole pop-up. Anchor the base z on the live clamped reveal z instead, which
			//   GetRevealZonePosition recomputes from the current deck count on every call.
			Vector3 popupBasePos = physicalCard.transform.position;
			if (physicalCard == physicalCardInRevealZone)
			{
				popupBasePos.z = GetRevealZonePosition().z;
			}
			peakPos = popupBasePos + Vector3.up * popUpYOffset;
			peakPos.x += popUpXOffset;
			peakPos.z += popUpZBoost;
		}

		Vector3 peakScale = GetPopUpPeakScale(physScript);

		physScript.BeginSpecialAnimation(true);
		physScript.isPoppedUp = true;
		physScript.SetTargetPosition(peakPos);
		physScript.SetTargetScale(peakScale);
		AnimationStateTracker.me?.RegisterAnimation();
		BlockPopUpSlotInInput();

		float scaledPopUpDuration = CombatAnimationSpeed.ScaleDuration(popUpDuration);
		float scaledPopUpHoldDuration = CombatAnimationSpeed.ScaleDuration(popUpHoldDuration);
		Sequence seq = DOTween.Sequence();
		seq.Append(physicalCard.transform.DOMove(peakPos, scaledPopUpDuration).SetEase(popUpEase, popUpOvershoot));
		seq.Join(physicalCard.transform.DOScale(peakScale, scaledPopUpDuration).SetEase(popUpEase, popUpOvershoot));
		seq.AppendInterval(scaledPopUpHoldDuration);
		seq.OnComplete(() =>
		{
			if (physScript.activePopUpSlotInSeq == seq)
			{
				physScript.activePopUpSlotInSeq = null;
				physScript.activePopUpSlotInOnComplete = null;
			}
			physScript.popUpFollowsDeckSlot = true; // hold phase: peak live-follows the card's deck slot
			AnimationStateTracker.me?.CompleteAnimation();
			UnblockPopUpSlotInInput();
			onComplete?.Invoke();
		});
		seq.Play();
		physScript.activePopUpSlotInSeq = seq;
		physScript.activePopUpSlotInOnComplete = onComplete;
	}

	/// <summary>
	/// Computes the pop-up peak for a DECK card from its live deck-slot index:
	/// <see cref="GetFinalDeckPositionForCard"/> (layout + jitter + hover spread) plus the
	/// shared pop-up offsets. Returns false when the card is not in
	/// <see cref="physicalCardsInDeck"/> — callers fall back to the legacy live-transform base.
	/// Shared by the initial PopUpCard flight and the hold-time live-follow
	/// (CardPhysObjScript.UpdatePopUpFollow) so both use one peak formula.
	/// </summary>
	public bool TryGetPopUpPeakForCard(CardPhysObjScript physScript, out Vector3 peakPos)
	{
		peakPos = Vector3.zero;
		if (physScript == null || physicalCardsInDeck == null) return false;
		int popupDeckIndex = physicalCardsInDeck.IndexOf(physScript.gameObject);
		if (popupDeckIndex < 0) return false;
		peakPos = GetFinalDeckPositionForCard(physScript, popupDeckIndex)
			+ Vector3.up * popUpYOffset;
		peakPos.x += popUpXOffset;
		peakPos.z += popUpZBoost;
		return true;
	}

	/// <summary>
	/// ICombatVisuals: Slot In a card from its pop-up position back to its correct deck position.
	/// Clears isPlayingSpecialAnimation/isPoppedUp and syncs target position/scale.
	/// </summary>
	public void SlotInCard(GameObject logicalCard, Action onComplete = null)
	{
		if (logicalCard == null) { onComplete?.Invoke(); return; }

		var cardScript = logicalCard.GetComponent<CardScript>();
		if (cardScript == null) { onComplete?.Invoke(); return; }

		BuildCardScriptToPhysicalDictionary();
		var physicalCard = GetPhysicalCardFromLogicalCard(cardScript);
		if (physicalCard == null) { onComplete?.Invoke(); return; }

		var physScript = physicalCard.GetComponent<CardPhysObjScript>();
		if (physScript == null) { onComplete?.Invoke(); return; }

		// Interrupt a still-running PopUpCard seq on this card (VISUAL-FIX 2026-07-31).
		InterruptActivePopUpSlotIn(physScript, "SlotInCard");
		physScript.popUpFollowsDeckSlot = false; // slot-in owns the motion from here on
		// Guard against deck position updates interfering with the slot-in tween
		physScript.BeginSpecialAnimation(true);
		// Face-down rule: returning to the static deck covers the card (skipped for ever-revealed cards)
		physScript.SetFaceUp(false, true);

		// Find current deck index
		int deckIndex = physicalCardsInDeck.IndexOf(physicalCard);
		if (deckIndex < 0)
		{
			// Card not in deck (e.g. reveal zone) — tween back to pop-up original position
			Vector3 originalPos = physScript.popUpOriginalPosition;
			Vector3 originalScale = physScript.popUpOriginalScale;

			// Fallback: if never saved (legacy path), just release flag
			if (originalPos == Vector3.zero && originalScale == Vector3.zero)
			{
				physScript.isPlayingSpecialAnimation = false;
				physScript.isPendingSlotIn = false;
				physScript.isPoppedUp = false;
				onComplete?.Invoke();
				return;
			}

			AnimationStateTracker.me?.RegisterAnimation();
			BlockPopUpSlotInInput();

			float scaledFallbackSlotInDuration = CombatAnimationSpeed.ScaleDuration(slotInDuration);
			Sequence fallbackSeq = DOTween.Sequence();
			fallbackSeq.Append(ApplySlotInEase(physicalCard.transform.DOMove(originalPos, scaledFallbackSlotInDuration)));
			fallbackSeq.Join(ApplySlotInEase(physicalCard.transform.DOScale(originalScale, scaledFallbackSlotInDuration)));
			fallbackSeq.OnComplete(() =>
			{
				if (physScript.activePopUpSlotInSeq == fallbackSeq)
				{
					physScript.activePopUpSlotInSeq = null;
					physScript.activePopUpSlotInOnComplete = null;
				}
				physScript.isPlayingSpecialAnimation = false;
				physScript.isPendingSlotIn = false;
				physScript.isPoppedUp = false;
				physScript.SetTargetPosition(originalPos);
				physScript.SetTargetScale(originalScale);
				AnimationStateTracker.me?.CompleteAnimation();
				UnblockPopUpSlotInInput();
				onComplete?.Invoke();
			});
			fallbackSeq.Play();
			physScript.activePopUpSlotInSeq = fallbackSeq;
			physScript.activePopUpSlotInOnComplete = onComplete;
			return;
		}

		// VISUAL-FIX(2026-05-24): Pending card slot-in uses wrong position (activeCount instead of fullCount)
		//   Cause:    Same root cause as CalculatePositionForPendingCard: activeCount excludes pending cards.
		//   Affects:  SlotInCard, MoveToPopUpPosition
		//   Regress:  Same as CalculatePositionForPendingCard
		//   Related:  RIFT_INSECT, BLACKSMITH
		// Consolidated 2026-07-17: GetFinalDeckPositionForCard keeps the same FULL-count semantics
		// and adds cascade scale-aware jitter; slot-in lands at the cascade depth scale.
		Vector3 targetPos = GetFinalDeckPositionForCard(physScript, deckIndex);
		Quaternion targetRot = GetFinalDeckRotationForCard(physScript);
		Vector3 targetScale = GetDeckScaleAtIndex(deckIndex);
		TestManager.Log("[CombatUXManager] SlotInCard logical=" + logicalCard.name + " deckIndex=" + deckIndex + " targetPos=" + targetPos + " isPending=" + physScript.isPendingSlotIn);

		AnimationStateTracker.me?.RegisterAnimation();
		BlockPopUpSlotInInput();

		float scaledSlotInDuration = CombatAnimationSpeed.ScaleDuration(slotInDuration);
		Sequence seq = DOTween.Sequence();
		seq.Append(ApplySlotInEase(physicalCard.transform.DOMove(targetPos, scaledSlotInDuration)));
		seq.Join(ApplySlotInEase(physicalCard.transform.DOScale(targetScale, scaledSlotInDuration)));
		seq.Join(ApplySlotInEase(physicalCard.transform.DOLocalRotate(targetRot.eulerAngles, scaledSlotInDuration)));
		seq.OnComplete(() =>
		{
			if (physScript.activePopUpSlotInSeq == seq)
			{
				physScript.activePopUpSlotInSeq = null;
				physScript.activePopUpSlotInOnComplete = null;
			}
			physScript.isPlayingSpecialAnimation = false;
			physScript.isPendingSlotIn = false;
			physScript.isPoppedUp = false;
			physScript.SetTargetPosition(targetPos);
			physScript.SetTargetScale(targetScale);
			physScript.SetTargetRotation(targetRot);
			AnimationStateTracker.me?.CompleteAnimation();
			UnblockPopUpSlotInInput();
			onComplete?.Invoke();
		});
		seq.Play();
		physScript.activePopUpSlotInSeq = seq;
		physScript.activePopUpSlotInOnComplete = onComplete;
	}

	// VISUAL-FIX(2026-07-31): Fast hover A->B left B dead and A's tweens fighting
	//   Cause:    (1) PopUpCard's sequence was never killed by SlotInCard, so pop-up and slot-in
	//             tweens fought over the same transform, and the pop-up's input block lived on
	//             through the hold interval after the hover was already over, delaying B further.
	//             (2) B's OnMouseEnter was rejected by that input block with no retry (fixed in
	//             CardPhysObjScript via _hoverPending).
	//   Affects:  CombatUXManager.PopUpCard, CombatUXManager.SlotInCard, CardPhysObjScript hover
	//   Regress:  Hover face-up card A, move to face-up B mid-pop-up: A slots back from mid-air
	//             in one clean motion, B pops up ~slotInDuration later, input unblocked afterwards.
	/// <summary>
	/// Interrupt a still-running PopUpCard/SlotInCard sequence on this card: kill the tween and
	/// run its completion bookkeeping exactly once (animation tracker, input unblock, onComplete).
	/// The saved onComplete MUST be invoked: RecorderAnimationPlayer coroutines block on
	/// WaitUntil(done) fed by these callbacks (PlayOffRevealPopupCoroutine/SlotInSourceCardCoroutine),
	/// so killing a seq without invoking its onComplete would soft-lock the animation phase.
	/// Returns true when a sequence was actually interrupted (callers use it to preserve
	/// first-pop-up state such as popUpOriginalPosition, VISUAL-FIX 2026-07-31).
	/// </summary>
	private bool InterruptActivePopUpSlotIn(CardPhysObjScript physScript, string reason)
	{
		if (physScript == null) return false;
		Tween active = physScript.activePopUpSlotInSeq;
		if (active == null || !active.IsActive() || !active.IsPlaying()) return false;

		TestManager.Log("[CombatUXManager] InterruptActivePopUpSlotIn card=" + physScript.name + " reason=" + reason);
		Action pendingOnComplete = physScript.activePopUpSlotInOnComplete;
		physScript.activePopUpSlotInSeq = null;
		physScript.activePopUpSlotInOnComplete = null;
		active.Kill();
		AnimationStateTracker.me?.CompleteAnimation();
		UnblockPopUpSlotInInput();
		pendingOnComplete?.Invoke();
		return true;
	}

	/// <summary>
	/// Applies either the custom AnimationCurve (if assigned) or the configured Ease to a tween.
	/// </summary>
	private Tween ApplySlotInEase(Tween tween)
	{
		if (slotInCurve != null && slotInCurve.length > 0)
		{
			return tween.SetEase(slotInCurve);
		}
		return tween.SetEase(slotInEase);
	}

	/// <summary>
	/// ICombatVisuals: Move card from its current spawn position to the pop-up peak position
	/// calculated from the specified deck index. Used for new cards entering the deck.
	/// </summary>
	public void MoveCardToPopUpPosition(GameObject logicalCard, int deckIndex, Action onComplete = null)
	{
		if (logicalCard == null) { onComplete?.Invoke(); return; }

		var cardScript = logicalCard.GetComponent<CardScript>();
		if (cardScript == null) { onComplete?.Invoke(); return; }

		BuildCardScriptToPhysicalDictionary();
		var physicalCard = GetPhysicalCardFromLogicalCard(cardScript);
		if (physicalCard == null) { onComplete?.Invoke(); return; }

		var physScript = physicalCard.GetComponent<CardPhysObjScript>();
		if (physScript == null) { onComplete?.Invoke(); return; }
		// Face-down rule: a new card pops up to show its face before slotting in
		physScript.SetFaceUp(true, true);
		// Calculate peak position based on deck index (same formula as PopUpCard).
		// VISUAL-FIX(2026-05-24): Pending card pop-up peak is offset by missing deck size
		//   Cause:    Same root cause as CalculatePositionForPendingCard: activeCount excludes pending cards.
		//   Affects:  MoveCardToPopUpPosition, PopUp
		//   Regress:  Same as CalculatePositionForPendingCard
		//   Related:  RIFT_INSECT, BLACKSMITH

		Vector3 deckPos = CalculatePositionForPendingCard(deckIndex);
		Vector3 peakPos = deckPos + Vector3.up * popUpYOffset;
		peakPos.x += popUpXOffset;
		peakPos.z += popUpZBoost;
		Vector3 peakScale = GetPopUpPeakScale(physScript);

		TestManager.Log("[CombatUXManager] MoveCardToPopUpPosition logical=" + logicalCard.name + " deckIndex=" + deckIndex + " deckPos=" + deckPos + " peakPos=" + peakPos + " isPending=" + physScript.isPendingSlotIn);

		physScript.BeginSpecialAnimation(true);
		physScript.isPoppedUp = true;
		physScript.SetTargetPosition(peakPos);
		physScript.SetTargetScale(peakScale);
		AnimationStateTracker.me?.RegisterAnimation();
		BlockInput(this);

		float scaledFlyInDuration = CombatAnimationSpeed.ScaleDuration(newCardFlyInDuration);
		float scaledPopUpHoldDuration = CombatAnimationSpeed.ScaleDuration(popUpHoldDuration);

		// Straight line move to peak position, scaling to peak scale
		Sequence seq = DOTween.Sequence();
		seq.Append(physicalCard.transform.DOMove(peakPos, scaledFlyInDuration).SetEase(popUpEase, popUpOvershoot));
		seq.Join(physicalCard.transform.DOScale(peakScale, scaledFlyInDuration).SetEase(popUpEase, popUpOvershoot));
		seq.AppendInterval(scaledPopUpHoldDuration);
		seq.OnComplete(() =>
		{
			physScript.isPlayingSpecialAnimation = false;
			AnimationStateTracker.me?.CompleteAnimation();
			UnblockInput(this);
			onComplete?.Invoke();
		});
		seq.Play();
	}

	/// <summary>
	/// ICombatVisuals: Request to block player input.
	/// </summary>
	public void BlockInput(object requester)
	{
		combatManager?.BlockInput(requester);
	}

	/// <summary>
	/// ICombatVisuals: Request to unblock player input.
	/// </summary>
	public void UnblockInput(object requester)
	{
		combatManager?.UnblockInput(requester);
	}

	// How many of the current CombatManager input blocks belong to PopUpCard/SlotInCard
	// (VISUAL-FIX 2026-07-31). CardPhysObjScript's hover gate subtracts this so a new hover
	// pops up immediately while another card's pop-up/slot-in is still playing.
	private int _popUpSlotInInputBlockCount = 0;
	public int PopUpSlotInInputBlockCount => _popUpSlotInInputBlockCount;

	/// <summary>Called by CombatManager.ResetInputBlock to keep the sub-count in sync.</summary>
	public void ResetPopUpSlotInInputBlockCount()
	{
		_popUpSlotInInputBlockCount = 0;
	}

	/// <summary>BlockInput for PopUpCard/SlotInCard sequences; pairs with UnblockPopUpSlotInInput.</summary>
	private void BlockPopUpSlotInInput()
	{
		_popUpSlotInInputBlockCount++;
		BlockInput(this);
	}

	/// <summary>UnblockInput for PopUpCard/SlotInCard sequences; pairs with BlockPopUpSlotInInput.</summary>
	private void UnblockPopUpSlotInInput()
	{
		_popUpSlotInInputBlockCount = Mathf.Max(0, _popUpSlotInInputBlockCount - 1);
		UnblockInput(this);
	}

	#endregion
}
