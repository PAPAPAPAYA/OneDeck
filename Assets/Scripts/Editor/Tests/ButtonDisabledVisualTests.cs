using System.Collections.Generic;
using System.Reflection;
using DG.Tweening;
using NUnit.Framework;
using TMPro;
using UnityEditor;
using UnityEngine;

/// <summary>
/// EditMode coverage for the unified disabled-button label rule
/// (RC-20270102-disabled-button-soft-label): a truly disabled button dims its face AND softens
/// its label to CardTextSoft, and re-enabling restores the exact pre-disable baseline
/// (PaletteTint slot or raw color). Only production paths are exercised: CreateWorldButton,
/// RerollButton.prefab, PauseMenu.EnsureCreated wiring, ShopSectionPanels.RefreshRerollState,
/// ResultPillButton.Create and ResultAdvanceButton.Build. SetInputSuppressed must stay
/// visually untouched (mask/lock language, not the disable language).
/// </summary>
public class ButtonDisabledVisualTests
{
	private const string RerollPrefabPath = "Assets/Prefabs/ShopHud/RerollButton.prefab";
	private const string WorldButtonPrefabPath = "Assets/Prefabs/ShopHud/Tpl_WorldButton.prefab";
	private const string ShopPoolPath = "Assets/SORefs/ShopRefs/ShopPoolRef.asset";

	private readonly List<GameObject> _temp = new List<GameObject>();
	private readonly List<ResultPillButton> _pills = new List<ResultPillButton>();
	private ShopManager _previousShop;
	private PauseMenu _menu;

	[SetUp]
	public void SetUp()
	{
		GamePause.ResetForTests();
		_previousShop = ShopManager.me;
		GameObject shopGo = new GameObject("__DisabledVisualTestsShop");
		_temp.Add(shopGo);
		ShopManager shop = shopGo.AddComponent<ShopManager>();
		shop.shopPoolRef = AssetDatabase.LoadAssetAtPath<DeckSO>(ShopPoolPath);
		Assert.IsNotNull(shop.shopPoolRef, "the production shop pool asset is required");
		ShopManager.me = shop;
		_menu = PauseMenu.EnsureCreated();
		PauseMenu.QuitHandlerOverrideForTests = () => { };
	}

	[TearDown]
	public void TearDown()
	{
		PauseMenu.QuitHandlerOverrideForTests = null;
		foreach (ResultPillButton pill in _pills)
		{
			if (pill?.root == null) continue;
			if (pill.face != null) DOTween.Kill(pill.face.transform, false);
			Object.DestroyImmediate(pill.root);
		}
		_pills.Clear();
		for (int i = _temp.Count - 1; i >= 0; i--)
		{
			if (_temp[i] != null) Object.DestroyImmediate(_temp[i]);
		}
		_temp.Clear();
		if (_menu != null) _menu.ReleaseSubscriptions();
		if (_menu != null) Object.DestroyImmediate(_menu.gameObject);
		_menu = null;
		ShopManager.me = _previousShop;
		GamePause.ResetForTests();
	}

	[Test]
	public void PhysButton_RuntimeLabel_DisableSoftensFaceAndLabel_EnableRestoresBaseline()
	{
		PhysButton button = CreateRuntimeWorldButton(out TextMeshPro label);
		Color baselineLabel = GameColorPalette.OwnerTextColor;
		Assert.AreEqual(baselineLabel, label.color, "CreateWorldButton labels start on OwnerText");
		Assert.AreEqual(GameColorPalette.ButtonFaceColor, FaceColorOf(button));

		button.SetDisabled(true);
		Assert.IsTrue(button.IsDisabled);
		Assert.AreEqual(GameColorPalette.CardFaceDimColor, FaceColorOf(button));
		Assert.AreEqual(GameColorPalette.CardTextSoftColor, label.color);

		// Same-state repeats are no-ops and must not drift the soft look.
		button.SetDisabled(true);
		Assert.AreEqual(GameColorPalette.CardTextSoftColor, label.color);

		button.SetDisabled(false);
		Assert.IsFalse(button.IsDisabled);
		Assert.AreEqual(baselineLabel, label.color, "re-enable restores the captured baseline color");
		Assert.AreEqual(GameColorPalette.ButtonFaceColor, FaceColorOf(button));

		// A second cycle re-captures instead of replaying a stale baseline.
		button.SetDisabled(true);
		Assert.AreEqual(GameColorPalette.CardTextSoftColor, label.color);
		button.SetDisabled(false);
		Assert.AreEqual(baselineLabel, label.color);
	}

