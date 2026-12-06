using DG.Tweening;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Combat HP compare bar (full-screen vertical split background: enemy top, player bottom). Pure presentation; no game-logic changes.
/// Polls CombatInfoDisplayer's displayed HP values — the same queue-frozen values the
/// HP text shows — so the bar changes exactly when a hit lands.
/// Motion design validated in docs/demo/CombatHPBarDemo.html.
/// Plan: plans/plan-hp-compare-bar-2026-07-18.md
/// </summary>
public class CombatHPBarPresenter : MonoBehaviour
{
	[Header("Wiring")]
	public RectTransform barRoot;
	public Image playerSeg;
	public Image enemySeg;
	public Image playerGhost;
	public Image enemyGhost;
	public Image playerFlash;
	public Image enemyFlash;
	public GamePhaseSO gamePhaseRef;
	public Canvas canvas;
	// NOT part of the missing-reference guard in Awake(): when unwired, Awake
	// creates a fallback shadow instead of disabling the component.
	public Image barShadow;

	[Header("Tuning (defaults from CombatHPBarDemo.html)")]
	public float shareTweenDuration = 0.25f;
	public float ghostHoldDelay = 0.35f;
	public float ghostCollapseDuration = 0.43f;
	public float ghostBaseAlpha = 0.8f;
	public float flashPeakAlpha = 0.85f;
	public float flashInDuration = 0.10f;
	public float flashOutDuration = 0.12f;
	public float shakeDuration = 0.32f;
	public float shakeAmplitudeFactor = 0.12f;
	public float shakeMinPx = 2f;
	public float shakeMaxPx = 14f;
	public int shakeVibrato = 10;
	public float healFlashAlpha = 0.75f;
	public float healFlashDuration = 0.45f;
	public float lowHpThreshold = 0.25f;
	public float pulseTargetAlpha = 0.55f;
	public float pulseHalfDuration = 0.45f;
	public float ghostMinDelta = 0.004f;
	[Tooltip("OutBack overshoot for the fill settle tween: 0 = no bounce (plain ease-out); DOTween default 1.7 ~ the classic ~10%-of-travel bounce.")]
	public float fillSettleOvershoot = 1f;

	[Header("Shadow (single tuning entry point; Awake normalizes the scene Image)")]
	public Vector2 shadowOffset = new Vector2(4f, -4f);
	public float shadowPadding = 6f;

	[Header("Edit Mode Preview")]
	[Tooltip("Edit Mode only: shows the bar with a sample HP split so the real segment arrangement is visible in the Scene/Game view without entering Play Mode.")]
	public bool editModePreview = true;
	public int previewPlayerHp = 20;
	public int previewEnemyHp = 20;

	private int _displayedPlayerHp;
	private int _displayedEnemyHp;
	private bool _wasInCombat;
	private float _targetPlayerPct = 0.5f;
	private Vector2 _barRootBasePos;

	// 2026-10-03: world pin during driver travels — the bar is combat PAGE content and
	// slides with the page (in from the top edge on Shop->Combat, up out on Result->Shop)
	// instead of popping in/out at landing. Same HudWorldFlight re-projection as the
	// icon/pill flights, pinned (no tween).
	private HudWorldFlight _pin;
	private PhaseTransitionDriver.TransitionTravel _lastTravel = PhaseTransitionDriver.TransitionTravel.None;

	// Farthest old boundary of an unfinished ghost trail per side (playerPct
	// coordinates), so rapid successive hits accumulate into one continuous trail.
	private float? _ghostEdgePlayer;
	private float? _ghostEdgeEnemy;

	private Tween _playerFillTween;
	private Tween _enemyFillTween;
	private Tween _playerPulseTween;
	private Tween _enemyPulseTween;
	private bool _playerPulsing;
	private bool _enemyPulsing;

