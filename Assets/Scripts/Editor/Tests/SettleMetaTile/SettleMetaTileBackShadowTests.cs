using System.Collections.Generic;
using System.Reflection;
using DG.Tweening;
using NUnit.Framework;
using UnityEngine;

/// <summary>
/// Settle meta tile back shadow + hover lift (RC-20270101-settle-meta-tile-back-shadow-hover-lift):
/// the runtime BackShadow clones the prefab shadow contract, hover lifts up-left while pinning the
/// visible big shadow (drop restores it), flip start releases the hover and conceals the back
/// shadow at the midpoint, and the fly-away owns the root without leaving hover tweens behind.
/// </summary>
public class SettleMetaTileBackShadowTests
{
	[TearDown]
	public void TearDown()
	{
		// Hover arming plays SfxCue.CHover; drop the auto-created runtime service (EditMode-safe).
		Sfx.ResetForTests();
	}

	[Test]
	public void CreateBackShadow_ClonesPrefabShadowContract()
	{
		var root = new GameObject("SettleMetaTileShadow_Root");
		var face = new GameObject("Face");
		var sprite = Sprite.Create(Texture2D.whiteTexture, new Rect(0f, 0f, 4f, 4f), new Vector2(0.5f, 0.5f), 100f);
		SpriteRenderer back = null;
		SpriteRenderer result = null;
		try
		{
			face.transform.SetParent(root.transform, false);
			// Fake hierarchy mirroring MetaCardParent.prefab: Face(0.8) > PhysicalCard(1) >
			// PhysicalCardFace(0,0,0) + PhysicalCardBigShadow(0.15,-0.15,0.25).
			face.transform.localScale = new Vector3(0.8f, 0.8f, 0.8f);
			var phys = new GameObject("PhysicalCard");
			phys.transform.SetParent(face.transform, false);
			var prefabFace = new GameObject("PhysicalCardFace").AddComponent<SpriteRenderer>();
			prefabFace.transform.SetParent(phys.transform, false);
			prefabFace.transform.localPosition = Vector3.zero;
			prefabFace.sprite = sprite;
			var prefabShadow = new GameObject("PhysicalCardBigShadow").AddComponent<SpriteRenderer>();
			prefabShadow.transform.SetParent(phys.transform, false);
			prefabShadow.transform.localPosition = new Vector3(0.15f, -0.15f, 0.25f);
			prefabShadow.sprite = sprite;
			prefabShadow.color = new Color(0.0392f, 0.0549f, 0.098f, 0.502f);

			back = new GameObject("Back").AddComponent<SpriteRenderer>();
			back.transform.SetParent(root.transform, false);
			back.transform.localPosition = new Vector3(0f, 0f, 0.02f);
			back.size = new Vector2(5.12f, 7.36f);
			back.transform.localScale = new Vector3(1.28f, 1.28f, 1f);

			result = InvokeStatic("ShopSettleMode", "CreateBackShadow", root.transform, face.transform, back) as SpriteRenderer;

			Assert.IsNotNull(result, "BackShadow not created");
			Assert.AreEqual("BackShadow", result.name);
			Assert.AreEqual(root.transform, result.transform.parent, "BackShadow must live under the tile root");
			Assert.AreEqual(sprite, result.sprite, "shadow sprite must clone the prefab node");
			Assert.AreEqual(prefabShadow.color, result.color, "shadow color must clone the prefab node");
			Assert.AreEqual(back.size, result.size, "shadow size must match the Back sliced size");
			Assert.AreEqual(back.transform.localScale, result.transform.localScale, "shadow scale must match Back");
			Vector3 expectedLocal = new Vector3(0f, 0f, 0.02f) + new Vector3(0.12f, -0.12f, 0.2f);
			Assert.AreEqual(expectedLocal.x, result.transform.localPosition.x, 0.001f, "X = prefab gap scaled into root-local units");
			Assert.AreEqual(expectedLocal.y, result.transform.localPosition.y, 0.001f, "Y = prefab gap scaled into root-local units");
			Assert.AreEqual(expectedLocal.z, result.transform.localPosition.z, 0.001f, "Z = behind the back, like the prefab node behind the face");
		}
		finally
		{
			Object.DestroyImmediate(sprite);
			Object.DestroyImmediate(root);
		}
	}

