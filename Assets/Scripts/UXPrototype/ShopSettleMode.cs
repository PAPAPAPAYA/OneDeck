using System;
using System.Collections;
using System.Collections.Generic;
using DefaultNamespace.Managers;
using DG.Tweening;
using TMPro;
using UnityEngine;

/// <summary>
/// The shop's SETTLE MODE (S1): a run-end landing suppresses the shelf and walks the stored
/// MetaSettleSession — one row of card-back packs per pick -> 选择 -> the claimed cards fly to a
/// row centered on the live viewport, over a full-viewport dim -> flip each card -> the bottom
/// confirm button (下一卡包 / 开始新局) walks to the next pick or exits ->
/// ResetRunForNewRun() -> the shelf regenerates for the new run in the SAME visit.
///
/// The stage is LEFT-COLUMN page content: stage root at (playerDeckPos.x, ContentTopY), column
/// sharing both edges of the Shop/Deck panels — LV chip + XP bar row, then the 卡包 panel, then
/// the pinned 卡组 panel. The persistent pick page has no dim. During reveal the dim covers the
/// whole shop (chrome, panels, deck); only the spread, the bottom confirm button and the ❚❚
/// options button stay bright (ShopSettleMode.RevealChrome.cs). The pool check (R16) decides at
/// Activate whether the pack panel shows at all; a no-pack / graduated run-end with no fixed
/// unlocks lands directly in the LV-row-only layout with no dim and the top-left button lit as
/// 开始新局. The top-left button is BORROWED for the whole mode (during pick it is disabled and
/// reads 离开商店; during reveal dim it is disabled and input-suppressed and never forwards);
/// Exit restores the authored label, action and enabled state via ShopChrome.BindDefaultLeaveShopAction.
///
/// World-space only (the shop hard rule): packs are non-interactive face stacks + one label
/// PhysButton each, spread cards are physical cards using the shared CardPhysObjScript flip, the
/// header and labels are world TMP. The seams (TryActivate / Active / ShouldActivate / Exit) are
/// unchanged: the visual layer lives behind them, so a restyle never touches the settlement
/// logic. The reset-deferral predicate is PhaseManager.ShouldDeferResetToSettleMode.
/// </summary>
[Serializable]
public struct XpEntryAnimWaypoint
{
	public float toXp;
	public bool crossesThreshold;
	public int packsAfter;
	public float moveDur;
	public float holdSec;
	public bool playFillBed;
	public bool playLevelChime;
}

public sealed class XpEntryAnimPlanResult
{
	public readonly List<XpEntryAnimWaypoint> waypoints = new List<XpEntryAnimWaypoint>();
	public float popScale = 1f;
	public float fromXp;
}

public partial class ShopSettleMode : MonoBehaviour
{
	public static ShopSettleMode Me { get; private set; }

	/// <summary>Shelf generation is suppressed while this is true (ShopManager checks it).</summary>
	public static bool Active { get; private set; }

	/// <summary>
	/// True from a reveal dim fade-in start until its fade-out completes or the mode cleans up.
	/// ShopUXManager's wheel gate reads this so reveal geometry cannot slide with the camera.
	/// </summary>
	public static bool RevealDimVisible => Me != null && Me._revealDimVisible;

	/// <summary>
	/// Left-column stage layout, stage-local Y measured DOWN from the stage root. Play-tunable:
	/// the values are read on every build, so an Inspector edit applies on the next settle visit.
	/// </summary>
	[Serializable]
	public class Layout
	{
		public float topInset = 0f;
		public float lvRowHeight = 0.98f;
		public float lvChipWidth = 2.1f;
		public float lvChipGap = 0.17f;
		public float lvFontSize = 5.0f;
		public float panelTopGap = 0.11f;
		public float panelSidePad = 0.45f;
		public float packScaleFactor = 0.9f;
		public float packRestShadow = 0.1f;
		public float labelWidth = 1.25f;
		public float labelHeight = 0.62f;
		public float labelFontSize = 4.0f;
		public float spreadGap = 0.26f;
		public float spreadSideMargin = 0.5f;
		public float dimFadeIn = 0.2f;
		public float dimFadeOut = 0.25f;
		public float deckGap = 0.37f;
		public float hiddenDeckGap = 0.37f;
		public float xpSegmentDur = 0.35f;
		public float xpCrossHold = 0.12f;
		public float xpAnimBudget = 3.5f;
		public float packPopDur = 0.16f;
		public float packPopStagger = 0.07f;
		public float packPopOvershoot = 2.2f;
		public float exitFlight = 0.32f;
		// Matches ShopHudPage ExitButton faceSize/fontSize/restShadow/denyShift so the confirm face
		// reads as the same white rounded button family.
		public float confirmWidth = 5.3f;
		public float confirmHeight = 1.5f;
		public float confirmFontSize = 10f;
		public float confirmGapBelowSpread = 0.5f;
		public float confirmBottomMargin = 0.5f;
		public float confirmRestShadow = 0.05f;
		public float confirmDenyShift = 0.08f;
	}

	public Layout layout = new Layout();

	// Stage z ladder (camera looks +z: smaller z = nearer; far -> near): panel < packs < label < dim < spread.
	// Chrome sits at z -98, so reveal dim layering is enforced by RevealDimSortingOrder (20) vs
	// default chrome order 0 and spread order enlargedSortingOrder (50), not by z alone.
	private const float PanelZ = -0.22f;
	private const float LabelZ = -0.32f;
	private const float PackZ = -0.3f;
	private const float HeaderZ = -0.35f;
	private const float DimZ = -0.35f;
	private const float SpreadZ = -0.4f;
	private const float CardFaceWidthFactor = 3.3f;
	private const float CardFaceHeightFactor = 4.7f;

	private const string StartNewRunText = "开始新局";
	private const string NextPackText = "下一卡包";

	private MetaSettleSession _session;
	private ShopManager _shop;
	private MetaConfigSO _cfg;
	private DeckSO _pool;
	private Vector3 _sz = Vector3.one * 0.8f;

	private Transform _stage;
	private SpriteRenderer _dim;
	private Tween _dimFade;
	private bool _revealDimVisible;
	private TextMeshPro _header;
	private TextMeshPro _headerCounterUsed;
	private TextMeshPro _headerCounterTotal;
	private SpriteRenderer _packPanel;
	private HudChip _lvChip;
	private SpriteRenderer _xpCap;
	private SpriteRenderer _xpBody;
	private float _xpTrackLeft;
	private float _xpTrackW;
	private float _xpRadius;
	private PhysButton _leaveButton;
	private string _leaveLabelRest;
	private bool _leaveWasDisabled;
	private bool _forwardReady;
	private bool _endState;
	private bool _panelShown;
	private bool _gateHeld;
	private bool _exitScheduled;
	private bool _stageOk;
	private bool _entryAnimRunning;
	private Coroutine _entryAnimRoutine;
	private Coroutine _entryFillBedRoutine;
	private int _entryAnimGeneration;
	private XpEntryAnimPlanResult _entryPlan;
	private int _entryPrePicks;
	private int _entryCrossed;
	private float _entryAnimatedXp;
	private float _entryPopScale = 1f;
	// EditMode test seams for stepping entry coroutines without AudioSource voices or realtime; null in production.
	public static Func<SfxCue, bool> IsCuePlayingOverrideForTests;
	public static Action<SfxCue, float> PlaySfxOverrideForTests;
	public static Func<float> EntryAnimTimeOverrideForTests;
	public static Func<float> EntryAnimDeltaTimeOverrideForTests;
	private static Sprite _unitSprite;

	private static bool IsCuePlayingForEntry(SfxCue cue)
	{
		return IsCuePlayingOverrideForTests != null ? IsCuePlayingOverrideForTests(cue) : Sfx.IsCuePlaying(cue);
	}

	private static void PlaySfxForEntry(SfxCue cue, float volume = 1f)
	{
		if (PlaySfxOverrideForTests != null) PlaySfxOverrideForTests(cue, volume);
		else Sfx.Play(cue, volume);
	}

	private static float EntryAnimTime()
	{
		return EntryAnimTimeOverrideForTests != null ? EntryAnimTimeOverrideForTests() : Time.unscaledTime;
	}

	private static float EntryAnimDeltaTime()
	{
		return EntryAnimDeltaTimeOverrideForTests != null ? EntryAnimDeltaTimeOverrideForTests() : Time.unscaledDeltaTime;
	}

	private readonly List<PhysButton> _packButtons = new List<PhysButton>();
	private readonly List<Transform> _packFaceRoots = new List<Transform>();
	private readonly List<TextMeshPro> _packLabels = new List<TextMeshPro>();
	private readonly List<string> _packNames = new List<string>();
	private readonly List<GameObject> _cards = new List<GameObject>();
	private readonly List<GameObject> _tiles = new List<GameObject>();
	private readonly List<ShopSettleFlipCard> _spreadFlips = new List<ShopSettleFlipCard>();
	private int _flipped;
	private int _spreadTotal;
	private int _renderRetryDepth;
	private float _autoSettleRevealAt;

	public enum AutoSettleStep
	{
		None,
		ChooseFirstPack,
		RevealSpread,
		Forward,
	}

	/// <summary>Pure priority order for the autoSettle driver; input and pause gates still win.</summary>
	public static AutoSettleStep NextAutoSettleStep(bool autoSettle, bool paused, bool entryAnimating,
		bool exitScheduled, int packCount, int spreadTotal, int flipped, bool forwardReady)
	{
		if (!autoSettle || paused || entryAnimating) return AutoSettleStep.None;
		if (packCount > 0) return AutoSettleStep.ChooseFirstPack;
		if (spreadTotal > 0 && flipped < spreadTotal) return AutoSettleStep.RevealSpread;
		if (forwardReady && !exitScheduled) return AutoSettleStep.Forward;
		return AutoSettleStep.None;
	}

	public static bool ShouldActivate(bool settleModeEnabled, bool driverAvailable, bool hasPendingSession)
	{
		return settleModeEnabled && driverAvailable && hasPendingSession;
	}

	private static ShopSettleMode Ensure(ShopManager shop)
	{
		if (Me != null) { Me._shop = shop; return Me; }
		var go = new GameObject("ShopSettleMode");
		Me = go.AddComponent<ShopSettleMode>();
		Me._shop = shop;
		return Me;
	}

	/// <summary>ShopManager.EnterShop calls this before generating the shelf. True = shelf suppressed.</summary>
	public static bool TryActivate(ShopManager shop)
	{
		var cfg = PhaseTransitionConfigSO.Me;
		if (!ShouldActivate(cfg != null && cfg.settleModeEnabled, PhaseTransitionDriver.Available,
			MetaProgressStore.PendingSettlement != null))
			return false;
		Ensure(shop).Activate(MetaProgressStore.PendingSettlement);
		return true;
	}

	private void Activate(MetaSettleSession session)
	{
		_session = session;
		_renderRetryDepth = 0;
		var phase = UnityEngine.Object.FindFirstObjectByType<PhaseManager>(FindObjectsInactive.Include);
		_cfg = phase != null ? phase.metaConfig : null;
		_pool = _shop != null ? _shop.shopPoolRef : null;
		var ux = ShopUXManager.Instance;
		if (ux != null && ux.physCardSize.sqrMagnitude > 0f) _sz = ux.physCardSize;
		Active = true;
		// VISUAL-FIX(2026-12-16): the settle mode left the shop shelf panel and reroll button
		//   visible next to the pack panel.
		//   Cause:    E2a's shelf suppression only stopped card generation; the full-screen dim
		//             that visually covered the shelf was removed by the 12-14 left-column
		//             rework, and the R2 hiding (no Shop panel, no reroll) was never implemented.
		//   Affects:  ShopSettleMode.Activate / Exit; ShopSectionPanels.SetShelfVisible
		//   Regress:  Play: a settle seed hides the shelf trio, 开始新局/exit restores it (OLM-1d)
		//   Related:  plan-settle-mode-left-column-2026-12-14.md R2, OuterLoopMatrixProbe OLM-1d
		ShopSectionPanels.SetShelfVisibleIfActive(false);
		// The pin must land before ShopUXManager.InstantiatePlayerDeckPhysCards runs (EnterShop
		// calls TryActivate first), so the deck band is born on the pinned position and the 卡组
		// panel never moves mid-visit.
		bool exhausted = IsExhausted();
		_panelShown = PackPanelShown(_session != null ? _session.Picks.Count : 0, !exhausted);
		if (ux != null)
		{
			float contentTop = ContentTopY(ux.shopItemPos.y, ux.physCardSize.x, PanelTopPad(), PanelHeaderHeight());
			float stageTop = contentTop + layout.topInset;
			int entryRows = Mathf.Max(1, PackGridRowCount(EntryPackCount(), PackColumnCount()));
			ShopUXManager.SettleDeckPanelTopY = stageTop
				+ DeckPanelTopFor(layout, _panelShown, FaceScaleForPanel(), PanelTopPad(), PanelHeaderHeight(), PanelBottomPad(), entryRows, PackRowPitch());
			ShopUXManager.SettleUpgradesPanelTopY = stageTop + UpgradesPanelTopFor(layout, _panelShown);
		}
		BorrowLeaveButton();
		BuildStage();
		// A stage that could not build (missing chrome sprite/font) must not strand the reset:
		// Exit still runs ResetRunForNewRun and rebuilds the shelf.
		if (!_stageOk) { Exit(); return; }
		SettleEntryRoute route = RouteForSession(_session, _panelShown, IsExhausted(), PendingFixedUnlockIds().Count, PendingGiftsForReveal().Count);
		if (route != SettleEntryRoute.PickWalk) { RenderPick(); return; }
		// Entry animation replays the whole run's XP gain and assumes pick 0; a resumed visit that
		// already claimed picks lands straight on the remaining walk instead of replaying stale XP.
		if (EntryAnimationEnabled() && !HasResumedClaims(_session)) BeginEntryAnimation();
		else RenderPick();
	}