	private void Awake()
	{
		if (barRoot == null || playerSeg == null || enemySeg == null
			|| playerGhost == null || enemyGhost == null
			|| playerFlash == null || enemyFlash == null || gamePhaseRef == null)
		{
			Debug.LogError("[CombatHPBarPresenter] Missing serialized reference(s), disabling.");
			enabled = false;
			return;
		}
		if (canvas == null)
		{
			canvas = GetComponentInParent<Canvas>();
		}
		_barRootBasePos = barRoot.anchoredPosition;
		// VISUAL-FIX(2026-07-18): HP compare bar renders fully in the enemy color
		//   Cause:    Image.type=Filled with sprite == null silently ignores fillAmount
		//             and renders the full quad; the enemy segment (later sibling, on
		//             top) covered the player segment, so the whole bar looked red.
		//   Affects:  CombatHPBarPresenter segment/flash images (Filled type)
		//   Regress:  Enter combat at 20/20 HP: bar must show a left player-color half
		//             and a right enemy-color half; uneven HP must render proportional
		//             segment widths (e.g. 10/20 vs 20 -> 1/3 vs 2/3).
		EnsureFilledSprites();
		EnsureBarShadow();
		GameColorPalette palette = GameColorPalette.Me;
		if (palette != null && (palette.hpBarPlayer == null || palette.hpBarEnemy == null || palette.hpBarShadow == null))
		{
			Debug.LogWarning("[CombatHPBarPresenter] GameColorPalette HP bar fields (hpBarPlayer/hpBarEnemy/hpBarShadow) not fully wired; unwired colors fall back to white.");
		}
		playerSeg.color = GameColorPalette.HpBarPlayerColor;
		enemySeg.color = GameColorPalette.HpBarEnemyColor;
		SetAlpha(playerGhost, 0f);
		SetAlpha(enemyGhost, 0f);
		SetAlpha(playerFlash, 0f);
		SetAlpha(enemyFlash, 0f);
		barRoot.gameObject.SetActive(false);
	}

	// Live-retune the shadow while editing: Inspector edits to
	// shadowOffset/shadowPadding renormalize the wired shadow Image immediately
	// (skips the Awake fallback creation). Also applies the Edit Mode preview
	// (segment fills + colors, same fill math as EnterCombat) so the real bar
	// arrangement is visible in the Scene/Game view without entering Play Mode;
	// palette color changes live-update via the ColorSO/GameColorPalette events.
	// Deferred: touching the RectTransform inside OnValidate raises
	// OnRectTransformDimensionsChange via SendMessage, which Unity forbids there.
	private void OnValidate()
	{
#if UNITY_EDITOR
		if (!Application.isPlaying)
		{
			SubscribeColorEvents();
		}
		UnityEditor.EditorApplication.delayCall += () =>
		{
			if (barShadow != null)
			{
				NormalizeBarShadow();
			}
			ApplyEditModePreview();
		};
#endif
	}

#if UNITY_EDITOR
	// Same fill math as EnterCombat with palette colors, so the real segment
	// arrangement is visible in the Scene/Game view without entering Play Mode.
	private void ApplyEditModePreview()
	{
		if (Application.isPlaying || !editModePreview || barRoot == null || playerSeg == null
			|| enemySeg == null)
		{
			return;
		}
		int total = Mathf.Max(1, previewPlayerHp + previewEnemyHp);
		float pct = (float)previewPlayerHp / total;
		playerSeg.fillAmount = pct;
		enemySeg.fillAmount = 1f - pct;
		playerSeg.color = GameColorPalette.HpBarPlayerColor;
		enemySeg.color = GameColorPalette.HpBarEnemyColor;
	}
#endif

