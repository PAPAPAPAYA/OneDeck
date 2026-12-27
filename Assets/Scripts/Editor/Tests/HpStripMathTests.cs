using System.Reflection;
using NUnit.Framework;
using UnityEngine;

/// <summary>
/// EditMode goldens for the cross-page HP strip (plan-hp-strip-2026-12-13). Page height is the
/// shipping camera's full view: 2 * ortho 6.06 = 12.12 world units. Topology, world Y: shop
/// page [-6.06, 6.06], selection page [6.06, 18.18], combat page [18.18, 30.30]. The numbers
/// pin the choreography the user ruled: shop all player, selection page all enemy, a push-up
/// to the opening share, Result keeping the final ratio, and a return that never shows red.
/// </summary>
public class HpStripMathTests
{
	private const float PageH = 12.12f;
	private const float ShopY = 0f;
	private const float SelectionY = 12.12f;
	private const float CombatY = 24.24f;
	private const float Tol = 1e-4f;

	[Test]
	public void PageEdges_AreHalfAPageAroundTheOrigin()
	{
		Assert.AreEqual(-6.06f, HpStripMath.PageBottomY(ShopY, PageH), Tol);
		Assert.AreEqual(6.06f, HpStripMath.PageTopY(ShopY, PageH), Tol);
		Assert.AreEqual(18.18f, HpStripMath.PageBottomY(CombatY, PageH), Tol);
		Assert.AreEqual(30.30f, HpStripMath.PageTopY(CombatY, PageH), Tol);
	}

	[Test]
	public void BoundaryY_FollowsPlayerShareOnTheCombatPage()
	{
		Assert.AreEqual(18.18f, HpStripMath.BoundaryY(CombatY, PageH, 0f), Tol, "0% player = page all enemy");
		Assert.AreEqual(24.24f, HpStripMath.BoundaryY(CombatY, PageH, 0.5f), Tol, "50/50 = page middle");
		Assert.AreEqual(30.30f, HpStripMath.BoundaryY(CombatY, PageH, 1f), Tol, "100% player = page all player");
	}

	[Test]
	public void BoundaryY_ClampsShareOutsideUnitRange()
	{
		Assert.AreEqual(18.18f, HpStripMath.BoundaryY(CombatY, PageH, -0.5f), Tol);
		Assert.AreEqual(30.30f, HpStripMath.BoundaryY(CombatY, PageH, 1.5f), Tol);
	}

	[Test]
	public void BoundaryY_UnequalMaxHp_EndsAtTheActualOpeningShare()
	{
		// R5: 25 vs 30 max HP opens at 25/55, not at a hard 50%.
		float boundary = HpStripMath.BoundaryY(CombatY, PageH, HpStripMath.PlayerShare(25, 30));
		Assert.AreEqual(23.6891f, boundary, 1e-3f);
		Assert.Greater(boundary, 24.24f - PageH * 0.5f);
	}

	[Test]
	public void PlayerShare_IsPlayerOverTotal_AndNaNAwayFromZero()
	{
		Assert.AreEqual(0.5f, HpStripMath.PlayerShare(25, 25), Tol);
		Assert.AreEqual(1f, HpStripMath.PlayerShare(3, 0), Tol);
		Assert.AreEqual(0f, HpStripMath.PlayerShare(0, 20), Tol);
		Assert.AreEqual(25f / 55f, HpStripMath.PlayerShare(25, 30), Tol);
		Assert.IsTrue(float.IsNaN(HpStripMath.PlayerShare(0, 0)), "0/0 is no reading, never a 50/50");
	}

	[Test]
	public void TravelProgress_ReadsOnePagePerRigPage_AndKeepsOvershoot()
	{
		Assert.AreEqual(0f, HpStripMath.TravelProgress(SelectionY, SelectionY, PageH), Tol);
		Assert.AreEqual(0.5f, HpStripMath.TravelProgress(SelectionY + PageH * 0.5f, SelectionY, PageH), Tol);
		Assert.AreEqual(1f, HpStripMath.TravelProgress(CombatY, SelectionY, PageH), Tol);
		// The shared OutBack ease lands past the target; the sweep must follow it.
		Assert.AreEqual(1.1f, HpStripMath.TravelProgress(CombatY + PageH * 0.1f, SelectionY, PageH), Tol);
	}

