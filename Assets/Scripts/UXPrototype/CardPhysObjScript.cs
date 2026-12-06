using System;
using System.Collections.Generic;
using DG.Tweening;
using MilkShake;
using TMPro;
using UnityEngine;
using DefaultNamespace.Managers;

public class CardPhysObjScript : MonoBehaviour
{
	public bool isPhysicalStartCard;
	public CardScript cardImRepresenting;
	private CombatUXManager _combatUXManager;

	[Header("Phase Ref")]
	[SerializeField] public GamePhaseSO currentGamePhaseRef;

	[Header("Shop Settings")]
	[Tooltip("Shop item index, -1 means not a shop item")]
	public int shopItemIndex = -1;
	[Tooltip("Long press duration required to purchase (seconds)")]
	public float holdTimeRequired = 0.5f;

	[Header("Shake Settings")]
	[Tooltip("Shaker component on child object")]
	[SerializeField] private Shaker cardShaker;
	[Tooltip("Shake preset")]
	[SerializeField] private ShakePreset cardShakePreset;

	[Header("LOOK")]
	public SpriteRenderer cardFace;
	public SpriteRenderer cardImg;
	public TextMeshPro cardCostPrint;
	public TextMeshPro cardNamePrint;
	public TextMeshPro cardDescPrint;
	public TextMeshPro cardRarityPrint;
	public TextMeshPro cardTagPrint;
	public TextMeshPro cardStatusEffectPrint;
	public TextMeshPro cardAttackPrint;
	[Tooltip("Thin divider line above the bottom row (card template v1.1); colored with the faction text color")]
	public SpriteRenderer cardDivider;
	private bool _faceDimmed;

	[Header("CARD ART")]
	[Tooltip("Card face sprite used when this card is owned by the player")]
	public Sprite ownerCardFaceSprite;
	[Tooltip("Card face sprite used when this card is owned by the opponent")]
	public Sprite opponentCardFaceSprite;

	[Header("TINT - Infected")]
	[Tooltip("Tint intensity for Infected state")]
	[Range(0f, 1f)]
	public float infectedTintIntensity = 0.5f;

	[Header("TINT - Power")]
	[Tooltip("Tint intensity for Power state")]
	[Range(0f, 1f)]
	public float powerTintIntensity = 0.5f;

	[Header("TINT - Settings")]
	[Tooltip("Tint duration (seconds)")]
	public float tintDuration = 1.5f;
	[Tooltip("Tint color transition speed (higher is faster)")]
	public float tintTransitionSpeed = 5f;

	// Runtime state
	private TintState _currentTintState = TintState.None;
	private float _tintTimer = 0f;
	private float _currentTintIntensity = 0f; // Currently displayed tint intensity (used for smooth transition)
	private string _lastLoggedStatusEffectText;

	// ========== Per-frame display write caching ==========
	// Update runs on every physical card every frame. The display writers used to rebuild and
	// reassign unconditionally — TMP text concatenation, a forced TMP mesh regeneration and
	// SpriteRenderer writes — for every face-up card, every frame, even when nothing changed.
	// Each writer now early-outs on an unchanged key and only touches its renderer on an actual
	// change. Every key folds all inputs that can alter the rendered result, so this is change
	// detection, not staleness: any external write (spawn-time prefills in CombatUXManager /
	// ShopUXManager, display-snapshot commits) breaks the cached "written" reference and the
	// writer repaints on the next frame exactly as before.
	private int _statusDisplayKey = int.MinValue;
	private string _lastStatusEffectText;
	private string _nameTextSource;
	private string _nameTextWritten;
	private string _nameFitText;
	private float _nameFitBoxWidth = -1f;
	private int _descDisplayKey = int.MinValue;
	private string _descTextWritten;
	private int _rarityDisplayKey = int.MinValue;
	// Attack print cache: field compare, not a hash — a packed key can collide on real
	// values (e.g. (1,0,1) vs (0,31,1) under x*31+y style packing) and silently swallow a
	// real change. _attackPrintApplied mirrors the "applied once" role the old int.MinValue
	// initializer played so the first frame and the hide path always write.
	private bool _attackPrintApplied;
	private bool _attackPrintHidden;
	private int _attackPrintBase;
	private int _attackPrintModifier;
	private int _attackPrintTimes;
	private Color _faceColorWritten;
	private Color _textColorWritten;
	private Color _backColorWritten;
	private ShopCardView _shopCardView;
	private bool _shopCardViewChecked;

	public enum TintState { None, Infected, Power }

	// ========== Animation target position ==========
	[Header("ANIMATION")]
	public Vector3 TargetPosition { get; private set; }
	public Vector3 TargetScale { get; private set; }
	public Quaternion TargetRotation { get; private set; }

	/// <summary>
	/// True while a DOTween position tween is actively playing (e.g. reveal-entry flight).
	/// CombatUXManager uses this to avoid restarting such tweens: a restart kills the
	/// in-flight tween and its completion callback would never fire (VISUAL-FIX 2026-07-18).
	/// </summary>
	public bool IsPositionTweenPlaying => _positionTween != null && _positionTween.IsActive() && _positionTween.IsPlaying();

	/// <summary>
	/// True while the live position tween (see <see cref="IsPositionTweenPlaying"/>) was started
	/// with a completion callback. Only callback-carrying tweens need restart protection — a
	/// restart kills the in-flight tween and its callback would never fire — so the reveal-z
	/// re-clamp defers to these only, and may restart callback-less tweens immediately
	/// (VISUAL-FIX 2026-09-11). Meaningful only while IsPositionTweenPlaying is true.
	/// </summary>
	public bool PositionTweenHasCompletionCallback => _positionTweenHasCompletionCallback;

	/// <summary>
	/// Take the live tween's completion callback out (clearing it from this card) so a caller
	/// that must restart the tween can re-attach it via SetTargetPosition. Used by the reveal-z
	/// re-clamp: the entry tween carries the input unblock, and restarting it onto the latest
	/// reveal z (instead of deferring) keeps the flight synchronized with deck shifts
	/// (VISUAL-FIX 2026-09-11, see CombatUXManager.TryReClampRevealZoneTargetZ).
	/// </summary>
	public Action RetakePositionTweenCompletionCallback()
	{
		var cb = _positionTweenCompletionCallback;
		_positionTweenCompletionCallback = null;
		_positionTweenHasCompletionCallback = false;
		return cb;
	}

	// ========== Shake related ==========
	private ShakeInstance _currentShakeInstance;
	private bool _isShaking = false;

	[Header("Custom Shake")]
	[Tooltip("Max Z-rotation angle for cost-fail shake (degrees).")]
	public float customShakeAngle = 15f;
	[Tooltip("Duration for one side of the shake (seconds). Total ~4x this value.")]
	public float customShakeHalfDuration = 0.1f;

	private Tween _shakeTween;

	[Header("Special Animation")]
	[Tooltip("Is playing special animation")]
	public bool isPlayingSpecialAnimation = false;
	[Tooltip("Is pending slot-in animation (e.g. new card added by AddTempCard waiting for its SlotIn). Used by ApplyAnimationResult and the position calculators; pending cards are INCLUDED in the full deck count for layout (VISUAL-FIX 2026-05-24).")]
	public bool isPendingSlotIn = false;
	[Tooltip("Is currently popped up to peak position (PopUpCard/MoveCardToPopUpPosition). Cleared by SlotInCard or any deck-move animation that ends at a deck position.")]
	public bool isPoppedUp = false;

	/// <summary>
	/// VISUAL-FIX(2026-09-12): whether the active special animation drives transform.position
	/// itself. True for every position-driving special animation (pop-up peak, Stage arc, attack
	/// flight, peel exit, shuffle) — the card must not run its own position tween then, or the two
	/// would fight. False for a SCALE-ONLY special animation (RecorderAnimationPlayer's emphasize
	/// pulse): the position stays free, so the reveal-z re-clamp keeps updating TargetPosition and
	/// the card keeps gliding forward WITH the deck instead of being pinned while the deck shifts
	/// past it (root cause of the reveal-zone cover: the deck front card crossed the frozen card,
	/// measured gap up to -0.378 in a RIFT_PRIEST batch-generation repro).
	/// Set exclusively through <see cref="BeginSpecialAnimation"/>; the value is meaningless while
	/// isPlayingSpecialAnimation is false.
	/// </summary>
	public bool specialAnimationDrivesPosition = true;

	/// <summary>Caller name of the special animation currently holding this card (diagnostics only).</summary>
	public string lastSpecialAnimationTag = string.Empty;

	/// <summary>
	/// True while the active special animation owns this card's POSITION — position tweens must be
	/// killed and target tracking must not start new ones. Gated on isPlayingSpecialAnimation, so a
	/// stale drivesPosition value left behind by a finished animation has no effect. isPoppedUp is
	/// included so a card parked at a pop-up peak can never be moved by target tracking even if a
	/// future caller forgets to pass drivesPosition=true.
	/// </summary>
	public bool SpecialAnimationPinsPosition =>
		isPlayingSpecialAnimation && (specialAnimationDrivesPosition || isPoppedUp);

	/// <summary>
	/// Start a special animation and declare whether it drives transform.position (VISUAL-FIX
	/// 2026-09-12). CallerMemberName is captured for the diagnostic tag only.
	/// </summary>
	public void BeginSpecialAnimation(bool drivesPosition, [System.Runtime.CompilerServices.CallerMemberName] string caller = null)
	{
		isPlayingSpecialAnimation = true;
		specialAnimationDrivesPosition = drivesPosition;
		lastSpecialAnimationTag = caller ?? string.Empty;
		// VISUAL-FIX(2026-09-18): a position-driving special animation (move flight, slot-in,
		// reveal flight, ...) takes over transform.position, so a stale pop-up live-follow
		// declaration must release here — otherwise the per-frame follow write fights the new
		// mover tween (move-flight jitter, plan-popup-peak-live-follow-2026-09-18.md). Scale-only
		// Begin(false) (emphasize pulse) keeps the flag: it does not own the position.
		if (drivesPosition) popUpFollowsDeckSlot = false;
	}

	// ========== Face Down / Flip ==========
	[Header("FLIP")]
	[Tooltip("Total flip duration (seconds); scaled by combat animation speed in Combat phase")]
	public float flipDuration = 0.3f;

	/// <summary>False while the card shows its back (static in the combat deck).</summary>
	public bool isFaceUp { get; private set; } = true;
	/// <summary>True once the card has been shown face-up. Rule: such cards are never covered again (shuffle overrides via force + ClearRevealedMemory).</summary>
	public bool everRevealed { get; private set; }

	private Transform _flipRoot;
	/// <summary>
	/// Runtime-built flip container the face elements (and the shop price button) live
	/// under; null on prefabs that skipped BuildFlipRoot (start cards / face-less prefabs).
	/// </summary>
	public Transform FlipRoot { get { return _flipRoot; } }
	private SpriteRenderer _cardBackRenderer;
	private Transform[] _faceElements;
	private Tween _flipTween;

	/// <summary>
	/// True while a squash-flip tween is in flight (animated SetFaceUp start until
	/// complete/kill). Visibility drivers outside the flip system (e.g. ShopCardView's
	/// price button) gate on this so UI never shows mid-flip.
	/// </summary>
	public bool isFlipPlaying => _flipTween != null;

	[HideInInspector]
	public Vector3 popUpOriginalPosition;
	[HideInInspector]
	public Vector3 popUpOriginalScale;

	/// <summary>Active PopUpCard/SlotInCard DOTween sequence plus its onComplete callback.
	/// Owned by CombatUXManager; lets the opposite operation interrupt a mid-flight seq and run
	/// its completion bookkeeping exactly once (VISUAL-FIX 2026-07-31, see CombatUXManager).</summary>
	[HideInInspector]
	public Tween activePopUpSlotInSeq;
	[HideInInspector]
	public Action activePopUpSlotInOnComplete;

	// ========== Pop-up peak live-follow (VISUAL-FIX 2026-09-18) ==========
	[Header("POPUP PEAK LIVE-FOLLOW")]
	[Tooltip("While held at a pop-up peak, the peak continuously re-anchors to the card's CURRENT deck slot. Set by CombatUXManager.PopUpCard when the pop flight lands, cleared by SlotInCard / re-pop. See UpdatePopUpFollow.")]
	public bool popUpFollowsDeckSlot = false;
	[Tooltip("Exponential approach speed (1/s) for the live-follow peak glide.")]
	public float popUpFollowLerpSpeed = 12f;

	[Header("Reveal Zone Pending")]
	[Tooltip("When special animation finishes, move to reveal zone instead of default target")]
	public bool pendingRevealZoneMove = false;
	public Vector3 pendingRevealPosition;
	public Vector3 pendingRevealScale;

	// ========== DOTween animation ==========
	[Header("DOTween Animation")]
	[Tooltip("Animation duration to move to target position")]
	public float moveDuration = 0.3f;
	[Tooltip("Ease type for move animation")]
	public Ease moveEase = Ease.OutQuad;
	[Tooltip("Animation duration to rotate to target rotation")]
	public float rotationDuration = 0.3f;
	[Tooltip("Ease type for rotation animation")]
	public Ease rotationEase = Ease.OutQuad;
	[Tooltip("Use local rotation for deck layout rotation tween")]
	public bool useLocalRotation = true;

	private Tweener _positionTween;
	// VISUAL-FIX(2026-09-11): mirrors whether the live _positionTween was started with a
	// completion callback; see PositionTweenHasCompletionCallback.
	private bool _positionTweenHasCompletionCallback;
	// The completion callback of the live tween, stashed so a guard that must restart the tween
	// (reveal-z re-clamp during the entry flight) can re-attach it to the replacement tween.
	private Action _positionTweenCompletionCallback;
	private Tweener _scaleTween;
	private Tweener _rotationTween;