	private void Update()
	{
		// Travel edges drive the world pin BEFORE the visibility edge block (same ordering
		// convention as the icon/pill presenters).
		var travel = PhaseTransitionDriver.Travel;
		if (travel != _lastTravel)
		{
			OnTravelEdge(travel);
			_lastTravel = travel;
		}
		// VISUAL-FIX(2026-10-03): HP compare bar popped in/out at transition landings
		//   Cause:    SuppressCombatCanvasUI held the bar hidden until the camera landed,
		//             then EnterCombat SetActive'd it in one frame; on Result->Shop,
		//             ExitCombat hid it at travel start. The demo's combat HP display is
		//             page content (v1.1 topo: red band) and slides with the camera.
		//   Affects:  CombatHPBarPresenter.Update (visibility rule), OnTravelEdge (pin)
		//   Regress:  离开商店: the bar slides IN from the top edge with the page; combat
		//             behavior (fills/ghost/flash/shake/pulse) unchanged; Result->Shop: the
		//             bar reappears on the combat page at travel start and slides UP out;
		//             driver bypass (headless/seed): Travel stays None — the rule reduces to
		//             Combat-only, byte-identical to before.
		//   Related:  docs/PhaseTransition.md (HUD world flights), HudWorldFlight.Pin
		bool visible = gamePhaseRef.Value() == EnumStorage.GamePhase.Combat
			|| travel != PhaseTransitionDriver.TransitionTravel.None;
		if (visible && !_wasInCombat)
		{
			EnterCombat();
		}
		else if (!visible && _wasInCombat)
		{
			ExitCombat();
		}
		_wasInCombat = visible;
		if (!visible)
		{
			return;
		}

		int playerHp = CombatInfoDisplayer.me != null ? CombatInfoDisplayer.me.GetDisplayedOwnerHp() : 0;
		int enemyHp = CombatInfoDisplayer.me != null ? CombatInfoDisplayer.me.GetDisplayedEnemyHp() : 0;

		int oldTotal = _displayedPlayerHp + _displayedEnemyHp;
		float oldPct = oldTotal > 0 ? (float)_displayedPlayerHp / oldTotal : 0.5f;
		int total = playerHp + enemyHp;
		float playerPct = total > 0 ? (float)playerHp / total : 0.5f;

		UpdateFills(playerPct);

		// Classify effects PER SIDE from each side's displayed-HP delta — never from
		// share diffs. Shares are complementary, so one side's change flips both
		// shares; share-diff classification would fire phantom damage on the side
		// that was not hit. The demo classifies by the changed side's HP delta sign.
		float shareDelta = Mathf.Abs(playerPct - oldPct);
		if (shareDelta >= ghostMinDelta)
		{
			int dPlayer = playerHp - _displayedPlayerHp;
			int dEnemy = enemyHp - _displayedEnemyHp;
			if (dPlayer < 0)
			{
				PlayDamage(true, oldPct, playerPct, shareDelta);
			}
			else if (dPlayer > 0)
			{
				PlayHeal(true, oldPct, playerPct);
			}
			if (dEnemy < 0)
			{
				PlayDamage(false, oldPct, playerPct, shareDelta);
			}
			else if (dEnemy > 0)
			{
				PlayHeal(false, oldPct, playerPct);
			}
		}

		_displayedPlayerHp = playerHp;
		_displayedEnemyHp = enemyHp;
		UpdatePulseState(true, playerPct);
		UpdatePulseState(false, 1f - playerPct);
	}

	/// <summary>
	/// Travel edges pin the bar to its combat-page home (2026-10-03): world-locked with no
	/// tween, so the camera's travel carries it in from the top edge (Shop->Combat) and up
	/// out (Result->Shop) exactly like page content. Travel->None unpins; the normal
	/// placement writes resume seamlessly because anchoredPosition tracks the world writes.
	/// </summary>
	private void OnTravelEdge(PhaseTransitionDriver.TransitionTravel travel)
	{
		switch (travel)
		{
			// LandingPageY = the page the current travel lands on (selection leg1 lands one
			// page below combat - the bar shows its shop appearance there, plan 4.4).
			case PhaseTransitionDriver.TransitionTravel.ToSelection:
			case PhaseTransitionDriver.TransitionTravel.ToCombat:
			case PhaseTransitionDriver.TransitionTravel.ToShop:
				if (_pin == null) _pin = new HudWorldFlight(barRoot, canvas);
				_pin.Pin(PhaseFlightPlanner.HudHomeAtPage(barRoot.position, PhaseTransitionDriver.LandingPageY, CanvasPlaneY));
				break;
			default:
				if (_pin != null) _pin.Kill();
				break;
		}
	}