	[Test]
	public void Sweep_SelectionToCombat_RisesFromTheBottomEdgeToTheMiddle()
	{
		float from = HpStripMath.PageTopY(ShopY, PageH);
		float to = HpStripMath.BoundaryY(CombatY, PageH, 0.5f);
		Assert.AreEqual(6.06f, from, Tol, "sweep starts on the shop top edge = selection viewport bottom");
		Assert.AreEqual(24.24f, to, Tol);

		// The rig travels one page (selection -> combat) while the split travels 1.5 pages:
		// on screen that is bottom edge -> middle.
		Assert.AreEqual(6.06f, HpStripMath.SweepY(from, to, 0f), Tol);
		Assert.AreEqual(15.15f, HpStripMath.SweepY(from, to, 0.5f), Tol);
		Assert.AreEqual(24.24f, HpStripMath.SweepY(from, to, 1f), Tol);
		Assert.AreEqual(0f, BoundaryOnScreen(HpStripMath.SweepY(from, to, 0f), SelectionY), Tol);
		Assert.AreEqual(3.03f, BoundaryOnScreen(HpStripMath.SweepY(from, to, 0.5f), SelectionY + PageH * 0.5f), Tol);
		Assert.AreEqual(6.06f, BoundaryOnScreen(HpStripMath.SweepY(from, to, 1f), CombatY), Tol);
	}

	[Test]
	public void Sweep_AtThePick_MatchesTheSelectionDwellLook()
	{
		// No jump at the pick: the dwell has the split at rest, and the sweep's first frame
		// puts the boundary on the same world line - the viewport's bottom edge.
		float rest = HpStripMath.PageTopY(ShopY, PageH);
		Assert.AreEqual(rest, HpStripMath.SweepY(rest, HpStripMath.BoundaryY(CombatY, PageH, 0.5f), 0f), Tol);
		Assert.AreEqual(0f, BoundaryOnScreen(rest, SelectionY), Tol);
	}

	[Test]
	public void Sweep_Overshoot_PassesTheTargetAndReturns()
	{
		float from = HpStripMath.PageTopY(ShopY, PageH);
		float to = HpStripMath.BoundaryY(CombatY, PageH, 0.5f);
		float atTarget = BoundaryOnScreen(HpStripMath.SweepY(from, to, 1f), CombatY);
		float atPeak = BoundaryOnScreen(HpStripMath.SweepY(from, to, 1.1f), CombatY + PageH * 0.1f);
		Assert.Greater(atPeak, atTarget, "the boundary overshoots past the middle with the camera");
		Assert.Less(atPeak, PageH, "and stays on screen at the peak");
	}

	[Test]
	public void Sweep_DirectShopToCombat_DescendsFromTheTopEdgeToTheMiddle()
	{
		// Legacy two-page topology (selection page disabled): combat sits one page above the
		// shop and the sweep halves it - red comes DOWN from the top edge.
		float combatY = ShopY + PageH;
		float from = HpStripMath.PageTopY(ShopY, PageH);
		float to = HpStripMath.BoundaryY(combatY, PageH, 0.5f);
		Assert.AreEqual(12.12f, to, Tol);
		Assert.AreEqual(12.12f, BoundaryOnScreen(HpStripMath.SweepY(from, to, 0f), ShopY), Tol);
		Assert.AreEqual(9.09f, BoundaryOnScreen(HpStripMath.SweepY(from, to, 0.5f), ShopY + PageH * 0.5f), Tol);
		Assert.AreEqual(6.06f, BoundaryOnScreen(HpStripMath.SweepY(from, to, 1f), combatY), Tol);
	}