	private static bool HasResumedClaims(MetaSettleSession session)
	{
		if (session == null) return false;
		if (session.CurrentPick > 0) return true;
		if (session.Picks == null) return false;
		for (int i = 0; i < session.Picks.Count; i++)
			if (session.Picks[i] != null && session.Picks[i].Claimed) return true;
		return false;
	}

	// ------------------------------------------------------------------ entry animation

	/// <summary>Entry animation is presentation-only: the settle semantics are identical when it is off.</summary>
	public static bool EntryAnimationEnabled(PhaseTransitionConfigSO cfg)
	{
		return cfg == null || cfg.settleEntryXpAnim;
	}

	private bool EntryAnimationEnabled() { return EntryAnimationEnabled(PhaseTransitionConfigSO.Me); }

	private int EntryPackCount()
	{
		if (!_panelShown || _session == null) return 0;
		int index = _session.CurrentPick;
		if (index < 0 || index >= _session.Picks.Count) return 0;
		MetaSettlePick pick = _session.Picks[index];
		return pick != null && pick.Row != null ? pick.Row.Count : 0;
	}

	private void BeginEntryAnimation()
	{
		if (_entryAnimRunning) return;
		_entryAnimGeneration++;
		if (_entryFillBedRoutine != null) StopCoroutine(_entryFillBedRoutine);
		_entryFillBedRoutine = null;
		MetaProgress progress = MetaProgressStore.Current;
		int packCount = EntryPackCount();
		float popDur = Mathf.Max(0f, layout.packPopDur);
		float popStagger = Mathf.Max(0f, layout.packPopStagger);
		float popInSec = packCount > 0 ? popDur + (packCount - 1) * popStagger : 0f;
		int prePicks = progress.picksGranted - _session.PicksGranted;
		_entryPlan = XpEntryAnimPlan(progress.careerXp - _session.Xp, progress.careerXp, prePicks,
			_cfg, layout.xpAnimBudget, layout.xpSegmentDur, layout.xpCrossHold, popInSec);
		_entryPrePicks = Mathf.Max(0, prePicks);
		_entryAnimatedXp = _entryPlan.fromXp;
		_entryCrossed = 0;
		_entryPopScale = _entryPlan.popScale;
		_entryAnimRunning = true;

		if (_lvChip != null) _lvChip.SetText("LV" + Mathf.Min(CompletedPicks(_session), 31));
		if (!_panelShown)
		{
			if (_packPanel != null) _packPanel.gameObject.SetActive(false);
		}
		ApplyEntryFrame(_entryPrePicks);
		HoldGate();
		_entryAnimRoutine = StartCoroutine(EntryAnimationRoutine());
		if (HasMovingSegment(_entryPlan))
			_entryFillBedRoutine = StartCoroutine(FillBedAfterTr07Routine(_entryAnimGeneration));
	}

	private void ApplyEntryFrame(int barPicksGranted)
	{
		ApplyPackHeader(_panelShown, _entryCrossed >= 1, 1, _entryCrossed);
		ApplyXpFillValues(_entryAnimatedXp, barPicksGranted);
	}

	// VISUAL-FIX(2026-12-22): a multi-threshold settlement entry stacked five MS-01 fill
	//   cues and one MS-02 per threshold, and MS-01 started while TR-07's tail was still playing.
	//   Cause:    EntryAnimationRoutine replayed MS-01 on every moving waypoint and MS-02 on
	//             every threshold; the transition's visual state ended before its 3.5s audio cue.
	//   Affects:  ShopSettleMode.EntryAnimationRoutine / FillBedAfterTr07Routine / XpEntryAnimPlan
	//   Regress:  Play: settle a run that crosses multiple XP thresholds -> one MS-01 (0.5
	//             volume), one MS-02 at the highest threshold, plus MS-03/MS-04; MS-01 still starts
	//             only after TR-07 is no longer playing (now via FillBedAfterTr07Routine; MS-01 may
	//             land after MS-02/MS-03 when the bar finishes during TR-07's tail — see 2026-12-26).
	//             No same-cue stacking in sfx.jsonl.
	//   Related:  docs/SfxIterationGuide.md; docs/RegressionChecklist.md rows 209 (audio part) and 214
	//
	// VISUAL-FIX(2026-12-26): the settle XP bar did not start rising until a few seconds after
	//   settlement (after TR-07's ~3.5s audio tail faded) even though the camera had landed.
	//   Cause:    EntryAnimationRoutine gated both the XP bar and MS-01 on IsCuePlaying(TR07), so
	//             the visual fill was held hostage to the audio tail after IsTransitioning ended.
	//   Affects:  ShopSettleMode.BeginEntryAnimation / EntryAnimationRoutine / FillBedAfterTr07Routine /
	//             StopEntryAnimation / HasMovingSegment
	//   Regress:  EditMode: ShopSettleModeTests.EntryAnimationRoutine_CameraLanded_StartsXpFillWhileTr07TailStillPlaying,
	//             EntryAndFillBedTogether_BarFinishesDuringTr07Tail_BedPlaysOnceAfterTail,
	//             FillBedAfterTr07Routine_StopEntryAnimationBeforeTailEnds_NeverPlaysBed,
	//             FillBedAfterTr07Routine_NewerEntryGeneration_SuppressesStaleBed,
	//             HasMovingSegment_OnlyTrueWhenBarActuallyChangesXp.
	//             Play: XP bar starts rising as soon as the camera lands while TR-07 is still fading;
	//             MS-01 plays once (0.5 volume) after TR-07 stops and never after exit.
	//   Related:  user ruling Option 1 (2026-12-26); docs/SfxIterationGuide.md; row 214
	//
	// VISUAL-FIX(2026-12-27): the entry XP bar jumped into the next segment before filling to 100%;
	//   each crossed threshold reset the bar to empty right on arrival so the full state was only
	//   a single frame (or, at 0.12s hold with a big first frame step, never shown in its own segment).
	//   Cause:    ApplyEntryFrame derived the bar's segment anchor from _entryPrePicks + _entryCrossed,
	//             and _entryCrossed incremented BEFORE holdSec. XpBar01(xp, nextSegmentAnchor) measures
	//             from the threshold just reached, so xp == threshold mapped to 0% for the whole hold
	//             while the 100% frame belonged to the previous segment's counter value.
	//   Affects:  ShopSettleMode.BeginEntryAnimation / EntryAnimationRoutine / ApplyEntryFrame
	//   Regress:  EditMode: ShopSettleModeTests.EntryAnimationRoutine_ThresholdCrossing_HoldsFullWhileHeaderTicksThenRisesNextSegment,
	//             EntryAnimationRoutine_LandingExactlyOnLastThreshold_HoldsFullThenRestsAtZero (and the
	//             2026-12-22 audio / 2026-12-26 TR-07 decoupling tests above). Play: XP bar reaches 100% of
	//             the current segment, holds full for holdSec while the header m ticks on arrival, then
	//             resets to empty and rises the next segment; landing exactly on the last threshold holds
	//             full then rests at 0 (same as toggle-OFF); leftover segment rises smoothly to banked fill.
	//   Related:  user ruling 方案A (2026-12-27, supersedes plan-settle-entry-xp-anim-2026-12-16.md D3
	//             arrival ordering); RC-20261227-settle-xp-bar-hold-full-segment.md
	private IEnumerator EntryAnimationRoutine()
	{
		yield return null;
		float timeoutAt = EntryAnimTime() + 3f;
		while (PhaseTransitionDriver.IsTransitioning && EntryAnimTime() < timeoutAt)
			yield return null;
		if (!_entryAnimRunning) yield break;

		List<XpEntryAnimWaypoint> waypoints = _entryPlan != null ? _entryPlan.waypoints : null;
		if (waypoints != null)
		{
			// Bar segment anchor lags header m by holdSec: fill segment k to 100%, hold it, then advance.
			int segmentPicks = _entryPrePicks;
			for (int i = 0; i < waypoints.Count; i++)
			{
				XpEntryAnimWaypoint wp = waypoints[i];
				float fromXp = _entryAnimatedXp;
				if (wp.moveDur > 0f && fromXp != wp.toXp)
				{
					float elapsed = 0f;
					while (elapsed < wp.moveDur)
					{
						elapsed += EntryAnimDeltaTime();
						float k = Mathf.Clamp01(elapsed / wp.moveDur);
						_entryAnimatedXp = Mathf.LerpUnclamped(fromXp, wp.toXp, EaseOutQuad(k));
						ApplyEntryFrame(segmentPicks);
						yield return null;
					}
				}
				_entryAnimatedXp = wp.toXp;
				if (wp.crossesThreshold) _entryCrossed++;
				ApplyEntryFrame(segmentPicks);
				if (wp.playLevelChime) PlaySfxForEntry(SfxCue.MS02);
				if (wp.crossesThreshold)
				{
					float held = 0f;
					while (held < wp.holdSec)
					{
						held += EntryAnimDeltaTime();
						yield return null;
					}
					segmentPicks++;
					ApplyEntryFrame(segmentPicks);
				}
			}
		}
		if (!_entryAnimRunning) yield break;

		// MS-03: the fill reached its final value and holds for the pack row.
		PlaySfxForEntry(SfxCue.MS03);
		RenderPick();
		if (!_entryAnimRunning || !Active) yield break;
		for (int i = 0; i < _packButtons.Count; i++) SetPackPopScale(i, 0f);
		yield return EntryPackPopRoutine();
		if (!_entryAnimRunning || !Active) yield break;

		_entryAnimRunning = false;
		_entryAnimRoutine = null;
		_entryPlan = null;
		ReleaseGate();
	}

	private IEnumerator FillBedAfterTr07Routine(int generation)
	{
		yield return null;
		float timeoutAt = EntryAnimTime() + 3f;
		while (PhaseTransitionDriver.IsTransitioning && EntryAnimTime() < timeoutAt)
		{
			if (!EntryFillBedStillValid(generation)) yield break;
			yield return null;
		}
		if (!EntryFillBedStillValid(generation)) yield break;

		// MS-01 fill bed only waits for TR-07; it deliberately does not check _entryAnimRunning
		// because the visual bar normally finishes before the 3.5s tail ends.
		float tailTimeoutAt = EntryAnimTime() + 8f;
		while (IsCuePlayingForEntry(SfxCue.TR07) && EntryAnimTime() < tailTimeoutAt)
		{
			if (!EntryFillBedStillValid(generation)) yield break;
			yield return null;
		}
		if (!EntryFillBedStillValid(generation)) yield break;

		PlaySfxForEntry(SfxCue.MS01, 0.5f);
		if (generation == _entryAnimGeneration) _entryFillBedRoutine = null;
	}

	private bool EntryFillBedStillValid(int generation)
	{
		return generation == _entryAnimGeneration && Active && isActiveAndEnabled;
	}

	private static bool HasMovingSegment(XpEntryAnimPlanResult plan)
	{
		if (plan == null || plan.waypoints == null) return false;
		float fromXp = plan.fromXp;
		for (int i = 0; i < plan.waypoints.Count; i++)
		{
			XpEntryAnimWaypoint wp = plan.waypoints[i];
			if (wp.moveDur > 0f && fromXp != wp.toXp) return true;
			fromXp = wp.toXp;
		}
		return false;
	}

	private IEnumerator EntryPackPopRoutine()
	{
		int count = Mathf.Min(_packFaceRoots.Count, _packButtons.Count);
		if (count <= 0) yield break;
		// MS-04: one envelope for the staggered pack pop-in group.
		PlaySfxForEntry(SfxCue.MS04);
		float duration = Mathf.Max(0f, layout.packPopDur) * _entryPopScale;
		float stagger = Mathf.Max(0f, layout.packPopStagger) * _entryPopScale;
		float total = duration + (count - 1) * stagger;
		if (total <= 0f)
		{
			for (int i = 0; i < count; i++) SetPackPopScale(i, 1f);
			yield break;
		}

		for (int i = 0; i < count; i++) SetPackPopScale(i, 0f);
		float elapsed = 0f;
		while (elapsed < total)
		{
			elapsed += EntryAnimDeltaTime();
			for (int i = 0; i < count; i++)
			{
				float local = elapsed - i * stagger;
				float scale = local <= 0f
					? 0f
					: duration <= 0f || local >= duration
						? 1f
						: EaseOutBack(local / duration, layout.packPopOvershoot);
				SetPackPopScale(i, scale);
			}
			yield return null;
		}
		for (int i = 0; i < count; i++) SetPackPopScale(i, 1f);
	}

	private void SetPackPopScale(int index, float scale)
	{
		Vector3 value = Vector3.one * scale;
		if (index < _packFaceRoots.Count && _packFaceRoots[index] != null)
			_packFaceRoots[index].localScale = value;
		if (index < _packButtons.Count && _packButtons[index] != null)
			_packButtons[index].transform.localScale = value;
	}

	private static float EaseOutQuad(float t)
	{
		return 1f - (1f - t) * (1f - t);
	}

	private static float EaseOutBack(float t, float overshoot)
	{
		float shifted = t - 1f;
		return 1f + (overshoot + 1f) * shifted * shifted * shifted + overshoot * shifted * shifted;
	}

	private void StopEntryAnimation()
	{
		_entryAnimGeneration++;
		if (_entryAnimRoutine != null) StopCoroutine(_entryAnimRoutine);
		_entryAnimRoutine = null;
		if (_entryFillBedRoutine != null) StopCoroutine(_entryFillBedRoutine);
		_entryFillBedRoutine = null;
		_entryAnimRunning = false;
		_entryPlan = null;
		for (int i = 0; i < _packFaceRoots.Count && i < _packButtons.Count; i++) SetPackPopScale(i, 1f);
		ReleaseGate();
	}

	// ------------------------------------------------------------------ static helpers (tested)

	/// <summary>Chinese kind names for the pack face (the enum names are English).</summary>
	public static string KindName(int kind)
	{
		switch (kind)
		{
			case MetaRollService.KindReviveAwaken: return "复活苏醒";
			case MetaRollService.KindBelieverExile: return "信徒放逐";
			case MetaRollService.KindCurse: return "诅咒";
			case MetaRollService.KindGrave: return "埋葬";
			case MetaRollService.KindDeathRattle: return "遗言";
			case MetaRollService.KindEnhance: return "强化";
			case MetaRollService.KindEnhanceReaction: return "强化反应";
			case MetaRollService.KindMultiAttack: return "多次攻击";
			case MetaRollService.KindPassive: return "被动";
			case MetaRollService.KindUtility: return "升级件";
			default: return "定向";
		}
	}