	/// <summary>
	/// The carrying canvas root's current world Y — the flight-home basis (HudHomeAtPage).
	/// NOT the camera rig: the canvas root lags the rig within the travel-start frame
	/// (VISUAL-FIX(2026-10-03) in CombatIconPresenter); the rig Y remains only as the
	/// no-canvas fallback.
	/// </summary>
	private float CanvasPlaneY => canvas != null ? canvas.transform.position.y : HudWorldFlight.RigY;

	private void LateUpdate()
	{
		if (_pin != null) _pin.Tick();
		if (!_wasInCombat)
		{
			return;
		}
		// Flash overlays are Filled mirrors of their segment.
		playerFlash.fillAmount = playerSeg.fillAmount;
		enemyFlash.fillAmount = enemySeg.fillAmount;
	}

	private void OnEnable()
	{
#if UNITY_EDITOR
		if (!Application.isPlaying)
		{
			SubscribeColorEvents();
		}
#endif
	}

	private void OnDisable()
	{
		CleanupVisuals();
#if UNITY_EDITOR
		UnsubscribeColorEvents();
#endif
	}

	private void OnDestroy()
	{
#if UNITY_EDITOR
		UnsubscribeColorEvents();
#endif
	}

#if UNITY_EDITOR
	private bool _colorEventsSubscribed;

	// Subscribed from OnEnable and OnValidate so edit-mode live updates do not
	// depend on lifecycle timing (scene load, recompile, re-enter edit mode).
	private void SubscribeColorEvents()
	{
		if (_colorEventsSubscribed)
		{
			return;
		}
		_colorEventsSubscribed = true;
		ColorSO.Changed += OnEditorColorChanged;
		GameColorPalette.Changed += OnEditorColorChanged;
	}

	private void UnsubscribeColorEvents()
	{
		if (!_colorEventsSubscribed)
		{
			return;
		}
		_colorEventsSubscribed = false;
		ColorSO.Changed -= OnEditorColorChanged;
		GameColorPalette.Changed -= OnEditorColorChanged;
	}

	// A palette-side asset/field change re-applies the Edit Mode preview so HUD
	// colors live-update while tuning GameColorPalette (or a ColorSO asset).
	private void OnEditorColorChanged(ColorSO changed)
	{
		UnityEditor.EditorApplication.delayCall += ApplyEditModePreview;
	}

	private void OnEditorColorChanged()
	{
		UnityEditor.EditorApplication.delayCall += ApplyEditModePreview;
	}
#endif

	// Silent sync to the current displayed values on combat entry: no tweens, no
	// effects, so the first frame never plays a phantom damage/heal from defaults.
	private void EnterCombat()
	{
		CleanupVisuals();
		barRoot.gameObject.SetActive(true);
		_displayedPlayerHp = CombatInfoDisplayer.me != null ? CombatInfoDisplayer.me.GetDisplayedOwnerHp() : 0;
		_displayedEnemyHp = CombatInfoDisplayer.me != null ? CombatInfoDisplayer.me.GetDisplayedEnemyHp() : 0;
		int total = _displayedPlayerHp + _displayedEnemyHp;
		float pct = total > 0 ? (float)_displayedPlayerHp / total : 0.5f;
		_targetPlayerPct = pct;
		playerSeg.fillAmount = pct;
		enemySeg.fillAmount = 1f - pct;
		playerFlash.fillAmount = pct;
		enemyFlash.fillAmount = 1f - pct;
		UpdatePulseState(true, pct);
		UpdatePulseState(false, 1f - pct);
	}

	private void ExitCombat()
	{
		CleanupVisuals();
		barRoot.gameObject.SetActive(false);
	}