	[Test]
	public void RestSplit_ShopIsAllPlayer_SelectionPageIsAllEnemy()
	{
		// R1 + R2: one split on the shop top edge gives both pages their color with no
		// second value and no animation code - leg1's camera travel reveals the red.
		float rest = HpStripMath.PageTopY(ShopY, PageH);
		foreach (float y in new[] { -6.06f, 0f, 6.06f - 1e-3f })
		{
			Assert.IsFalse(HpStripMath.IsEnemyRegion(y, rest), $"shop y={y} must stay player");
		}
		foreach (float y in new[] { 6.06f, 12.12f, 18.18f, 24.24f })
		{
			Assert.IsTrue(HpStripMath.IsEnemyRegion(y, rest), $"y={y} at or above the rest split must be enemy");
		}
	}

	[Test]
	public void AfterTheSweep_SelectionSlotIsAllPlayer_WhateverTheShare()
	{
		// R7/R8: once the boundary is on the combat page, the selection slot below it is player
		// for every final ratio - so the return never passes a red page.
		foreach (float share in new[] { 0f, 0.3f, 0.5f, 1f })
		{
			float boundary = HpStripMath.BoundaryY(CombatY, PageH, share);
			Assert.IsFalse(HpStripMath.IsEnemyRegion(6.06f, boundary), $"share {share}");
			Assert.IsFalse(HpStripMath.IsEnemyRegion(12.12f, boundary), $"share {share}");
			Assert.IsFalse(HpStripMath.IsEnemyRegion(18.18f - 1e-3f, boundary), $"share {share}");
		}
	}

	[Test]
	public void Return_BoundaryStaysAboveTheViewportUntilTheShopResets()
	{
		// Result keeps the final ratio (R6); the reset happens on a settled shop, where the
		// stale boundary is already off-screen - so the swap is never seen.
		foreach (float share in new[] { 0f, 0.2f, 0.5f, 1f })
		{
			float boundary = HpStripMath.BoundaryY(CombatY, PageH, share);
			float atSelection = BoundaryOnScreen(boundary, SelectionY);
			Assert.GreaterOrEqual(atSelection, PageH - Tol, $"share {share}: viewport fully on the selection slot");
			Assert.Greater(BoundaryOnScreen(boundary, ShopY), PageH, $"share {share}: shop landing");
		}
	}

	[Test]
	public void IsEnemyRegion_IsAtOrAboveTheSplit()
	{
		Assert.IsTrue(HpStripMath.IsEnemyRegion(24.24f, 24.24f));
		Assert.IsTrue(HpStripMath.IsEnemyRegion(30f, 24.24f));
		Assert.IsFalse(HpStripMath.IsEnemyRegion(24.23f, 24.24f));
	}

	[Test]
	public void SheetSortingOrder_SitsBelowTheGlobalCanvas()
	{
		// The Global Canvas is -1; an order-0 sheet with alpha-1 output draws after it and
		// covers it - the bug this strip replaces.
		Assert.Less(HpStripMath.SheetSortingOrder, -1);
	}

	[Test]
	public void BandForShareRange_PlayerDamage_CoversTheLostChunkAboveTheNewBoundary()
	{
		// Player 50% -> 30%: the lost chunk sits between the new and old boundaries, and its
		// LOWER edge is the new boundary (the collapse pivot the band shrinks into).
		HpStripMath.BandForShareRange(CombatY, PageH, 0.5f, 0.3f, out float y0, out float y1);
		Assert.AreEqual(HpStripMath.BoundaryY(CombatY, PageH, 0.3f), y0, Tol, "lower edge = new boundary");
		Assert.AreEqual(HpStripMath.BoundaryY(CombatY, PageH, 0.5f), y1, Tol, "upper edge = old boundary");
	}

	[Test]
	public void BandForShareRange_EnemyDamage_UsesTheNewBoundaryAsTheCollapsePivot()
	{
		// The player share rises when the enemy loses HP: the band's TOP edge is the new
		// boundary, so the enemy ghost collapses upward into it.
		HpStripMath.BandForShareRange(CombatY, PageH, 0.5f, 0.7f, out float y0, out float y1);
		Assert.AreEqual(HpStripMath.BoundaryY(CombatY, PageH, 0.5f), y0, Tol, "lower edge = old boundary");
		Assert.AreEqual(HpStripMath.BoundaryY(CombatY, PageH, 0.7f), y1, Tol, "upper edge = new boundary");
	}

