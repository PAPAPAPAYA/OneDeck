using DG.Tweening;
using UnityEngine;

/// <summary>
/// Cross-page HP strip driver (plan-hp-strip-2026-12-13). The world topo sheet IS the HP bar,
/// so the only thing written here is the sheet's split: one world Y, player region below it,
/// enemy region above it. At rest the split is the shop page's top edge (shop all player,
/// selection page all enemy); the shop-to-combat travel sweeps it up to the opening boundary;
/// from then on it follows the displayed HP share, and nothing resets it until a settled shop
/// is reached again - so Result keeps the final ratio. Runtime-created: no scene object, no
/// serialized references.
/// </summary>
public class HpStripPresenter : MonoBehaviour
{
	private static HpStripPresenter Me;

	[Header("Tuning")]
	[Tooltip("Boundary settle tween duration in seconds at normal combat speed.")]
	public float shareTweenDuration = 0.25f;

	[Tooltip("OutBack overshoot of the boundary settle tween. 0 = no bounce.")]
	public float fillSettleOvershoot = 1f;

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

	// LateUpdate on purpose: the rig's tween has already stepped for this frame, so the sweep
	// tracks the exact position the camera renders with.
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
			PollBoundary();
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
		_strip.SetSplitWorldY(_strip.ShopTopY);
	}

	private void EnterSweep()
	{
		KillBoundaryTween();
		// Max HP, not a displayed reading: the edge fires before combat shows anything, and
		// both sides always open at full.
		_sweepFromY = _strip.ShopTopY;
		_sweepFromRigY = _strip.CombatOriginY - _strip.PageHeight;
		_sweepToY = HpStripMath.BoundaryY(_strip.CombatOriginY, _strip.PageHeight, OpeningShare());
		_targetY = float.NaN;
		_state = StripState.Sweeping;
		_strip.SetSplitWorldY(_sweepFromY);
	}

	// The split rides the rig's own eased position rather than a second tween: the two cannot
	// drift apart, and the camera's overshoot carries over to the boundary. The target is
	// re-read every frame: the enemy's max HP is populated in the same frame the travel
	// starts, in an order this presenter does not control.
	private void TrackSweep()
	{
		_sweepToY = HpStripMath.BoundaryY(_strip.CombatOriginY, _strip.PageHeight, OpeningShare());
		float progress = HpStripMath.TravelProgress(HudWorldFlight.RigY, _sweepFromRigY, _strip.PageHeight);
		_strip.SetSplitWorldY(HpStripMath.SweepY(_sweepFromY, _sweepToY, progress));
	}

	private void FinishSweep()
	{
		_state = StripState.Boundary;
		_targetY = DisplayedBoundaryY(_sweepToY);
		_strip.SetSplitWorldY(_targetY);
	}

	private void PollBoundary()
	{
		float targetY = DisplayedBoundaryY(float.NaN);
		if (float.IsNaN(targetY) || Mathf.Approximately(targetY, _targetY))
		{
			return;
		}
		KillBoundaryTween();
		_targetY = targetY;
		if (_state != StripState.Boundary)
		{
			// No travel ran (driver bypass, tutorial combat): enter combat at the reading.
			_state = StripState.Boundary;
			_strip.SetSplitWorldY(targetY);
			return;
		}
		_boundaryTween = DOTween.To(() => _strip.SplitWorldY, v => _strip.SetSplitWorldY(v), targetY, shareTweenDuration)
			.SetEase(Ease.OutBack, fillSettleOvershoot);
		// timeScale, not a scaled duration, so the tween re-reads the combat speed setting;
		// same convention as the retired canvas bar.
		_boundaryTween.timeScale = CombatAnimationSpeed.SpeedScale;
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

	private void KillBoundaryTween()
	{
		if (_boundaryTween != null && _boundaryTween.IsActive())
		{
			_boundaryTween.Kill();
		}
		_boundaryTween = null;
	}

	private void OnDestroy()
	{
		KillBoundaryTween();
	}
}