	private void CleanupVisuals()
	{
		if (playerGhost == null)
		{
			return; // Awake disabled the component for missing references.
		}
		KillTween(ref _playerFillTween);
		KillTween(ref _enemyFillTween);
		KillPulse(true);
		KillPulse(false);
		_playerPulsing = false;
		_enemyPulsing = false;
		playerGhost.DOKill();
		playerGhost.rectTransform.DOKill();
		enemyGhost.DOKill();
		enemyGhost.rectTransform.DOKill();
		playerFlash.DOKill();
		enemyFlash.DOKill();
		barRoot.DOKill();
		barRoot.anchoredPosition = _barRootBasePos;
		SetAlpha(playerGhost, 0f);
		SetAlpha(enemyGhost, 0f);
		SetAlpha(playerFlash, 0f);
		SetAlpha(enemyFlash, 0f);
		_ghostEdgePlayer = null;
		_ghostEdgeEnemy = null;
	}

	private void UpdateFills(float playerPct)
	{
		if (Mathf.Approximately(playerPct, _targetPlayerPct))
		{
			return;
		}
		_targetPlayerPct = playerPct;
		// Restart-safe: hits can land mid-transition.
		KillTween(ref _playerFillTween);
		KillTween(ref _enemyFillTween);
		// OutBack settle: fills spring slightly past the target then land. Image.fillAmount
		// clamps at 0/1, so hits landing at empty/full simply lose the bounce.
		_playerFillTween = ApplySpeed(playerSeg.DOFillAmount(playerPct, shareTweenDuration).SetEase(Ease.OutBack, fillSettleOvershoot));
		_enemyFillTween = ApplySpeed(enemySeg.DOFillAmount(1f - playerPct, shareTweenDuration).SetEase(Ease.OutBack, fillSettleOvershoot));
	}

	private void PlayDamage(bool playerSide, float oldPct, float newPct, float shareDelta)
	{
		Image ghost = playerSide ? playerGhost : enemyGhost;
		RectTransform ghostRt = ghost.rectTransform;

		// ghostEdge accumulation: keep the farthest old boundary while a trail is active.
		float edge = oldPct;
		float? stored = playerSide ? _ghostEdgePlayer : _ghostEdgeEnemy;
		if (stored.HasValue)
		{
			edge = playerSide ? Mathf.Max(stored.Value, oldPct) : Mathf.Min(stored.Value, oldPct);
		}
		if (playerSide)
		{
			_ghostEdgePlayer = edge;
		}
		else
		{
			_ghostEdgeEnemy = edge;
		}

		float bottom = playerSide ? newPct : edge;
		float top = playerSide ? edge : newPct;
		PositionGhost(ghost, bottom, top, playerSide ? 0f : 1f);

		// A new hit kills the side's running ghost tweens and restarts hold + collapse.
		ghost.DOKill();
		ghostRt.DOKill();
		ApplySpeed(ghostRt.DOScaleY(0f, ghostCollapseDuration).SetEase(Ease.InQuad).SetDelay(ghostHoldDelay))
			.OnComplete(() => ClearGhostEdge(playerSide));
		ApplySpeed(ghost.DOFade(0f, ghostCollapseDuration).SetEase(Ease.InQuad).SetDelay(ghostHoldDelay));

		FlashSide(playerSide);
		ShakeBar(shareDelta);
	}

	private void PlayHeal(bool playerSide, float oldPct, float newPct)
	{
		Image ghost = playerSide ? playerGhost : enemyGhost;
		// The demo cancels the side's running animation on heal.
		ghost.DOKill();
		ghost.rectTransform.DOKill();
		ClearGhostEdge(playerSide);

		float bottom = Mathf.Min(oldPct, newPct);
		float top = Mathf.Max(oldPct, newPct);
		PositionGhost(ghost, bottom, top, 0.5f);
		SetAlpha(ghost, healFlashAlpha);
		ApplySpeed(ghost.DOFade(0f, healFlashDuration).SetEase(Ease.OutQuad));
	}

