using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

/// <summary>
/// Runtime-built pause overlay. It follows the Result/Username canvas pattern so it can
/// sit above every gameplay layer without depending on a prefab or a specific scene.
/// Gameplay gates live in GamePause; this class only owns presentation and the Escape flow.
/// </summary>
public partial class PauseMenu : MonoBehaviour
{
	public const int CanvasSortingOrder = 1000;
	private const float PanelWidth = 520f;
	private const float PanelHeight = 500f;
	private const float ConfirmWidth = 500f;
	private const float ConfirmHeight = 300f;
	private const float AbandonConfirmHeight = 220f;
	private const float ContentInset = 44f;
	private const float VolumeSliderWidth = 292f;
	private const float VolumeMuteGap = 16f;
	private const float VolumeMuteButtonWidth = 124f;
	private const float SpeedRowTop = 154f;
	private const float SpeedRowHeight = 50f;
	private const float SpeedPillGap = 12f;
	private const float SliderTrackThickness = 12f;
	private const float SliderHandleDiameter = 24f;
	private const float DimOverscan = 200f;

	private static readonly string[] SpeedLabels = { "0.5×", "1×", "1.5×", "2×" };

	private static PauseMenu _instance;
	private static TMP_FontAsset _regularFont;
	private static TMP_FontAsset _boldFont;

	/// <summary>Test seam that intercepts the platform quit call after the one-shot guard fires.</summary>
	public static Action QuitHandlerOverrideForTests;
	public static event Action QuitRequested;

	private GameObject _overlay;
	private Canvas _canvas;
	private CanvasGroup _mainPanelGroup;
	private GameObject _confirmOverlay;
	private CompendiumPage _compendiumPage;
	private TextMeshProUGUI _speedValueText;
	private readonly List<ResultPillButton> _speedPills = new List<ResultPillButton>();
	private int? _speedPillVisualApplied;
	private Slider _volumeSlider;
	private TextMeshProUGUI _volumeValueText;
	private ResultPillButton _muteButton;
	private bool? _muteVisualApplied;
	private ResultPillButton _compendiumButton;
	private ResultPillButton _resumeButton;
	private ResultPillButton _abandonButton;
	private bool? _abandonDisabledApplied;
	private ResultPillButton _exitButton;
	private ResultPillButton _cancelExitButton;
	private ResultPillButton _confirmExitButton;
	private GameObject _abandonConfirmOverlay;
	private ResultPillButton _cancelAbandonButton;
	private ResultPillButton _confirmAbandonButton;
	private bool _exiting;
	private bool _skipNextShellSound;
	private bool _initialized;

	public static PauseMenu Instance => _instance;
	public bool IsExitConfirmationOpen => _confirmOverlay != null && _confirmOverlay.activeSelf;
	public bool IsExitRequested => _exiting;
	public bool IsAbandonConfirmationOpen => _abandonConfirmOverlay != null && _abandonConfirmOverlay.activeSelf;
	public IReadOnlyList<ResultPillButton> AnimationSpeedPills => _speedPills;
	public TextMeshProUGUI AnimationSpeedValueText => _speedValueText;
	public Slider VolumeSlider => _volumeSlider;
	public TextMeshProUGUI VolumeValueText => _volumeValueText;
	public ResultPillButton MuteButton => _muteButton;
	public ResultPillButton CompendiumButton => _compendiumButton;
	public ResultPillButton ResumeButton => _resumeButton;
	public ResultPillButton AbandonButton => _abandonButton;
	public ResultPillButton ExitButton => _exitButton;
	public ResultPillButton CancelExitButton => _cancelExitButton;
	public ResultPillButton ConfirmExitButton => _confirmExitButton;
	public GameObject AbandonConfirmOverlay => _abandonConfirmOverlay;
	public ResultPillButton CancelAbandonButton => _cancelAbandonButton;
	public ResultPillButton ConfirmAbandonButton => _confirmAbandonButton;
	public RectTransform OverlayRect => _overlay != null ? (RectTransform)_overlay.transform : null;
	public GameObject ConfirmOverlay => _confirmOverlay;
	public CompendiumPage CompendiumPage => _compendiumPage;
	public bool IsCompendiumOpen => _compendiumPage != null && _compendiumPage.IsOpen;

