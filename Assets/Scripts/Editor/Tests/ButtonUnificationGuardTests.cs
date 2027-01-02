using System;
using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

/// <summary>
/// EditMode guards for the unified button contract: Geometry E label alignment
/// (Center X | Geometry Y) centered on the rest Face, P=0.12 world hit padding with
/// midpoint-tangent neighbour retreat that never shrinks inside the rest face, and
/// the code-only button families (CompendiumWorldButton, ResultPillButton,
/// UsernameRegistrationPanel) plus the PhysButton hoverText restore.
/// </summary>
public class ButtonUnificationGuardTests
{
	private const string PrefabDir = "Assets/Prefabs/ShopHud/";
	private const float Eps = 0.001f;

	private static T InvokePrivate<T>(object target, string method, params object[] args)
	{
		MethodInfo mi = target.GetType().GetMethod(method, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
		Assert.IsNotNull(mi, "missing method " + method);
		return (T)mi.Invoke(target, args);
	}

	private static void InvokePrivate(object target, string method, params object[] args)
	{
		MethodInfo mi = target.GetType().GetMethod(method, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
		Assert.IsNotNull(mi, "missing method " + method);
		mi.Invoke(target, args);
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

	private static TMP_FontAsset PrefabFont()
	{
		GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabDir + "Tpl_WorldButton.prefab");
		return prefab.transform.Find("Visual/Label").GetComponent<TMP_Text>().font;
	}

	private static Rect ColliderWorldRect(GameObject root, BoxCollider2D col)
	{
		return ButtonHitArea.ToWorldRect(root.transform.position, root.transform.lossyScale, col.offset, col.size);
	}

	private static void AssertLabelOnFace(GameObject root, float expectedFontSize, Vector2 expectedSizeDelta, string context)
	{
		Transform face = root.transform.Find("Visual/Face");
		Transform labelT = root.transform.Find("Visual/Label");
		Assert.IsNotNull(face, context + " missing Visual/Face");
		Assert.IsNotNull(labelT, context + " missing Visual/Label");
		TMP_Text label = labelT.GetComponent<TMP_Text>();
		Assert.IsNotNull(label, context + " Label needs TMP_Text");
		Assert.AreEqual(HorizontalAlignmentOptions.Center, label.horizontalAlignment, context + " horizontal");
		Assert.AreEqual(VerticalAlignmentOptions.Geometry, label.verticalAlignment, context + " vertical Geometry E");
		Assert.AreEqual(expectedFontSize, label.fontSize, 0.01f, context + " fontSize must stay unchanged");

		RectTransform lrt = label.rectTransform;
		Vector3 faceInLabelParent = lrt.parent.InverseTransformPoint(face.position);
		Vector3 labelCenterWorld = lrt.TransformPoint(lrt.rect.center);
		Vector3 labelCenterInParent = lrt.parent.InverseTransformPoint(labelCenterWorld);
		Assert.AreEqual(faceInLabelParent.x, labelCenterInParent.x, Eps, context + " label rect center X on Face center");
		Assert.AreEqual(faceInLabelParent.y, labelCenterInParent.y, Eps, context + " label rect center Y on Face center");
		Assert.AreEqual(expectedSizeDelta.x, lrt.sizeDelta.x, 0.01f, context + " sizeDelta.x unchanged");
		Assert.AreEqual(expectedSizeDelta.y, lrt.sizeDelta.y, 0.01f, context + " sizeDelta.y unchanged");
	}

	[Test]
	public void ButtonHitArea_PureGeometry_PaddingResolutionAndColliderConversion()
	{
		Assert.AreEqual(0.12f, ButtonHitArea.HitPadWorld, 1e-6f);
		Rect desired = ButtonHitArea.ComputeDesiredWorldRect(new Vector2(3f, -2f), new Vector2(2f, 1f), ButtonHitArea.HitPadWorld);
		Assert.AreEqual(2.24f, desired.width, 1e-5f);
		Assert.AreEqual(1.24f, desired.height, 1e-5f);
		Assert.AreEqual(3f, desired.center.x, 1e-5f);
		Assert.AreEqual(-2f, desired.center.y, 1e-5f);

		var faceA = new Rect(-1f, -0.5f, 2f, 1f);
		var faceB = new Rect(1.05f, -0.5f, 2f, 1f);
		Rect idealA = ButtonHitArea.ComputeDesiredRect(faceA.center, faceA.size, 0.12f);
		Rect idealB = ButtonHitArea.ComputeDesiredRect(faceB.center, faceB.size, 0.12f);
		List<Rect> resolved = ButtonHitArea.ResolveNonOverlap(
			new List<Rect> { idealA, idealB },
			new List<Rect> { faceA, faceB },
			new List<bool> { true, true });
		Assert.LessOrEqual(resolved[0].xMax - resolved[1].xMin, ButtonHitArea.OverlapTolerance, "X hit rects must not overlap");
		Assert.AreEqual(resolved[0].xMax, resolved[1].xMin, 1e-4f, "tangent at midpoint of overlapping span");
		Assert.GreaterOrEqual(resolved[0].width + 1e-5f, faceA.width);
		Assert.GreaterOrEqual(resolved[1].width + 1e-5f, faceB.width);
		Assert.LessOrEqual(resolved[0].xMin, faceA.xMin + 1e-5f);
		Assert.GreaterOrEqual(resolved[1].xMax + 1e-5f, faceB.xMax);

		// Extreme overlap still never shrinks a hit rect inside its own face rect.
		List<Rect> coincident = ButtonHitArea.ResolveNonOverlap(
			new List<Rect> { new Rect(0f, 0f, 4f, 4f), new Rect(0f, 0f, 4f, 4f) },
			new List<Rect> { new Rect(0.5f, 0.5f, 3f, 3f), new Rect(0.5f, 0.5f, 3f, 3f) },
			null);
		Assert.GreaterOrEqual(coincident[0].width + 1e-5f, 3f);
		Assert.GreaterOrEqual(coincident[1].width + 1e-5f, 3f);
		Assert.GreaterOrEqual(coincident[0].height + 1e-5f, 3f);

		// Disabled neighbours do not force an active neighbour to retreat.
		List<Rect> withDisabled = ButtonHitArea.ResolveNonOverlap(
			new List<Rect> { idealA, idealB },
			new List<Rect> { faceA, faceB },
			new List<bool> { true, false });
		Assert.AreEqual(idealA.width, withDisabled[0].width, 1e-5f);

		// Non-uniform lossy scale conversion round-trips through ToWorldRect.
		Rect world = new Rect(10f, 20f, 6f, 2f);
		ButtonHitArea.ComputeLocalColliderFromWorldRect(world, new Vector3(8f, 19f, 0f), new Vector3(2f, 0.5f, 1f),
			out Vector2 off, out Vector2 size);
		Rect roundTrip = ButtonHitArea.ToWorldRect(new Vector3(8f, 19f, 0f), new Vector3(2f, 0.5f, 1f), off, size);
		Assert.AreEqual(world.center.x, roundTrip.center.x, 1e-4f);
		Assert.AreEqual(world.center.y, roundTrip.center.y, 1e-4f);
		Assert.AreEqual(world.width, roundTrip.width, 1e-4f);
		Assert.AreEqual(world.height, roundTrip.height, 1e-4f);

		// uGUI pad projection: 1080p scaleFactor=1 -> ~10.69 ref, scaleFactor 1.778 -> ~6.01 ref.
		Assert.AreEqual(10.693f, ButtonHitArea.ComputePillPadRef(1f, 1080f), 0.01f);
		Assert.AreEqual(6.013f, ButtonHitArea.ComputePillPadRef(1.778f, 1080f), 0.01f);
	}

	[Test]
	public void WorldButtonPrefabs_GeometryE_CenteredAndBakedP012Collider()
	{
		var cases = new (string path, float fontSize, Vector2 labelSize)[]
		{
			(PrefabDir + "Tpl_WorldButton.prefab", 5f, new Vector2(2.40f, 0.64f)),
			(PrefabDir + "RerollButton.prefab", 5f, new Vector2(1.55f, 0.52f)),
			(PrefabDir + "PriceButton.prefab", 5f, new Vector2(2.40f, 1.00f)),
			(PrefabDir + "ExitButton.prefab", 5.71f, new Vector2(2.59f, 0.75f)),
			(PrefabDir + "OptionsButton.prefab", 2.4f, new Vector2(0.52f, 0.64f)),
			(PrefabDir + "SelectButton.prefab", 5f, new Vector2(1.57f, 0.62f)),
		};

		foreach (var c in cases)
		{
			GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(c.path);
			Assert.IsNotNull(prefab, c.path);
			Transform face = prefab.transform.Find("Visual/Face");
			SpriteRenderer sr = face.GetComponent<SpriteRenderer>();
			Assert.AreEqual("RoundedCorner.png", System.IO.Path.GetFileName(AssetDatabase.GetAssetPath(sr.sprite)), c.path + " sprite asset unchanged");
			Assert.AreEqual(0.8f, face.localScale.x, 1e-4f, c.path + " Face localScale unchanged");

			AssertLabelOnFace(prefab, c.fontSize, c.labelSize, c.path);

			BoxCollider2D col = prefab.GetComponent<BoxCollider2D>();
			Rect colWorld = ColliderWorldRect(prefab, col);
			Vector3 facePos = face.position;
			Vector2 faceWorldSize = Vector2.Scale(sr.size, face.lossyScale);
			Rect faceWorldRect = new Rect(new Vector2(facePos.x, facePos.y) - new Vector2(Mathf.Abs(faceWorldSize.x), Mathf.Abs(faceWorldSize.y)) * 0.5f,
				new Vector2(Mathf.Abs(faceWorldSize.x), Mathf.Abs(faceWorldSize.y)));
			Assert.AreEqual(faceWorldSize.x + 0.24f, colWorld.width, Eps, c.path + " collider width = face + 2P");
			Assert.AreEqual(faceWorldSize.y + 0.24f, colWorld.height, Eps, c.path + " collider height = face + 2P");
			Assert.LessOrEqual(Mathf.Abs(colWorld.center.x - faceWorldRect.center.x), Eps, c.path + " collider centered on face X");
			Assert.LessOrEqual(Mathf.Abs(colWorld.center.y - faceWorldRect.center.y), Eps, c.path + " collider centered on face Y");
		}
	}

	[Test]
	public void ShopHudPageAndOpponentSelect_NestedButtons_AlignmentAndCollider()
	{
		GameObject hud = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabDir + "ShopHudPage.prefab");
		Assert.IsNotNull(hud);
		Transform exit = FindDeep(hud.transform, "ExitButton");
		Transform options = FindDeep(hud.transform, "OptionsButton");
		Assert.IsNotNull(exit);
		Assert.IsNotNull(options);
		AssertLabelOnFace(exit.gameObject, 10f, new Vector2(3.94f, 0.91f), "HUD Exit");
		AssertLabelOnFace(options.gameObject, 2.4f, new Vector2(0.52f, 0.64f), "HUD Options");
		Rect exitCol = ColliderWorldRect(exit.gameObject, exit.GetComponent<BoxCollider2D>());
		Assert.AreEqual(4.48f, exitCol.width, Eps);
		Assert.AreEqual(1.44f, exitCol.height, Eps);
		Rect optionsCol = ColliderWorldRect(options.gameObject, options.GetComponent<BoxCollider2D>());
		Assert.AreEqual(0.576f + 0.24f, optionsCol.width, Eps);
		Assert.AreEqual(0.512f + 0.24f, optionsCol.height, Eps);

		GameObject v2 = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabDir + "OpponentSelectPanel v2.prefab");
		Assert.IsNotNull(v2);
		Transform select = FindDeep(v2.transform, "SelectButton");
		Assert.IsNotNull(select);
		AssertLabelOnFace(select.gameObject, 10f, new Vector2(2.20f, 1.35f), "v2 Select");
		Rect selectCol = ColliderWorldRect(select.gameObject, select.GetComponent<BoxCollider2D>());
		Assert.AreEqual(4.24f, selectCol.width, Eps);
		Assert.AreEqual(1.52f, selectCol.height, Eps);
	}