	[Test]
	public void PhysButton_RuntimeLabel_HoverMidDisable_RestoresBaselineTextAndSoftens()
	{
		PhysButton button = CreateRuntimeWorldButton(out TextMeshPro label);
		FieldInfo blockCountField = typeof(ShopInputGate).GetField("_blockCount", BindingFlags.Static | BindingFlags.NonPublic);
		int savedBlocks = blockCountField != null ? (int)blockCountField.GetValue(null) : 0;
		try
		{
			if (blockCountField != null) blockCountField.SetValue(null, 0);
			button.hoverText = "鎮仠鏂囨";
			InvokePrivate(button, "UpdateHoverTextState");
			InvokePrivate(button, "PointerEnterCommon");
			Assert.IsTrue(button.IsPointerOver);
			Assert.AreEqual("鎮仠鏂囨", label.text);

			button.SetDisabled(true);
			Assert.AreEqual("閲嶆幏 $0", label.text, "disabling mid-hover restores the baseline text");
			Assert.AreEqual(GameColorPalette.CardTextSoftColor, label.color);
			button.SetDisabled(false);
			Assert.AreEqual(GameColorPalette.OwnerTextColor, label.color, "re-enable restores the baseline color");
		}
		finally
		{
			if (blockCountField != null) blockCountField.SetValue(null, savedBlocks);
		}
	}

	[Test]
	public void PhysButton_PrefabTintedLabel_SlotFlipsAndRestoresLivePaletteColor()
	{
		GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(RerollPrefabPath);
		Assert.IsNotNull(prefab, "RerollButton.prefab must load");
		GameObject host = new GameObject("__DisabledVisualPrefabHost");
		_temp.Add(host);
		GameObject go = Object.Instantiate(prefab, host.transform);
		PhysButton button = go.GetComponent<PhysButton>();
		Assert.IsNotNull(button, "RerollButton.prefab carries a PhysButton");
		TextMeshPro label = go.GetComponentInChildren<TextMeshPro>(true);
		Assert.IsNotNull(label, "prefab instance carries the TMP label");
		PaletteTint labelTint = label.GetComponent<PaletteTint>();
		Assert.IsNotNull(labelTint, "prefab label carries a PaletteTint for this test");
		Assert.AreEqual(PaletteTint.Slot.OwnerText, labelTint.slot, "prefab label baseline slot is OwnerText");

		button.SetDisabled(true);
		Assert.AreEqual(PaletteTint.Slot.CardTextSoft, labelTint.slot);
		Assert.AreEqual(GameColorPalette.CardTextSoftColor, label.color);
		Assert.AreEqual(GameColorPalette.CardFaceDimColor, FaceColorOf(button));

		// Palette hot-change between disable and enable: the restore must resolve the LIVE
		// OwnerText value through PaletteTint.Apply, not replay a stale capture.
		ColorSO original = GameColorPalette.Me.ownerTextColor;
		Assert.IsNotNull(original, "palette ownerTextColor must be wired");
		ColorSO swapped = ScriptableObject.CreateInstance<ColorSO>();
		swapped.value = new Color(0.85f, 0.15f, 0.3f, 1f);
		GameColorPalette.Me.ownerTextColor = swapped;
		try
		{
			button.SetDisabled(false);
			Assert.AreEqual(PaletteTint.Slot.OwnerText, labelTint.slot);
			Assert.AreEqual(swapped.value, label.color, "restore re-resolves the live palette value");
		}
		finally
		{
			GameColorPalette.Me.ownerTextColor = original;
			Object.DestroyImmediate(swapped);
		}
		// A palette field swap alone does not repaint labels; the hot-change path (Apply on the
		// restored slot) must resolve the wired OwnerText value again, not the soft value.
		labelTint.Apply();
		Assert.AreEqual(GameColorPalette.OwnerTextColor, label.color, "restored slot re-resolves the wired palette value");
	}

