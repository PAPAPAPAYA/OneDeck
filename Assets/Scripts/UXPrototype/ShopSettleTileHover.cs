using DG.Tweening;
using UnityEngine;

/// <summary>
/// Hover lift + grounded big shadow for the settle meta tiles (SettleTile_* / SettleUnlock_*).
/// Front-face rule (ShopCardView / CompendiumCardView): the visible face rises up-left on
/// ShopUXManager's hover params while the current big shadow stays pinned at its rest world
/// spot, reattaching once the face lands back home. The lift is a LOCAL offset of the tile root
/// (CompendiumCardView rule): the root carries restScale, so the world travel scales with the
/// tile exactly like its reveal size does.
/// </summary>
public class ShopSettleTileHover : MonoBehaviour
{
	private const float FallbackHoverLift = 0.25f;
	private const float FallbackHoverDuration = 0.16f;
	private const float FallbackHoverOvershoot = 2.2f;
	private const string BackShadowNode = "BackShadow";
	private const string FaceNode = "Face";
	private const string FaceBigShadowNode = "PhysicalCardBigShadow";

	private ShopSettleFlipCard _flip;
	private Collider2D _collider;
	private Camera _cam;

	private bool _hovered;
	private bool _restCaptured;
	private Tween _tween;
	private Vector3 _restLocal;
	private Bounds _restBounds;

	private bool _pinActive;
	private Transform _pinTr;
	private Vector3 _pinRestLocal;
	private Vector3 _pinRestWorld;

	private Transform _backShadowTr;
	private Transform _faceShadowTr;

	/// <summary>Wire the flip owner once, right after SpawnMetaTile assembles the tile.</summary>
	public void Bind(ShopSettleFlipCard flip)
	{
		_flip = flip;
	}

	public bool IsHovered { get { return _hovered; } }

	private void OnMouseEnter()
	{
		TryArm();
	}

	private void Update()
	{
		if (_pinActive) ApplyShadowPin();
		if (!_hovered) return;
		// OnMouseExit is deliberately not used to end the lift: the lifted tile moves under the
		// cursor, so the release test is the REST-pose retention rect (ShopCardView flicker rule).
		if (HoverGatesClosed() || !IsCursorInHoverRetention()) Drop();
	}

	/// <summary>Same gate set for arm and per-frame release, so a gate closing mid-hover drops cleanly.</summary>
	private bool HoverGatesClosed()
	{
		// ShopInputGate.Blocked already covers GamePause.GameplayBlocked.
		return ShopInputGate.Blocked
			|| PhaseTransitionDriver.FlightInProgress
			|| _flip == null || !_flip.CanHover;
	}

	private void TryArm()
	{
		if (_hovered || HoverGatesClosed()) return;
		ShopUXManager ux = ShopUXManager.Instance;
		float lift = FallbackHoverLift;
		float duration = FallbackHoverDuration;
		float overshoot = FallbackHoverOvershoot;
		if (ux != null)
		{
			if (!ux.hoverLiftEnabled) return;
			lift = ux.hoverLift;
			duration = Mathf.Max(0.01f, ux.hoverLiftDuration);
			overshoot = ux.hoverLiftOvershoot;
		}
		EnsureRestPose();
		EnsureShadowRefs();
		_hovered = true;
		Sfx.Play(SfxCue.CHover);
		ArmShadowPin();
		KillTween();
		Vector3 target = _restLocal + new Vector3(-lift, lift, 0f);
		_tween = transform.DOLocalMove(target, duration)
			.SetEase(Ease.OutBack, overshoot)
			.SetUpdate(UpdateType.Normal, true)
			.OnUpdate(ApplyShadowPin)
			.OnComplete(ApplyShadowPin);
	}

