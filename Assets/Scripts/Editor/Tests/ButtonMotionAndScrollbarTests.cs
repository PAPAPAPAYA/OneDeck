using System.Collections.Generic;
using System.Reflection;
using DefaultNamespace;
using DefaultNamespace.Managers;
using DG.Tweening;
using NUnit.Framework;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

/// <summary>
/// EditMode coverage for the 2026-12-29 button motion unification (PhysButton, CompendiumWorldButton,
/// ResultPillButton), pause/result pill press-release animation, and compendium scrollbar track smooth scroll.
/// Uses production prefabs, PauseMenu wiring, CreateWorldButton and ResultPillButton.Create.
/// </summary>
public class ButtonMotionAndScrollbarTests
{
	private const string ShopPoolPath = "Assets/SORefs/ShopRefs/ShopPoolRef.asset";
	private const string CardPrefabPath = "Assets/Prefabs/UXPrototype/PhysicalCardParent.prefab";
	private const string ButtonPrefabPath = "Assets/Prefabs/ShopHud/RerollButton.prefab";
	private const string WorldButtonPrefabPath = "Assets/Prefabs/ShopHud/Tpl_WorldButton.prefab";

	private DeckSO _pool;
	private PauseMenu _menu;
	private GameObject _shopGo;
	private GameObject _cardPrefab;
	private GameObject _buttonPrefab;
	private ShopManager _previousShop;
	private readonly List<GameObject> _tempObjects = new List<GameObject>();
	private readonly List<ResultPillButton> _pills = new List<ResultPillButton>();

	[SetUp]
	public void SetUp()
	{
		CleanTooltipSingleton();
		CardTagTooltip.UnpinFor(null);
		CardTagTooltip.ClearCameraOverride();
		GamePause.ResetForTests();
		MetaProgressStore.ResetForTests();
		CompendiumUnlockNotice.ClearForTests();
		_previousShop = ShopManager.me;
		_pool = AssetDatabase.LoadAssetAtPath<DeckSO>(ShopPoolPath);
		Assert.IsNotNull(_pool, "The real production shop pool asset is required.");
		_cardPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(CardPrefabPath);
		_buttonPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(ButtonPrefabPath);
		Assert.IsNotNull(_cardPrefab);
		Assert.IsNotNull(_buttonPrefab);
		CompendiumPage.WorldCardPrefabOverrideForTests = _cardPrefab;
		CompendiumPage.WorldButtonPrefabOverrideForTests = _buttonPrefab;
		_shopGo = new GameObject("__ButtonMotionScrollbarTestsShop");
		_tempObjects.Add(_shopGo);
		var shop = _shopGo.AddComponent<ShopManager>();
		shop.shopPoolRef = _pool;
		ShopManager.me = shop;
		_menu = PauseMenu.EnsureCreated();
	}

	[TearDown]
	public void TearDown()
	{
		foreach (ResultPillButton pill in _pills)
		{
			if (pill?.root == null) continue;
			var faceRect = (RectTransform)pill.face.transform;
			if (faceRect != null) DOTween.Kill(faceRect, false);
			Object.DestroyImmediate(pill.root);
		}
		_pills.Clear();

		for (int i = _tempObjects.Count - 1; i >= 0; i--)
		{
			if (_tempObjects[i] != null) Object.DestroyImmediate(_tempObjects[i]);
		}
		_tempObjects.Clear();

		CardTagTooltip.UnpinFor(null);
		CardTagTooltip.ClearCameraOverride();
		CleanTooltipSingleton();
		if (_menu != null) _menu.ReleaseSubscriptions();
		if (_menu != null) Object.DestroyImmediate(_menu.gameObject);
		_menu = null;
		_shopGo = null;
		CompendiumPage.WorldCardPrefabOverrideForTests = null;
		CompendiumPage.WorldButtonPrefabOverrideForTests = null;
		ShopManager.me = _previousShop;
		PauseMenu.QuitHandlerOverrideForTests = null;
		GamePause.ResetForTests();
		MetaProgressStore.ResetForTests();
		CompendiumUnlockNotice.ClearForTests();
	}

