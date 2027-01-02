using System.Collections;
using System.Collections.Generic;
using DefaultNamespace.Managers;
using DG.Tweening;
using TestWriteRead;
using UnityEngine;

/// <summary>
/// Phase transition driver (plan-phase-transition-world-camera-2026-09-21; interactive spec:
/// docs/demo/PhaseTransitionDemo.html). ONE continuous world: the combat page sits one screen
/// ABOVE the shop page; Shop->Combat / Result->Shop = the camera rig travels vertically while
/// shared elements (player avatar + HP pill, player deck cards) fly between their two layout
/// homes and the enemy HUD enters counter-direction. Presentation-only wrapper around the
/// existing PhaseManager enter/exit pipeline — combat logic, shop generation and the result
/// overlay are untouched.
///
/// World offset: at scene load the combat world markers on CombatUXManager are shifted +pageH
/// so the combat page lives above the shop page. When the driver is unavailable (config off,
/// headless/deterministic run) the offset is removed and everything behaves byte-for-byte like
/// before the port.
///
/// Camera ownership: writes go to the camera's PARENT rig ("Camera Man") — MilkShake Shaker
/// owns the camera child's localPosition (same arbitration as ShopUXManager wheel scroll).
/// ShopUXManager scroll is gated by IsTransitioning.
/// </summary>
public class PhaseTransitionDriver : MonoBehaviour
{
	public static PhaseTransitionDriver Me { get; private set; }

	private bool _transitioning;
	private bool _flightInProgress;
	private bool _ownsDeckCards;
	private bool _suppressCombatCanvasUI;
	private TransitionTravel _travel;
	// Part D entrance v2: the total Shop→Combat flight wait computed by
	// ScheduleCombatEntranceFlights (shared stagger measured from the scheduling moment).
	private float _entranceFlightTotal;

	/// <summary>Travel direction while a transition coroutine runs (the HUD presenters run their world flights on its edges, fixes 2/3/7). ToSelection = the shop→select leg (landing page one screen up; combat flip deferred to leg2).</summary>
	public enum TransitionTravel { None, ToCombat, ToShop, ToSelection }

	/// <summary>True while any transition coroutine runs. Gates shop scroll, phase-change snaps, chrome show.</summary>
	public static bool IsTransitioning => Me != null && Me._transitioning;
	/// <summary>True only while a camera flight is actually flying — the transition latch
	/// MINUS the selection dwell (the dwell keeps the latch on to gate scroll and phase
	/// snaps, but the rig is parked and hover interactions must run: ShopCardView's
	/// lift/enlarge/dismiss gates read this instead of IsTransitioning; plan
	/// plan-opponent-select-page-2026-10-06 §4.4, 2026-11-26). Set/cleared alongside the
	/// latch, EXCEPT it clears at the leg1 landing (dwell starts) and re-arms at the leg2
	/// takeoff (leg2 never sets the latch itself).</summary>
	public static bool FlightInProgress => Me != null && Me._flightInProgress;
	/// <summary>True while the driver has claimed the shop's spawned cards (they must survive ClearSpawnedCards).</summary>
	public static bool OwnsDeckCards => Me != null && Me._ownsDeckCards;
	/// <summary>True while combat canvas UI (HP compare bar) must stay hidden until the camera lands.</summary>
	public static bool SuppressCombatCanvasUI => Me != null && Me._suppressCombatCanvasUI;
	/// <summary>Current travel direction (None = settled). Static so the canvas HUD presenters can read it without a driver reference.</summary>
	public static TransitionTravel Travel => Me != null ? Me._travel : TransitionTravel.None;
	/// <summary>World Y of the two page origins (captured at Awake; 0 before init). Home basis for the HUD world flights.</summary>
	public static float ShopPageY => Me != null ? Me._shopPageY : 0f;
	public static float CombatPageY => Me != null ? Me._combatPageY : 0f;
	/// <summary>Middle page (shop + 1) — the selection page plane; S2's page builder mounts here.</summary>
	public static float SelectionPageY => Me != null ? Me._selectionPageY : 0f;
	/// <summary>
	/// The page the CURRENT travel lands on — HUD flight homes key off this (selection leg1
	/// lands one page BELOW combat). Equals CombatPageY outside the select flow, so the
	/// legacy presenters read it unchanged.
	/// </summary>
	public static float LandingPageY => Me != null ? Me._landingPageY : 0f;

	private Camera _cam;
	private Transform _rig;
	private PhaseManager _phaseManager;
	private float _pageH;
	private float _shopPageY;
	private float _combatPageY;
	private float _selectionPageY;
	private float _landingPageY;
	private bool _selectionPageMode;
	private float _lastShopY;
	private bool _offsetApplied;
	// Captured pre-offset localPositions by slot (indices match the 9 ShiftWorldMarkers targets).
	// Restoring via cached Transform refs avoids CombatUXManager.me / AttackAnimationManager.me
	// being already torn down to null during scene teardown.
	private readonly Transform[] _offsetMarkerCache = new Transform[9];
	private readonly Vector3[] _offsetBaseLocalPos = new Vector3[9];
	private readonly bool[] _offsetBaseCaptured = new bool[9];
	private bool _sceneSavingRestorePending;
	private readonly List<Tween> _tweens = new List<Tween>();

	/// <summary>Live select-page master switch (the world offset / combat page height follow it).</summary>
	private static bool SelectionModeActive
	{
		get
		{
			var cfg = PhaseTransitionConfigSO.Me;
			return cfg != null && cfg.selectionPageEnabled;
		}
	}