	void Awake()
	{
		BuildFlipRoot();
		// VISUAL-FIX(2026-08-15): Start Card's big shadow always visible in the deck.
		//   Cause:    The start card prefab wires no cardFace, so BuildFlipRoot returns
		//             early and its big-shadow auto-wire never runs; bigShadowRenderer
		//             stayed null, so SetBigShadowSuppressed and the reveal shadow drive
		//             both no-opped and the prefab's PhysicalCardBigShadow child rendered
		//             forever (also true for any prefab skipping BuildFlipRoot).
		//   Affects:  CardPhysObjScript.Awake (start card / unwired prefabs).
		//   Regress:  Float Stack mode: the start card's big shadow is hidden in the deck,
		//             drives to slot 0 on its reveal, fades out on the shuffle, and stays
		//             hidden afterwards; normal cards are unaffected (already auto-wired).
		if (bigShadowRenderer == null)
		{
			var shadow = FindDeepChild(transform, "PhysicalCardBigShadow");
			if (shadow != null) bigShadowRenderer = shadow.GetComponent<SpriteRenderer>();
		}
	}

	/// <summary>
	/// Recursive child search by name (Transform.Find only walks direct paths).
	/// </summary>
	private static Transform FindDeepChild(Transform root, string childName)
	{
		for (int i = 0; i < root.childCount; i++)
		{
			var child = root.GetChild(i);
			if (child.name == childName) return child;
			var found = FindDeepChild(child, childName);
			if (found != null) return found;
		}
		return null;
	}


	// [RevealZDiag] temporary: registry for the per-frame cover monitor
	// (CombatUXManager.LateUpdate -> MonitorRevealZoneCover). A static list keeps the monitor
	// allocation-free; FindObjectsOfType every frame would add GC churn to the very frames the
	// bug is timing-sensitive in. Remove with the rest of the [RevealZDiag] tooling.
	internal static readonly System.Collections.Generic.List<CardPhysObjScript> AllPhysicalCards =
		new System.Collections.Generic.List<CardPhysObjScript>();

	void OnEnable()
	{
		_combatUXManager = CombatUXManager.me;
		if (!AllPhysicalCards.Contains(this)) AllPhysicalCards.Add(this);
	}

	void OnDisable()
	{
		AllPhysicalCards.Remove(this);
	}

	void Update()
	{
		// Handle pending reveal zone move when special animation ends
		if (!isPlayingSpecialAnimation && pendingRevealZoneMove)
		{
			// [RevealZDiag] temporary reproduction instrumentation (see CombatUXManager.LogRevealZoneZViolation):
			// pendingRevealPosition was snapshotted when this card started moving to the reveal zone.
			// If the deck grew since then, the snapshot z is stale (too far back) — flag it.
			if (_combatUXManager != null)
			{
				float idealZ = _combatUXManager.GetRevealZonePosition().z;
				if (idealZ < pendingRevealPosition.z - 0.0001f)
					TestManager.LogWarning("[CardPhysObjScript][RevealZDiag] STALE pendingRevealPosition card=" + name
						+ " appliedZ=" + pendingRevealPosition.z + " idealZ=" + idealZ);
			}

			SetTargetPosition(pendingRevealPosition);
			SetTargetScale(pendingRevealScale);
			pendingRevealZoneMove = false;
			// Float Stack: pending reveal entry also drives the big shadow to the anchor.
			if (_combatUXManager != null) _combatUXManager.TryDriveRevealBigShadow(this);
		}

		// Face-down cards skip all face-content writers (name/desc/status/tint/colors)
		// so no information leaks onto the card back; the back only tracks ownership color.
		if (isFaceUp)
		{
			ApplyColor();
			UpdateStatusEffectDisplay();
			UpdateCardDescription();
			UpdateCostDisplay();
			UpdateRarityDisplay();
			UpdateTagDisplay();
			RefreshAttackDisplay();
		}
		else
		{
			ApplyBackColor();
		}
		UpdateTintTimer();
		UpdatePopUpFollow();
		UpdatePendingHover();
		UpdateHover();
	}

	/// <summary>
	/// Spawn-time face prefill (2026-11-29 leg2 entrance; VISUAL-FIX(2026-11-29) block in
	/// PhaseTransitionDriver.SpawnEntranceClone): runs the SAME face-content writer group
	/// the per-frame Update face-up branch uses, so a face-up entrance clone renders its
	/// real face on the spawn frame instead of the prefab's baked sample content for 1+
	/// frames (the writer group normally first runs on the next Update — same class as the
	/// 2026-10-05 owner-white back flash). Call right after wiring cardImRepresenting;
	/// face-down clones must NOT call this — their writers are gated on isFaceUp and the
	/// back only tracks ownership color. TMP rebuilds the mesh before render on its own,
	/// so no ForceMeshUpdate is paid here.
	/// </summary>
	// VISUAL-FIX(2026-11-29): face-up entrance clones showed the prefab's baked sample face
	//   for 1+ frames at spawn.
	//   Cause:    SpawnEntranceClone only wired cardImRepresenting; ApplyColor /
	//             UpdateCardDescription / the other face writers are private and run solely
	//             in Update's isFaceUp branch, so the first rendered frame carried the
	//             prefab sample content (name "4", desc "你受到 2 伤害").
	//   Affects:  CardPhysObjScript.RefreshFaceNow (new public prefill; no other method
	//             changed). Called only from the leg2/legacy entrance clone spawn path.
	//   Regress:  Face-up entrance clones render the real card face on the spawn frame
	//             (ownership tint + opponent art included); face-down spawns unchanged
	//             (they never call this); the per-frame Update writers still run after.
	//   Related:  docs/RegressionChecklist.md rows 152 (2026-10-05 back-flash precedent), 165
	public void RefreshFaceNow()
	{
		if (!isFaceUp) return;
		ApplyColor();
		UpdateStatusEffectDisplay();
		UpdateCardDescription();
		UpdateCostDisplay();
		UpdateRarityDisplay();
		UpdateTagDisplay();
		RefreshAttackDisplay();
	}

	// VISUAL-FIX(2026-09-18): concurrent pop-up holds landed on the SAME peak
	//   Cause:    PopUpCard anchored the peak once, at pop time, from the card's deck-slot
	//             index (CombatUXManager). Mid-cascade buries reorder physicalCardsInDeck
	//             (both via the layout sweep and via animation-advance list mutations that
	//             run NO sweep), so a later popper could resolve the SAME index while an
	//             earlier card was still held at the peak anchored to that slot.
	//             Log-proven (Editor.log 23:19 session): RELIC_CHAIN_BURIAL pop at 6.79s and
	//             DEATHBED_GRANT pop at 9.02s both computed index=1 count=7 and landed on
	//             peaks (3.99, 0.61, -0.50) vs (3.98, 0.60, -0.50) — one card stacked on the
	//             other for the whole hold.
	//   Fix:      Peak live-follow: when the hold phase is active (popUpFollowsDeckSlot set
	//             by PopUpCard's flight completion, cleared by SlotInCard/re-pop), every frame
	//             re-derives the peak from the card's CURRENT index via
	//             CombatUXManager.TryGetPopUpPeakForCard and glides the card there. Indices
	//             are unique per card, so two held cards can never share a peak. Paused while
	//             the deck is peel-focused (restore owns the view), holds last peak when the
	//             card leaves the deck list.
	//   Affects:  CardPhysObjScript.UpdatePopUpFollow, CombatUXManager.PopUpCard/TryGetPopUpPeakForCard/SlotInCard
	//   Regress:  913 trio (RELIC_CHAIN_BURIAL + DEATHBED_GRANT + SOLDIER_SKELETON_4.0): each
	//             held pop-up rides its own slot while buries shift the deck — no stacking;
	//             slot-in still returns each card to its live slot (row 104 driver popup
	//             feedback intact); hover pop-up of a deck card still tracks its slot; reveal-
	//             zone pops keep the legacy live-transform peak (TryGetPopUpPeakForCard=false).
	//   Plan:     plans/plan-popup-peak-live-follow-2026-09-18.md (evidence table + alternatives ruled out)
	private void UpdatePopUpFollow()
	{
		if (!popUpFollowsDeckSlot || !isPoppedUp || !isPlayingSpecialAnimation) return;
		if (_combatUXManager == null || _combatUXManager.IsDeckFocused) return;
		if (!_combatUXManager.TryGetPopUpPeakForCard(this, out var peak)) return; // not in deck list — hold last peak
		TargetPosition = peak;
		float t = 1f - Mathf.Exp(-popUpFollowLerpSpeed * Time.deltaTime);
		transform.position = Vector3.Lerp(transform.position, peak, t);
	}

	/// <summary>
	/// Update Cost display
	/// </summary>
	private void UpdateCostDisplay()
	{
		// Hide cost display
		if (cardCostPrint != null && cardCostPrint.gameObject.activeSelf)
			cardCostPrint.gameObject.SetActive(false);
	}

	/// <summary>
	/// Update Tag display — card template v1.1 (2026-09-05): the standalone tag row is hidden;
	/// tags render inline via cardDesc &lt;tag:X&gt; placeholders and the hover tooltip
	/// (CardTagTooltip). GetTagText() remains the shared source of truth.
	/// </summary>
	private void UpdateTagDisplay()
	{
		if (cardTagPrint == null || cardImRepresenting == null) return;
		if (cardTagPrint.gameObject.activeSelf) cardTagPrint.gameObject.SetActive(false);
	}

	/// <summary>
	/// Build the tag display text ("[Tag] [Tag]"), skipping Tag.None.
	/// Shared by the in-card tag print and the hover tooltip (single source of truth).
	/// Returns an empty string when there are no visible tags.
	/// </summary>
	public string GetTagText()
	{
		if (cardImRepresenting == null || cardImRepresenting.myTags == null || cardImRepresenting.myTags.Count == 0)
		{
			return string.Empty;
		}

		System.Text.StringBuilder sb = new System.Text.StringBuilder();
		bool hasVisibleTag = false;
		for (int i = 0; i < cardImRepresenting.myTags.Count; i++)
		{
			EnumStorage.Tag tag = cardImRepresenting.myTags[i];
			if (tag == EnumStorage.Tag.None) continue;
			if (hasVisibleTag)
			{
				sb.Append(" ");
			}
			sb.Append("[");
			sb.Append(TagTooltipDatabaseSO.GetTagDisplayName(tag));
			sb.Append("]");
			hasVisibleTag = true;
		}

		return hasVisibleTag ? sb.ToString() : string.Empty;
	}

	/// <summary>
	/// Pure formatter for the attack print (2026-12-06 x±y split). split=false (masked
	/// cards: resolver / snapshot hold / curse override) prints the plain total. modifier
	/// == 0 prints the plain base. Multi-segment (xN) wraps only a split value in halfwidth
	/// parentheses — the whole "x±y" is one segment's damage, so "(3+1)×2"; a plain value
	/// keeps the old "5×2" shape. The parenthesized xN shape is the widest print (7 glyphs
	/// vs the old 3) and overflows the attack print box, so it renders shrunk via
	/// &lt;size=70%&gt; rich text (width-probed 2026-12-06: 70% fits the 5-unit box, 80%
	/// did not). A negative modifier renders "3-3" (clamped effective value; the raw
	/// ledger never reaches the face).
	/// </summary>
	public static string FormatAttackPrint(int baseAttack, int modifier, int times, bool split)
	{
		string valueText;
		bool parenthesized = split && modifier != 0;
		if (parenthesized)
		{
			valueText = modifier > 0
				? baseAttack + "+" + modifier
				: baseAttack + "-" + Mathf.Abs(modifier);
		}
		else
		{
			valueText = baseAttack.ToString();
		}
		string text = times > 1
			? (parenthesized ? "(" + valueText + ")×" + times : valueText + "×" + times)
			: valueText;
		return parenthesized && times > 1 ? "<size=70%>" + text + "</size>" : text;
	}

	/// <summary>
	/// Update the attack attribute display (bottom-right of the card face).
	/// Hidden for legacy cards with no attack; shows "x±y" or "(x±y)×N" (2026-12-06 split;
	/// masked cards keep the plain "X" / "X×N" shape — see FormatAttackPrint).
	/// Reads GetAttackForDisplay() / GetAttackTimesForDisplay() so both the value and the
	/// segment count stay frozen at the display snapshot during the logic phase and commit
	/// per animation request (VISUAL-FIX(2026-09-12): the xN badge used to read live
	/// GetAttackTimes() and jumped before the projectile animation played).
	/// Public so attack gains/losses (AttackChange animations) can refresh it in place.
	/// </summary>
	public void RefreshAttackDisplay()
	{
		if (cardAttackPrint == null || cardImRepresenting == null) return;

		bool hasAttackDisplay = cardImRepresenting.HasAttackDisplay;
		int times = hasAttackDisplay ? cardImRepresenting.GetAttackTimesForDisplay() : 0;
		int attack = hasAttackDisplay ? cardImRepresenting.GetAttackForDisplay() : 0;

		// x±y split: base = printedAttack, modifier = effective post-base delta back-derived
		// from the floored display total (so it inherits the snapshot freeze and the per-request
		// AttackChange commits). Masked cards normalize to base=total, y=0.
		int baseAttack = attack;
		int modifier = 0;
		bool split = hasAttackDisplay &&
			cardImRepresenting.TryGetAttackSplitForDisplay(attack, out baseAttack, out modifier);

		// Skip the string build + TMP write when every field feeding the text is unchanged
		// (see the cache-field comment at the declaration for why this is a field compare).
		if (_attackPrintApplied && _attackPrintHidden == !hasAttackDisplay &&
			(!hasAttackDisplay ||
				(_attackPrintBase == baseAttack && _attackPrintModifier == modifier && _attackPrintTimes == times)))
		{
			return;
		}
		_attackPrintApplied = true;
		_attackPrintHidden = !hasAttackDisplay;
		_attackPrintBase = baseAttack;
		_attackPrintModifier = modifier;
		_attackPrintTimes = times;

		if (!hasAttackDisplay)
		{
			if (cardAttackPrint.gameObject.activeSelf) cardAttackPrint.gameObject.SetActive(false);
			return;
		}

		if (!cardAttackPrint.gameObject.activeSelf) cardAttackPrint.gameObject.SetActive(true);
		cardAttackPrint.text = FormatAttackPrint(baseAttack, modifier, times, split);
	}