	private static Transform FindDeep(Transform root, string name)
	{
		foreach (Transform t in root.GetComponentsInChildren<Transform>(true))
		{
			if (t.name == name) return t;
		}
		return null;
	}

	[Test]
	public void PhysButton_CreateWorldButton_ColliderPadRetreatAndHoverInvariance()
	{
		Sprite sprite = LoadRoundedCorner();
		Transform parent = new GameObject("PhysHitTestParent").transform;
		Vector3 farBase = new Vector3(5000f, 5000f, 0f);
			TMP_FontAsset font = PrefabFont();
			PhysButton left = ShopWorldWidgets.CreateWorldButton(parent, "Left", font, sprite, "左", farBase.x, farBase.y, 2f, 0.6f, 5f, 0.075f, 0.1628f, out TextMeshPro labelTmp);
			PhysButton right = ShopWorldWidgets.CreateWorldButton(parent, "Right", font, sprite, "右", farBase.x + 2.05f, farBase.y, 2f, 0.6f, 5f, 0.075f, 0.1628f, out TextMeshPro _);
			PhysButton isolated = ShopWorldWidgets.CreateWorldButton(parent, "Isolated", font, sprite, "孤", farBase.x, farBase.y + 20f, 2f, 0.6f, 5f, 0.075f, 0.1628f, out TextMeshPro _);
		try
		{
			isolated.SyncWorldHitArea();
			BoxCollider2D isoCol = isolated.GetComponent<BoxCollider2D>();
			Rect isoWorld = ColliderWorldRect(isolated.gameObject, isoCol);
			Assert.AreEqual(2.24f, isoWorld.width, Eps);
			Assert.AreEqual(0.84f, isoWorld.height, Eps);
			Assert.AreEqual(isolated.transform.position.x, isoWorld.center.x, Eps);

			left.SyncWorldHitArea();
			BoxCollider2D leftCol = left.GetComponent<BoxCollider2D>();
			BoxCollider2D rightCol = right.GetComponent<BoxCollider2D>();
			Rect lRect = ColliderWorldRect(left.gameObject, leftCol);
			Rect rRect = ColliderWorldRect(right.gameObject, rightCol);
			Assert.LessOrEqual(lRect.xMax - rRect.xMin, 1e-4f, "adjacent PhysButton hit areas do not overlap");
			Assert.GreaterOrEqual(lRect.width + 1e-5f, 2f, "retreat never shrinks inside rest face");
			Assert.GreaterOrEqual(rRect.width + 1e-5f, 2f);

			// Shifting Visual (hover lift) must not move the static collider or the label relative to Face.
			Transform visual = left.transform.Find("Visual");
			visual.localPosition = new Vector3(-0.075f, 0.075f, 0f);
			left.SyncWorldHitArea();
			left.SyncLabelGeometry();
			Rect lHover = ColliderWorldRect(left.gameObject, leftCol);
			Assert.AreEqual(lRect.center.x, lHover.center.x, Eps);
			Assert.AreEqual(lRect.center.y, lHover.center.y, Eps);
			Vector3 labelCenterWorld = labelTmp.rectTransform.TransformPoint(labelTmp.rectTransform.rect.center);
			Assert.AreEqual(labelCenterWorld.x, left.transform.Find("Visual/Face").position.x, Eps);
			Assert.AreEqual(labelCenterWorld.y, left.transform.Find("Visual/Face").position.y, Eps);

			// Disabled neighbour releases its claim on the shared expansion space.
			visual.localPosition = Vector3.zero;
			right.SetDisabled(true);
			left.SyncWorldHitArea();
			Assert.AreEqual(2.24f, ColliderWorldRect(left.gameObject, leftCol).width, 0.005f);
		}
		finally
		{
			UnityEngine.Object.DestroyImmediate(parent.gameObject);
		}
	}