	/// <summary>The pack's own label; hover swaps it to 选择 (12-13 ruling: every pack reads the same).</summary>
	public static string OfferLabel(MetaOffer offer)
	{
		if (offer == null) return "";
		switch (offer.Kind)
		{
			case MetaOfferKind.Gold: return "✦✦✦";
			case MetaOfferKind.Mixed: return "随机";
			case MetaOfferKind.Meta: return "升级";
			default: return KindName(offer.DirectedKind);
		}
	}

	/// <summary>Stack depth of a pack: card packs by pick index, the 升级 pack by its roster cards.</summary>
	public static int PackDepth(MetaOffer offer, int pickIndex, MetaConfigSO cfg)
	{
		if (offer == null || cfg == null) return 1;
		if (offer.Kind == MetaOfferKind.Meta) return Mathf.Max(1, offer.MetaIds.Count);
		return Mathf.Max(1, MetaRollService.PackSize(pickIndex, cfg));
	}

	/// <summary>Title-only header label; the N/M counter lives on two separate labels.</summary>
	public const string PackHeaderTitle = "卡包";

	/// <summary>Completed picks = LV = the picks actually confirmed this visit (never unclaimed grants).</summary>
	public static int CompletedPicks(MetaSettleSession session)
	{
		if (session == null) return 0;
		return session.FirstPickIndex - 1 + session.CurrentPick;
	}

	/// <summary>
	/// XP bar fill: progress from the last GRANTED threshold toward the next one. The whole run-end
	/// grant is banked before the first pick opens, so the bar is static during the walk (demo 12-13).
	/// </summary>
	public static float XpBar01(MetaProgress progress, MetaConfigSO cfg)
	{
		if (progress == null) return 0f;
		return XpBar01(progress.careerXp, progress.picksGranted, cfg);
	}

	/// <summary>Fill against an explicit career state so the entry animation need not write the store.</summary>
	public static float XpBar01(float careerXp, int picksGranted, MetaConfigSO cfg)
	{
		if (cfg == null) return 0f;
		int next = MetaRollService.Need(picksGranted + 1, cfg);
		if (next <= 0) return 1f;
		float from = MetaRollService.CumNeed(picksGranted, cfg);
		return Mathf.Clamp01((careerXp - from) / next);
	}

	/// <summary>
	/// Pure entry-curve planner. Threshold waypoints stay on the threshold (the arrival tick adds
	/// the claim), then an optional leftover waypoint rises toward banked progress. The total
	/// budget covers movement, threshold holds and the scaled pack pop-in.
	/// </summary>
	public static XpEntryAnimPlanResult XpEntryAnimPlan(float preCareerXp, float finalCareerXp,
		int prePicksGranted, MetaConfigSO cfg, float budgetSec, float xpSegmentDur, float xpHold,
		float popInSec)
	{
		var result = new XpEntryAnimPlanResult { popScale = 1f, fromXp = preCareerXp };
		if (cfg == null) return result;

		int prePicks = Mathf.Max(0, prePicksGranted);
		float lower = MetaRollService.CumNeed(prePicks, cfg);
		float upper = MetaRollService.CumNeed(prePicks + 1, cfg);
		result.fromXp = Mathf.Clamp(preCareerXp, lower, upper);

		int granted = MetaRollService.PicksCrossed(finalCareerXp, prePicks, cfg);
		bool leftover = finalCareerXp > MetaRollService.CumNeed(prePicks + granted, cfg);
		int waypointCount = granted + (leftover ? 1 : 0);
		float moveDur = Mathf.Max(0f, xpSegmentDur);
		float holdSec = Mathf.Max(0f, xpHold);
		float budget = Mathf.Max(0f, budgetSec);
		float popIn = Mathf.Max(0f, popInSec);
		float naturalBar = waypointCount * moveDur + granted * holdSec;

		if (popIn > budget)
		{
			moveDur = 0f;
			holdSec = 0f;
			result.popScale = budget / popIn;
		}
		else
		{
			float barBudget = budget - popIn;
			if (naturalBar > barBudget)
			{
				float scale = naturalBar > 0f ? barBudget / naturalBar : 1f;
				moveDur *= scale;
				holdSec *= scale;
			}
		}

		for (int k = 1; k <= granted; k++)
		{
			result.waypoints.Add(new XpEntryAnimWaypoint
			{
				toXp = MetaRollService.CumNeed(prePicks + k, cfg),
				crossesThreshold = true,
				packsAfter = k,
				moveDur = moveDur,
				holdSec = holdSec
			});
		}
		if (leftover)
		{
			result.waypoints.Add(new XpEntryAnimWaypoint
			{
				toXp = finalCareerXp,
				crossesThreshold = false,
				packsAfter = granted,
				moveDur = moveDur,
				holdSec = 0f
			});
		}
		for (int i = 0; i < result.waypoints.Count; i++)
		{
			if (result.waypoints[i].moveDur <= 0f) continue;
			XpEntryAnimWaypoint wp = result.waypoints[i];
			wp.playFillBed = true;
			result.waypoints[i] = wp;
			break;
		}
		for (int i = result.waypoints.Count - 1; i >= 0; i--)
		{
			if (!result.waypoints[i].crossesThreshold) continue;
			XpEntryAnimWaypoint wp = result.waypoints[i];
			wp.playLevelChime = true;
			result.waypoints[i] = wp;
			break;
		}
		return result;
	}

	/// <summary>Half width of the left column: both edges shared with the Shop/Deck panels' overhang.</summary>
	public static float ColumnHalfWidth(float xOffset, float faceScale, float sidePadding)
	{
		return xOffset + ShopSectionPanels.FaceHalfWidthFactor * faceScale + sidePadding;
	}

	/// <summary>Centre-aligned reveal row: fixed spread pitch, independent of the squeezed pack row.</summary>
	public static float SpreadSlotX(int index, int count, float centerX, float pitch)
	{
		return centerX + (index - (count - 1) * 0.5f) * pitch;
	}

	/// <summary>Full-viewport world rect from the live camera at claim: centre, half-height, aspect.</summary>
	public static Rect DimRect(Vector3 center, float orthographicSize, float aspect)
	{
		float halfWidth = orthographicSize * aspect;
		return new Rect(center.x - halfWidth, center.y - orthographicSize, halfWidth * 2f,
			orthographicSize * 2f);
	}

	/// <summary>
	/// Fly-away point for the flipped spread: the options button's live pinned world position
	/// when chrome exists, else the legacy viewport corner, else the headless constant. The
	/// z is always re-pinned to the spread plane so a page-plane z never sends cards behind it.
	/// </summary>
	public static Vector3 ResolveFlyAwayTarget(Transform options, Camera cam, float stageZ)
	{
		Vector3 target = options != null
			? options.position
			: cam != null
				? cam.ViewportToWorldPoint(new Vector3(0.94f, 0.9f, 10f))
				: new Vector3(9.2f, 4.6f, 0f);
		target.z = SpreadZ + stageZ;
		return target;
	}

	// VISUAL-FIX(2026-12-17): the settle pick squeezed 4/5 offers into one shrunken row while
	//   other panels wrap at three columns, and the Upgrades panel stayed level with the LV row.
	//   Cause:    BuildPacks fitted every offer into the column width with RowFit, the pack
	//             panel was sized for one row, and only the deck band had a settle pin.
	//   Affects:  ShopSettleMode pack row / panel fit / deck+Upgrades pins / reveal sizing;
	//             ShopSettleFlipCard tile rest scale; ShopUXManager utility pin lookup.
	//   Regress:  Play: a 4/5-pack pick wraps at objPerRow (3) at authored size, its panel grows,
	//             the deck band follows below it and Upgrades stays level with the pack panel;
	//             reveal cards use physCardEnlargeSize and the row fits the captured viewport.
	//   Related:  docs/RegressionChecklist.md; plans/plan-settle-centered-reveal-dim-2026-12-16.md
	//             (R2/R12/R15 superseded 2026-12-17)
	/// <summary>
	/// Top edge of the authored, hidden Shop panel: the stage root's anchor before topInset.
	/// NOT ShopChrome.BandBottomWorldY — that is the clearance limit, half a unit above the panels.
	/// </summary>
	public static float ContentTopY(float shopItemY, float faceScale, float topPadding, float headerHeight)
	{
		return shopItemY + ShopSectionPanels.FaceAboveHalfHeightFactor * faceScale + topPadding + headerHeight;
	}

	// VISUAL-FIX(2026-12-31): a settle reveal row of five or more items (pack cards + fixed unlock
	//   tiles + self-pick gifts) overlapped and touched both screen edges.
	//   Cause:    RevealClaimed and ShowFixedUnlockReveal kept spreadScale at physCardEnlargeSize
	//             while SpreadPitchFor compressed only pitch below the card width to fit the viewport.
	//   Affects:  ShopSettleMode.RevealClaimed / ShowFixedUnlockReveal spread scale and pitch;
	//             PositionRevealConfirmButton bottom chrome placement.
	//   Regress:  Play: Outer Loop Playground preset with 4/5/8 mixed spread items and a no-pack
	//             fixed-unlock reveal — rows that fit keep physCardEnlargeSize and preferred gap;
	//             wider rows scale card size and pitch down together, never overlap, keep side
	//             margins, and leave the bottom confirm button unobstructed inside the viewport.
	//   Related:  RC-20261231-settle-spread-fit-scale; VISUAL-FIX(2026-12-16); VISUAL-FIX(2026-12-17)
	/// <summary>
	/// Fits a mixed reveal row inside viewportWidth minus both side margins: keeps baseSpreadScale and
	/// baseCardW + gap whenever the row fits, otherwise shrinks card scale and pitch together so
	/// pitch never drops below the conservative card width (CardFaceWidthFactor * fittedScale).
	/// </summary>
	public static void SpreadFitFor(int count, float baseSpreadScale, float preferredGap, float viewportWidth,
		float sideMargin, out float fittedScale, out float fittedPitch)
	{
		int n = Mathf.Max(1, count);
		float safeScale = Mathf.Max(0f, baseSpreadScale);
		float gap = Mathf.Max(0f, preferredGap);
		float avail = Mathf.Max(0f, viewportWidth - 2f * Mathf.Max(0f, sideMargin));
		float baseCardW = CardFaceWidthFactor * safeScale;
		if (n * baseCardW + (n - 1) * gap <= avail)
		{
			fittedScale = safeScale;
			fittedPitch = baseCardW + gap;
			return;
		}
		float s = Mathf.Clamp01((avail - (n - 1) * gap) / Mathf.Max(0.0001f, n * baseCardW));
		fittedScale = safeScale * s;
		fittedPitch = baseCardW * s + gap;
	}

	/// <summary>Rows occupied by a pack grid using the shared panel column count.</summary>
	public static int PackGridRowCount(int packCount, int columns)
	{
		if (packCount <= 0) return 0;
		int colCount = Mathf.Max(1, columns);
		return (packCount + colCount - 1) / colCount;
	}

	/// <summary>
	/// Pack-grid offset from the grid anchor: the same top-left-to-right, wrap-down rhythm as
	/// the Shop/Deck/Upgrades panels; the last partial row keeps the fixed column positions.
	/// </summary>
	public static Vector2 PackSlotOffset(int index, int columns, float columnPitch, float rowPitch)
	{
		int colCount = Mathf.Max(1, columns);
		int row = index / colCount;
		int col = index % colCount;
		return new Vector2((col - (colCount - 1) * 0.5f) * columnPitch, -row * rowPitch);
	}

	public static float PackHalfHeightFor(Layout layout, float faceScale)
	{
		return CardFaceHeightFactor * faceScale * layout.packScaleFactor * 0.5f;
	}

	public static float PackFirstRowCenterYFor(Layout layout, float faceScale, float topPadding, float headerHeight)
	{
		float panelTop = -layout.lvRowHeight - layout.panelTopGap;
		return ShopUXManager.DeckBandCenterYForPanelTop(panelTop, faceScale, topPadding, headerHeight);
	}

	/// <summary>Top edge of the first pack row (stage-local), anchored from the panel top like FitPanel.</summary>
	public static float PackTopFor(Layout layout, float faceScale, float topPadding, float headerHeight)
	{
		return PackFirstRowCenterYFor(layout, faceScale, topPadding, headerHeight) + PackHalfHeightFor(layout, faceScale);
	}

	/// <summary>Bottom edge of the pack panel's header band (stage-local).</summary>
	public static float HeaderBandBottomFor(Layout layout, float topPadding, float headerHeight)
	{
		return -layout.lvRowHeight - layout.panelTopGap - topPadding - headerHeight;
	}

	public enum SettleEntryRoute
	{
		PickWalk = 0,
		UnlockReveal = 1,
		NoPackEnd = 2
	}

	/// <summary>
	/// Settlement entry/render routing (5A resume contract): a pack walk runs only while an
	/// unclaimed pick can still be claimed on a shown, non-exhausted panel. Otherwise un-obtained
	/// fixed unlocks get their reveal, and only when neither remains does the visit reach the
	/// no-pack end screen. Never routes directly to Exit - leaving settle is player-confirmed.
	/// </summary>
	public static SettleEntryRoute RouteForSession(MetaSettleSession session, bool panelShown, bool exhausted, int pendingUnlockCount,
		int pendingGiftCount = 0)
	{
		if (session == null) return SettleEntryRoute.NoPackEnd;
		if (!session.AllClaimed && panelShown && !exhausted) return SettleEntryRoute.PickWalk;
		return pendingUnlockCount > 0 || pendingGiftCount > 0 ? SettleEntryRoute.UnlockReveal : SettleEntryRoute.NoPackEnd;
	}

	/// <summary>The pack panel draws only when picks can actually claim something (R16).</summary>
	public static bool PackPanelShown(int pickCount, bool somethingToUnlock)
	{
		return pickCount > 0 && somethingToUnlock;
	}