	/// <summary>
	/// Update Rarity display using star count
	/// </summary>
	private void UpdateRarityDisplay()
	{
		if (cardRarityPrint == null || cardImRepresenting == null) return;

		int starCount;
		switch (cardImRepresenting.rarity)
		{
			case EnumStorage.Rarity.Common:
				starCount = 1;
				break;
			case EnumStorage.Rarity.Uncommon:
				starCount = 2;
				break;
			case EnumStorage.Rarity.Rare:
				starCount = 3;
				break;
			default:
				starCount = 1;
				break;
		}

		// Card template v1.1 (2026-09-05): four-pointed stars; glyph provided by the
		// NotoSansSymbols2 fallback font asset wired on the RobotoCondensed SDFs.
		// Rebuild only when the star count changes — this used to allocate a new string per frame.
		if (starCount == _rarityDisplayKey) return;
		_rarityDisplayKey = starCount;
		cardRarityPrint.text = new string('✦', starCount);
	}

	private void UpdateStatusEffectDisplay()
	{
		// Unbound instances (null cardImRepresenting) still squash their placeholder
		// name text so it is never ellipsized (plan-card-name-horizontal-squash).
		if (cardImRepresenting == null)
		{
			FitCardNamePrint();
			return;
		}

		var statusEffectsForDisplay = cardImRepresenting.GetStatusEffectsForDisplay();

		// Resolve the shop marker once. Every shop spawn site adds ShopCardView synchronously
		// right after Instantiate (ShopUXManager), i.e. before this card's first Update, so a
		// single lookup replaces the previous GetComponent call on every frame.
		if (!_shopCardViewChecked)
		{
			_shopCardView = GetComponent<ShopCardView>();
			_shopCardViewChecked = true;
		}

		// Status/life text is rebuilt only when its inputs change: ProcessStatusEffectInfo
		// allocates a List + Join and the life line builds a rich-text string, so running it
		// every frame for every face-up card was pure churn (the print itself is hidden since
		// card template v1.1). The key folds the snapshot list, currentLife and lifeMax.
		int statusKey = ComputeStatusDisplayKey(statusEffectsForDisplay);
		if (statusKey != _statusDisplayKey)
		{
			_statusDisplayKey = statusKey;
			string statusEffectText = CombatInfoDisplayer.me?.ProcessStatusEffectInfo(statusEffectsForDisplay);

			// R1: life display — remaining reveals this round (combat), or lifeMax on shop cards
			int lifeToShow = cardImRepresenting.currentLife;
			if (lifeToShow <= 0 && _shopCardView != null)
				lifeToShow = cardImRepresenting.lifeMax;
			if (lifeToShow > 0)
			{
				string lifeText = "<color=" + GameColorPalette.Me.damage.Hex + ">❤</color> " + lifeToShow;
				statusEffectText = string.IsNullOrEmpty(statusEffectText) ? lifeText : statusEffectText + "\n" + lifeText;
			}
			_lastStatusEffectText = statusEffectText;

			// Log only when status effect text actually changes to avoid Update() spam.
			if (statusEffectText != _lastLoggedStatusEffectText)
			{
				TestManager.Log("[StatusEffectDisplay] UpdateStatusEffectDisplay card=" + cardImRepresenting.GetDisplayName() +
					" hasSnapshot=" + cardImRepresenting.HasDisplaySnapshot +
					" count=" + (statusEffectsForDisplay != null ? statusEffectsForDisplay.Count : 0) +
					" old=[" + (_lastLoggedStatusEffectText ?? "null") + "]" +
					" new=[" + (statusEffectText ?? "null") + "]");
				_lastLoggedStatusEffectText = statusEffectText;
			}
		}

		// Card template v1.1 (2026-09-05): status/life print is not displayed for now (no zone
		// in the new layout); the text is still computed for logging and future re-enable.
		if (cardStatusEffectPrint != null && cardStatusEffectPrint.gameObject.activeSelf)
		{
			cardStatusEffectPrint.gameObject.SetActive(false);
		}

		if (cardNamePrint == null) return;

		string displayName = cardImRepresenting.GetDisplayName();
		if (cardStatusEffectPrint != null)
		{
			// Rebuild only when the source name changed, or an external writer replaced the
			// print's text (spawn-time prefill paths write the plain name before Update wins;
			// the reference check restores the bold format on the next frame exactly as before).
			if (!string.Equals(displayName, _nameTextSource, StringComparison.Ordinal)
				|| !ReferenceEquals(cardNamePrint.text, _nameTextWritten))
			{
				_nameTextSource = displayName;
				_nameTextWritten = "<b>" + displayName + "</b>";
				cardNamePrint.text = _nameTextWritten;
			}
		}
		else
		{
			// Fallback for prefabs without cardStatusEffectPrint (rare path — value compare;
			// the status text itself is already cached above).
			string nameText = string.IsNullOrEmpty(_lastStatusEffectText)
				? displayName
				: "<size=12>" + _lastStatusEffectText + "\n</size><b>" + displayName + "</b>";
			if (!string.Equals(nameText, _nameTextWritten, StringComparison.Ordinal)
				|| !ReferenceEquals(cardNamePrint.text, _nameTextWritten))
			{
				_nameTextWritten = nameText;
				cardNamePrint.text = nameText;
			}
		}

		FitCardNamePrint();
	}

	/// <summary>
	/// Cheap key over everything the hidden status/life text depends on, so the allocating
	/// ProcessStatusEffectInfo + life-text build only runs when the result can change.
	/// </summary>
	private int ComputeStatusDisplayKey(List<EnumStorage.StatusEffect> statusEffects)
	{
		unchecked
		{
			int key = 17;
			if (statusEffects != null)
			{
				key = key * 31 + statusEffects.Count;
				for (int i = 0; i < statusEffects.Count; i++) key = key * 31 + (int)statusEffects[i];
			}
			key = key * 31 + cardImRepresenting.currentLife;
			key = key * 31 + cardImRepresenting.lifeMax;
			return key;
		}
	}

	/// <summary>
	/// Card names are never ellipsized: squash glyphs horizontally until the name fits
	/// its box (no lower clamp — user decision 2026-09-06, plan-card-name-horizontal-squash).
	/// characterHorizontalScale scales both glyph vertices and advance widths inside TMP
	/// layout, so left alignment and the attack print are unaffected.
	/// </summary>
	private void FitCardNamePrint()
	{
		if (cardNamePrint == null) return;
		string currentText = cardNamePrint.text;
		float boxWidth = cardNamePrint.rectTransform.rect.width;
		// ForceMeshUpdate() is a synchronous full TMP regeneration and used to run every frame
		// per face-up card. The squash depends only on (text, box width) — both static at
		// runtime (animation scales the transform, not the rect) — so cache the pair and skip.
		// A not-yet-valid rect width is deliberately not cached, so the fit retries.
		if (boxWidth > 0f
			&& string.Equals(currentText, _nameFitText, StringComparison.Ordinal)
			&& Mathf.Approximately(boxWidth, _nameFitBoxWidth))
		{
			return;
		}
		_nameFitText = currentText;
		_nameFitBoxWidth = boxWidth;
		cardNamePrint.characterHorizontalScale = 1f;
		cardNamePrint.ForceMeshUpdate();
		float textWidth = cardNamePrint.preferredWidth;
		if (boxWidth <= 0f || textWidth <= boxWidth) return;
		cardNamePrint.characterHorizontalScale = boxWidth / textWidth;
	}

	/// <summary>
	/// Update Card Description display, resolves &lt;dmg&gt; placeholders dynamically
	/// based on current Power status effects.
	/// </summary>
	private void UpdateCardDescription()
	{
		if (cardDescPrint == null || cardImRepresenting == null) return;

		// GetCardDescForDisplay() allocates whenever the description carries <dmg> or the
		// dynamic suffix — running it every frame was the largest allocator in this Update.
		// The revision key folds every input the rendered text depends on; the reference check
		// catches an external writer (spawn-time prefill in CombatUXManager / ShopUXManager)
		// so this writer still wins on the next frame, exactly as before.
		int descKey = cardImRepresenting.GetCardDescDisplayKey();
		if (descKey == _descDisplayKey && ReferenceEquals(cardDescPrint.text, _descTextWritten)) return;
		_descDisplayKey = descKey;

		string displayDesc = cardImRepresenting.GetCardDescForDisplay();
		// Card template v1.1 (2026-09-05): auto "> " prefix; cards with no effect hide the
		// row entirely so no dangling ">" remains (UIKitDemo section 03).
		if (string.IsNullOrEmpty(displayDesc))
		{
			if (cardDescPrint.gameObject.activeSelf) cardDescPrint.gameObject.SetActive(false);
			// Retain the hidden print's text in the cache so the fast path above keeps holding
			// while the row stays hidden.
			_descTextWritten = cardDescPrint.text;
			return;
		}
		if (!cardDescPrint.gameObject.activeSelf) cardDescPrint.gameObject.SetActive(true);
		_descTextWritten = "> " + displayDesc;
		cardDescPrint.text = _descTextWritten;

		if (CardScript.ContainsAnyDamagePlaceholder(displayDesc) && cardImRepresenting.HasDisplaySnapshot)
		{
			TestManager.LogWarning("[DynamicDamageDisplay] UpdateCardDescription showing raw <dmg> during snapshot card=" + cardImRepresenting.GetDisplayName() + " cardDesc=[" + cardImRepresenting.cardDesc + "]");
		}
	}

	/// <summary>
	/// Set target position (called by CombatUXManager), uses DOTween animation
	/// </summary>
	public void SetTargetPosition(Vector3 target, Action onComplete = null)
	{
		TestManager.Log("[CardPhysObjScript] SetTargetPosition card=" + name + " currentPos=" + transform.position + " newTarget=" + target + " isPlayingSpecial=" + isPlayingSpecialAnimation);
		TargetPosition = target;

		// If a special animation owns the position, do not start DOTween (it would fight the
		// caller's own transform drive). VISUAL-FIX(2026-09-12): a scale-only pulse does NOT own
		// the position, so tracking keeps working through it — see SpecialAnimationPinsPosition.
		if (SpecialAnimationPinsPosition)
		{
			onComplete?.Invoke();
			return;
		}

		// Start DOTween position animation
		StartPositionTween(null, null, null, onComplete);
	}

	/// <summary>
	/// Set target position with an explicit ease and duration (e.g. the shop hover lift), same
	/// override pattern as SetTargetScale. The defaults overload keeps moveDuration/moveEase.
	/// </summary>
	public void SetTargetPosition(Vector3 target, Ease easeOverride, float durationOverride, Action onComplete = null)
	{
		TestManager.Log("[CardPhysObjScript] SetTargetPosition card=" + name + " currentPos=" + transform.position + " newTarget=" + target + " isPlayingSpecial=" + isPlayingSpecialAnimation);
		TargetPosition = target;

		// If a special animation owns the position, do not start DOTween (it would fight the
		// caller's own transform drive).
		if (SpecialAnimationPinsPosition)
		{
			onComplete?.Invoke();
			return;
		}

		StartPositionTween(easeOverride, durationOverride, null, onComplete);
	}

	/// <summary>
	/// Set target position with an explicit ease, duration and Back-family bounce overshoot
	/// (the shop hover-lift rebound; feeds the DOTween SetEase(Ease, overshoot) overload),
	/// same override pattern as SetTargetScale.
	/// </summary>
	public void SetTargetPosition(Vector3 target, Ease easeOverride, float durationOverride, float overshootOverride, Action onComplete = null)
	{
		TestManager.Log("[CardPhysObjScript] SetTargetPosition card=" + name + " currentPos=" + transform.position + " newTarget=" + target + " isPlayingSpecial=" + isPlayingSpecialAnimation);
		TargetPosition = target;

		// If a special animation owns the position, do not start DOTween (it would fight the
		// caller's own transform drive).
		if (SpecialAnimationPinsPosition)
		{
			onComplete?.Invoke();
			return;
		}

		StartPositionTween(easeOverride, durationOverride, overshootOverride, onComplete);
	}

	/// <summary>
	/// Update target position without starting a DOTween.
	/// Used when deck count changes (e.g. AddPhysicalCardToDeck) to keep target positions
	/// correct for existing cards without pre-moving them before bury/stage animations.
	/// </summary>
	public void UpdateTargetPositionOnly(Vector3 target)
	{
		// Debug.Log("[CardPhysObjScript] UpdateTargetPositionOnly card=" + name + " currentPos=" + transform.position + " newTarget=" + target);
		TargetPosition = target;

		// VISUAL-FIX(2026-05-15): Cards pre-moved by UpdateTargetPositionOnly cause distance-zero tweens
		//   Cause:    Restarting tween for cards already in the deck pre-moves them to final position.
		//             Bury/stage animations then have no visible movement (distance=0).
		//   Affects:  CardPhysObjScript, UpdateTargetPositionOnly, AddPhysicalCardToDeck
		//   Regress:  Add a card to deck then trigger Bury/Stage; verify existing cards animate visibly
		//   Related:  RIFT_INSECT, BLACKSMITH, any Bury/Stage card
		bool isIncomingFlight = transform.position.y < -2f;
		if (isIncomingFlight && _positionTween != null && _positionTween.IsActive() && _positionTween.IsPlaying())
		{
			StartPositionTween();
		}
	}

	/// <summary>
	/// Set target scale (called by CombatUXManager), uses DOTween animation
	/// </summary>
	public void SetTargetScale(Vector3 target)
	{
		TargetScale = target;

		// If special animation is playing, do not start DOTween
		if (isPlayingSpecialAnimation) return;

		// Start DOTween scale animation
		StartScaleTween();
	}

	/// <summary>
	/// Set target scale with an explicit ease and duration (e.g. Ease.OutBack for
	/// overshoot spawn pop). Used by ShopUXManager for empty-slot spawn animation.
	/// </summary>
	public void SetTargetScale(Vector3 target, Ease easeOverride, float durationOverride, float delay = 0f)
	{
		TargetScale = target;

		// If special animation is playing, do not start DOTween
		if (isPlayingSpecialAnimation) return;

		// Start DOTween scale animation with overrides
		StartScaleTween(easeOverride, durationOverride, delay);
	}