	[Test]
	public void ShakeStrengthPx_ClampsToTheCanvasBarBounds()
	{
		Assert.AreEqual(2f, HpStripMath.ShakeStrengthPx(0.001f, 1920f, 0.12f, 2f, 14f), Tol, "tiny hit floors at 2 px");
		Assert.AreEqual(14f, HpStripMath.ShakeStrengthPx(0.5f, 1920f, 0.12f, 2f, 14f), Tol, "big hit caps at 14 px");
		Assert.AreEqual(12f, HpStripMath.ShakeStrengthPx(0.1f, 1000f, 0.12f, 2f, 14f), Tol, "mid hit keeps the formula");
	}

	[Test]
	public void OutBackPeakFraction_MatchesTheOldOutBackAmplitude()
	{
		Assert.AreEqual(0f, HpStripMath.OutBackPeakFraction(0f), Tol, "amplitude 0 never passes the target");
		Assert.AreEqual(0.25f, HpStripMath.OutBackPeakFraction(3f), Tol, "amplitude 3 peaks 25% past the target");
		Assert.AreEqual(0.09983f, HpStripMath.OutBackPeakFraction(1.7f), 1e-4f, "the canvas bar's amplitude peaks ~10%");
		Assert.AreEqual(0.037037f, HpStripMath.OutBackPeakFraction(1f), 1e-4f, "the old amplitude-1 settle was 3.7%");
		Assert.Less(HpStripMath.OutBackPeakFraction(1f), HpStripMath.OutBackPeakFraction(3f), "more overshoot = higher peak");
	}

	[Test]
	public void OvershootOverrunWorld_SmallHpStep_UsesTheScreenPixelFloor()
	{
		const float screenHeight = 1080f;
		float floorWorld = HpStripMath.ScreenPxToWorld(14f, PageH, screenHeight);
		Assert.AreEqual(14f / 1080f * PageH, floorWorld, Tol, "14 real screen px of the page height");
		// One point of damage on the 21/46 probe moves the boundary 1/46 of the page (~23.5 px
		// at 1080p); a 3-amplitude OutBack would only peek ~5.9 px past the target.
		float onePointTravel = PageH / 46f;
		float small = HpStripMath.OvershootOverrunWorld(onePointTravel, 3f, PageH, 14f, screenHeight);
		Assert.AreEqual(floorWorld, small, Tol, "the pixel floor wins for a small HP step");
		Assert.AreEqual(small, HpStripMath.OvershootOverrunWorld(-onePointTravel, 3f, PageH, 14f, screenHeight), Tol, "a heal overshoots by the same magnitude");
		// Four points move the boundary 4/46 of the page; 25% of that (~23.5 px) clears the floor.
		float fourPointTravel = 4f * PageH / 46f;
		Assert.AreEqual(fourPointTravel * 0.25f, HpStripMath.OvershootOverrunWorld(fourPointTravel, 3f, PageH, 14f, screenHeight), 1e-4f, "large steps keep the proportional peak");
		Assert.AreEqual(0f, HpStripMath.OvershootOverrunWorld(onePointTravel, 0f, PageH, 14f, screenHeight), Tol, "overshoot 0 disables the bounce and the floor");
		Assert.AreEqual(0f, HpStripMath.OvershootOverrunWorld(0f, 3f, PageH, 14f, screenHeight), Tol, "no travel, no overshoot");
		Assert.AreEqual(7f / 1080f * PageH, HpStripMath.ScreenPxToWorld(7f, PageH, 1080f), Tol, "fewer screen px = less world");
		Assert.AreEqual(0f, HpStripMath.ScreenPxToWorld(14f, PageH, 0f), Tol, "no viewport height reads as 0");
	}

