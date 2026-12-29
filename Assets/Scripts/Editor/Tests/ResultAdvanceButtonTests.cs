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
	public void ButtonSitsInsideHeroBand_AtBottomLeft()
	{
		var heroGo = new GameObject("HeroBand", typeof(RectTransform));
		heroGo.transform.SetParent(_pageRoot.transform, false);
		var heroRect = (RectTransform)heroGo.transform;
		var layout = new ResultStatsPanelLayoutV2();
		float pageH = layout.referenceResolution.y;
		heroRect.sizeDelta = new Vector2(0.72f * pageH, 0.24f * pageH); // 777.6 x 259.2 at 1080p

		_button = ResultAdvanceButton.Build(heroRect, layout, false, null);
		Assert.IsNotNull(_button);
		Assert.IsNull(ResultAdvanceButton.Build(null, layout, false, null), "null hero band must not fall back to another root");

		var rect = heroRect.Find("Pill_继续") as RectTransform;
		Assert.IsNotNull(rect, "button pill is parented directly under HeroBand");
		Assert.AreEqual(Vector2.zero, rect.anchorMin);
		Assert.AreEqual(Vector2.zero, rect.anchorMax);
		Assert.AreEqual(Vector2.zero, rect.pivot);
		Assert.AreEqual(24f, rect.anchoredPosition.x, 0.01f);
		Assert.AreEqual(18f, rect.anchoredPosition.y, 0.01f);
		Assert.LessOrEqual(rect.anchoredPosition.x + rect.sizeDelta.x, 196f,
			"right edge must clear the 0 tick label (~x=199) and HP line start (x=214)");
		Assert.LessOrEqual(rect.anchoredPosition.y + rect.sizeDelta.y, 80f,
			"top edge must stay below the 64pt outcome glyph (visual bottom ~y=90)");
		Assert.AreEqual(layout.advanceButtonHeightFraction * pageH, rect.sizeDelta.y, 0.01f);
	}
}