	/// <summary>
	/// Set target local rotation (called by CombatUXManager), uses DOTween animation.
	/// </summary>
	public void SetTargetRotation(Quaternion target, Action onComplete = null)
	{
		TargetRotation = target;

		// If special animation is playing, do not start DOTween
		if (isPlayingSpecialAnimation)
		{
			onComplete?.Invoke();
			return;
		}

		// Start DOTween rotation animation
		StartRotationTween(onComplete);
	}

	/// <summary>
	/// Update target local rotation without starting a DOTween.
	/// </summary>
	public void UpdateTargetRotationOnly(Quaternion target)
	{
		TargetRotation = target;
	}

	// VISUAL-FIX(2026-10-02): the enlarged shop preview was occluded twice over — first by the
	//   top-bar chrome chips, then (after a first fix that raised a SortingGroup) by the
	//   card's OWN big shadow and shelf-pinned price button.
	//   Cause:    every shop sprite renders on the Default sorting layer at sortingOrder 0, so
	//             overlap is settled by camera distance — the Main Camera is orthographic at
	//             z -100 (smaller z = closer) and the chrome band root sits at z -98, closer
	//             than the preview (z -1). The SortingGroup beat the chrome BUT took over the
	//             subtree's internal sorting, which no longer matched the card's
	//             camera-distance z layout (big shadow local +0.25 behind the face, prints and
	//             status stickers negative in front): the riding shadow and the pinned tag
	//             floated ABOVE the preview face.
	//   Fix:      no SortingGroup — while enlarged, every Renderer under the card gets the
	//             SAME sortingOrder bump (ShopUXManager.enlargedSortingOrder, default 50),
	//             snapshotted and restored on drop. A uniform shift sorts the whole card
	//             above the chrome (order 0) while keeping the authored camera-distance
	//             layering intact inside it, so the shadow and the pinned tag fall back
	//             behind the face. (Renderer.sortingOrder covers both the SpriteRenderers
	//             and the MeshRenderers TMP drives for its text prints.)
	//   Affects:  ShopCardView enlarge preview (EnlargeCard / RestoreCard)
	//   Regress:  In the shop, enlarge a card (with and without prior wheel scroll): the
	//             preview draws over every chrome chip/button it overlaps; the card's own big
	//             shadow and pinned $6 tag stay BEHIND the face; desc/tags/status stickers
	//             stay on top; after restore everything sorts exactly like the shelf again;
	//             hover lift unchanged (no bump while not enlarged).
	//   Related:  ShopHudPage.prefab (chrome root z -98), ShopUXManager.enlargedSortingOrder
	private readonly Dictionary<Renderer, int> _enlargedOriginalOrders = new Dictionary<Renderer, int>();

	/// <summary>
	/// Raise (or restore) this card's whole renderer subtree above the world chrome band while
	/// the shop enlarge preview is up. The bump is applied uniformly so the card's internal
	/// camera-distance layering stays exactly as authored (a SortingGroup was tried first and
	/// reordered the subtree, floating the card's own shadow/price button above the face —
	/// see VISUAL-FIX(2026-10-02)).
	/// </summary>
	public void SetEnlargedSorting(bool enlarged, int sortingOrder = 0)
	{
		if (!enlarged)
		{
			RestoreEnlargedSorting();
			return;
		}

		RestoreEnlargedSorting(); // defensive: re-enlarge without a restore must not stack bumps
		foreach (var renderer in GetComponentsInChildren<Renderer>(true))
		{
			_enlargedOriginalOrders[renderer] = renderer.sortingOrder;
			renderer.sortingOrder += sortingOrder;
		}
	}

	private void RestoreEnlargedSorting()
	{
		if (_enlargedOriginalOrders.Count == 0) return;
		foreach (var pair in _enlargedOriginalOrders)
		{
			// Renderers destroyed mid-preview (reroll rebuild, phase teardown) read as null.
			if (pair.Key != null) pair.Key.sortingOrder = pair.Value;
		}
		_enlargedOriginalOrders.Clear();
	}

	/// <summary>
	/// Start position DOTween animation. easeOverride/durationOverride follow the
	/// SetTargetScale override pattern: explicit values are used verbatim (no combat scaling),
	/// defaults keep moveDuration/moveEase.
	/// </summary>
	private void StartPositionTween(Ease? easeOverride = null, float? durationOverride = null, float? overshootOverride = null, Action onComplete = null)
	{
		// If already animating and target is the same, do not restart
		if (_positionTween != null && _positionTween.IsActive() && _positionTween.IsPlaying())
		{
			// Debug.Log("[CardPhysObjScript] StartPositionTween KILLING existing tween card=" + name);
			_positionTween.Kill();
		}

		float scaledDuration = durationOverride.HasValue ? durationOverride.Value : GetCombatScaledDuration(moveDuration);
		TestManager.Log("[CardPhysObjScript] StartPositionTween START card=" + name + " from=" + transform.position + " to=" + TargetPosition + " duration=" + scaledDuration);
		// VISUAL-FIX(2026-09-11): record callback presence on the live tween and sample the
		//   reveal-z probe on landing. The re-clamp guard (CombatUXManager
		//   .TryReClampRevealZoneTargetZ) now defers only to callback-carrying tweens, so
		//   batch inserts keep the reveal card's z flight in the same frame/duration/ease
		//   batch as the deck shift instead of a full duration behind it; the landed probe
		//   sample closes the instrumentation blind spot. Full block at TryReClampRevealZoneTargetZ.
		_positionTweenHasCompletionCallback = onComplete != null;
		_positionTweenCompletionCallback = onComplete;
		var tween = transform.DOMove(TargetPosition, scaledDuration)
			.SetEase(easeOverride.HasValue ? easeOverride.Value : moveEase, overshootOverride ?? float.NaN)
			.SetUpdate(UpdateType.Normal, true)
			.OnComplete(() =>
			{
				_positionTweenHasCompletionCallback = false;
				_positionTweenCompletionCallback = null;
				NotifyRevealCardTweenLandedToCombatUX();
				onComplete?.Invoke();
			});
		_positionTween = tween;
	}

	/// <summary>
	/// Called when this card's position tween completes. If this is the reveal-zone card, ask
	/// CombatUXManager to sample the reveal-z violation probe: every static probe call site runs
	/// while the reveal tween may still be playing (a state the probe skips), so inversions that
	/// only existed at landed/rest states were never logged. Completion time passes the probe's
	/// IsPositionTweenPlaying guard (VISUAL-FIX 2026-09-11).
	/// </summary>
	private void NotifyRevealCardTweenLandedToCombatUX()
	{
		if (_combatUXManager != null && _combatUXManager.physicalCardInRevealZone == gameObject)
		{
			_combatUXManager.NotifyRevealCardPositionTweenLanded();
		}
	}

	/// <summary>
	/// Start scale DOTween animation
	/// </summary>
	private void StartScaleTween(Ease? easeOverride = null, float? durationOverride = null, float delay = 0f)
	{
		if (_scaleTween != null && _scaleTween.IsActive() && _scaleTween.IsPlaying())
		{
			_scaleTween.Kill();
		}

		float duration = durationOverride.HasValue ? durationOverride.Value : GetCombatScaledDuration(moveDuration);
		_scaleTween = transform.DOScale(TargetScale, duration)
			.SetEase(easeOverride.HasValue ? easeOverride.Value : moveEase)
			.SetDelay(delay)
			.SetUpdate(UpdateType.Normal, true);
	}

	/// <summary>
	/// Start rotation DOTween animation
	/// </summary>
	private void StartRotationTween(Action onComplete = null)
	{
		if (_rotationTween != null && _rotationTween.IsActive() && _rotationTween.IsPlaying())
		{
			_rotationTween.Kill();
		}

		float scaledDuration = GetCombatScaledDuration(rotationDuration);
		Vector3 targetEuler = TargetRotation.eulerAngles;
		Tweener tween;
		if (useLocalRotation)
		{
			tween = transform.DOLocalRotate(targetEuler, scaledDuration)
				.SetEase(rotationEase)
				.SetUpdate(UpdateType.Normal, true);
		}
		else
		{
			tween = transform.DORotate(targetEuler, scaledDuration)
				.SetEase(rotationEase)
				.SetUpdate(UpdateType.Normal, true);
		}

		if (onComplete != null)
		{
			tween.OnComplete(() => onComplete.Invoke());
		}
		_rotationTween = tween;
	}

	/// <summary>
	/// Returns the combat-scaled duration if the current phase is Combat, otherwise the base duration.
	/// Used to keep Shop card animations unaffected by the global combat speed scaler.
	/// </summary>
	private float GetCombatScaledDuration(float baseDuration)
	{
		bool isCombat = currentGamePhaseRef != null && currentGamePhaseRef.Value() == EnumStorage.GamePhase.Combat;
		return isCombat ? CombatAnimationSpeed.ScaleDuration(baseDuration) : baseDuration;
	}

	/// <summary>
	/// Set position immediately (no animation)
	/// </summary>
	public void SetPositionImmediate(Vector3 position)
	{
		// Debug.Log("[CardPhysObjScript] SetPositionImmediate card=" + name + " pos=" + position);
		// Stop ongoing DOTween position animation
		if (_positionTween != null && _positionTween.IsActive())
		{
			_positionTween.Kill();
			_positionTween = null;
		}

		TargetPosition = position;
		transform.position = position;
	}

	/// <summary>
	/// Set scale immediately (no animation)
	/// </summary>
	public void SetScaleImmediate(Vector3 scale)
	{
		// Stop ongoing DOTween scale animation
		if (_scaleTween != null && _scaleTween.IsActive())
		{
			_scaleTween.Kill();
			_scaleTween = null;
		}

		TargetScale = scale;
		transform.localScale = scale;
	}

	/// <summary>
	/// Set local rotation immediately (no animation)
	/// </summary>
	public void SetRotationImmediate(Quaternion rotation)
	{
		// Stop ongoing DOTween rotation animation
		if (_rotationTween != null && _rotationTween.IsActive())
		{
			_rotationTween.Kill();
			_rotationTween = null;
		}

		TargetRotation = rotation;
		transform.localRotation = rotation;
	}

	#region Face Down / Flip

	/// <summary>
	/// Builds the FlipRoot container and the placeholder card back at runtime (no prefab edits).
	/// Flip tweens act only on FlipRoot.localScale.x so they never fight the root transform
	/// tweens owned by deck layout / move animations. FlipRoot is parented next to the face
	/// elements (under the shaker child) so card shakes still apply to the face content.
	/// </summary>
	private void BuildFlipRoot()
	{
		if (cardFace == null) return; // e.g. StartCardParent historically, EmptyCardSpaceParent: flip machinery skipped
		// Colors are palette-driven since 2026-08-17 (GameColorPalette statics, no serialized
		// ColorSO fields); the old null-color guard (VISUAL-FIX 2026-07-24) is obsolete.

		var faces = new System.Collections.Generic.List<Transform>();
		if (cardFace != null) faces.Add(cardFace.transform);
		if (cardImg != null) faces.Add(cardImg.transform);
		if (cardNamePrint != null) faces.Add(cardNamePrint.transform);
		if (cardDescPrint != null) faces.Add(cardDescPrint.transform);
		if (cardCostPrint != null) faces.Add(cardCostPrint.transform);
		if (cardRarityPrint != null) faces.Add(cardRarityPrint.transform);
		if (cardTagPrint != null) faces.Add(cardTagPrint.transform);
		if (cardStatusEffectPrint != null) faces.Add(cardStatusEffectPrint.transform);
		if (cardAttackPrint != null) faces.Add(cardAttackPrint.transform);
		if (cardDivider != null) faces.Add(cardDivider.transform);

		var flipRootGo = new GameObject("FlipRoot");
		_flipRoot = flipRootGo.transform;
		_flipRoot.SetParent(cardFace.transform.parent, false);
		var faceParent = cardFace.transform.parent; // capture before reparenting (it becomes _flipRoot below)
		foreach (var t in faces)
		{
			// worldPositionStays: true keeps the exact current pose regardless of parent depth
			t.SetParent(_flipRoot, true);
		}
		_faceElements = faces.ToArray();

		// Shadows squash with the flip but are NOT part of the face visibility toggle:
		// the card back keeps its silhouette/drop shadow when face-down.
		var bigShadow = faceParent.Find("PhysicalCardBigShadow");
		if (bigShadow != null)
		{
			bigShadow.SetParent(_flipRoot, true);
			// Float Stack layout: CombatUXManager drives this shadow to the deck anchor
			// while this card is revealed; auto-wire the reference here (prefab untouched).
			if (bigShadowRenderer == null)
				bigShadowRenderer = bigShadow.GetComponent<SpriteRenderer>();
		}
		var rimShadow = faceParent.Find("PhysicalCardShadow");
		if (rimShadow != null) rimShadow.SetParent(_flipRoot, true);

		// Placeholder back: same sprite as the face with a neutral tint. Real back art can
		// replace this later without touching code.
		// VISUAL-FIX(2026-07-20): Card back renders tiny / effectively invisible
		//   Cause:    CardBack was created via AddComponent<SpriteRenderer> with default
		//             drawMode=Simple. The face uses Sliced drawMode with explicit size
		//             (6.4 x 9.2); the sprite is 256px at 256 PPU (1 unit native), so the
		//             back rendered at ~0.4 units and the deck looked like bare shadows.
		//   Affects:  CardPhysObjScript, BuildFlipRoot
		//   Regress:  Cover any card; the back must render at the same size as the face
		//             (drawMode/size/sharedMaterial are copied from cardFace).
		//   Related:  plan-card-flip-face-down-2026-07-20
		var backGo = new GameObject("CardBack");
		_cardBackRenderer = backGo.AddComponent<SpriteRenderer>();
		_cardBackRenderer.sprite = cardFace.sprite;
		_cardBackRenderer.color = GameColorPalette.OwnerCardColor;
		_cardBackRenderer.sortingLayerID = cardFace.sortingLayerID;
		_cardBackRenderer.sortingOrder = cardFace.sortingOrder;
		_cardBackRenderer.drawMode = cardFace.drawMode;
		if (cardFace.drawMode == SpriteDrawMode.Sliced)
		{
			_cardBackRenderer.size = cardFace.size;
		}
		_cardBackRenderer.sharedMaterial = cardFace.sharedMaterial;
		var backTransform = _cardBackRenderer.transform;
		backTransform.SetParent(_flipRoot, false);
		backTransform.localPosition = cardFace.transform.localPosition;
		backTransform.localRotation = cardFace.transform.localRotation;
		backTransform.localScale = cardFace.transform.localScale;
		backGo.SetActive(false);

		// Attack attribute print (bottom-right corner placeholder; real UI comes later).
		// Created at runtime so no prefab edits are needed; joins the flip faces.
		if (cardAttackPrint == null && cardDescPrint != null && cardFace != null)
		{
			var attackGo = new GameObject("AttackPrint");
			cardAttackPrint = attackGo.AddComponent<TextMeshPro>();
			cardAttackPrint.font = cardDescPrint.font;
			cardAttackPrint.fontSize = cardDescPrint.fontSize * 1.5f;
			cardAttackPrint.fontStyle = FontStyles.Bold;
			cardAttackPrint.alignment = TextAlignmentOptions.Center;
			cardAttackPrint.enableWordWrapping = false;
			var attackTransform = attackGo.transform;
			attackTransform.SetParent(_flipRoot, false);
			Vector3 faceCenter = cardFace.transform.localPosition;
			attackTransform.localPosition = new Vector3(
				faceCenter.x + cardFace.size.x * 0.5f - 0.55f,
				faceCenter.y - cardFace.size.y * 0.5f + 0.55f,
				-0.02f);
			faces.Add(attackTransform);
		}
	}