	[RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
	private static void AutoCreate()
	{
		// Created after every scene Awake/OnEnable so CombatUXManager.me and the camera rig exist.
		if (!ConfigEnabled) return;
		EnsureCreated();
	}

	private static bool ConfigEnabled
	{
		get
		{
			var cfg = PhaseTransitionConfigSO.Me;
			return cfg != null && cfg.enabled;
		}
	}

	public static void EnsureCreated()
	{
		if (Me != null) return;
		var go = new GameObject(nameof(PhaseTransitionDriver));
		// Runtime-only helper: must never be serialized into GameScene by SaveScene or scene autosave.
		go.hideFlags = HideFlags.DontSave;
		go.AddComponent<PhaseTransitionDriver>();
	}

	/// <summary>
	/// Headless/deterministic bypass (load-bearing): combat sims (infinity batch scan, seed
	/// repro, Strategy B) must pay zero transition time and see zero world offset.
	/// </summary>
	public static bool Available
	{
		get
		{
			var cfg = PhaseTransitionConfigSO.Me;
			if (cfg == null || !cfg.enabled) return false;
			if (!cfg.skipInHeadless) return true;
			if (Application.isBatchMode) return false;
			if (TestManager.Me != null && TestManager.Me.overrideCombatSeed != 0) return false;
			if (CombatManager.Me != null)
			{
				var visuals = CombatManager.Me.visuals;
				if (visuals is NullCombatVisuals || visuals is NullCombatVisualsBehaviour) return false;
			}
			return true;
		}
	}

	private void OnEnable()
	{
#if UNITY_EDITOR
		UnityEditor.SceneManagement.EditorSceneManager.sceneSaving -= OnEditorSceneSaving;
		UnityEditor.SceneManagement.EditorSceneManager.sceneSaving += OnEditorSceneSaving;
		UnityEditor.SceneManagement.EditorSceneManager.sceneSaved -= OnEditorSceneSaved;
		UnityEditor.SceneManagement.EditorSceneManager.sceneSaved += OnEditorSceneSaved;
#endif
	}

	private void OnDisable()
	{
#if UNITY_EDITOR
		UnityEditor.SceneManagement.EditorSceneManager.sceneSaving -= OnEditorSceneSaving;
		UnityEditor.SceneManagement.EditorSceneManager.sceneSaved -= OnEditorSceneSaved;
#endif
		RestoreBaseLocalPositions();
	}

	private void Awake()
	{
		if (Me != null && Me != this)
		{
			Destroy(gameObject);
			return;
		}
		gameObject.hideFlags = HideFlags.DontSave;
		Me = this;
		_cam = Camera.main;
		if (_cam == null) return;
		_rig = _cam.transform.parent != null ? _cam.transform.parent : _cam.transform;
		_pageH = PhaseFlightPlanner.PageHeightWorld(_cam.orthographicSize);
		_shopPageY = _rig.position.y;
		_selectionPageMode = SelectionModeActive;
		_selectionPageY = _shopPageY + _pageH;
		_combatPageY = _shopPageY + (_selectionPageMode ? 2f : 1f) * _pageH;
		_landingPageY = _combatPageY;
		_lastShopY = _shopPageY;
		_phaseManager = FindFirstObjectByType<PhaseManager>();
	}

	private void OnDestroy()
	{
#if UNITY_EDITOR
		UnityEditor.SceneManagement.EditorSceneManager.sceneSaving -= OnEditorSceneSaving;
		UnityEditor.SceneManagement.EditorSceneManager.sceneSaved -= OnEditorSceneSaved;
#endif
		if (Me == this) Me = null;
		RestoreBaseLocalPositions();
		KillAllTweens();
	}

	private void Update()
	{
		// Safety net if a scene save was cancelled after sceneSaving fired without sceneSaved.
		if (_sceneSavingRestorePending)
		{
#if UNITY_EDITOR
			ReapplyOffsetAfterSceneSave();
#endif
		}
		bool available = Available;
		bool selectMode = SelectionModeActive;
		if (available != _offsetApplied || (available && selectMode != _selectionPageMode))
		{
			ApplyWorldOffset(available);
		}
		if (!available || _transitioning || _rig == null || _phaseManager == null || _phaseManager.currentGamePhaseRef == null)
		{
			return;
		}
		// Combat or Result reached without a transition (tutorial path, direct phase flips):
		// keep the camera on the combat page so the offset world and the view stay aligned.
		var phase = _phaseManager.currentGamePhaseRef.Value();
		if (phase == EnumStorage.GamePhase.Combat || phase == EnumStorage.GamePhase.Result)
		{
			if (Mathf.Abs(_rig.position.y - _combatPageY) > 0.001f)
			{
				// Hard-cut probe (2026-11-26 selection leg2 diagnosis): this one-shot snap is
				// the seam a missing camera tween falls back to — log the jump when it fires.
				TestManager.Log(string.Format(
					"[PhaseTransition] phase-snap: rigY={0:F2} -> combatPageY={1:F2} travel={2}",
					_rig.position.y, _combatPageY, _travel));
				var pos = _rig.position;
				pos.y = _combatPageY;
				_rig.position = pos;
			}
		}
	}

	/// <summary>
	/// Shifts the combat world markers so the combat page (one screen above the shop, TWO
	/// with the select page enabled) receives the spawned combat content. Page-count changes
	/// (selectionPageEnabled flip) remove the old shift before applying the new one.
	/// </summary>
	private void ApplyWorldOffset(bool on)
	{
		if (!on)
		{
			RestoreBaseLocalPositions();
			return;
		}

		if (_offsetApplied)
		{
			// Page-count flip (selectionPageEnabled): return to exact base positions first.
			RestoreBaseLocalPositions();
		}

		CaptureBaseLocalPositions();
		_selectionPageMode = SelectionModeActive;
		_combatPageY = _shopPageY + (_selectionPageMode ? 2f : 1f) * _pageH;
		_landingPageY = _combatPageY;
		ShiftWorldMarkers((_selectionPageMode ? 2f : 1f) * _pageH);
		_offsetApplied = true;
	}

	private void CaptureBaseLocalPositions()
	{
		// Never capture while shifted: cached positions must stay the unshifted authored bases.
		if (_offsetApplied) return;
		for (int i = 0; i < _offsetMarkerCache.Length; i++)
		{
			if (_offsetBaseCaptured[i] && _offsetMarkerCache[i] != null) continue;
			var marker = GetOffsetMarkerAt(i);
			if (marker == null) continue;
			_offsetMarkerCache[i] = marker;
			_offsetBaseLocalPos[i] = marker.localPosition;
			_offsetBaseCaptured[i] = true;
		}
	}

	private void RestoreBaseLocalPositions()
	{
		for (int i = 0; i < _offsetMarkerCache.Length; i++)
		{
			if (_offsetBaseCaptured[i] && _offsetMarkerCache[i] != null)
				_offsetMarkerCache[i].localPosition = _offsetBaseLocalPos[i];
		}
		_offsetApplied = false;
	}

	private Transform GetOffsetMarkerAt(int index)
	{
		switch (index)
		{
			case 0: return ux_physicalCardDeckPos;
			case 1: return ux_physicalCardRevealPos;
			case 2: return ux_showPos;
			case 3: return ux_gravePosition;
			case 4: return ux_physicalCardNewTempCardPos;
			case 5: return ux_statusEffectConsumePos;
			case 6: return ux_deckFocusTargetPos;
			case 7: return ux_enemyAttackTargetPos;
			case 8: return ux_playerAttackTargetPos;
			default: return null;
		}
	}

#if UNITY_EDITOR
	// SaveScene serializes live Transform positions into the .unity asset. Temporarily write the
	// unshifted base localPositions to disk, then immediately restore the runtime shift on live
	// objects so gameplay/camera alignment does not jump. _offsetApplied stays true throughout.
	private void OnEditorSceneSaving(UnityEngine.SceneManagement.Scene scene, string path)
	{
		if (!_offsetApplied || _sceneSavingRestorePending) return;
		for (int i = 0; i < _offsetMarkerCache.Length; i++)
		{
			if (_offsetBaseCaptured[i] && _offsetMarkerCache[i] != null)
				_offsetMarkerCache[i].localPosition = _offsetBaseLocalPos[i];
		}
		_sceneSavingRestorePending = true;
	}

	private void OnEditorSceneSaved(UnityEngine.SceneManagement.Scene scene)
	{
		ReapplyOffsetAfterSceneSave();
	}

	private void ReapplyOffsetAfterSceneSave()
	{
		_sceneSavingRestorePending = false;
		if (!_offsetApplied) return;
		ShiftWorldMarkers((_selectionPageMode ? 2f : 1f) * _pageH);
	}
#endif

	private void ShiftWorldMarkers(float delta)
	{
		OffsetMarker(ux_physicalCardDeckPos, delta);
		OffsetMarker(ux_physicalCardRevealPos, delta);
		OffsetMarker(ux_showPos, delta);
		OffsetMarker(ux_gravePosition, delta);
		OffsetMarker(ux_physicalCardNewTempCardPos, delta);
		OffsetMarker(ux_statusEffectConsumePos, delta);
		OffsetMarker(ux_deckFocusTargetPos, delta);
		// Attack strike points live on AttackAnimationManager, not CombatUXManager; unshifted
		// they stay in shop-page space, one/two pages below the combat viewport (2026-12-12).
		OffsetMarker(ux_enemyAttackTargetPos, delta);
		OffsetMarker(ux_playerAttackTargetPos, delta);
	}

	private Transform ux_physicalCardDeckPos => CombatUXManager.me != null ? CombatUXManager.me.physicalCardDeckPos : null;
	private Transform ux_physicalCardRevealPos => CombatUXManager.me != null ? CombatUXManager.me.physicalCardRevealPos : null;
	private Transform ux_showPos => CombatUXManager.me != null ? CombatUXManager.me.showPos : null;
	private Transform ux_gravePosition => CombatUXManager.me != null ? CombatUXManager.me.gravePosition : null;
	private Transform ux_physicalCardNewTempCardPos => CombatUXManager.me != null ? CombatUXManager.me.physicalCardNewTempCardPos : null;
	private Transform ux_statusEffectConsumePos => CombatUXManager.me != null ? CombatUXManager.me.statusEffectConsumePos : null;
	private Transform ux_deckFocusTargetPos => CombatUXManager.me != null ? CombatUXManager.me.deckFocusTargetPos : null;
	private Transform ux_enemyAttackTargetPos => AttackAnimationManager.me != null ? AttackAnimationManager.me.enemyTargetPos : null;
	private Transform ux_playerAttackTargetPos => AttackAnimationManager.me != null ? AttackAnimationManager.me.playerTargetPos : null;

	private static void OffsetMarker(Transform marker, float deltaY)
	{
		if (marker == null) return;
		marker.position += new Vector3(0f, deltaY, 0f);
	}

	/// <summary>
	/// Shop -> Combat entry point (exit-shop button in ShopChrome, Space shortcut in PhaseManager).
	/// Returns true when the driver took over; false = caller runs the legacy direct phase calls.
	/// </summary>
	public static bool RequestShopToCombat(PhaseManager pm)
	{
		if (!Available || pm == null || IsTransitioning) return false;
		EnsureCreated();
		if (Me._rig == null) return false;
		Me.StartCoroutine(Me.ShopToCombatRoutine(pm));
		return true;
	}

	/// <summary>Result -> Shop entry point (Space/click in the Result phase). Same takeover contract.</summary>
	public static bool RequestResultToShop(PhaseManager pm)
	{
		if (!Available || pm == null || IsTransitioning) return false;
		EnsureCreated();
		if (Me._rig == null) return false;
		Me.StartCoroutine(Me.ResultToShopRoutine(pm));
		return true;
	}

	/// <summary>
	/// Instant rig return to the shop page (abandon-run hard cut, plan
	/// plan-abandon-run-2026-12-18): the abandon path flips phases synchronously and never
	/// runs a driver routine, and Update's phase-snap only covers Combat/Result - without
	/// this the camera stays on the combat page while the settlement builds a page below.
	/// No-op in bypass (Me/_rig null). Mirrors come back explicitly because the abandon cut
	/// skips the flight handoff that normally restores them.
	/// </summary>
	public static void SnapToShopPage()
	{
		if (Me == null || Me._rig == null) return;
		Vector3 pos = Me._rig.position;
		pos.y = Me._shopPageY;
		Me._rig.position = pos;
		Me._travel = TransitionTravel.None;
		ShopChrome.SetMirrorsActive(true);
	}

	/// <summary>
	/// Shop -> Selection entry point (exit-shop with the select page on, plan
	/// plan-opponent-select-page-2026-10-06 §4.4): leg1 flies the camera up ONE page; the
	/// candidate panels are fixed world content at the selection plane, revealed by the
	/// travel. The caller passes the SAME peeked list its bypass decision used
	/// (OpponentSelectPage.TryPeekForSession — PeekSlate randomizes per call).
	/// The combat phase flip is DEFERRED to leg2 (the enemy deck is injected at the pick).
	/// </summary>
	public static bool RequestShopToSelection(PhaseManager pm, List<OpponentDeckEntry> candidates)
	{
		return RequestShopToSelection(pm, candidates, null);
	}

	/// <summary>Slate entry point: bounties is parallel to candidates (null = no payout labels).</summary>
	public static bool RequestShopToSelection(PhaseManager pm, List<OpponentDeckEntry> candidates, List<int> bounties)
	{
		if (!Available || pm == null || IsTransitioning) return false;
		if (candidates == null || candidates.Count == 0) return false;
		EnsureCreated();
		if (Me._rig == null) return false;
		Me.StartCoroutine(Me.ShopToSelectionRoutine(pm, candidates, bounties));
		return true;
	}

	/// <summary>
	/// Leg1 (shop → selection): phase leaves Shop (shop content clears a page below), the
	/// page builds at the selection plane, the camera travels, the player plate hands off
	/// to its combat home one page early (LandingPageY = selection) and the options button
	/// glides to its bottom-right combat home. Landing state: IsTransitioning stays TRUE
	/// through the pick dwell (shop scroll + phase snaps stay gated) while ShopInputGate
	/// reopens — the select PhysButtons route through it and the abandoned shop page is
	/// off-viewport and harmless. This coroutine ends at the dwell; the pick re-launches
	/// leg2 via <see cref="SelectionToCombatRoutine"/>.
	/// </summary>
	private IEnumerator ShopToSelectionRoutine(PhaseManager pm, List<OpponentDeckEntry> candidates, List<int> bounties)
	{
		var cfg = PhaseTransitionConfigSO.Me;
		_transitioning = true;
		_flightInProgress = true;
		_travel = TransitionTravel.ToSelection;
		// TR-01 rides the lift-off beat; the legacy hard-cut bypass never enters this routine.
		Sfx.Play(SfxCue.TR01);
		_landingPageY = _selectionPageY;
		if (ShopUXManager.Instance != null) ShopUXManager.Instance.RestoreAllEnlargedCards();
		_suppressCombatCanvasUI = true;
		_lastShopY = _rig.position.y;
		ShopInputGate.Block();

		// Shop content clears a page below; combat content is NOT assembled yet.
		pm.ExitingShopPhase();

		// The page mounts at the selection plane (fixed world content, revealed by the camera).
		OpponentSelectPage.Bootstrap(candidates, bounties, _selectionPageY);

		float dur = cfg != null ? Mathf.Max(0.05f, cfg.transDur) : 0.8f;
		Track(ApplyCfgEase(cfg, _rig.DOMoveY(_selectionPageY, dur).SetUpdate(UpdateType.Normal, true)));
		yield return new WaitForSecondsRealtime(dur + 0.05f);
		while (GamePause.GameplayBlocked) yield return null;
		// Dwell: the page takes input back (select PhysButtons), the transition latch stays on
		// (it gates scroll and phase snaps) but the camera flight is over — hover interactions
		// run again, and the page's own CombatManager input hold releases so OnMouseEnter can
		// fire at all (the tooltip/lift/enlarge path was unreachable before 2026-11-26).
		ShopInputGate.Unblock();
		_flightInProgress = false;
		OpponentSelectPage page = OpponentSelectPage.Instance;
		if (page != null)
		{
			page.onPicked = index => Me.StartCoroutine(Me.SelectionToCombatRoutine(pm, page, index));
			page.ReleaseDwellInputHold();
		}
		TestManager.Log(string.Format(
			"[PhaseTransition] leg1 landed: rigY={0:F2} selectionPageY={1:F2} combatPageY={2:F2} onPicked={3}",
			_rig.position.y, _selectionPageY, _combatPageY, page != null ? "wired" : "MISSING"));
	}

	/// <summary>
	/// Leg2 (selection → combat), launched by the pick: ConsumeCandidate + populate inject
	/// the picked deck FIRST (plan §4.4 order — the entrance needs the content), then the
	/// phase flip assembles combinedDeckZone and the entrance choreography runs with the
	/// three origin groups (plan §4.4, 2026-10-10 ruling): enemy key cards from the picked
	/// panel's slots (spawn-at-takeoff on their display faces), remaining enemy cards +
	/// Start Card from off-screen ABOVE, player cards from off-screen BELOW.
	/// </summary>
	private IEnumerator SelectionToCombatRoutine(PhaseManager pm, OpponentSelectPage page, int pickedIndex)
	{
		var cfg = PhaseTransitionConfigSO.Me;
		_travel = TransitionTravel.ToCombat;
		// TR-04 opens the combat-entry composite; B-Confirm from the pick click stacks below it.
		Sfx.Play(SfxCue.TR04);
		_landingPageY = _combatPageY;
		// leg2 rides leg1's transition latch (never sets _transitioning itself) — re-arm the
		// flight signal explicitly, the dwell cleared it at landing.
		_flightInProgress = true;
		// Enlarged/lifted faces must sit at their rest pose before the entrance capture
		// (the spawn origin is read from the live transform at least a frame later).
		page.EnsureFacesRestored();

		// Pick → inject (reservation branch fills the deck; the guard keeps repeats honest).
		// The reservation is keyed on the BATTLE index, not the deck's band: a relaxed-band
		// pick carries a different sessionNum, and the leg2 re-populate must still refill it.
		int deckBand = page.Candidates[pickedIndex].sessionNum;
		int battleIndex = pm.sessionNum != null ? pm.sessionNum.value : 0;
		int runNumber = pm.ConcludedRuns + 1;
		int bandRelaxation = OpponentMatchingConfigSO.Me != null ? OpponentMatchingConfigSO.Me.bandRelaxation : 0;
		int bounty = page.Bounties != null && pickedIndex < page.Bounties.Count ? page.Bounties[pickedIndex] : 0;
		int playerRating = OpponentDeckCache.PlayerRating;
		int targetRating = (playerRating > 0 || OpponentStrengthPlanner.IsFtueWeakestActive(runNumber, OpponentMatchingConfigSO.Me))
			? OpponentStrengthPlanner.TargetRatingForRun(playerRating > 0 ? playerRating : OpponentStrengthPlanner.EntryRating, runNumber, battleIndex, pm.BattlesForRun(), OpponentMatchingConfigSO.Me)
			: 0;
		var offered = new List<int>();
		for (int i = 0; i < page.Candidates.Count; i++) offered.Add(page.Candidates[i].deckId);
		OpponentDeckCache.ConsumeCandidate(battleIndex, page.Candidates[pickedIndex].deckId, bandRelaxation,
			bounty, pickedIndex, targetRating, offered, runNumber: runNumber);
		if (DeckSaver.Me != null) DeckSaver.Me.PopulateEnemyDeckBySessionNumber();
		// Leg2 probe (2026-11-26 hard-cut diagnosis): rigY at the pick vs the combat page —
		// the camera must travel this gap, and the transition latch must still be on from leg1.
		TestManager.Log(string.Format(
			"[PhaseTransition] leg2 start: picked={0} deckId={1} battle={2} deckBand={3} bounty={4} target={5} rigY={6:F2} combatPageY={7:F2} latch={8}",
			pickedIndex, page.Candidates[pickedIndex].deckId, battleIndex, deckBand, bounty, targetRating,
			_rig.position.y, _combatPageY, _transitioning));

		// Panels out: only the picked plate + key faces stay visible (they fly).
		page.PrepareLeg2Flights(pickedIndex);

		_suppressCombatCanvasUI = true;
		ShopInputGate.Block();
		pm.EnteringCombatPhase();
		// EnterCombat force-clears the input block, so block AFTER the phase calls (legacy note).
		if (CombatManager.Me != null) CombatManager.Me.BlockInput(this);

		float dur = cfg != null ? Mathf.Max(0.05f, cfg.transDur) : 0.8f;
		float stagger = cfg != null ? cfg.cardStagger : 0.07f;

		// VISUAL-FIX(2026-11-26): selection leg2 (pick → combat) jumped into combat as a
		//   hard cut.
		//   Cause:    SelectionToCombatRoutine had NO camera tween — the rig stayed on the
		//             selection page through the whole leg2, the entrance choreography flew
		//             to targets one page above the viewport (probes: camY=12.12 constant,
		//             clone targetVisible=False ×5), and after teardown Update()'s one-shot
		//             phase-snap teleported rigY 12.12 → 24.24 in a single frame.
		//   Affects:  PhaseTransitionDriver.SelectionToCombatRoutine (pick → combat leg only;
		//             legacy ShopToCombat / ResultToShop rig tweens were already correct).
		//   Regress:  Click 选择 on the selection page: the camera travels selection →
		//             combat WITH the enemy plate and the entrance cards and lands with no
		//             jump; the phase-snap probe line must NOT fire; the legacy two
		//             transitions unregressed.
		//   Related:  plan-opponent-select-page-2026-10-06.md §4.4, docs/RegressionChecklist.md row 157
		Track(ApplyCfgEase(cfg, _rig.DOMoveY(_combatPageY, dur).SetUpdate(UpdateType.Normal, true)));

		// The picked enemy plate translates to the combat HUD home in parallel with the
		// camera (player-plate treatment); O-L1: the uniform scale ratio lands it at the
		// HUD's rendered size — Play-tune point.
		Transform plate = page.PickedPlate;
		HPNumericDisplayHorizontal enemyDisplay = FindEnemyHpDisplay();
		if (plate != null && enemyDisplay != null && enemyDisplay.displayRoot != null)
		{
			// Option A (2026-11-26): the panel plate BECOMES the enemy HUD — fly it to the
			// real HUD's combat home as PURE TRANSLATION. The panel prefab authors the plate
			// at the combat-plate size on purpose (OpponentSelectPanel.cs header contract,
			// morph-era pure-translation design), so a scale tween was never needed — the
			// tried width-ratio tween measured garbage (249.94 / 0.0001 clamp = the logged
			// 2.5e6: hudW came out in canvas-px scale, plateW hit the zero-size binding
			// anchor rect) and exploded the plate out of the viewport. Swap size verified
			// visually 2026-11-26; the incomparable width probes are not logged.
			Vector3 target = enemyDisplay.CombatHomeWorld();
			Track(ApplyCfgEase(cfg, plate.DOMove(target, dur).SetUpdate(UpdateType.Normal, true)));
			TestManager.Log(string.Format(
				"[PhaseTransition] leg2 plate flight: rigY={0:F2} targetY={1:F2}",
				_rig.position.y, target.y));
		}
		else
		{
			TestManager.LogWarning("[PhaseTransition] leg2 plate flight skipped: plate=" + (plate != null)
				+ " enemyDisplay=" + (enemyDisplay != null)
				+ " displayRoot=" + (enemyDisplay != null && enemyDisplay.displayRoot != null));
		}

		_entranceFlightTotal = 0f;
		var flightDummies = new List<GameObject>();
		yield return ScheduleSelectionCombatEntranceFlights(page, dur, stagger, cfg, flightDummies);
		yield return new WaitForSecondsRealtime(Mathf.Max(0.05f, _entranceFlightTotal));
		while (GamePause.GameplayBlocked) yield return null;
		// Land: release combat progression (same seam as the legacy routine).
		if (CombatManager.Me != null) CombatManager.Me.UnblockInput(this);
		float guard = 0f;
		while (guard < 1.5f)
		{
			var ux = CombatUXManager.me;
			var cm = CombatManager.Me;
			if (ux != null && cm != null && cm.combinedDeckZone != null
				&& ux.physicalCardsInDeck.Count >= cm.combinedDeckZone.Count && cm.combinedDeckZone.Count > 0)
			{
				break;
			}
			if (!GamePause.GameplayBlocked) guard += Time.unscaledDeltaTime;
			yield return null;
		}
		{
			// Landing probe (selection leg2, mirrors the legacy landing swap): physicals/zone
			// counts plus rig Y vs the combat page — rigY != combatPageY here is the hard cut
			// (the camera never traveled; Update's phase-snap jumps it right after teardown).
			var uxLand = CombatUXManager.me;
			var cmLand = CombatManager.Me;
			TestManager.Log(string.Format(
				"[PhaseTransition] leg2 landing: physicals={0} zoneCount={1} rigY={2:F2} combatPageY={3:F2} t={4:F2}",
				uxLand != null && uxLand.physicalCardsInDeck != null ? uxLand.physicalCardsInDeck.Count : -1,
				cmLand != null && cmLand.combinedDeckZone != null ? cmLand.combinedDeckZone.Count : -1,
				_rig != null ? _rig.position.y : -1f, _combatPageY, Time.unscaledTime));
		}
		foreach (var dummy in flightDummies)
		{
			if (dummy != null) Destroy(dummy);
		}

		_suppressCombatCanvasUI = false;
		OpponentSelectPage.TeardownStatic();
		// Same-frame handoff (option A 2026-11-26): the panel plate was the enemy-HUD
		// stand-in through leg2 — retire it and surface the real display at the identical
		// combat-home pose. After the teardown, so the visibility gate opens the moment
		// the page dies and the next poll's EnterVisiblePhase re-applies idempotently.
		if (plate != null) plate.gameObject.SetActive(false);
		if (enemyDisplay != null) enemyDisplay.PlaceAtCombatHomeInstant();
		_travel = TransitionTravel.None;
		_transitioning = false;
		_flightInProgress = false;
		ShopInputGate.Unblock();
	}

	/// <summary>The enemy-side combat plate (leg2 panel-plate flight target).</summary>
	private static HPNumericDisplayHorizontal FindEnemyHpDisplay()
	{
		foreach (var display in UnityEngine.Object.FindObjectsByType<HPNumericDisplayHorizontal>(UnityEngine.FindObjectsInactive.Include, UnityEngine.FindObjectsSortMode.None))
		{
			if (display != null && display.side == HPNumericDisplayHorizontal.Side.Enemy) return display;
		}
		return null;
	}

	/// <summary>
	/// Selection leg2 entrance: the legacy choreography's three-origin variant (plan §4.4).
	/// No shop dummies exist (the select flow never borrows them) — EVERY flying card is a
	/// spawn-at-takeoff clone: player section from BELOW the viewport, unclaimed enemy
	/// cards + Start Card from ABOVE (legacy behavior), and the picked panel's key-card
	/// faces from their panel poses (the display face hides the tick its real-instance
	/// clone spawns there). Slot alignment matches the legacy guarantee: zone index IS the
	/// layout slot index.
	/// </summary>
	private IEnumerator ScheduleSelectionCombatEntranceFlights(OpponentSelectPage page, float dur, float stagger, PhaseTransitionConfigSO cfg, List<GameObject> flightDummies)
	{
		float guard = 0f;
		while (guard < 0.5f)
		{
			var cm = CombatManager.Me;
			if (cm != null && cm.combinedDeckZone != null && cm.combinedDeckZone.Count > 0) break;
			if (!GamePause.GameplayBlocked) guard += Time.unscaledDeltaTime;
			yield return null;
		}
		var combat = CombatManager.Me;
		var ux = CombatUXManager.me;
		if (combat == null || combat.combinedDeckZone == null || combat.combinedDeckZone.Count == 0 || ux == null)
		{
			// Degenerate: nothing to target — the real cards land the legacy way; the panel
			// plate flight already launched independently and the page fades at teardown.
			TestManager.Log("[PhaseTransition] selection leg2: zone not ready within guard — no clone choreography");
			_entranceFlightTotal = 0f;
			yield break;
		}

		int deckCount = combat.combinedDeckZone.Count;
		var geo = BuildFlightGeometry(cfg);
		float pageH = PhaseFlightPlanner.PageHeightWorld(Camera.main != null ? Camera.main.orthographicSize : 6f);
		float enemySlide = PhaseFlightPlanner.PxToWorld(cfg != null ? cfg.enemyCardSlideDemoPx : 400f, pageH);
		float startSlide = PhaseFlightPlanner.PxToWorld(cfg != null ? cfg.startCardSlideDemoPx : 400f, pageH);
		float playerSlide = PhaseFlightPlanner.PxToWorld(cfg != null ? cfg.playerCardSlideDemoPx : 400f, pageH);
		float marginWorld = PhaseFlightPlanner.PxToWorld(cfg != null ? cfg.spawnViewportMarginDemoPx : 200f, pageH);

		int playerCount = ResolvePlayerSectionCount();
		int keyCount = 0;
		var claimed = new HashSet<int>();
		var plans = new List<ClonePlan>();

		// Player section: below-viewport spawns (deck order → zone indices [0, playerCount)).
		// GatherDecks layout: [player cards, enemy cards, Start Card on the deck top (^1)] —
		// the player section IS the player cards. Face-up spawn + mid-arc flip (legacy dummy
		// parity); a stray isStartCard prefab keeps its face and skips the flip.
		for (int i = 0; i < playerCount && i < deckCount; i++)
		{
			var card = combat.combinedDeckZone[i];
			if (card == null) continue;
			var cardScript = card.GetComponent<CardScript>();
			bool isStart = cardScript != null && cardScript.isStartCard;
			claimed.Add(i);
			plans.Add(new ClonePlan
			{
				Slot = i,
				Card = card,
				Prefab = SelectPhysicalPrefab(ux, cardScript),
				SlideY = -playerSlide,
				SpawnFaceUp = true,
				Flip = !isStart,
				// Below-group spawn (§4.4): clamped under the CURRENT viewport bottom at spawn time.
				SpawnAboveViewport = false
			});
		}

		// Key cards: each display face claims the first unclaimed enemy-section slot with
		// its cardTypeID and becomes that slot's clone origin.
		if (page.PickedFaces != null)
		{
			foreach (GameObject face in page.PickedFaces)
			{
				if (face == null) continue;
				var facePhys = face.GetComponent<CardPhysObjScript>();
				var faceScript = facePhys != null ? facePhys.cardImRepresenting : null;
				int slot = FindUnclaimedSlot(combat.combinedDeckZone, playerCount, faceScript != null ? faceScript.cardTypeID : null, claimed);
				if (slot < 0) continue;
				claimed.Add(slot);
				keyCount++;
				plans.Add(new ClonePlan
				{
					Slot = slot,
					Card = combat.combinedDeckZone[slot],
					Prefab = SelectPhysicalPrefab(ux, combat.combinedDeckZone[slot] != null ? combat.combinedDeckZone[slot].GetComponent<CardScript>() : null),
					SlideY = 0f,
					SpawnOverride = face.transform.position,
					FaceToHide = face,
					// Takeoff on the display face: face-up + the face's lossyScale (F2 — the
					// face rides the slot's 1.1 scale, so localScale alone would pop 9%) and
					// the mid-arc flip covers it like the legacy dummies.
					SpawnFaceUp = true,
					Flip = !(faceScript != null && faceScript.isStartCard),
					SpawnScaleOverride = face.transform.lossyScale
				});
			}
		}

		// Unclaimed tail (remaining enemy cards + Start Card): above-viewport spawns (legacy).
		for (int i = playerCount; i < deckCount; i++)
		{
			if (claimed.Contains(i)) continue;
			var card = combat.combinedDeckZone[i];
			if (card == null) continue;
			var cardScript = card.GetComponent<CardScript>();
			bool isStart = cardScript != null && cardScript.isStartCard;
			float slideY = isStart ? startSlide : enemySlide;
			plans.Add(new ClonePlan
			{
				Slot = i,
				Card = card,
				Prefab = SelectPhysicalPrefab(ux, cardScript),
				SlideY = slideY,
				// Above-group spawn: clamped over the CURRENT viewport top at spawn time.
				SpawnAboveViewport = true
			});
		}

		foreach (var plan in plans)
		{
			var captured = plan;
			Track(DOVirtual.DelayedCall(PhaseFlightPlanner.FlightDelay(plan.Slot, stagger), () =>
			{
				if (captured.FaceToHide != null) captured.FaceToHide.SetActive(false);
				SpawnEntranceClone(captured.Card, captured.Slot, captured.Prefab, captured.SlideY,
					deckCount, flightDummies, dur, cfg, geo, ux, captured.SpawnAboveViewport, marginWorld,
					captured.SpawnFaceUp, captured.Flip, captured.SpawnScaleOverride, captured.SpawnOverride);
			}, true));
		}

		_entranceFlightTotal = PhaseFlightPlanner.TotalDuration(dur, stagger, Mathf.Max(deckCount, 1)) + 0.05f;
		TestManager.Log(string.Format(
			"[PhaseTransition] selection leg2 schedule: plans={0} player={1} key={2} tail={3} deckCount={4} dur={5:F2} camY={6:F2} combatPageY={7:F2}",
			plans.Count, playerCount, keyCount, plans.Count - playerCount - keyCount, deckCount,
			dur, _rig.position.y, _combatPageY));
	}

	private struct ClonePlan
	{
		public int Slot;
		public GameObject Card;
		public GameObject Prefab;
		public float SlideY;
		public Vector3? SpawnOverride;
		public GameObject FaceToHide;
		/// <summary>Spawn-side direction for the 2026-11-29 viewport clamp: true = above group, false = below group; SpawnOverride plans skip the clamp.</summary>
		public bool SpawnAboveViewport;
		/// <summary>2026-11-29 fix2: spawn the clone face-up (with the RefreshFaceNow prefill) instead of the face-down hidden-info default; Start Cards stay face-up regardless.</summary>
		public bool SpawnFaceUp;
		/// <summary>2026-11-29 fix2: schedule the mid-arc squash flip to the back (legacy dummy treatment); never set for Start Cards (their face never covers).</summary>
		public bool Flip;
		/// <summary>2026-11-29 fix2 (F2): spawn scale override — the display face's lossyScale, so the clone is continuous with the face it replaces and the flight DOScale carries it to the deck scale.</summary>
		public Vector3? SpawnScaleOverride;
	}

	/// <summary>
	/// Prefab selection shared with the legacy entrance loop (start card → minion → default).
	/// 2026-11-29 fix2 (F5): also shared with OpponentSelectPage.CreateKeyCardFace, so a
	/// minion key-card face and its leg2 combat clone instantiate the SAME prefab and the
	/// takeoff swap is seamless.
	/// </summary>
	public static GameObject SelectPhysicalPrefab(CombatUXManager ux, CardScript cardScript)
	{
		GameObject prefab = ux.physicalCardPrefab;
		if (cardScript != null)
		{
			if (cardScript.isStartCard)
			{
				if (ux.startCardPhysicalPrefab != null) prefab = ux.startCardPhysicalPrefab;
			}
			else if (cardScript.isMinion && ux.minionPhysicalPrefab != null)
			{
				prefab = ux.minionPhysicalPrefab;
			}
		}
		return prefab;
	}

	/// <summary>First enemy-section index whose cardTypeID matches and is not claimed yet (−1 when none).</summary>
	private static int FindUnclaimedSlot(List<GameObject> zone, int playerCount, string typeID, HashSet<int> claimed)
	{
		if (string.IsNullOrEmpty(typeID)) return -1;
		for (int i = playerCount; i < zone.Count; i++)
		{
			if (claimed.Contains(i) || zone[i] == null) continue;
			var cardScript = zone[i].GetComponent<CardScript>();
			if (cardScript != null && cardScript.cardTypeID == typeID) return i;
		}
		return -1;
	}

	/// <summary>Player-section size = the non-null entries of the player deck (zone order: player first).</summary>
	private static int ResolvePlayerSectionCount()
	{
		var saver = DeckSaver.Me;
		if (saver == null || saver.playerDeck == null || saver.playerDeck.deck == null) return 0;
		int count = 0;
		foreach (var prefab in saver.playerDeck.deck)
		{
			if (prefab != null) count++;
		}
		return count;
	}

	private IEnumerator ShopToCombatRoutine(PhaseManager pm)
	{
		var cfg = PhaseTransitionConfigSO.Me;
		_transitioning = true;
		_flightInProgress = true;
		_travel = TransitionTravel.ToCombat;
		// TR-04 covers the direct shop → combat entry the same as the selection leg2 path.
		Sfx.Play(SfxCue.TR04);
		_landingPageY = _combatPageY;
		_ownsDeckCards = true;
		// F2 (plan-phase-transition-audit-fixes-2026-10-02): dismiss any enlarge preview BEFORE
		// the phase calls — RestoreCard retargets the card and releases its modal ShopInputGate
		// hold, so no enlarged card lingers on the abandoned page and the gate pair stays
		// balanced. The player-facing Space shortcut was removed (user ruling 2026-10-02) and
		// the button is gate-blocked, so the reachable modal+bypass path left is automation
		// (DeckTester.autoSpace); the dismiss keeps that path clean too.
		if (ShopUXManager.Instance != null) ShopUXManager.Instance.RestoreAllEnlargedCards();
		// 2026-10-02 re-audit fixes 4/7: the chrome band (chips/buttons) is page content and
		// stays visible to scroll away with the camera (fix 4a — ExitShop skips its hide while
		// IsTransitioning). 2026-10-03 handoff seam: the departure mirror hide now lives in the
		// HUD presenters (right after flight.Begin world-locks the canvas copy at the mirror
		// spot), so this coroutine no longer touches the mirrors on departure — hiding here
		// raced the presenters' Update and could blank the avatar/HP for one frame. The
		// Result->Shop hide below stays (mirrors are already off; defensive) and the landing
		// SetMirrorsActive(true) stays as an idempotent safety net behind the flight's
		// onComplete handoff.
		_suppressCombatCanvasUI = true;
		_lastShopY = _rig.position.y;
		ShopInputGate.Block();

		// Phase flips at travel start: shop content stays a page below, combat world content
		// instantiates a page above (off-screen), combat canvas UI stays suppressed until landing.
		pm.ExitingShopPhase();
		pm.EnteringCombatPhase();

		// EnterCombat force-clears the input block, so block AFTER the phase calls. The block
		// holds CombatManager.RevealCards (and with it InstantiateAllPhysicalCards + the Start
		// Card reveal) until the camera lands.
		if (CombatManager.Me != null) CombatManager.Me.BlockInput(this);

		// Borrow the shop player-deck cards as flight dummies (they survived ClearSpawnedCards
		// because OwnsDeckCards was set before the phase calls).
		List<GameObject> dummies = ShopUXManager.Instance != null
			? ShopUXManager.Instance.ReleasePlayerDeckCardsToDriver()
			: new List<GameObject>();

		float dur = cfg != null ? Mathf.Max(0.05f, cfg.transDur) : 0.8f;
		float stagger = cfg != null ? cfg.cardStagger : 0.07f;
		Track(ApplyCfgEase(cfg, _rig.DOMoveY(_combatPageY, dur).SetUpdate(UpdateType.Normal, true)));
		// Part C full-dummy coverage (user request 2026-10-04 "same appear timing as friendly cards"): the
		// enemy cards + Start Card used to pop in at the landing — presentation clones fly
		// their slots on the SAME stagger schedule. Part D v2 (2026-10-04 plan): the WHOLE
		// schedule (player dummies + clones) is created only once combinedDeckZone exists —
		// the real-layout landing targets need the full future deck count, which GatherDecks
		// assembles 1-2 frames after the phase flip — and each clone spawns AT its flight
		// start, so no resting column ever hangs above the deck.
		_entranceFlightTotal = 0f;
		yield return ScheduleCombatEntranceFlights(dummies, dur, stagger, cfg);

		// VISUAL-FIX(2026-10-02): deck tails of 4+ cards popped into their stack slots mid-arc
		//   Cause:    The landing wait used the demo's fixed 3-card formula (transDur + 2*cardStagger,
		//             PhaseFlightPlanner.TotalDuration(float, float)) while dummy i lands at
		//             i*stagger + transDur; with the shipped config (0.8s / 0.07s) decks above 3
		//             cards destroyed their tail dummies up to 0.65s before landing (12-card deck),
		//             teleporting the real face-down cards into the stack slots (3-card decks hid it).
		//   Affects:  PhaseTransitionDriver.ShopToCombatRoutine (landing wait), PhaseFlightPlanner
		//             (new count-aware TotalDuration overload; the 3-card demo golden is unchanged)
		//   Regress:  Transition with an 8+ card player deck: every dummy visibly lands on its
		//             stack slot before the destroy/swap; a 3-card deck is visually identical to
		//             before. PhaseFlightPlannerTests count goldens (1/3/4/8) stay green.
		//   Related:  plan-phase-transition-audit-fixes-2026-10-02 F3, docs/demo/PhaseTransitionDemo.html:739
		// The flights are created at the end of ScheduleCombatEntranceFlights, so the shared
		// schedule starts exactly here — the count-aware total needs no wall-time subtraction.
		yield return new WaitForSecondsRealtime(Mathf.Max(0.05f, _entranceFlightTotal));
		while (GamePause.GameplayBlocked) yield return null;
		// Land: release combat progression; RevealCards now instantiates the real physicals
		// (face-down at the same stack slots the dummies landed on) and reveals the Start Card.
		if (CombatManager.Me != null) CombatManager.Me.UnblockInput(this);
		float guard = 0f;
		while (guard < 1.5f)
		{
			var ux = CombatUXManager.me;
			var cm = CombatManager.Me;
			if (ux != null && cm != null && cm.combinedDeckZone != null
				&& ux.physicalCardsInDeck.Count >= cm.combinedDeckZone.Count && cm.combinedDeckZone.Count > 0)
			{
				break;
			}
			if (!GamePause.GameplayBlocked) guard += Time.unscaledDeltaTime;
			yield return null;
		}
		{
			// Landing-swap probe (entrance diagnostics): the moment the real physicals replace
			// the flying dummies — with the physicals/zone counts at the swap frame.
			var uxSwap = CombatUXManager.me;
			var cmSwap = CombatManager.Me;
			TestManager.Log(string.Format("[PhaseTransition] landing swap: physicals={0} zoneCount={1} t={2:F2}",
				uxSwap != null && uxSwap.physicalCardsInDeck != null ? uxSwap.physicalCardsInDeck.Count : -1,
				cmSwap != null && cmSwap.combinedDeckZone != null ? cmSwap.combinedDeckZone.Count : -1,
				Time.unscaledTime));
		}
		foreach (var dummy in dummies)
		{
			if (dummy != null) Destroy(dummy);
		}

		// Canvas UI release: the HP compare bar activates on the next poll; the enemy HUD has
		// been sliding in since travel start (fix 2 — world flight, demo :724-727).
		_suppressCombatCanvasUI = false;

		_ownsDeckCards = false;
		_travel = TransitionTravel.None;
		_transitioning = false;
		_flightInProgress = false;
		ShopInputGate.Unblock();
	}

	private IEnumerator ResultToShopRoutine(PhaseManager pm)
	{
		var cfg = PhaseTransitionConfigSO.Me;
		_transitioning = true;
		_flightInProgress = true;
		_travel = TransitionTravel.ToShop;
		// TR-07 rides the descent start; its landing tail covers the arrival beat.
		Sfx.Play(SfxCue.TR07);
		ShopInputGate.Block();
		if (CombatManager.Me != null) CombatManager.Me.BlockInput(this);

		// Fixes 4/7: the world mirrors hide so the descending canvas HUD is the only
		// avatar/HP copy; chrome + panels are page content and scroll INTO view during the
		// descent (EnterShop -> ShowIfActive runs at travel start, gate removed — fix 4b).
		ShopChrome.SetMirrorsActive(false);

		// Shop content spawns a page below (off-screen); avatar + HP pill glide back to the
		// shop top bar via their presenters' world flights (Travel = ToShop).
		pm.AdvanceFromResultToShop();

		float dur = cfg != null ? Mathf.Max(0.05f, cfg.transDur) : 0.8f;
		Track(ApplyCfgEase(cfg, _rig.DOMoveY(_lastShopY, dur).SetUpdate(UpdateType.Normal, true)));
		yield return new WaitForSecondsRealtime(dur + 0.05f);
		while (GamePause.GameplayBlocked) yield return null;
		if (CombatManager.Me != null) CombatManager.Me.UnblockInput(this);
		_travel = TransitionTravel.None;
		_transitioning = false;
		_flightInProgress = false;
		ShopInputGate.Unblock();
		// Landing swap: the flying canvas HUD handed back to the phase rules (and hides in a
		// settled shop), so the world Avatar/HpPill mirrors return (fixes 4/7).
		ShopChrome.SetMirrorsActive(true);
	}

	// Part D v2: the real flight targets come from CombatUXManager's future-count layout seam
	// (exact for every mode); Anchor/StepWorld/ZStep/DeckScale only feed the degenerate
	// fallback bake (combinedDeckZone never assembled within the guard). ArcWorld is shared.
	private struct FlightGeometry
	{
		public Vector3 Anchor;
		public Vector3 DeckScale;
		public float StepWorld;
		public float ArcWorld;
		public float ZStep;
	}

	private FlightGeometry BuildFlightGeometry(PhaseTransitionConfigSO cfg)
	{
		var ux = CombatUXManager.me;
		FlightGeometry geo;
		geo.Anchor = ux != null && ux.physicalCardDeckPos != null
			? ux.physicalCardDeckPos.position
			: new Vector3(0f, _combatPageY, 0f);
		geo.DeckScale = ux != null ? ux.physicalCardDeckSize : Vector3.one;
		geo.StepWorld = ux != null ? ux.floatStackStepY * ux.floatStackPxToWorld : 0.14f;
		geo.ArcWorld = PhaseFlightPlanner.PxToWorld(cfg != null ? cfg.cardArcDemoPx : 90f, _pageH);
		geo.ZStep = ux != null ? ux.zOffset : 0.01f;
		return geo;
	}

	/// <summary>
	/// Degenerate-path flight (combinedDeckZone never assembled within the guard window, so
	/// the real-layout targeting is impossible): the borrowed shop cards fly the LEGACY linear
	/// bake (anchor + step*i) so they never strand at their shop positions; no clones exist.
	/// Returns the count-aware flight total for the landing wait.
	/// </summary>
	private float FlyDummiesToCombatStack(List<GameObject> dummies, float dur, float stagger, PhaseTransitionConfigSO cfg)
	{
		var geo = BuildFlightGeometry(cfg);
		for (int i = 0; i < dummies.Count; i++)
		{
			FlyDummyToSlot(dummies[i], i, dummies.Count, dur, cfg, geo, flip: true,
				delay: PhaseFlightPlanner.FlightDelay(i, stagger),
				target: geo.Anchor + new Vector3(0f, geo.StepWorld * i, -geo.ZStep * i),
				finalScale: geo.DeckScale);
		}
		return PhaseFlightPlanner.TotalDuration(dur, stagger, Mathf.Max(1, dummies.Count)) + 0.05f;
	}

	/// <summary>
	/// One card's staggered arc onto its slot (shared by the borrowed shop dummies and the
	/// Part C enemy/Start-Card clones). `target` and `finalScale` are computed by the caller —
	/// real-layout path: CombatUXManager's future-count seam (GetLayoutSlotBasePosition +
	/// GetDeckScaleAtIndex with the full combinedDeckZone count); degenerate fallback: the
	/// legacy linear bake. flip=false skips the mid-arc cover: the enemy tail clones spawn
	/// ALREADY face-down (hidden info — their faces must never show) and the Start Card clone
	/// stays face-up per its spawn rule. 2026-11-29 fix2: the face-up plans (player section +
	/// key-card takeoffs) pass flip=true and cover mid-arc exactly like the legacy shop
	/// dummies — the clone's spawn tick pre-filled its face via RefreshFaceNow.
	/// </summary>
	private void FlyDummyToSlot(GameObject dummy, int slotIndex, int fanCount, float dur, PhaseTransitionConfigSO cfg, FlightGeometry geo, bool flip, float delay, Vector3 target, Vector3 finalScale)
	{
		if (dummy == null) return;
		var phys = dummy.GetComponent<CardPhysObjScript>();
		if (phys != null) phys.KillTweens();
		Vector3 from = dummy.transform.position;
		// VISUAL-FIX(2026-10-04): flight dummy stack buried every rim shadow (no inter-card
		//   shadows during the transition; they popped in at the landing swap)
		//   Cause:    The landing z baked the demo's hardcoded -0.01/card step while the
		//             shipped deck layout steps zOffset (scene: 0.5) per card. A card's
		//             PhysicalCardShadow (local z +0.2) only renders in the inter-card gap
		//             when the stack step exceeds 0.2, so at 0.01 every rim landed behind
		//             ~20 neighbour faces and the landing swap teleported the stack onto
		//             the real 0.5-step z model (shadows appeared in one pop).
		//   Affects:  PhaseTransitionDriver.FlyDummyToSlot (landing z only;
		//             y/scale/arc untouched; user paused-scene finding,
		//             plan-transition-entrance-and-shadow-audit-2026-10-04 Part A)
		//   Regress:  Transition with any deck: the flying stack shows the same per-card
		//             rim shadows as the landed combat deck and the landing swap becomes
		//             z-invisible. Headless/bypass paths never reach this code.
		//   Related:  docs/demo/PhaseTransitionDemo.html flyShared branch (demo 3-card
		//             stack made the 0.01 step invisible), RegressionChecklist row 149
		//   (2026-10-05: the target source moved to the real-layout seam — block below —
		//   which carries the same zOffset-per-card step, so this property still holds.)
		// VISUAL-FIX(2026-10-05): entrance flights landed on a linear bake that never matched
		//   the shipped FloatStack layout (plan-transition-entrance-and-shadow-audit-2026-10-04
		//   Part D; latent since the 09-21 port, inherited by the Part C clones)
		//   Cause:    Dummy i flew to anchor + step*i while the real FloatStack slot is
		//             CENTERED (DeckFloatStackLayout.ComputeSlotOffset: y = step*(N-2j-1)/2 +
		//             lift) — for a 6-card deck the Start Card's real slot sat ~3.2 units BELOW
		//             the baked target with the vertical order inverted; the landing swap plus
		//             the opening Start-Card shuffle masked it.
		//   Affects:  PhaseTransitionDriver.FlyDummyToSlot (target/landing scale are now
		//             caller-computed via CombatUXManager.GetLayoutSlotBasePosition(i,
		//             futureCount) + GetDeckScaleAtIndex(i, futureCount) — exact for every
		//             layout mode)
		//   Regress:  Transition with any deck: every flying card lands on the slot the real
		//             layout computes for its index, so the landing swap is position-invisible
		//             and the row-149 z-step property above holds by construction.
		//   Related:  docs/DeckLayouts.md (FloatStack centering), RegressionChecklist row 151
		Vector3 to = target;
		Vector3 apex = PhaseFlightPlanner.ArcApex(from, to, geo.ArcWorld);
		// Demo rot: (i - 1) * 5 degrees for 3 cards; generalize to a centered fan.
		float fanRot = (slotIndex - (fanCount - 1) * 0.5f) * 5f;

		var seq = DOTween.Sequence().SetUpdate(UpdateType.Normal, true);
		seq.AppendInterval(delay);
		// VISUAL-FIX(2026-10-02): card flights ignored the shared ease — Overshoot mode did
		//   not bend the card paths
		//   Cause:    The two move segments hardcoded Ease.OutQuad (up) + Ease.InQuad (down)
		//             while the demo's fly() runs the WHOLE flight on the shared ease
		//             (PhaseTransitionDemo.html:684-691 — animation-level easing re-applies
		//             per keyframe interval, i.e. per segment).
		//   Affects:  PhaseTransitionDriver.FlyDummyToSlot (move segments, scale,
		//             fan rotation — all flight tweens now carry cfg.ApplyEase)
		//   Regress:  Transition with easeMode Overshoot (default): cards visibly overshoot
		//             past the apex and past their landing slot like the camera does; with
		//             Smooth/Linear the flight is a plain eased path. Camera + cards land
		//             together as before.
		//   Related:  docs/PhaseTransition.md open-item 1, PhaseTransitionConfigSO.ApplyEase
		seq.Append(ApplyCfgEase(cfg, dummy.transform.DOMove(apex, dur * 0.5f)));
		seq.Append(ApplyCfgEase(cfg, dummy.transform.DOMove(to, dur * 0.5f)));
		seq.Insert(delay, ApplyCfgEase(cfg, dummy.transform.DOScale(finalScale, dur)));
		seq.Insert(delay, ApplyCfgEase(cfg, dummy.transform.DORotate(new Vector3(0f, 0f, fanRot), dur * 0.5f)));
		seq.Insert(delay + dur * 0.5f, ApplyCfgEase(cfg, dummy.transform.DORotate(Vector3.zero, dur * 0.5f)));
		Track(seq);

		if (flip && phys != null)
		{
			// force=true: the combat-entry shuffle is the never-cover rule's legal cover
			// point (FaceDownFlipSystem); the dummies are destroyed after the landing swap,
			// so no ClearRevealedMemory is needed.
			// VISUAL-FIX(2026-10-02): mid-arc cover played the animated scaleX flip while the
			//   demo swaps to the card back INSTANTLY at the apex (is-back class toggle,
			//   PhaseTransitionDemo.html:692-694) — made instant (fix 6).
			// VISUAL-FIX(2026-10-04): animated squash flip restored (user ruling — the instant
			//   swap read as a hard pop; supersedes the 2026-10-02 fix 6 demo-fidelity ruling)
			//   Cause:    SetFaceUp(false, animated:false) at delay + transDur/2 replaced the
			//             face with the back in a single frame, mid-flight.
			//   Affects:  PhaseTransitionDriver.FlyDummyToSlot (flip call + schedule),
			//             PhaseFlightPlanner.FlipStart (new: apex-centered start + landing clamp)
			//   Regress:  Transition: each dummy plays the scaleX squash flip centered on its
			//             arc apex (pinch = back first appears at the demo cover point) and
			//             the back is fully open BEFORE the card lands. FlipRoot scaleX never
			//             fights the flight's root-transform tweens (BuildFlipRoot separation);
			//             the flip runs unscaled-time like every transition tween; the
			//             never-cover force path is untouched.
			//   Related:  docs/PhaseTransition.md deviations item 6, docs/FaceDownFlipSystem.md
			// Schedule with the combat-scaled duration (the flip's own GetCombatScaledDuration
			// applies the same scaler once the phase reads Combat, which it does from travel
			// start): the scheduled window is always >= the real flip, so the back can only
			// open EARLY relative to the clamp, never past the landing.
			float flipDur = CombatAnimationSpeed.ScaleDuration(phys.flipDuration);
			float flipStart = PhaseFlightPlanner.FlipStart(delay, dur, flipDur);
			var captured = phys;
			Track(DOVirtual.DelayedCall(flipStart, () =>
			{
				if (captured != null) captured.SetFaceUp(false, true, true);
			}, true));
		}
	}

	/// <summary>
	/// Part D entrance v2 (supersedes the Part C spawn-now cover; plan
	/// plan-transition-entrance-and-shadow-audit-2026-10-04.md): waits for CombatManager's
	/// GatherDecks (a state machine on Update — ready 1-2 frames after the phase flip), then
	/// schedules the WHOLE entrance on the shared stagger with REAL layout landing targets
	/// (CombatUXManager's future-count seam — the legacy linear bake mis-landed FloatStack by
	/// up to ~3 units with the vertical order inverted). Player section: the borrowed shop
	/// dummies fly to their future slots on the shared stagger. Uncovered tail (enemy cards +
	/// Start Card): one presentation clone per slot (same prefab selection as
	/// InstantiateAllPhysicalCards), spawned AT its flight start by a DOVirtual.DelayedCall —
	/// the clone instantiates at spawn height and its flight tween (zero extra delay) begins
	/// the same tick, so the motionless column above the deck never exists. Sets
	/// _entranceFlightTotal for the landing wait. Degenerate zone timeout: the dummies still
	/// fly the legacy linear bake (they must never strand at shop positions); no clones — the
	/// real cards land the legacy way. Presentation-only: the only combat read is the
	/// already-populated combinedDeckZone — RevealCards stays blocked until landing. Slot
	/// alignment: combinedDeckZone[i] IS the card InstantiateAllPhysicalCards places on slot i,
	/// so flight slots match the real landing slots by construction.
	/// </summary>
	private IEnumerator ScheduleCombatEntranceFlights(List<GameObject> dummies, float dur, float stagger, PhaseTransitionConfigSO cfg)
	{
		float guard = 0f;
		while (guard < 0.5f)
		{
			var cm = CombatManager.Me;
			if (cm != null && cm.combinedDeckZone != null && cm.combinedDeckZone.Count > 0) break;
			if (!GamePause.GameplayBlocked) guard += Time.unscaledDeltaTime;
			yield return null;
		}
		var combat = CombatManager.Me;
		var ux = CombatUXManager.me;
		if (combat == null || combat.combinedDeckZone == null || combat.combinedDeckZone.Count == 0 || ux == null)
		{
			TestManager.Log("[PhaseTransition] combinedDeckZone not ready within guard — legacy linear bake fallback (no clones)");
			_entranceFlightTotal = FlyDummiesToCombatStack(dummies, dur, stagger, cfg);
			yield break; // no deck to target: legacy bake for the dummies, real cards land legacy
		}

		int deckCount = combat.combinedDeckZone.Count;
		var geo = BuildFlightGeometry(cfg);
		float pageH = PhaseFlightPlanner.PageHeightWorld(Camera.main != null ? Camera.main.orthographicSize : 6f);
		float enemySlide = PhaseFlightPlanner.PxToWorld(cfg != null ? cfg.enemyCardSlideDemoPx : 400f, pageH);
		float startSlide = PhaseFlightPlanner.PxToWorld(cfg != null ? cfg.startCardSlideDemoPx : 400f, pageH);
		float marginWorld = PhaseFlightPlanner.PxToWorld(cfg != null ? cfg.spawnViewportMarginDemoPx : 200f, pageH);

		// Entrance diagnostics (plan 10-04 Part D verification round 1): the user reported the
		// enemy/Start-Card fly-in as invisible ("appear too low") — these probes log each card's
		// spawn/target against the camera viewport at the spawn moment. Toggle: TestManager
		// logVisualSync ([PhaseTransition] routes there, TestManager.InferCategory).
		float camY = Camera.main != null ? Camera.main.transform.position.y : 0f;
		float ortho = Camera.main != null ? Camera.main.orthographicSize : 0f;
		TestManager.Log(string.Format(
			"[PhaseTransition] entrance schedule: playerDummies={0} deckCount={1} dur={2:F2} stagger={3:F3} combatPageY={4:F2} camY={5:F2} landingViewportY=[{6:F2},{7:F2}]",
			dummies.Count, deckCount, dur, stagger, _combatPageY, camY, _combatPageY - ortho, _combatPageY + ortho));

		// dummies.Count = the borrowed player-deck cards = the player section (deck order), so
		// list index == combinedDeckZone index for the player slots and the uncovered tail.
		for (int i = 0; i < dummies.Count; i++)
		{
			Vector3 dummyTarget = ux.GetLayoutSlotBasePosition(i, deckCount);
			float dummyDelay = PhaseFlightPlanner.FlightDelay(i, stagger);
			TestManager.Log(string.Format("[PhaseTransition] dummy {0} from={1} target={2} delay={3:F2}",
				i, dummies[i].transform.position, dummyTarget, dummyDelay));
			FlyDummyToSlot(dummies[i], i, dummies.Count, dur, cfg, geo, flip: true,
				delay: dummyDelay,
				target: dummyTarget,
				finalScale: ux.GetDeckScaleAtIndex(i, deckCount));
		}

		// VISUAL-FIX(2026-10-05): the Part C clones rested in a motionless column above the deck
		//   Cause:    Every clone spawned the moment combinedDeckZone appeared (~t=0.05s) but
		//             flew at delay = i * stagger — up to ~1s of stacked, stationary clones
		//             (15-card deck) hanging over the deck anchor until their own launch.
		//   Affects:  PhaseTransitionDriver.ScheduleCombatEntranceFlights (per-clone
		//             DOVirtual.DelayedCall spawn; the clone's flight tween runs at delay 0)
		//   Regress:  Transition with any enemy/start cards: each clone appears at its spawn
		//             height exactly when its flight starts and arcs in immediately — no
		//             resting column exists at any time. Player dummies unchanged (their
		//             stagger lives inside the tween as before). Headless/bypass never runs.
		//   Related:  plan-transition-entrance-and-shadow-audit-2026-10-04.md Part D item 2,
		//             RegressionChecklist row 151
		for (int i = dummies.Count; i < deckCount; i++)
		{
			var card = combat.combinedDeckZone[i];
			if (card == null) continue;
			var cardScript = card.GetComponent<CardScript>();
			bool isStart = cardScript != null && cardScript.isStartCard;
			GameObject prefab = ux.physicalCardPrefab;
			if (cardScript != null)
			{
				if (isStart) prefab = ux.startCardPhysicalPrefab != null ? ux.startCardPhysicalPrefab : prefab;
				else if (cardScript.isMinion) prefab = ux.minionPhysicalPrefab != null ? ux.minionPhysicalPrefab : prefab;
			}
			if (prefab == null) continue; // no prefab wired: this slot stays landing-pop (legacy)

			float slideY = isStart ? startSlide : enemySlide;
			int index = i;
			Track(DOVirtual.DelayedCall(PhaseFlightPlanner.FlightDelay(i, stagger), () =>
			{
				SpawnEntranceClone(card, index, prefab, slideY, deckCount, dummies, dur, cfg, geo, ux,
					spawnAboveViewport: true, marginWorld: marginWorld, spawnFaceUp: false, flip: false,
					spawnScaleOverride: null, spawnPosOverride: null);
			}, true));
		}

		_entranceFlightTotal = PhaseFlightPlanner.TotalDuration(dur, stagger, Mathf.Max(deckCount, dummies.Count)) + 0.05f;
	}

	/// <summary>
	/// One entrance clone (delayed-spawn body): instantiates at spawn height beyond the
	/// CURRENT viewport edge in its entry direction (above group: enemy tail + Start Card;
	/// below group: selection player section; spawnPosOverride plans — key-card takeoffs —
	/// skip the clamp and take the live panel-face pose), wires cardImRepresenting (enemy
	/// orange back + opponent art come free per frame), applies the face rules (face-up
	/// plans prefill via RefreshFaceNow and may flip mid-arc; enemy tail stays face-down;
	/// Start Card keeps its face) and flies onto the shared schedule with zero extra delay.
	/// </summary>
	private void SpawnEntranceClone(GameObject card, int slotIndex, GameObject prefab, float slideY, int deckCount, List<GameObject> dummies, float dur, PhaseTransitionConfigSO cfg, FlightGeometry geo, CombatUXManager ux, bool spawnAboveViewport, float marginWorld, bool spawnFaceUp, bool flip, Vector3? spawnScaleOverride, Vector3? spawnPosOverride = null)
	{
		Vector3 target = ux.GetLayoutSlotBasePosition(slotIndex, deckCount);
		Vector3 finalScale = ux.GetDeckScaleAtIndex(slotIndex, deckCount);
		// VISUAL-FIX(2026-11-29): entrance clones popped INSIDE the viewport instead of
		//   entering from beyond its edge.
		//   Cause:    the spawn Y was a fixed slide off the landing slot (target ± slideY);
		//             with FloatStack slots centered on the deck anchor, mid/low slots
		//             (enemy tail bottom, selection player section at slide 400px ≈ 6.55 wu)
		//             spawned several units INSIDE the landing viewport — and the staggered
		//             spawns fire while the rig is still mid-flight, so the viewport moves
		//             under them. The shipped 1200px enemy/start slides masked the above
		//             group; the 400px player slide and any retuned small slide pop.
		//   Affects:  PhaseTransitionDriver.SpawnEntranceClone (spawn Y only; face rules,
		//             scale and the flight tween untouched). spawnPosOverride plans
		//             (key-card takeoffs) skip the clamp — their origin is the live panel
		//             face pose, not a viewport edge.
		//   Regress:  Selection leg2 + legacy Shop->Combat: every computed spawn sits beyond
		//             the CURRENT rig viewport edge in its entry direction plus the config
		//             margin (PhaseFlightPlanner.ClampSpawnYAbove/Below, never reversing the
		//             flight direction), so no card is visible on its spawn frame; flights
		//             still arc onto the exact layout slots; the spawn-moment probe below
		//             still logs spawnVisible per card.
		//   Related:  plan-opponent-select-page-2026-10-06.md §4.4, docs/RegressionChecklist.md row 164
		float clampOrtho = _cam != null ? _cam.orthographicSize : 6f;
		// VISUAL-FIX(2026-11-29): leg2 entrance clones never played the flip — the panel
		//   display faces (face-up) were hidden the same tick a FACE-DOWN clone appeared in
		//   their pose (face→back hard cut), and the selection player section lost the legacy
		//   mid-arc squash flip entirely.
		//   Cause:    SpawnEntranceClone hardcoded the enemy tail's hidden-info face rules for
		//             every clone (SetFaceUp(false,false) + flip:false); the plan carried no
		//             face/flip/scale state. A naive face-up spawn would additionally render
		//             the prefab's baked SAMPLE face for 1+ frames — the ownership/desc
		//             writers run only in Update (same class as the 2026-10-05 owner-white
		//             back flash) — and the key-card takeoff pops scale (face lossyScale
		//             0.731×1.1 = 0.804 vs the deck-scale SetScaleImmediate).
		//   Affects:  PhaseTransitionDriver.SpawnEntranceClone + ClonePlan (SpawnFaceUp /
		//             Flip / SpawnScaleOverride), CardPhysObjScript.RefreshFaceNow (new
		//             spawn-time prefill running the Update writer group), and
		//             OpponentSelectPage.CreateKeyCardFace (F5 — shared SelectPhysicalPrefab
		//             so a minion key face and its combat clone use the same prefab).
		//   Regress:  Selection leg2: key-card clones appear face-up, content- and
		//             scale-continuous with the hidden display face, and squash-flip to the
		//             back at the arc apex; player-section clones enter face-up from below
		//             the bottom edge and flip mid-arc (legacy dummy parity); enemy tail
		//             clones stay face-down without flip (hidden info preserved) and the
		//             Start Card stays face-up without flip. Legacy Shop->Combat dummies
		//             unchanged (flip:true from the shop deck).
		//   Related:  plan-opponent-select-page-2026-10-06.md §4.4, docs/RegressionChecklist.md row 165
		Vector3 spawnPos;
		if (spawnPosOverride.HasValue)
		{
			spawnPos = spawnPosOverride.Value;
		}
		else
		{
			Vector3 basePos = target + new Vector3(0f, slideY, 0f);
			float clampedY = spawnAboveViewport
				? PhaseFlightPlanner.ClampSpawnYAbove(basePos.y, _rig.position.y, clampOrtho, marginWorld)
				: PhaseFlightPlanner.ClampSpawnYBelow(basePos.y, _rig.position.y, clampOrtho, marginWorld);
			spawnPos = new Vector3(basePos.x, clampedY, basePos.z);
		}
		// Spawn-moment probe (see the entrance diagnostics note in ScheduleCombatEntranceFlights).
		float camY = Camera.main != null ? Camera.main.transform.position.y : 0f;
		float ortho = Camera.main != null ? Camera.main.orthographicSize : 0f;
		TestManager.Log(string.Format(
			"[PhaseTransition] clone {0} '{1}' spawn={2} target={3} slideY={4:F2} t={5:F2} camY={6:F2} viewportY=[{7:F2},{8:F2}] spawnVisible={9} targetVisible={10}",
			slotIndex, card.name, spawnPos, target, slideY, Time.unscaledTime, camY, camY - ortho, camY + ortho,
			spawnPos.y >= camY - ortho && spawnPos.y <= camY + ortho,
			target.y >= camY - ortho && target.y <= camY + ortho));
		GameObject clone = Instantiate(prefab, spawnPos, Quaternion.identity);
		clone.name = "[entrance dummy] " + card.name;
		var phys = clone.GetComponent<CardPhysObjScript>();
		if (phys == null)
		{
			Destroy(clone);
			return;
		}
		var cardScript = card.GetComponent<CardScript>();
		phys.cardImRepresenting = cardScript; // drives ApplyBackColor (enemy orange) / ApplyColor per frame
		// F2 (2026-11-29): the scale override (key-card takeoffs) starts the clone at the
		// display face's lossyScale — SetScaleImmediate keeps TargetScale consistent — and
		// the flight's DOScale(finalScale) below carries it onto the deck scale.
		phys.SetScaleImmediate(spawnScaleOverride ?? finalScale);
		if (spawnFaceUp)
		{
			// Face-up entrance (player section + key-card takeoffs): prefill the face content
			// (F1 — the prefab bakes sample content and the ownership writers run only in
			// Update) and let the flip schedule inside FlyDummyToSlot cover it mid-arc.
			phys.SetFaceUp(true, false);
			if (phys.cardNamePrint != null) phys.cardNamePrint.text = cardScript != null ? cardScript.GetDisplayName() : card.name;
			if (phys.cardDescPrint != null) phys.cardDescPrint.text = cardScript != null ? cardScript.GetCardDescForDisplay() : string.Empty;
			phys.RefreshFaceNow();
		}
		else if (cardScript == null || !cardScript.isStartCard)
		{
			phys.SetFaceUp(false, false);
		}
		dummies.Add(clone);
		FlyDummyToSlot(clone, slotIndex, deckCount, dur, cfg, geo, flip: flip,
			delay: 0f, target: target, finalScale: finalScale);
	}

	private void Track(Tween tween)
	{
		if (tween != null) _tweens.Add(tween);
	}

	private void KillAllTweens()
	{
		foreach (var tween in _tweens)
		{
			if (tween != null && tween.IsActive()) tween.Kill();
		}
		_tweens.Clear();
	}

	private static Tween ApplyCfgEase(PhaseTransitionConfigSO cfg, Tween tween)
	{
		return cfg != null ? cfg.ApplyEase(tween) : tween.SetEase(Ease.OutBack);
	}
}