	[RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
	private static void ResetStaticsOnRuntimeLoad()
	{
		_instance = null;
		_regularFont = null;
		_boldFont = null;
		QuitHandlerOverrideForTests = null;
		QuitRequested = null;
	}

	/// <summary>Creates the single runtime menu if no scene or code has created it yet.</summary>
	public static PauseMenu EnsureCreated()
	{
		if (_instance != null) return _instance;
		PauseMenu existing = FindAnyObjectByType<PauseMenu>(FindObjectsInactive.Include);
		if (existing != null)
		{
			_instance = existing;
			return _instance;
		}

		var root = new GameObject("PauseMenu", typeof(RectTransform));
		PauseMenu menu = root.AddComponent<PauseMenu>();
		// Awake is not guaranteed to run for AddComponent in edit mode tests.
		menu.Initialize();
		return menu;
	}

	private void Awake()
	{
		Initialize();
	}

	private void Initialize()
	{
		if (_initialized) return;
		if (_instance != null && _instance != this)
		{
			Destroy(gameObject);
			return;
		}
		_instance = this;
		_regularFont = LoadFont("Regular");
		_boldFont = LoadFont("Bold");
		EnsureCanvas();
		BuildUi();
		GamePause.PauseChanged += HandlePauseChanged;
		GamePause.AnimationSpeedIndexChanged += HandleAnimationSpeedIndexChanged;
		Sfx.MasterVolumeStepChanged += HandleMasterVolumeStepChanged;
		Sfx.MutedChanged += HandleMutedChanged;
		SyncSpeedControls();
		SyncVolumeControls();
		ApplyPauseState(GamePause.IsOpen);
		_initialized = true;
	}

	private void OnDestroy()
	{
		ReleaseSubscriptions();
	}

	/// <summary>
	/// Release seam shared with OnDestroy. EditMode DestroyImmediate never reaches
	/// OnDestroy for a plain MonoBehaviour, so test fixtures must call this before
	/// destroying the menu; otherwise dead handlers stay on GamePause/Sfx and the next
	/// SetMuted/SetMasterVolumeStep raises into already-destroyed UI. Idempotent by
	/// design: an absent subscription makes -= a no-op and re-clearing the singleton is
	/// harmless, so a double call (fixture release, then OnDestroy) stays safe.
	/// </summary>
	public void ReleaseSubscriptions()
	{
		GamePause.PauseChanged -= HandlePauseChanged;
		GamePause.AnimationSpeedIndexChanged -= HandleAnimationSpeedIndexChanged;
		Sfx.MasterVolumeStepChanged -= HandleMasterVolumeStepChanged;
		Sfx.MutedChanged -= HandleMutedChanged;
		if (_compendiumPage != null)
		{
			_compendiumPage.DisposeRuntime();
			_compendiumPage = null;
		}
		if (_instance == this) _instance = null;
	}

	private void Update()
	{
		if (_exiting) return;
		if (_canvas != null && _canvas.worldCamera == null)
		{
			Camera mainCamera = Camera.main;
			if (mainCamera != null) _canvas.worldCamera = mainCamera;
		}
		// Availability tracks the live phase state every frame: the menu can sit open across a
		// natural run finish (pause stops combat progression, but the settle visit can still
		// arm), and the plan requires the button to follow CanAbandon, not a stale snapshot.
		SyncAbandonAvailability();
		if (!Input.GetKeyDown(KeyCode.Escape)) return;
		HandleBack();
	}

	/// <summary>Escape/back semantics: open, cancel confirmation, then resume.</summary>
	public void HandleBack()
	{
		if (_exiting) return;
		if (IsCompendiumOpen)
		{
			if (_compendiumPage.HandleBack()) return;
			CloseCompendium();
			return;
		}
		if (IsAbandonConfirmationOpen)
		{
			CancelAbandonConfirmation();
			return;
		}
		if (!GamePause.IsOpen)
		{
			Open();
			return;
		}
		if (IsExitConfirmationOpen) CancelExitConfirmation();
		else Resume();
	}

	public void Open()
	{
		if (_exiting) return;
		GamePause.Open();
	}

	public void Resume()
	{
		if (_exiting || IsExitConfirmationOpen || IsAbandonConfirmationOpen || IsCompendiumOpen) return;
		GamePause.Close();
	}

	/// <summary>Mute toggle keeps the volume level; unmuting auditions the restored level with UI11.</summary>
	public void ToggleMute()
	{
		bool mute = !Sfx.Muted;
		Sfx.SetMuted(mute);
		if (!mute) Sfx.Play(SfxCue.UI11);
	}

	public void OpenExitConfirmation()
	{
		if (_exiting || !GamePause.IsOpen || IsExitConfirmationOpen || IsAbandonConfirmationOpen || IsCompendiumOpen) return;
		_confirmOverlay.SetActive(true);
		_mainPanelGroup.alpha = 0.28f;
		_mainPanelGroup.interactable = false;
		_mainPanelGroup.blocksRaycasts = false;
		ClearUiSelection();
		Sfx.Play(SfxCue.MOpen, 1f, 0.88f);
	}

	public void CancelExitConfirmation()
	{
		if (_exiting || !IsExitConfirmationOpen) return;
		_confirmOverlay.SetActive(false);
		RestoreMainPanel();
		ClearUiSelection();
		Sfx.Play(SfxCue.MClose, 1f, 0.88f);
	}

	public void OpenAbandonConfirmation()
	{
		if (_exiting || !GamePause.IsOpen || IsAbandonConfirmationOpen || IsExitConfirmationOpen || IsCompendiumOpen) return;
		if (!RunAbandonFlow.CanAbandon) return;
		_confirmOverlay.SetActive(false);
		_abandonConfirmOverlay.SetActive(true);
		_mainPanelGroup.alpha = 0.28f;
		_mainPanelGroup.interactable = false;
		_mainPanelGroup.blocksRaycasts = false;
		ClearUiSelection();
		Sfx.Play(SfxCue.MOpen, 1f, 0.78f);
	}

	public void CancelAbandonConfirmation()
	{
		if (_exiting || !IsAbandonConfirmationOpen) return;
		_abandonConfirmOverlay.SetActive(false);
		RestoreMainPanel();
		ClearUiSelection();
		Sfx.Play(SfxCue.MClose, 1f, 0.78f);
	}

	public void ConfirmAbandon()
	{
		if (_exiting || !GamePause.IsOpen || !IsAbandonConfirmationOpen) return;
		if (!RunAbandonFlow.ConfirmFromUi())
		{
			// Race lost (the natural finish settled while the dialog was open): fall back to
			// the plain pause menu; the button re-syncs to the now-invalid state next frame.
			CancelAbandonConfirmation();
			return;
		}
		// The dispatch landed on the settlement visit synchronously - close the pause layer
		// on top of it. ApplyPauseState(false) also folds both confirmation sub-layers.
		// PA-09 is the terminal consequence and takes over the shell sound (v6 manifest §7).
		_skipNextShellSound = true;
		Sfx.Play(SfxCue.PA09);
		GamePause.Close();
	}

	/// <summary>放弃本局 follows RunAbandonFlow.CanAbandon live (plan §entry); the disabled
	/// state keeps the row as a layout anchor instead of hiding it. Only a real state change
	/// reaches the pill, because re-sending the enabled state resets its hover feedback.</summary>
	private void SyncAbandonAvailability()
	{
		if (_abandonButton == null) return;
		// VISUAL-FIX(2026-12-20): pause-menu 放弃本局 showed no hover lighten or lift
		//   Cause:    Update() re-sent SetDisabled(false) every frame; ResultPillButton's
		//             enabled branch ran SetPressed(false), resetting the face colour and
		//             killing the lift tween that HandleHover(true) started
		//   Affects:  PauseMenu's 放弃本局 pill whenever availability is polled per frame
		//   Regress:  pause during a live run, hover 放弃本局: face lightens and rises to the
		//             hover pose, drops back on exit; a completed run still disables the pill
		bool disabled = !RunAbandonFlow.CanAbandon;
		if (_abandonDisabledApplied == disabled) return;
		_abandonDisabledApplied = disabled;
		_abandonButton.SetDisabled(disabled);
	}

	public void ConfirmExit()
	{
		if (_exiting || !GamePause.IsOpen || !IsExitConfirmationOpen) return;
		_exiting = true;
		// The exit cue must be started before teardown; it is short by design so it can
		// finish while the app is already closing (v6 manifest §7).
		Sfx.Play(SfxCue.PA06);
		// Ride SetDisabled for the unified dim + soft-label disabled look; raw interactable
		// flips bypassed the shared disabled visuals (RC-20270102-disabled-button-soft-label).
		if (_confirmExitButton != null) _confirmExitButton.SetDisabled(true);
		if (_cancelExitButton != null) _cancelExitButton.SetDisabled(true);
		QuitRequested?.Invoke();
		if (QuitHandlerOverrideForTests != null)
		{
			QuitHandlerOverrideForTests();
			return;
		}
		Application.Quit();
#if UNITY_EDITOR
		if (Application.isPlaying) UnityEditor.EditorApplication.isPlaying = false;
#endif
	}

	private void HandlePauseChanged(bool isOpen)
	{
		ApplyPauseState(isOpen);
	}

	private void HandleAnimationSpeedIndexChanged(int index)
	{
		// GamePause only raises this on a real detent change, so mid-drag travel stays silent.
		Sfx.Play(SfxCue.UI11);
		SyncSpeedControls();
	}

	private void HandleMasterVolumeStepChanged(int step)
	{
		// Audition tick fires after _masterVolume was applied, so the player hears the new level.
		if (!Sfx.Muted) Sfx.Play(SfxCue.UI11);
		SyncVolumeControls();
	}

	private void HandleMutedChanged(bool muted)
	{
		SyncVolumeControls();
	}

	private void ApplyPauseState(bool isOpen)
	{
		if (_overlay == null) return;
		if (_compendiumPage != null)
		{
			CloseCompendiumSelfPick();
			_compendiumPage.Close();
		}
		_confirmOverlay.SetActive(false);
		if (_abandonConfirmOverlay != null) _abandonConfirmOverlay.SetActive(false);
		RestoreMainPanel();
		if (isOpen)
		{
			SyncSpeedControls();
			SyncVolumeControls();
		}
		_overlay.SetActive(isOpen);
		// Shell sound rides the real layer transition only: Initialize's state sync (before
		// _initialized) stays silent, and terminal consequences (quit/abandon) consume the
		// suppression flag instead of stacking M-Close on their own cue (v6 manifest §7).
		if (_initialized && !_skipNextShellSound) Sfx.Play(isOpen ? SfxCue.MOpen : SfxCue.MClose);
		_skipNextShellSound = false;
		// A modal can leave an InputField or Button selected underneath the overlay.
		// Drop that selection so Submit/Enter cannot activate the covered uGUI control.
		ClearUiSelection();
	}

	private static void ClearUiSelection()
	{
		if (EventSystem.current != null) EventSystem.current.SetSelectedGameObject(null);
	}

	private void RestoreMainPanel()
	{
		if (_mainPanelGroup == null) return;
		_mainPanelGroup.gameObject.SetActive(true);
		_mainPanelGroup.alpha = 1f;
		_mainPanelGroup.interactable = true;
		_mainPanelGroup.blocksRaycasts = true;
	}

	public void OpenCompendium()
	{
		if (_exiting || !GamePause.IsOpen || IsExitConfirmationOpen || IsCompendiumOpen) return;
		DeckSO pool = ResolveCompendiumPool();
		if (!_compendiumPage.Open(pool)) return;
		_overlay.SetActive(false);
		ClearUiSelection();
		// CP-01 owns the page-turn beat; no M-Close on the pause layer underneath (v6 §8).
		Sfx.Play(SfxCue.CP01);
	}

	public void CloseCompendium()
	{
		if (!IsCompendiumOpen) return;
		if (CloseCompendiumSelfPick()) return;
		_compendiumPage.Close();
		_overlay.SetActive(true);
		RestoreMainPanel();
		ClearUiSelection();
		// CP-02 owns the return beat; the re-shown pause layer adds no M-Open (v6 §8).
		Sfx.Play(SfxCue.CP02);
	}

	private static DeckSO ResolveCompendiumPool()
	{
		ShopManager shop = ShopManager.me;
		if (shop == null) shop = FindAnyObjectByType<ShopManager>(FindObjectsInactive.Include);
		return shop != null ? shop.shopPoolRef : null;
	}

	private void SyncSpeedControls()
	{
		int index = Mathf.Clamp(GamePause.AnimationSpeedIndex, 0, SpeedLabels.Length - 1);
		if (_speedValueText != null) _speedValueText.text = SpeedLabels[index];
		// SetPressed snaps the face lift tween to rest, which would cancel an unselected pill's hover pose on redundant syncs.
		if (_speedPillVisualApplied == index) return;
		_speedPillVisualApplied = index;
		for (int i = 0; i < _speedPills.Count; i++)
		{
			_speedPills[i].SetPressed(i == index);
		}
	}

	private void SyncVolumeControls()
	{
		int step = Sfx.MasterVolumeStep;
		if (_volumeSlider != null) _volumeSlider.SetValueWithoutNotify(step);
		if (_volumeValueText != null) _volumeValueText.text = Sfx.GetMasterVolumePercent() + "%";
		bool muted = Sfx.Muted;
		// Only push SetPressed on a real mute edge: SetPressed snaps the face lift tween to rest,
		// which would cancel an active hover pose during unrelated volume syncs.
		if (_muteButton != null && _muteVisualApplied != muted)
		{
			_muteVisualApplied = muted;
			_muteButton.label.text = muted ? "已静音" : "静音";
			_muteButton.SetPressed(muted);
		}
	}

	private void SelectSpeedIndex(int index)
	{
		GamePause.SetAnimationSpeedIndex(index);
		SyncSpeedControls();
	}

	private void OnVolumeSliderChanged(float value)
	{
		int step = Mathf.Clamp(Mathf.RoundToInt(value), Sfx.MasterVolumeMinStep, Sfx.MasterVolumeMaxStep);
		// Dragging volume above zero while muted is an explicit request to hear again.
		if (Sfx.Muted && step > Sfx.MasterVolumeMinStep) Sfx.SetMuted(false);
		Sfx.SetMasterVolumeStep(step);
		SyncVolumeControls();
	}

	private void EnsureCanvas()
	{
		// VISUAL-FIX(2027-01-02): pause menu sat outside the VhsFullscreen pass because its root canvas was Overlay
		//   Cause:    URP VhsFullscreen is injected at AfterRenderingPostProcessing (600) and writes the intermediate
		//             camera color; ScreenSpaceOverlay UI is composited directly to backBufferColor after FinalBlit, so the
		//             fullscreen pass never covered the dim, main panel, exit confirmation or abandon confirmation.
		//   Affects:  PauseMenu root canvas (Dim, MainPanel, ConfirmOverlay, AbandonConfirmOverlay) — now ScreenSpaceCamera
		//             bound to Camera.main at planeDistance 100, drawn into the camera color so VHS covers the pause menu.
		//   Regress:  With VHS enabled, open pause (Escape): dim/panels show scanlines, chromatic split and grain that animate
		//             while paused; resume/exit/abandon confirm/compendium/volume/speed still respond; closing pause restores input.
		_canvas = GetComponent<Canvas>();
		if (_canvas == null) _canvas = gameObject.AddComponent<Canvas>();
		_canvas.renderMode = RenderMode.ScreenSpaceCamera;
		_canvas.worldCamera = Camera.main;
		_canvas.planeDistance = 100f;
		_canvas.sortingOrder = CanvasSortingOrder;

		CanvasScaler scaler = GetComponent<CanvasScaler>();
		if (scaler == null) scaler = gameObject.AddComponent<CanvasScaler>();
		scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
		scaler.referenceResolution = new Vector2(1080f, 1920f);
		scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
		scaler.matchWidthOrHeight = 0f;

		if (GetComponent<GraphicRaycaster>() == null) gameObject.AddComponent<GraphicRaycaster>();
		if (EventSystem.current == null && FindAnyObjectByType<EventSystem>() == null)
		{
			var eventSystem = new GameObject("PauseEventSystem", typeof(EventSystem), typeof(StandaloneInputModule));
			eventSystem.transform.SetParent(transform, false);
		}
	}

	private void BuildUi()
	{
		_overlay = MakeRect("Overlay", transform).gameObject;
		RectTransform overlayRect = (RectTransform)_overlay.transform;
		FillParent(overlayRect);
		var dim = CreateImage("Dim", overlayRect, GameColorPalette.SettleDimColor, true);
		RectTransform dimRect = (RectTransform)dim.transform;
		FillParent(dimRect);
		// VISUAL-FIX(2026-12-27): pause dim guarded past screen edges against transient canvas/screen size lag
		//   Cause:    A pure FillParent dim matches the canvas rect 1:1, so a 1-frame CanvasScaler resize lag can expose a screen border
		//   Affects:  PauseMenu Dim (ConfirmDim / AbandonDim sit above the already-overscanned main Dim and need no change)
		//   Regress:  Open pause, then drag-resize the Game View window / change resolution; no un-dimmed game pixels appear at screen edges
		dimRect.offsetMin = new Vector2(-DimOverscan, -DimOverscan);
		dimRect.offsetMax = new Vector2(DimOverscan, DimOverscan);

		RectTransform mainPanel = CreateCenteredRect("MainPanel", overlayRect, PanelWidth, PanelHeight);
		_mainPanelGroup = mainPanel.gameObject.AddComponent<CanvasGroup>();
		AddPanelSurface(mainPanel);

		CreateTopText(mainPanel, "Title", "暂停", 36f, FontStyles.Bold,
			GameColorPalette.ButtonFaceColor, TextAlignmentOptions.Center, 16f, 40f, ContentInset, ContentInset, 8f);

		_compendiumButton = CreatePill(mainPanel, "图鉴", ContentInset, 66f, 432f, 48f, 24f, FontStyles.Bold, OpenCompendium);

		CreateTopText(mainPanel, "SpeedLabel", "动画速度", 20f, FontStyles.Bold,
			GameColorPalette.ButtonFaceColor, TextAlignmentOptions.Left, 124f, 24f, ContentInset, ContentInset);
		_speedValueText = CreateTopText(mainPanel, "SpeedValue", SpeedLabels[GamePause.AnimationSpeedIndex], 20f,
			FontStyles.Bold, GameColorPalette.ButtonFaceColor, TextAlignmentOptions.Right, 124f, 24f,
			ContentInset, ContentInset);

		// VISUAL-FIX(2026-12-26): pause speed slider looked like an oval bead on a spear shaft; replaced with 4 gold-selected pills and round volume knob
		//   Cause:    RoundedCorner border is 25 ref units at pixelsPerUnitMultiplier=1 (64px at 256ppu, reference 100): on the 24x32 handle its
		//             corners squeezed into 12x16 ellipses, and on 12-high track/fill bars horizontal border stayed 25 while vertical squeezed
		//             to 6 (4.2:1 spear caps, leftover fill tip visible on the left). Slider.UpdateVisuals forces handle anchorMin/Max.y to 0..1
		//             every refresh, so setting handle Y anchors once cannot make it square. Speed detents are discrete and never needed a slider.
		//   Affects:  PauseMenu.BuildUi (speed pills via CreatePill/ResultPillButton) and CreateSlider (VolumeSlider)
		//   Regress:  Open pause (Escape): 4 pills 0.5x/1x/1.5x/2x sit between SpeedLabel and VolumeLabel with native corner radius (no mult change);
		//             selected pill shows StartCardColor face + StartCardTextColor label, never disabled, same size/lift as unselected rest pose.
		//             VolumeSlider knob is a true 24x24 circle inside Track at every value, Track/Fill caps are r=6 semicircles, 0% fill has no tip.
		float speedPillWidth = (PanelWidth - ContentInset * 2f - SpeedPillGap * (SpeedLabels.Length - 1)) / SpeedLabels.Length;
		for (int i = 0; i < SpeedLabels.Length; i++)
		{
			int index = i;
			float left = ContentInset + index * (speedPillWidth + SpeedPillGap);
			ResultPillButton pill = CreatePill(mainPanel, SpeedLabels[i], left, SpeedRowTop,
				speedPillWidth, SpeedRowHeight, 22f, FontStyles.Normal, () => SelectSpeedIndex(index));
			_speedPills.Add(pill);
		}

		CreateTopText(mainPanel, "VolumeLabel", "音量", 20f, FontStyles.Bold,
			GameColorPalette.ButtonFaceColor, TextAlignmentOptions.Left, 218f, 24f, ContentInset, ContentInset);
		_volumeValueText = CreateTopText(mainPanel, "VolumeValue", Sfx.GetMasterVolumePercent() + "%", 20f,
			FontStyles.Bold, GameColorPalette.ButtonFaceColor, TextAlignmentOptions.Right, 218f, 24f,
			ContentInset, ContentInset);

		_volumeSlider = CreateSlider(mainPanel, "VolumeSlider", ContentInset, 246f, VolumeSliderWidth, 40f,
			Sfx.MasterVolumeMinStep, Sfx.MasterVolumeMaxStep, Sfx.MasterVolumeStep, OnVolumeSliderChanged);
		_muteButton = CreatePill(mainPanel, "静音", ContentInset + VolumeSliderWidth + VolumeMuteGap, 246f,
			VolumeMuteButtonWidth, 40f, 20f, FontStyles.Bold, ToggleMute);
		_muteButton.label.characterSpacing = 2f;
		SyncVolumeControls();

		_resumeButton = CreatePill(mainPanel, "返回", ContentInset, 296f, 432f, 54f, 26f, FontStyles.Bold, Resume);

		RectTransform divider = MakeRect("Divider", mainPanel);
		SetTopBand(divider, 360f, 2f, 74f, 74f);
		var dividerImage = divider.gameObject.AddComponent<Image>();
		Color dividerColor = GameColorPalette.CardTextSoftColor;
		dividerColor.a = 0.35f;
		dividerImage.color = dividerColor;
		dividerImage.raycastTarget = false;

		_abandonButton = CreatePill(mainPanel, "放弃本局", ContentInset, 372f, 432f, 50f, 22f, FontStyles.Normal, OpenAbandonConfirmation);
		SyncAbandonAvailability();
		_exitButton = CreatePill(mainPanel, "退出游戏", ContentInset, 432f, 432f, 50f, 22f, FontStyles.Normal, OpenExitConfirmation);

		BuildConfirmation(overlayRect);
		BuildAbandonConfirmation(overlayRect);
		_compendiumPage = CompendiumPage.Create(ResolveCompendiumPool(), CloseCompendium);
		_overlay.SetActive(false);
	}

	private void BuildConfirmation(RectTransform overlayRect)
	{
		_confirmOverlay = MakeRect("ExitConfirmation", overlayRect).gameObject;
		RectTransform confirmRoot = (RectTransform)_confirmOverlay.transform;
		FillParent(confirmRoot);
		var confirmDim = CreateImage("ConfirmDim", confirmRoot, GameColorPalette.SettleDimColor, true);
		FillParent((RectTransform)confirmDim.transform);

		RectTransform confirmPanel = CreateCenteredRect("ConfirmPanel", confirmRoot, ConfirmWidth, ConfirmHeight);
		AddPanelSurface(confirmPanel);
		CreateTopText(confirmPanel, "ConfirmTitle", "退出游戏", 30f, FontStyles.Bold,
			GameColorPalette.ButtonFaceColor, TextAlignmentOptions.Center, 26f, 46f, 36f, 36f, 2f);
		CreateTopText(confirmPanel, "ConfirmMessage", "确定现在退出游戏吗?", 22f, FontStyles.Normal,
			GameColorPalette.ButtonFaceColor, TextAlignmentOptions.Center, 86f, 42f, 36f, 36f);
		_cancelExitButton = CreatePill(confirmPanel, "取消", 40f, 198f, 200f, 62f, 23f, FontStyles.Normal, CancelExitConfirmation);
		_confirmExitButton = CreatePill(confirmPanel, "退出游戏", 260f, 198f, 200f, 62f, 23f, FontStyles.Normal, ConfirmExit);
		_confirmOverlay.SetActive(false);
	}

	// (plans/plan-abandon-run-2026-12-18.md §entry) Second sub-layer in the style of the exit
	// confirmation; the two are mutually exclusive (each open guard blocks the other). The
	// message band is taller than the exit one because the ruling copy states the whole
	// accounting (completed battles settle, no game-count progression).
	private void BuildAbandonConfirmation(RectTransform overlayRect)
	{
		_abandonConfirmOverlay = MakeRect("AbandonConfirmation", overlayRect).gameObject;
		RectTransform confirmRoot = (RectTransform)_abandonConfirmOverlay.transform;
		FillParent(confirmRoot);
		var confirmDim = CreateImage("AbandonDim", confirmRoot, GameColorPalette.SettleDimColor, true);
		FillParent((RectTransform)confirmDim.transform);

		RectTransform confirmPanel = CreateCenteredRect("AbandonPanel", confirmRoot, ConfirmWidth, AbandonConfirmHeight);
		AddPanelSurface(confirmPanel);
		CreateTopText(confirmPanel, "AbandonTitle", "放弃本局?", 30f, FontStyles.Bold,
			GameColorPalette.ButtonFaceColor, TextAlignmentOptions.Center, 26f, 46f, 36f, 36f, 2f);
		_cancelAbandonButton = CreatePill(confirmPanel, "取消", 40f, 128f, 200f, 62f, 23f, FontStyles.Normal, CancelAbandonConfirmation);
		_confirmAbandonButton = CreatePill(confirmPanel, "放弃本局", 260f, 128f, 200f, 62f, 23f, FontStyles.Normal, ConfirmAbandon);
		_abandonConfirmOverlay.SetActive(false);
	}

	private void AddPanelSurface(RectTransform panel)
	{
		// 2027-01-02 iteration: the panel no longer carries its own hard Shadow child —
		// the opaque ResultPanelBg body already reads as a raised card on the full-screen
		// dim, and an opaque Navy shadow was invisible against the Navy panels anyway.
		// Pill buttons inside the panel keep their ButtonShadowColor (translucent
		// Midnight Alpha) shadows via ResultPillButton.
		RectTransform bodyRect = MakeRect("Body", panel);
		FillParent(bodyRect);
		var body = bodyRect.gameObject.AddComponent<Image>();
		body.color = GameColorPalette.ResultPanelBgColor;
		body.raycastTarget = true;
		StyleRounded(body);
	}

	private Slider CreateSlider(Transform parent, string name, float left, float top, float width, float height,
		float minValue, float maxValue, float initialValue, UnityEngine.Events.UnityAction<float> onChanged)
	{
		RectTransform root = MakeRect(name, parent);
		PlaceTopLeft(root, left, top, width, height);
		var hitArea = root.gameObject.AddComponent<Image>();
		hitArea.color = Color.clear;
		hitArea.raycastTarget = true;

		Slider slider = root.gameObject.AddComponent<Slider>();
		slider.transition = Selectable.Transition.None;
		slider.navigation = new Navigation { mode = Navigation.Mode.None };
		slider.direction = Slider.Direction.LeftToRight;
		slider.wholeNumbers = true;
		slider.minValue = minValue;
		slider.maxValue = maxValue;

		RectTransform track = MakeRect("Track", root);
		track.anchorMin = track.anchorMax = new Vector2(0.5f, 0.5f);
		track.sizeDelta = new Vector2(width, SliderTrackThickness);
		track.anchoredPosition = Vector2.zero;
		var trackImage = track.gameObject.AddComponent<Image>();
		trackImage.color = GameColorPalette.SlotRecessColor;
		trackImage.raycastTarget = false;
		StyleRounded(trackImage, SliderTrackThickness * 0.5f);

		float handleRadius = SliderHandleDiameter * 0.5f;
		RectTransform fillArea = MakeRect("Fill Area", root);
		fillArea.anchorMin = new Vector2(0f, 0.5f);
		fillArea.anchorMax = new Vector2(1f, 0.5f);
		fillArea.pivot = new Vector2(0.5f, 0.5f);
		fillArea.offsetMin = new Vector2(handleRadius, -SliderTrackThickness * 0.5f);
		fillArea.offsetMax = new Vector2(-handleRadius, SliderTrackThickness * 0.5f);
		RectTransform fill = MakeRect("Fill", fillArea);
		fill.anchorMin = Vector2.zero;
		fill.anchorMax = Vector2.one;
		fill.offsetMin = Vector2.zero;
		fill.offsetMax = Vector2.zero;
		var fillImage = fill.gameObject.AddComponent<Image>();
		Color fillColor = GameColorPalette.ButtonFaceColor;
		fillColor.a = 0.72f;
		fillImage.color = fillColor;
		fillImage.raycastTarget = false;
		StyleRounded(fillImage, SliderTrackThickness * 0.5f);
		slider.fillRect = fill;

		// Slider.UpdateVisuals forces handle Y anchors to 0..1 every refresh, so squareness comes from
		// handleArea height == handle.sizeDelta.x with handle.sizeDelta.y == 0; insetting both container
		// areas by handleRadius keeps the handle flush inside Track and ends Fill at the handle center.
		RectTransform handleArea = MakeRect("Handle Slide Area", root);
		handleArea.anchorMin = new Vector2(0f, 0.5f);
		handleArea.anchorMax = new Vector2(1f, 0.5f);
		handleArea.pivot = new Vector2(0.5f, 0.5f);
		handleArea.offsetMin = new Vector2(handleRadius, -handleRadius);
		handleArea.offsetMax = new Vector2(-handleRadius, handleRadius);
		RectTransform handle = MakeRect("Handle", handleArea);
		handle.anchorMin = new Vector2(0.5f, 0f);
		handle.anchorMax = new Vector2(0.5f, 1f);
		handle.pivot = new Vector2(0.5f, 0.5f);
		handle.sizeDelta = new Vector2(SliderHandleDiameter, 0f);
		handle.anchoredPosition = Vector2.zero;
		var handleImage = handle.gameObject.AddComponent<Image>();
		handleImage.color = GameColorPalette.ButtonFaceColor;
		handleImage.raycastTarget = true;
		StyleRounded(handleImage, handleRadius);
		slider.handleRect = handle;
		slider.targetGraphic = handleImage;

		slider.SetValueWithoutNotify(initialValue);
		slider.onValueChanged.AddListener(onChanged);
		return slider;
	}

	private ResultPillButton CreatePill(Transform parent, string text, float left, float top, float width, float height,
		float fontSize, FontStyles style, Action onClick)
	{
		ResultPillButton pill = ResultPillButton.Create(parent, text, new Vector2(width, height), _boldFont ?? _regularFont, onClick);
		RectTransform rect = (RectTransform)pill.root.transform;
		PlaceTopLeft(rect, left, top, width, height);
		pill.label.font = _boldFont ?? _regularFont;
		pill.label.fontSize = fontSize;
		pill.label.fontStyle = style;
		pill.label.characterSpacing = style == FontStyles.Bold ? 4f : 1f;
		return pill;
	}

	private TextMeshProUGUI CreateTopText(Transform parent, string name, string value, float fontSize, FontStyles style,
		Color color, TextAlignmentOptions alignment, float top, float height, float left, float right, float characterSpacing = 0f)
	{
		RectTransform rect = MakeRect(name, parent);
		SetTopBand(rect, top, height, left, right);
		var text = rect.gameObject.AddComponent<TextMeshProUGUI>();
		ConfigureText(text, value, fontSize, style, color, alignment);
		text.characterSpacing = characterSpacing;
		return text;
	}

	private static void ConfigureText(TextMeshProUGUI text, string value, float fontSize, FontStyles style,
		Color color, TextAlignmentOptions alignment)
	{
		text.font = style == FontStyles.Bold ? _boldFont : _regularFont;
		if (text.font == null) text.font = TMP_Settings.defaultFontAsset;
		text.text = value;
		text.fontSize = fontSize;
		text.fontStyle = style;
		text.color = color;
		text.alignment = alignment;
		text.characterSpacing = 0f;
		text.textWrappingMode = TextWrappingModes.NoWrap;
		text.overflowMode = TextOverflowModes.Overflow;
		text.raycastTarget = false;
	}

	private static TMP_FontAsset LoadFont(string variant)
	{
		return Resources.Load<TMP_FontAsset>("Fonts & Materials/SourceHanSansCN-" + variant + " SDF");
	}

	private static RectTransform MakeRect(string name, Transform parent)
	{
		var go = new GameObject(name, typeof(RectTransform));
		var rect = (RectTransform)go.transform;
		rect.SetParent(parent, false);
		return rect;
	}

	private static RectTransform CreateCenteredRect(string name, Transform parent, float width, float height)
	{
		RectTransform rect = MakeRect(name, parent);
		rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 0.5f);
		rect.pivot = new Vector2(0.5f, 0.5f);
		rect.sizeDelta = new Vector2(width, height);
		rect.anchoredPosition = Vector2.zero;
		return rect;
	}

