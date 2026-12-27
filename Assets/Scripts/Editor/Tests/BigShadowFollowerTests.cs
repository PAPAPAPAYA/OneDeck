using NUnit.Framework;
using UnityEngine;

/// <summary>
/// EditMode goldens for BigShadowFollower.ComputeFollowPose and its rest-offset relationship
/// with DeckFloatStackLayout (TryDriveRevealBigShadow / GetRevealZonePosition formulas).
/// Plan: plans/plan-float-stack-shadow-follow-2026-08-16.md (§2, §5).
/// </summary>
public class BigShadowFollowerTests
{
	private const float Epsilon = 1e-4f;
	private const float PxToWorld = 0.01f;

	private static readonly Vector3 RestScale = new Vector3(1.07f, 1.07f, 1.07f);
	private static readonly Vector3 BakedScale = new Vector3(1.05f, 1.08f, 1f);
	private static readonly Vector3 OffsetWorld = new Vector3(0.17f, 0.15f, 0f);
	private static readonly Vector3 CardHomePos = new Vector3(-0.17f, -0.77f, -2f);
	private const float PinnedLocalZ = -0.35f;

	private static BigShadowFollower.FollowPose ComputeDefault(
		Vector3 cardPos, Vector3 cardScale, float eulerZ = 0f, float squashX = 1f,
		float pinnedZ = PinnedLocalZ, bool followRotation = true,
		Vector3 liftOffset = default, float liftK = 0f)
	{
		return BigShadowFollower.ComputeFollowPose(
			cardPos, cardScale, eulerZ, squashX,
			Matrix4x4.identity, pinnedZ,
			OffsetWorld, RestScale, BakedScale,
			followRotation, liftOffset, liftK);
	}

	// G1: at rest (k == 1, squashX == 1, liftK == 0) the follower reproduces the pre-follow
	// static slot-0 home pose exactly — x/y = cardHome + offset, z = pinnedLocalZ, baked scale formula.
	[Test]
	public void G1_RestPose_ReproducesStaticHomeExactly()
	{
		BigShadowFollower.FollowPose pose = ComputeDefault(
			CardHomePos, RestScale, liftOffset: new Vector3(0.25f, -0.25f, 0f), liftK: 0f);

		Assert.AreEqual(0f, pose.localPosition.x, Epsilon, "rest home x");
		Assert.AreEqual(-0.62f, pose.localPosition.y, Epsilon, "rest home y");
		Assert.AreEqual(PinnedLocalZ, pose.localPosition.z, Epsilon, "rest z = pinned local z, not card z");

		// Full baked-scale invariant: GetRevealZoneScale (restScale) ⊙ bakedShadowHomeLocalScale.
		Assert.AreEqual(1.1235f, pose.localScale.x, Epsilon, "scale x = 1.07 * 1.05");
		Assert.AreEqual(1.1556f, pose.localScale.y, Epsilon, "scale y = 1.07 * 1.08");
		Assert.AreEqual(1.07f, pose.localScale.z, Epsilon, "scale z = 1.07 * 1.0");
		Assert.Less(Quaternion.Angle(Quaternion.identity, pose.localRotation), 1e-3f, "rest rotation = identity");
	}

