using DG.Tweening;
using UnityEngine;

/// <summary>
/// Cross-page HP strip driver (plan-hp-strip-2026-12-13). The world topo sheet IS the HP bar,
/// so the only thing written here is the sheet's split plus its combat overlays: one world Y,
/// player region below it, enemy region above it. At rest the split is the shop page's top
/// edge (shop all player, selection page all enemy); the shop-to-combat travel sweeps it up to
/// the opening boundary; from then on it follows the displayed HP share, and nothing resets it
/// until a settled shop is reached again - so Result keeps the final ratio. Stage 2 carries
/// over the canvas bar's ghost bands, hit flash, heal band and split shake; the low-HP pulse is
/// deliberately not ported (user ruling 2026-12-13). Runtime-created: no scene object, no
/// serialized references.
/// </summary>
public class HpStripPresenter : MonoBehaviour
{
	private static HpStripPresenter Me;

	[Header("Boundary")]
	[Tooltip("Boundary settle rise + hold + return in seconds at normal combat speed.")]
	public float shareTweenDuration = 0.35f;

	[Tooltip("OutBack-equivalent overshoot of the boundary settle: 3 peaks 25% past the target (1 = 3.7%). 0 = no bounce.")]
	public float fillSettleOvershoot = 3f;

	[Tooltip("Minimum peak overrun in real screen pixels, so small HP steps still read. 0 = proportional only.")]
	public float fillSettleMinOvershootPx = 14f;

	[Tooltip("Seconds the boundary holds at its peak before returning to the target.")]
	public float fillSettlePeakHold = 0.05f;

	[Header("Damage ghost (carried over from the canvas bar)")]
	[Tooltip("Seconds the removed chunk holds before collapsing into the new boundary.")]
	public float ghostHoldDelay = 0.35f;
	public float ghostCollapseDuration = 0.43f;
	[Tooltip("Damage ghost opacity at spawn and through the hold (1 = solid white). Heals use healFlashAlpha.")]
	public float ghostBaseAlpha = 1f;
	[Tooltip("Smallest displayed-share change that counts as a hit; filters float noise.")]
	public float ghostMinDelta = 0.004f;

	[Header("Flash / heal (carried over from the canvas bar)")]
	public float flashPeakAlpha = 0.85f;
	public float flashInDuration = 0.1f;
	public float flashOutDuration = 0.12f;
	public float healFlashAlpha = 0.75f;
	public float healFlashDuration = 0.45f;

	[Header("Shake (R10: the split shakes vertically, not the contour field)")]
	public float shakeDuration = 0.32f;
	public float shakeAmplitudeFactor = 0.12f;
	[Tooltip("Minimum shake amplitude in real viewport pixels (converted with Screen.height).")]
	public float shakeMinPx = 2f;
	[Tooltip("Maximum shake amplitude in real viewport pixels (converted with Screen.height).")]
	public float shakeMaxPx = 14f;
	[Tooltip("Oscillations over the shake duration (the canvas bar's vibrato).")]
	public int shakeVibrato = 10;

	private enum StripState
	{
		// Split parked on the shop page's top edge.
		Rest,
		// Travel to combat in progress: the split follows the camera rig.
		Sweeping,
		// Split is the HP boundary.
		Boundary
	}

	private WorldTopoBackground _strip;
	private PhaseManager _phaseManager;
	private PhaseTransitionDriver.TransitionTravel _lastTravel = PhaseTransitionDriver.TransitionTravel.None;
	private StripState _state = StripState.Rest;
	private float _sweepFromY;
	private float _sweepToY;
	private float _sweepFromRigY;
	private Tween _boundaryTween;
	private float _targetY = float.NaN;

	// Base boundary and shake offset stay apart so the R10 shake composes with the settle tween
	// instead of fighting it; the strip always receives the sum.
	private float _baseBoundaryY = float.NaN;
	private float _shakeOffsetY;
	private bool _shakeActive;
	private float _shakeElapsed;
	private float _shakeStrengthWorld;