	[Test]
	public void DamageGhostBand_StaysFlushWithSplit_ThroughOvershootAndShake()
	{
		const float ghostHoldDelay = 0.35f;
		const float ghostCollapseDuration = 0.43f;
		const float screenHeight = 1080f;
		// Player takes 1 damage on a 21/46 pool (small step, floor-governed overshoot) and 4
		// damage (proportional overshoot); also cover the mirror enemy-damage case.
		foreach (bool playerSide in new[] { true, false })
		{
			foreach (float mag in new[] { 1f / 46f, 4f / 46f })
			{
				float oldShare = 0.5f;
				float newShare = playerSide ? oldShare - mag : oldShare + mag;
				HpStripMath.BandForShareRange(CombatY, PageH, oldShare, newShare, out float bandY0, out float bandY1);
				float collapseY = playerSide ? bandY0 : bandY1;
				float startY = HpStripMath.BoundaryY(CombatY, PageH, oldShare);
				float targetY = HpStripMath.BoundaryY(CombatY, PageH, newShare);
				float shareDelta = mag;

				float initFarY = playerSide ? bandY1 : bandY0;
				for (float t = 0f; t <= ghostHoldDelay + ghostCollapseDuration; t += 1f / 240f)
				{
					float baseY = SettleBoundaryAt(t, startY, targetY, screenHeight);
					float shake = ShakeOffsetAt(t, shareDelta, screenHeight);
					float splitY = baseY + shake;
					float farY = initFarY;
					if (t >= ghostHoldDelay)
					{
						float u = Mathf.Clamp01((t - ghostHoldDelay) / ghostCollapseDuration);
						farY = Mathf.LerpUnclamped(initFarY, collapseY, u * u); // InQuad, matching PlayDamage
					}
					HpStripMath.DamageGhostBandBounds(collapseY, farY, splitY, out float y0, out float y1);

					Assert.LessOrEqual(y0, splitY + Tol,
						$"side={(playerSide ? "player" : "enemy")} t={t:0.000}: gap below band (y0={y0}, split={splitY})");
					Assert.GreaterOrEqual(y1, splitY - Tol,
						$"side={(playerSide ? "player" : "enemy")} t={t:0.000}: gap above band (y1={y1}, split={splitY})");
					Assert.LessOrEqual(y0, y1 + Tol, "band never inverts");
					if (splitY >= Mathf.Min(collapseY, farY) - Tol && splitY <= Mathf.Max(collapseY, farY) + Tol)
					{
						Assert.AreEqual(Mathf.Min(collapseY, farY), y0, Tol, "split inside nominal band leaves lower edge on the tween");
						Assert.AreEqual(Mathf.Max(collapseY, farY), y1, Tol, "split inside nominal band leaves upper edge on the tween");
					}
				}
			}
		}
	}

	[Test]
	public void DamageGhostBandBounds_HullBounds_Goldens()
	{
		HpStripMath.DamageGhostBandBounds(10f, 14f, 12f, out float y0, out float y1);
		Assert.AreEqual(10f, y0, Tol);
		Assert.AreEqual(14f, y1, Tol, "nominal band unchanged while split is inside");

		HpStripMath.DamageGhostBandBounds(10f, 14f, 8f, out y0, out y1);
		Assert.AreEqual(8f, y0, Tol, "player-side overshoot below anchor pulls lower edge with split");
		Assert.AreEqual(14f, y1, Tol, "far edge stays on its tween");

		HpStripMath.DamageGhostBandBounds(10f, 14f, 17f, out y0, out y1);
		Assert.AreEqual(10f, y0, Tol);
		Assert.AreEqual(17f, y1, Tol, "split never sits above the band in a colored sliver");

		HpStripMath.DamageGhostBandBounds(14f, 10f, 16f, out y0, out y1);
		Assert.AreEqual(10f, y0, Tol);
		Assert.AreEqual(16f, y1, Tol, "enemy-side band extends up to an overshooting split regardless of argument order");

		HpStripMath.DamageGhostBandBounds(5f, 5f, 9f, out y0, out y1);
		Assert.AreEqual(5f, y0, Tol);
		Assert.AreEqual(9f, y1, Tol, "collapsed band still straddles the split and never inverts");
	}

