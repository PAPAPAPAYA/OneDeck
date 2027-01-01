using System.Collections.Generic;
using System.Reflection;
using DG.Tweening;
using NUnit.Framework;
using UnityEngine;

/// <summary>
/// Settle ordinary-card back hover (RC-20270101-settle-card-back-hover-lift): spawn scale/entry
/// flights block arming, the rest lift goes up-left through phys.SetTargetPosition while the big
/// shadow stays world-pinned (drop restores both), settled fronts follow the same rule, flip
/// start and the fly-away release the hover cleanly, and phys Rule 1 (face-down never opens the
/// phys hover) stays intact while the lift component works on the same object.
/// </summary>
public class SettleCardBackHoverTests
{
	[TearDown]
	public void TearDown()
	{
		// Hover arming plays SfxCue.CHover; drop the auto-created runtime service (EditMode-safe).
		Sfx.ResetForTests();
	}

	[Test]
	public void ArmGates_SpawnScaleAndEntryFlight_BlockHover()
	{
		var card = new GameObject("SettleCard_GateTest");
		try
		{
			card.AddComponent<BoxCollider2D>().size = new Vector2(3.3f, 4.7f);
			var phys = card.AddComponent<CardPhysObjScript>();
			phys.SetPositionImmediate(new Vector3(0f, -6f, 0f));
			var flip = card.AddComponent<ShopSettleFlipCard>();
			var hover = card.AddComponent<ShopSettleCardHover>();
			hover.Bind(phys, flip);

			// Spawn scale-in (its start delay included) owns the card: arming must wait.
			phys.SetTargetScale(Vector3.one * 1.3f, Ease.OutBack, 0.42f, 0.2f);
			hover.ArmHoverForTests();
			Assert.IsFalse(hover.IsHovered, "spawn scale-in (delay included) must block arming");
			DOTween.Complete(card.transform);

			// Entry flight owns the card: arming must wait.
			phys.SetTargetPosition(new Vector3(2f, 1f, 0f), Ease.OutCubic, 0.42f);
			hover.ArmHoverForTests();
			Assert.IsFalse(hover.IsHovered, "entry flight must block arming");
			DOTween.Complete(card.transform);

			hover.ArmHoverForTests();
			Assert.IsTrue(hover.IsHovered, "at rest the arm must go through");
			Assert.AreEqual(2f - 0.25f, card.transform.position.x, 0.001f, "lift up-left (X)");
			Assert.AreEqual(1f + 0.25f, card.transform.position.y, 0.001f, "lift up-left (Y)");
		}
		finally
		{
			Object.DestroyImmediate(card);
		}
	}

	[Test]
	public void BackHover_LiftsUpLeft_PinsBigShadow_DropRestores()
	{
		var stage = new GameObject("SettleCardHover_Stage");
		var card = new GameObject("SettleCard_Test");
		try
		{
			stage.transform.position = new Vector3(3f, -2f, 0f);
			card.transform.SetParent(stage.transform, false);
			card.AddComponent<BoxCollider2D>().size = new Vector2(3.3f, 4.7f);
			var phys = card.AddComponent<CardPhysObjScript>();
			// Edit mode AddComponent skips Awake/BuildFlipRoot, so wire the big shadow directly —
			// in play the flip root rebuild wires exactly this node.
			var shadow = new GameObject("PhysicalCardBigShadow").AddComponent<SpriteRenderer>();
			shadow.transform.SetParent(card.transform, false);
			shadow.transform.localPosition = new Vector3(0.15f, -0.15f, 0.25f);
			phys.bigShadowRenderer = shadow;
			phys.SetPositionImmediate(new Vector3(3.5f, -1.75f, 0f));
			Vector3 rest = card.transform.position;
			Vector3 shadowRestLocal = shadow.transform.localPosition;
			Vector3 shadowRestWorld = shadow.transform.position;

			var flip = card.AddComponent<ShopSettleFlipCard>();
			var hover = card.AddComponent<ShopSettleCardHover>();
			hover.Bind(phys, flip);
			hover.ArmHoverForTests();

			Assert.AreEqual(rest.x - 0.25f, card.transform.position.x, 0.001f, "hover lifts up-left (X)");
			Assert.AreEqual(rest.y + 0.25f, card.transform.position.y, 0.001f, "hover lifts up-left (Y)");
			Assert.AreEqual(shadowRestWorld.x, shadow.transform.position.x, 0.001f, "big shadow pinned at rest world spot (X)");
			Assert.AreEqual(shadowRestWorld.y, shadow.transform.position.y, 0.001f, "big shadow pinned at rest world spot (Y)");
			Assert.IsTrue(hover.IsHovered);

			hover.DropHoverForTests();

			Assert.AreEqual(rest.x, card.transform.position.x, 0.001f, "drop lands the card back at rest (X)");
			Assert.AreEqual(rest.y, card.transform.position.y, 0.001f, "drop lands the card back at rest (Y)");
			Assert.AreEqual(shadowRestLocal.x, shadow.transform.localPosition.x, 0.001f, "reattach restores rest local pose (X)");
			Assert.AreEqual(shadowRestLocal.y, shadow.transform.localPosition.y, 0.001f, "reattach restores rest local pose (Y)");
			Assert.IsFalse(hover.IsHovered);
		}
		finally
		{
			Object.DestroyImmediate(card);
			Object.DestroyImmediate(stage);
		}
	}