	// Displayed-HP classification state. Per side, never share diffs: shares are complementary,
	// so a share-diff rule would fire phantom damage on the side that was not hit.
	private int _displayedPlayerHp;
	private int _displayedEnemyHp;
	private bool _combatWasActive;
	private float? _ghostEdgePlayer;
	private float? _ghostEdgeEnemy;
	// Damage-only collapse anchors (non-null only while a damage sequence for that side is
	// running). The ghost band hull includes the live split relative to this anchor so overshoot
	// and shake never open a region-colored seam next to the band. Heals never set an anchor.
	private float? _damageGhostAnchorPlayerY;
	private float? _damageGhostAnchorEnemyY;
	private float _ghostPlayerY0;
	private float _ghostPlayerY1;
	private float _ghostPlayerAlpha;
	private float _ghostEnemyY0;
	private float _ghostEnemyY1;
	private float _ghostEnemyAlpha;
	private float _flashPlayerAlpha;
	private float _flashEnemyAlpha;
	private Tween _ghostPlayerTween;
	private Tween _ghostEnemyTween;
	private Tween _flashPlayerTween;
	private Tween _flashEnemyTween;

	[RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
	private static void AutoCreate()
	{
		if (Me != null) return;
		new GameObject(nameof(HpStripPresenter)).AddComponent<HpStripPresenter>();
	}

	private void Awake()
	{
		Me = this;
	}

	// LateUpdate on purpose: the rig's tween and the displayed-HP commits have already stepped
	// for this frame, so the sweep tracks the exact position the camera renders with.
	private void LateUpdate()
	{
		if (_strip == null)
		{
			_strip = WorldTopoBackground.Me;
			if (_strip == null || !_strip.Ready)
			{
				_strip = null;
				return;
			}
		}
		PhaseTransitionDriver.TransitionTravel travel = PhaseTransitionDriver.Travel;
		if (travel != _lastTravel)
		{
			OnTravelEdge(travel);
			_lastTravel = travel;
		}
		if (_state == StripState.Sweeping)
		{
			TrackSweep();
			return;
		}
		EnumStorage.GamePhase phase = CurrentPhase();
		if (phase == EnumStorage.GamePhase.Shop)
		{
			_combatWasActive = false;
			// The only reset point. It waits for a settled shop because Result keeps the final
			// ratio, and by the time the camera is back on the shop page the boundary is a page
			// or more above the viewport.
			if (travel == PhaseTransitionDriver.TransitionTravel.None && _state == StripState.Boundary)
			{
				EnterRest();
			}
			return;
		}
		if (phase == EnumStorage.GamePhase.Combat)
		{
			_combatWasActive = true;
			PollBoundary();
			return;
		}
		// Result and anything else: the ratio stays, the transient overlays must not.
		if (_combatWasActive)
		{
			_combatWasActive = false;
			CleanupEffects();
		}
	}

	private void OnTravelEdge(PhaseTransitionDriver.TransitionTravel travel)
	{
		if (travel == PhaseTransitionDriver.TransitionTravel.ToSelection)
		{
			// Idempotent with the settled-shop rest state: the enemy bar parks on the selection
			// page, whole, and leg1's camera travel is what reveals it.
			EnterRest();
		}
		else if (travel == PhaseTransitionDriver.TransitionTravel.ToCombat)
		{
			EnterSweep();
		}
		else if (travel == PhaseTransitionDriver.TransitionTravel.None
			&& _lastTravel == PhaseTransitionDriver.TransitionTravel.ToCombat
			&& _state == StripState.Sweeping)
		{
			// The travel ends on the combat page: land the split on the exact boundary instead
			// of whatever float residue the rig's last tween step left.
			FinishSweep();
		}
	}

	private void EnterRest()
	{
		KillBoundaryTween();
		_state = StripState.Rest;
		_targetY = float.NaN;
		_baseBoundaryY = _strip.ShopTopY;
		CleanupEffects();
	}

	private void EnterSweep()
	{
		KillBoundaryTween();
		CleanupEffects();
		// Max HP, not a displayed reading: the edge fires before combat shows anything, and
		// both sides always open at full.
		_sweepFromY = _strip.ShopTopY;
		_sweepFromRigY = _strip.CombatOriginY - _strip.PageHeight;
		_sweepToY = HpStripMath.BoundaryY(_strip.CombatOriginY, _strip.PageHeight, OpeningShare());
		_targetY = float.NaN;
		_state = StripState.Sweeping;
		_baseBoundaryY = _sweepFromY;
		WriteBoundary();
	}

	// The split rides the rig's own eased position rather than a second tween: the two cannot
	// drift apart, and the camera's overshoot carries over to the boundary. The target is
	// re-read every frame: the enemy's max HP is populated in the same frame the travel
	// starts, in an order this presenter does not control.
	private void TrackSweep()
	{
		_sweepToY = HpStripMath.BoundaryY(_strip.CombatOriginY, _strip.PageHeight, OpeningShare());
		float progress = HpStripMath.TravelProgress(HudWorldFlight.RigY, _sweepFromRigY, _strip.PageHeight);
		_baseBoundaryY = HpStripMath.SweepY(_sweepFromY, _sweepToY, progress);
		WriteBoundary();
	}

	private void FinishSweep()
	{
		_state = StripState.Boundary;
		_targetY = DisplayedBoundaryY(_sweepToY);
		_baseBoundaryY = _targetY;
		// Adopt the reading silently: the landing itself must never classify as a hit.
		SyncDisplayedHp();
		WriteBoundary();
	}

	private void PollBoundary()
	{
		CombatInfoDisplayer displayer = CombatInfoDisplayer.me;
		if (displayer == null)
		{
			return;
		}
		int playerHp = displayer.GetDisplayedOwnerHp();
		int enemyHp = displayer.GetDisplayedEnemyHp();
		float share = HpStripMath.PlayerShare(playerHp, enemyHp);
		if (_state != StripState.Boundary)
		{
			// No travel ran (driver bypass, tutorial combat): enter combat at the reading with
			// no effects, exactly like the canvas bar's EnterCombat. A NaN share is no reading,
			// so the hard-cut split from the last page stays alone.
			if (float.IsNaN(share))
			{
				return;
			}
			_state = StripState.Boundary;
			_targetY = HpStripMath.BoundaryY(CombatOriginY(), _strip.PageHeight, share);
			_baseBoundaryY = _targetY;
			SyncDisplayedHp();
			WriteBoundary();
			return;
		}
		if (!float.IsNaN(share))
		{
			int oldTotal = _displayedPlayerHp + _displayedEnemyHp;
			float oldShare = oldTotal > 0 ? (float)_displayedPlayerHp / oldTotal : share;
			float shareDelta = Mathf.Abs(share - oldShare);
			if (shareDelta >= ghostMinDelta)
			{
				int dPlayer = playerHp - _displayedPlayerHp;
				int dEnemy = enemyHp - _displayedEnemyHp;
				if (dPlayer < 0)
				{
					PlayDamage(true, oldShare, share, shareDelta);
				}
				else if (dPlayer > 0)
				{
					PlayHeal(true, oldShare, share);
				}
				if (dEnemy < 0)
				{
					PlayDamage(false, oldShare, share, shareDelta);
				}
				else if (dEnemy > 0)
				{
					PlayHeal(false, oldShare, share);
				}
			}
			float targetY = HpStripMath.BoundaryY(CombatOriginY(), _strip.PageHeight, share);
			if (!Mathf.Approximately(targetY, _targetY))
			{
				KillBoundaryTween();
				_targetY = targetY;
				StartBoundarySettle(targetY);
			}
		}
		_displayedPlayerHp = playerHp;
		_displayedEnemyHp = enemyHp;
		TickShake();
	}

	// VISUAL-FIX(2026-12-27): enemy hits (player damage) exposed a seam between the HP split
	// and the white damage ghost band while the boundary overshot. Fix = A1 (damage band hull
	// follows the live split relative to its collapse anchor) + A2 (ghostBaseAlpha 1, heals
	// keep healFlashAlpha) + A3 (shake converts pixels with ScreenPxToWorld / Screen.height).
	//   Cause:   Damage ghost inner edge stayed at its fixed collapse anchor while the settle
	//            overshot past it and shake offset the split further, exposing region-colored
	//            pixels between split and band (made muddy by 0.8 alpha and demo-740 shake).
	//   Affects: HpStripPresenter.PlayDamage / WriteBoundary / ShakeSplit and the damage ghost
	//            band uniforms only; heal overlay (PlayHeal), flash, settle curve and shader untouched.
	//   Regress: Combat: let the enemy deal 1 and 4+ damage (also rapid multi-hits): the white
	//            damage band stays flush with the split through overshoot peak, hold and
	//            collapse, with no colored seam; heals never drag a ghost band. EditMode:
	//            HpStripMathTests DamageGhost* and ShakeSplit_StrengthWorld_MatchesRealScreenPixels.
	//   Related: docs/regression/RC-20261222-row208.md (prior overshoot-visibility change).
	private void PlayDamage(bool playerSide, float oldShare, float newShare, float shareDelta)
	{
		// Keep the farthest old boundary while a trail is active, so rapid successive hits
		// accumulate into one continuous band.
		float edge = oldShare;
		float? stored = playerSide ? _ghostEdgePlayer : _ghostEdgeEnemy;
		if (stored.HasValue)
		{
			edge = playerSide ? Mathf.Max(stored.Value, oldShare) : Mathf.Min(stored.Value, oldShare);
		}
		if (playerSide)
		{
			_ghostEdgePlayer = edge;
		}
		else
		{
			_ghostEdgeEnemy = edge;
		}

		float newBoundary = BoundaryForShare(newShare);
		float edgeBoundary = BoundaryForShare(edge);
		float y0 = Mathf.Min(newBoundary, edgeBoundary);
		float y1 = Mathf.Max(newBoundary, edgeBoundary);
		// The new boundary is the collapse pivot: the side that gained ground swallows the
		// chunk (player damage pulls the band's top down, enemy damage pushes its bottom up).
		float collapseY = playerSide ? y0 : y1;

		KillGhostTween(playerSide);
		if (playerSide)
		{
			_damageGhostAnchorPlayerY = collapseY;
			_ghostPlayerY0 = y0;
			_ghostPlayerY1 = y1;
			_ghostPlayerAlpha = ghostBaseAlpha;
		}
		else
		{
			_damageGhostAnchorEnemyY = collapseY;
			_ghostEnemyY0 = y0;
			_ghostEnemyY1 = y1;
			_ghostEnemyAlpha = ghostBaseAlpha;
		}
		WriteDamageGhostBand(playerSide, _strip.SplitWorldY);

		Sequence seq = DOTween.Sequence();
		seq.AppendInterval(ghostHoldDelay);
		if (playerSide)
		{
			seq.Append(DOTween.To(() => _ghostPlayerY1, v =>
				{
					_ghostPlayerY1 = v;
					WriteDamageGhostBand(true, _strip.SplitWorldY);
				}, collapseY, ghostCollapseDuration).SetEase(Ease.InQuad));
			seq.Join(DOTween.To(() => _ghostPlayerAlpha, v =>
				{
					_ghostPlayerAlpha = v;
					WriteDamageGhostBand(true, _strip.SplitWorldY);
				}, 0f, ghostCollapseDuration).SetEase(Ease.InQuad));
			_ghostPlayerTween = seq;
		}
		else
		{
			seq.Append(DOTween.To(() => _ghostEnemyY0, v =>
				{
					_ghostEnemyY0 = v;
					WriteDamageGhostBand(false, _strip.SplitWorldY);
				}, collapseY, ghostCollapseDuration).SetEase(Ease.InQuad));
			seq.Join(DOTween.To(() => _ghostEnemyAlpha, v =>
				{
					_ghostEnemyAlpha = v;
					WriteDamageGhostBand(false, _strip.SplitWorldY);
				}, 0f, ghostCollapseDuration).SetEase(Ease.InQuad));
			_ghostEnemyTween = seq;
		}
		seq.OnComplete(() => ClearGhostEdge(playerSide));
		seq.timeScale = CombatAnimationSpeed.SpeedScale;

		FlashSide(playerSide);
		ShakeSplit(shareDelta);
	}

	// CA-23 latch: both sides healing in the same burst read as one rising phrase, so
	// multi-source heals must not stack the (fairly long) clip (v6 manifest §1.4).
	private static float _lastHealCueAt;

	private void PlayHeal(bool playerSide, float oldShare, float newShare)
	{
		if (Time.unscaledTime - _lastHealCueAt >= 2f)
		{
			_lastHealCueAt = Time.unscaledTime;
			Sfx.Play(SfxCue.CA23);
		}
		// The demo cancels that side's running animation on heal.
		KillGhostTween(playerSide);
		ClearGhostEdge(playerSide);

		float oldBoundary = BoundaryForShare(oldShare);
		float newBoundary = BoundaryForShare(newShare);
		float y0 = Mathf.Min(oldBoundary, newBoundary);
		float y1 = Mathf.Max(oldBoundary, newBoundary);
		_strip.SetGhostBand(playerSide, y0, y1, healFlashAlpha);
		if (playerSide)
		{
			_ghostPlayerY0 = y0;
			_ghostPlayerY1 = y1;
			_ghostPlayerAlpha = healFlashAlpha;
			Tween tween = DOTween.To(() => _ghostPlayerAlpha, v =>
				{
					_ghostPlayerAlpha = v;
					_strip.SetGhostBand(true, _ghostPlayerY0, _ghostPlayerY1, _ghostPlayerAlpha);
				}, 0f, healFlashDuration).SetEase(Ease.OutQuad);
			tween.timeScale = CombatAnimationSpeed.SpeedScale;
			_ghostPlayerTween = tween;
		}
		else
		{
			_ghostEnemyY0 = y0;
			_ghostEnemyY1 = y1;
			_ghostEnemyAlpha = healFlashAlpha;
			Tween tween = DOTween.To(() => _ghostEnemyAlpha, v =>
				{
					_ghostEnemyAlpha = v;
					_strip.SetGhostBand(false, _ghostEnemyY0, _ghostEnemyY1, _ghostEnemyAlpha);
				}, 0f, healFlashDuration).SetEase(Ease.OutQuad);
			tween.timeScale = CombatAnimationSpeed.SpeedScale;
			_ghostEnemyTween = tween;
		}
	}

	private void FlashSide(bool playerSide)
	{
		if (playerSide)
		{
			KillTween(ref _flashPlayerTween);
			_flashPlayerAlpha = 0f;
			_strip.SetFlashAlpha(false, 0f);
			Sequence seq = DOTween.Sequence();
			seq.Append(DOTween.To(() => _flashPlayerAlpha, v =>
				{
					_flashPlayerAlpha = v;
					_strip.SetFlashAlpha(false, v);
				}, flashPeakAlpha, flashInDuration));
			seq.Append(DOTween.To(() => _flashPlayerAlpha, v =>
				{
					_flashPlayerAlpha = v;
					_strip.SetFlashAlpha(false, v);
				}, 0f, flashOutDuration));
			seq.timeScale = CombatAnimationSpeed.SpeedScale;
			_flashPlayerTween = seq;
			return;
		}
		KillTween(ref _flashEnemyTween);
		_flashEnemyAlpha = 0f;
		_strip.SetFlashAlpha(true, 0f);
		Sequence enemySeq = DOTween.Sequence();
		enemySeq.Append(DOTween.To(() => _flashEnemyAlpha, v =>
			{
				_flashEnemyAlpha = v;
				_strip.SetFlashAlpha(true, v);
			}, flashPeakAlpha, flashInDuration));
		enemySeq.Append(DOTween.To(() => _flashEnemyAlpha, v =>
			{
				_flashEnemyAlpha = v;
				_strip.SetFlashAlpha(true, v);
			}, 0f, flashOutDuration));
		enemySeq.timeScale = CombatAnimationSpeed.SpeedScale;
		_flashEnemyTween = enemySeq;
	}

	// The canvas bar shook the bar root horizontally - a leftover from its left/right era that
	// had been invisible since the boundary turned horizontal (2026-09-10). R10: shake the
	// split along its own normal (vertical), on the same decaying-sine profile (duration,
	// vibrato, randomness 0). It is an offset on the split, not a shader effect, so the
	// contour field stays world-locked.
	private void ShakeSplit(float shareDelta)
	{
		float strengthPx = HpStripMath.ShakeStrengthPx(shareDelta, Screen.width, shakeAmplitudeFactor, shakeMinPx, shakeMaxPx);
		// Real viewport pixels (same conversion as the settle floor), not demo 740 px.
		_shakeStrengthWorld = HpStripMath.ScreenPxToWorld(strengthPx, _strip.PageHeight, Screen.height);
		_shakeElapsed = 0f;
		_shakeOffsetY = 0f;
		_shakeActive = true;
		WriteBoundary();
	}

	private void TickShake()
	{
		if (!_shakeActive)
		{
			return;
		}
		_shakeElapsed += Time.deltaTime * CombatAnimationSpeed.SpeedScale;
		float t = shakeDuration > 0.0001f ? _shakeElapsed / shakeDuration : 1f;
		if (t >= 1f)
		{
			_shakeActive = false;
			_shakeOffsetY = 0f;
			WriteBoundary();
			return;
		}
		_shakeOffsetY = _shakeStrengthWorld * (1f - t) * Mathf.Sin(t * Mathf.PI * 2f * shakeVibrato);
		WriteBoundary();
	}

	private void SyncDisplayedHp()
	{
		CombatInfoDisplayer displayer = CombatInfoDisplayer.me;
		if (displayer == null)
		{
			_displayedPlayerHp = 0;
			_displayedEnemyHp = 0;
			return;
		}
		_displayedPlayerHp = displayer.GetDisplayedOwnerHp();
		_displayedEnemyHp = displayer.GetDisplayedEnemyHp();
	}

	// The displayed HP, not the live value: a pending hit stays frozen on the numerics until
	// its animation lands, and the boundary must move with what the player is shown.
	private float DisplayedBoundaryY(float fallbackY)
	{
		CombatInfoDisplayer displayer = CombatInfoDisplayer.me;
		if (displayer == null)
		{
			return fallbackY;
		}
		float share = HpStripMath.PlayerShare(displayer.GetDisplayedOwnerHp(), displayer.GetDisplayedEnemyHp());
		return float.IsNaN(share)
			? fallbackY
			: HpStripMath.BoundaryY(CombatOriginY(), _strip.PageHeight, share);
	}

	private float BoundaryForShare(float share)
	{
		return HpStripMath.BoundaryY(CombatOriginY(), _strip.PageHeight, share);
	}

	private static float OpeningShare()
	{
		CombatManager cm = CombatManager.Me;
		if (cm == null || cm.ownerPlayerStatusRef == null || cm.enemyPlayerStatusRef == null)
		{
			return 0.5f;
		}
		float share = HpStripMath.PlayerShare(cm.ownerPlayerStatusRef.hpMax, cm.enemyPlayerStatusRef.hpMax);
		return float.IsNaN(share) ? 0.5f : share;
	}

	// Combat plays one selection slot above the shop when the driver travels, and on the shop
	// page itself when the driver is bypassed (the camera never moves there).
	private static float CombatOriginY()
	{
		return PhaseTransitionDriver.Available ? WorldTopoBackground.Me.CombatOriginY : HudWorldFlight.RigY;
	}

	private EnumStorage.GamePhase CurrentPhase()
	{
		if (_phaseManager == null)
		{
			_phaseManager = FindFirstObjectByType<PhaseManager>();
		}
		// Without a phase source neither the reset nor the poll may run, so report Result -
		// the one phase that does nothing here.
		return _phaseManager != null && _phaseManager.currentGamePhaseRef != null
			? _phaseManager.currentGamePhaseRef.Value()
			: EnumStorage.GamePhase.Result;
	}

	// VISUAL-FIX(2026-12-22): the HP boundary overshoot was easy to miss: a single OutBack at
	// amplitude 1 peaked only 3.7% of the travel past the target (~3.5 px for a 4-damage hit
	// on the 21/46 probe), under the ~4.7 px shake and inside the white ghost band.
	//   Cause:   OutBack's overshoot is proportional to the travel, and amplitude 1 was tiny.
	//   Affects: HpStripPresenter boundary settle (not the shader ghost/flash overlays).
	//   Regress: Play combat, take 1- and 4-damage hits: the split must clearly pass the new
	//            boundary, hold, then ease back to it. EditMode: HpStripMathTests overshoot
	//            goldens (OutBackPeakFraction, OvershootOverrunWorld).
	private void StartBoundarySettle(float targetY)
	{
		float startY = _baseBoundaryY;
		float travel = targetY - startY;
		if (Mathf.Abs(travel) < 0.0001f)
		{
			_baseBoundaryY = targetY;
			WriteBoundary();
			return;
		}
		if (fillSettleOvershoot <= 0f)
		{
			_boundaryTween = DOTween.To(() => startY, v =>
				{
					_baseBoundaryY = v;
					WriteBoundary();
				}, targetY, shareTweenDuration)
				.SetEase(Ease.OutCubic);
			_boundaryTween.timeScale = CombatAnimationSpeed.SpeedScale;
			return;
		}

		float pageHeight = _strip.PageHeight;
		float overrun = HpStripMath.OvershootOverrunWorld(
			travel, fillSettleOvershoot, pageHeight, fillSettleMinOvershootPx, Screen.height);
		float peakY = targetY + Mathf.Sign(travel) * overrun;
		float hold = Mathf.Clamp(fillSettlePeakHold, 0f, shareTweenDuration);
		float motion = shareTweenDuration - hold;
		if (motion <= 0f)
		{
			_baseBoundaryY = targetY;
			WriteBoundary();
			return;
		}
		float rise = motion * 0.5f;
		float settle = motion - rise;

		// Both segments pin their endpoints (start -> peak, peak -> target), so the start value
		// of each tween is fixed when the sequence is built, not read when it becomes active.
		Sequence sequence = DOTween.Sequence();
		sequence.Append(DOTween.To(() => startY, v =>
			{
				_baseBoundaryY = v;
				WriteBoundary();
			}, peakY, rise)
			.SetEase(Ease.OutQuad));
		if (hold > 0f)
		{
			sequence.AppendInterval(hold);
		}
		sequence.Append(DOTween.To(() => peakY, v =>
			{
				_baseBoundaryY = v;
				WriteBoundary();
			}, targetY, settle)
			.SetEase(Ease.InOutSine));
		// timeScale, not a scaled duration, so the tween re-reads the combat speed setting;
		// same convention as the retired canvas bar.
		sequence.timeScale = CombatAnimationSpeed.SpeedScale;
		_boundaryTween = sequence;
	}

	private void WriteBoundary()
	{
		if (_strip == null || float.IsNaN(_baseBoundaryY))
		{
			return;
		}
		float splitY = _baseBoundaryY + _shakeOffsetY;
		_strip.SetSplitWorldY(splitY);
		// Reuse the exact split just written to the sheet so band and split never tear mid-frame.
		WriteDamageGhostBand(true, splitY);
		WriteDamageGhostBand(false, splitY);
	}

	private void WriteDamageGhostBand(bool playerSide, float splitY)
	{
		if (_strip == null)
		{
			return;
		}
		if (!ComputeDamageGhostBand(playerSide, splitY, out float y0, out float y1))
		{
			return;
		}
		float alpha = playerSide ? _ghostPlayerAlpha : _ghostEnemyAlpha;
		_strip.SetGhostBand(playerSide, y0, y1, alpha);
	}

	private bool ComputeDamageGhostBand(bool playerSide, float splitY, out float y0, out float y1)
	{
		float? anchor = playerSide ? _damageGhostAnchorPlayerY : _damageGhostAnchorEnemyY;
		if (!anchor.HasValue)
		{
			y0 = 0f;
			y1 = 0f;
			return false;
		}
		// Far edge = the edge the collapse tween moves (top for player damage, bottom for enemy).
		float farEdgeY = playerSide ? _ghostPlayerY1 : _ghostEnemyY0;
		HpStripMath.DamageGhostBandBounds(anchor.Value, farEdgeY, splitY, out y0, out y1);
		return true;
	}

	private void CleanupEffects()
	{
		KillGhostTween(true);
		KillGhostTween(false);
		KillTween(ref _flashPlayerTween);
		KillTween(ref _flashEnemyTween);
		ClearGhostEdge(true);
		ClearGhostEdge(false);
		_ghostPlayerAlpha = 0f;
		_ghostEnemyAlpha = 0f;
		_flashPlayerAlpha = 0f;
		_flashEnemyAlpha = 0f;
		_shakeActive = false;
		_shakeOffsetY = 0f;
		if (_strip == null)
		{
			return;
		}
		_strip.SetGhostBand(true, _ghostPlayerY0, _ghostPlayerY1, 0f);
		_strip.SetGhostBand(false, _ghostEnemyY0, _ghostEnemyY1, 0f);
		_strip.SetFlashAlpha(false, 0f);
		_strip.SetFlashAlpha(true, 0f);
		WriteBoundary();
	}

	private void ClearGhostEdge(bool playerSide)
	{
		if (playerSide)
		{
			_ghostEdgePlayer = null;
			_damageGhostAnchorPlayerY = null;
		}
		else
		{
			_ghostEdgeEnemy = null;
			_damageGhostAnchorEnemyY = null;
		}
	}

	private void KillGhostTween(bool playerSide)
	{
		// No live damage sequence -> no anchor; prevents WriteBoundary from re-drawing ghosts
		// that heal or CleanupEffects just replaced or zeroed.
		if (playerSide)
		{
			_damageGhostAnchorPlayerY = null;
			KillTween(ref _ghostPlayerTween);
		}
		else
		{
			_damageGhostAnchorEnemyY = null;
			KillTween(ref _ghostEnemyTween);
		}
	}

	private void KillBoundaryTween()
	{
		KillTween(ref _boundaryTween);
	}

	private static void KillTween(ref Tween tween)
	{
		if (tween != null && tween.IsActive())
		{
			tween.Kill();
		}
		tween = null;
	}

	private void OnDestroy()
	{
		KillBoundaryTween();
		KillGhostTween(true);
		KillGhostTween(false);
		KillTween(ref _flashPlayerTween);
		KillTween(ref _flashEnemyTween);
	}
}