	[Test]
	public void WorldButtonMotion_SharedConstantsAndDefaultFieldsMatchUnifiedSpec()
	{
		Assert.AreEqual(0.075f, PhysButton.SharedRestShadow, 0.00001f);
		Assert.AreEqual(0.075f, PhysButton.SharedHoverLift, 0.00001f);
		Assert.AreEqual(0.16f, PhysButton.SharedHoverDuration, 0.00001f);
		Assert.AreEqual(0.06f, PhysButton.SharedPressDuration, 0.00001f);
		Assert.AreEqual(2.2f, PhysButton.SharedHoverOvershoot, 0.00001f);

		GameObject bare = new GameObject("__BarePhysButtonDefaults");
		_tempObjects.Add(bare);
		PhysButton defaults = bare.AddComponent<PhysButton>();
		Assert.AreEqual(0.075f, defaults.restShadow, 0.00001f);
		Assert.AreEqual(0.075f, defaults.hoverLift, 0.00001f);
		Assert.AreEqual(0.16f, defaults.hoverDuration, 0.00001f);
		Assert.AreEqual(0.06f, defaults.pressDuration, 0.00001f);
		Assert.AreEqual(2.2f, defaults.hoverOvershoot, 0.00001f);
	}

	[Test]
	public void WorldButtonMotion_TemplateAndRerollPrefabsSerializeUnifiedTravel()
	{
		GameObject template = AssetDatabase.LoadAssetAtPath<GameObject>(WorldButtonPrefabPath);
		GameObject reroll = AssetDatabase.LoadAssetAtPath<GameObject>(ButtonPrefabPath);
		Assert.IsNotNull(template);
		Assert.IsNotNull(reroll);

		PhysButton templateButton = template.GetComponent<PhysButton>();
		Assert.IsNotNull(templateButton);
		Assert.AreEqual(0.075f, templateButton.restShadow, 0.00001f);
		Assert.AreEqual(0.075f, templateButton.hoverLift, 0.00001f);
		Assert.AreEqual(0.16f, templateButton.hoverDuration, 0.00001f);
		Assert.AreEqual(0.06f, templateButton.pressDuration, 0.00001f);
		Assert.AreEqual(2.2f, templateButton.hoverOvershoot, 0.00001f);
		Assert.AreEqual(0.075f, templateButton.denyShift, 0.00001f, "denyShift must remain untouched.");

		PhysButton rerollButton = reroll.GetComponent<PhysButton>();
		Assert.IsNotNull(rerollButton);
		Assert.AreEqual(0.075f, rerollButton.restShadow, 0.00001f);
		Assert.AreEqual(0.075f, rerollButton.hoverLift, 0.00001f);
	}

	[Test]
	public void CreateWorldButton_OverridesCallerRestShadowAndDropsFaceOntoShadow()
	{
		Assert.IsFalse(ShopInputGate.Blocked, "Precondition: shop input gate is open.");
		GameObject host = new GameObject("__CreateWorldButtonHost");
		_tempObjects.Add(host);

		GameObject template = AssetDatabase.LoadAssetAtPath<GameObject>(WorldButtonPrefabPath);
		Sprite sprite = template.transform.Find("Visual/Face").GetComponent<SpriteRenderer>().sprite;
		TMP_FontAsset font = Resources.Load<TMP_FontAsset>("Fonts & Materials/RobotoCondensed-Bold SDF");
		float[] callerValues = { 0.05f, 0.06f, 0.1085f };

		foreach (float callerRestShadow in callerValues)
		{
			TextMeshPro labelTmp;
			PhysButton button = ShopWorldWidgets.CreateWorldButton(host.transform, "Probe_" + callerRestShadow, font,
				sprite, "Probe", 0f, 0f, 1.6f, 0.6f, 3f, callerRestShadow, 0.075f, out labelTmp);
			try
			{
				Assert.AreEqual(0.075f, button.restShadow, 0.00001f, "Caller restShadow must be overridden by the shared value.");
				Assert.AreEqual(0.075f, button.hoverLift, 0.00001f);

				Transform visualGroup = button.transform.Find("Visual");
				Transform shadow = button.transform.Find("Shadow");
				Assert.IsNotNull(visualGroup);
				Assert.IsNotNull(shadow);
				Assert.AreEqual(0.075f, shadow.localPosition.x, 0.0001f);
				Assert.AreEqual(-0.075f, shadow.localPosition.y, 0.0001f);

				InvokePrivate(button, "OnMouseEnter");
				CompletePhysTween(button);
				Assert.Less(Vector2.Distance((Vector2)visualGroup.localPosition, new Vector2(-0.075f, 0.075f)), 0.0005f,
					"Hover lands on (-0.075, 0.075) for caller value " + callerRestShadow);

				InvokePrivate(button, "OnMouseDown");
				CompletePhysTween(button);
				SpriteRenderer faceRenderer = button.transform.Find("Visual/Face").GetComponent<SpriteRenderer>();
				Vector3 faceCenterLocal = button.transform.InverseTransformPoint(faceRenderer.bounds.center);
				Vector3 shadowCenterLocal = button.transform.InverseTransformPoint(shadow.GetComponent<SpriteRenderer>().bounds.center);
				Assert.AreEqual(shadowCenterLocal.x, faceCenterLocal.x, 0.0005f, "Pressed face center x equals shadow x.");
				Assert.AreEqual(shadowCenterLocal.y, faceCenterLocal.y, 0.0005f, "Pressed face center y equals shadow y.");

				InvokePrivate(button, "FinishPress", true);
				CompletePhysTween(button);
				Assert.Less(Vector2.Distance((Vector2)visualGroup.localPosition, new Vector2(-0.075f, 0.075f)), 0.0005f,
					"Release inside restores hover travel.");
			}
			finally
			{
				if (button != null) Object.DestroyImmediate(button.gameObject);
			}
		}
	}