	#region Big Shadow drive (Float Stack layout)

	[Header("Big Shadow (Float Stack layout)")]
	[Tooltip("PhysicalCardBigShadow renderer. Auto-wired by name in BuildFlipRoot when left empty; CombatUXManager drives it to the deck anchor while this card is revealed in Float Stack mode.")]
	public SpriteRenderer bigShadowRenderer;

	private bool _bigShadowDriven;
	private bool _bigShadowSuppressed;
	private Vector3 _bigShadowHomeLocalPos;
	private Vector3 _bigShadowHomeLocalScale;
	private Quaternion _bigShadowHomeLocalRot;
	private float _bigShadowHomeAlpha;
	private BigShadowFollower _bigShadowFollower;

	public bool IsBigShadowDriven => _bigShadowDriven;

	/// <summary>
	/// Float Stack mode suppresses deck cards' big shadows (only the revealed card keeps
	/// one, driven to the deck anchor). Idempotent; never touches a driven shadow.
	/// </summary>
	public void SetBigShadowSuppressed(bool suppressed)
	{
		_bigShadowSuppressed = suppressed;
		if (_bigShadowDriven) return;
		if (bigShadowRenderer != null && bigShadowRenderer.gameObject.activeSelf == suppressed)
			bigShadowRenderer.gameObject.SetActive(!suppressed);
	}

	/// <summary>
	/// Begin driving the big shadow to an external anchor pose: re-parents to anchorParent
	/// keeping the current world pose (the in-deck follow pose), fades in over the first 40%
	/// of moveDuration, and attaches/inits a BigShadowFollower that tracks the revealed card's
	/// live pose every frame (plan-float-stack-shadow-follow-2026-08-16 §2). baseScale is the
	/// caller's target card world scale (reveal-card rest scale); the follower renders the
	/// shadow at the card's live scale times its own baked local scale, and keeps the rest
	/// offset proportional to the live/rest scale ratio.
	/// </summary>
	// VISUAL-FIX(2026-08-16): Float Stack big shadow grows on every play-mode Inspector edit.
	//   Cause:    targetLocalScale was t.localScale * scaleMultiplier, capturing the card's
	//             LIVE scale after SetParent(anchor, true). The first drive runs at reveal
	//             entry while the card still sits at deck-pose scale (correct), but the
	//             OnValidate re-drive captures the card's settled reveal scale
	//             (deckSize * revealScale * globalScale), compounding the revealScale factor
	//             per edit; large decks (globalScale < 1) also rendered the shadow smaller
	//             than the reveal card (an extra * globalScale).
	//   Affects:  CombatUXManager.TryDriveRevealBigShadow / OnValidate (Float Stack mode)
	//   Regress:  Float Stack mode: reveal a card, then in play mode drag floatStackShadowOffset
	//             or floatStackRevealScale — the shadow only moves / tracks the reveal card size
	//             and never grows; large decks keep the shadow equal to the reveal card; the
	//             next reveal and the return-flight fade (2026-08-15) stay unchanged.
	public void DriveBigShadowToPose(Transform anchorParent, Vector3 targetLocalPos, Vector3 baseScale, float targetAlpha, Vector3 followOffsetWorld, bool followRotation, Vector3 liftOffsetWorld)
	{
		if (bigShadowRenderer == null || anchorParent == null) return;
		if (_bigShadowDriven) RestoreBigShadowFromDrive(true);
		_bigShadowDriven = true;
		var t = bigShadowRenderer.transform;
		_bigShadowHomeLocalPos = t.localPosition;
		_bigShadowHomeLocalScale = t.localScale;
		_bigShadowHomeLocalRot = t.localRotation;
		_bigShadowHomeAlpha = bigShadowRenderer.color.a;
		t.SetParent(anchorParent, true); // keeps the in-deck world pose
		bigShadowRenderer.gameObject.SetActive(true);
		var startColor = bigShadowRenderer.color;
		startColor.a = 0f;
		bigShadowRenderer.color = startColor;
		float duration = GetCombatScaledDuration(moveDuration);
		// Follow-mode drive: the follower applies the slot-0 home pose (targetLocalPos.z = the
		// pinned front-gap z) plus the card's live offset every frame. Enable/disable (never
		// destroy + re-add): a same-frame release+drive (OnValidate re-drive) would otherwise
		// re-Init a component that is already marked for destruction.
		if (_bigShadowFollower == null)
			_bigShadowFollower = bigShadowRenderer.GetComponent<BigShadowFollower>();
		if (_bigShadowFollower == null)
			_bigShadowFollower = bigShadowRenderer.gameObject.AddComponent<BigShadowFollower>();
		// Stable size base: baseScale (reveal-card rest world scale) + the shadow's baked home
		// scale, captured at drive start — not t.localScale, which varies with the card's live
		// (possibly mid-flight) scale, so re-drives would compound the revealScale factor.
		_bigShadowFollower.Init(transform, _flipRoot, anchorParent, followOffsetWorld, baseScale, _bigShadowHomeLocalScale, targetLocalPos.z, followRotation, liftOffsetWorld, duration, moveEase);
		bigShadowRenderer.DOFade(targetAlpha, duration * 0.4f).SetUpdate(UpdateType.Normal, true);
	}

	/// <summary>
	/// Stop driving the big shadow: fade out, then re-parent back to the card and restore
	/// the recorded home pose. instant = true skips the fade and restores immediately.
	/// The follower stays ENABLED during the fade so the shadow keeps tracking the return
	/// arc while fading out; it is only disabled inside the restore callback.
	/// </summary>
	public void RestoreBigShadowFromDrive(bool instant)
	{
		if (!_bigShadowDriven || bigShadowRenderer == null) return;
		_bigShadowDriven = false;
		var t = bigShadowRenderer.transform;
		t.DOKill();
		bigShadowRenderer.DOKill();
		System.Action restore = () =>
		{
			if (this == null || bigShadowRenderer == null) return; // card destroyed mid-fade
			// Disable (not destroy) the follower BEFORE the re-parent: a same-frame
			// release+drive (OnValidate re-drive) re-Inits this same component, and a live
			// follower would otherwise overwrite the restored home pose on its next LateUpdate.
			// If the card is destroyed mid-drive, the follower self-destructs the whole shadow
			// GameObject, so no orphan cleanup is needed here.
			if (_bigShadowFollower != null) _bigShadowFollower.enabled = false;
			t.SetParent(_flipRoot != null ? _flipRoot : transform, false);
			t.localPosition = _bigShadowHomeLocalPos;
			t.localScale = _bigShadowHomeLocalScale;
			t.localRotation = _bigShadowHomeLocalRot;
			var c = bigShadowRenderer.color;
			c.a = _bigShadowHomeAlpha;
			bigShadowRenderer.color = c;
			bigShadowRenderer.gameObject.SetActive(!_bigShadowSuppressed);
		};
		if (instant)
		{
			restore();
		}
		else
		{
			bigShadowRenderer.DOFade(0f, GetCombatScaledDuration(0.25f)).SetUpdate(UpdateType.Normal, true).OnComplete(() => restore());
		}
	}

	/// <summary>
	/// Lift hook for AttackAnimationManager (wind-up/return) and RecorderAnimationPlayer
	/// (emphasize pulse): ramps the driven big shadow's anti-light lift offset
	/// (0 = rest, 1 = fully lifted). No-op unless the shadow is currently driven.
	/// </summary>
	public void SetBigShadowLift(float target, float duration)
	{
		if (!_bigShadowDriven || _bigShadowFollower == null) return;
		_bigShadowFollower.SetLift(target, duration);
	}

	#endregion
	
	/// <summary>
	/// Flip the card face-up / face-down with a 2D squash flip on FlipRoot.
	/// Rules: a card that was ever revealed is never covered again (cover calls are skipped);
	/// the Start Card never covers either (it has no hidden info and spawns face-up);
	/// the shuffle rule bypasses this via force=true plus ClearRevealedMemory().
	/// </summary>
	/// <param name="faceUp">True = show face, false = show back.</param>
	/// <param name="animated">True = squash flip tween; false = instant swap.</param>
	/// <param name="force">Bypass the everRevealed cover guard (shuffle rule only).</param>
	public void SetFaceUp(bool faceUp, bool animated, bool force = false, System.Action onComplete = null)
	{
		if (isFaceUp == faceUp)
		{
			onComplete?.Invoke();
			return;
		}
		// VISUAL-FIX(2026-08-02): Start Card silently became face-down, then hover pop-up stopped working
		//   Cause:    The Start Card spawns face-up WITHOUT a flip, so the early-return above
		//             (isFaceUp == faceUp) means everRevealed is never set for it. The never-cover
		//             guard only checked everRevealed, so the first cover trigger after spawn
		//             (hover SlotInCard, MoveCardWithAnimation ToBottom/ToIndex/ToTop,
		//             MoveRevealedCardToBottom) covered the Start Card, and the face-down hover
		//             gate (OnMouseEnter, Rule 1) then blocked its pop-up intermittently.
		//             Design rule: the Start Card has no hidden info and must always keep its
		//             face (InstantiateAllPhysicalCards spawn, shuffle skip) — so cover calls on
		//             it are now skipped outright (force still wins, consistent with everRevealed).
		//   Affects:  CardPhysObjScript.SetFaceUp (all cover paths), CardPhysObjScript hover
		//   Regress:  In Combat, hover-pop the Start Card and let it slot back in; also move it
		//             via Bury/Stage/Delay: it must stay face-up after every move and remain
		//             hover-poppable. Other cards' cover / never-cover behavior unchanged.
		// Revealed cards never cover again (hard rule; shuffle bypasses via force).
		if (!faceUp && !force && (everRevealed || isPhysicalStartCard))
		{
			onComplete?.Invoke();
			return;
		}

		isFaceUp = faceUp;
		if (faceUp) everRevealed = true;

		if (_flipRoot == null)
		{
			onComplete?.Invoke();
			return;
		}

		KillFlipTween();
		if (!animated)
		{
			ApplyFaceVisibility();
			onComplete?.Invoke();
			return;
		}

		float halfDuration = GetCombatScaledDuration(flipDuration * 0.5f);
		Sequence flipSeq = DOTween.Sequence();
		flipSeq.Append(_flipRoot.DOScaleX(0f, halfDuration).SetEase(Ease.InQuad));
		flipSeq.AppendCallback(() => ApplyFaceVisibility());
		flipSeq.Append(_flipRoot.DOScaleX(1f, halfDuration).SetEase(Ease.OutQuad));
		flipSeq.SetUpdate(UpdateType.Normal, true);
		flipSeq.OnComplete(() =>
		{
			_flipTween = null;
			onComplete?.Invoke();
		});
		_flipTween = flipSeq;
	}

	/// <summary>
	/// Clear the "was revealed" memory. Called by the shuffle force-cover rule so a
	/// shuffled card counts as fresh hidden information again.
	/// </summary>
	public void ClearRevealedMemory()
	{
		everRevealed = false;
	}

	private void ApplyFaceVisibility()
	{
		if (_faceElements != null)
		{
			for (int i = 0; i < _faceElements.Length; i++)
			{
				if (_faceElements[i] != null) _faceElements[i].gameObject.SetActive(isFaceUp);
			}
		}
		if (_cardBackRenderer != null)
		{
			_cardBackRenderer.gameObject.SetActive(!isFaceUp);
			// VISUAL-FIX(2026-10-05): non-owner card backs rendered one wrong frame at spawn/flip
			//   Cause:    The runtime-created CardBack initializes to GameColorPalette.OwnerCardColor
			//             (GreyWhite/white, BuildFlipRoot) and the ownership tint ran ONLY in Update's
			//             per-frame ApplyBackColor — a card that spawns face-down (entrance clone,
			//             landing-swap physical) rendered the OWNER-white back for 1+ frames before
			//             the first Update repainted it. Owner cards show no flash (initial == final
			//             color), so only ENEMY / Start-Card backs visibly flashed white (user GIF
			//             2026-10-05: white back behind the revealed Start Card; 70ms GIF frames
			//             stretch one game frame to ~two).
			//   Affects:  CardPhysObjScript.ApplyFaceVisibility (immediate ResolveBackTintColor when
			//             the back becomes visible) — covers the instant SetFaceUp spawn path, the
			//             animated flip's pinch callback and every future face-down spawn path.
			//   Regress:  Any card turning face-down shows its final ownership back color in the
			//             SAME frame it becomes visible — no white flash on enemy/start backs at
			//             entrance or landing swap; the per-frame ApplyBackColor is unchanged.
			//   Related:  plan-transition-entrance-and-shadow-audit-2026-10-04 Part D verification,
			//             RegressionChecklist row 152
			if (!isFaceUp)
			{
				Color backTint = ResolveBackTintColor();
				_backColorWritten = backTint;
				_cardBackRenderer.color = backTint;
			}
		}
	}