	[Test]
	public void ResultPillButton_DisableEnable_LabelAndFaceFollowUnifiedRule()
	{
		GameObject host = new GameObject("__DisabledVisualPillHost", typeof(RectTransform));
		_temp.Add(host);
		ResultPillButton pill = ResultPillButton.Create(host.transform, "缁х画", new Vector2(300f, 80f), null, null);
		Assert.IsNotNull(pill);
		_pills.Add(pill);
		pill.SetPressed(false);
		Assert.AreEqual(GameColorPalette.ResultChartInkColor, pill.label.color);
		Assert.AreEqual(GameColorPalette.ButtonFaceColor, pill.face.color);
		Assert.AreEqual(GameColorPalette.ButtonShadowColor, pill.shadow.color);

		pill.SetDisabled(true);
		Assert.IsTrue(pill.IsDisabled);
		Assert.IsFalse(pill.button.interactable);
		Assert.AreEqual(GameColorPalette.CardFaceDimColor, pill.face.color);
		Assert.AreEqual(GameColorPalette.CardTextSoftColor, pill.label.color);
		Assert.AreEqual(0f, pill.shadow.color.a, 0.0001f);

		// Same-state repeat stays a no-op (PauseMenu re-syncs availability every frame).
		pill.SetDisabled(true);
		Assert.AreEqual(GameColorPalette.CardTextSoftColor, pill.label.color);

		pill.SetDisabled(false);
		Assert.IsFalse(pill.IsDisabled);
		Assert.IsTrue(pill.button.interactable);
		Assert.AreEqual(GameColorPalette.ButtonFaceColor, pill.face.color);
		Assert.AreEqual(GameColorPalette.ResultChartInkColor, pill.label.color);
		Assert.AreEqual(GameColorPalette.ButtonShadowColor, pill.shadow.color);

		// Selected-then-disabled returns to the rest ink: selection does not survive a disable,
		// matching the SetPressed(false) semantics the enable branch always had.
		pill.SetPressed(true);
		Assert.AreEqual(GameColorPalette.StartCardTextColor, pill.label.color);
		pill.SetDisabled(true);
		Assert.AreEqual(GameColorPalette.CardTextSoftColor, pill.label.color);
		pill.SetDisabled(false);
		Assert.AreEqual(GameColorPalette.ResultChartInkColor, pill.label.color);
		Assert.AreEqual(GameColorPalette.ButtonFaceColor, pill.face.color);
	}

	[Test]
	public void PauseMenu_ConfirmExit_DisablesConfirmAndCancelWithSoftLabel()
	{
		_menu.Open();
		_menu.ExitButton.button.onClick.Invoke();
		Assert.IsTrue(_menu.IsExitConfirmationOpen);

		_menu.ConfirmExitButton.button.onClick.Invoke();

		Assert.IsTrue(_menu.ConfirmExitButton.IsDisabled, "confirm pill rides SetDisabled");
		Assert.IsTrue(_menu.CancelExitButton.IsDisabled, "cancel pill rides SetDisabled");
		Assert.IsFalse(_menu.ConfirmExitButton.button.interactable);
		Assert.IsFalse(_menu.CancelExitButton.button.interactable);
		Assert.AreEqual(GameColorPalette.CardTextSoftColor, _menu.ConfirmExitButton.label.color);
		Assert.AreEqual(GameColorPalette.CardTextSoftColor, _menu.CancelExitButton.label.color);
	}

	[Test]
	public void ResultAdvanceButton_DisabledUntilArmed_SoftensThenRestores()
	{
		GameObject host = new GameObject("__DisabledVisualAdvHost", typeof(RectTransform));
		_temp.Add(host);
		ResultStatsPanelLayoutV2 layout = new ResultStatsPanelLayoutV2();
		layout.advanceButtonArmDelay = 0.5f;
		ResultAdvanceButton advance = ResultAdvanceButton.Build((RectTransform)host.transform, layout, false, null);
		Assert.IsNotNull(advance);
		ResultPillButton pill = GetPrivateField<ResultPillButton>(advance, "_pill");
		Assert.IsNotNull(pill);
		try
		{
			Assert.IsTrue(pill.IsDisabled, "the arm delay starts the button disabled");
			Assert.AreEqual(GameColorPalette.CardTextSoftColor, pill.label.color);
			Assert.IsFalse(pill.button.interactable);

			SetPrivateField(advance, "_armAt", Time.unscaledTime - 1f);
			InvokePrivate(advance, "Update");
			Assert.IsFalse(pill.IsDisabled);
			Assert.AreEqual(GameColorPalette.ResultChartInkColor, pill.label.color);
			Assert.IsTrue(pill.button.interactable);

			GamePause.Open();
			InvokePrivate(advance, "Update");
			Assert.IsTrue(pill.IsDisabled, "GamePause blocking re-disables through SetDisabled");
			Assert.AreEqual(GameColorPalette.CardTextSoftColor, pill.label.color);

			GamePause.ResetForTests();
			InvokePrivate(advance, "Update");
			Assert.IsFalse(pill.IsDisabled);
			Assert.AreEqual(GameColorPalette.ResultChartInkColor, pill.label.color);
		}
		finally
		{
			if (pill.face != null) DOTween.Kill(pill.face.transform, false);
			advance.Clear();
		}
	}