	/// <summary>
	/// The borrowed button's label (R5/R16): 下一卡包 only while another pick can still claim
	/// something; the last pick and an exhausted pool both read 开始新局 and exit on press.
	/// </summary>
	public static string ForwardLabel(bool picksRemain, bool somethingLeftToUnlock)
	{
		return picksRemain && somethingLeftToUnlock ? NextPackText : StartNewRunText;
	}

	/// <summary>
	/// Bottom edge of the pack panel: identical to ShopSectionPanels.FitPanel's bottom for the same
	/// row count (lowest card face bottom minus the shared bottomPadding).
	/// </summary>
	public static float PackPanelBottomFor(Layout layout, float faceScale, float topPadding, float headerHeight,
		float bottomPadding, int packRows = 1, float rowPitch = 0f)
	{
		float lastRowY = PackFirstRowCenterYFor(layout, faceScale, topPadding, headerHeight) - (Mathf.Max(1, packRows) - 1) * rowPitch;
		float belowHalfH = ShopSectionPanels.FaceBelowHalfHeightFactor * faceScale;
		return lastRowY - belowHalfH - bottomPadding;
	}

	/// <summary>Pack label row center for row 0, centered in the band between the pack face and the FitPanel bottom.</summary>
	public static float PackLabelCenterYFor(Layout layout, float faceScale, float topPadding, float headerHeight, float bottomPadding)
	{
		float row0Y = PackFirstRowCenterYFor(layout, faceScale, topPadding, headerHeight);
		float packHalfH = PackHalfHeightFor(layout, faceScale);
		float panelInnerHalfH = ShopSectionPanels.FaceBelowHalfHeightFactor * faceScale + bottomPadding;
		return row0Y - (packHalfH + panelInnerHalfH) * 0.5f;
	}

	/// <summary>卡组 panel top (stage-local): under the lowest pack row, or under the LV row when it is hidden.</summary>
	public static float DeckPanelTopFor(Layout layout, bool panelShown, float faceScale, float topPadding,
		float headerHeight, float bottomPadding, int packRows = 1, float rowPitch = 0f)
	{
		return panelShown
			? PackPanelBottomFor(layout, faceScale, topPadding, headerHeight, bottomPadding, packRows, rowPitch) - layout.deckGap
			: -layout.lvRowHeight - layout.hiddenDeckGap;
	}

	/// <summary>商店升级 panel top (stage-local): level with the pack panel while shown, else with the deck panel.</summary>
	public static float UpgradesPanelTopFor(Layout layout, bool panelShown)
	{
		return -layout.lvRowHeight - (panelShown ? layout.panelTopGap : layout.hiddenDeckGap);
	}

	/// <summary>Roster display names (the 升级 pack face); non-empty Inspector displayName wins.</summary>
	public string MetaName(string id)
	{
		return MetaName(id, _cfg);
	}

	public static string MetaName(string id, MetaConfigSO cfg)
	{
		// Single naming exit: the compendium renders the same base name, so the fallback switch
		// lives in MetaCardDisplayName and this seam only forwards (LV suffixing happens at face
		// build, not here).
		return MetaCardDisplayName.RosterBaseName(cfg, id);
	}

	// ------------------------------------------------------------------ stage build

	private static Sprite SpriteOf() { return ShopUXManager.Instance != null ? ShopUXManager.Instance.chromeSprite : null; }
	private static TMP_FontAsset FontOf() { return ShopUXManager.Instance != null ? ShopUXManager.Instance.chromeFont : null; }
	private static TMP_FontAsset BoldFontOf()
	{
		TMP_FontAsset font = ShopUXManager.Instance != null && ShopUXManager.Instance.panels != null
			? ShopUXManager.Instance.panels.boldFont : null;
		if (font == null) font = Resources.Load<TMP_FontAsset>("Fonts & Materials/RobotoCondensed-Bold SDF");
		return font;
	}

	private static float PanelTopPad()
	{
		var ux = ShopUXManager.Instance;
		return ux != null && ux.panels != null ? ux.panels.topPadding : 0.35f;
	}

	private static float PanelBottomPad()
	{
		var ux = ShopUXManager.Instance;
		return ux != null && ux.panels != null ? ux.panels.bottomPadding : 0.5f;
	}

	private static float PanelHeaderHeight()
	{
		var ux = ShopUXManager.Instance;
		return ux != null && ux.panels != null ? ux.panels.headerHeight : 1.2f;
	}

	private static float PanelHeaderFontSize()
	{
		var ux = ShopUXManager.Instance;
		return ux != null && ux.panels != null ? ux.panels.headerFontSize : 3.2f;
	}

	private static float PanelHeaderLeftMargin()
	{
		var ux = ShopUXManager.Instance;
		return ux != null && ux.panels != null ? ux.panels.headerLeftMargin : 0.25f;
	}

	private static float PanelSidePad()
	{
		var ux = ShopUXManager.Instance;
		return ux != null && ux.panels != null ? ux.panels.sidePadding : 0.55f;
	}

	private static float PanelHeaderRightMargin()
	{
		var ux = ShopUXManager.Instance;
		return ux != null && ux.panels != null ? ux.panels.headerRightMargin : 0.25f;
	}

	private static float PanelCounterUsedFontSize()
	{
		var ux = ShopUXManager.Instance;
		return ux != null && ux.panels != null ? ux.panels.counterUsedFontSize : 10f;
	}

	private static float PanelCounterTotalFontSize()
	{
		var ux = ShopUXManager.Instance;
		return ux != null && ux.panels != null ? ux.panels.counterTotalFontSize : 5f;
	}

	private static Vector2 PanelCounterUsedOffset()
	{
		var ux = ShopUXManager.Instance;
		return ux != null && ux.panels != null ? ux.panels.counterUsedOffset : new Vector2(-1.0f, 0f);
	}

	private static Vector2 PanelCounterTotalOffset()
	{
		var ux = ShopUXManager.Instance;
		return ux != null && ux.panels != null ? ux.panels.counterTotalOffset : Vector2.zero;
	}

	private float FaceScaleForPanel()
	{
		var ux = ShopUXManager.Instance;
		return ux != null && ux.physCardSize.x > 0f ? ux.physCardSize.x : _sz.x;
	}

	// The settle labels follow the section panels' bold ruling (ShopSectionPanels.ApplySharedStyle):
	// a wired bold SDF asset carries the weight itself, unwired bold falls back to TMP synthetic
	// bold on the regular asset — never both.
	private void ResolveLabelFont(TMP_FontAsset chromeFont, out TMP_FontAsset labelFont, out FontStyles labelStyle)
	{
		var ux = ShopUXManager.Instance;
		bool bold = ux != null && ux.panels != null && ux.panels.fontBold;
		TMP_FontAsset boldFont = ux != null && ux.panels != null ? ux.panels.boldFont : null;
		labelFont = bold && boldFont != null ? boldFont : chromeFont;
		labelStyle = bold && boldFont == null ? FontStyles.Bold : FontStyles.Normal;
	}

	private float ColumnCenterX()
	{
		var ux = ShopUXManager.Instance;
		return ux != null ? ux.playerDeckPos.x : 0f;
	}

	private float ColumnContentTop()
	{
		var ux = ShopUXManager.Instance;
		float itemY = ux != null ? ux.shopItemPos.y : 0f;
		float faceScale = ux != null ? ux.physCardSize.x : _sz.x;
		return ContentTopY(itemY, faceScale, PanelTopPad(), PanelHeaderHeight());
	}

	private float ColumnHalfWidth()
	{
		var ux = ShopUXManager.Instance;
		float xOffset = ux != null ? ux.xOffset : 2.9f;
		float faceScale = ux != null ? ux.physCardSize.x : _sz.x;
		return ColumnHalfWidth(xOffset, faceScale, PanelSidePad());
	}

	private int PackColumnCount()
	{
		var ux = ShopUXManager.Instance;
		return Mathf.Max(1, ux != null ? ux.objPerRow : 3);
	}

	private float PackColumnPitch()
	{
		var ux = ShopUXManager.Instance;
		return ux != null ? ux.xOffset : 2.9f;
	}

	private float PackRowPitch()
	{
		var ux = ShopUXManager.Instance;
		return ux != null ? ux.yOffset : 4.5f;
	}

	private void FitPackPanelToRow(int packCount)
	{
		if (_packPanel == null) return;
		float panelTop = -layout.lvRowHeight - layout.panelTopGap;
		int rows = Mathf.Max(1, PackGridRowCount(packCount, PackColumnCount()));
		float panelBottom = PackPanelBottomFor(layout, FaceScaleForPanel(), PanelTopPad(), PanelHeaderHeight(),
			PanelBottomPad(), rows, PackRowPitch());
		_packPanel.transform.localPosition = new Vector3(0f, (panelTop + panelBottom) * 0.5f, PanelZ);
		_packPanel.size = new Vector2(ColumnHalfWidth() * 2f, panelTop - panelBottom);
	}

	/// <summary>
	/// A pick can grow from 3 to 4/5 offers: resize the pack panel and re-pin the deck band
	/// below its new bottom before building the next row.
	/// </summary>
	private void ApplyPackRowLayout(int packCount)
	{
		FitPackPanelToRow(packCount);
		var ux = ShopUXManager.Instance;
		if (ux == null) return;
		int rows = Mathf.Max(1, PackGridRowCount(packCount, PackColumnCount()));
		float stageTop = ColumnContentTop() + layout.topInset;
		float deckTop = stageTop + DeckPanelTopFor(layout, true, FaceScaleForPanel(), PanelTopPad(), PanelHeaderHeight(),
			PanelBottomPad(), rows, PackRowPitch());
		float upgradesTop = stageTop + UpgradesPanelTopFor(layout, true);
		bool changed = !ShopUXManager.SettleDeckPanelTopY.HasValue
			|| Mathf.Abs(ShopUXManager.SettleDeckPanelTopY.Value - deckTop) > 0.0001f
			|| !ShopUXManager.SettleUpgradesPanelTopY.HasValue
			|| Mathf.Abs(ShopUXManager.SettleUpgradesPanelTopY.Value - upgradesTop) > 0.0001f;
		ShopUXManager.SettleDeckPanelTopY = deckTop;
		ShopUXManager.SettleUpgradesPanelTopY = upgradesTop;
		if (changed) ux.RelayoutAll();
	}

	private void BuildStage()
	{
		KillRevealDimFade();
		_dim = null;
		_revealDimVisible = false;
		EndDimChrome();
		_confirmButton = null;
		if (_stage != null) Destroy(_stage.gameObject);
		var root = new GameObject("ShopSettleStage");
		_stage = root.transform;
		_stage.SetParent(transform, false);
		_stage.localPosition = new Vector3(ColumnCenterX(), ColumnContentTop() + layout.topInset, 0f);

		Sprite sprite = SpriteOf();
		TMP_FontAsset font = FontOf();
		if (sprite == null || font == null)
		{
			TestManager.LogWarning("[ShopSettle] chrome sprite/font missing - stage visuals skipped");
			_stageOk = false;
			return;
		}
		_stageOk = true;

		// VISUAL-FIX(2026-12-18): the settle 卡包 header was rendered behind the first pack row,
		//   so the authored-size pack face covered every glyph.
		//   Cause:    the 12-17 full-size wrap layout kept packRel -3.2, whose pack top (-1.51)
		//             crossed the header rect (-1.73 +/- 0.45) while pack faces at z -0.30 drew
		//             nearer than the header at -0.26.
		//   Affects:  Pack row / labels / panel bottom / deck pin (the fixed packRel/labelRel offsets
		//             were superseded on 2026-12-27 by FitPanel-derived helpers; see VISUAL-FIX(2026-12-27)
		//             on ApplyPackHeader); the title stays above the first pack row.
		//   Regress:  Play: settle with >=1 pack - 卡包 title is readable above the first row,
		//             pack faces clear the header band, labels/panel/deck follow the lower rows,
		//             and claiming a pack still flies cards from the clicked slot.
		// VISUAL-FIX(2026-12-14): the settle stage was a centered modal over a page dim — the 卡包
		//   panel landed across the column seam and over the 商店升级 panel's empty-slot frames, and
		//   the 0-pack branch drew an empty panel with a "0/ 0" counter
		//   Cause:    stage root at x = 0 with width max(9.4, pack row), ignoring the page's two
		//             columns; the 0-pack branch reused the same stage
		//   Affects:  ShopSettleMode.BuildStage / BuildPacks / RenderPick (visual layer only; the
		//             TryActivate / Exit seams are untouched)
		//   Regress:  Play: end a run that granted picks - LV row / 卡包 panel / 卡组 panel stack in
		//             the left column, 商店升级 untouched on the right, no dim; end a run with 0 picks -
		//             no 卡包 panel, 卡组 directly under the XP bar, 开始新局 lit; a 4-pack row stays
		//             inside the column
		float halfW = ColumnHalfWidth();
		BuildLvRow(sprite, font, halfW);

		// VISUAL-FIX(2026-12-15): the settle pack panel kept an empty footer band after the
		//   planned footer buttons were removed — the label row to panel bottom gap was 1.38
		//   instead of the Shop/Deck/Upgrades panels' shared bottomPadding
		//   Cause:    BuildStage and DeckPanelTopFor used a fixed panelHeight (6.0f)
		//   Affects:  ShopSettleMode.BuildStage / DeckPanelTopFor (卡包 panel bottom + 卡组 pin;
		//             label-bottom offset superseded on 2026-12-27 by FitPanel lowest-card-face formula,
		//             see VISUAL-FIX(2026-12-27) on ApplyPackHeader)
		//   Regress:  Play: end a run with picks — the 卡包 panel ends bottomPadding (0.8 in the
		//             scene) below the label row and 卡组 starts deckGap (0.37) under the panel,
		//             with no extra empty band; the 0-pack layout is unchanged
		float panelTop = -layout.lvRowHeight - layout.panelTopGap;
		int entryRows = Mathf.Max(1, PackGridRowCount(EntryPackCount(), PackColumnCount()));
		float panelBottom = PackPanelBottomFor(layout, FaceScaleForPanel(), PanelTopPad(), PanelHeaderHeight(),
			PanelBottomPad(), entryRows, PackRowPitch());
		float panelHeight = panelTop - panelBottom;
		_packPanel = ShopWorldWidgets.CreateSliced(_stage, "PackPanel", sprite, GameColorPalette.ShopPanelBgColor,
			new Vector3(0f, (panelTop + panelBottom) * 0.5f, PanelZ),
			new Vector2(halfW * 2f, panelHeight));
		_header = CreateHeader(font);
	}

