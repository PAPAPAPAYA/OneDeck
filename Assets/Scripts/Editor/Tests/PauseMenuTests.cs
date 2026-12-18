using System.Linq;
using NUnit.Framework;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

public class PauseMenuTests
{
	private PauseMenu _menu;
	private int _quitCalls;
	private string _speedKey;
	private bool _hadSpeedPref;
	private int _oldSpeedPref;

	[SetUp]
	public void SetUp()
	{
		_speedKey = GamePause.AnimationSpeedPreferenceKey;
		_hadSpeedPref = PlayerPrefs.HasKey(_speedKey);
		_oldSpeedPref = PlayerPrefs.GetInt(_speedKey, GamePause.DefaultAnimationSpeedIndex);
		GamePause.ResetForTests();
		PauseMenu.QuitHandlerOverrideForTests = () => _quitCalls++;
		_menu = PauseMenu.EnsureCreated();
	}

	[TearDown]
	public void TearDown()
	{
		if (_menu != null) Object.DestroyImmediate(_menu.gameObject);
		_menu = null;
		PauseMenu.QuitHandlerOverrideForTests = null;
		GamePause.ResetForTests();
		if (_hadSpeedPref) PlayerPrefs.SetInt(_speedKey, _oldSpeedPref);
		else PlayerPrefs.DeleteKey(_speedKey);
		PlayerPrefs.Save();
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

		Assert.IsTrue(_menu.AbandonButton.IsDisabled);
		Assert.IsFalse(_menu.CompendiumButton.IsDisabled);
		Assert.IsTrue(_menu.CompendiumButton.button.interactable);
		Assert.IsTrue(_menu.AbandonButton.button.interactable == false);
		Assert.IsTrue(_menu.ResumeButton.button.interactable);
		Assert.IsTrue(_menu.ExitButton.button.interactable);

		Assert.AreEqual(GameColorPalette.ButtonFaceColor, _menu.CompendiumButton.face.color);
		Assert.Greater(_menu.CompendiumButton.shadow.color.a, 0.5f);
		Assert.AreEqual(GameColorPalette.OwnerTextColor, _menu.CompendiumButton.label.color);
		Assert.IsTrue(_menu.CompendiumButton.shadow.raycastTarget);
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
	public void Abandon_IsStillVisualPlaceholder()
	{
		_menu.Open();
		_menu.AbandonButton.button.onClick.Invoke();

		Assert.IsTrue(GamePause.IsOpen);
		Assert.IsFalse(_menu.IsExitConfirmationOpen);
		Assert.IsFalse(_menu.IsExitRequested);
		Assert.IsFalse(_menu.AbandonButton.IsDisabled == false);
		Assert.IsTrue(_menu.AbandonButton.button.interactable == false);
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
