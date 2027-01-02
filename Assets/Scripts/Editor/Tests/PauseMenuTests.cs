using System.Linq;
using DG.Tweening;
using NUnit.Framework;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Pause-menu UI tests. Runs on the PhaseFlowTestFixture rig since the abandon flow (plan
/// plan-abandon-run-2026-12-18) reads the live phase state: with the rig in the shop phase the
/// button is enabled and the confirmation dispatch really lands (bypass branch); without a
/// phase manager it must stay a disabled placeholder.
/// </summary>
public class PauseMenuTests : PhaseFlowTestFixture
{
	private PauseMenu _menu;
	private int _quitCalls;
	private string _speedKey;
	private bool _hadSpeedPref;
	private int _oldSpeedPref;
	private string _volumeKey;
	private bool _hadVolumePref;
	private int _oldVolumePref;
	private string _muteKey;
	private bool _hadMutePref;
	private int _oldMutePref;

	[SetUp]
	public override void SetUp()
	{
		base.SetUp();
		// Preview-scene rigs are invisible to the scene Find; the abandon service needs the
		// injected phase manager to answer CanAbandon.
		RunAbandonFlow.PhaseOverrideForTests = Phase;
		_speedKey = GamePause.AnimationSpeedPreferenceKey;
		_hadSpeedPref = PlayerPrefs.HasKey(_speedKey);
		_oldSpeedPref = PlayerPrefs.GetInt(_speedKey, GamePause.DefaultAnimationSpeedIndex);
		_volumeKey = Sfx.MasterVolumePreferenceKey;
		_hadVolumePref = PlayerPrefs.HasKey(_volumeKey);
		_oldVolumePref = PlayerPrefs.GetInt(_volumeKey, Sfx.DefaultMasterVolumeStep);
		_muteKey = Sfx.MutedPreferenceKey;
		_hadMutePref = PlayerPrefs.HasKey(_muteKey);
		_oldMutePref = PlayerPrefs.GetInt(_muteKey, 0);
		GamePause.ResetForTests();
		Sfx.ResetForTests();
		PauseMenu.QuitHandlerOverrideForTests = () => _quitCalls++;
		_menu = PauseMenu.EnsureCreated();
	}

	[TearDown]
	public override void TearDown()
	{
		RunAbandonFlow.PhaseOverrideForTests = null;
		if (_menu != null) _menu.ReleaseSubscriptions();
		if (_menu != null) Object.DestroyImmediate(_menu.gameObject);
		_menu = null;
		PauseMenu.QuitHandlerOverrideForTests = null;
		GamePause.ResetForTests();
		Sfx.ResetForTests();
		if (_hadSpeedPref) PlayerPrefs.SetInt(_speedKey, _oldSpeedPref);
		else PlayerPrefs.DeleteKey(_speedKey);
		if (_hadVolumePref) PlayerPrefs.SetInt(_volumeKey, _oldVolumePref);
		else PlayerPrefs.DeleteKey(_volumeKey);
		if (_hadMutePref) PlayerPrefs.SetInt(_muteKey, _oldMutePref);
		else PlayerPrefs.DeleteKey(_muteKey);
		PlayerPrefs.Save();
		base.TearDown();
	}

	[Test]
	public void EnsureCreated_BuildsMinimalOverlayAndControls()
	{
		Assert.IsNotNull(_menu);
		Assert.AreSame(_menu, PauseMenu.EnsureCreated());
		Assert.IsFalse(GamePause.IsOpen);
		Assert.IsFalse(_menu.OverlayRect.gameObject.activeSelf);

		Canvas canvas = _menu.GetComponent<Canvas>();
		Assert.AreEqual(RenderMode.ScreenSpaceCamera, canvas.renderMode);
		Assert.AreEqual(PauseMenu.CanvasSortingOrder, canvas.sortingOrder);
		Assert.AreEqual(100f, canvas.planeDistance);
		// EditMode isolated scenes may have no main camera; only assert the binding when one exists.
		if (Camera.main != null) Assert.AreSame(Camera.main, canvas.worldCamera);
		CanvasScaler scaler = _menu.GetComponent<CanvasScaler>();
		Assert.AreEqual(new Vector2(1080f, 1920f), scaler.referenceResolution);
		Assert.AreEqual(0f, scaler.matchWidthOrHeight, 0.0001f);

		_menu.Open();
		Assert.IsTrue(GamePause.IsOpen);
		Assert.IsTrue(_menu.OverlayRect.gameObject.activeSelf);
		Assert.IsFalse(_menu.IsExitConfirmationOpen);

		var texts = _menu.GetComponentsInChildren<TMP_Text>(true);
		Assert.IsTrue(texts.Any(t => t.text == "暂停"));
		Assert.IsTrue(texts.Any(t => t.text == "音量"));
		Assert.AreEqual("图鉴", _menu.CompendiumButton.label.text);
		Assert.AreEqual("静音", _menu.MuteButton.label.text);
		Assert.AreEqual("返回", _menu.ResumeButton.label.text);
		Assert.AreEqual("放弃本局", _menu.AbandonButton.label.text);
		Assert.AreEqual("退出游戏", _menu.ExitButton.label.text);
		Assert.AreEqual("退出游戏", _menu.ConfirmExitButton.label.text);
		Assert.AreEqual("取消", _menu.CancelExitButton.label.text);

		// The rig sits in the shop phase of a live run, so 放弃本局 is offerable; it flips
		// disabled the moment the run is gone (see Abandon_IsDisabledWithoutAnActiveRun).
		Assert.IsFalse(_menu.AbandonButton.IsDisabled);
		Assert.IsFalse(_menu.CompendiumButton.IsDisabled);
		Assert.IsTrue(_menu.CompendiumButton.button.interactable);
		Assert.IsFalse(_menu.MuteButton.IsDisabled);
		Assert.IsTrue(_menu.MuteButton.button.interactable);
		Assert.IsTrue(_menu.AbandonButton.button.interactable);
		Assert.IsTrue(_menu.ResumeButton.button.interactable);
		Assert.IsTrue(_menu.ExitButton.button.interactable);
		Assert.AreEqual(4, _menu.AnimationSpeedPills.Count);
		CollectionAssert.AreEqual(new[] { "0.5×", "1×", "1.5×", "2×" },
			_menu.AnimationSpeedPills.Select(p => p.label.text).ToArray());
		foreach (ResultPillButton speedPill in _menu.AnimationSpeedPills)
		{
			Assert.IsFalse(speedPill.IsDisabled);
			Assert.IsTrue(speedPill.button.interactable);
		}

		Assert.AreEqual(GameColorPalette.ButtonFaceColor, _menu.CompendiumButton.face.color);
		Assert.Greater(_menu.CompendiumButton.shadow.color.a, 0.5f);
		Assert.AreEqual(GameColorPalette.OwnerTextColor, _menu.CompendiumButton.label.color);
		Assert.IsTrue(_menu.CompendiumButton.shadow.raycastTarget);
	}

	[Test]
	public void PauseDim_OverscansOverlayOnAllSides()
	{
		RectTransform dimRect = (RectTransform)_menu.OverlayRect.Find("Dim");
		Assert.IsNotNull(dimRect);
		Assert.AreEqual(0, dimRect.GetSiblingIndex(), "Dim must stay behind MainPanel.");
		Assert.AreEqual(Vector2.zero, dimRect.anchorMin);
		Assert.AreEqual(Vector2.one, dimRect.anchorMax);
		Assert.GreaterOrEqual(-dimRect.offsetMin.x, 200f);
		Assert.GreaterOrEqual(-dimRect.offsetMin.y, 200f);
		Assert.GreaterOrEqual(dimRect.offsetMax.x, 200f);
		Assert.GreaterOrEqual(dimRect.offsetMax.y, 200f);
		Image dimImage = dimRect.GetComponent<Image>();
		Assert.IsTrue(dimImage.raycastTarget);
		Assert.AreEqual(GameColorPalette.SettleDimColor, dimImage.color);
	}

	[Test]
	public void PanelSurfaces_BodyOnly_NoHardShadowChild()
	{
		_menu.Open();
		Transform mainPanel = _menu.OverlayRect.Find("MainPanel");
		Assert.IsNotNull(mainPanel);
		Assert.IsNull(mainPanel.Find("Shadow"), "MainPanel drops its hard Shadow child (2027-01-02 iteration).");
		Assert.IsNotNull(mainPanel.Find("Body"), "MainPanel keeps its opaque Body surface.");
		Transform dim = _menu.OverlayRect.Find("Dim");
		Assert.IsNotNull(dim, "The main dim stays in place behind MainPanel.");
		Assert.AreEqual(GameColorPalette.SettleDimColor, dim.GetComponent<Image>().color,
			"The main dim keeps the Navy Alpha settle dim.");

		_menu.OpenExitConfirmation();
		Transform confirmPanel = _menu.ConfirmOverlay.transform.Find("ConfirmPanel");
		Assert.IsNotNull(confirmPanel);
		Assert.IsNull(confirmPanel.Find("Shadow"), "ConfirmPanel drops its hard Shadow child (2027-01-02 iteration).");
		Assert.IsNotNull(confirmPanel.Find("Body"), "ConfirmPanel keeps its opaque Body surface.");
		Transform confirmDim = _menu.ConfirmOverlay.transform.Find("ConfirmDim");
		Assert.IsNotNull(confirmDim, "The exit confirmation keeps its dim layer.");
		Assert.AreEqual(GameColorPalette.SettleDimColor, confirmDim.GetComponent<Image>().color,
			"ConfirmDim stays the Navy Alpha settle dim.");
		_menu.CancelExitConfirmation();

		_menu.OpenAbandonConfirmation();
		Transform abandonPanel = _menu.AbandonConfirmOverlay.transform.Find("AbandonPanel");
		Assert.IsNotNull(abandonPanel);
		Assert.IsNull(abandonPanel.Find("Shadow"), "AbandonPanel drops its hard Shadow child (2027-01-02 iteration).");
		Assert.IsNotNull(abandonPanel.Find("Body"), "AbandonPanel keeps its opaque Body surface.");
		Transform abandonDim = _menu.AbandonConfirmOverlay.transform.Find("AbandonDim");
		Assert.IsNotNull(abandonDim, "The abandon confirmation keeps its dim layer.");
		Assert.AreEqual(GameColorPalette.SettleDimColor, abandonDim.GetComponent<Image>().color,
			"AbandonDim stays the Navy Alpha settle dim.");
		_menu.CancelAbandonConfirmation();
	}

	private static void AssertInside(RectTransform root, RectTransform child, string what)
	{
		Bounds bounds = RectTransformUtility.CalculateRelativeRectTransformBounds(root, child);
		Rect rect = root.rect;
		Assert.GreaterOrEqual(bounds.min.x, rect.xMin - 0.5f, what + " overflows the left edge");
		Assert.LessOrEqual(bounds.max.x, rect.xMax + 0.5f, what + " overflows the right edge");
		Assert.GreaterOrEqual(bounds.min.y, rect.yMin - 0.5f, what + " overflows the bottom edge");
		Assert.LessOrEqual(bounds.max.y, rect.yMax + 0.5f, what + " overflows the top edge");
	}

	[Test]
	public void MainPanel_IsCompactAndKeepsEveryControlInsideItsBounds()
	{
		_menu.Open();
		Canvas.ForceUpdateCanvases();
		RectTransform panel = (RectTransform)_menu.OverlayRect.Find("MainPanel");

		// 16:9 Game view (750x422) gives a 1080x607.68 canvas: 520x500 is about two thirds
		// of the width and four fifths of the height, including the shadow. The old 760x1040
		// panel exceeded the canvas height and clipped both ends.
		Assert.AreEqual(520f, panel.rect.width, 0.01f);
		Assert.AreEqual(500f, panel.rect.height, 0.01f);
		Assert.LessOrEqual(panel.rect.height, 520f);

		ResultPillButton[] pills =
		{
			_menu.CompendiumButton, _menu.MuteButton, _menu.ResumeButton, _menu.AbandonButton, _menu.ExitButton
		};
		foreach (ResultPillButton pill in pills)
		{
			AssertInside(panel, (RectTransform)pill.root.transform, pill.label.text);
		}
		Bounds speedRowBounds = new Bounds(Vector3.zero, Vector3.zero);
		bool haveSpeedBounds = false;
		foreach (ResultPillButton speedPill in _menu.AnimationSpeedPills)
		{
			RectTransform speedPillRect = (RectTransform)speedPill.root.transform;
			AssertInside(panel, speedPillRect, "speed pill " + speedPill.label.text);
			Assert.AreEqual(99f, speedPillRect.rect.width, 0.01f);
			Assert.AreEqual(50f, speedPillRect.rect.height, 0.01f);
			Assert.AreEqual(ResultPillButton.CornerSprite, speedPill.face.sprite);
			Assert.AreEqual(Image.Type.Sliced, speedPill.face.type);
			// Plan A ruling (RC-20270101-button-align-geometry-e-hit-p012): pause pills carry the
			// unified 0.20 world-unit corner lock. CanvasScaler applies its scale only at
			// Canvas.ForceUpdateCanvases in EditMode, so the lock inputs captured at creation
			// are stale here; the absolute circle math lives in ButtonUnificationGuardTests,
			// and this block asserts the drift-free invariants instead of refreshing hit
			// pads (a refresh would resize them against the live scale and collide with the
			// speed-row bounds asserts below).
			Assert.AreNotEqual(1f, speedPill.face.pixelsPerUnitMultiplier,
				"speed pill face must carry the Plan A corner lock (multiplier 1 is the unlocked native-radius default)");
			Assert.AreEqual(speedPill.face.pixelsPerUnitMultiplier, speedPill.shadow.pixelsPerUnitMultiplier, 0.0001f,
				"speed pill face and shadow share one corner lock");
			Assert.AreEqual(_menu.CompendiumButton.face.pixelsPerUnitMultiplier, speedPill.face.pixelsPerUnitMultiplier, 0.0001f,
				"pause speed pills and the compendium pill share one corner circle");
			// Visual bounds measure only the pill root's own corners: the Hit child rect is an
			// invisible raycast pad, not drawn pixels, and would inflate the row into the label.
			Bounds pillBounds = CalculateOwnBounds(panel, speedPillRect);
			speedRowBounds = haveSpeedBounds ? Encapsulate(speedRowBounds, pillBounds) : pillBounds;
			haveSpeedBounds = true;
		}
		Bounds speedLabelBounds = RectTransformUtility.CalculateRelativeRectTransformBounds(panel,
			panel.Find("SpeedLabel"));
		Bounds volumeLabelBounds = RectTransformUtility.CalculateRelativeRectTransformBounds(panel,
			panel.Find("VolumeLabel"));
		Assert.Less(speedRowBounds.max.y, speedLabelBounds.min.y, "speed pills must sit below the speed label");
		Assert.Greater(speedRowBounds.min.y, volumeLabelBounds.max.y, "speed pills must sit above the volume label");

		RectTransform volumeSliderRect = (RectTransform)_menu.VolumeSlider.transform;
		AssertInside(panel, volumeSliderRect, "volume slider");
		RectTransform volumeHandle = (RectTransform)_menu.VolumeSlider.handleRect;
		Assert.LessOrEqual(volumeHandle.rect.width, 30f);
		Assert.LessOrEqual(volumeHandle.rect.height, 36f);
		Assert.Less(volumeHandle.rect.height, volumeSliderRect.rect.height,
			"the volume grabber must stay inside its slider band");
		Assert.AreEqual(volumeHandle.rect.width, volumeHandle.rect.height, 0.01f,
			"the volume grabber must have a square rect for a true circular corner sprite");
		Image volumeTrackImage = volumeSliderRect.Find("Track").GetComponent<Image>();
		Image volumeFillImage = volumeSliderRect.Find("Fill Area/Fill").GetComponent<Image>();
		Assert.AreEqual(Image.Type.Sliced, volumeTrackImage.type);
		Assert.Greater(volumeTrackImage.pixelsPerUnitMultiplier, 1f,
			"12-high track must shrink border from 25 to 6 so caps are semicircles, not 25x6 ellipses");
		Assert.AreEqual(volumeTrackImage.pixelsPerUnitMultiplier, volumeFillImage.pixelsPerUnitMultiplier, 0.0001f);
		Bounds volumeBounds = RectTransformUtility.CalculateRelativeRectTransformBounds(panel, volumeSliderRect);
		Bounds muteBounds = RectTransformUtility.CalculateRelativeRectTransformBounds(panel,
			(RectTransform)_menu.MuteButton.root.transform);
		Assert.Less(volumeBounds.max.x, muteBounds.min.x, "volume slider and mute button must not overlap");
	}

	[Test]
	public void ConfirmationDialogs_FitInsideCompactBounds()
	{
		_menu.Open();
		_menu.OpenExitConfirmation();
		RectTransform exitPanel = (RectTransform)_menu.ConfirmOverlay.transform.Find("ConfirmPanel");
		Assert.AreEqual(500f, exitPanel.rect.width, 0.01f);
		Assert.AreEqual(300f, exitPanel.rect.height, 0.01f);
		AssertInside(exitPanel, (RectTransform)_menu.CancelExitButton.root.transform, "cancel exit");
		AssertInside(exitPanel, (RectTransform)_menu.ConfirmExitButton.root.transform, "confirm exit");

		_menu.CancelExitConfirmation();
		_menu.OpenAbandonConfirmation();
		RectTransform abandonPanel = (RectTransform)_menu.AbandonConfirmOverlay.transform.Find("AbandonPanel");
		Assert.AreEqual(500f, abandonPanel.rect.width, 0.01f);
		Assert.AreEqual(220f, abandonPanel.rect.height, 0.01f);
		Assert.IsNotNull(abandonPanel.Find("AbandonTitle"));
		Assert.IsNull(abandonPanel.Find("AbandonMessage"),
			"the abandon confirmation is title plus buttons only");
		AssertInside(abandonPanel, (RectTransform)_menu.CancelAbandonButton.root.transform, "cancel abandon");
		AssertInside(abandonPanel, (RectTransform)_menu.ConfirmAbandonButton.root.transform, "confirm abandon");
	}

	[Test]
	public void ResumeButton_ClosesPauseAndHidesOverlay()
	{
		_menu.Open();
		_menu.ResumeButton.button.onClick.Invoke();

		Assert.IsFalse(GamePause.IsOpen);
		Assert.IsFalse(_menu.OverlayRect.gameObject.activeSelf);
	}

	[Test]
	public void SpeedPills_UpdatesPreferenceLabelsSelectionAndKeepsPauseOpen()
	{
		_menu.Open();
		Canvas.ForceUpdateCanvases();
		Assert.AreEqual(1, GamePause.AnimationSpeedIndex);
		Assert.AreEqual("1×", _menu.AnimationSpeedValueText.text);
		AssertSpeedPillSelected(_menu, 1);

		_menu.AnimationSpeedPills[0].button.onClick.Invoke();
		Assert.AreEqual(0, GamePause.AnimationSpeedIndex);
		Assert.AreEqual(0.5f, GamePause.AnimationSpeed, 0.0001f);
		Assert.AreEqual("0.5×", _menu.AnimationSpeedValueText.text);
		Assert.AreEqual(0, PlayerPrefs.GetInt(_speedKey, -1));
		Assert.IsTrue(GamePause.IsOpen);
		AssertSpeedPillSelected(_menu, 0);

		// Hovering the selected gold pill must not lighten or lift it.
		_menu.AnimationSpeedPills[0].HandleHover(true);
		Assert.AreEqual(GameColorPalette.StartCardColor, _menu.AnimationSpeedPills[0].face.color);
		Assert.AreEqual(new Vector2(-3f, 3f), ((RectTransform)_menu.AnimationSpeedPills[0].face.transform).offsetMin);

		_menu.AnimationSpeedPills[3].button.onClick.Invoke();
		Assert.AreEqual(3, GamePause.AnimationSpeedIndex);
		Assert.AreEqual(2f, GamePause.AnimationSpeed, 0.0001f);
		Assert.AreEqual("2×", _menu.AnimationSpeedValueText.text);
		Assert.AreEqual(3, PlayerPrefs.GetInt(_speedKey, -1));
		Assert.IsTrue(GamePause.IsOpen);
		AssertSpeedPillSelected(_menu, 3);

		_menu.Resume();
		_menu.Open();
		Assert.IsTrue(GamePause.IsOpen);
		Assert.AreEqual(3, GamePause.AnimationSpeedIndex);
		Assert.AreEqual("2×", _menu.AnimationSpeedValueText.text);
		AssertSpeedPillSelected(_menu, 3);
	}

	[Test]
	public void SpeedPills_ClickWhileHoveredAndExternalSyncAndReopenKeepCorrectPoses()
	{
		_menu.Open();
		// Hover an unselected pill, then click it: press must land gold at the rest lift, not hover lift.
		ResultPillButton target = _menu.AnimationSpeedPills[2];
		target.HandleHover(true);
		Assert.AreEqual(Color.Lerp(GameColorPalette.ButtonFaceColor, Color.white, 0.18f), target.face.color);
		target.button.onClick.Invoke();
		Assert.AreEqual(2, GamePause.AnimationSpeedIndex);
		Assert.AreEqual(GameColorPalette.StartCardColor, target.face.color);
		RectTransform targetFace = (RectTransform)target.face.transform;
		Assert.AreEqual(new Vector2(-3f, 3f), targetFace.offsetMin,
			"clicking a hovered pill must settle at the raised rest pose, not leave the hover lift");
		AssertSpeedPillSelected(_menu, 2);

		// External preference change (e.g. hotkey / caller outside the menu) syncs via AnimationSpeedIndexChanged.
		GamePause.SetAnimationSpeedIndex(0, false);
		Assert.AreEqual(0, GamePause.AnimationSpeedIndex);
		Assert.AreEqual("0.5×", _menu.AnimationSpeedValueText.text);
		AssertSpeedPillSelected(_menu, 0);
	}

	[Test]
	public void SpeedPills_UnselectedHoverPoseSurvivesRedundantSyncAndReopen()
	{
		_menu.Open();
		ResultPillButton unselected = _menu.AnimationSpeedPills[0];
		Assert.AreEqual(1, GamePause.AnimationSpeedIndex);
		RectTransform faceRect = (RectTransform)unselected.face.transform;
		Color hoverColor = Color.Lerp(GameColorPalette.ButtonFaceColor, Color.white, 0.18f);
		var hoverLift = new Vector2(-5f, 5f);

		unselected.HandleHover(true);
		RequireLiftTween(unselected).Complete();
		Assert.AreEqual(hoverColor, unselected.face.color);
		Assert.AreEqual(hoverLift, faceRect.offsetMin);

		_menu.Resume();
		_menu.Open();
		GamePause.SetAnimationSpeedIndex(1, false);

		Assert.AreEqual(hoverColor, unselected.face.color, "redundant speed sync must not reset unselected hover lighten");
		Assert.AreEqual(hoverLift, faceRect.offsetMin, "redundant speed sync must not snap unselected hover lift back to rest");

		unselected.HandleHover(false);
		RequireLiftTween(unselected).Complete();
		Assert.AreEqual(GameColorPalette.ButtonFaceColor, unselected.face.color);
		Assert.AreEqual(new Vector2(-3f, 3f), faceRect.offsetMin);
	}

	[Test]
	public void VolumeSlider_HandleStaysSquareInsideTrackAndFillEndsAtHandleCenter()
	{
		_menu.Open();
		Canvas.ForceUpdateCanvases();
		Slider volume = _menu.VolumeSlider;
		RectTransform track = (RectTransform)volume.transform.Find("Track");
		RectTransform fill = (RectTransform)volume.transform.Find("Fill Area/Fill");
		RectTransform handle = (RectTransform)volume.handleRect;
		float[] samples = { 0f, 1f, 5f, 10f, 19f, 20f };
		foreach (float sample in samples)
		{
			volume.value = sample;
			Assert.AreEqual(24f, handle.rect.width, 0.01f);
			Assert.AreEqual(24f, handle.rect.height, 0.01f);

			Vector3[] handleCorners = new Vector3[4];
			handle.GetWorldCorners(handleCorners);
			Vector3 hMin = track.InverseTransformPoint(handleCorners[0]);
			Vector3 hMax = track.InverseTransformPoint(handleCorners[2]);
			Assert.GreaterOrEqual(hMin.x, track.rect.xMin - 0.05f, $"handle overflows left track end at value {sample}");
			Assert.LessOrEqual(hMax.x, track.rect.xMax + 0.05f, $"handle overflows right track end at value {sample}");
			Vector3 handleCenterInTrackY = track.InverseTransformPoint(handle.TransformPoint(handle.rect.center));
			Assert.AreEqual(track.rect.center.y, handleCenterInTrackY.y, 0.05f, "handle must stay vertically centered on the track");
			Assert.LessOrEqual(handle.rect.height, ((RectTransform)handle.parent).rect.height + 0.01f, "handle height must not exceed Handle Slide Area height");

			if (sample == 0f)
			{
				Assert.LessOrEqual(fill.rect.width, 0.05f, "zero fill width must draw no cap tip left of the handle");
			}
			else
			{
				Vector3 fillRightMidInTrack = track.InverseTransformPoint(
					fill.TransformPoint(new Vector3(fill.rect.xMax, fill.rect.center.y, 0f)));
				Vector3 handleCenterInTrack = track.InverseTransformPoint(handle.TransformPoint(handle.rect.center));
				Assert.AreEqual(handleCenterInTrack.x, fillRightMidInTrack.x, 0.05f,
					"fill right end must meet the handle center so no second cap pokes out");
			}
		}
	}

	private static Bounds Encapsulate(Bounds first, Bounds second)
	{
		first.Encapsulate(second);
		return first;
	}

	private static Bounds CalculateOwnBounds(RectTransform relativeTo, RectTransform rect)
	{
		Vector3[] corners = new Vector3[4];
		rect.GetWorldCorners(corners);
		Bounds bounds = new Bounds(relativeTo.InverseTransformPoint(corners[0]), Vector3.zero);
		for (int i = 1; i < 4; i++)
		{
			bounds.Encapsulate(relativeTo.InverseTransformPoint(corners[i]));
		}
		return bounds;
	}

	private static void AssertSpeedPillSelected(PauseMenu menu, int selectedIndex)
	{
		for (int i = 0; i < menu.AnimationSpeedPills.Count; i++)
		{
			ResultPillButton pill = menu.AnimationSpeedPills[i];
			bool selected = i == selectedIndex;
			Assert.AreEqual(selected ? GameColorPalette.StartCardColor : GameColorPalette.ButtonFaceColor,
				pill.face.color, $"pill {i} face color mismatch (selected={selected})");
			Assert.AreEqual(selected ? GameColorPalette.StartCardTextColor : GameColorPalette.ResultChartInkColor,
				pill.label.color, $"pill {i} label color mismatch (selected={selected})");
			Assert.IsTrue(pill.button.interactable, "selected pill must stay clickable and enabled");
			Assert.IsFalse(pill.IsDisabled);
			Assert.Greater(pill.shadow.color.a, 0.5f, "selected pill shadow stays visible");
			var faceRect = (RectTransform)pill.face.transform;
			Assert.AreEqual(new Vector2(-3f, 3f), faceRect.offsetMin);
			Assert.AreEqual(new Vector2(-3f, 3f), faceRect.offsetMax);
			Assert.AreEqual(((RectTransform)pill.root.transform).rect.size, faceRect.rect.size,
				"selection must never change pill size");
		}
	}

	[Test]
	public void VolumeSlider_UpdatesPreferenceLabelAndKeepsPauseOpen()
	{
		_menu.Open();
		Slider slider = _menu.VolumeSlider;
		Assert.AreEqual(0f, slider.minValue);
		Assert.AreEqual((float)Sfx.MasterVolumeMaxStep, slider.maxValue);
		Assert.IsTrue(slider.wholeNumbers);
		Assert.AreEqual(20f, slider.value);
		Assert.AreEqual("100%", _menu.VolumeValueText.text);

		slider.value = 15f;

		Assert.AreEqual(15, Sfx.MasterVolumeStep);
		Assert.AreEqual(0.75f, Sfx.MasterVolume, 0.0001f);
		Assert.AreEqual("75%", _menu.VolumeValueText.text);
		Assert.AreEqual(15, PlayerPrefs.GetInt(_volumeKey, -1));
		Assert.IsTrue(GamePause.IsOpen);

		slider.value = 0f;

		Assert.AreEqual(0, Sfx.MasterVolumeStep);
		Assert.AreEqual(0f, Sfx.MasterVolume, 0.0001f);
		Assert.AreEqual("0%", _menu.VolumeValueText.text);
		Assert.AreEqual(0, PlayerPrefs.GetInt(_volumeKey, -1));
		Assert.IsTrue(GamePause.IsOpen);
		Assert.IsFalse(Sfx.Muted, "volume zero is a level, not a mute latch");

		// Direct property writes are runtime-only and never overwrite the saved slider detent.
		bool hadMuteBefore = PlayerPrefs.HasKey(_muteKey);
		int muteBefore = PlayerPrefs.GetInt(_muteKey, -1);
		Sfx.MasterVolume = 0.5f;
		Sfx.Muted = true;
		Assert.AreEqual(0, PlayerPrefs.GetInt(_volumeKey, -1));
		Assert.AreEqual(hadMuteBefore, PlayerPrefs.HasKey(_muteKey), "runtime property mute must not write PlayerPrefs");
		Assert.AreEqual(muteBefore, PlayerPrefs.GetInt(_muteKey, -1));
	}

	[Test]
	public void MuteToggle_TogglesMuteKeepsVolumeAndUpdatesVisual()
	{
		_menu.Open();
		_menu.VolumeSlider.value = 12f;
		Assert.AreEqual(0.6f, Sfx.MasterVolume, 0.0001f);

		_menu.MuteButton.button.onClick.Invoke();

		Assert.IsTrue(Sfx.Muted);
		Assert.AreEqual(1, PlayerPrefs.GetInt(_muteKey, -1));
		Assert.AreEqual(12, Sfx.MasterVolumeStep, "muting must not overwrite the volume step");
		Assert.AreEqual(0.6f, Sfx.MasterVolume, 0.0001f);
		Assert.AreEqual("60%", _menu.VolumeValueText.text);
		Assert.AreEqual("已静音", _menu.MuteButton.label.text);
		Assert.AreEqual(GameColorPalette.StartCardColor, _menu.MuteButton.face.color);
		Assert.IsTrue(_menu.MuteButton.button.interactable, "mute toggle must never disable the button");
		Assert.IsFalse(_menu.MuteButton.IsDisabled);
		Assert.IsTrue(GamePause.IsOpen);
		Assert.IsFalse(Sfx.Play(SfxCue.BHover));

		// Selected gold pill stays gold across pointer hover while latched.
		_menu.MuteButton.HandleHover(true);
		_menu.MuteButton.HandleHover(false);
		Assert.AreEqual(GameColorPalette.StartCardColor, _menu.MuteButton.face.color);

		// Reopening the pause menu re-syncs controls without losing mute state or volume.
		_menu.Resume();
		_menu.Open();
		Assert.AreEqual("已静音", _menu.MuteButton.label.text);
		Assert.AreEqual(GameColorPalette.StartCardColor, _menu.MuteButton.face.color);
		Assert.AreEqual(12f, _menu.VolumeSlider.value);

		_menu.MuteButton.button.onClick.Invoke();

		Assert.IsFalse(Sfx.Muted);
		Assert.AreEqual(0, PlayerPrefs.GetInt(_muteKey, -1));
		Assert.AreEqual("静音", _menu.MuteButton.label.text);
		Assert.AreEqual(GameColorPalette.ButtonFaceColor, _menu.MuteButton.face.color);
		Assert.AreEqual(12, Sfx.MasterVolumeStep);
		Assert.AreEqual("60%", _menu.VolumeValueText.text);
		Assert.IsTrue(GamePause.IsOpen);
	}

	[Test]
	public void Mute_HoverPoseSurvivesVolumeChangeSync()
	{
		_menu.Open();
		ResultPillButton mute = _menu.MuteButton;
		RectTransform faceRect = (RectTransform)mute.face.transform;
		Color hoverColor = Color.Lerp(GameColorPalette.ButtonFaceColor, Color.white, 0.18f);
		var hoverLift = new Vector2(-5f, 5f);

		mute.HandleHover(true);
		Assert.AreEqual(hoverColor, mute.face.color, "precondition: pointer enter lightens the mute face");
		RequireLiftTween(mute).Complete();
		Assert.AreEqual(hoverLift, faceRect.offsetMin);

		// Moving the volume slider re-syncs the mute row; a redundant SetPressed(false) would
		// otherwise snap the hovered pill back to rest and kill its lift tween.
		_menu.VolumeSlider.value = 14f;

		Assert.IsFalse(Sfx.Muted);
		Assert.AreEqual(hoverColor, mute.face.color, "volume sync must not reset the mute hover lighten");
		Assert.AreEqual(hoverLift, faceRect.offsetMin, "volume sync must not snap the mute hover lift back to rest");

		mute.HandleHover(false);
		RequireLiftTween(mute).Complete();
		Assert.AreEqual(GameColorPalette.ButtonFaceColor, mute.face.color);
	}

	[Test]
	public void VolumeSlider_DragWhileMutedUnmutesOnlyAboveZero()
	{
		_menu.Open();
		_menu.VolumeSlider.value = 10f;
		_menu.MuteButton.button.onClick.Invoke();
		Assert.IsTrue(Sfx.Muted);

		// Dragging to zero while already muted stays muted.
		_menu.VolumeSlider.value = 0f;
		Assert.IsTrue(Sfx.Muted);

		_menu.VolumeSlider.value = 16f;
		Assert.IsFalse(Sfx.Muted);
		Assert.AreEqual(0, PlayerPrefs.GetInt(_muteKey, -1));
		Assert.AreEqual(16, Sfx.MasterVolumeStep);
		Assert.AreEqual(0.8f, Sfx.MasterVolume, 0.0001f);
		Assert.AreEqual("80%", _menu.VolumeValueText.text);
		Assert.AreEqual("静音", _menu.MuteButton.label.text);
		Assert.IsTrue(GamePause.IsOpen);
	}

	[Test]
	public void BackKey_OpensCancelsConfirmationThenResumes()
	{
		_menu.HandleBack();
		Assert.IsTrue(GamePause.IsOpen);

		_menu.ExitButton.button.onClick.Invoke();
		Assert.IsTrue(_menu.IsExitConfirmationOpen);
		var mainGroup = _menu.OverlayRect.Find("MainPanel").GetComponent<CanvasGroup>();
		Assert.AreEqual(0.28f, mainGroup.alpha, 0.0001f);
		Assert.IsFalse(mainGroup.interactable);
		Assert.IsFalse(mainGroup.blocksRaycasts);

		_menu.HandleBack();
		Assert.IsFalse(_menu.IsExitConfirmationOpen);
		Assert.IsTrue(GamePause.IsOpen);
		Assert.AreEqual(1f, mainGroup.alpha, 0.0001f);
		Assert.IsTrue(mainGroup.interactable);
		Assert.IsTrue(mainGroup.blocksRaycasts);

		_menu.HandleBack();
		Assert.IsFalse(GamePause.IsOpen);
		Assert.IsFalse(_menu.OverlayRect.gameObject.activeSelf);

		_menu.HandleBack();
		_menu.ExitButton.button.onClick.Invoke();
		_menu.CancelExitButton.button.onClick.Invoke();
		Assert.IsFalse(_menu.IsExitConfirmationOpen);
		Assert.IsTrue(GamePause.IsOpen);

		_menu.ResumeButton.button.onClick.Invoke();
		Assert.IsFalse(GamePause.IsOpen);
	}

	[Test]
	public void ConfirmExit_IsOneShotAndLeavesPauseLatched()
	{
		int requests = 0;
		void OnQuitRequested() => requests++;
		PauseMenu.QuitRequested += OnQuitRequested;
		try
		{
			_menu.Open();
			_menu.ExitButton.button.onClick.Invoke();
			Assert.IsTrue(_menu.IsExitConfirmationOpen);

			_menu.ConfirmExitButton.button.onClick.Invoke();

			Assert.IsTrue(_menu.IsExitRequested);
			Assert.AreEqual(1, _quitCalls);
			Assert.AreEqual(1, requests);
			Assert.IsFalse(_menu.ConfirmExitButton.button.interactable);
			Assert.IsFalse(_menu.CancelExitButton.button.interactable);
			Assert.IsTrue(GamePause.IsOpen);
			Assert.IsTrue(_menu.IsExitConfirmationOpen);

			_menu.ConfirmExitButton.button.onClick.Invoke();
			_menu.CancelExitButton.button.onClick.Invoke();
			_menu.HandleBack();
			_menu.ResumeButton.button.onClick.Invoke();
			_menu.Open();
			_menu.ConfirmExit();

			Assert.AreEqual(1, _quitCalls);
			Assert.AreEqual(1, requests);
			Assert.IsTrue(GamePause.IsOpen);
			Assert.IsTrue(_menu.IsExitConfirmationOpen);
		}
		finally
		{
			PauseMenu.QuitRequested -= OnQuitRequested;
		}
	}

	[Test]
	public void Abandon_ConfirmationFlow_CancelReturnsToThePauseMenuOnly()
	{
		_menu.Open();
		_menu.AbandonButton.button.onClick.Invoke();

		Assert.IsTrue(_menu.IsAbandonConfirmationOpen);
		Assert.IsFalse(_menu.IsExitConfirmationOpen, "the two sub-layers are mutually exclusive");
		Assert.IsFalse(_menu.IsExitRequested);
		var mainGroup = _menu.OverlayRect.Find("MainPanel").GetComponent<CanvasGroup>();
		Assert.AreEqual(0.28f, mainGroup.alpha, 0.0001f);

		// Escape cancels only the confirmation; pause stays latched and no quit is armed.
		_menu.HandleBack();
		Assert.IsFalse(_menu.IsAbandonConfirmationOpen);
		Assert.IsTrue(GamePause.IsOpen);
		Assert.AreEqual(1f, mainGroup.alpha, 0.0001f);
		Assert.AreEqual(0, _quitCalls);

		_menu.AbandonButton.button.onClick.Invoke();
		_menu.CancelAbandonButton.button.onClick.Invoke();
		Assert.IsFalse(_menu.IsAbandonConfirmationOpen);
		Assert.IsTrue(GamePause.IsOpen);
		Assert.AreEqual(0, _quitCalls);
	}

	[Test]
	public void Abandon_ConfirmDispatchLandsOnTheSettlementStateAndClosesPause()
	{
		_menu.Open();
		SessionNum.value = 2;
		ConcludedRuns.value = 5;
		_menu.AbandonButton.button.onClick.Invoke();
		_menu.ConfirmAbandonButton.button.onClick.Invoke();

		// metaConfig is unwired in this rig, so the dispatch takes the fail-safe branch:
		// journal closes as abandoned, rewards skipped, fresh run at the same tier.
		Assert.IsFalse(GamePause.IsOpen, "the synchronous landing closes the pause layer");
		Assert.IsFalse(_menu.IsAbandonConfirmationOpen);
		Assert.AreEqual(EnumStorage.GamePhase.Shop, PhaseRef.currentGamePhase);
		Assert.AreEqual(5, ConcludedRuns.value, "an early end never advances the game count");
		Assert.AreEqual(0, SessionNum.value, "the bypass reset already started the fresh run");
		Assert.AreEqual(0, _quitCalls);
	}

	private static void InvokeAbandonAvailabilitySync(PauseMenu menu)
	{
		typeof(PauseMenu)
			.GetMethod("SyncAbandonAvailability", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)
			.Invoke(menu, null);
	}

	private static Tween RequireLiftTween(ResultPillButton pill)
	{
		var field = typeof(ResultPillButton).GetField("_liftTween", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
		Tween tween = field != null ? (Tween)field.GetValue(pill) : null;
		Assert.IsNotNull(tween, "changing the hover pose should start a lift tween");
		return tween;
	}

	[Test]
	public void Abandon_HoverPoseSurvivesPerFrameAvailabilitySync()
	{
		_menu.Open();
		ResultPillButton abandon = _menu.AbandonButton;
		RectTransform faceRect = (RectTransform)abandon.face.transform;
		Color hoverColor = Color.Lerp(GameColorPalette.ButtonFaceColor, Color.white, 0.18f);
		var hoverLift = new Vector2(-5f, 5f);
		var restLift = new Vector2(-3f, 3f);

		abandon.HandleHover(true);
		Assert.AreEqual(hoverColor, abandon.face.color, "precondition: pointer enter lightens the face");
		RequireLiftTween(abandon).Complete();
		Assert.AreEqual(hoverLift, faceRect.offsetMin, "precondition: pointer enter lifts the face to the hover pose");

		// EditMode pumps no Update, so invoke the same call Update runs every frame. During a
		// live run CanAbandon stays true, so the old code re-sent SetDisabled(false) every frame.
		InvokeAbandonAvailabilitySync(_menu);
		InvokeAbandonAvailabilitySync(_menu);

		Assert.AreEqual(hoverColor, abandon.face.color, "the per-frame availability sync must not reset the hover lighten");
		Assert.AreEqual(hoverLift, faceRect.offsetMin, "the availability sync must not snap the hovered face back to the rest lift");
		Assert.AreEqual(hoverLift, faceRect.offsetMax);

		abandon.HandleHover(false);
		RequireLiftTween(abandon).Complete();
		Assert.AreEqual(GameColorPalette.ButtonFaceColor, abandon.face.color, "pointer exit still restores the rest face colour");
		Assert.AreEqual(restLift, faceRect.offsetMin, "pointer exit still returns the face to the rest lift");
	}

	[Test]
	public void Abandon_RepeatedEnabledSetDisabledKeepsHoverPose()
	{
		_menu.Open();
		ResultPillButton abandon = _menu.AbandonButton;
		RectTransform faceRect = (RectTransform)abandon.face.transform;
		Color hoverColor = Color.Lerp(GameColorPalette.ButtonFaceColor, Color.white, 0.18f);
		var hoverLift = new Vector2(-5f, 5f);

		abandon.HandleHover(true);
		RequireLiftTween(abandon).Complete();

		// Re-sending the state the pill already has must be a no-op, mirroring PhysButton.SetDisabled;
		// only a real disabled<->enabled edge may change the visuals.
		abandon.SetDisabled(false);

		Assert.IsFalse(abandon.IsDisabled);
		Assert.AreEqual(hoverColor, abandon.face.color, "a redundant enabled sync must not reset the hover lighten");
		Assert.AreEqual(hoverLift, faceRect.offsetMin, "a redundant enabled sync must not snap the hover lift back to rest");

		// The guard must not swallow real transitions: disable, then re-enable back to the rest pose.
		abandon.SetDisabled(true);
		Assert.IsTrue(abandon.IsDisabled);
		Assert.AreEqual(GameColorPalette.CardFaceDimColor, abandon.face.color, "a real disable still applies the flat dim look");

		abandon.SetDisabled(false);
		Assert.IsFalse(abandon.IsDisabled);
		Assert.AreEqual(GameColorPalette.ButtonFaceColor, abandon.face.color, "a real re-enable still restores the enabled rest face");
		Assert.AreEqual(new Vector2(-3f, 3f), faceRect.offsetMin, "a real re-enable still restores the enabled rest pose");
	}

	[Test]
	public void Abandon_IsDisabledWithoutAnActiveRun()
	{
		// No phase manager = no active run: the button must be a disabled placeholder again
		// and the confirmation must never open. EditMode pumps no Update, so the per-frame
		// availability sync is invoked by hand (same reason EnterShop0 uses reflection).
		Object.DestroyImmediate(Phase.gameObject);
		InvokeAbandonAvailabilitySync(_menu);
		_menu.Open();

		Assert.IsTrue(_menu.AbandonButton.IsDisabled);
		_menu.AbandonButton.button.onClick.Invoke();
		Assert.IsFalse(_menu.IsAbandonConfirmationOpen);
		Assert.IsFalse(_menu.IsExitConfirmationOpen);
		Assert.IsTrue(GamePause.IsOpen);
		Assert.AreEqual(0, _quitCalls);
	}

	[Test]
	public void ExplicitOpenConfirmation_IsIgnoredWhileRunning()
	{
		_menu.OpenExitConfirmation();
		Assert.IsFalse(_menu.IsExitConfirmationOpen);
		Assert.IsFalse(GamePause.IsOpen);
	}

	[Test]
	public void ReleaseSubscriptions_RemovesEveryStaticSubscriberAndClearsSingleton()
	{
		System.Reflection.FieldInfo mutedField = StaticEventField(typeof(Sfx), "MutedChanged");
		System.Reflection.FieldInfo volumeField = StaticEventField(typeof(Sfx), "MasterVolumeStepChanged");
		System.Reflection.FieldInfo pauseField = StaticEventField(typeof(GamePause), "PauseChanged");
		System.Reflection.FieldInfo speedField = StaticEventField(typeof(GamePause), "AnimationSpeedIndexChanged");
		Assert.IsNotNull(mutedField, "Sfx.MutedChanged backing field must exist");
		Assert.IsNotNull(volumeField, "Sfx.MasterVolumeStepChanged backing field must exist");
		Assert.IsNotNull(pauseField, "GamePause.PauseChanged backing field must exist");
		Assert.IsNotNull(speedField, "GamePause.AnimationSpeedIndexChanged backing field must exist");

		// SetUp already reset the events and created the menu; resetting and recreating
		// here proves the add from a clean zero-subscriber baseline instead of relying on
		// whatever earlier fixtures left behind.
		GamePause.ResetForTests();
		Sfx.ResetForTests();
		Assert.AreEqual(0, SubscriberCount(mutedField));
		Assert.AreEqual(0, SubscriberCount(volumeField));
		Assert.AreEqual(0, SubscriberCount(pauseField));
		Assert.AreEqual(0, SubscriberCount(speedField));
		Object.DestroyImmediate(_menu.gameObject);
		_menu = PauseMenu.EnsureCreated();

		System.Reflection.FieldInfo[] fields = { mutedField, volumeField, pauseField, speedField };
		foreach (System.Reflection.FieldInfo field in fields)
		{
			System.Delegate handlers = (System.Delegate)field.GetValue(null);
			Assert.AreEqual(1, SubscriberCount(field), field.Name + " must carry exactly the live menu after EnsureCreated");
			Assert.AreSame(_menu, handlers.GetInvocationList()[0].Target, field.Name + " subscriber must target the live menu");
		}

		_menu.ReleaseSubscriptions();
		Assert.IsNull(PauseMenu.Instance);
		foreach (System.Reflection.FieldInfo field in fields)
		{
			Assert.AreEqual(0, SubscriberCount(field), field.Name + " must drop to zero subscribers after release");
		}

		// Idempotence: the second release (fixture TearDown follows) must stay clean.
		_menu.ReleaseSubscriptions();
		Assert.IsNull(PauseMenu.Instance);
		foreach (System.Reflection.FieldInfo field in fields)
		{
			Assert.AreEqual(0, SubscriberCount(field));
		}
	}

	[Test]
	public void ReleasedMenu_SfxSettersNeverRouteThroughDestroyedPauseMenu()
	{
		System.Reflection.FieldInfo mutedField = StaticEventField(typeof(Sfx), "MutedChanged");
		System.Reflection.FieldInfo volumeField = StaticEventField(typeof(Sfx), "MasterVolumeStepChanged");
		System.Reflection.FieldInfo pauseField = StaticEventField(typeof(GamePause), "PauseChanged");
		System.Reflection.FieldInfo speedField = StaticEventField(typeof(GamePause), "AnimationSpeedIndexChanged");
		Assert.IsNotNull(mutedField, "Sfx.MutedChanged backing field must exist");
		Assert.IsNotNull(volumeField, "Sfx.MasterVolumeStepChanged backing field must exist");
		Assert.IsNotNull(pauseField, "GamePause.PauseChanged backing field must exist");
		Assert.IsNotNull(speedField, "GamePause.AnimationSpeedIndexChanged backing field must exist");
		System.Reflection.FieldInfo[] fields = { mutedField, volumeField, pauseField, speedField };

		_menu.ReleaseSubscriptions();
		Object.DestroyImmediate(_menu.gameObject);
		_menu = null;

		foreach (System.Reflection.FieldInfo field in fields)
		{
			Assert.AreEqual(0, CountPauseMenuTargets(field),
				field.Name + " must keep no PauseMenu-targeted subscriber after release+destroy");
		}
		Assert.IsNull(PauseMenu.Instance);

		// SfxService may still throw for its own audio reasons (a parallel session is
		// making it silent), so only a throw routed THROUGH a PauseMenu frame may fail
		// this smoke; the reflection asserts above carry the actual leak proof.
		bool mutedBefore = Sfx.Muted;
		int stepBefore = Sfx.MasterVolumeStep;
		try
		{
			Sfx.SetMuted(!mutedBefore, false);
			Sfx.SetMasterVolumeStep(stepBefore <= Sfx.MasterVolumeMinStep ? stepBefore + 1 : stepBefore - 1, false);
		}
		catch (System.Exception ex)
		{
			StringAssert.DoesNotContain("PauseMenu.", ex.StackTrace ?? string.Empty,
				"a released PauseMenu must not stay wired to the static events: " + ex.Message);
		}
	}

	private static System.Reflection.FieldInfo StaticEventField(System.Type owner, string name)
	{
		return owner.GetField(name, System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic);
	}

	private static int SubscriberCount(System.Reflection.FieldInfo field)
	{
		System.Delegate handlers = (System.Delegate)field.GetValue(null);
		return handlers == null ? 0 : handlers.GetInvocationList().Length;
	}

	private static int CountPauseMenuTargets(System.Reflection.FieldInfo field)
	{
		System.Delegate handlers = (System.Delegate)field.GetValue(null);
		if (handlers == null) return 0;
		int count = 0;
		foreach (System.Delegate handler in handlers.GetInvocationList())
		{
			if (handler.Target is PauseMenu) count++;
		}
		return count;
	}
}
