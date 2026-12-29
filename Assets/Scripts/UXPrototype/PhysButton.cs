using System;
using System.Collections;
using DG.Tweening;
using TMPro;
using UnityEngine;

/// <summary>
/// Port of the UIKitDemo §02 ".phys" interaction state machine (docs/UIUX_Guidelines.md §2),
/// world-space only since the 2026-09-18 chrome convergence: rest -> hover (face lifts
/// toward the top-left light, hard shadow stays anchored on the ground) -> press (face
/// lands on the shadow) -> activate on release inside; holding and dragging out cancels
/// (R6); release fires (R7); a disabled face is dim, shadowless, and plays the
/// once-per-pointer-enter refusal animation (§2.2).
///
/// One invariant — the hit target never moves, only the visuals do (a moving collider
/// under a stationary cursor flickers enter/exit): a static root (BoxCollider2D sized to
/// the face/shadow/travel envelope, OnMouse input) plus a moving Visual group
/// (face + label) and a grounded shadow sibling. Release is read via a deterministic
/// Input.GetMouseButtonUp poll because OnMouseUp alone cannot distinguish an inside
/// release from a drag-out release (R6/R7).
///
/// Offsets are in face-local units; the caller converts design px per context (card-local
/// ≈ 3.2 units / 118 demo px, chrome uses RestShadowUnits-style constants).
///
/// All presses and activations consult ShopInputGate — the single shop-phase input gate.
/// </summary>
public class PhysButton : MonoBehaviour
{
	// VISUAL-FIX(2026-12-29): world buttons used mismatched rest/hover travels across builders and prefabs.
	//   Cause:    PhysButton defaulted to 0.1085, Tpl_WorldButton.prefab serialized 0.05, CreateWorldButton
	//             overwrote restShadow/hoverLift from caller args (0.05/0.06), and CompendiumWorldButton
	//             hardcoded 0.1085 while its prefab shadow stayed at (0.1, -0.1).
	//   Affects:  PhysButton defaults, Tpl_WorldButton.prefab, ShopWorldWidgets.CreateWorldButton,
	//             CompendiumWorldButton motion/shadow slot, ResultPillButton duration/overshoot source
	//   Regress:  RC-20261229-button-motion-unify-pill-press: all world buttons share 0.075 rest/hover travel
	//             (press lands on the shadow at (0.075, -0.075)), hover 0.16s OutBack 2.2, press 0.06s OutQuad.
	//   Related:  CompendiumWorldButton, ShopWorldWidgets.CreateWorldButton, ResultPillButton, RerollButton.prefab
	public const float SharedRestShadow = 0.075f;
	public const float SharedHoverLift = 0.075f;
	public const float SharedHoverDuration = 0.16f;
	public const float SharedPressDuration = 0.06f;
	public const float SharedHoverOvershoot = 2.2f;

	[Header("Physical Params (Guidelines 2.1; face-local units)")]
	[Tooltip("Rest shadow offset rs (unified 0.075 face-local units)")]
	public float restShadow = SharedRestShadow;
	[Tooltip("Hover lift toward the light hl (unified with restShadow)")]
	public float hoverLift = SharedHoverLift;
	public float hoverDuration = SharedHoverDuration;
	[Range(1f, 3f)]
	[Tooltip("Bounce overshoot of the hover lift (Ease.OutBack amplitude; 1.7 = UIKitDemo default, >2 keeps the rebound visible on this small travel)")]
	public float hoverOvershoot = SharedHoverOvershoot;
	[Tooltip("Press must stay shorter than hoverDuration (R5)")]
	public float pressDuration = SharedPressDuration;

	[Header("Disabled Refusal (Guidelines 2.2; face-local units / seconds)")]
	public float denyShift = 0.1628f;
	public float denyOutDuration = 0.08f;
	public int denyWiggles = 1;
	public float denySwingDuration = 0.11f;
	[Range(0f, 1f)]
	[Tooltip("Swing amplitude = denyShift * this, decaying 0.55 per wiggle")]
	public float denyAmplitudeFactor = 0.4f;
	public float denyHoldDuration = 0.15f;
	public float denyRetreatDuration = 0.12f;

	[Header("Hover Text Swap (Guidelines 3.1; optional, empty = off)")]
	public TMP_Text label;
	[Tooltip("Shown while hovered; the rest text is owned by the caller and rewritten on unhover")]
	public string hoverText = "";