	[Test]
	public void ResultPill_PressReleaseInsideUnselectedRestoresHoverWithoutChangingColorOrFiringClick()
	{
		int clicks = 0;
		ResultPillButton pill = NewPill("Alpha", () => clicks++);
		ResultPillHover relay = pill.root.GetComponent<ResultPillHover>();
		Assert.IsNotNull(relay);
		PointerEventData left = LeftPointerEvent();

		Vector2 faceRectMin = FaceRect(pill).offsetMin;
		Assert.AreEqual(new Vector2(-3f, 3f), faceRectMin);
		relay.OnPointerEnter(left);
		RequireLiftTween(pill).Complete();
		Assert.AreEqual(new Vector2(-5f, 5f), FaceRect(pill).offsetMin);
		Color hoverColor = pill.face.color;
		Assert.AreNotEqual(GameColorPalette.StartCardColor, hoverColor, "Unselected hover is not selection gold.");

		relay.OnPointerDown(left);
		Assert.IsTrue(pill.IsPointerPressing);
		Assert.AreEqual(Vector2.zero, pill.LastLiftTarget);
		Assert.AreEqual(PhysButton.SharedPressDuration, RequireLiftTween(pill).Duration(), 0.0001f);
		Assert.AreEqual(hoverColor, pill.face.color, "Press displacement does not repaint selection gold.");
		RequireLiftTween(pill).Complete();
		Assert.AreEqual(Vector2.zero, FaceRect(pill).offsetMin, "Pressed face drops flat into the shadow slot.");
		Assert.AreEqual(Vector2.zero, FaceRect(pill).offsetMax);

		// Hover callbacks while pressed must not override the press pose.
		pill.HandleHover(true);
		Assert.AreEqual(Vector2.zero, pill.LastLiftTarget);
		Assert.AreEqual(0, clicks, "Pointer handlers never invoke Button.onClick directly.");

		relay.OnPointerUp(left);
		Assert.IsFalse(pill.IsPointerPressing);
		Assert.AreEqual(new Vector2(-5f, 5f), pill.LastLiftTarget);
		RequireLiftTween(pill).Complete();
		Assert.AreEqual(new Vector2(-5f, 5f), FaceRect(pill).offsetMin);

		relay.OnPointerExit(left);
		RequireLiftTween(pill).Complete();
		Assert.AreEqual(new Vector2(-3f, 3f), FaceRect(pill).offsetMin);
		Assert.AreEqual(GameColorPalette.ButtonFaceColor, pill.face.color);
	}