	private static void PlaceTopLeft(RectTransform rect, float left, float top, float width, float height)
	{
		rect.anchorMin = rect.anchorMax = new Vector2(0f, 1f);
		rect.pivot = new Vector2(0f, 1f);
		rect.anchoredPosition = new Vector2(left, -top);
		rect.sizeDelta = new Vector2(width, height);
	}

	private static void SetTopBand(RectTransform rect, float top, float height, float left, float right)
	{
		rect.anchorMin = new Vector2(0f, 1f);
		rect.anchorMax = new Vector2(1f, 1f);
		rect.pivot = new Vector2(0.5f, 1f);
		rect.offsetMin = new Vector2(left, -(top + height));
		rect.offsetMax = new Vector2(-right, -top);
	}

	private static void FillParent(RectTransform rect)
	{
		rect.anchorMin = Vector2.zero;
		rect.anchorMax = Vector2.one;
		rect.offsetMin = Vector2.zero;
		rect.offsetMax = Vector2.zero;
	}

	private static Image CreateImage(string name, Transform parent, Color color, bool raycastTarget)
	{
		RectTransform rect = MakeRect(name, parent);
		var image = rect.gameObject.AddComponent<Image>();
		image.color = color;
		image.raycastTarget = raycastTarget;
		return image;
	}

	private static void StyleRounded(Image image)
	{
		Sprite sprite = ResultPillButton.CornerSprite;
		image.sprite = sprite;
		image.type = sprite != null ? Image.Type.Sliced : Image.Type.Simple;
	}

	// Image.GenerateSlicedSprite divides sprite.border by image.pixelsPerUnit * pixelsPerUnitMultiplier, so
	// locking pixelsPerUnitMultiplier keeps border corners circular at small widget heights instead of
	// GetAdjustedBorders squeezing vertical or horizontal corner borders into ellipses.
	private static void StyleRounded(Image image, float cornerRadius)
	{
		StyleRounded(image);
		if (cornerRadius <= 0f || image.sprite == null || image.pixelsPerUnit <= 0f) return;
		image.pixelsPerUnitMultiplier = image.sprite.border.x / (cornerRadius * image.pixelsPerUnit);
	}
}