	[Header("Authored Face Size (prefab-baked; runtime no-op)")]
	[Tooltip("True: ConfigureWorldFaceSize does nothing at runtime — face/shadow sizes, positions and the collider envelope stay exactly as authored in the prefab (2026-09-30 price button). The prefab-stage Sync Collider To Face helper still works. False: the face is re-fitted from the label text bounds on every price text change.")]
	public bool authoredFaceSize = false;

	private const float WiggleDecay = 0.55f;

	// Prefab-authored wiring (plan-shop-hud-prefab-widgets §3.5): prefab instances carry
	// these serialized; the runtime builders (price/reroll buttons) keep using the setters
	// below — both paths write the same fields, and the setters stay the write API for code.
	[SerializeField] private SpriteRenderer _faceRenderer;
	[SerializeField] private Transform _shadow;
	[SerializeField] private Transform _visualGroup;
	private Color _faceColor = Color.white;
	private Vector2 _faceOffset;
	private Tween _moveTween;
	private Coroutine _denyRoutine;
	private bool _denyPlayedThisEnter;
	private bool _pressed;
	private bool _externalDisabled;
	private bool _appliedDisabled;
	private bool _inputSuppressed;
	private bool _playGenericPressSfx = true;
	private Action _worldAction;
	private bool _activatingWorldAction;

	/// <summary>True while the pointer is over the face. Callers holding the rest label text (live price) skip their rewrite while this is set.</summary>
	public bool IsPointerOver { get; private set; }

	public bool IsDisabled => _externalDisabled;
	public bool IsInputSuppressed => _inputSuppressed;

	/// <summary>Current face sliced size (zero when no face) — the panels re-fit positions
	/// the reroll button by this instead of the retired panels.buttonWidth tuning.</summary>
	public Vector2 WorldFaceSize => _faceRenderer != null ? _faceRenderer.size : default;

	// VISUAL-FIX(2026-09-25): Reroll button face ignored panels.buttonWidth/buttonHeight
	//   tuning — only its shadow and collider resized.
	//   Cause:    Awake unconditionally ran _faceRenderer = GetComponent<SpriteRenderer>();
	//             the face lives on a child and the root has no SpriteRenderer, so the
	//             reference injected by SetWorldFace was overwritten with null.
	//             ShopSectionPanels.Bootstrap builds under a deactivated root, so Awake
	//             ran LATER (on activation) than SetWorldFace — the clobber won. The
	//             prefab top-bar buttons' serialized references were nulled the same way
	//             (their SetDisabled dim color silently no-oped).
	//   Affects:  PhysButton.Awake / ConfigureWorldFaceSize / ApplyDisabledVisual;
	//             ShopSectionPanels.ApplySharedStyle (reroll retune); ShopChrome
	//             top-bar Exit/Options buttons
	//   Regress:  Play: tune ShopUXManager.panels.buttonWidth/buttonHeight in the
	//             Inspector — the reroll face must resize together with its shadow;
	//             hover/press/disabled dim on price and top-bar buttons still works
	//   Related:  ShopSectionPanels.Bootstrap (inactive-root deferred Awake),
	//             ShopWorldWidgets.CreateWorldButton
	private void Awake()
	{
		// Self-renderer only (callers normally put the face on a child and assign it via
		// SetWorldFace); the shadow child must never be picked up here. Guard so a
		// deferred Awake (built under an inactive root) cannot clobber the injected
		// reference — see VISUAL-FIX(2026-09-25) above.
		if (_faceRenderer == null) _faceRenderer = GetComponent<SpriteRenderer>();
	}

	private void Update()
	{
		if (_inputSuppressed) return;
		if (GamePause.GameplayBlocked)
		{
			if (_pressed || IsPointerOver)
			{
				_pressed = false;
				IsPointerOver = false;
				EnterRestVisual();
			}
			return;
		}
		if (_pressed && Input.GetMouseButtonUp(0))
		{
			// Deterministic release poll: OnMouseUp alone cannot distinguish an inside
			// release from a drag-out release, and R6/R7 hinge on that difference.
			FinishPress(IsPointerOver);
		}
	}

	private void LateUpdate()
	{
		// R2: disabled = shadowless, except while the refusal animation mirrors the face
		// offset (Guidelines 2.2).
		if (_shadow == null) return;
		bool visible = isActiveAndEnabled && (!IsDisabled || _denyRoutine != null);
		if (_shadow.gameObject.activeSelf != visible) _shadow.gameObject.SetActive(visible);
	}

	private void OnDisable()
	{
		StopDeny();
		if (_moveTween != null && _moveTween.IsActive()) _moveTween.Kill();
		_pressed = false;
		IsPointerOver = false;
		_denyPlayedThisEnter = false;
		_inputSuppressed = false;
		if (_visualGroup != null) _visualGroup.localPosition = Vector3.zero;
	}