	private void Drop()
	{
		_hovered = false;
		ShopUXManager ux = ShopUXManager.Instance;
		float duration = ux != null ? Mathf.Max(0.01f, ux.hoverLiftDuration) : FallbackHoverDuration;
		KillTween();
		_tween = transform.DOLocalMove(_restLocal, duration)
			.SetEase(Ease.OutQuad)
			.SetUpdate(UpdateType.Normal, true)
			.OnUpdate(ApplyShadowPin)
			.OnComplete(() =>
			{
				ApplyShadowPin();
				// The shadow stays grounded through the drop-back glide, then reattaches at rest
				// so it rides the next owner (flip squash, fly-away) like the front-face cards.
				if (!_hovered) ReattachShadowPin();
			});
	}

	/// <summary>Flip start / fly-away / disable: kill the tween, snap home, let the shadow ride the next owner.</summary>
	public void ResetImmediate()
	{
		KillTween();
		_hovered = false;
		ReattachShadowPin();
		if (_restCaptured) transform.localPosition = _restLocal;
	}

	/// <summary>Flip midpoint: the face prefab's own shadows take over — the runtime back shadow must not double them.</summary>
	public void ConcealBackShadow()
	{
		if (_backShadowTr != null) _backShadowTr.gameObject.SetActive(false);
	}

	// Deterministic EditMode helpers (CompendiumCardView.CompleteHoverForTests precedent): the
	// pointer is not simulated, so arm/drop run the real path and land the tween immediately.
	public void ArmHoverForTests()
	{
		TryArm();
		CompleteTween();
	}

	public void DropHoverForTests()
	{
		if (!_hovered) return;
		Drop();
		CompleteTween();
	}

	private void CompleteTween()
	{
		if (_tween != null && _tween.IsActive()) _tween.Complete();
	}

	private void EnsureRestPose()
	{
		if (_restCaptured) return;
		_restCaptured = true;
		_restLocal = transform.localPosition;
		_collider = GetComponent<Collider2D>();
		if (_collider != null) _restBounds = _collider.bounds;
	}

	private void EnsureShadowRefs()
	{
		if (_backShadowTr == null)
		{
			Transform found = transform.Find(BackShadowNode);
			if (found != null) _backShadowTr = found;
		}
		if (_faceShadowTr == null)
		{
			Transform face = transform.Find(FaceNode);
			if (face != null)
			{
				Transform nested = FindDeepChildTransform(face, FaceBigShadowNode);
				if (nested != null) _faceShadowTr = nested;
			}
		}
	}

	private void ArmShadowPin()
	{
		// Re-hover during the drop-back glide keeps the ORIGINAL rest capture, never a mid-air pose.
		if (_pinActive) return;
		bool preFlip = _flip == null || !_flip.Flipped;
		Transform tr = preFlip ? _backShadowTr : _faceShadowTr;
		if (tr == null || !tr.gameObject.activeInHierarchy) return;
		_pinTr = tr;
		_pinRestLocal = tr.localPosition;
		_pinRestWorld = tr.position;
		_pinActive = true;
	}

	private void ApplyShadowPin()
	{
		if (!_pinActive || _pinTr == null) return;
		_pinTr.position = _pinRestWorld;
	}

	private void ReattachShadowPin()
	{
		_pinActive = false;
		if (_pinTr != null) _pinTr.localPosition = _pinRestLocal;
		_pinTr = null;
	}

	private bool IsCursorInHoverRetention()
	{
		if (_collider == null)
		{
			_collider = GetComponent<Collider2D>();
			if (_collider == null) return true; // cannot test: keep the lift (ShopCardView fallback)
		}
		if (_cam == null)
		{
			_cam = Camera.main;
			if (_cam == null) return true;
		}
		Vector3 screenPos = Input.mousePosition;
		screenPos.z = _cam.WorldToScreenPoint(_restBounds.center).z;
		Vector3 worldPos = _cam.ScreenToWorldPoint(screenPos);
		ShopUXManager ux = ShopUXManager.Instance;
		float margin = ux != null ? ux.hoverRetentionMargin : 0f;
		Bounds retention = _restBounds;
		retention.Expand(margin * 2f);
		return retention.Contains(worldPos);
	}

	private void KillTween()
	{
		if (_tween != null && _tween.IsActive()) _tween.Kill();
		_tween = null;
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

	private void OnDisable()
	{
		ResetImmediate();
	}
}