	// G2: rest offset = shadowHomeWorld - revealHomeWorld is count-invariant (plan §2: liftPx and
	// effectiveStepY*(count+1)/2 cancel), and at rest the follower lands on targetLocalPos for every
	// deck count — including large compressed decks (globalScale < 1) whose scale matches the card.
	[Test]
	public void G2_RestOffset_CountInvariant_AndMatchesProductionTargetLocalPos()
	{
		var p = new DeckFloatStackLayout.Params
		{
			stepY = 14f,
			revealScale = 1.07f,
			revealFloatX = 17f,
			revealUpY = -15f,
			maxHeightPx = 250f,
			minScale = 0.55f,
			bottomLimitPx = 270f,
			cardHalfHeightPx = 105f
		};
		var shadowOffset = new Vector2(4f, 30f);
		const float zOffset = -0.5f;
		Vector3 anchorPos = new Vector3(1.5f, 2.25f, -4f);
		Matrix4x4 anchorWorldToLocal = Matrix4x4.TRS(anchorPos, Quaternion.identity, Vector3.one).inverse;
		Vector3 liftOffset = new Vector3(0.2f, -0.2f, 0f);

		int[] counts = { 3, 8, 40 };
		for (int c = 0; c < counts.Length; c++)
		{
			int count = counts[c];
			// Mirrors CombatUXManager.TryDriveRevealBigShadow targetLocalPos + front-gap localZ.
			float frontGap = Mathf.Abs(zOffset) * 0.5f + 0.001f;
			float localZ = count > 0 ? -zOffset * (count - 1) - frontGap : 0f;
			Vector3 targetLocalPos = new Vector3(
				shadowOffset.x * PxToWorld,
				(DeckFloatStackLayout.ComputeShadowHomeYPx(count, p) - shadowOffset.y) * PxToWorld,
				localZ);

			// Mirrors CombatUXManager.GetRevealZonePosition x/y in Float Stack.
			Vector2 floatOffset = DeckFloatStackLayout.ComputeRevealOffset(count, p, PxToWorld);
			Vector3 revealHomeWorld = new Vector3(anchorPos.x + floatOffset.x, anchorPos.y + floatOffset.y, -30f);
			Vector3 offsetWorld = anchorPos + targetLocalPos - revealHomeWorld;

			// Count-invariant bound-pair offset (§2): x = (shadowOffset.x + floatX) * pxToWorld,
			// y = -(shadowOffset.y + upY) * pxToWorld, independent of deckCount / liftPx.
			Assert.AreEqual(0.21f, offsetWorld.x, Epsilon, "count-invariant offset x at count " + count);
			Assert.AreEqual(-0.15f, offsetWorld.y, Epsilon, "count-invariant offset y at count " + count);

			Vector3 cardRestScale = Vector3.one * (2f * p.revealScale * DeckFloatStackLayout.ComputeFrame(count, p).globalScale);
			BigShadowFollower.FollowPose pose = BigShadowFollower.ComputeFollowPose(
				revealHomeWorld, cardRestScale, 0f, 1f,
				anchorWorldToLocal, targetLocalPos.z,
				offsetWorld, cardRestScale, BakedScale,
				true, liftOffset, 0f);

			Assert.AreEqual(targetLocalPos.x, pose.localPosition.x, Epsilon, "lands on targetLocalPos.x at count " + count);
			Assert.AreEqual(targetLocalPos.y, pose.localPosition.y, Epsilon, "lands on targetLocalPos.y at count " + count);
			Assert.AreEqual(localZ, pose.localPosition.z, Epsilon, "z pinned at front-gap localZ at count " + count);
			Assert.AreEqual(Vector3.Scale(cardRestScale, BakedScale).x, pose.localScale.x, Epsilon, "no extra globalScale shrink at count " + count);
			Assert.AreEqual(Vector3.Scale(cardRestScale, BakedScale).y, pose.localScale.y, Epsilon, "shadow scale y matches card rest scale at count " + count);
		}
	}

	// G3: flip squash collapses the offset x around the CARD center (not the shadow center);
	// y offset and the world-space lift offset are never squashed.
	[Test]
	public void G3_SquashPivot_CollapsesAroundCardCenter_NotShadowCenter()
	{
		Vector3 cardPos = new Vector3(1.2f, -0.4f, -3f);

		BigShadowFollower.FollowPose half = ComputeDefault(cardPos, RestScale, squashX: 0.5f);
		Assert.AreEqual(cardPos.x + OffsetWorld.x * 0.5f, half.localPosition.x, Epsilon, "half-squash halves the x offset from the card center");
		Assert.AreEqual(cardPos.y + OffsetWorld.y, half.localPosition.y, Epsilon, "squash never affects y offset");
		Assert.AreEqual(RestScale.x * BakedScale.x * 0.5f, half.localScale.x, Epsilon, "scale x multiplied by squashX");
		Assert.AreEqual(RestScale.y * BakedScale.y, half.localScale.y, Epsilon, "scale y untouched by squashX");

		BigShadowFollower.FollowPose flat = ComputeDefault(cardPos, RestScale, squashX: 0f, liftOffset: new Vector3(0.4f, -0.4f, 0f), liftK: 1f);
		Assert.AreEqual(cardPos.x + 0.4f, flat.localPosition.x, Epsilon, "full squash: rest offset x -> 0, lift x NOT squashed");
		Assert.AreEqual(cardPos.y + OffsetWorld.y - 0.4f, flat.localPosition.y, Epsilon, "full squash keeps y offset + unsquashed lift y");
		Assert.AreEqual(0f, flat.localScale.x, Epsilon, "full squash scale x = 0");
	}