	#region Configuration

	/// <summary>
	/// The ground-anchored shadow transform (a child of this object). The shadow never
	/// moves — during press the face lands on top of it, which reads as the demo's
	/// shadow collapse without animating it.
	/// </summary>
	public void SetShadowTransform(Transform shadow)
	{
		_shadow = shadow;
	}

	/// <summary>
	/// The group carrying face + label. This is what hover/press/deny move; the root stays
	/// put so its collider is a stable hit target — a moving collider under a stationary
	/// cursor would flicker enter/exit at the edges.
	/// </summary>
	public void SetVisualGroup(Transform visualGroup)
	{
		_visualGroup = visualGroup;
	}

	/// <summary>
	/// The face sprite as a CHILD of this object — never the renderer on the root, because
	/// ConfigureWorldFaceSize may reposition the face and the root itself must not move
	/// (the label lives at the root origin).
	/// </summary>
	public void SetWorldFace(SpriteRenderer face)
	{
		_faceRenderer = face;
		if (face != null) _faceColor = face.color;
	}

	/// <summary>Caller-driven disabled state.</summary>
	public void SetDisabled(bool disabled)
	{
		_externalDisabled = disabled;
		if (disabled != _appliedDisabled)
		{
			_appliedDisabled = disabled;
			ApplyDisabledVisual(disabled);
		}
	}

	// VISUAL-FIX(2026-12-17): owned deck / 商店升级 price buttons still showed hover and refused
	//   clicks while the settle dim covered them.
	//   Cause:    the dim only locked selling; PhysButton hover/press feedback never knew about it.
	//   Affects:  PhysButton._inputSuppressed / SetInputSuppressed / Update / pointer handlers
	//   Regress:  Play: during the settle dim, deck/Upgrades price buttons show no hover/deny/press
	//             feedback and cannot sell; the top bar and pack flip controls stay live.
	//   Related:  ShopCardView.UpdatePriceDisplay; ShopSettleMode.RevealDimVisible
	/// <summary>
	/// Silences pointer feedback and activation without changing the enabled visual. The settle
	/// reveal uses it on deck/Upgrades price buttons while its dim is visible; top-bar controls
	/// stay live.
	/// </summary>
	public void SetInputSuppressed(bool suppressed)
	{
		if (_inputSuppressed == suppressed) return;
		_inputSuppressed = suppressed;
		if (suppressed)
		{
			StopDeny();
			_pressed = false;
			IsPointerOver = false;
			_denyPlayedThisEnter = false;
			EnterRestVisual();
		}
		else
		{
			RestoreHoverOrRest();
		}
	}

	/// <summary>What a release inside invokes. Swappable at runtime (shop price button flips buy/sell as the card changes side).</summary>
	public void SetWorldAction(Action action)
	{
		_worldAction = action;
	}

	/// <summary>Controls the generic press and release-confirm cues; handler-owned consequence cues can opt out.</summary>
	public void SetGenericPressSfx(bool enabled)
	{
		_playGenericPressSfx = enabled;
	}

	/// <summary>
	/// Face/shadow sliced size plus the root collider's envelope — the union of the face at
	/// rest, hover and press, the grounded shadow, and the deny excursion — so the pointer
	/// never leaves the hit area because the face moved away (edge flicker).
	/// Runtime no-op when <see cref="authoredFaceSize"/> is set — the prefab bake is final.
	/// </summary>
	public void ConfigureWorldFaceSize(Vector2 size, Vector2 center)
	{
		// Authored-size mode: every write below would clobber the authored prefab values.
		// isPlaying is false in prefab stage, so the Sync Collider To Face authoring
		// helper (ContextMenu) keeps working.
		if (authoredFaceSize && Application.isPlaying) return;
		if (_faceRenderer != null)
		{
			_faceRenderer.size = size;
			Vector3 p = _faceRenderer.transform.localPosition;
			_faceRenderer.transform.localPosition = new Vector3(center.x, center.y, p.z);
		}
		if (_shadow != null)
		{
			SpriteRenderer shadowSr = _shadow.GetComponent<SpriteRenderer>();
			if (shadowSr != null) shadowSr.size = size;
			Vector3 sp = _shadow.localPosition;
			_shadow.localPosition = new Vector3(center.x + restShadow, center.y - restShadow, sp.z);
		}
		BoxCollider2D col = GetComponent<BoxCollider2D>();
		if (col != null)
		{
			col.size = size + new Vector2(restShadow + denyShift, restShadow + denyShift);
			col.offset = center + new Vector2((restShadow - denyShift) / 2f, (denyShift - restShadow) / 2f);
		}
	}