	[Test]
	public void FaceUpHover_FollowsTheSameRule()
	{
		var card = new GameObject("SettleCard_FaceUpTest");
		try
		{
			card.AddComponent<BoxCollider2D>().size = new Vector2(3.3f, 4.7f);
			var phys = card.AddComponent<CardPhysObjScript>();
			phys.SetPositionImmediate(new Vector3(-2f, 0.5f, 0f));
			Vector3 rest = card.transform.position;
			var flip = card.AddComponent<ShopSettleFlipCard>();
			var hover = card.AddComponent<ShopSettleCardHover>();
			hover.Bind(phys, flip);

			// Non-animated settle (flip root absent in edit mode): the settled front matches the
			// tile faces — one lift rule on both sides of the card.
			// isFaceUp defaults to true, so transition through face-down first to exercise the
			// real settle path instead of relying on the default.
			phys.SetFaceUp(false, false, true);
			phys.SetFaceUp(true, false);
			Assert.IsTrue(phys.isFaceUp, "precondition: card settled face-up");

			hover.ArmHoverForTests();
			Assert.AreEqual(rest.x - 0.25f, card.transform.position.x, 0.001f, "face-up lifts up-left (X)");
			Assert.AreEqual(rest.y + 0.25f, card.transform.position.y, 0.001f, "face-up lifts up-left (Y)");

			hover.DropHoverForTests();
			Assert.AreEqual(rest.x, card.transform.position.x, 0.001f, "face-up drop lands back at rest (X)");
			Assert.AreEqual(rest.y, card.transform.position.y, 0.001f, "face-up drop lands back at rest (Y)");
		}
		finally
		{
			Object.DestroyImmediate(card);
		}
	}

	[Test]
	public void StartFlip_ReleasesCardHoverBeforeSquash()
	{
		var card = new GameObject("SettleCard_FlipTest");
		try
		{
			card.AddComponent<BoxCollider2D>();
			var phys = card.AddComponent<CardPhysObjScript>();
			phys.SetPositionImmediate(new Vector3(1f, -1f, 0f));
			Vector3 rest = card.transform.position;
			var flip = card.AddComponent<ShopSettleFlipCard>();
			var hover = card.AddComponent<ShopSettleCardHover>();
			hover.Bind(phys, flip);
			// Bind both sides: an unbound flip rides the tile flip sequence, which edit mode
			// never advances — the phys bind routes StartFlip through the synchronous path.
			flip.Bind(phys, null);

			hover.ArmHoverForTests();
			Assert.IsTrue(hover.IsHovered, "precondition: card is hovering");

			InvokeInstance(flip, "StartFlip");

			Assert.IsFalse(hover.IsHovered, "flip start releases the card hover");
			Assert.AreEqual(rest.x, card.transform.position.x, 0.001f, "flip start snaps the lift home (X)");
			Assert.AreEqual(rest.y, card.transform.position.y, 0.001f, "flip start snaps the lift home (Y)");
			Assert.IsTrue(flip.CanHover, "edit-mode flip completes synchronously (no flip root) so the arm window reopens");
			List<Tween> remaining = DOTween.TweensByTarget(card.transform, true);
			Assert.IsTrue(remaining == null || remaining.Count == 0, "no stuck tweens after the flip completes");
		}
		finally
		{
			Object.DestroyImmediate(card);
		}
	}