	private void BuildLvRow(Sprite sprite, TMP_FontAsset font, float halfW)
	{
		TMP_FontAsset labelFont;
		FontStyles labelStyle;
		ResolveLabelFont(font, out labelFont, out labelStyle);

		float w = halfW * 2f;
		float rowCenterY = -layout.lvRowHeight * 0.5f;
		_lvChip = ShopWorldWidgets.CreateChip(_stage, "LvChip", sprite, labelFont,
			layout.lvChipWidth, layout.lvRowHeight, layout.lvFontSize, true);
		_lvChip.transform.localPosition = new Vector3(
			-w * 0.5f + layout.lvChipWidth * 0.5f, rowCenterY, PanelZ - 0.03f);
		ApplyChipStyle(_lvChip, labelStyle);

		float trackLeft = -w * 0.5f + layout.lvChipWidth + layout.lvChipGap;
		_xpTrackLeft = trackLeft;
		_xpTrackW = w * 0.5f - trackLeft;
		ShopWorldWidgets.CreateSliced(_stage, "XpTrack", sprite, GameColorPalette.ShopPanelBgColor,
			new Vector3(trackLeft + _xpTrackW * 0.5f, rowCenterY, PanelZ - 0.03f),
			new Vector2(_xpTrackW, layout.lvRowHeight));
		_xpRadius = SpriteRadius(sprite);
		_xpCap = ShopWorldWidgets.CreateSliced(_stage, "XpCap", sprite, GameColorPalette.ChipTextColor,
			new Vector3(trackLeft, rowCenterY, PanelZ - 0.04f), new Vector2(0.02f, layout.lvRowHeight));

		var bodyGo = new GameObject("XpBody", typeof(SpriteRenderer));
		bodyGo.transform.SetParent(_stage, false);
		_xpBody = bodyGo.GetComponent<SpriteRenderer>();
		_xpBody.sprite = UnitSprite();
		_xpBody.color = GameColorPalette.ChipTextColor;
		_xpBody.transform.localPosition = new Vector3(trackLeft, rowCenterY, PanelZ - 0.05f);
		ApplyXpFill();
	}

	// The XP fill needs two sprites because a sliced fill rounds BOTH ends: the sliced cap carries
	// the rounded start, the flat-scaled unit sprite gives the flat leading edge.
	private static Sprite UnitSprite()
	{
		if (_unitSprite == null)
			_unitSprite = Sprite.Create(Texture2D.whiteTexture, new Rect(0f, 0f, 4f, 4f),
				new Vector2(0.5f, 0.5f), 4f);
		return _unitSprite;
	}

	private static float SpriteRadius(Sprite sprite)
	{
		return sprite != null && sprite.pixelsPerUnit > 0f ? sprite.border.x / sprite.pixelsPerUnit : 0.08f;
	}

	private static void ApplyChipStyle(HudChip chip, FontStyles style)
	{
		if (style == FontStyles.Normal || chip == null) return;
		TextMeshPro label = chip.GetComponentInChildren<TextMeshPro>(true);
		if (label != null) label.fontStyle = style;
	}

	private TextMeshPro CreateHeader(TMP_FontAsset font)
	{
		TMP_FontAsset labelFont;
		FontStyles labelStyle;
		ResolveLabelFont(font, out labelFont, out labelStyle);
		TextMeshPro header = ShopWorldWidgets.CreateWorldLabel(_stage, "Header", labelFont, string.Empty,
			PanelHeaderFontSize(), GameColorPalette.TooltipTextColor, TextAlignmentOptions.Left,
			new Vector2(6f, PanelHeaderHeight()), new Vector2(0f, 0.5f), Vector3.zero);
		_headerCounterUsed = ShopWorldWidgets.CreateWorldLabel(_stage, "HeaderCounterUsed", labelFont, string.Empty,
			PanelCounterUsedFontSize(), GameColorPalette.TooltipTextColor, TextAlignmentOptions.Right,
			new Vector2(4f, PanelHeaderHeight()), new Vector2(1f, 0.5f), Vector3.zero);
		_headerCounterTotal = ShopWorldWidgets.CreateWorldLabel(_stage, "HeaderCounterTotal", labelFont, string.Empty,
			PanelCounterTotalFontSize(), GameColorPalette.TooltipTextColor, TextAlignmentOptions.Right,
			new Vector2(4f, PanelHeaderHeight()), new Vector2(1f, 0.5f), Vector3.zero);
		ApplyPackHeader(false, false, 0, 0);
		return header;
	}

	// VISUAL-FIX(2026-12-27): the pack header drew one combined TMP ("卡包 1/3" via <size> tag) below the
	//   panel header band, and the pack panel was taller than FitPanel for the same row count.
	//   Cause:    ApplyEntryFrame / RenderPick wrote a combined title+counter string into one _header positioned
	//             below the LV row's old formula instead of the shared header-band anchor, and
	//             PackPanelBottomFor measured bottomPadding from the label row instead of the lowest
	//             card face bottom (FitPanel's formula). A saved entry-anim frame at _entryCrossed == 0
	//             also blanked the title text even though the title belongs on screen from entry.
	//   Affects:  ShopSettleMode.ApplyPackHeader / PackFirstRowCenterYFor / PackPanelBottomFor /
	//             PackLabelCenterYFor / BuildPacks / DeckPanelTopFor; header labels mirror
	//             ShopSectionPanels.FitPanel (title "卡包" + counterUsed "01/" + counterTotal "03").
	//   Regress:  EditMode: ShopSettleModeTests PackHeaderAndCounter_* and PackPanelHeightAndDeckPin_*
	//             and PackFaces_StartBelowTheHeaderBand_AtAuthoredSize. Play: 卡包 header sits at the
	//             same panel-top/header-band relative offset and uses the same font sizes as 卡组's
	//             header + 03/05 counter; panel height matches 卡组 for the same row count.
	//   Related:  RC-20261227-settle-pack-panel-header-parity.md
	private void ApplyPackHeader(bool panelShown, bool showCounter, int currentPick, int totalPicks)
	{
		if (_header == null && _headerCounterUsed == null && _headerCounterTotal == null) return;
		TMP_FontAsset labelFont;
		FontStyles labelStyle;
		ResolveLabelFont(FontOf(), out labelFont, out labelStyle);

		float headerHeight = PanelHeaderHeight();
		float headerY = -layout.lvRowHeight - layout.panelTopGap - headerHeight * 0.5f;
		float halfW = ColumnHalfWidth();
		var headerPos = new Vector3(-halfW + PanelHeaderLeftMargin(), headerY, HeaderZ);
		Vector3 anchor = new Vector3(halfW - PanelHeaderRightMargin(), headerY, HeaderZ);
		Vector3 usedPos = anchor + (Vector3)PanelCounterUsedOffset();
		Vector3 totalPos = anchor + (Vector3)PanelCounterTotalOffset();

		StylePackHeaderLabel(_header, labelFont, labelStyle, PanelHeaderFontSize(), TextAlignmentOptions.Left,
			new Vector2(0f, 0.5f), headerPos, new Vector2(6f, headerHeight));
		StylePackHeaderLabel(_headerCounterUsed, labelFont, labelStyle, PanelCounterUsedFontSize(), TextAlignmentOptions.Right,
			new Vector2(1f, 0.5f), usedPos, new Vector2(4f, headerHeight));
		StylePackHeaderLabel(_headerCounterTotal, labelFont, labelStyle, PanelCounterTotalFontSize(), TextAlignmentOptions.Right,
			new Vector2(1f, 0.5f), totalPos, new Vector2(4f, headerHeight));

		if (_header != null)
		{
			_header.gameObject.SetActive(panelShown);
			_header.text = panelShown ? PackHeaderTitle : string.Empty;
		}
		bool countersShown = panelShown && showCounter;
		if (_headerCounterUsed != null)
		{
			_headerCounterUsed.gameObject.SetActive(countersShown);
			_headerCounterUsed.text = countersShown ? ShopSectionPanels.FormatCounterUsed(currentPick) : string.Empty;
		}
		if (_headerCounterTotal != null)
		{
			_headerCounterTotal.gameObject.SetActive(countersShown);
			_headerCounterTotal.text = countersShown ? ShopSectionPanels.FormatCounterTotal(totalPicks) : string.Empty;
		}
		RefreshSettleRerollButton(panelShown, showCounter);
	}

	private static void StylePackHeaderLabel(TextMeshPro tmp, TMP_FontAsset font, FontStyles style, float fontSize,
		TextAlignmentOptions alignment, Vector2 pivot, Vector3 localPosition, Vector2 sizeDelta)
	{
		if (tmp == null) return;
		if (font != null) tmp.font = font;
		tmp.fontSize = fontSize;
		tmp.fontStyle = style;
		tmp.color = GameColorPalette.TooltipTextColor;
		tmp.alignment = alignment;
		tmp.rectTransform.pivot = pivot;
		tmp.rectTransform.sizeDelta = sizeDelta;
		tmp.transform.localPosition = localPosition;
	}

	// ------------------------------------------------------------------ pick row

	private void RenderPick()
	{
		// VISUAL-FIX(2026-12-26): a finished/exhausted pick walk (or a re-entered shop with a
		//   restored session) exited the settle mode from inside RenderPick and stranded
		//   un-obtained fixed unlock tiles.
		//   Cause:    RenderPick treated _session == null / AllClaimed / IsExhausted as an Exit()
		//             trigger, and !FixedUnlocksPresented suppressed re-presenting un-obtained
		//             fixed tiles after a partial reveal or resume.
		//   Affects:  ShopSettleMode.RenderPick / Activate resume routing; OnForward / Exit remain
		//             the only user-driven settle exit paths (besides failed stage build)
		//   Regress:  EditMode: ShopSettleModeTests RouteForSession / PendingFixedUnlocksForSession /
		//             RenderPick routing tests; Play: OLM-4/5/10 and OLR-6a/6b stay exit-free until
		//             开始新局 is clicked
		//   Related:  user ruling 5A (PendingSettlement persists until Exit);
		//             plan-meta-fixed-unlock-cards-2026-12-21.md §4.4/§9
		ClearPacks();
		ClearSpread();

		if (_session == null)
		{
			ShowNoPack();
			return;
		}

		SettleEntryRoute route = RouteForSession(_session, _panelShown, IsExhausted(), PendingFixedUnlockIds().Count, PendingGiftsForReveal().Count);
		if (route == SettleEntryRoute.UnlockReveal) { ShowFixedUnlockReveal(); return; }
		if (route == SettleEntryRoute.NoPackEnd) { ShowNoPack(); return; }

		_endState = false;
		if (_packPanel != null) _packPanel.gameObject.SetActive(true);
		ApplyPackHeader(true, true, _session.CurrentPick + 1, _session.Picks.Count);
		RefreshBar(CompletedPicks(_session));
		SetForward(false);
		List<MetaOffer> row = _session.Picks[_session.CurrentPick].Row;
		ApplyPackRowLayout(row != null ? row.Count : 0);
		BuildPacks(row);
	}

	// Synchronous zero-spawn retries (claimed materialized nothing or no tile could be built) can
	// loop forever when RenderPick routes back into a zero-spawn reveal; cap retries and land on a
	// non-recursive end/unlock screen instead. Exit is never a fallback here.
	private void RetryRenderPick()
	{
		if (_renderRetryDepth >= 2)
		{
			ShowNoPackOrUnlockReveal();
			return;
		}
		_renderRetryDepth++;
		try { RenderPick(); }
		finally { _renderRetryDepth--; }
	}

	private void RefreshBar(int lv)
	{
		if (_lvChip == null) return;
		_lvChip.SetText("LV" + Mathf.Min(lv, 31));
		ApplyXpFill();
	}

	private void ApplyXpFill()
	{
		if (_xpCap == null || _xpBody == null) return;
		PaintXp(XpBar01(MetaProgressStore.Current, _cfg));
	}

	private void ApplyXpFillValues(float careerXp, int picksGranted)
	{
		if (_xpCap == null || _xpBody == null) return;
		PaintXp(XpBar01(careerXp, picksGranted, _cfg));
	}

	// VISUAL-FIX(2026-12-27): the XP bar never painted completely full at 100% (stopped one radius
	//   short of the track's right end) and still drew a small rounded stub on a freshly reset 0% bar.
	//   Cause:    PaintXp clamped fill width to _xpTrackW - r, shortening the body by r at frac=1 so the
	//             rounded end no longer met the track end; and it always clamped fill >= 2r without hiding
	//             the renderers at frac=0, leaving a 2r pill sitting on the empty track between segments.
	//   Affects:  ShopSettleMode.PaintXp (both ApplyXpFill at rest and entry-animation frames)
	//   Regress:  EditMode: ShopSettleModeTests.PaintXp_FullFillCoversWholeTrack_ZeroFillDrawsNothing plus
	//             the entry hold-full tests. Play: full bar covers track end-to-end flush; 0% bar shows no
	//             residue; 0<frac<=2r/trackW still draws a minimum rounded cap; frac>2r/trackW is linear.
	//   Related:  RC-20261227-settle-xp-bar-hold-full-segment.md
	private void PaintXp(float frac)
	{
		if (_xpCap == null || _xpBody == null) return;
		bool visible = frac > 0f;
		_xpCap.enabled = visible;
		_xpBody.enabled = visible;
		if (!visible) return;
		float r = _xpRadius;
		float fill = Mathf.Clamp(_xpTrackW * frac, 2f * r, _xpTrackW);
		float centerY = -layout.lvRowHeight * 0.5f;
		float capW = Mathf.Min(fill, 2f * r);
		_xpCap.size = new Vector2(capW, layout.lvRowHeight);
		_xpCap.transform.localPosition = new Vector3(
			_xpTrackLeft + capW * 0.5f, centerY, _xpCap.transform.localPosition.z);
		float bodyW = fill - r;
		_xpBody.transform.localScale = new Vector3(bodyW, layout.lvRowHeight, 1f);
		_xpBody.transform.localPosition = new Vector3(
			_xpTrackLeft + r + bodyW * 0.5f, centerY, _xpBody.transform.localPosition.z);
	}