	[ContextMenu("Sync Collider To Face")]
	private void SyncColliderToFace()
	{
		// Prefab-stage helper (plan-shop-hud-prefab-widgets §3.5): re-runs the exact
		// ConfigureWorldFaceSize union math against the face's CURRENT size — collider
		// envelope follows the resized face; face/shadow sizes re-write to the same values.
		if (_faceRenderer == null) return;
		Vector3 faceLocal = _faceRenderer.transform.localPosition;
		ConfigureWorldFaceSize(_faceRenderer.size, new Vector2(faceLocal.x, faceLocal.y));
	}

	#endregion

	#region Input

	private void OnMouseEnter()
	{
		PointerEnterCommon();
	}

	private void OnMouseExit()
	{
		PointerExitCommon();
	}

	private void OnMouseDown()
	{
		if (IsDisabled || _inputSuppressed || ShopInputGate.Blocked || GamePause.GameplayBlocked) return;
		_pressed = true;
		if (_playGenericPressSfx) Sfx.Play(SfxCue.BPress);
		EnterPressVisual();
	}

	private void PointerEnterCommon()
	{
		// Modal windows hold the shop input gate (enlarge preview): no hover arming, no
		// hover/deny visuals — press starts and release activations are already gated in
		// OnMouseDown / FinishPress.
		if (_inputSuppressed || ShopInputGate.Blocked || GamePause.GameplayBlocked) return;
		IsPointerOver = true;
		_denyPlayedThisEnter = false;
		if (IsDisabled)
		{
			PlayDenyOncePerEnter();
			return;
		}
		// R6: re-entering while still held re-presses.
		if (_pressed)
		{
			EnterPressVisual();
			return;
		}
		Sfx.Play(SfxCue.BHover);
		EnterHoverVisual();
	}

	private void PointerExitCommon()
	{
		IsPointerOver = false;
		StopDeny();
		// Held-out: the release poll cancels (R6); keep the pressed pose meanwhile.
		if (_pressed) return;
		EnterRestVisual();
	}

	// VISUAL-FIX(2026-12-22): pressing a PhysButton whose world action disables itself
	//   stacked B-Confirm with the refusal's B-Deny on the same frame.
	//   Cause:    FinishPress played B-Confirm, then the synchronous world action set
	//             disabled while the pointer stayed over, so ApplyDisabledVisual played B-Deny.
	//   Affects:  PhysButton.FinishPress / ApplyDisabledVisual; settle forward and any
	//             self-disabling world button
	//   Regress:  Play: hover/press/release 开始新局 with enough XP to disable it -> only
	//             B-Hover, B-Press and B-Confirm play; no B-Deny. Entering a disabled button
	//             or disabling the hovered button externally still plays B-Deny once.
	//   Related:  docs/SfxIterationGuide.md; docs/RegressionChecklist.md
	private void FinishPress(bool inside)
	{
		_pressed = false;
		if (inside && !IsDisabled && !_inputSuppressed && !ShopInputGate.Blocked && !GamePause.GameplayBlocked && _worldAction != null)
		{
			if (_playGenericPressSfx) Sfx.Play(SfxCue.BConfirm);
			_activatingWorldAction = true;
			try
			{
				_worldAction();
			}
			finally
			{
				_activatingWorldAction = false;
			}
		}
		RestoreHoverOrRest();
	}

	private void RestoreHoverOrRest()
	{
		if (!_inputSuppressed && IsPointerOver && !IsDisabled) EnterHoverVisual();
		else EnterRestVisual();
	}

	#endregion

	#region Visual State Machine

	private Vector2 HoverVector
	{
		get { return new Vector2(-hoverLift, hoverLift); } // toward the top-left light
	}

	private Vector2 PressVector
	{
		get { return new Vector2(restShadow, -restShadow); } // lands on the shadow (R5)
	}

	private void EnterHoverVisual()
	{
		TweenOffsetTo(HoverVector, hoverDuration, Ease.OutBack, hoverOvershoot);
		UpdateLabelSwap();
	}

	private void EnterRestVisual()
	{
		TweenOffsetTo(Vector2.zero, hoverDuration, Ease.OutQuad);
		UpdateLabelSwap();
	}

	private void EnterPressVisual()
	{
		TweenOffsetTo(PressVector, pressDuration, Ease.OutQuad);
	}