	[Test]
	public void HoverArm_LiftsUpLeft_PinsBackShadow_DropRestores()
	{
		var stage = new GameObject("SettleMetaTileHover_Stage");
		var root = new GameObject("SettleTile_Test");
		try
		{
			stage.transform.position = new Vector3(3f, -2f, 0f);
			root.transform.SetParent(stage.transform, false);
			root.transform.localPosition = new Vector3(0.5f, 0.25f, 0f);
			root.AddComponent<BoxCollider2D>().size = new Vector2(2.5f, 3.6f);
			var shadow = new GameObject("BackShadow");
			shadow.transform.SetParent(root.transform, false);
			Vector3 shadowRestLocal = new Vector3(0.12f, -0.12f, 0.22f);
			shadow.transform.localPosition = shadowRestLocal;
			Vector3 shadowRestWorld = shadow.transform.position;
			Vector3 rootRestLocal = root.transform.localPosition;

			var flip = root.AddComponent<ShopSettleFlipCard>();
			var hover = root.AddComponent<ShopSettleTileHover>();
			hover.Bind(flip);
			hover.ArmHoverForTests();

			// Local-units rule (CompendiumCardView): the lift is the root-local -lift/+lift offset,
			// falling back to 0.25 when no ShopUXManager exists (Edit mode).
			Assert.AreEqual(rootRestLocal.x - 0.25f, root.transform.localPosition.x, 0.001f, "hover lifts up-left (X)");
			Assert.AreEqual(rootRestLocal.y + 0.25f, root.transform.localPosition.y, 0.001f, "hover lifts up-left (Y)");
			Assert.AreEqual(shadowRestWorld.x, shadow.transform.position.x, 0.001f, "big shadow pinned at rest world spot (X)");
			Assert.AreEqual(shadowRestWorld.y, shadow.transform.position.y, 0.001f, "big shadow pinned at rest world spot (Y)");

			hover.DropHoverForTests();

			Assert.AreEqual(rootRestLocal.x, root.transform.localPosition.x, 0.001f, "drop lands the root back at rest (X)");
			Assert.AreEqual(rootRestLocal.y, root.transform.localPosition.y, 0.001f, "drop lands the root back at rest (Y)");
			Assert.AreEqual(shadowRestLocal.x, shadow.transform.localPosition.x, 0.001f, "reattach restores rest local pose (X)");
			Assert.AreEqual(shadowRestLocal.y, shadow.transform.localPosition.y, 0.001f, "reattach restores rest local pose (Y)");
			Assert.AreEqual(shadowRestWorld.x, shadow.transform.position.x, 0.001f, "reattached shadow back at rest world spot (X)");
			Assert.AreEqual(shadowRestWorld.y, shadow.transform.position.y, 0.001f, "reattached shadow back at rest world spot (Y)");
			Assert.IsFalse(hover.IsHovered);
		}
		finally
		{
			Object.DestroyImmediate(root);
			Object.DestroyImmediate(stage);
		}
	}

	[Test]
	public void StartFlip_ReleasesHover_AndConcealsBackShadowAtMidpoint()
	{
		var root = new GameObject("SettleTile_Test");
		try
		{
			root.AddComponent<BoxCollider2D>();
			var back = new GameObject("Back");
			back.transform.SetParent(root.transform, false);
			var backShadow = new GameObject("BackShadow");
			backShadow.transform.SetParent(root.transform, false);
			var face = new GameObject("Face");
			face.transform.SetParent(root.transform, false);
			var faceShadow = new GameObject("PhysicalCardBigShadow");
			faceShadow.transform.SetParent(face.transform, false);
			face.SetActive(false);

			var flip = root.AddComponent<ShopSettleFlipCard>();
			var hover = root.AddComponent<ShopSettleTileHover>();
			hover.Bind(flip);
			SetInstanceField(flip, "_tileBack", back);
			SetInstanceField(flip, "_tileFace", face);

			Vector3 rest = root.transform.localPosition;
			hover.ArmHoverForTests();
			Assert.IsTrue(hover.IsHovered, "precondition: tile is hovering");

			InvokeInstance(flip, "StartFlip");

			Assert.AreEqual(rest.x, root.transform.localPosition.x, 0.001f, "flip start snaps the lift home (X)");
			Assert.AreEqual(rest.y, root.transform.localPosition.y, 0.001f, "flip start snaps the lift home (Y)");
			Assert.IsFalse(hover.IsHovered, "hover state released when the flip takes the root");
			Assert.IsTrue(backShadow.activeSelf, "back shadow still exists through the squash");

			for (int i = 0; i < 6; i++)
			{
				List<Tween> batch = DOTween.TweensByTarget(root.transform, true);
				if (batch == null || batch.Count == 0) break;
				foreach (Tween tween in batch) tween.Complete();
			}

			Assert.IsFalse(back.activeSelf, "back hidden at the flip midpoint");
			Assert.IsTrue(face.activeSelf, "face shown at the flip midpoint");
			Assert.IsFalse(backShadow.activeSelf, "runtime BackShadow concealed once the prefab owns the shadows");
			Assert.IsTrue(faceShadow.activeSelf, "prefab shadow visible");
			Assert.IsFalse(hover.IsHovered);
			List<Tween> remaining = DOTween.TweensByTarget(root.transform, true);
			Assert.IsTrue(remaining == null || remaining.Count == 0, "no stuck tweens after the flip completes");
		}
		finally
		{
			Object.DestroyImmediate(root);
		}
	}