	// VISUAL-FIX(2026-09-10): HP compare bar did not adapt to window resolution/aspect
	//   Cause:    HPBarRoot was a fixed 2000x2000 px rect (ConstantPixelSize canvas)
	//             rotated 90 deg to fake the vertical split; a rotated rect stops
	//             tracking the screen, so any window other than ~1920x1080 left gaps
	//             or overflow.
	//   Affects:  HPBarRoot scene geometry (now full-screen stretch anchors, rotation
	//             removed), segment/flash Images (fillMethod Horizontal -> Vertical;
	//             player fillOrigin Bottom, enemy Top), and this presenter's ghost
	//             band axis.
	//   Regress:  Combat at 20/20 HP: the bar splits the FULL screen at the vertical
	//             midline (enemy top, player bottom); damage pulls the boundary;
	//             drag-resize the Game window mid-combat: bar stays edge-to-edge and
	//             ghost/flash bands keep spanning their share range.
	private void PositionGhost(Image ghost, float bottomPct, float topPct, float pivotY)
	{
		RectTransform rt = ghost.rectTransform;
		rt.anchorMin = new Vector2(0f, bottomPct);
		rt.anchorMax = new Vector2(1f, topPct);
		rt.offsetMin = Vector2.zero;
		rt.offsetMax = Vector2.zero;
		rt.pivot = new Vector2(0.5f, pivotY);
		rt.localScale = Vector3.one;
		SetAlpha(ghost, ghostBaseAlpha);
	}

	private void FlashSide(bool playerSide)
	{
		Image flash = playerSide ? playerFlash : enemyFlash;
		flash.DOKill();
		SetAlpha(flash, 0f);
		Sequence seq = DOTween.Sequence();
		seq.Append(flash.DOFade(flashPeakAlpha, flashInDuration));
		seq.Append(flash.DOFade(0f, flashOutDuration));
		ApplySpeed(seq);
	}

	// Shake strength uses the demo formula in screen pixels, converted to anchored
	// units via the canvas scale factor. Pure horizontal, no directional randomness.
	private void ShakeBar(float shareDelta)
	{
		float scaleFactor = canvas != null ? canvas.scaleFactor : 1f;
		if (scaleFactor <= 0.0001f)
		{
			scaleFactor = 1f;
		}
		float barWidthPx = barRoot.rect.width * scaleFactor;
		float strengthPx = Mathf.Clamp(shareDelta * barWidthPx * shakeAmplitudeFactor, shakeMinPx, shakeMaxPx);
		float strength = strengthPx / scaleFactor;
		barRoot.DOKill();
		barRoot.anchoredPosition = _barRootBasePos;
		ApplySpeed(barRoot.DOShakePosition(shakeDuration, new Vector3(strength, 0f, 0f), shakeVibrato, 0f, false, true));
	}

	private void UpdatePulseState(bool playerSide, float share)
	{
		bool shouldPulse = share > 0f && share < lowHpThreshold;
		bool pulsing = playerSide ? _playerPulsing : _enemyPulsing;
		if (shouldPulse == pulsing)
		{
			return;
		}
		if (shouldPulse)
		{
			Image seg = playerSide ? playerSeg : enemySeg;
			Tween tween = ApplySpeed(seg.DOFade(pulseTargetAlpha, pulseHalfDuration).SetLoops(-1, LoopType.Yoyo));
			if (playerSide)
			{
				_playerPulseTween = tween;
			}
			else
			{
				_enemyPulseTween = tween;
			}
		}
		else
		{
			KillPulse(playerSide);
		}
		if (playerSide)
		{
			_playerPulsing = shouldPulse;
		}
		else
		{
			_enemyPulsing = shouldPulse;
		}
	}

	private void KillPulse(bool playerSide)
	{
		if (playerSide)
		{
			KillTween(ref _playerPulseTween);
		}
		else
		{
			KillTween(ref _enemyPulseTween);
		}
		Image seg = playerSide ? playerSeg : enemySeg;
		SetAlpha(seg, 1f);
	}

	private void ClearGhostEdge(bool playerSide)
	{
		if (playerSide)
		{
			_ghostEdgePlayer = null;
		}
		else
		{
			_ghostEdgeEnemy = null;
		}
	}