	[Test]
	public void ResultPill_DragOutCancelsPressDragBackRepressesAndReleaseOutsideReturnsRest()
	{
		int clicks = 0;
		ResultPillButton pill = NewPill("Beta", () => clicks++);
		ResultPillHover relay = pill.root.GetComponent<ResultPillHover>();
		PointerEventData left = LeftPointerEvent();
		PointerEventData right = new PointerEventData(null) { button = PointerEventData.InputButton.Right };

		relay.OnPointerEnter(left);
		relay.OnPointerDown(left);
		RequireLiftTween(pill).Complete();
		Assert.AreEqual(Vector2.zero, FaceRect(pill).offsetMin);

		// Drag out while held cancels press pose back to rest (non-gold) without ending held state in relay.
		relay.OnPointerExit(left);
		RequireLiftTween(pill).Complete();
		Assert.AreEqual(new Vector2(-3f, 3f), FaceRect(pill).offsetMin);
		Assert.AreEqual(GameColorPalette.ButtonFaceColor, pill.face.color);
		Assert.IsFalse(pill.IsPointerPressing);

		// Drag back in while still held re-applies the press pose.
		relay.OnPointerEnter(left);
		Assert.IsTrue(pill.IsPointerPressing, "Re-entering while held re-presses.");
		RequireLiftTween(pill).Complete();
		Assert.AreEqual(Vector2.zero, FaceRect(pill).offsetMin);

		// Drag out again and release outside stays at rest and never fires click.
		relay.OnPointerExit(left);
		relay.OnPointerUp(left);
		RequireLiftTween(pill).Complete();
		Assert.IsFalse(pill.IsPointerPressing);
		Assert.AreEqual(new Vector2(-3f, 3f), FaceRect(pill).offsetMin);
		Assert.AreEqual(0, clicks);

		// Non-left clicks do not start press feedback.
		relay.OnPointerDown(right);
		Assert.IsFalse(pill.IsPointerPressing);
		Assert.AreEqual(new Vector2(-3f, 3f), FaceRect(pill).offsetMin);
	}

	[Test]
	public void ResultPill_SelectedAndDisabledStatesInteractWithPressPerContract()
	{
		ResultPillButton pill = NewPill("Gamma", null);
		ResultPillHover relay = pill.root.GetComponent<ResultPillHover>();
		PointerEventData left = LeftPointerEvent();

		pill.SetPressed(true);
		Assert.AreEqual(GameColorPalette.StartCardColor, pill.face.color);
		Assert.AreEqual(new Vector2(-3f, 3f), FaceRect(pill).offsetMin);

		// Selected pill also plays press displacement while keeping its gold face.
		relay.OnPointerEnter(left);
		relay.OnPointerDown(left);
		Assert.IsTrue(pill.IsPointerPressing);
		RequireLiftTween(pill).Complete();
		Assert.AreEqual(Vector2.zero, FaceRect(pill).offsetMin);
		Assert.AreEqual(GameColorPalette.StartCardColor, pill.face.color, "Selected press keeps the gold face.");

		// Releasing outside before click restoration still restores the selected rest pose, and SetPressed is immediate.
		relay.OnPointerExit(left);
		relay.OnPointerUp(left);
		RequireLiftTween(pill).Complete();
		Assert.AreEqual(new Vector2(-3f, 3f), FaceRect(pill).offsetMin);
		Assert.AreEqual(GameColorPalette.StartCardColor, pill.face.color);

		pill.SetPressed(false);
		relay.OnPointerEnter(left);
		relay.OnPointerDown(left);
		RequireLiftTween(pill).Complete();
		Assert.AreEqual(Vector2.zero, FaceRect(pill).offsetMin);
		relay.OnPointerUp(left);
		// uGUI click -> PauseMenu.SyncSpeedControls -> SetPressed(true) snaps to rest immediately with no active tween.
		pill.SetPressed(true);
		Assert.AreEqual(new Vector2(-3f, 3f), FaceRect(pill).offsetMin);
		Assert.AreEqual(GameColorPalette.StartCardColor, pill.face.color);
		Assert.IsNull(GetLiftTween(pill), "Non-animated SetPressed clears _liftTween so no tween keeps running.");

		pill.SetPressed(false);
		pill.SetDisabled(true);
		Vector2 disabledOffset = FaceRect(pill).offsetMin;
		Assert.AreEqual(GameColorPalette.CardFaceDimColor, pill.face.color);
		relay.OnPointerDown(left);
		Assert.IsFalse(pill.IsPointerPressing, "Disabled pill ignores pointer down.");
		pill.HandlePointerPress();
		Assert.AreEqual(disabledOffset, FaceRect(pill).offsetMin);
		Assert.AreEqual(GameColorPalette.CardFaceDimColor, pill.face.color);

		pill.SetDisabled(false);
		Assert.AreEqual(new Vector2(-3f, 3f), FaceRect(pill).offsetMin);
		Assert.AreEqual(GameColorPalette.ButtonFaceColor, pill.face.color);
	}

