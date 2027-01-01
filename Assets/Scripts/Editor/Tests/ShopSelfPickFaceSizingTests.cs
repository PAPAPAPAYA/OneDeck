using NUnit.Framework;
using UnityEngine;

// EditMode coverage for the self-pick back-plate sizing math (ShopUXManager.ComputeSelfPickFaceSizing).
// Values mirror the live PriceButton instance under production wiring: face/shadow lossyScale 0.64,
// button-root lossyScale 0.8, authored face 1.5x0.8 local (0.96x0.512 world), shadow ground offset
// 0.08 world, hover/press excursion 0.075 world.
public class ShopSelfPickFaceSizingTests
{
	private const float FaceLossyScale = 0.64f;
	private const float ShadowLossyScale = 0.64f;
	private const float RootLossyScale = 0.8f;
	private const float FaceWorldHeight = 0.512f;
	private const float ShadowOffsetWorld = 0.08f;
	private const float ExcursionWorld = 0.075f;
	// Deck-panel geometry (plan-outer-loop-self-pick-playground-2026-12-31): slot-0 center sits 1.77 world
	// units from the deck panel's left inner edge; slot-1 card left edge sits ~1.58 from slot-0 center;
	// both neighbours require a 0.4 world-unit clearance.
	private const float PanelLeftMarginWorld = 1.77f;
	private const float Slot1CardLeftWorld = 1.58f;
	private const float NeighbourClearanceWorld = 0.4f;

	private static ShopUXManager.SelfPickFaceSizing Sizing(float textWorldWidth)
	{
		return ShopUXManager.ComputeSelfPickFaceSizing(textWorldWidth, FaceWorldHeight,
			FaceLossyScale, ShadowLossyScale, RootLossyScale, ShadowOffsetWorld, ShadowOffsetWorld, ExcursionWorld);
	}

	[Test]
	public void FaceCoversMeasuredLabelWithEvenPadding()
	{
		float labelWorldWidth = 1.5f; // measured four-glyph label width at production font/scale
		ShopUXManager.SelfPickFaceSizing sizing = Sizing(labelWorldWidth);
		Assert.AreEqual(labelWorldWidth + 0.5f, sizing.WorldFaceWidth, 0.0001f);
		Assert.GreaterOrEqual(sizing.FaceLocalSize.x * FaceLossyScale, labelWorldWidth + 0.4f);
	}

	[Test]
	public void NarrowLabelStillGetsMinimumPlateWidth()
	{
		Assert.AreEqual(2f, Sizing(0.5f).WorldFaceWidth, 0.0001f);
	}

	[Test]
	public void FaceAndShadowHeightsArePreserved()
	{
		ShopUXManager.SelfPickFaceSizing sizing = Sizing(1.5f);
		Assert.AreEqual(FaceWorldHeight, sizing.FaceLocalSize.y * FaceLossyScale, 0.0001f);
		Assert.AreEqual(FaceWorldHeight, sizing.ShadowLocalSize.y * ShadowLossyScale, 0.0001f);
	}

	[Test]
	public void ColliderMatchesVisualEnvelope()
	{
		ShopUXManager.SelfPickFaceSizing sizing = Sizing(1.5f);
		Assert.GreaterOrEqual(sizing.ColliderLocalSize.x * RootLossyScale, sizing.WorldFaceWidth + 2f * ShadowOffsetWorld);
		Assert.GreaterOrEqual(sizing.ColliderLocalSize.y * RootLossyScale, FaceWorldHeight + 2f * ShadowOffsetWorld);
	}

	[Test]
	public void WidenedPlateClearsPanelEdgeAndSlot1()
	{
		float colliderHalfWidth = Sizing(1.5f).ColliderLocalSize.x * RootLossyScale * 0.5f;
		Assert.LessOrEqual(colliderHalfWidth, Slot1CardLeftWorld - NeighbourClearanceWorld,
			"collider right edge must clear the slot-1 card");
		Assert.LessOrEqual(colliderHalfWidth, PanelLeftMarginWorld - NeighbourClearanceWorld,
			"collider left edge must keep panel margin");
	}
}