	[Test]
	public void PhysButton_PriceButtonPrefab_ColliderMatchesActualFaceWorldSize()
	{
		GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabDir + "PriceButton.prefab");
		PhysButton instance = UnityEngine.Object.Instantiate(prefab).GetComponent<PhysButton>();
		try
		{
			Assert.IsTrue(instance.authoredFaceSize, "PriceButton authoredFaceSize flag untouched");
			instance.SyncWorldHitArea();
			Rect colWorld = ColliderWorldRect(instance.gameObject, instance.GetComponent<BoxCollider2D>());
			Assert.AreEqual(1.20f + 0.24f, colWorld.width, Eps);
			Assert.AreEqual(0.64f + 0.24f, colWorld.height, Eps);
		}
		finally
		{
			UnityEngine.Object.DestroyImmediate(instance.gameObject);
		}
	}

	[Test]
	public void ShopWorldWidgets_CreateWorldFace_RemainsNonInteractive()
	{
		GameObject parent = new GameObject("PackFaceGuardParent");
		try
		{
			ShopWorldWidgets.CreateWorldFace(parent.transform, "PackArt", LoadRoundedCorner(), Color.white,
				Vector3.zero, new Vector2(2f, 2.6f), 0.075f, out SpriteRenderer face);
			Assert.IsNotNull(face);
			Assert.IsNull(parent.GetComponentInChildren<Collider2D>(true), "pack artwork gets no collider");
			Assert.IsNull(parent.GetComponentInChildren<PhysButton>(true), "pack artwork gets no PhysButton");
		}
		finally
		{
			UnityEngine.Object.DestroyImmediate(parent);
		}
	}

	[Test]
	public void PhysButton_HoverText_SwapsRestoresAndRespectsExternalWrites()
	{
		GameObject parent = new GameObject("HoverTextTestParent");
		PhysButton b = ShopWorldWidgets.CreateWorldButton(parent.transform, "SelfPickBtn", PrefabFont(), LoadRoundedCorner(),
			"自选", 5100f, 5100f, 2f, 0.6f, 5f, 0.075f, 0.1628f, out TextMeshPro label);
		FieldInfo blockCountField = typeof(ShopInputGate).GetField("_blockCount", BindingFlags.Static | BindingFlags.NonPublic);
		int savedBlocks = blockCountField != null ? (int)blockCountField.GetValue(null) : 0;
		try
		{
			GamePause.ResetForTests();
			if (blockCountField != null) blockCountField.SetValue(null, 0);
			b.hoverText = "自选被动";
			label.text = "自选";
			InvokePrivate(b, "UpdateHoverTextState");

			InvokePrivate(b, "PointerEnterCommon");
			Assert.IsTrue(b.IsPointerOver, "hover enters");
			Assert.AreEqual("自选被动", label.text, "hover applies hoverText");

			InvokePrivate(b, "PointerExitCommon");
			Assert.IsFalse(b.IsPointerOver);
			Assert.AreEqual("自选", label.text, "unhover restores baseline (not stuck on hoverText)");

			// Dynamic rest text between hovers is captured as the new baseline.
			label.text = "自选";
			InvokePrivate(b, "UpdateHoverTextState");
			InvokePrivate(b, "PointerEnterCommon");
			Assert.AreEqual("自选被动", label.text);
			b.SetDisabled(true);
			Assert.AreEqual("自选", label.text, "disabling mid-hover restores baseline");
			b.SetDisabled(false);

			// External per-frame rewrite during hover (PackLabel pattern) is never rolled back.
			InvokePrivate(b, "PointerEnterCommon");
			Assert.AreEqual("自选被动", label.text);
			label.text = "自定义外部文本";
			InvokePrivate(b, "UpdateHoverTextState");
			Assert.AreEqual("自定义外部文本", label.text, "external rewrite adopted instead of re-clobbering hoverText");
			InvokePrivate(b, "PointerExitCommon");
			Assert.AreEqual("自定义外部文本", label.text, "unhover does not clobber external-owned label");
		}
		finally
		{
			if (blockCountField != null) blockCountField.SetValue(null, savedBlocks);
			UnityEngine.Object.DestroyImmediate(parent);
		}
	}

	[Test]
	public void CompendiumWorldButton_ContainsPaddingInactiveGuardsAndCallbackBlocks()
	{
		GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabDir + "Tpl_WorldButton.prefab");
		GameObject host = new GameObject("CompendiumHitHost");
		try
		{
			int clicksSingle = 0;
			GameObject singleParent = new GameObject("SingleParent");
			singleParent.transform.SetParent(host.transform, false);
			CompendiumWorldButton single = CompendiumWorldButton.Create(singleParent.transform, prefab, "返回", 5f, () => clicksSingle++, 0.64f, 1.6f, 0.16f);
			single.transform.position = new Vector3(6000f, 0f, 0f);
			Vector3 sc = single.transform.position;
			Assert.AreEqual(VerticalAlignmentOptions.Geometry, single.Label.verticalAlignment, "Compendium Label Geometry E");
			// Isolated: face + 0.10 inside pad (hit), face + 0.15 outside pad (miss).
			float halfW = single.Width * Mathf.Abs(single.transform.lossyScale.x) * 0.5f;
			Assert.IsTrue(single.Contains(new Vector2(sc.x + halfW + 0.10f, sc.y)), "inside face + P");
			Assert.IsFalse(single.Contains(new Vector2(sc.x + halfW + 0.16f, sc.y)), "outside face + P");
			// Visual hover offset must not move the hit area centre.
			single.SetHovered(true);
			single.CompleteMotionForTests();
			Assert.IsTrue(single.Contains(new Vector2(sc.x + halfW + 0.10f, sc.y)), "hit area stays at rest position during hover lift");
			single.SetHovered(false);

			GameObject pairParent = new GameObject("PairParent");
			pairParent.transform.SetParent(host.transform, false);
			int clicks1 = 0;
			int clicks2 = 0;
			CompendiumWorldButton b1 = CompendiumWorldButton.Create(pairParent.transform, prefab, "卡牌", 5f, () => clicks1++, 0.64f, 1.6f, 0.16f);
			CompendiumWorldButton b2 = CompendiumWorldButton.Create(pairParent.transform, prefab, "局外", 5f, () => clicks2++, 0.64f, 1.6f, 0.16f);
			float w1 = b1.Width * Mathf.Abs(b1.transform.lossyScale.x);
			float w2 = b2.Width * Mathf.Abs(b2.transform.lossyScale.x);
			float pitch = (w1 + w2) * 0.5f + 0.095f; // tight filter-row gap (pads overlap, faces do not)
			b1.transform.position = new Vector3(6100f, 0f, 0f);
			b2.transform.position = new Vector3(6100f + pitch, 0f, 0f);
			float midX = 6100f + pitch * 0.5f;
			// Solve midpoint symmetric retreat via pure function to locate exact shared tangent.
			Assert.IsTrue(b1.Contains(new Vector3(midX - 0.01f, 0f)), "left hit area reaches near midpoint");
			Assert.IsFalse(b1.Contains(new Vector3(midX + 0.01f, 0f)), "left hit area does not cross midpoint");
			Assert.IsTrue(b2.Contains(new Vector3(midX + 0.01f, 0f)), "right hit area reaches near midpoint");
			Assert.IsFalse(b2.Contains(new Vector3(midX - 0.01f, 0f)), "right hit area does not cross midpoint");

			// Inactive button: Contains false, PointerUp/Click cannot fire callbacks.
			b1.PointerDown();
			b1.gameObject.SetActive(false);
			Assert.IsFalse(b1.Contains(b1.transform.position), "inactive button Contains is always false");
			b1.PointerUp(true);
			b1.Click();
			Assert.AreEqual(0, clicks1, "hidden button must not fire callback via PointerUp or Click");

			// Hidden sibling no longer steals/limits active neighbour queries.
			Assert.IsTrue(b2.Contains(b2.transform.position));
			b1.gameObject.SetActive(true);
			b1.Click();
			b1.PointerDown();
			b1.PointerUp(true);
			Assert.AreEqual(2, clicks1, "active button Click and PointerUp still invoke callback");
		}
		finally
		{
			UnityEngine.Object.DestroyImmediate(host);
		}
	}

	[Test]
	public void ResultPillButton_HitRectPaddingRetreatAlignmentAndRaycast()
	{
		GameObject canvasGo = new GameObject("PillTestCanvas", typeof(RectTransform), typeof(Canvas), typeof(GraphicRaycaster));
		try
		{
			Canvas canvas = canvasGo.GetComponent<Canvas>();
			canvas.renderMode = RenderMode.ScreenSpaceOverlay;
			Transform row = new GameObject("Row", typeof(RectTransform)).transform;
			row.SetParent(canvasGo.transform, false);
			((RectTransform)row).sizeDelta = new Vector2(1200f, 200f);

			Vector2 faceSize = new Vector2(99f, 50f);
			float gap = 12f;
			var pills = new List<ResultPillButton>();
			for (int i = 0; i < 4; i++)
			{
				ResultPillButton p = ResultPillButton.Create(row, "倍速" + i, faceSize, null, null);
				((RectTransform)p.root.transform).anchorMin = new Vector2(0.5f, 0.5f);
				((RectTransform)p.root.transform).anchorMax = new Vector2(0.5f, 0.5f);
				((RectTransform)p.root.transform).anchoredPosition = new Vector2(i * (99f + gap), 0f);
				pills.Add(p);
			}
			ResultPillButton.RefreshSiblings(row, true);

			float padRef = ResultPillButton.ComputePadRef(row);
			Assert.AreEqual(ButtonHitArea.HitPadWorld * (Mathf.Max(1f, Screen.height) / (2f * 6.06f)) / Mathf.Max(0.01f, canvas.scaleFactor), padRef, 1e-4f);
			Assert.Greater(padRef, 0.5f, "Hit pad is in ref pixels, non-trivial");

			for (int i = 0; i < pills.Count; i++)
			{
				ResultPillButton p = pills[i];
				Assert.AreEqual(TextAlignmentOptions.Midline, p.label.alignment, "pill label Midline");
				Assert.AreEqual(VerticalAlignmentOptions.Geometry, p.label.verticalAlignment, "pill label Geometry Y");
				Assert.IsNotNull(p.hitRect, "pill has Hit child rect");
				Assert.IsTrue(p.hitRect.name == "Hit");
				Image hitImg = p.hitRect.GetComponent<Image>();
				Assert.IsNotNull(hitImg);
				Assert.IsTrue(hitImg.raycastTarget, "Hit Image raycastTarget");
				Assert.LessOrEqual(hitImg.color.a, 1e-4f, "Hit Image is fully transparent");
				Assert.IsNull(p.hitRect.GetComponent<Button>(), "Button stays on root");
				Assert.IsNotNull(p.root.GetComponent<ResultPillHover>(), "ResultPillHover stays on root");
				Assert.AreEqual(faceSize.x, ((RectTransform)p.root.transform).sizeDelta.x, 1e-4f, "root sizeDelta untouched");

				Rect hitInParent = LocalRectInParent(p.hitRect, (RectTransform)row);
				Rect faceInParent = LocalRectInParent((RectTransform)p.face.transform, (RectTransform)row);
				Assert.GreaterOrEqual(hitInParent.width + 0.01f, faceInParent.width, "Hit contains full Face width");
				Assert.GreaterOrEqual(hitInParent.height + 0.01f, faceInParent.height, "Hit contains full Face height");
			}

			// Edge pills keep the full padRef on the outer side while inner pills recenter, so a
			// blanket centring assert only held at resolutions where the pads do not overlap;
			// assert the per-role solver contract instead.
			var ordered = new List<ResultPillButton>(pills);
			ordered.Sort((a, b) => ((RectTransform)a.root.transform).anchoredPosition.x
				.CompareTo(((RectTransform)b.root.transform).anchoredPosition.x));
			var faceRectsInRow = new List<Rect>(ordered.Count);
			var hitRectsInRow = new List<Rect>(ordered.Count);
			for (int i = 0; i < ordered.Count; i++)
			{
				faceRectsInRow.Add(LocalRectInParent((RectTransform)ordered[i].root.transform, (RectTransform)row));
				hitRectsInRow.Add(LocalRectInParent(ordered[i].hitRect, (RectTransform)row));
			}

			// RefreshSiblings positions these Hit rects through this same pure helper, so the
			// solver output is the resolution-independent expectation.
			List<Rect> resolved = ResultPillButton.ComputeNonOverlappingHitRects(faceRectsInRow, padRef);
			for (int i = 0; i < resolved.Count; i++)
			{
				Assert.LessOrEqual((hitRectsInRow[i].center - resolved[i].center).magnitude, 0.05f, "Hit centre matches production solver");
				Assert.LessOrEqual(Mathf.Abs(hitRectsInRow[i].width - resolved[i].width), 0.05f, "Hit width matches production solver");
				Assert.LessOrEqual(Mathf.Abs(hitRectsInRow[i].height - resolved[i].height), 0.05f, "Hit height matches production solver");
			}

			if (2f * padRef - gap <= ButtonHitArea.OverlapTolerance)
			{
				// Desired pads are already disjoint at this resolution, so every pill keeps the
				// ideal symmetric expansion.
				for (int i = 0; i < ordered.Count; i++)
				{
					Assert.LessOrEqual((hitRectsInRow[i].center - faceRectsInRow[i].center).magnitude, 1e-3f, "non-overlapping pads keep every Hit centred on its pill");
					Assert.AreEqual(faceRectsInRow[i].width + 2f * padRef, hitRectsInRow[i].width, 0.05f, "every Hit keeps the full bilateral padRef");
					Assert.AreEqual(faceRectsInRow[i].xMin - padRef, hitRectsInRow[i].xMin, 0.05f, "Hit keeps full padRef outside the left edge");
					Assert.AreEqual(faceRectsInRow[i].xMax + padRef, hitRectsInRow[i].xMax, 0.05f, "Hit keeps full padRef outside the right edge");
				}
			}
			else
			{
				// Pads overlap at this resolution: edge pills retreat inward only, inner pills
				// recenter between both neighbour tangency midpoints.
				for (int i = 0; i < ordered.Count; i++)
				{
					if (i == 0 || i == ordered.Count - 1)
					{
						if (i == 0)
						{
							Assert.AreEqual(faceRectsInRow[i].xMin - padRef, hitRectsInRow[i].xMin, 0.05f, "leftmost Hit keeps full padRef on the outer side");
						}
						else
						{
							Assert.AreEqual(faceRectsInRow[i].xMax + padRef, hitRectsInRow[i].xMax, 0.05f, "rightmost Hit keeps full padRef on the outer side");
						}
						Assert.LessOrEqual(hitRectsInRow[i].width, faceRectsInRow[i].width + 2f * padRef + 0.05f, "retreated edge Hit never widens past the ideal pad");
					}
					else
					{
						Assert.LessOrEqual((hitRectsInRow[i].center - faceRectsInRow[i].center).magnitude, 1e-3f, "inner pills stay centred after symmetric retreat");
						Assert.AreEqual(faceRectsInRow[i].width + gap, hitRectsInRow[i].width, 0.05f, "inner Hit spans between both neighbour tangency midpoints");
					}
				}
			}
			for (int i = 1; i < ordered.Count; i++)
			{
				Assert.LessOrEqual(hitRectsInRow[i - 1].xMax - hitRectsInRow[i].xMin, 0.05f, "adjacent pill Hit rects do not overlap");
			}

			// Isolated pill gets full unretreated padRef on both sides.
			Transform isoParent = new GameObject("IsoParent", typeof(RectTransform)).transform;
			isoParent.SetParent(canvasGo.transform, false);
			int clickCount = 0;
			ResultPillButton iso = ResultPillButton.Create(isoParent, "单独", faceSize, null, () => clickCount++);
			iso.RefreshHitArea();
			Assert.AreEqual(faceSize.x + 2f * padRef, iso.hitRect.sizeDelta.x, 0.05f);
			Assert.AreEqual(faceSize.y + 2f * padRef, iso.hitRect.sizeDelta.y, 0.05f);

			// GraphicRegistry does not run canvas registration outside the play loop, so verify the
			// screen-point geometry and uGUI event bubbling from Hit up to root Button directly.
			Vector2 padScreenPoint = RectTransformUtility.WorldToScreenPoint(null, iso.hitRect.TransformPoint(new Vector2(faceSize.x * 0.5f + padRef * 0.5f, 0f)));
			Assert.IsTrue(RectTransformUtility.RectangleContainsScreenPoint(iso.hitRect, padScreenPoint, null),
				"Point in padded margin outside Face lies inside Hit rect in screen space");
			Assert.IsFalse(RectTransformUtility.RectangleContainsScreenPoint(iso.hitRect, padScreenPoint + new Vector2(padRef * 2f, 0f), null),
				"Point beyond Hit padding is rejected");
			var ped = new PointerEventData(EventSystem.current) { position = padScreenPoint };
			ExecuteEvents.ExecuteHierarchy(iso.hitRect.gameObject, ped, ExecuteEvents.pointerClickHandler);
			Assert.AreEqual(1, clickCount, "Click landing on child Hit bubbles up to root Button onClick");
		}
		finally
		{
			UnityEngine.Object.DestroyImmediate(canvasGo);
		}
	}

	private static Rect LocalRectInParent(RectTransform rt, RectTransform parent)
	{
		Vector3 worldCenter = rt.TransformPoint(rt.rect.center);
		Vector3 localCenter = parent.InverseTransformPoint(worldCenter);
		Vector2 size = new Vector2(Mathf.Abs(rt.rect.width * rt.localScale.x), Mathf.Abs(rt.rect.height * rt.localScale.y));
		return new Rect((Vector2)localCenter - size * 0.5f, size);
	}

	[Test]
	public void HudViewportPin_LegacyScreenPositionUnchangedAcrossCornerBlend()
	{
		GameObject hudPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabDir + "ShopHudPage.prefab");
		GameObject instance = UnityEngine.Object.Instantiate(hudPrefab);
		GameObject pinHost = new GameObject("PinTestHost", typeof(BoxCollider2D), typeof(HudViewportPin));
		try
		{
			Transform optT = FindDeep(instance.transform, "OptionsButton");
			Assert.IsNotNull(optT);
			HudViewportPin prefabPin = optT.GetComponent<HudViewportPin>();
			Assert.IsNotNull(prefabPin);
			Assert.AreEqual(new Vector2(0.845f, 0.765f), prefabPin.referenceFootprintSize, "serialized reference footprint keeps pre-fix collider size");
			Assert.AreEqual(new Vector2(-0.0125f, 0.0125f), prefabPin.referenceFootprintOffset, "serialized reference footprint keeps pre-fix collider offset");

			pinHost.transform.position = new Vector3(4.25f, -1.5f, -2f);
			pinHost.transform.localScale = new Vector3(1.3f, 0.9f, 1f);
			HudViewportPin pin = pinHost.GetComponent<HudViewportPin>();
			pin.referenceFootprintSize = new Vector2(0.845f, 0.765f);
			pin.referenceFootprintOffset = new Vector2(-0.0125f, 0.0125f);
			pin.insetFromRight = 0.25f;
			pin.insetFromBottom = 0.105f;

			Vector3 camPos = new Vector3(0.5f, -6.06f, -10f);
			float orthoSize = 6.06f;
			float aspect = 16f / 9f;
			Vector3 scale = pinHost.transform.lossyScale;
			Vector3 origin = pinHost.transform.position;
			float edgeX = (0.0125f * -1f + 0.845f * 0.5f) * Mathf.Abs(scale.x);
			float topEdgeY = (0.0125f + 0.765f * 0.5f) * Mathf.Abs(scale.y);
			float bottomEdgeY = (0.765f * 0.5f - 0.0125f) * Mathf.Abs(scale.y);
			float cornerX = camPos.x + orthoSize * aspect;
			float topY = camPos.y + orthoSize - pin.insetFromBottom - topEdgeY;
			float bottomY = camPos.y - orthoSize + pin.insetFromBottom + bottomEdgeY;

			foreach (float blend in new[] { 0f, 0.35f, 1f })
			{
				Vector3 expected = new Vector3(cornerX - pin.insetFromRight - edgeX, Mathf.Lerp(topY, bottomY, blend), origin.z);
				Vector3 actual = pin.ComputePinnedPosition(camPos, orthoSize, aspect, blend);
				Assert.LessOrEqual(Vector3.Distance(expected, actual), 0.0001f, "cornerBlend=" + blend + " position matches legacy formula");
			}
		}
		finally
		{
			UnityEngine.Object.DestroyImmediate(instance);
			UnityEngine.Object.DestroyImmediate(pinHost);
		}
	}

	[Test]
	public void UsernameRegistrationPanel_UsesThreeResultPillCapsulesWithGeometryAndCallbacks()
	{
		GameObject panelGo = new GameObject("UsernameRegistrationPanelTest");
		var preEventSystems = new HashSet<GameObject>();
		foreach (EventSystem es in UnityEngine.Object.FindObjectsByType<EventSystem>(FindObjectsSortMode.None)) preEventSystems.Add(es.gameObject);

		try
		{
			UsernameRegistrationPanel panel = panelGo.AddComponent<UsernameRegistrationPanel>();
			InvokePrivate(panel, "BuildUi");

			Transform overlay = panelGo.transform.Find("Overlay");
			Transform dialog = overlay.Find("Dialog");
			Assert.IsNotNull(dialog);
			Assert.AreEqual(780f, dialog.GetComponent<RectTransform>().sizeDelta.x, 1e-3f);

			var expected = new (string name, string text, Vector2 size, Vector2 pos)[]
			{
				("Button_确认", "确认", new Vector2(200f, 100f), new Vector2(-250f, -250f)),
				("Button_随机名字", "随机名字", new Vector2(220f, 100f), new Vector2(0f, -250f)),
				("Button_稍后再说", "稍后再说", new Vector2(200f, 100f), new Vector2(250f, -250f)),
			};
			foreach (var e in expected)
			{
				Transform t = dialog.Find(e.name);
				Assert.IsNotNull(t, "missing capsule " + e.name);
				var rt = (RectTransform)t;
				Assert.AreEqual(e.size, rt.sizeDelta, "capsule size " + e.name);
				Assert.AreEqual(e.pos.x, rt.anchoredPosition.x, 0.01f, "capsule anchoredPosition X " + e.name);
				Assert.AreEqual(e.pos.y, rt.anchoredPosition.y, 0.01f, "capsule anchoredPosition Y " + e.name);
				Button btn = t.GetComponent<Button>();
				Assert.IsNotNull(btn, "capsule carries uGUI Button");
				Assert.AreEqual(1, btn.onClick.GetPersistentEventCount() == 0 ? 1 : 0, "runtime listener wiring");
				Transform face = t.Find("Face");
				Assert.IsNotNull(face);
				Assert.AreEqual("RoundedCorner.png", System.IO.Path.GetFileName(AssetDatabase.GetAssetPath(face.GetComponent<Image>().sprite)));
				TextMeshProUGUI label = face.GetComponentInChildren<TextMeshProUGUI>();
				Assert.IsNotNull(label);
				Assert.AreEqual(24f, label.fontSize, 0.01f);
				Assert.AreEqual(FontStyles.Normal, label.fontStyle);
				Assert.AreEqual(TextAlignmentOptions.Midline, label.alignment);
				Assert.AreEqual(e.text, label.text);
				Assert.IsNotNull(t.Find("Hit"));
			}

			// Later callback hides the overlay without any network call.
			overlay.gameObject.SetActive(true);
			dialog.Find("Button_稍后再说").GetComponent<Button>().onClick.Invoke();
			Assert.IsFalse(overlay.gameObject.activeSelf, "稍后再说 callback runs OnLaterClicked and hides overlay");

			// Direct CreateButton callback wiring test with spy delegate (busy guard logic untouched).
			var spyCount = 0;
			MethodInfo createMi = typeof(UsernameRegistrationPanel).GetMethod("CreateButton", BindingFlags.Instance | BindingFlags.NonPublic);
			ResultPillButton spyPill = (ResultPillButton)createMi.Invoke(panel, new object[] { dialog, "测试", new Vector2(120f, 80f), new Vector2(0f, 100f), new UnityEngine.Events.UnityAction(() => spyCount++) });
			spyPill.button.onClick.Invoke();
			Assert.AreEqual(1, spyCount, "pill click routes to supplied UnityAction callback");
			UnityEngine.Object.DestroyImmediate(spyPill.root);
		}
		finally
		{
			UnityEngine.Object.DestroyImmediate(panelGo);
			foreach (EventSystem es in UnityEngine.Object.FindObjectsByType<EventSystem>(FindObjectsSortMode.None))
			{
				if (!preEventSystems.Contains(es.gameObject)) UnityEngine.Object.DestroyImmediate(es.gameObject);
			}
		}
	}

	[Test]
	public void UIElementStyleRegistry_WorldButtonLabelRule_RepositoryCleanAndNegativeInjection()
	{
		Assert.IsTrue(UIElementStyleRegistry.IsHardFailRule(UIElementStyleRegistry.RuleLabelAlignmentMidline));

		UIElementStyleRegistry.GuardReport repoReport = UIElementStyleRegistry.EvaluateRepository();
		int labelRuleFailures = 0;
		foreach (UIElementStyleRegistry.StyleViolation v in repoReport.Violations)
		{
			if (v.RuleId == UIElementStyleRegistry.RuleLabelAlignmentMidline && v.HardFail) labelRuleFailures++;
		}
		Assert.AreEqual(0, labelRuleFailures, "LabelAlignmentMidline rule reports zero violations on repository prefabs");

		// ChipMoney vertical alignment untouched (512 = Middle).
		GameObject chipMoney = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabDir + "ChipMoney.prefab");
		if (chipMoney != null)
		{
			foreach (TMP_Text t in chipMoney.GetComponentsInChildren<TMP_Text>(true))
			{
				Assert.AreEqual(512, (int)t.verticalAlignment, "Chip Money keeps VerticalAlignment 512");
			}
		}

		GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabDir + "Tpl_WorldButton.prefab");
		GameObject instance = UnityEngine.Object.Instantiate(prefab);
		try
		{
			UIElementStyleRegistry.GuardReport clean = UIElementStyleRegistry.EvaluateInstance(
				UIElementStyleRegistry.WorldButtonClass, instance, "Test/Tpl_Instance.prefab");
			Assert.AreEqual(0, CountRuleViolations(clean), "clean instance passes LabelAlignmentMidline");

			TMP_Text label = instance.transform.Find("Visual/Label").GetComponent<TMP_Text>();
			label.alignment = TextAlignmentOptions.Bottom;
			UIElementStyleRegistry.GuardReport badAlign = UIElementStyleRegistry.EvaluateInstance(
				UIElementStyleRegistry.WorldButtonClass, instance, "Test/Tpl_Instance.prefab");
			Assert.Greater(CountRuleViolations(badAlign), 0, "Bottom vertical alignment triggers hard violation");

			label.alignment = TextAlignmentOptions.Midline;
			label.rectTransform.localPosition += new Vector3(0.05f, 0.03f, 0f);
			UIElementStyleRegistry.GuardReport badPos = UIElementStyleRegistry.EvaluateInstance(
				UIElementStyleRegistry.WorldButtonClass, instance, "Test/Tpl_Instance.prefab");
			Assert.Greater(CountRuleViolations(badPos), 0, "off-center Label triggers hard violation");
		}
		finally
		{
			UnityEngine.Object.DestroyImmediate(instance);
		}
	}

	private static int CountRuleViolations(UIElementStyleRegistry.GuardReport report)
	{
		int n = 0;
		foreach (UIElementStyleRegistry.StyleViolation v in report.Violations)
		{
			if (v.RuleId == UIElementStyleRegistry.RuleLabelAlignmentMidline && v.HardFail) n++;
		}
		return n;
	}

	[Test]
	public void ResultPillButton_CornerLock_ComputeCornerRadiusRefMatchesWorldCircleAtAnyScale()
	{
		// 0.20 world radius at orthographic half-height 6.06 is one fixed screen circle at 1080p.
		float expectedScreenPx = ButtonHitArea.CornerRadiusWorld * (1080f / (2f * ButtonHitArea.ReferenceCameraHalfHeight));
		Assert.AreEqual(expectedScreenPx, ResultPillButton.ComputeCornerRadiusRef(1f, 1080f), Eps, "scale 1 canvas keeps the world circle size in ref units");
		Assert.AreEqual(expectedScreenPx, ResultPillButton.ComputeCornerRadiusRef(1920f / 1080f, 1080f) * (1920f / 1080f), Eps, "pause canvas scale 1.778 still lands the same screen circle");
		Assert.AreEqual(expectedScreenPx, ResultPillButton.ComputeCornerRadiusRef(0f, 1080f), Eps, "scaleFactor 0 falls back to scale 1 instead of dividing by zero");
		Assert.AreEqual(expectedScreenPx, ResultPillButton.ComputeCornerRadiusRef(-1f, 1080f), Eps, "negative scaleFactor falls back to scale 1");
		Assert.Greater(ResultPillButton.ComputeCornerRadiusRef(1f, 0f), 0f, "screenHeight 0 keeps a positive finite radius");
	}

	[Test]
	public void ResultPillButton_FaceAndShadow_ShareCircularCornerLockOnCreateAndRefresh()
	{
		GameObject canvasGo = new GameObject("PillCornerCanvas", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
		try
		{
			Canvas canvas = canvasGo.GetComponent<Canvas>();
			canvas.renderMode = RenderMode.ScreenSpaceOverlay;
			// Edit Mode never runs CanvasScaler.Handle, so assertions read canvas.scaleFactor
			// back instead of assuming the scaler's driven value (same rule as the padRef test).
			CanvasScaler scaler = canvasGo.GetComponent<CanvasScaler>();
			scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
			scaler.referenceResolution = new Vector2(1080f, 1920f);
			scaler.matchWidthOrHeight = 0f;

			Transform row = new GameObject("PillCornerRow", typeof(RectTransform)).transform;
			row.SetParent(canvasGo.transform, false);
			((RectTransform)row).sizeDelta = new Vector2(1200f, 220f);

			var sizes = new (string context, Vector2 size)[]
			{
				("pause mute pill", new Vector2(124f, 40f)),
				("result tab pill", new Vector2(96f, 53.46f)),
			};
			var pills = new List<ResultPillButton>();
			foreach (var s in sizes)
			{
				pills.Add(ResultPillButton.Create(row, "圆角", s.size, PrefabFont(), null));
			}
			ResultPillButton.RefreshSiblings(row, true);

			float expectedRef = ResultPillButton.ComputeCornerRadiusRef(canvas.scaleFactor, Screen.height);
			for (int i = 0; i < pills.Count; i++)
			{
				ResultPillButton p = pills[i];
				string context = sizes[i].context;
				Assert.AreNotEqual(1f, p.face.pixelsPerUnitMultiplier, context + " face corner lock applied, not left at default");
				Assert.AreEqual(p.face.pixelsPerUnitMultiplier, p.shadow.pixelsPerUnitMultiplier, Eps, context + " face and shadow share one corner lock");
				float faceRadius = p.face.sprite.border.x / (p.face.pixelsPerUnit * p.face.pixelsPerUnitMultiplier);
				float shadowRadius = p.shadow.sprite.border.x / (p.shadow.pixelsPerUnit * p.shadow.pixelsPerUnitMultiplier);
				Assert.AreEqual(expectedRef, faceRadius, 0.01f, context + " face effective corner radius matches the 0.20 world circle");
				Assert.AreEqual(expectedRef, shadowRadius, 0.01f, context + " shadow effective corner radius matches the 0.20 world circle");
				Rect faceRect = p.face.rectTransform.rect;
				Assert.LessOrEqual(2f * faceRadius, Mathf.Min(faceRect.width, faceRect.height), context + " corner circle fits the pill so GetAdjustedBorders never squeezes it");
			}
		}
		finally
		{
			UnityEngine.Object.DestroyImmediate(canvasGo);
		}
	}

	[Test]
	public void UsernameRegistrationPanel_Capsules_CarryCircularCornerLockOnFaceAndShadow()
	{
		GameObject panelGo = new GameObject("UsernameRegistrationCornerTest");
		var preEventSystems = new HashSet<GameObject>();
		foreach (EventSystem es in UnityEngine.Object.FindObjectsByType<EventSystem>(FindObjectsSortMode.None)) preEventSystems.Add(es.gameObject);

		try
		{
			UsernameRegistrationPanel panel = panelGo.AddComponent<UsernameRegistrationPanel>();
			InvokePrivate(panel, "BuildUi");

			Transform dialog = panelGo.transform.Find("Overlay/Dialog");
			Assert.IsNotNull(dialog, "registration dialog built");
			var names = new[] { "Button_确认", "Button_随机名字", "Button_稍后再说" };
			foreach (string capsuleName in names)
			{
				Transform t = dialog.Find(capsuleName);
				Assert.IsNotNull(t, "missing capsule " + capsuleName);
				Image face = t.Find("Face").GetComponent<Image>();
				Image shadow = t.GetComponent<Image>();
				Assert.IsNotNull(face, capsuleName + " Face Image");
				Assert.IsNotNull(shadow, capsuleName + " shadow Image on root");
				Assert.AreNotEqual(1f, face.pixelsPerUnitMultiplier, capsuleName + " face corner lock applied");
				Assert.AreNotEqual(1f, shadow.pixelsPerUnitMultiplier, capsuleName + " shadow corner lock applied");
				float scale = face.canvas != null && face.canvas.scaleFactor > 0.01f ? face.canvas.scaleFactor : 1f;
				float expectedRef = ResultPillButton.ComputeCornerRadiusRef(scale, Screen.height);
				float faceRadius = face.sprite.border.x / (face.pixelsPerUnit * face.pixelsPerUnitMultiplier);
				float shadowRadius = shadow.sprite.border.x / (shadow.pixelsPerUnit * shadow.pixelsPerUnitMultiplier);
				Assert.AreEqual(face.pixelsPerUnitMultiplier, shadow.pixelsPerUnitMultiplier, Eps, capsuleName + " face/shadow share one lock");
				Assert.AreEqual(expectedRef, faceRadius, 0.01f, capsuleName + " face corner is the 0.20 world circle");
				Assert.AreEqual(expectedRef, shadowRadius, 0.01f, capsuleName + " shadow corner is the 0.20 world circle");
				Rect faceRect = face.rectTransform.rect;
				Assert.LessOrEqual(2f * faceRadius, Mathf.Min(faceRect.width, faceRect.height), capsuleName + " corner circle fits the capsule");
			}
		}
		finally
		{
			UnityEngine.Object.DestroyImmediate(panelGo);
			foreach (EventSystem es in UnityEngine.Object.FindObjectsByType<EventSystem>(FindObjectsSortMode.None))
			{
				if (!preEventSystems.Contains(es.gameObject)) UnityEngine.Object.DestroyImmediate(es.gameObject);
			}
		}
	}
}