	[Test]
	public void ResultPillHover_HoverOnlySubscriberBehavesExactlyAsBefore()
	{
		GameObject go = new GameObject("__LegendHoverOnly", typeof(RectTransform), typeof(Image));
		_tempObjects.Add(go);
		ResultPillHover relay = go.AddComponent<ResultPillHover>();
		var seen = new List<bool>();
		relay.onHover = h => seen.Add(h);

		PointerEventData left = LeftPointerEvent();
		relay.OnPointerEnter(left);
		relay.OnPointerDown(left);
		relay.OnPointerExit(left);
		relay.OnPointerUp(left);
		CollectionAssert.AreEqual(new[] { true, false }, seen);

		go.SetActive(false);
		CollectionAssert.AreEqual(new[] { true, false }, seen, "Hover-only subscribers see no OnDisable synthetic hover callback.");
	}

	[Test]
	public void CompendiumScrollbar_TrackClickReleaseSmoothlyReachesClickedPositionWithoutTeleport()
	{
		CompendiumPage page = OpenCompendiumViaPause();
		Assert.Greater(page.MaxScroll, 2f);
		float trackBottom = page.ViewportBottom + 0.05f;

		page.ScrollTo(0f);
		float clickY = trackBottom + 1.1f;
		Vector2 trackClick = new Vector2(page.ScrollBarX - 0.1f, clickY);
		Assert.IsTrue(page.IsScrollbarHit(trackClick));

		Assert.IsTrue(page.BeginScrollbarDragAt(trackClick));
		Assert.IsTrue(page.IsScrollbarTrackScrolling);
		Assert.AreEqual(0f, page.ScrollOffset, 0.0005f, "Track press starts tween without teleporting.");

		// Partial progress check via real tween playhead: offset moves partway, not instantly.
		Tween trackTween = GetTrackTween(page);
		Assert.IsNotNull(trackTween);
		trackTween.Goto(page.ScrollbarTrackSmoothDurationSeconds * 0.25f, false);
		float midOffset = page.ScrollOffset;
		Assert.Greater(midOffset, 0f);
		Vector3 midHandleLocal = page.transform.InverseTransformPoint(page.ScrollHandle.position);
		Assert.Greater(Mathf.Abs(midHandleLocal.y - clickY), 0.01f, "Partway through the tween handle has not teleported to click y.");

		// Release after holding without drag: tween continues and lands on target.
		page.EndScrollbarDrag();
		Assert.IsFalse(page.IsDraggingScrollBar);
		Assert.IsTrue(page.IsScrollbarTrackScrolling);
		page.CompleteTrackScrollForTests();
		Assert.IsFalse(page.IsScrollbarTrackScrolling);
		Vector3 endHandleLocal = page.transform.InverseTransformPoint(page.ScrollHandle.position);
		Assert.AreEqual(clickY, endHandleLocal.y, 0.001f, "Handle center lands on the clicked track y.");
		Assert.Greater(page.ScrollOffset, midOffset);

		// Clicking the track ABOVE a bottomed-out handle scrolls back up smoothly.
		page.ScrollTo(page.MaxScroll);
		float upperClickY = page.ViewportTop - 0.05f - 0.8f;
		Vector2 upperClick = new Vector2(page.ScrollBarX + 0.1f, upperClickY);
		// Pick a y clearly outside the handle at MaxScroll (handle sits near bottom at MaxScroll).
		Assert.Greater(upperClickY, page.transform.InverseTransformPoint(page.ScrollHandle.position).y + page.ScrollHandleHeight);
		float offsetAtBottom = page.ScrollOffset;
		Assert.IsTrue(page.BeginScrollbarDragAt(upperClick));
		Assert.IsTrue(page.IsScrollbarTrackScrolling);
		Assert.AreEqual(offsetAtBottom, page.ScrollOffset, 0.0005f);
		page.EndScrollbarDrag();
		page.CompleteTrackScrollForTests();
		Assert.Less(page.ScrollOffset, offsetAtBottom);
		Vector3 upperHandleLocal = page.transform.InverseTransformPoint(page.ScrollHandle.position);
		Assert.AreEqual(upperClickY, upperHandleLocal.y, 0.001f);
	}