	private void BuildPacks(List<MetaOffer> row)
	{
		Sprite sprite = SpriteOf();
		TMP_FontAsset font = FontOf();
		if (sprite == null || font == null || row == null) return;
		TMP_FontAsset labelFont;
		FontStyles labelStyle;
		ResolveLabelFont(font, out labelFont, out labelStyle);

		float packW = CardFaceWidthFactor * _sz.x * layout.packScaleFactor;
		float packH = CardFaceHeightFactor * _sz.y * layout.packScaleFactor;
		float faceScale = FaceScaleForPanel();
		float row0Y = PackFirstRowCenterYFor(layout, faceScale, PanelTopPad(), PanelHeaderHeight());
		float labelRow0Y = PackLabelCenterYFor(layout, faceScale, PanelTopPad(), PanelHeaderHeight(), PanelBottomPad());
		int columns = PackColumnCount();
		float columnPitch = PackColumnPitch();
		float rowPitch = PackRowPitch();
		int pickIndex = _session.FirstPickIndex + _session.CurrentPick;
		for (int i = 0; i < row.Count; i++)
		{
			int index = i;
			var offer = row[i];
			string text = OfferLabel(offer);
			Vector2 offset = PackSlotOffset(i, columns, columnPitch, rowPitch);
			float x = offset.x;
			float packY = row0Y + offset.y;
			float labelY = labelRow0Y + offset.y;

			SpriteRenderer packFace;
			ShopWorldWidgets.CreateWorldFace(_stage, "Pack" + i, sprite, GameColorPalette.OwnerCardColor,
				new Vector3(x, packY, PackZ), new Vector2(packW, packH),
				layout.packRestShadow, out packFace);
			_packFaceRoots.Add(packFace.transform.parent.parent);
			BuildStack(packFace.transform.parent, sprite, packW, packH, PackDepth(offer, pickIndex, _cfg));

			var button = ShopWorldWidgets.CreateWorldButton(_stage, "PackLabel" + i, labelFont, sprite, text,
				x, labelY, layout.labelWidth, layout.labelHeight, layout.labelFontSize,
				0.06f, 0.1f, out TextMeshPro labelTmp);
			button.transform.localPosition = new Vector3(x, labelY, LabelZ);
			button.SetWorldAction(() => OnChoosePack(index));
			button.hoverText = "选择";
			float labelFaceW = layout.labelWidth;
			if (labelTmp != null)
			{
				// Probe the preferred width BEFORE the final SetText: GetPreferredValues(string)
				// measures in place and clobbers TMP's internal text array, and the plain text
				// setter early-outs on an identical string — only SetText re-parses for sure.
				Vector2 preferred = labelTmp.GetPreferredValues(text);
				float rectW = Mathf.Min(preferred.x + 0.3f, columnPitch - 0.15f);
				labelTmp.rectTransform.sizeDelta = new Vector2(rectW, layout.labelHeight);
				labelTmp.enableAutoSizing = true;
				labelTmp.fontSizeMin = 1.5f;
				labelTmp.fontSizeMax = layout.labelFontSize;
				labelTmp.SetText(text);
				// The face follows the fitted label but never drops under the base width.
				labelFaceW = Mathf.Max(layout.labelWidth, rectW);
			}
			button.ConfigureWorldFaceSize(new Vector2(labelFaceW, layout.labelHeight), Vector2.zero);

			_packButtons.Add(button);
			_packLabels.Add(labelTmp);
			_packNames.Add(text);
		}
	}

	/// <summary>Card backs peeking out behind the face — the shop's duplicate-stack rhythm.</summary>
	private static void BuildStack(Transform visual, Sprite sprite, float packW, float packH, int depth)
	{
		if (visual == null) return;
		for (int layer = depth - 1; layer >= 1; layer--)
		{
			Color tint = Color.Lerp(GameColorPalette.OwnerCardColor, GameColorPalette.CardShadowColor,
				0.12f * layer);
			ShopWorldWidgets.CreateSliced(visual, "Back" + layer, sprite, tint,
				new Vector3(-0.1f * layer, 0.1f * layer, 0.02f + 0.008f * layer),
				new Vector2(packW, packH));
		}
	}

	private void ClearPacks()
	{
		foreach (var button in _packButtons)
		{
			if (button == null) continue;
			button.gameObject.SetActive(false);
			Destroy(button.gameObject);
		}
		foreach (var faceRoot in _packFaceRoots)
			if (faceRoot != null) Destroy(faceRoot.gameObject);
		_packButtons.Clear();
		_packFaceRoots.Clear();
		_packLabels.Clear();
		_packNames.Clear();
	}

	// ------------------------------------------------------------------ claim + reveal

	private void OnChoosePack(int offerIndex)
	{
		if (GamePause.GameplayBlocked) return;
		if (_session == null || _session.AllClaimed) return;
		var pick = _session.Picks[_session.CurrentPick];
		if (offerIndex < 0 || offerIndex >= pick.Row.Count) return;
		var offer = pick.Row[offerIndex];
		Vector2 packOffset = PackSlotOffset(offerIndex, PackColumnCount(), PackColumnPitch(), PackRowPitch());
		float row0Y = PackFirstRowCenterYFor(layout, FaceScaleForPanel(), PanelTopPad(), PanelHeaderHeight());
		Vector3 from = new Vector3(packOffset.x, row0Y + packOffset.y, SpreadZ) + _stage.position;

		var claimed = MetaSettleService.ClaimPick(_session, MetaProgressStore.Current,
			MetaPoolProvider.Build(_pool), _cfg, offerIndex, Rng.Channel(RngChannel.Meta));
		// MS-06: the pack is consumed and the reveal sequence (dim + spread) begins;
		// B-Confirm from the pack button stacks underneath per the v6 mix rules.
		Sfx.Play(SfxCue.MS06);
		ClearPacks();
		ShopInputGate.Block();
		_gateHeld = true;
		DOVirtual.DelayedCall(0.45f, ReleaseGate);
		RevealClaimed(claimed, offer, from);
	}

	// VISUAL-FIX(2026-12-16): the settle reveal spread landed back on the squeezed pack row inside
	//   the left column and the world stayed undimmed, so there was no screen-centered reveal.
	//   Cause:    RevealClaimed reused the pack row's fitted pitch and never read the live camera;
	//             the 12-14 left-column rework also removed the earlier page dim.
	//   Affects:  ShopSettleMode.RevealClaimed / ShowRevealDim / FlySpreadAway; ShopUXManager's
	//             wheel gate (reveal-only lock)
	//   Regress:  Play: pick a pack at rest and after scrolling the deck view down — the dim
	//             covers the full viewport, the cards land centered at normal enlarge scale,
	//             the wheel holds until fade-out completes, owned deck/Upgrades cards stay
	//             inert behind it (VISUAL-FIX(2026-12-17) below), and a no-pack run-end has no dim.
	private void RevealClaimed(List<string> claimed, MetaOffer offer, Vector3 from)
	{
		int n = claimed != null ? claimed.Count : 0;
		// Compute pending fixed unlocks BEFORE the empty-claim short-circuit: an offer that
		// materialized zero cards must not swallow the fixed unlock tiles riding this reveal.
		List<string> fixedIds = PendingFixedUnlockIds();
		List<ShopSelfPickPendingGift> gifts = PendingGiftsForReveal();
		if (n == 0 && fixedIds.Count == 0 && gifts.Count == 0) { RetryRenderPick(); return; }
		Camera cam = Camera.main;
		Vector3 stagePos = _stage != null ? _stage.position : Vector3.zero;
		Vector3 center = cam != null
			? cam.transform.position
			: stagePos + new Vector3(0f, PackFirstRowCenterYFor(layout, FaceScaleForPanel(), PanelTopPad(), PanelHeaderHeight()), 0f);
		float orthographicSize = cam != null ? cam.orthographicSize : 1f;
		float aspect = cam != null ? cam.aspect : 1f;
		var ux = ShopUXManager.Instance;
		float baseSpreadScale = ux != null && ux.physCardEnlargeSize > 0f ? ux.physCardEnlargeSize : _sz.x;
		// Fixed unlock tiles ride the FIRST effective reveal (plan §4.4.1): pitch and slots are
		// computed from the combined count up front (with n == 0 fixed tiles occupy slots 0..k-1);
		// ids stay un-obtained until each tile is flipped, so a retry re-mounts only the remainder.
		// Self-pick gift cards (G5/G7) ride the same spread right after the fixed unlock tiles, in
		// pending-gift order; they are ordinary passive cards (no unlock caption) and stay pending
		// until flipped, so a resume re-mounts only the unclaimed remainder.
		int total = n + fixedIds.Count + gifts.Count;
		float spreadScale, pitch;
		SpreadFitFor(total, baseSpreadScale, layout.spreadGap, orthographicSize * 2f * aspect,
			layout.spreadSideMargin, out spreadScale, out pitch);
		_revealSpreadScale = spreadScale;
		_spreadTotal = 0;
		_flipped = 0;
		for (int i = 0; i < n; i++)
		{
			Vector3 slot = new Vector3(SpreadSlotX(i, total, center.x, pitch), center.y,
				stagePos.z + SpreadZ);
			bool spawned = offer != null && offer.Kind == MetaOfferKind.Meta
				? SpawnTile(claimed[i], slot, spreadScale, i)
				: SpawnCard(claimed[i], slot, spreadScale, from, i);
			if (spawned) _spreadTotal++;
		}
		for (int j = 0; j < fixedIds.Count; j++)
		{
			Vector3 slot = new Vector3(SpreadSlotX(n + j, total, center.x, pitch), center.y,
				stagePos.z + SpreadZ);
			if (SpawnFixedUnlockTile(fixedIds[j], slot, spreadScale, n + j)) _spreadTotal++;
		}
		for (int k = 0; k < gifts.Count; k++)
		{
			int slotIndex = n + fixedIds.Count + k;
			Vector3 slot = new Vector3(SpreadSlotX(slotIndex, total, center.x, pitch), center.y,
				stagePos.z + SpreadZ);
			if (SpawnSelfPickGiftCard(gifts[k], slot, spreadScale, from, slotIndex)) _spreadTotal++;
		}
		// Nothing could be spawned (headless / unwired prefab): never strand the walk or auto-exit.
		if (_spreadTotal == 0) { RetryRenderPick(); return; }
		if (fixedIds.Count > 0 && _session != null)
		{
			_session.FixedUnlocksPresented = true;
			MetaProgressStore.Save();
		}
		// Let the last card finish its fly-in and spawn scale before the driver flips it.
		_autoSettleRevealAt = Time.unscaledTime + 0.5f + Mathf.Max(0, total - 1) * 0.07f;
		ShowRevealDim(center, orthographicSize, aspect);
	}

	private void ShowRevealDim(Vector3 center, float orthographicSize, float aspect)
	{
		KillRevealDimFade();
		if (_dim == null)
		{
			var go = new GameObject("SettleRevealDim");
			go.transform.SetParent(_stage, false);
			_dim = go.AddComponent<SpriteRenderer>();
			_dim.sprite = UnitSprite();
		}
		Rect rect = DimRect(center, orthographicSize, aspect);
		_dim.transform.localPosition = new Vector3(rect.center.x - _stage.position.x,
			rect.center.y - _stage.position.y, DimZ);
		_dim.transform.localScale = new Vector3(rect.width, rect.height, 1f);
		Color full = GameColorPalette.SettleDimColor;
		Color start = full;
		start.a = 0f;
		_dim.color = start;
		_dim.sortingOrder = RevealDimSortingOrder;
		_revealDimVisible = true;
		BeginDimChrome(center, orthographicSize);
		// VISUAL-FIX(2026-12-30): the settle row-reroll button stayed enabled under the reveal dim,
		//   and stayed disabled after the dim closed on the way back to the pick screen.
		//   Cause:    ShowRevealDim only flipped _revealDimVisible; RefreshSettleRerollButton (which
		//             reads that flag for canUse) was last called by ApplyPackHeader / OnSettleReroll,
		//             so the header button kept its enabled tint and press path while the dim disabled
		//             the rest of the chrome. On the way out, FlySpreadAway's RenderPick calls
		//             RefreshSettleRerollButton while the fade-out still holds _revealDimVisible
		//             true, so EndDimChrome re-syncs it once the dim reports closed.
		//   Affects:  ShopSettleMode.ShowRevealDim / EndDimChrome / RefreshSettleRerollButton /
		//             OnSettleReroll
		//   Regress:  Play: G5_SettleRerollReady preset, click a pack to open the reveal dim - the
		//             重掷 x 1 button turns disabled; pressing it under the dim changes nothing
		//             (RowRevision unchanged); flip/confirm back to the pick screen - it is enabled again.
		//   Related:  docs/OuterLoop_Design_Of_Record.md (G5 反悔); RC-20261230-g5-settle-reroll-dim-disable
		RefreshSettleRerollButton(_panelShown, _headerCounterUsed != null && _headerCounterUsed.gameObject.activeSelf);
		_dimFade = DOTween.To(() => _dim.color, color =>
		{
			if (_dim != null) _dim.color = color;
		}, full, Mathf.Max(0f, layout.dimFadeIn)).SetEase(Ease.Linear);
	}