	// G4: scaleK = cardLossyScale.x / restScale.x scales BOTH the rest offset and the lift offset
	// (wind-up 1.4x pushes out, charge 0.85x pulls in; liftK ramps the lift contribution).
	[Test]
	public void G4_ScaleProportionality_ScalesRestOffsetAndLift()
	{
		Vector3 cardPos = new Vector3(-0.5f, 0.3f, -2f);
		Vector3 lift = new Vector3(0.2f, -0.2f, 0f);

		BigShadowFollower.FollowPose windUp = ComputeDefault(cardPos, RestScale * 1.4f, liftOffset: lift, liftK: 1f);
		Assert.AreEqual(cardPos.x + OffsetWorld.x * 1.4f + lift.x * 1.4f, windUp.localPosition.x, Epsilon, "wind-up 1.4x offset x + full lift");
		Assert.AreEqual(cardPos.y + OffsetWorld.y * 1.4f + lift.y * 1.4f, windUp.localPosition.y, Epsilon, "wind-up 1.4x offset y + full lift");
		Assert.AreEqual(RestScale.x * 1.4f * BakedScale.x, windUp.localScale.x, Epsilon, "wind-up shadow scale tracks 1.4x card scale");

		BigShadowFollower.FollowPose charge = ComputeDefault(cardPos, RestScale * 0.85f, liftOffset: lift, liftK: 0.5f);
		Assert.AreEqual(cardPos.x + OffsetWorld.x * 0.85f + lift.x * 0.5f * 0.85f, charge.localPosition.x, Epsilon, "charge 0.85x pulls offset in and scales half-lift");
		Assert.AreEqual(cardPos.y + OffsetWorld.y * 0.85f + lift.y * 0.5f * 0.85f, charge.localPosition.y, Epsilon, "charge 0.85x y offset + half-lift");

		// restScale.x == 0 guard: falls back to k = 1 instead of dividing by zero.
		BigShadowFollower.FollowPose zeroRest = BigShadowFollower.ComputeFollowPose(
			cardPos, Vector3.one, 0f, 1f, Matrix4x4.identity, PinnedLocalZ,
			OffsetWorld, Vector3.zero, BakedScale, true, lift, 1f);
		Assert.AreEqual(cardPos.x + OffsetWorld.x + lift.x, zeroRest.localPosition.x, Epsilon, "zero restScale.x falls back to k = 1");
	}

	// G5: anchor-local z is pinned (front-gap formula) — card z, arc mid-flight z drift and
	// offsetWorld.z never leak into the shadow, so it never dips under stack cards.
	[Test]
	public void G5_ZPin_IgnoresCardZArcDriftAndOffsetZ()
	{
		float[] cardZs = { -100f, -2f, 50f };
		for (int i = 0; i < cardZs.Length; i++)
		{
			Vector3 cardPos = new Vector3(0.1f, -0.2f, cardZs[i]);
			BigShadowFollower.FollowPose pose = BigShadowFollower.ComputeFollowPose(
				cardPos, RestScale, 0f, 1f,
				Matrix4x4.identity, PinnedLocalZ,
				new Vector3(OffsetWorld.x, OffsetWorld.y, 5f), RestScale, BakedScale,
				false, new Vector3(0f, 0f, 3f), 1f);
			Assert.AreEqual(PinnedLocalZ, pose.localPosition.z, Epsilon, "pinned z at card z " + cardZs[i]);
		}
	}

	// G6: rotation follow default ON tracks card z rotation; OFF stays identity even mid-turn.
	[Test]
	public void G6_RotationFollow_OnTracksCardZ_OffKeepsIdentity()
	{
		BigShadowFollower.FollowPose on = ComputeDefault(CardHomePos, RestScale, eulerZ: 32f, followRotation: true);
		Assert.Less(Quaternion.Angle(Quaternion.Euler(0f, 0f, 32f), on.localRotation), 1e-3f, "followRotation ON tracks 32 deg z");

		BigShadowFollower.FollowPose off = ComputeDefault(CardHomePos, RestScale, eulerZ: 32f, followRotation: false);
		Assert.Less(Quaternion.Angle(Quaternion.identity, off.localRotation), 1e-3f, "followRotation OFF stays identity at 32 deg");
	}
}
