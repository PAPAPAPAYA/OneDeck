using NUnit.Framework;
using TMPro;
using UnityEngine;

/// <summary>
/// D1 (plan S2): the explicit advance button on the Result page. Covers the label variants, the
/// arm delay (the click that ended the combat must not dismiss the page), the press callback and
/// teardown with the page root.
/// </summary>
public class ResultAdvanceButtonTests : HeadlessCombatTestFixture
{
	private GameObject _pageRoot;
	private ResultAdvanceButton _button;

	[SetUp]
	public override void SetUp()
	{
		base.SetUp();
		_pageRoot = new GameObject("ResultPageRoot", typeof(RectTransform));
	}

	[TearDown]
	public void TearDownAdvanceButton()
	{
		if (_button != null)
		{
			_button.Clear();
			_button = null;
		}
		if (_pageRoot != null) Object.DestroyImmediate(_pageRoot);
	}

	private static ResultStatsPanelLayoutV2 Layout(float armDelay)
	{
		var layout = new ResultStatsPanelLayoutV2();
		layout.advanceButtonArmDelay = armDelay;
		return layout;
	}

	private ResultAdvanceButton Build(bool terminal, float armDelay, System.Action onPress)
	{
		return ResultAdvanceButton.Build((RectTransform)_pageRoot.transform, Layout(armDelay), terminal, onPress);
	}

	private string LabelText()
	{
		var label = _pageRoot.GetComponentInChildren<TextMeshProUGUI>(true);
		return label != null ? label.text : null;
	}

	[Test]
	public void NonTerminalBattle_ReadsContinue()
	{
		_button = Build(false, 0f, null);
		Assert.IsNotNull(_button);
		Assert.AreEqual("继续", LabelText());
	}

	[Test]
	public void TerminalBattle_ReadsViewSettlement()
	{
		_button = Build(true, 0f, null);
		Assert.AreEqual("查看结算", LabelText());
	}

	[Test]
	public void Press_InvokesTheCallback_WhenArmed()
	{
		int presses = 0;
		_button = Build(false, 0f, () => presses++);
		Assert.IsTrue(_button.IsArmed);
		_button.Press();
		Assert.AreEqual(1, presses);
	}

	[Test]
	public void Press_IsIgnored_BeforeTheArmDelay()
	{
		int presses = 0;
		_button = Build(false, 999f, () => presses++);
		Assert.IsFalse(_button.IsArmed);
		_button.Press();
		Assert.AreEqual(0, presses, "the click that ended the combat must not advance the page");
	}

	[Test]
	public void Clear_RemovesThePillFromThePage()
	{
		_button = Build(false, 0f, null);
		Assert.Greater(_pageRoot.transform.childCount, 0);
		_button.Clear();
		_button = null;
		Assert.AreEqual(0, _pageRoot.transform.childCount);
	}

	[Test]
	public void ButtonSitsUnderTheChartCard_AtTheBottomCentre()
	{
		_button = Build(false, 0f, null);
		var rect = (RectTransform)_pageRoot.transform.GetChild(0);
		Assert.AreEqual(0.5f, rect.anchorMin.x, 0.001f);
		Assert.AreEqual(0f, rect.anchorMin.y, 0.001f);
		Assert.AreEqual(0.5f, rect.pivot.x, 0.001f);
		Assert.AreEqual(0f, rect.pivot.y, 0.001f);
	}
}