	[Test]
	public void DamageGhost_DefaultAlpha_IsOpaqueAndSeparateFromHeal()
	{
		GameObject go = new GameObject("HpStripAlphaTest");
		go.SetActive(false);
		try
		{
			HpStripPresenter presenter = go.AddComponent<HpStripPresenter>();
			Assert.AreEqual(1f, presenter.ghostBaseAlpha, Tol, "damage ghost holds solid white, not 0.8 pink");
			Assert.AreEqual(0.75f, presenter.healFlashAlpha, Tol, "heal overlay keeps its own alpha");
			Assert.GreaterOrEqual(presenter.ghostHoldDelay, presenter.shakeDuration,
				"with default timings the shake ends before the damage ghost collapse starts");
		}
		finally
		{
			Object.DestroyImmediate(go);
		}
	}

	[Test]
	public void ShakeSplit_StrengthWorld_MatchesRealScreenPixels()
	{
		GameObject stripGo = new GameObject("ShakeStripTest");
		stripGo.SetActive(false);
		GameObject presenterGo = new GameObject("ShakePresenterTest");
		presenterGo.SetActive(false);
		BindingFlags flags = BindingFlags.NonPublic | BindingFlags.Instance;
		try
		{
			WorldTopoBackground strip = stripGo.AddComponent<WorldTopoBackground>();
			Assert.IsFalse(strip.Ready, "inactive test strip must not run Awake or build a quad");
			typeof(WorldTopoBackground).GetField("_pageHeight", flags).SetValue(strip, PageH);

			HpStripPresenter presenter = presenterGo.AddComponent<HpStripPresenter>();
			typeof(HpStripPresenter).GetField("_strip", flags).SetValue(presenter, strip);
			MethodInfo shakeSplit = typeof(HpStripPresenter).GetMethod("ShakeSplit", flags);
			Assert.IsNotNull(shakeSplit);

			foreach (float shareDelta in new[] { 0.002f, 0.03f, 0.5f })
			{
				shakeSplit.Invoke(presenter, new object[] { shareDelta });
				float strengthPx = HpStripMath.ShakeStrengthPx(shareDelta, Screen.width, presenter.shakeAmplitudeFactor, presenter.shakeMinPx, presenter.shakeMaxPx);
				float strengthWorld = (float)typeof(HpStripPresenter).GetField("_shakeStrengthWorld", flags).GetValue(presenter);
				Assert.Greater(Screen.height, 0);
				float expectedWorld = HpStripMath.ScreenPxToWorld(strengthPx, PageH, Screen.height);
				Assert.AreEqual(expectedWorld, strengthWorld, 1e-5f, "shake amplitude uses ScreenPxToWorld with Screen.height, not demo 740 px");
				float recoveredPx = strengthWorld * Screen.height / PageH;
				Assert.AreEqual(strengthPx, recoveredPx, 1e-2f,
					$"strengthPx={strengthPx} must span the same real screen px at Screen.height={Screen.height} (got {recoveredPx})");
			}
		}
		finally
		{
			Object.DestroyImmediate(presenterGo);
			Object.DestroyImmediate(stripGo);
		}
	}