	// VISUAL-FIX(2026-12-15): the settle-mode 开始新局 button face turned pure white after the reveal
	//   Cause:    the disabled->enabled restore wrote _faceColor, which only SetWorldFace captures;
	//             prefab-authored faces (ExitButton, serialized _faceRenderer) never called it, so
	//             the field kept its Color.white default instead of the PaletteTint slot's value.
	//   Affects:  PhysButton.ApplyDisabledVisual (every PaletteTint-tinted prefab face); the
	//             settle forward button ShopSettleMode borrows from ShopChrome
	//   Regress:  Play: settle reveal finishes -> 开始新局 face is GreyWhite (ButtonFace), not pure
	//             white; EditMode: PhysButtonPaletteRestoreTests
	//   Related:  PaletteTint, Tpl_WorldButton/Face (slot 13 ButtonFace)
	private void ApplyDisabledVisual(bool disabled)
	{
		if (_faceRenderer != null)
		{
			if (disabled)
			{
				_faceRenderer.color = GameColorPalette.CardFaceDimColor;
			}
			else
			{
				// Re-resolve the live palette slot through the face's PaletteTint. The cached
				// capture stays the fallback for runtime-built faces that carry no tint.
				PaletteTint paletteTint = _faceRenderer.GetComponent<PaletteTint>();
				if (paletteTint != null) paletteTint.Apply();
				else _faceRenderer.color = _faceColor;
			}
		}
		if (disabled)
		{
			if (IsPointerOver && !_activatingWorldAction) PlayDenyOncePerEnter();
		}
		else
		{
			StopDeny();
			RestoreHoverOrRest();
		}
	}

	private void PlayDenyOncePerEnter()
	{
		if (_denyPlayedThisEnter || _inputSuppressed) return;
		_denyPlayedThisEnter = true;
		Sfx.Play(SfxCue.BDeny);
		if (Application.isPlaying) _denyRoutine = StartCoroutine(DenyRoutine());
	}

	/// <summary>
	/// Guidelines 2.2 refusal: slide out toward the light -> wiggle pairs with decaying
	/// amplitude around the out point -> recenter -> hold -> retreat. The grounded shadow
	/// never moves; the face slides over it.
	/// </summary>
	private IEnumerator DenyRoutine()
	{
		Vector2 outVec = new Vector2(-denyShift, denyShift);
		yield return TweenOffsetTo(outVec, denyOutDuration, Ease.OutQuad).WaitForCompletion();
		for (int k = 1; k <= denyWiggles; k++)
		{
			float amp = denyShift * denyAmplitudeFactor * Mathf.Pow(WiggleDecay, k - 1);
			yield return TweenOffsetTo(new Vector2(outVec.x + amp, outVec.y), denySwingDuration, Ease.Linear).WaitForCompletion();
			yield return TweenOffsetTo(new Vector2(outVec.x - amp, outVec.y), denySwingDuration, Ease.Linear).WaitForCompletion();
		}
		yield return TweenOffsetTo(outVec, denySwingDuration, Ease.Linear).WaitForCompletion();
		if (denyHoldDuration > 0f) yield return new WaitForSeconds(denyHoldDuration);
		yield return TweenOffsetTo(Vector2.zero, denyRetreatDuration, Ease.OutQuad).WaitForCompletion();
		_denyRoutine = null;
	}

	private void StopDeny()
	{
		if (_denyRoutine == null) return;
		StopCoroutine(_denyRoutine);
		_denyRoutine = null;
	}

	#endregion

	#region Offset Apply

	/// <summary>Moves only the Visual group; the root collider and grounded shadow stay put.</summary>
	private void ApplyOffset(Vector2 offset)
	{
		_faceOffset = offset;
		if (_visualGroup != null)
		{
			_visualGroup.localPosition = offset; // group rest base is the local origin
		}
	}

	private Tween TweenOffsetTo(Vector2 target, float duration, Ease ease, float? overshoot = null)
	{
		if (_moveTween != null && _moveTween.IsActive()) _moveTween.Kill();
		_moveTween = DOTween.To(() => _faceOffset, ApplyOffset, target, duration)
			.SetEase(ease, overshoot ?? float.NaN);
		return _moveTween;
	}

	private void UpdateLabelSwap()
	{
		if (label == null || string.IsNullOrEmpty(hoverText)) return;
		if (!_inputSuppressed && IsPointerOver && !IsDisabled) label.text = hoverText;
		// The rest text is owned by the caller; it rewrites on the next unhover tick.
	}

	#endregion
}