	private void FadeRevealDimOut()
	{
		KillRevealDimFade();
		if (_dim == null) { _revealDimVisible = false; EndDimChrome(); return; }
		Color target = _dim.color;
		target.a = 0f;
		if (layout.dimFadeOut <= 0f || _dim.color.a <= 0f)
		{
			_dim.color = target;
			_revealDimVisible = false;
			EndDimChrome();
			return;
		}
		_dimFade = DOTween.To(() => _dim.color, color =>
		{
			if (_dim != null) _dim.color = color;
		}, target, layout.dimFadeOut).SetEase(Ease.Linear).OnComplete(() =>
		{
			if (_dim != null) _dim.color = target;
			_dimFade = null;
			_revealDimVisible = false;
			EndDimChrome();
		});
	}

	private void KillRevealDimFade()
	{
		if (_dimFade == null) return;
		_dimFade.Kill();
		_dimFade = null;
	}

	private void ClearRevealDim(bool dropReference)
	{
		KillRevealDimFade();
		if (_dim != null)
		{
			Color color = _dim.color;
			color.a = 0f;
			_dim.color = color;
		}
		_revealDimVisible = false;
		if (dropReference) _dim = null;
		EndDimChrome();
	}

	// VISUAL-FIX(2026-12-20): the settle reveal spread drew UNDER the shop chrome band.
	//   Cause:    spread cards/tiles sit at SpreadZ (-0.4) with sortingOrder 0; the authored
	//             chrome root is at z -98 and wins the camera-distance sort of the Default layer.
	//             The shop enlarge preview already avoids this (CardPhysObjScript.SetEnlargedSorting),
	//             but neither settle spawn path raised its renderers.
	//   Affects:  ShopSettleMode.SpawnCard / SpawnTile (whole spread lifetime, incl. FlySpreadAway);
	//             ShopWorldWidgets.AddSortingOrder
	//   Regress:  Play: claim a normal pack and a 升级 pack — every centered card/tile draws over
	//             the top chrome (leave-shop button, HP, money, chips) and flips normally; the
	//             reveal dim draws above chrome (order 20 vs 0) and below spread/confirm; next
	//             pack / new run leaves no residue (❚❚ sortingOrder restored); the shelf enlarge
	//             preview still sorts above the chrome with its shadow behind.
	//   Related:  VISUAL-FIX(2026-10-02) in CardPhysObjScript.SetEnlargedSorting;
	//             ShopUXManager.enlargedSortingOrder (shared boost, 50)
	// VISUAL-FIX(2027-01-01): settle normal-card backs had no hover while meta tiles lifted.
	//   Cause:    SpawnCard wired only the flip component; nothing lifted SettleCard_* backs or
	//             pinned their big shadow, so ordinary cards felt dead next to SettleTile_* /
	//             SettleUnlock_* in the same spread (inconsistent hover rule).
	//   Affects:  ShopSettleMode.SpawnCard (gifts included — SpawnSelfPickGiftCard routes here)
	//   Regress:  RC-20270101-settle-card-back-hover-lift: hover any face-down card in the
	//             settle spread — it lifts left-up with the tile feel, the big shadow stays
	//             pinned at the rest spot; leaving settles it home; flip/fly-away reset cleanly.
	//   Related:  ShopSettleCardHover; ShopSettleTileHover (tile rule)
	private bool SpawnCard(string typeID, Vector3 slot, float spreadScale, Vector3 from, int index, Action onFlippedOverride = null)
	{
		var ux = ShopUXManager.Instance;
		CardScript script = FindCardScript(typeID);
		if (ux == null || ux.physicalCardPrefab == null || script == null) return false;
		GameObject card = Instantiate(ux.physicalCardPrefab, from, Quaternion.identity, _stage);
		card.name = "SettleCard_" + typeID;
		_cards.Add(card);
		var phys = card.GetComponent<CardPhysObjScript>();
		if (phys == null) return false;
		ShopWorldWidgets.AddSortingOrder(card, ux.enlargedSortingOrder);
		phys.cardImRepresenting = script;
		// Same desc path as the shop shelf (VISUAL-FIX 2026-06-30): raw <dmg> placeholders otherwise.
		if (phys.cardDescPrint != null) phys.cardDescPrint.text = script.GetCardDescForDisplay();
		phys.SetPositionImmediate(from);
		phys.SetScaleImmediate(_sz * layout.packScaleFactor);
		phys.SetFaceUp(false, false);
		float delay = index * 0.07f;
		DOVirtual.DelayedCall(delay, () =>
		{
			if (phys != null) phys.SetTargetPosition(slot, Ease.OutCubic, 0.42f);
		});
		phys.SetTargetScale(Vector3.one * spreadScale, Ease.OutBack, 0.42f, delay);
		var flip = card.AddComponent<ShopSettleFlipCard>();
		flip.Bind(phys, onFlippedOverride ?? OnCardFlipped);
		_spreadFlips.Add(flip);
		// Same hover rule as the meta tiles (backs lift, shadow pins); the flip start and the
		// fly-away reset it (StartFlip / FlySpreadAway).
		var cardHover = card.AddComponent<ShopSettleCardHover>();
		cardHover.Bind(phys, flip);
		return true;
	}

	private bool SpawnTile(string metaId, Vector3 slot, float spreadScale, int index)
	{
		var ux = ShopUXManager.Instance;
		Sprite art = MetaCardFaceView.LoadArt(metaId);
		if (ux == null || ux.metaCardPrefab == null || art == null)
		{
			Debug.LogWarning("[ShopSettleMode] Missing meta card-face asset for '" + metaId + "'; tile skipped.");
			return false;
		}
		// Face name carries the tier this flip lands on: ClaimPick / the bypass path applied
		// AddMetaTier before the reveal mounts the spread, so MetaTier(id) IS the flipped level.
		int tier = MetaProgressStore.Current != null ? MetaProgressStore.Current.MetaTier(metaId) : 0;
		string displayName = MetaCardDisplayName.UpgradeDisplayName(_cfg, metaId, tier);
		return SpawnMetaTile("SettleTile_" + metaId, displayName, MetaCardFaceView.UpgradeCaption,
			MetaEffect(metaId), art, slot, spreadScale, index, OnCardFlipped);
	}

	/// <summary>
	/// Shared builder for upgrade and fixed-unlock faces. The prefab is the reveal face; a sliced
	/// back sits behind it for the flip, and the wrapper root keeps the collider/scale contract.
	/// </summary>
	private bool SpawnMetaTile(string nodeName, string displayName, string caption, string effectText,
		Sprite art, Vector3 slot, float spreadScale, int index, System.Action onFlipped)
	{
		var ux = ShopUXManager.Instance;
		Sprite backSprite = SpriteOf();
		if (ux == null || ux.metaCardPrefab == null || backSprite == null || art == null) return false;
		// The variant carries the physical root's authored 0.8 scale; _sz.x is that same
		// authoring unit, so restScale takes the face from authored to enlarged reveal size.
		float baseScale = Mathf.Max(0.0001f, _sz.x);
		float restScale = spreadScale / baseScale;
		var root = new GameObject(nodeName, typeof(BoxCollider2D));
		root.transform.SetParent(_stage, false);
		root.transform.position = slot;
		GameObject face = Instantiate(ux.metaCardPrefab, root.transform, false);
		face.name = "Face";
		var view = face.GetComponent<MetaCardFaceView>();
		if (view == null || !view.Apply(displayName, caption, effectText, art))
		{
			Debug.LogWarning("[ShopSettleMode] Meta card prefab is missing its face bindings; '" + nodeName + "' skipped.");
			Destroy(root);
			return false;
		}
		Vector2 size = view.MeasureFaceWorldSize();
		if (size.x <= 0f || size.y <= 0f)
		{
			Debug.LogWarning("[ShopSettleMode] Meta card prefab has no measurable face; '" + nodeName + "' skipped.");
			Destroy(root);
			return false;
		}
		face.SetActive(false);
		_tiles.Add(root);
		// VISUAL-FIX(2026-12-31): settle meta/unlock tile backs had 2.5x larger corner radius than normal cards.
		//   Cause:    Back sliced size was set to world-space face bounds while Back localScale stayed 1 under
		//             the wrapper root, instead of face sprite-local size scaled by the root-to-face factor.
		//   Affects:  ShopSettleMode.SpawnMetaTile (SettleTile_* upgrade and SettleUnlock_* fixed-unlock backs)
		//   Regress:  RC-20261231-settle-meta-tile-back-corner-radius: open a mixed pack with normal cards,
		//             meta upgrade cards and fixed unlocks; face-down corner radii match normal card backs,
		//             outer frame size and click area are unchanged, flips work, Next Pack and Start New Run
		//             advance without leftovers or errors.
		//   Related:  MetaCardParent.prefab, PhysicalCardParent.prefab, ShopWorldWidgets.CreateSliced
		Vector2 localSize = view.MeasureFaceLocalSize();
		if (localSize.x <= 0f || localSize.y <= 0f) localSize = size;
		var back = ShopWorldWidgets.CreateSliced(root.transform, "Back", backSprite,
			GameColorPalette.OwnerCardColor, new Vector3(0f, 0f, 0.02f), localSize);
		back.transform.localScale = new Vector3(size.x / localSize.x, size.y / localSize.y, 1f);
		// VISUAL-FIX(2027-01-01): face-down settle meta tiles had no drop shadow; normal cards keep
		//   one because CardPhysObjScript.BuildFlipRoot re-parents the prefab shadows onto the flip
		//   root, and this variant path skipped that step.
		//   Cause:    SpawnMetaTile built only Back + Face; the prefab's PhysicalCardBigShadow sits
		//             inside the (inactive) Face, so nothing shadowed the back before the flip.
		//   Affects:  ShopSettleMode.SpawnMetaTile (SettleTile_* / SettleUnlock_* BackShadow node)
		//   Regress:  RC-20270101-settle-meta-tile-back-shadow-hover-lift: open a settle spread —
		//             face-down tiles cast the normal card's big shadow (same sprite/color, offset
		//             and size ratio copied from the prefab node, behind the back, not covering
		//             neighbours); after the flip only the prefab's own shadow shows.
		//   Related:  ShopSettleTileHover; CardPhysObjScript.BuildFlipRoot; MetaCardParent.prefab
		CreateBackShadow(root.transform, face.transform, back);
		// The variant carries no CardPhysObjScript; raise the whole subtree here (inactive face included).
		ShopWorldWidgets.AddSortingOrder(root, ux.enlargedSortingOrder);
		var box = root.GetComponent<BoxCollider2D>();
		box.size = size;
		var flip = root.AddComponent<ShopSettleFlipCard>();
		flip.BindTile(back.gameObject, face, index * 0.07f, onFlipped, restScale);
		// Hover lift + shadow pinning (front-face rule) for the whole tile lifetime; the flip and
		// the fly-away own the root first and reset this component when they take over.
		var hover = root.AddComponent<ShopSettleTileHover>();
		hover.Bind(flip);
		_spreadFlips.Add(flip);
		return true;
	}

	/// <summary>
	/// Runtime stand-in for the face prefab's PhysicalCardBigShadow while the tile is face-down:
	/// same sprite/color, same node gap converted into root-local units via the actual local-scale
	/// chain, same size/scale contract as Back. The prefab's own node stays hidden with the Face
	/// until the flip hands over, so exactly one big shadow exists at any moment.
	/// </summary>
	private static SpriteRenderer CreateBackShadow(Transform root, Transform face, SpriteRenderer back)
	{
		SpriteRenderer prefabShadow = FindDeepChildRenderer(face, "PhysicalCardBigShadow");
		if (prefabShadow == null) return null;
		Transform prefabFace = FindDeepChildTransform(face, "PhysicalCardFace");
		Vector3 gap = prefabFace != null
			? prefabShadow.transform.localPosition - prefabFace.localPosition
			: prefabShadow.transform.localPosition;
		// The gap lives in the shadow's parent space; scale it into root-local units with the
		// real local-scale chain (face authored 0.8 today), never a hardcoded factor.
		Vector3 spaceScale = Vector3.one;
		for (Transform t = prefabShadow.transform.parent; t != null && t != root; t = t.parent)
			spaceScale = Vector3.Scale(spaceScale, t.localScale);
		SpriteRenderer shadow = ShopWorldWidgets.CreateSliced(root, "BackShadow",
			prefabShadow.sprite, prefabShadow.color,
			back.transform.localPosition + Vector3.Scale(gap, spaceScale), back.size);
		shadow.transform.localScale = back.transform.localScale;
		return shadow;
	}

	private static SpriteRenderer FindDeepChildRenderer(Transform root, string childName)
	{
		Transform found = FindDeepChildTransform(root, childName);
		return found != null ? found.GetComponent<SpriteRenderer>() : null;
	}

	private static Transform FindDeepChildTransform(Transform root, string childName)
	{
		for (int i = 0; i < root.childCount; i++)
		{
			Transform child = root.GetChild(i);
			if (child.name == childName) return child;
			Transform nested = FindDeepChildTransform(child, childName);
			if (nested != null) return nested;
		}
		return null;
	}

	/// <summary>Per-tier effect copy for the 升级 card face (amounts read from the config, never literals).</summary>
	public string MetaEffect(string id)
	{
		return MetaEffect(id, _cfg);
	}

	/// <summary>
	/// Non-empty Inspector roster effect formats {0} from the live per-tier config numbers;
	/// an empty effect or missing config falls back to the built-in switch templates.
	/// </summary>
	public static string MetaEffect(string id, MetaConfigSO cfg)
	{
		if (cfg == null) return "";
		string customName, customEffect;
		if (cfg.TryGetRosterCopy(id, out customName, out customEffect) && !string.IsNullOrEmpty(customEffect))
			return MetaConfigSO.FormatCopyEffect(customEffect, RosterAmountArg0(id, cfg));
		switch (id)
		{
			case "xp": return "胜场经验 +" + (cfg.xpPerTierBonus * 100f).ToString("0.#") + "%";
			case "dir": return "定向包概率 +" + (cfg.directedPerTier * 100f).ToString("0.#") + "%";
			case "hp": return "起始生命 +" + cfg.hpPerTier;
			case "funds": return "起始资金 +" + cfg.fundsPerTier;
			case "income": return "收入 +" + cfg.incomePerTier;
			case "sreroll": return "每店免费重掷 " + cfg.srerollPerTier + " 次";
			default: return "";
		}
	}