	[Test]
	public void DamageGhostBand_PresenterAnchor_TracksSplitAndClearsWithGhostEdge()
	{
		GameObject go = new GameObject("HpStripAnchorTest");
		go.SetActive(false);
		BindingFlags flags = BindingFlags.NonPublic | BindingFlags.Instance;
		try
		{
			HpStripPresenter presenter = go.AddComponent<HpStripPresenter>();
			FieldInfo anchorField = typeof(HpStripPresenter).GetField("_damageGhostAnchorPlayerY", flags);
			Assert.IsNotNull(anchorField, "presenter must track the damage ghost collapse anchor");
			MethodInfo compute = typeof(HpStripPresenter).GetMethod("ComputeDamageGhostBand", flags);
			Assert.IsNotNull(compute, "presenter must expose its damage band computation");
			MethodInfo clearEdge = typeof(HpStripPresenter).GetMethod("ClearGhostEdge", flags);
			Assert.IsNotNull(clearEdge);

			object[] args = new object[] { true, 24f, 0f, 0f };
			Assert.IsFalse((bool)compute.Invoke(presenter, args), "no anchor -> no active damage ghost");

			anchorField.SetValue(presenter, 22f);
			typeof(HpStripPresenter).GetField("_ghostPlayerY1", flags).SetValue(presenter, 26f);

			args = new object[] { true, 24f, 0f, 0f };
			Assert.IsTrue((bool)compute.Invoke(presenter, args));
			Assert.AreEqual(22f, (float)args[2], Tol, "split inside nominal band leaves pivot untouched");
			Assert.AreEqual(26f, (float)args[3], Tol, "far edge stays on the collapse tween");

			args = new object[] { true, 19f, 0f, 0f };
			Assert.IsTrue((bool)compute.Invoke(presenter, args));
			Assert.AreEqual(19f, (float)args[2], Tol, "overshoot below the pivot pulls the near edge down with the split");
			Assert.AreEqual(26f, (float)args[3], Tol, "far edge does not jump while split is outside the band");

			args = new object[] { true, 29f, 0f, 0f };
			Assert.IsTrue((bool)compute.Invoke(presenter, args));
			Assert.AreEqual(22f, (float)args[2], Tol);
			Assert.AreEqual(29f, (float)args[3], Tol, "band never leaves a colored gap above itself either");

			FieldInfo enemyAnchor = typeof(HpStripPresenter).GetField("_damageGhostAnchorEnemyY", flags);
			Assert.IsNotNull(enemyAnchor);
			enemyAnchor.SetValue(presenter, 28f);
			typeof(HpStripPresenter).GetField("_ghostEnemyY0", flags).SetValue(presenter, 24f);
			object[] eArgs = new object[] { false, 31f, 0f, 0f };
			Assert.IsTrue((bool)compute.Invoke(presenter, eArgs));
			Assert.AreEqual(24f, (float)eArgs[2], Tol);
			Assert.AreEqual(31f, (float)eArgs[3], Tol, "enemy damage band reaches up to an overshooting split");

			typeof(HpStripPresenter).GetField("_ghostEdgePlayer", flags).SetValue(presenter, 0.5f);
			clearEdge.Invoke(presenter, new object[] { true });
			Assert.IsNull(anchorField.GetValue(presenter), "ClearGhostEdge drops the damage anchor too");
			Assert.IsNull(typeof(HpStripPresenter).GetField("_ghostEdgePlayer", flags).GetValue(presenter));
		}
		finally
		{
			Object.DestroyImmediate(go);
		}
	}

	private static float SettleBoundaryAt(float t, float startY, float targetY, float screenHeight)
	{
		const float duration = 0.35f;
		const float hold = 0.05f;
		float travel = targetY - startY;
		float overrun = HpStripMath.OvershootOverrunWorld(travel, 3f, PageH, 14f, screenHeight);
		float peakY = targetY + Mathf.Sign(travel) * overrun;
		float motion = duration - hold;
		float rise = motion * 0.5f;
		float settle = motion - rise;
		if (t <= rise)
		{
			float u = rise > 0f ? t / rise : 1f;
			return Mathf.LerpUnclamped(startY, peakY, 1f - (1f - u) * (1f - u));
		}
		if (t <= rise + hold)
		{
			return peakY;
		}
		float v = Mathf.Clamp01((t - rise - hold) / settle);
		float ease = -(Mathf.Cos(Mathf.PI * v) - 1f) * 0.5f;
		return Mathf.LerpUnclamped(peakY, targetY, ease);
	}

	private static float ShakeOffsetAt(float t, float shareDelta, float screenHeight)
	{
		const float shakeDuration = 0.32f;
		if (t >= shakeDuration)
		{
			return 0f;
		}
		float u = t / shakeDuration;
		float strengthPx = HpStripMath.ShakeStrengthPx(shareDelta, 1920f, 0.12f, 2f, 14f);
		float strengthWorld = HpStripMath.ScreenPxToWorld(strengthPx, PageH, screenHeight);
		return strengthWorld * (1f - u) * Mathf.Sin(u * Mathf.PI * 2f * 10f);
	}

	private static float BoundaryOnScreen(float splitY, float rigY)
	{
		return HpStripMath.BoundaryScreenY(splitY, rigY, PageH);
	}
}