	[Test]
	public void FlySpreadAway_ResetsCardHoverAndFlies()
	{
		var modeRoot = new GameObject("SettleCardHoverFly_Mode");
		var stage = new GameObject("SettleCardHoverFly_Stage").transform;
		var card = new GameObject("SettleCard_Test");
		try
		{
			card.transform.SetParent(stage, false);
			card.AddComponent<BoxCollider2D>();
			var phys = card.AddComponent<CardPhysObjScript>();
			phys.SetPositionImmediate(new Vector3(2f, 1f, 0f));
			var shadow = new GameObject("PhysicalCardBigShadow").AddComponent<SpriteRenderer>();
			shadow.transform.SetParent(card.transform, false);
			phys.bigShadowRenderer = shadow;
			var flip = card.AddComponent<ShopSettleFlipCard>();
			var hover = card.AddComponent<ShopSettleCardHover>();
			hover.Bind(phys, flip);

			ShopSettleMode mode = modeRoot.AddComponent<ShopSettleMode>();
			SetInstanceField(mode, "_stage", stage);
			var cards = GetInstanceField(mode, "_cards") as List<GameObject>;
			Assert.IsNotNull(cards, "ShopSettleMode._cards field missing");
			cards.Add(card);

			hover.ArmHoverForTests();
			Assert.IsTrue(hover.IsHovered, "precondition: card is hovering");

			InvokeInstance(mode, "FlySpreadAway");

			Assert.IsFalse(hover.IsHovered, "fly-away must reset the card hover");
			List<Tween> tweens = DOTween.TweensByTarget(card.transform, true);
			Assert.IsNotNull(tweens, "flight tweens missing on the card");
			Assert.AreEqual(2, tweens.Count, "exactly the flight move + scale remain (hover tween killed)");
			DOTween.Complete(card.transform);
			Assert.AreEqual(0f, card.transform.localScale.x, 0.001f, "card scale reaches zero (X)");
			Assert.AreEqual(0f, card.transform.localScale.y, 0.001f, "card scale reaches zero (Y)");
			Assert.AreEqual(0, cards.Count, "_cards cleared right after FlySpreadAway");
		}
		finally
		{
			Object.DestroyImmediate(card);
			Object.DestroyImmediate(stage.gameObject);
			Object.DestroyImmediate(modeRoot);
		}
	}

	[Test]
	public void PhysOnMouseEnter_FaceDown_KeepsRule1()
	{
		var card = new GameObject("SettleCard_Rule1Test");
		try
		{
			card.AddComponent<BoxCollider2D>();
			var phys = card.AddComponent<CardPhysObjScript>();
			phys.SetPositionImmediate(new Vector3(0f, 0f, 0f));
			// A real represented card gets past the "no card" skip so the test reaches the actual
			// face-down Rule 1 branch inside phys.OnMouseEnter.
			phys.cardImRepresenting = card.AddComponent<CardScript>();
			// isFaceUp defaults to true; force-settle face-down to reach the real Rule 1 branch.
			phys.SetFaceUp(false, false, true);
			Assert.IsFalse(phys.isFaceUp, "precondition: face-down settle card");

			var flip = card.AddComponent<ShopSettleFlipCard>();
			var hover = card.AddComponent<ShopSettleCardHover>();
			hover.Bind(phys, flip);
			hover.ArmHoverForTests();
			Assert.IsTrue(hover.IsHovered, "the lift component arms the face-down card");

			InvokeInstance(phys, "OnMouseEnter");

			Assert.IsFalse((bool)GetInstanceField(phys, "_hoverActive"), "Rule 1: face-down never opens the phys hover");
			hover.DropHoverForTests();
			Assert.IsFalse(hover.IsHovered);
		}
		finally
		{
			Object.DestroyImmediate(card);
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
}