	[Test]
	public void PhysButton_SetInputSuppressed_NeverChangesDisabledVisuals()
	{
		PhysButton button = CreateRuntimeWorldButton(out TextMeshPro label);
		button.SetInputSuppressed(true);
		Assert.IsFalse(button.IsDisabled, "suppression is not a disable");
		Assert.AreEqual(GameColorPalette.OwnerTextColor, label.color);
		Assert.AreEqual(GameColorPalette.ButtonFaceColor, FaceColorOf(button));
		button.SetInputSuppressed(false);
		Assert.AreEqual(GameColorPalette.OwnerTextColor, label.color);
		Assert.AreEqual(GameColorPalette.ButtonFaceColor, FaceColorOf(button));
	}

	[Test]
	public void ShopSectionPanels_RefreshRerollState_UsesUnifiedDisabledLabel()
	{
		GameObject panelsGo = new GameObject("__DisabledVisualPanels");
		_temp.Add(panelsGo);
		ShopSectionPanels panels = panelsGo.AddComponent<ShopSectionPanels>();
		PhysButton reroll = CreateRuntimeWorldButton(out TextMeshPro label);
		SetPrivateField(panels, "_rerollButton", reroll);
		SetPrivateField(panels, "_rerollLabel", label);
		SetPrivateField(panels, "_rerollRolling", true);

		InvokePrivate(panels, "RefreshRerollState");
		Assert.IsTrue(reroll.IsDisabled, "a rolling reroll locks the button through SetDisabled");
		Assert.AreEqual(GameColorPalette.CardTextSoftColor, label.color);

		SetPrivateField(panels, "_rerollRolling", false);
		InvokePrivate(panels, "RefreshRerollState");
		Assert.IsFalse(reroll.IsDisabled);
		Assert.AreEqual(GameColorPalette.OwnerTextColor, label.color);
	}

	private PhysButton CreateRuntimeWorldButton(out TextMeshPro label)
	{
		GameObject host = new GameObject("__DisabledVisualWorldButtonHost");
		_temp.Add(host);
		PhysButton button = ShopWorldWidgets.CreateWorldButton(host.transform, "ProbeButton", PrefabFont(),
			LoadRoundedCorner(), "閲嶆幏 $0", 5100f, 5100f, 2f, 0.6f, 5f, 0.075f, 0.1628f, out label);
		Assert.IsNotNull(button);
		Assert.IsNotNull(label);
		Assert.IsNull(label.GetComponent<PaletteTint>(), "runtime-created labels carry no PaletteTint");
		return button;
	}

	private static TMP_FontAsset PrefabFont()
	{
		GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(WorldButtonPrefabPath);
		Assert.IsNotNull(prefab, "Tpl_WorldButton.prefab must load");
		return prefab.transform.Find("Visual/Label").GetComponent<TMP_Text>().font;
	}

	private static Sprite LoadRoundedCorner()
	{
		foreach (UnityEngine.Object obj in AssetDatabase.LoadAllAssetsAtPath("Assets/Resources/Sprites/RoundedCorner.png"))
		{
			if (obj is Sprite s && s.name == "9-Sliced") return s;
		}
		Sprite fallback = AssetDatabase.LoadAssetAtPath<Sprite>("Assets/Resources/Sprites/RoundedCorner.png");
		Assert.IsNotNull(fallback, "RoundedCorner.png sprite missing");
		return fallback;
	}

	private static Color FaceColorOf(PhysButton button)
	{
		SpriteRenderer face = GetPrivateField<SpriteRenderer>(button, "_faceRenderer");
		Assert.IsNotNull(face, "PhysButton face renderer must exist");
		return face.color;
	}

	private static object InvokePrivate(object target, string method, params object[] args)
	{
		MethodInfo mi = target.GetType().GetMethod(method, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
		Assert.IsNotNull(mi, "missing method " + method);
		return mi.Invoke(target, args);
	}

	private static T GetPrivateField<T>(object target, string name)
	{
		FieldInfo fi = target.GetType().GetField(name, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
		Assert.IsNotNull(fi, "missing field " + name);
		return (T)fi.GetValue(target);
	}

	private static void SetPrivateField(object target, string name, object value)
	{
		FieldInfo fi = target.GetType().GetField(name, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
		Assert.IsNotNull(fi, "missing field " + name);
		fi.SetValue(target, value);
	}
}
