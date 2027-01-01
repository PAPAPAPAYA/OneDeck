using DG.Tweening;
using UnityEngine;

/// <summary>
/// Settle-spread hover lift for ordinary cards (SettleCard_*). Mirrors the ShopSettleTileHover
/// contract (left-up lift, big shadow world-pinned at the rest spot, OutBack up / OutQuad down,
/// ShopUXManager hover params), but ordinary cards own their transform through CardPhysObjScript
/// tweens, so the lift goes through phys.SetTargetPosition and the shadow pin targets
/// phys.bigShadowRenderer — the same borrow-the-phys-tween pattern the shop shelf uses
/// (ShopCardView.TryArmHoverLift). Both faces lift: face-down backs match the meta tiles, and
/// face-up fronts already share the phys hover component with the shelf (outside combat phys
/// hover is tooltip-only and never writes the position), so the two mechanisms coexist exactly
/// as they do on the shelf. Never arm during the spawn flights (position/scale tweens) — the
/// same window the flip component queues clicks — and release on flip start / fly-away /
/// disable via ResetImmediate, which snaps the card home ONLY if this hover actually lifted it.
/// </summary>
public class ShopSettleCardHover : MonoBehaviour
{
	// Fallbacks mirror ShopUXManager's hover defaults so a missing manager (tests) keeps the
	// production feel; a live manager always wins.
	private const float FallbackHoverLift = 0.25f;
	private const float FallbackHoverDuration = 0.16f;
	private const float FallbackHoverOvershoot = 2.2f;
	private const float FallbackRetentionMargin = 0.25f;

	private CardPhysObjScript _phys;
	private ShopSettleFlipCard _flip;
	private Collider2D _collider;
	private Camera _camera;
	private bool _hovered;
	private Vector3 _restWorld;
	private Bounds _restBounds;
	private bool _restCaptured;
	private Transform _pinShadowTr;
	private Vector3 _pinShadowRestLocal;
	private Vector3 _pinShadowRestWorld;
	private bool _pinShadowActive;

	public bool IsHovered { get { return _hovered; } }

	public void Bind(CardPhysObjScript phys, ShopSettleFlipCard flip)
	{
		_phys = phys;
		_flip = flip;
	}

	private void OnMouseEnter()
	{
		TryArm();
	}

	private void Update()
	{
		if (_pinShadowActive) UpdateShadowPin();
		if (!_hovered) return;
		if (_phys == null || _phys.TargetPosition != LiftedTarget())
		{
			// Another owner took the target (fly-away flight, phase transition, retune) or the
			// card went away: release silently — the pinned shadow rides the new owner and the
			// position is not ours to write (the shelf's enlarge-release rule).
			_hovered = false;
			return;
		}
		if (PerFrameGatesClosed() || !IsCursorInHoverRetention())
		{
			Drop();
		}
	}

	private void OnDisable()
	{
		ResetImmediate();
	}

	/// <summary>
	/// Arm the lift. Every gate must pass while the card is AT REST (the position/scale-tween
	/// gates also cover the spawn entry + scale-in, the window where the flip component queues
	/// clicks), mirroring ShopSettleTileHover's CanHover window. OnMouseExit is deliberately not
	/// used — the lifted card moves under the cursor, so Update polls a rest-pose retention rect.
	/// </summary>
	private void TryArm()
	{
		if (_hovered || !ArmGatesOpen()) return;
		if (_collider == null) _collider = GetComponent<Collider2D>();
		if (_collider == null) return; // no collider: no retention rect, never arm (shelf rule)
		// Gates guarantee the card sits at rest here, so TargetPosition IS the rest world pose.
		_restWorld = _phys.TargetPosition;
		_restBounds = _collider.bounds;
		_restCaptured = true;
		_hovered = true;
		// C-Hover: the same shared paper-tick cue as the shelf lift (SH-01).
		Sfx.Play(SfxCue.CHover);
		ArmShadowPin();
		ShopUXManager ux = ShopUXManager.Instance;
		float overshoot = ux != null ? ux.hoverLiftOvershoot : FallbackHoverOvershoot;
		_phys.SetTargetPosition(LiftedTarget(), Ease.OutBack, CurrentDuration(), overshoot);
	}

	private bool ArmGatesOpen()
	{
		// ShopInputGate.Blocked already covers GamePause.GameplayBlocked.
		if (ShopInputGate.Blocked || PhaseTransitionDriver.FlightInProgress) return false;
		if (_phys == null) return false;
		if (_phys.IsPositionTweenPlaying || _phys.IsScaleTweenPlaying) return false;
		if (_flip != null && !_flip.CanHover) return false;
		ShopUXManager ux = ShopUXManager.Instance;
		return ux == null || ux.hoverLiftEnabled;
	}