	[Test]
	public void CompendiumScrollbar_DragGrabHandleFilterFocusAndCloseCancelTrackTween()
	{
		CompendiumPage page = OpenCompendiumViaPause();
		float trackBottom = page.ViewportBottom + 0.05f;
		float clickY = trackBottom + 1.2f;
		Vector2 trackClick = new Vector2(page.ScrollBarX - 0.1f, clickY);

		// 1. Wheel / ScrollBy interrupts track tween immediately.
		page.ScrollTo(0f);
		Assert.IsTrue(page.BeginScrollbarDragAt(trackClick));
		Assert.IsTrue(page.IsScrollbarTrackScrolling);
		page.ScrollBy(0.4f);
		Assert.IsFalse(page.IsScrollbarTrackScrolling, "Wheel/ScrollBy must kill the track tween.");
		Assert.AreEqual(0.4f, page.ScrollOffset, 0.0005f);
		page.EndScrollbarDrag();

		// 2. Grabbing handle mid-tween kills the tween and keeps handle offset on 1:1 drag.
		page.ScrollTo(0f);
		Assert.IsTrue(page.BeginScrollbarDragAt(trackClick));
		page.EndScrollbarDrag();
		Assert.IsTrue(page.IsScrollbarTrackScrolling);
		float handleCenterY = page.transform.InverseTransformPoint(page.ScrollHandle.position).y;
		Vector2 grabPoint = new Vector2(page.ScrollBarX, handleCenterY + 0.05f);
		Assert.IsTrue(page.BeginScrollbarDragAt(grabPoint));
		Assert.IsFalse(page.IsScrollbarTrackScrolling, "Grabbing the handle must kill an in-flight track tween.");
		page.UpdateScrollbarDragAt(grabPoint);
		Assert.AreEqual(0f, page.ScrollOffset, 0.001f, "Handle grab keeps grab offset without jumping.");
		page.EndScrollbarDrag();

		// 3. SelectFilter kills track tween and resets to top.
		Assert.IsTrue(page.BeginScrollbarDragAt(trackClick));
		Assert.IsTrue(page.IsScrollbarTrackScrolling);
		page.SelectFilter(EnumStorage.Tag.Bury);
		Assert.IsFalse(page.IsScrollbarTrackScrolling);
		Assert.AreEqual(0f, page.ScrollOffset, 0.001f);
		page.SelectFilter(EnumStorage.Tag.None);

		// 4. Starting focus kills a released track tween; clicking scrollbar during focus only unfocuses without scrolling/tweening.
		page.ScrollTo(0f);
		Assert.IsTrue(page.BeginScrollbarDragAt(trackClick));
		page.EndScrollbarDrag();
		Assert.IsTrue(page.IsScrollbarTrackScrolling);
		CompendiumCardView card = FirstVisibleUnlockedCardAwayFromBar(page);
		Vector3 cardPos = card.transform.position;
		page.HandlePrimaryClickAt(new Vector2(cardPos.x, cardPos.y));
		Assert.IsTrue(page.IsPreviewOpen, "Clicking an unlocked card starts focus.");
		Assert.IsFalse(page.IsScrollbarTrackScrolling, "Starting focus kills track tween.");
		float focusScroll = page.ScrollOffset;
		page.HandlePrimaryClickAt(new Vector2(page.ScrollBarX, clickY));
		Assert.IsFalse(page.IsPreviewOpen);
		Assert.IsFalse(page.IsScrollbarTrackScrolling);
		Assert.AreEqual(focusScroll, page.ScrollOffset, 0.0001f);

		// 5. OnDisable kills track tween (invoke directly: EditMode rigs may sit under inactive parents where SetActive skips lifecycle).
		Assert.IsTrue(page.BeginScrollbarDragAt(trackClick));
		Assert.IsTrue(page.IsScrollbarTrackScrolling);
		InvokePrivate(page, "OnDisable");
		Assert.IsFalse(page.IsScrollbarTrackScrolling);
		Assert.IsNull(GetTrackTween(page));

		// 6. Close kills track tween.
		page.EndScrollbarDrag();
		page.ScrollTo(0f);
		Assert.IsTrue(page.BeginScrollbarDragAt(trackClick));
		Assert.IsTrue(page.IsScrollbarTrackScrolling);
		page.Close();
		Assert.IsFalse(page.IsScrollbarTrackScrolling);
		Assert.IsNull(GetTrackTween(page));
		Assert.IsFalse(page.IsDraggingScrollBar);
	}