	/// <summary>
	/// Tint the card back by ownership (mirrors the ownership check in ApplyColor).
	/// Called every frame while face-down so ownership changes (HeartChanged) show up on the back;
	/// the write itself is skipped while the resolved tint is unchanged.
	/// </summary>
	private void ApplyBackColor()
	{
		if (_cardBackRenderer == null) return;
		Color backTint = ResolveBackTintColor();
		if (backTint == _backColorWritten) return;
		_backColorWritten = backTint;
		_cardBackRenderer.color = backTint;
	}

	/// <summary>
	/// Ownership back tint (the exact predicate ApplyBackColor paints by). Split out so the
	/// moment the back becomes VISIBLE it can be tinted in the same frame — see the
	/// VISUAL-FIX(2026-10-05) block in ApplyFaceVisibility.
	/// </summary>
	private Color ResolveBackTintColor()
	{
		if (isPhysicalStartCard)
		{
			return GameColorPalette.StartCardColor;
		}
		if (cardImRepresenting == null || cardImRepresenting.myStatusRef == null
			|| cardImRepresenting.myStatusRef == CombatManager.Me?.ownerPlayerStatusRef)
		{
			return GameColorPalette.OwnerCardColor;
		}
		return GameColorPalette.OpponentCardColor;
	}

	/// <summary>
	/// Kill the flip tween. NOT part of KillTweens() on purpose: CombatCardView calls
	/// KillTweens() every frame during special animations, which would freeze a flip
	/// mid-squash. The flip tween lives on FlipRoot and is managed by SetFaceUp only.
	/// </summary>
	private void KillFlipTween()
	{
		if (_flipTween != null && _flipTween.IsActive())
		{
			_flipTween.Kill();
		}
		_flipTween = null;
		if (_flipRoot != null)
		{
			_flipRoot.localScale = Vector3.one;
		}
	}

	#endregion

	#region Special Animation

	/// <summary>
	/// Stop special animation (used for combat phase switch or interrupt during shuffle)
	/// </summary>
	public void StopSpecialAnimation()
	{
		if (isPlayingSpecialAnimation)
		{
			TestManager.Log("[CardPhysObjScript][ReturnYDiag] StopSpecialAnimation card=" + name + " pos=" + transform.position + " target=" + TargetPosition);
			isPlayingSpecialAnimation = false;
		}
		// VISUAL-FIX(2026-09-12): no special animation is playing any more, so nothing owns the
		// position — restore the default so the next isPlayingSpecialAnimation=true site starts
		// from a defined state.
		specialAnimationDrivesPosition = true;
		isPendingSlotIn = false;
	}

	#endregion

	/// <summary>
	/// Kill active DOTween tweens for position, scale and rotation.
	/// Called by CombatCardView when special animation is playing.
	/// </summary>
	public void KillTweens()
	{
		_positionTween?.Kill();
		_scaleTween?.Kill();
		_rotationTween?.Kill();
		_positionTween = null;
		_scaleTween = null;
		_rotationTween = null;
		_positionTweenHasCompletionCallback = false;
		_positionTweenCompletionCallback = null;
	}

	/// <summary>
	/// VISUAL-FIX(2026-09-12): the scale/rotation half of <see cref="KillTweens"/>, for a
	/// scale-only special animation (the emphasize pulse). The pulse drives transform.localScale
	/// itself, so a live _scaleTween must die, but the card's POSITION stays free: killing the
	/// position tween every frame pinned the reveal card in place while the deck cards shifted
	/// forward, and the deck front card crossed in front of it (the reported transient cover).
	/// </summary>
	public void KillScaleAndRotationTweens()
	{
		_scaleTween?.Kill();
		_rotationTween?.Kill();
		_scaleTween = null;
		_rotationTween = null;
	}

	/// <summary>
	/// Re-drive the transform toward TargetPosition after a special animation's direct drive
	/// ended. CombatCardView calls KillTweens() every frame while isPlayingSpecialAnimation is
	/// true, which abandons any in-flight position tween midway — a reveal-zone card interrupted
	/// during its re-clamp flight froze permanently between deck slots (correct TargetPosition,
	/// dead tween, z behind the deck front card). The special-animation falling edge calls this
	/// so the card glides home to the authoritative target instead of resting wherever the
	/// interruption caught it (VISUAL-FIX 2026-09-11, see CombatCardView.UpdateMotion).
	/// </summary>
	public void ReconvergeToTargetPosition()
	{
		if (IsPositionTweenPlaying) return;
		if ((transform.position - TargetPosition).sqrMagnitude < 0.0001f) return;
		// [ReturnYDiag] logs who re-drove the card and from where (falling edge after a kill)
		TestManager.Log("[CardPhysObjScript][ReturnYDiag] Reconverge card=" + name + " pos=" + transform.position + " -> target=" + TargetPosition);
		StartPositionTween();
	}

	/// <summary>
	/// Fast-forward an in-flight callback-less position tween to its target (callbacks skipped).
	/// Special-animation starters capture the transform as their pop-up base and restore point;
	/// capturing a mid-flight pose (e.g. a reveal-zone card interrupted during its re-clamp
	/// chase) parked the card BEHIND the deck front card for the whole pop-up + slot-in — the
	/// transient cover left after the permanent-freeze fix. Callback-carrying tweens (reveal
	/// entry) are left alone: completing them early would move their input unblock ahead of
	/// schedule (VISUAL-FIX 2026-09-11, see CombatCardView.UpdateMotion).
	/// </summary>
	public void CompleteInFlightPositionTween()
	{
		if (!IsPositionTweenPlaying) return;
		if (PositionTweenHasCompletionCallback) return;
		_positionTween.Complete(false);
		_positionTween = null;
		_positionTweenHasCompletionCallback = false;
	}

	private void ApplyColor()
	{
		// Start Card has no cardImRepresenting and no ownership; its color/text come from
		// the dedicated start-card palette slots.
		if (!isPhysicalStartCard && cardImRepresenting == null)
		{
			// Shop empty-slot placeholders keep their baked prefab colors.
			return;
		}

		// Determine base color (single source: GameColorPalette)
		Color baseFaceColor;
		bool isOwner = true;

		if (isPhysicalStartCard)
		{
			baseFaceColor = GameColorPalette.StartCardColor;
		}
		else if (cardImRepresenting.myStatusRef == null)
		{
			baseFaceColor = GameColorPalette.OwnerCardColor;
		}
		else if (cardImRepresenting.myStatusRef != CombatManager.Me?.ownerPlayerStatusRef)
		{
			baseFaceColor = GameColorPalette.OpponentCardColor;
			isOwner = false;
		}
		else
		{
			baseFaceColor = GameColorPalette.OwnerCardColor;
		}

		// Update card face art based on ownership.
		// Per-card art (CardScript on cardImRepresenting, v13) wins; the shared physical-card
		// template sprites stay as the fallback for cards without their own art.
		if (cardImg != null)
		{
			Sprite targetSprite = null;
			if (cardImRepresenting != null)
				targetSprite = isOwner ? cardImRepresenting.ownerCardFaceSprite : cardImRepresenting.opponentCardFaceSprite;
			if (targetSprite == null)
				targetSprite = isOwner ? ownerCardFaceSprite : opponentCardFaceSprite;
			if (targetSprite != null && !ReferenceEquals(cardImg.sprite, targetSprite))
			{
				cardImg.sprite = targetSprite;
			}
		}

		// Calculate target tint intensity
		float targetIntensity = (_currentTintState != TintState.None) ? 1f : 0f;

		// Smoothly transition to target intensity, then snap to the endpoint once close: an
		// asymptotic Mathf.Lerp never reaches the target, so the applied color kept changing by
		// tiny amounts on every frame for the whole tint duration — each change re-dirtied all
		// eight TMP texts (SetVerticesDirty). Snapping restores an exact steady state.
		_currentTintIntensity = Mathf.Lerp(_currentTintIntensity, targetIntensity, Time.deltaTime * tintTransitionSpeed);
		if (Mathf.Abs(_currentTintIntensity - targetIntensity) < 0.01f) _currentTintIntensity = targetIntensity;

		// Apply Tint
		Color finalFaceColor = baseFaceColor;

		if (_currentTintIntensity > 0.01f)
		{
			Color tintColor;
			float intensity;

			switch (_currentTintState)
			{
				case TintState.Infected:
					tintColor = GameColorPalette.InfectedTintColor;
					intensity = infectedTintIntensity;
					break;
				case TintState.Power:
					tintColor = GameColorPalette.PowerTintColor;
					intensity = powerTintIntensity;
					break;
				default:
					tintColor = Color.white;
					intensity = 0f;
					break;
			}

			float appliedIntensity = intensity * _currentTintIntensity;
			finalFaceColor = Color.Lerp(baseFaceColor, baseFaceColor * tintColor, appliedIntensity);
		}

		// UI kit §04: unaffordable shop cards render the disabled face token (dim, shadowless).
		if (_faceDimmed) finalFaceColor = GameColorPalette.CardFaceDimColor;

		if (finalFaceColor != _faceColorWritten)
		{
			_faceColorWritten = finalFaceColor;
			cardFace.color = finalFaceColor;
		}

		// Apply text color based on ownership. One cached write for the whole text block: every
		// print shares the same color, so skipping it also skips eight TMP property sets.
		Color textColor = isPhysicalStartCard ? GameColorPalette.StartCardTextColor
			: isOwner ? GameColorPalette.OwnerTextColor : GameColorPalette.OpponentTextColor;
		if (_faceDimmed) textColor = GameColorPalette.CardTextSoftColor;
		if (textColor != _textColorWritten)
		{
			_textColorWritten = textColor;
			if (cardNamePrint != null) cardNamePrint.color = textColor;
			if (cardDescPrint != null) cardDescPrint.color = textColor;
			if (cardCostPrint != null) cardCostPrint.color = textColor;
			if (cardTagPrint != null) cardTagPrint.color = textColor;
			if (cardRarityPrint != null) cardRarityPrint.color = textColor;
			if (cardStatusEffectPrint != null) cardStatusEffectPrint.color = textColor;
			if (cardAttackPrint != null) cardAttackPrint.color = textColor;
			// Divider follows the text color at 65% opacity (card template v1.1, demo .card-divider)
			if (cardDivider != null) { Color dc = textColor; dc.a = 0.65f; cardDivider.color = dc; }
		}
	}

	/// <summary>
	/// Shop-only disabled look (UI kit §04): dim face + soft text while the card is
	/// unaffordable. Reset by ShopCardView whenever the price stops showing.
	/// </summary>
	public void SetFaceDimmed(bool dimmed)
	{
		_faceDimmed = dimmed;
	}

	/// <summary>
	/// Trigger Tint effect (called when card gains StatusEffect)
	/// </summary>
	public void TriggerTint(TintState state)
	{
		_currentTintState = state;
		_tintTimer = tintDuration;
		// Reset tint intensity to fade in smoothly from 0
		_currentTintIntensity = 0f;
	}

	/// <summary>
	/// Trigger corresponding Tint based on StatusEffect type
	/// </summary>
	public void TriggerTintForStatusEffect(EnumStorage.StatusEffect effect)
	{
		switch (effect)
		{
			case EnumStorage.StatusEffect.Infected:
				TriggerTint(TintState.Infected);
				break;
			case EnumStorage.StatusEffect.Power:
				TriggerTint(TintState.Power);
				break;
		}
	}

	/// <summary>
	/// Clear Tint (restore to None state)
	/// </summary>
	public void ClearTint()
	{
		_currentTintState = TintState.None;
		_tintTimer = 0f;
	}

	/// <summary>
	/// Update Tint timer
	/// </summary>
	private void UpdateTintTimer()
	{
		if (_tintTimer > 0f)
		{
			_tintTimer -= Time.deltaTime;
			if (_tintTimer <= 0f)
			{
				ClearTint();
			}
		}
	}

	/// <summary>
	/// Start card shake
	/// </summary>
	public void StartCardShake()
	{
		if (cardShaker == null || cardShakePreset == null || _isShaking) return;

		_currentShakeInstance = cardShaker.Shake(cardShakePreset);
		_isShaking = true;
	}

	/// <summary>
	/// Stop card shake
	/// </summary>
	public void StopCardShake()
	{
		if (!_isShaking || _currentShakeInstance == null) return;

		// Stop shake, use preset fadeOut time
		_currentShakeInstance.Stop(cardShakePreset.FadeOut, true);
		_isShaking = false;
		_currentShakeInstance = null;
	}

	/// <summary>
	/// Play a simple left-right shake using DOTween (no MilkShake).
	/// Sequence: center -> left -> right -> center.
	/// </summary>
	public void PlayCustomShake(Action onComplete = null)
	{
		if (_shakeTween != null && _shakeTween.IsActive() && _shakeTween.IsPlaying()) return;

		_shakeTween?.Kill();

		float shakeHalfDuration = GetCombatScaledDuration(customShakeHalfDuration);
		var seq = DOTween.Sequence();
		seq.Append(transform.DOLocalRotate(new Vector3(0, 0, customShakeAngle), shakeHalfDuration).SetEase(Ease.OutQuad));
		seq.Append(transform.DOLocalRotate(new Vector3(0, 0, -customShakeAngle), shakeHalfDuration * 2f).SetEase(Ease.InOutQuad));
		seq.Append(transform.DOLocalRotate(Vector3.zero, shakeHalfDuration).SetEase(Ease.OutQuad));
		if (onComplete != null)
			seq.OnComplete(() => onComplete());
		_shakeTween = seq;
	}