	private bool PerFrameGatesClosed()
	{
		// IsPositionTweenPlaying is deliberately absent: the arm/drop tweens ARE position tweens,
		// and the foreign-target check in Update covers every other owner.
		if (ShopInputGate.Blocked || PhaseTransitionDriver.FlightInProgress) return true;
		if (_flip != null && !_flip.CanHover) return true;
		ShopUXManager ux = ShopUXManager.Instance;
		return ux != null && !ux.hoverLiftEnabled;
	}

	private Vector3 LiftedTarget()
	{
		float lift = CurrentLift();
		return _restWorld + new Vector3(-lift, lift, 0f);
	}

	private void Drop()
	{
		_hovered = false;
		if (_phys == null) return;
		// Never stomp a target another owner set: only settle home when the card still sits on
		// OUR lifted target (the fly-away / transition owners retarget it away first).
		if (_phys.TargetPosition != LiftedTarget()) return;
		_phys.SetTargetPosition(_restWorld, Ease.OutQuad, CurrentDuration());
	}

	/// <summary>
	/// Hard reset from the flip start and the fly-away. Snaps the card home only when THIS hover
	/// actually moved it; a reset that arrives mid-spawn (no hover yet) must not kill the entry
	/// or scale flights, and one that arrives mid-drop-glide lets the glide finish on the phys
	/// side while the shadow reattached below rides it home.
	/// </summary>
	public void ResetImmediate()
	{
		bool wasHovered = _hovered;
		_hovered = false;
		ReattachShadowPin();
		if (wasHovered && _restCaptured && _phys != null) _phys.SetPositionImmediate(_restWorld);
	}

	private void ArmShadowPin()
	{
		_pinShadowTr = null;
		SpriteRenderer bigShadow = _phys != null ? _phys.bigShadowRenderer : null;
		if (bigShadow != null && bigShadow.gameObject.activeInHierarchy)
		{
			_pinShadowTr = bigShadow.transform;
			_pinShadowRestLocal = _pinShadowTr.localPosition;
			_pinShadowRestWorld = _pinShadowTr.position;
			_pinShadowActive = true;
		}
	}

	/// <summary>
	/// The big shadow holds the rest world spot while the face is off its rest spot FOR THE
	/// SHADOW'S reason (the lift, or the settle-home glide), and reattaches the moment that
	/// reason ends — a foreign flight (fly-away) carries it instead.
	/// </summary>
	private void UpdateShadowPin()
	{
		if (PhaseTransitionDriver.FlightInProgress)
		{
			ReattachShadowPin();
			return;
		}
		bool faceOffRest = _hovered
			|| (_phys != null && _phys.IsPositionTweenPlaying && _phys.TargetPosition == _restWorld);
		if (faceOffRest)
		{
			if (_pinShadowTr != null) _pinShadowTr.position = _pinShadowRestWorld;
		}
		else
		{
			ReattachShadowPin();
		}
	}

	private void ReattachShadowPin()
	{
		_pinShadowActive = false;
		if (_pinShadowTr != null) _pinShadowTr.localPosition = _pinShadowRestLocal;
	}

	/// <summary>
	/// Cursor still inside the card's REST bounds (sampled at arm) expanded by
	/// hoverRetentionMargin; the cursor is projected onto the rest pose's z plane so the lift
	/// displacement never changes what the cursor "hits" (shelf rule).
	/// </summary>
	private bool IsCursorInHoverRetention()
	{
		if (_collider == null)
		{
			_collider = GetComponent<Collider2D>();
			if (_collider == null) return true; // cannot test: keep the lift (shelf fallback)
		}
		if (_camera == null)
		{
			_camera = Camera.main;
			if (_camera == null) return true;
		}
		Vector3 screenPos = Input.mousePosition;
		screenPos.z = _camera.WorldToScreenPoint(_restBounds.center).z;
		Vector3 worldPos = _camera.ScreenToWorldPoint(screenPos);
		float margin = FallbackRetentionMargin;
		ShopUXManager ux = ShopUXManager.Instance;
		if (ux != null) margin = ux.hoverRetentionMargin;
		Bounds retention = _restBounds;
		retention.Expand(margin * 2f);
		return retention.Contains(worldPos);
	}

	private static float CurrentLift()
	{
		ShopUXManager ux = ShopUXManager.Instance;
		return ux != null ? ux.hoverLift : FallbackHoverLift;
	}

	private static float CurrentDuration()
	{
		ShopUXManager ux = ShopUXManager.Instance;
		return ux != null ? Mathf.Max(0.01f, ux.hoverLiftDuration) : FallbackHoverDuration;
	}

	// Test seam: run the real arm/drop path, complete the phys tweens so assertions see the
	// settled pose, then run the pin update once (EditMode has no frame loop — the pin rides
	// Update in play, exactly like the shelf's UpdateLiftPins).
	public void ArmHoverForTests()
	{
		TryArm();
		if (_phys != null) DOTween.Complete(_phys.transform);
		UpdateShadowPin();
	}

	public void DropHoverForTests()
	{
		Drop();
		if (_phys != null) DOTween.Complete(_phys.transform);
		UpdateShadowPin();
	}
}