	private static void KillTween(ref Tween tween)
	{
		if (tween != null && tween.IsActive())
		{
			tween.Kill();
		}
		tween = null;
	}

	private static void SetAlpha(Image image, float alpha)
	{
		Color color = image.color;
		color.a = alpha;
		image.color = color;
	}

	// Filled Images silently ignore fillAmount when sprite is null (see VISUAL-FIX
	// above); guarantee one. The scene wires Assets/Sprites/WhiteSquare.png — this is
	// only a fallback so a missing reference can never silently break the bar again.
	private static Sprite _fallbackWhiteSprite;

	private void EnsureFilledSprites()
	{
		if (playerSeg.sprite != null && enemySeg.sprite != null
			&& playerFlash.sprite != null && enemyFlash.sprite != null)
		{
			return;
		}
		if (_fallbackWhiteSprite == null)
		{
			var tex = new Texture2D(4, 4, TextureFormat.RGBA32, false);
			var pixels = new Color[16];
			for (int i = 0; i < pixels.Length; i++)
			{
				pixels[i] = Color.white;
			}
			tex.SetPixels(pixels);
			tex.Apply();
			_fallbackWhiteSprite = Sprite.Create(tex, new Rect(0f, 0f, 4f, 4f), new Vector2(0.5f, 0.5f), 100f);
		}
		if (playerSeg.sprite == null)
		{
			playerSeg.sprite = _fallbackWhiteSprite;
		}
		if (enemySeg.sprite == null)
		{
			enemySeg.sprite = _fallbackWhiteSprite;
		}
		if (playerFlash.sprite == null)
		{
			playerFlash.sprite = _fallbackWhiteSprite;
		}
		if (enemyFlash.sprite == null)
		{
			enemyFlash.sprite = _fallbackWhiteSprite;
		}
		Debug.LogWarning("[CombatHPBarPresenter] A Filled image had no sprite; assigned a generated white sprite (fillAmount is ignored without one). Wire Assets/Sprites/WhiteSquare.png in the scene.");
	}

	// One stretched shadow behind the whole bar silhouette (per-segment Shadow
	// components were rejected: seam lines + fragmented moving shadows during
	// ghost/flash animations). The presenter fields are the single tuning entry
	// point for offset/padding/color; the scene Image only owns the sprite.
	// Fallback is Awake-time only and does not heal mid-session deletion.
	private void EnsureBarShadow()
	{
		if (barShadow == null)
		{
			var go = new GameObject("BarShadow", typeof(RectTransform), typeof(Image));
			go.transform.SetParent(barRoot, false);
			barShadow = go.GetComponent<Image>();
			barShadow.type = Image.Type.Simple;
			barShadow.raycastTarget = false;
			barShadow.sprite = playerSeg.sprite; // guaranteed non-null by EnsureFilledSprites()
			Debug.LogWarning("[CombatHPBarPresenter] barShadow not wired; created a fallback BarShadow child. Author one under HPBarRoot in the scene.");
		}
		NormalizeBarShadow();
	}

	// Applies shadowOffset/shadowPadding/shadowColor to the wired shadow Image.
	// Separate from EnsureBarShadow so OnValidate can retune without creating
	// the fallback GameObject (object creation from OnValidate is unsafe).
	private void NormalizeBarShadow()
	{
		RectTransform rt = barShadow.rectTransform;
		rt.anchorMin = Vector2.zero;
		rt.anchorMax = Vector2.one;
		rt.offsetMin = new Vector2(shadowOffset.x - shadowPadding, shadowOffset.y - shadowPadding);
		rt.offsetMax = new Vector2(shadowOffset.x + shadowPadding, shadowOffset.y + shadowPadding);
		barShadow.color = GameColorPalette.HpBarShadowColor;
		rt.SetSiblingIndex(0);
	}

	// timeScale (not ScaleDuration) so SetDelay-based holds scale with the global
	// combat animation speed together with the durations.
	private static T ApplySpeed<T>(T tween) where T : Tween
	{
		tween.timeScale = CombatAnimationSpeed.SpeedScale;
		return tween;
	}
}