	private CompendiumPage OpenCompendiumViaPause()
	{
		_menu.Open();
		Assert.IsTrue(GamePause.IsOpen);
		_menu.CompendiumButton.button.onClick.Invoke();
		Assert.IsTrue(_menu.IsCompendiumOpen);
		CompendiumPage page = _menu.CompendiumPage;
		page.AdvanceRevealForTests(10000f);
		Assert.IsFalse(page.IsRevealing);
		return page;
	}

	private static CompendiumCardView FirstVisibleUnlockedCardAwayFromBar(CompendiumPage page)
	{
		foreach (CompendiumCardView view in page.Views)
		{
			if (!view.gameObject.activeSelf || !view.Entry.IsUnlocked) continue;
			Vector3 p = view.transform.position;
			if (p.y < page.ViewportTop - 0.5f && p.y > page.ViewportBottom + 0.5f && Mathf.Abs(p.x - page.ScrollBarX) > 1.5f)
			{
				return view;
			}
		}
		Assert.Fail("Expected at least one visible unlocked card away from the scrollbar.");
		return null;
	}

	private ResultPillButton NewPill(string text, System.Action onClick)
	{
		Transform parent = _menu != null ? _menu.transform : null;
		ResultPillButton pill = ResultPillButton.Create(parent, text, new Vector2(120f, 40f), null, onClick);
		_pills.Add(pill);
		return pill;
	}

	private static PointerEventData LeftPointerEvent()
	{
		return new PointerEventData(null) { button = PointerEventData.InputButton.Left };
	}

	private static RectTransform FaceRect(ResultPillButton pill)
	{
		return (RectTransform)pill.face.transform;
	}

	private static Tween RequireLiftTween(ResultPillButton pill)
	{
		Tween tween = GetLiftTween(pill);
		Assert.IsNotNull(tween, "Expected _liftTween to hold the latest lift tween.");
		return tween;
	}

	private static Tween GetLiftTween(ResultPillButton pill)
	{
		FieldInfo field = typeof(ResultPillButton).GetField("_liftTween", BindingFlags.Instance | BindingFlags.NonPublic);
		Assert.IsNotNull(field, "ResultPillButton._liftTween field must exist.");
		return field.GetValue(pill) as Tween;
	}

	private static Tween GetTrackTween(CompendiumPage page)
	{
		FieldInfo field = typeof(CompendiumPage).GetField("_trackScrollTween", BindingFlags.Instance | BindingFlags.NonPublic);
		Assert.IsNotNull(field, "CompendiumPage._trackScrollTween field must exist.");
		return field.GetValue(page) as Tween;
	}

	private static void CompletePhysTween(PhysButton button)
	{
		FieldInfo field = typeof(PhysButton).GetField("_moveTween", BindingFlags.Instance | BindingFlags.NonPublic);
		Assert.IsNotNull(field);
		Tween tween = field.GetValue(button) as Tween;
		Assert.IsNotNull(tween, "Expected PhysButton._moveTween to be active.");
		if (tween.IsActive()) tween.Complete();
	}

	private static void InvokePrivate(object target, string methodName, params object[] args)
	{
		MethodInfo method = target.GetType().GetMethod(methodName, BindingFlags.Instance | BindingFlags.NonPublic);
		Assert.IsNotNull(method, "Missing private method " + methodName);
		method.Invoke(target, args);
	}

	private static void CleanTooltipSingleton()
	{
		FieldInfo field = typeof(CardTagTooltip).GetField("_instance", BindingFlags.NonPublic | BindingFlags.Static);
		var instance = field != null ? field.GetValue(null) as CardTagTooltip : null;
		if (instance != null) Object.DestroyImmediate(instance.gameObject);
	}
}