	[Test]
	public void FlySpreadAway_WithHoverComponents_KillsHoverTweenAndFlies()
	{
		var root = new GameObject("SettleMetaTileHoverFly_Mode");
		var stage = new GameObject("SettleMetaTileHoverFly_Stage").transform;
		var tileA = new GameObject("SettleTile_Test");
		var tileB = new GameObject("SettleUnlock_Test");
		try
		{
			foreach (GameObject tile in new[] { tileA, tileB })
			{
				tile.transform.SetParent(stage, false);
				tile.AddComponent<BoxCollider2D>();
				var shadow = new GameObject("BackShadow");
				shadow.transform.SetParent(tile.transform, false);
				var flip = tile.AddComponent<ShopSettleFlipCard>();
				var hover = tile.AddComponent<ShopSettleTileHover>();
				hover.Bind(flip);
			}
			ShopSettleMode mode = root.AddComponent<ShopSettleMode>();
			SetInstanceField(mode, "_stage", stage);
			var tiles = GetInstanceField(mode, "_tiles") as List<GameObject>;
			Assert.IsNotNull(tiles, "ShopSettleMode._tiles field missing");
			tiles.Add(tileA);
			tiles.Add(tileB);

			ShopSettleTileHover hoverA = tileA.GetComponent<ShopSettleTileHover>();
			hoverA.ArmHoverForTests();
			Assert.IsTrue(hoverA.IsHovered, "precondition: tileA is hovering");

			InvokeInstance(mode, "FlySpreadAway");

			Assert.IsFalse(hoverA.IsHovered, "fly-away must reset the hover");
			Assert.IsFalse(tileB.GetComponent<ShopSettleTileHover>().IsHovered);
			List<Tween> tweens = DOTween.TweensByTarget(tileA.transform, true);
			Assert.IsNotNull(tweens, "flight tweens missing on tileA");
			Assert.AreEqual(2, tweens.Count, "exactly the flight move + scale remain (hover tween killed)");
			DOTween.Complete(tileA.transform);
			Assert.AreEqual(0f, tileA.transform.localScale.x, 0.001f, "tileA scale reaches zero (X)");
			Assert.AreEqual(0f, tileA.transform.localScale.y, 0.001f, "tileA scale reaches zero (Y)");
			Assert.AreEqual(0, tiles.Count, "_tiles cleared right after FlySpreadAway");
		}
		finally
		{
			Object.DestroyImmediate(tileA);
			Object.DestroyImmediate(tileB);
			Object.DestroyImmediate(stage.gameObject);
			Object.DestroyImmediate(root);
		}
	}

	private static object GetInstanceField(object instance, string name)
	{
		return instance.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic).GetValue(instance);
	}

	private static void SetInstanceField(object instance, string name, object value)
	{
		instance.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic).SetValue(instance, value);
	}

	private static void InvokeInstance(object instance, string name)
	{
		instance.GetType().GetMethod(name, BindingFlags.Instance | BindingFlags.NonPublic).Invoke(instance, null);
	}

	private static object InvokeStatic(string typeName, string methodName, params object[] args)
	{
		System.Type type = null;
		foreach (Assembly asm in System.AppDomain.CurrentDomain.GetAssemblies())
		{
			type = asm.GetType(typeName);
			if (type != null) break;
		}
		Assert.IsNotNull(type, typeName + " not found");
		MethodInfo method = type.GetMethod(methodName, BindingFlags.Static | BindingFlags.NonPublic);
		Assert.IsNotNull(method, methodName + " not found on " + typeName);
		return method.Invoke(null, args);
	}
}