	#region Hover Tag Tooltip

	[Header("HOVER")]
	[Tooltip("Delay before the tag tooltip appears (seconds). Not scaled by combat animation speed.")]
	public float hoverDelay = 0.2f;

	/// <summary>
	/// Static hover owner: only the frontmost card under the cursor reacts. Unity fires
	/// OnMouseEnter for every collider under the cursor, so overlapping cascade cards
	/// arbitrate here: owner = strictly smaller world z (deck front has the smallest z).
	/// </summary>
	private static CardPhysObjScript _currentHoverOwner;

	/// <summary>
	/// While true, hover is suspended (shuffle window): OnMouseEnter does not arm pending
	/// hovers and UpdatePendingHover waits. VISUAL-FIX(2026-08-16): a face-up card sweeping
	/// under a stationary cursor during the shuffle flight armed _hoverPending, which resumed
	/// after the shuffle and popped the card up without the player hovering it.
	/// </summary>
	private static bool hoverSuspended;

	[RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
	private static void ResetHoverSuspensionStatics()
	{
		// Editor play sessions can skip domain reload, so statics persist between sessions;
		// a stale suspension would silently disable combat hover.
		hoverSuspended = false;
	}

	private bool _hoverActive;
	private bool _hoverPoppedUp;
	private bool _hoverPending;
	private bool _savedAutoRevealValid;
	private bool _savedAutoReveal;
	private float _hoverTooltipTimer = -1f;
	private float _hoverPopUpTimer = -1f;

	// VISUAL-FIX(2026-08-16): After a shuffle, the Start Card (the only card that stays
	//   face-up) popped up on its own.
	//   Cause:    During the shuffle flight face-up cards sweep under a stationary cursor;
	//             OnMouseEnter's blocked-state branch (isPlayingEffectAnimations / input
	//             block) queued the hover (_hoverPending) instead of skipping it. When the
	//             shuffle ended and the gates opened, UpdatePendingHover resumed the stale
	//             pending on the Start Card (it landed under the cursor, face-up) and popped
	//             it up with no new cursor interaction. Deck cards self-cleared via the
	//             face-down cover; the shuffle path itself never touched hover state.
	//   Affects:  PlayStartCardShuffleAnimation (shuffle suspend/resume), OnMouseEnter,
	//             UpdatePendingHover, RuntimeInitialize static reset
	//   Regress:  Park the cursor over the deck during the Start Card shuffle (or overtime
	//             re-shuffle) and keep it still: no card pops up after the shuffle; moving
	//             the cursor onto the face-up Start Card afterwards pops it up normally.
	/// <summary>
	/// Shuffle boundary hover reset: end the active hover, clear every combat card's pending
	/// hover, and suspend/unsuspend hover arming while the shuffle animation plays. The
	/// shuffle re-arranges every card under the cursor, so any pre-shuffle hover state is
	/// stale; arming new pending hovers mid-flight would pop cards up without a real hover.
	/// </summary>
	public static void ResetAllCombatHovers(bool suspend)
	{
		hoverSuspended = suspend;
		if (_currentHoverOwner != null)
			_currentHoverOwner.EndHover("shuffle reset");
		var mgr = CombatUXManager.me;
		if (mgr == null) return;
		// The shuffle re-arranges every slot, so a spread anchor can never survive it: force-clear
		// even when the owner reference was already lost (plan 2026-09-14).
		mgr.ClearHoverSpreadAnchor(null);
		if (mgr.physicalCardsInDeck != null)
		{
			for (int i = 0; i < mgr.physicalCardsInDeck.Count; i++)
			{
				var card = mgr.physicalCardsInDeck[i];
				if (card == null) continue;
				var phys = card.GetComponent<CardPhysObjScript>();
				if (phys != null) phys._hoverPending = false;
			}
		}
		if (mgr.physicalCardInRevealZone != null)
		{
			var phys = mgr.physicalCardInRevealZone.GetComponent<CardPhysObjScript>();
			if (phys != null) phys._hoverPending = false;
		}
	}

	void OnMouseEnter()
	{
		// VISUAL-FIX(2026-07-31): a moving card can re-cross a stationary cursor (its collider sweeps
		// through the cursor during pop-up/slot-in or another card's move), firing OnMouseEnter again
		// for a card that is already hovering. Re-running BeginHover would pop the card up a second
		// time mid-flight and make it climb without bound.
		if (_hoverActive)
		{
			TestManager.Log("[Hover] OnMouseEnter SKIP card=" + name + " reason=already hovering (duplicate enter)");
			return;
		}
		// VISUAL-FIX(2026-08-16): never arm pending hovers during a suspended window
		// (shuffle flight) — a card that merely sweeps under the cursor must not pop up
		// after the shuffle without a real hover.
		if (hoverSuspended)
		{
			TestManager.Log("[Hover] OnMouseEnter SKIP card=" + name + " reason=hover suspended");
			return;
		}
		// VISUAL-FIX(2026-08-02): Hovering the Start Card popped up the cards behind it
		//   Cause:    Three gaps removed the Start Card from combat hover: (1) StartCardParent.prefab
		//             had no BoxCollider2D (PhysicalCardParent/MinionPhysicalCardParent both have one),
		//             so OnMouseEnter never fired on it and it never joined the _currentHoverOwner
		//             z-arbitration; (2) the hover gates early-returned on cardImRepresenting == null,
		//             classifying the Start Card as non-hoverable; (3) the prefab's currentGamePhaseRef
		//             was unwired (null), so IsInCombatPhase() was false and BeginHover took the
		//             tooltip-only shop path — the Start Card claimed ownership (occluding cards
		//             behind it) but never popped up. Fix: prefab gained a BoxCollider2D (size copied
		//             from PhysicalCardParent) and the shared GamePhaseSO reference; the gates now
		//             exempt isPhysicalStartCard so the Start Card hovers (and pops up) like any card.
		//   Affects:  StartCardParent.prefab, CardPhysObjScript hover (OnMouseEnter, UpdatePendingHover)
		//   Regress:  In Combat, hover the Start Card: it pops up itself and cards behind it stay
		//             slotted; move the cursor from the Start Card onto a behind card's visible area:
		//             that card pops up; hover->leave->hover keeps the Start Card face-up after slot-in.
		if (cardImRepresenting == null && !isPhysicalStartCard)
		{
			TestManager.Log("[Hover] OnMouseEnter SKIP card=" + name + " reason=no cardImRepresenting");
			return;
		}
		if (!isFaceUp)
		{
			TestManager.Log("[Hover] OnMouseEnter SKIP card=" + name + " reason=face-down (Rule 1)");
			return;
		}
		// VISUAL-FIX(2026-07-31): Fast hover A->B left card B dead until cursor re-entry
		//   Cause:    (1) PopUpCard/SlotInCard hold an input block (CombatUXManager), so a fast
		//             A->B gesture rejected B's only OnMouseEnter via the combat-state gate or
		//             z-arbitration, and (2) nothing re-checked B afterwards — Unity never re-fires
		//             OnMouseEnter while the cursor stays on the card. Fixes: (a) the combat-state
		//             gate ignores PopUpCard/SlotInCard input blocks (IsInputBlockedByNonPopUp), so
		//             a newly hovered card pops up immediately while another card's pop-up/slot-in
		//             is still playing; (b) _hoverPending + UpdatePendingHover cover the remaining
		//             transient rejections (real input blocks, z-arbitration loss).
		//   Affects:  CardPhysObjScript hover (combat pop-up + tag tooltip)
		//   Regress:  Hover face-up card A, move to face-up card B mid-pop-up: B pops up
		//             immediately while A slots back in parallel; reveal-entry/shuffle/effect
		//             animations still block hover.
		if (IsHoverBlockedByCombatState())
		{
			TestManager.Log("[Hover] OnMouseEnter PENDING card=" + name + " reason=animation/input blocked");
			_hoverPending = true;
			return;
		}

		// Z arbitration: ownership transfers only to a strictly closer card;
		// equal or deeper cards under the cursor do nothing. Slot z (HoverArbitrationZ), not
		// live z — popUpZBoost must not decide who owns the hover (VISUAL-FIX 2026-09-09).
		if (_currentHoverOwner != null && _currentHoverOwner != this)
		{
			if (HoverArbitrationZ() >= _currentHoverOwner.HoverArbitrationZ())
			{
				TestManager.Log("[Hover] OnMouseEnter PENDING card=" + name + " reason=not owner (myZ=" + HoverArbitrationZ() + " ownerZ=" + _currentHoverOwner.HoverArbitrationZ() + " owner=" + _currentHoverOwner.name + ")");
				_hoverPending = true;
				return;
			}
			TestManager.Log("[Hover] ownership transfer " + _currentHoverOwner.name + " -> " + name);
			var loser = _currentHoverOwner;
			// Hand the hover spread over IN PLACE (plan 2026-09-14): anchoring the winner before
			// the loser releases makes the loser's identity-guarded clear a no-op, so the deck
			// centre swaps A -> B in a single relayout instead of collapsing and reopening.
			if (CombatUXManager.me != null) CombatUXManager.me.SetHoverSpreadAnchor(gameObject);
			loser.EndHover("ownership lost to " + name);
			// The loser may still be slot-wise under the cursor (overlap band): arm a reclaim
			// pending so it re-acquires the moment the new owner's slot rect stops covering it.
			if (loser.IsCursorOverCard()) loser._hoverPending = true;
		}
		_currentHoverOwner = this;
		BeginHover();
	}

	// NOTE: OnMouseExit is intentionally NOT used to end the hover. PopUpCard moves the
	// card out from under the cursor, which would fire OnMouseExit immediately and undo
	// the pop-up / cancel the pending tooltip. UpdateHover() polls the cursor against the
	// card's slot Y band (deck cards) or the collider every frame instead.

	private Collider2D _hoverCollider;
	private Camera _hoverCamera;

	private bool IsCursorOverCard()
	{
		// Lazy: pending-hover cards (VISUAL-FIX 2026-07-31) never reached BeginHover, which used
		// to be the only place that assigned _hoverCollider.
		if (_hoverCollider == null)
		{
			_hoverCollider = GetComponent<Collider2D>();
			if (_hoverCollider == null) return true; // no collider: cannot test, stay hovered
		}
		if (_hoverCamera == null)
		{
			_hoverCamera = Camera.main;
			if (_hoverCamera == null) return true; // no camera: cannot test, stay hovered
		}
		var uxMgr = CombatUXManager.me;
		// Out vars must be declared (not inline) so definite-assignment analysis sees them as
		// assigned on every path after the && guard.
		Vector3 slotPos = Vector3.zero;
		int deckIndex = -1;
		bool inDeck = uxMgr != null && uxMgr.TryGetDeckSlotPosition(this, out slotPos, out deckIndex);
		// Project the cursor on the plane of the SLOT (deck cards) or the card itself, so the
		// test is stable under pop-up displacement on perspective setups too.
		Vector3 screenPos = Input.mousePosition;
		screenPos.z = _hoverCamera.WorldToScreenPoint(inDeck ? slotPos : transform.position).z;
		Vector3 worldPos = _hoverCamera.ScreenToWorldPoint(screenPos);
		// VISUAL-FIX(2026-09-09): hover pop-up oscillated between neighbouring deck cards
		//   Cause:    The cursor-left poll tested the LIVE collider. With popUpXOffset=4 (pure
		//             horizontal slide-out) the pop-up card vacated the cursor in X, the poll read
		//             "cursor left", EndHover slotted it back, the behind card's pending hover
		//             then popped and vacated the same spot, and the first card's collider swept
		//             back under the cursor — A/B ping-pong (or a single-card self loop) forever.
		//             A first fix (slot-anchored card rect) kept the card's own X extent, so any
		//             horizontal drift toward the popped card still read as "left" and the card
		//             snapped back mid-inspection.
		//   Affects:  CardPhysObjScript.IsCursorOverCard (UpdateHover cursor-left poll, pending
		//             gate), CardPhysObjScript.OnMouseEnter/UpdatePendingHover arbitration
		//             (HoverArbitrationZ: slot z instead of popUpZBoost-polluted live z),
		//             CombatUXManager.TryGetDeckSlotPosition (new slot anchor)
		//   Regress:  In Combat, park the cursor on any face-up deck card: it pops up once and
		//             stays popped while the cursor stays in its Y row, even when moving far to
		//             the left/right (toward the popped card); moving the cursor down past the
		//             band bottom hands hover over to the next card exactly once, no A/B flicker,
		//             no self re-pop; hover the Start Card (deck bottom) the same way.
		//   Related:  VISUAL-FIX(2026-07-31) fast hover A->B, VISUAL-FIX(2026-08-16) shuffle window
		//   Update(2026-09-14): the X extent is back as a CONFIGURABLE, slot-anchored half-width
		//             (CombatUXManager.hoverRetentionXHalfWidth) — the "X ignored" decision above
		//             left the retention region unbounded. See the VISUAL-FIX(2026-09-14) addendum
		//             at the test site below; the Regress scenario above must still pass.
		//   Related:  plans/plan-hover-retention-x-band-2026-09-14.md
		if (inDeck)
		{
			// Slot-anchored band test: Y is the row, X is a configurable half-width around the
			// slot centre. The anchor is the SLOT position and the slot's resting scale, so
			// neither the pop-up displacement nor the in-flight scale tween changes what the
			// cursor "hits"; the hover owner's own spread offset is always 0, so spread cannot
			// move its own band either.
			// VISUAL-FIX(2026-09-14): the X extent is configurable again (was unbounded)
			//   Cause:    The 09-09 fix removed X from the test entirely to kill the pop-up
			//             oscillation, which left the retention region = the whole screen row of
			//             the slot, so moving sideways could not release the hover.
			//   Affects:  CardPhysObjScript.IsCursorOverCard (shared by the UpdateHover
			//             cursor-left poll and the UpdatePendingHover reclaim gate)
			//   Regress:  In Combat (popUpXOffset = 4, hoverRetentionXHalfWidth = 6), park the
			//             cursor on a face-up deck card and drift sideways onto the popped card:
			//             the hover must survive to the popped card's far edge, end exactly once
			//             past it, never self re-pop and never ping-pong A/B with the neighbouring
			//             rows (row 86); set the field to 0 to restore the legacy whole-row region.
			//   Related:  plans/plan-hover-retention-x-band-2026-09-14.md
			float localHalfH = _hoverCollider is BoxCollider2D box
				? box.size.y * 0.5f
				: _hoverCollider.bounds.extents.y / Mathf.Max(transform.lossyScale.y, 0.0001f);
			float slotScaleY = Mathf.Max(uxMgr.GetDeckScaleAtIndex(deckIndex).y, 0.0001f);
			float halfH = localHalfH * slotScaleY;
			bool insideRow = worldPos.y >= slotPos.y - halfH && worldPos.y <= slotPos.y + halfH;
			// <= 0 keeps the legacy behaviour: X ignored, the whole row of the slot retains hover.
			float bandHalfWidth = uxMgr != null ? uxMgr.hoverRetentionXHalfWidth : 0f;
			if (insideRow && (bandHalfWidth <= 0f || Mathf.Abs(worldPos.x - slotPos.x) <= bandHalfWidth))
				return true;
			// VISUAL-FIX(2026-09-14): a hover acquired under an active spread was killed the same
			//   frame (the "cannot hover pop-up" report)
			//   Cause:    The band anchor (TryGetDeckSlotPosition) carries the spread offset, but
			//             re-anchoring on acquisition (SetHoverSpreadAnchor) zeroes the winner's
			//             own offset and retargets it to its un-spread rest slot while the cursor
			//             is still standing on its DISPLACED pose. The first cursor-left poll then
			//             fails, EndHover fires before hoverPopUpDelay (0.1 s) elapses, PopUpCard
			//             is never called, and the collapse re-arms the same kill on re-entry.
			//   Affects:  CardPhysObjScript.IsCursorOverCard (shared by the UpdateHover cursor-left
			//             poll, the UpdatePendingHover gate and the loser reclaim arm)
			//   Fix:      While this card has NOT popped up, a failed band test falls back to the
			//             LIVE collider (OverlapPoint): the hover rides the body while the card
			//             glides home and the pop-up delay elapses normally. A popped owner keeps
			//             the band-only test — the pop deliberately vacates the cursor, and a live
			//             test there would re-create the VISUAL-FIX(2026-09-09) oscillation.
			//   Regress:  FloatStack, hoverSpreadX = 8, hoverSpreadReach = 1: hover a card, drift
			//             onto the parted neighbour — the hover must survive the neighbour gliding
			//             home under the cursor and pop up once it settles; sweep A -> B -> C:
			//             each card pops exactly once, no kill loop and no 09-09 A/B ping-pong on
			//             the popped card. Checklist row 100.
			if (_hoverPoppedUp) return false;
			return _hoverCollider.OverlapPoint(worldPos);
		}
		return _hoverCollider.OverlapPoint(worldPos);
	}

	/// <summary>
	/// Z used for hover ownership arbitration: the deck SLOT z (layout front-to-back order) while
	/// the card is in physicalCardsInDeck, else the live position z (reveal zone / minions / shop).
	/// Slot z is immune to popUpZBoost, so an airborne pop-up wins or loses arbitration by its deck
	/// position, not by how far it flew (VISUAL-FIX 2026-09-09); with the old live-z compare, a
	/// popUpZBoost smaller than the deck's depth span let front cards steal a deep card's pop-up.
	/// </summary>
	private float HoverArbitrationZ()
	{
		if (CombatUXManager.me != null && CombatUXManager.me.TryGetDeckSlotPosition(this, out Vector3 slotPos, out _))
			return slotPos.z;
		return transform.position.z;
	}

	private bool IsRevealZoneCard()
	{
		return _combatUXManager != null && _combatUXManager.physicalCardInRevealZone == gameObject;
	}

	private bool IsInCombatPhase()
	{
		return currentGamePhaseRef != null && currentGamePhaseRef.Value() == EnumStorage.GamePhase.Combat;
	}

	private static bool IsHoverBlockedByCombatState()
	{
		var cm = CombatManager.Me;
		if (cm == null) return false;
		return cm.isPlayingEffectAnimations || IsInputBlockedByNonPopUp(cm);
	}

	/// <summary>
	/// True when combat input is blocked by anything OTHER than PopUpCard/SlotInCard sequences
	/// (VISUAL-FIX 2026-07-31). Pop-up/slot-in blocks are hover-initiated (or recorder-driven,
	/// already covered by isPlayingEffectAnimations), so they must not gate hover: a newly
	/// hovered card pops up immediately while another card's pop-up/slot-in is still playing.
	/// </summary>
	private static bool IsInputBlockedByNonPopUp(CombatManager cm)
	{
		if (cm == null || !cm.IsInputBlocked) return false;
		int popUpBlocks = CombatUXManager.me != null ? CombatUXManager.me.PopUpSlotInInputBlockCount : 0;
		return cm.InputBlockCount - Mathf.Min(popUpBlocks, cm.InputBlockCount) > 0;
	}

	private void BeginHover()
	{
		_hoverActive = true;
		_hoverPending = false;
		_hoverTooltipTimer = hoverDelay;
		_hoverCollider = GetComponent<Collider2D>();
		TestManager.Log("[Hover] BeginHover card=" + name + " faceUp=" + isFaceUp + " revealZone=" + IsRevealZoneCard() + " combat=" + IsInCombatPhase() + " tags=[" + GetTagText() + "]");

		if (!IsInCombatPhase()) return; // Shop: tooltip only, no pop-up / autoReveal pause

		// Pause autoReveal immediately so it cannot advance during hoverDelay.
		var cm = CombatManager.Me;
		if (cm != null && cm.autoReveal)
		{
			_savedAutoReveal = cm.autoReveal;
			_savedAutoRevealValid = true;
			cm.autoReveal = false;
		}

		// The reveal-zone card is already fully displayed; pop-up would be redundant.
		if (IsRevealZoneCard()) return;

		// Hover spread (plans/plan-hover-card-spread-2026-09-14.md): anchor the deck gap on hover
		// OWNERSHIP rather than on the pop-up, so a delayed pop-up (hoverPopUpDelay) cannot leave a
		// collapse-then-reopen gap during an A->B handover. No-op for cards outside the deck
		// (reveal zone, minions) and while the feature is inert (both spread axes 0).
		if (CombatUXManager.me != null) CombatUXManager.me.SetHoverSpreadAnchor(gameObject);

		// cardImRepresenting is expected to be set for the Start Card too (InstantiateAllPhysicalCards);
		// the null guard keeps a genuinely cardless physical Start Card as an occluder-only hover
		// (claims ownership, no pop-up) instead of throwing.
		if (CombatUXManager.visuals != null && cardImRepresenting != null)
		{
			float delay = CombatUXManager.me != null ? CombatUXManager.me.hoverPopUpDelay : 0.1f;
			if (delay <= 0f)
			{
				_hoverPoppedUp = true;
				CombatUXManager.visuals.PopUpCard(cardImRepresenting.gameObject);
			}
			else
			{
				// Counted down in UpdateHover; the force-hide / cursor-left checks there run
				// first, so leaving the card (or any force-hide condition) before the delay
				// elapses cancels the pop-up via EndHover.
				_hoverPopUpTimer = delay;
			}
		}
	}

	/// <summary>
	/// End the hover: restore autoReveal, slot the card back in, cancel/hide the tooltip.
	/// Safe to call when not hovering.
	/// </summary>
	private void EndHover(string reason = "")
	{
		if (!_hoverActive) return;
		TestManager.Log("[Hover] EndHover card=" + name + " reason=" + reason + " poppedUp=" + _hoverPoppedUp + " restoreAutoReveal=" + _savedAutoRevealValid);
		_hoverActive = false;
		_hoverTooltipTimer = -1f;
		_hoverPopUpTimer = -1f;
		CardTagTooltip.HideFor(this);

		if (_savedAutoRevealValid)
		{
			_savedAutoRevealValid = false;
			var cm = CombatManager.Me;
			if (cm != null) cm.autoReveal = _savedAutoReveal;
		}

		// Release the deck gap held for this card (identity-guarded in CombatUXManager, so a stale
		// release after an A->B handover cannot drop the winner's spread).
		if (CombatUXManager.me != null) CombatUXManager.me.ClearHoverSpreadAnchor(gameObject);

		if (_hoverPoppedUp)
		{
			_hoverPoppedUp = false;
			if (CombatUXManager.visuals != null && cardImRepresenting != null)
			{
				CombatUXManager.visuals.SlotInCard(cardImRepresenting.gameObject);
			}
		}
	}

	/// <summary>
	/// Shop enlarge modal (plan-shop-card-hover-lift-2026-10-01 §8): the preview allows no
	/// interaction but the dismiss click — end the informational hover (tag tooltip) without
	/// touching the card target. Mirrors the force-hide cleanup: ownership is cleared first.
	/// </summary>
	public void EndHoverForShopModal()
	{
		if (_currentHoverOwner == this) _currentHoverOwner = null;
		EndHover("shop enlarge modal");
	}

	/// <summary>
	/// Retry a hover that was rejected at OnMouseEnter time by a transient gate (input block,
	/// effect animations, or z-arbitration loss) — see the VISUAL-FIX(2026-07-31) block in
	/// OnMouseEnter. Re-runs the same gates every frame; resumes through the normal ownership
	/// path once they pass. Cleared if the cursor leaves the card before the gates open.
	/// </summary>
	private void UpdatePendingHover()
	{
		if (!_hoverPending) return;
		if (hoverSuspended) return; // shuffle window: pendings were cleared by the reset; arming is skipped
		if ((cardImRepresenting == null && !isPhysicalStartCard) || !isFaceUp || !IsCursorOverCard())
		{
			TestManager.Log("[Hover] pending cleared card=" + name + " cardGone=" + (cardImRepresenting == null) + " faceUp=" + isFaceUp + " cursorOver=" + IsCursorOverCard());
			_hoverPending = false;
			return;
		}
		if (IsHoverBlockedByCombatState()) return;
		// Slot z, not live z — popUpZBoost must not decide ownership (VISUAL-FIX 2026-09-09).
		if (_currentHoverOwner != null && _currentHoverOwner != this && HoverArbitrationZ() >= _currentHoverOwner.HoverArbitrationZ()) return;

		if (_currentHoverOwner != null && _currentHoverOwner != this)
		{
			TestManager.Log("[Hover] pending ownership transfer " + _currentHoverOwner.name + " -> " + name);
			var loser = _currentHoverOwner;
			// In-place spread handover, same as the OnMouseEnter transfer above.
			if (CombatUXManager.me != null) CombatUXManager.me.SetHoverSpreadAnchor(gameObject);
			loser.EndHover("ownership lost to " + name + " (pending)");
			// Loser may still be slot-wise under the cursor (overlap band): arm a reclaim pending.
			if (loser.IsCursorOverCard()) loser._hoverPending = true;
		}
		TestManager.Log("[Hover] pending resume card=" + name);
		_currentHoverOwner = this;
		_hoverPending = false;
		BeginHover();
	}

	private void UpdateHover()
	{
		if (!_hoverActive) return;

		// Force-hide: card flipped face-down, animation playback started, input blocked by
		// something OTHER than pop-up/slot-in sequences (those never gate hover — see
		// IsInputBlockedByNonPopUp, VISUAL-FIX 2026-07-31), or the phase changed away from
		// Combat while popped up.
		var cm = CombatManager.Me;
		bool animPlaying = cm != null && cm.isPlayingEffectAnimations;
		bool externallyBlocked = IsInputBlockedByNonPopUp(cm) && !_hoverPoppedUp;
		if (!isFaceUp || animPlaying || externallyBlocked || (_hoverPoppedUp && !IsInCombatPhase()))
		{
			if (_currentHoverOwner == this) _currentHoverOwner = null;
			EndHover("force-hide (faceDown=" + !isFaceUp + " animPlaying=" + animPlaying + " externallyBlocked=" + externallyBlocked + " phaseLeft=" + (_hoverPoppedUp && !IsInCombatPhase()) + ")");
			return;
		}

		// Cursor left the card (the card may have moved to the pop-up peak, so this
		// poll replaces OnMouseExit).
		if (!IsCursorOverCard())
		{
			if (_currentHoverOwner == this) _currentHoverOwner = null;
			EndHover("cursor left card");
			return;
		}

		if (_hoverPopUpTimer >= 0f)
		{
			_hoverPopUpTimer -= Time.deltaTime;
			if (_hoverPopUpTimer < 0f && !_hoverPoppedUp
				&& CombatUXManager.visuals != null && cardImRepresenting != null)
			{
				TestManager.Log("[Hover] pop-up delay elapsed, PopUpCard card=" + name);
				_hoverPoppedUp = true;
				CombatUXManager.visuals.PopUpCard(cardImRepresenting.gameObject);
			}
		}

		if (_hoverTooltipTimer >= 0f)
		{
			_hoverTooltipTimer -= Time.deltaTime;
			// A held shop input gate (enlarge preview modal / reroll / transition) suppresses
			// the tooltip: the modal allows no hover feedback. The timer keeps running, so a
			// hover that survives until the gate opens still shows its tooltip.
			if (_hoverTooltipTimer < 0f && !ShopInputGate.Blocked)
			{
				TestManager.Log("[Hover] tooltip delay elapsed, ShowFor card=" + name + " tags=[" + GetTagText() + "]");
				CardTagTooltip.ShowFor(this);
			}
		}
	}

	#endregion

	private void OnDestroy()
	{
		if (_currentHoverOwner == this)
		{
			_currentHoverOwner = null;
		}
		EndHover("OnDestroy");

		// Stop all DOTween animations to prevent access after object destruction
		_positionTween?.Kill();
		_scaleTween?.Kill();
		_rotationTween?.Kill();
		_shakeTween?.Kill();
		_flipTween?.Kill();

		_positionTween = null;
		_scaleTween = null;
		_rotationTween = null;
		_shakeTween = null;
		_flipTween = null;
	}
}
