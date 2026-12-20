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
		GamePause.ResetForTests();
		PauseMenu.QuitHandlerOverrideForTests = () => _quitCalls++;
		_menu = PauseMenu.EnsureCreated();
	}

	[TearDown]
	public override void TearDown()
	{
		RunAbandonFlow.PhaseOverrideForTests = null;
		if (_menu != null) Object.DestroyImmediate(_menu.gameObject);
		_menu = null;
		PauseMenu.QuitHandlerOverrideForTests = null;
		GamePause.ResetForTests();
		if (_hadSpeedPref) PlayerPrefs.SetInt(_speedKey, _oldSpeedPref);
		else PlayerPrefs.DeleteKey(_speedKey);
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
		Assert.AreEqual(RenderMode.ScreenSpaceOverlay, canvas.renderMode);
		Assert.AreEqual(PauseMenu.CanvasSortingOrder, canvas.sortingOrder);
		CanvasScaler scaler = _menu.GetComponent<CanvasScaler>();
		Assert.AreEqual(new Vector2(1080f, 1920f), scaler.referenceResolution);
		Assert.AreEqual(0f, scaler.matchWidthOrHeight, 0.0001f);

		_menu.Open();
		Assert.IsTrue(GamePause.IsOpen);
		Assert.IsTrue(_menu.OverlayRect.gameObject.activeSelf);
		Assert.IsFalse(_menu.IsExitConfirmationOpen);

		var texts = _menu.GetComponentsInChildren<TMP_Text>(true);
		Assert.IsTrue(texts.Any(t => t.text == "暂停"));
		Assert.AreEqual("图鉴", _menu.CompendiumButton.label.text);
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
		Assert.IsTrue(_menu.AbandonButton.button.interactable);
		Assert.IsTrue(_menu.ResumeButton.button.interactable);
		Assert.IsTrue(_menu.ExitButton.button.interactable);

		Assert.AreEqual(GameColorPalette.ButtonFaceColor, _menu.CompendiumButton.face.color);
		Assert.Greater(_menu.CompendiumButton.shadow.color.a, 0.5f);
		Assert.AreEqual(GameColorPalette.OwnerTextColor, _menu.CompendiumButton.label.color);
		Assert.IsTrue(_menu.CompendiumButton.shadow.raycastTarget);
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
			_menu.CompendiumButton, _menu.ResumeButton, _menu.AbandonButton, _menu.ExitButton
		};
		foreach (ResultPillButton pill in pills)
		{
			AssertInside(panel, (RectTransform)pill.root.transform, pill.label.text);
		}
		AssertInside(panel, (RectTransform)_menu.AnimationSpeedSlider.transform, "animation speed slider");
		RectTransform handle = (RectTransform)_menu.AnimationSpeedSlider.handleRect;
		RectTransform sliderRect = (RectTransform)_menu.AnimationSpeedSlider.transform;
		Assert.LessOrEqual(handle.rect.width, 30f);
		Assert.LessOrEqual(handle.rect.height, 36f);
		Assert.Less(handle.rect.height, sliderRect.rect.height,
			"the grabber must stay inside the compact slider band");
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
	public void SpeedSlider_UpdatesPreferenceLabelsAndKeepsPauseOpen()
	{
		_menu.Open();
		Slider slider = _menu.AnimationSpeedSlider;
		Assert.AreEqual(0f, slider.minValue);
		Assert.AreEqual(3f, slider.maxValue);
		Assert.IsTrue(slider.wholeNumbers);
		Assert.AreEqual(1f, slider.value);
		Assert.AreEqual("1×", _menu.AnimationSpeedValueText.text);
		Assert.AreEqual(4, _menu.AnimationSpeedTickLabels.Count);
		CollectionAssert.AreEqual(new[] { "0.5×", "1×", "1.5×", "2×" },
			_menu.AnimationSpeedTickLabels.Select(t => t.text).ToArray());

		slider.value = 0f;

		Assert.AreEqual(0, GamePause.AnimationSpeedIndex);
		Assert.AreEqual(0.5f, GamePause.AnimationSpeed, 0.0001f);
		Assert.AreEqual("0.5×", _menu.AnimationSpeedValueText.text);
		Assert.IsTrue(GamePause.IsOpen);
		Assert.Greater(_menu.AnimationSpeedTickLabels[0].color.a, _menu.AnimationSpeedTickLabels[1].color.a);
		Assert.AreEqual(0, PlayerPrefs.GetInt(_speedKey, -1));

		slider.value = 3f;

		Assert.AreEqual(3, GamePause.AnimationSpeedIndex);
		Assert.AreEqual(2f, GamePause.AnimationSpeed, 0.0001f);
		Assert.AreEqual("2×", _menu.AnimationSpeedValueText.text);
		Assert.AreEqual(3, PlayerPrefs.GetInt(_speedKey, -1));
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
}