	/// <summary>Placeholder value per roster id; sreroll substitutes its per-tier free rerolls and unknown kinds substitute empty string.</summary>
	private static string RosterAmountArg0(string id, MetaConfigSO cfg)
	{
		switch (id)
		{
			case "xp": return (cfg.xpPerTierBonus * 100f).ToString("0.#");
			case "dir": return (cfg.directedPerTier * 100f).ToString("0.#");
			case "hp": return cfg.hpPerTier.ToString();
			case "funds": return cfg.fundsPerTier.ToString();
			case "income": return cfg.incomePerTier.ToString();
			case "sreroll": return cfg.srerollPerTier.ToString();
			default: return "";
		}
	}

	/// <summary>
	/// Prefab lookup by typeID inside the SHOP POOL - the same DeckSO the roll materialized from.
	/// NOT `ShopUXManager.shopItems`: that is the current BOARD list, which is empty during the
	/// settle mode (the shelf is suppressed), so the spread would find nothing to show.
	/// </summary>
	private CardScript FindCardScript(string typeID)
	{
		if (_pool == null || _pool.deck == null || string.IsNullOrEmpty(typeID)) return null;
		foreach (var go in _pool.deck)
		{
			if (go == null) continue;
			var script = go.GetComponent<CardScript>();
			if (script != null && script.cardTypeID == typeID) return script;
		}
		return null;
	}

	private void OnCardFlipped()
	{
		_flipped++;
		if (_flipped >= _spreadTotal)
			SetForward(true, _endState ? StartNewRunText : ForwardLabel(HasNextPickToWalk(), !IsExhausted()));
	}

	/// <summary>
	/// Forwarded cards fly to the live ❚❚ options button (fallback: the legacy viewport corner)
	/// and are destroyed just off-screen once the exit flight completes.
	/// </summary>
	private void FlySpreadAway()
	{
		HideRevealConfirmButton();
		FadeRevealDimOut();
		// VISUAL-FIX(2026-12-16): flipped settle cards vanished at a hardcoded point below/left
		//   of the pinned ❚❚ button instead of flying onto it.
		//   Cause:    E2b hardcoded a viewport corner (0.94, 0.9); HudViewportPin moves the
		//             button by its collider footprint and insets, so the corner drifts with
		//             aspect ratio. The outer-loop S1 "live position" clause was never ported.
		//   Affects:  ShopSettleMode.FlySpreadAway (both forward call sites); ShopChrome.FindOptionsButton
		//   Regress:  Play: settle page → flip every spread card → press 下一卡包 / 开始新局 →
		//             cards fly onto the ❚❚ button and vanish there, not at a blank corner;
		//             no-chrome and no-camera paths keep the old fallbacks.
		//   Related:  plan-settle-fly-options-button-2026-12-16.md; HudViewportPin
		Transform options = ShopChrome.FindOptionsButton();
		Vector3 target = ResolveFlyAwayTarget(options, Camera.main, _stage.position.z);
		foreach (var card in _cards)
		{
			if (card == null) continue;
			// Same release as the tile loop below: the flight owns the target from here, so the
			// card hover must drop its lift/pin first instead of fighting the flight.
			var cardHover = card.GetComponent<ShopSettleCardHover>();
			if (cardHover != null) cardHover.ResetImmediate();
			var phys = card.GetComponent<CardPhysObjScript>();
			if (phys == null) continue;
			phys.SetTargetPosition(target, Ease.InCubic, 0.3f);
			phys.SetTargetScale(Vector3.zero, Ease.InCubic, 0.3f);
		}
		// VISUAL-FIX(2027-01-01): settle meta tiles (fixed unlocks + upgrade packs) shrank in
		//   place while normal cards flew onto the ❚❚ button.
		//   Cause:    FlySpreadAway only tweened tile root scale; SpawnMetaTile roots carry no
		//             CardPhysObjScript, so the card flight path (phys.SetTargetPosition) never
		//             covered them and the position tween was simply missing.
		//   Affects:  ShopSettleMode.FlySpreadAway (_tiles loop: SettleUnlock_* / SettleTile_*)
		//   Regress:  Play: settle page → flip every spread card → press 下一卡包 / 开始新局 →
		//             every meta tile flies onto the ❚❚ button and shrinks to zero there, matching
		//             the normal-card flight (gifts are ordinary cards and already flew).
		//   Related:  RC-20270101-settle-meta-tile-fly-away; ShopSettleFlipCard
		foreach (var tile in _tiles)
		{
			if (tile == null) continue;
			// The flight owns the root from here: kill any hover lift/glide tween first and let the
			// shadow ride the flight instead of staying pinned to the take-off spot.
			var hover = tile.GetComponent<ShopSettleTileHover>();
			if (hover != null) hover.ResetImmediate();
			tile.transform.DOMove(target, 0.3f).SetEase(Ease.InCubic);
			tile.transform.DOScale(Vector3.zero, 0.3f).SetEase(Ease.InCubic);
		}
		ClearSpreadDelayed();
	}

	private void ClearSpreadDelayed()
	{
		var cards = new List<GameObject>(_cards);
		var tiles = new List<GameObject>(_tiles);
		_cards.Clear();
		_tiles.Clear();
		_spreadFlips.Clear();
		_autoSettleRevealAt = 0f;
		DOVirtual.DelayedCall(layout.exitFlight, () =>
		{
			foreach (var go in cards) if (go != null) Destroy(go);
			foreach (var go in tiles) if (go != null) Destroy(go);
		});
	}

	private void ClearSpread()
	{
		foreach (var go in _cards) if (go != null) Destroy(go);
		foreach (var go in _tiles) if (go != null) Destroy(go);
		_cards.Clear();
		_tiles.Clear();
		_spreadFlips.Clear();
		_autoSettleRevealAt = 0f;
		_spreadTotal = 0;
		_flipped = 0;
	}

	// ------------------------------------------------------------------ end states

	// Recomputed on every read (entry + after each pick): a claim can exhaust the pool mid-walk,
	// and the verdict must see the owned set as of NOW, not as of Activate.
	private bool IsExhausted()
	{
		var pool = MetaPoolProvider.Build(_pool);
		return !MetaRollService.HasRemainingPackRewards(MetaProgressStore.Current, pool, _cfg);
	}

	private void ShowNoPack()
	{
		ClearSpread();
		_endState = true;
		ClearRevealDim(false);
		if (_packPanel != null) _packPanel.gameObject.SetActive(false);
		ApplyPackHeader(false, false, 0, 0);
		RefreshBar(CompletedPicks(_session));
		SetForward(true, StartNewRunText);
	}

	// ------------------------------------------------------------------ exit

	public void Exit()
	{
		if (!Active) return;
		// Plan E5: the settlement is final here - persist the mirror and post the commit BEFORE the
		// session is dropped (the openId lives only on it).
		if (_session != null)
		{
			_session.Committed = true;
			MetaProgressStore.Save();
			MetaStateClient.CommitSettlement(_session, MetaProgressStore.Current);
		}
		StopEntryAnimation();
		ClearPacks();
		ClearSpread();
		ClearRevealDim(true);
		if (_stage != null) Destroy(_stage.gameObject);
		_stage = null;
		_confirmButton = null;
		_settleRerollButton = null;
		_settleRerollLabel = null;
		_settleRerollLabelTint = null;
		_settleRerollLastDisabled = null;
		_header = null;
		_headerCounterUsed = null;
		_headerCounterTotal = null;
		ReleaseGate();
		RestoreLeaveButton();
		ShopSectionPanels.SetShelfVisibleIfActive(true);
		ShopUXManager.SettleDeckPanelTopY = null;
		ShopUXManager.SettleUpgradesPanelTopY = null;
		_session = null;
		_endState = false;
		_forwardReady = false;
		_exitScheduled = false;
		Active = false;
		// The setter persists pendingSettlement: null to meta_progress.json.
		MetaProgressStore.PendingSettlement = null;

		// ResetRun then rebuild the shelf for the new run inside the SAME visit (plan S1 exit).
		var phase = UnityEngine.Object.FindFirstObjectByType<PhaseManager>(FindObjectsInactive.Include);
		if (phase != null) phase.ResetRunForNewRun();
		if (_shop != null) _shop.RebuildShelfAfterSettle();
	}

	// ------------------------------------------------------------------ top-left button (borrowed)

	// Forward control outside the reveal dim (NoPack 开始新局). Inside the reveal dim forward runs
	// only through the bottom confirm button and this button stays 离开商店 + input-suppressed.
	// The authored LeaveShop action and label are restored on exit.
	private void BorrowLeaveButton()
	{
		if (_leaveButton != null) return;
		_leaveButton = ShopChrome.FindLeaveShopButton();
		if (_leaveButton == null) return;
		_leaveLabelRest = _leaveButton.label != null ? _leaveButton.label.text : null;
		_leaveWasDisabled = _leaveButton.IsDisabled;
		_leaveButton.SetWorldAction(OnForward);
		SetForward(false);
	}

	private void SetForward(bool ready, string text = null)
	{
		_forwardReady = ready;
		if (_revealDimVisible)
		{
			if (_leaveButton != null)
			{
				if (_leaveButton.label != null && !string.IsNullOrEmpty(_leaveLabelRest))
					_leaveButton.label.text = _leaveLabelRest;
				_leaveButton.SetDisabled(true);
				_leaveButton.SetInputSuppressed(true);
			}
			if (_confirmActive) ApplyRevealConfirmState(ready);
			else HideRevealConfirmButton();
			return;
		}
		_confirmActive = false;
		HideRevealConfirmButton();
		ApplyNonDimLeaveButton(text);
	}

	private void ApplyNonDimLeaveButton(string text = null)
	{
		if (_leaveButton == null) return;
		_leaveButton.SetInputSuppressed(false);
		if (_leaveButton.label != null && !string.IsNullOrEmpty(_leaveLabelRest))
			_leaveButton.label.text = _forwardReady
				? (string.IsNullOrEmpty(text) ? ResolveForwardText() : text)
				: _leaveLabelRest;
		_leaveButton.SetDisabled(!_forwardReady);
	}

	// One predicate feeds both the lit label and the press action, so they cannot disagree.
	private bool HasNextPickToWalk()
	{
		return _session != null && !_session.AllClaimed && !IsExhausted();
	}

	private void OnForward()
	{
		if (GamePause.GameplayBlocked) return;
		if (!_forwardReady) return;
		_forwardReady = false;
		if (_endState) { Exit(); return; }
		if (HasNextPickToWalk())
		{
			FlySpreadAway();
			RenderPick();
			return;
		}
		ScheduleExit();
	}

	// Disables the borrowed button directly and hides the confirm in FlySpreadAway so neither
	// can forward again during the flight; a delayed exit must not stack or survive disable.
	private void ScheduleExit()
	{
		if (_exitScheduled) return;
		_exitScheduled = true;
		_forwardReady = false;
		HoldGate();
		if (_leaveButton != null) _leaveButton.SetDisabled(true);
		FlySpreadAway();
		DOVirtual.DelayedCall(layout.exitFlight, () =>
		{
			if (!_exitScheduled) return;
			if (GamePause.GameplayBlocked)
			{
				StartCoroutine(FinishScheduledExitAfterPause());
				return;
			}
			_exitScheduled = false;
			Exit();
		});
	}

	private System.Collections.IEnumerator FinishScheduledExitAfterPause()
	{
		while (GamePause.GameplayBlocked) yield return null;
		if (!_exitScheduled) yield break;
		_exitScheduled = false;
		Exit();
	}

	private void HoldGate()
	{
		if (_gateHeld) return;
		ShopInputGate.Block();
		_gateHeld = true;
	}

	private void RestoreLeaveButton()
	{
		ShopChrome.BindDefaultLeaveShopAction();
		if (_leaveButton != null)
		{
			_leaveButton.SetInputSuppressed(false);
			if (_leaveButton.label != null && !string.IsNullOrEmpty(_leaveLabelRest))
				_leaveButton.label.text = _leaveLabelRest;
			if (!_leaveWasDisabled) _leaveButton.SetDisabled(false);
		}
		_leaveButton = null;
		_leaveLabelRest = null;
		_forwardReady = false;
	}

	private void OnDisable()
	{
		StopEntryAnimation();
		// The pin must not outlive the component: a scene change without Exit would pin the next
		// shop's deck band to this visit's layout.
		ShopUXManager.SettleDeckPanelTopY = null;
		ShopUXManager.SettleUpgradesPanelTopY = null;
		// DOVirtual outlives the component: a pending delayed Exit must not fire after disable.
		_exitScheduled = false;
		_forwardReady = false;
		ClearRevealDim(false);
	}

	private void ReleaseGate()
	{
		if (!_gateHeld) return;
		_gateHeld = false;
		ShopInputGate.Unblock();
	}

	private void Update()
	{
		if (!Active) return;
		if (TestManager.Me != null && TestManager.Me.autoSettle) DriveAutoSettle();
		if (_packButtons.Count == 0) return;
		for (int i = 0; i < _packButtons.Count; i++)
		{
			var button = _packButtons[i];
			var label = i < _packLabels.Count ? _packLabels[i] : null;
			if (button == null || label == null) continue;
			string want = button.IsPointerOver ? "选择" : _packNames[i];
			if (label.text != want) label.text = want;
		}
	}

	private void DriveAutoSettle()
	{
		if (_session == null) return;
		AutoSettleStep step = NextAutoSettleStep(true, GamePause.GameplayBlocked, _entryAnimRunning,
			_exitScheduled, _packButtons.Count, _spreadTotal, _flipped, _forwardReady);
		switch (step)
		{
			case AutoSettleStep.ChooseFirstPack:
				OnChoosePack(0);
				break;
			case AutoSettleStep.RevealSpread:
				if (Time.unscaledTime < _autoSettleRevealAt) return;
				for (int i = 0; i < _spreadFlips.Count; i++)
				{
					var flip = _spreadFlips[i];
					if (flip != null && !flip.Flipped) flip.RequestReveal();
				}
				break;
			case AutoSettleStep.Forward:
				OnForward();
				break;
		}
	}
}
