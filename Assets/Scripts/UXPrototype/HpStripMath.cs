using UnityEngine;

/// <summary>
/// Pure math for the cross-page HP strip (plan-hp-strip-2026-12-13): the world topo sheet's
/// color regions. Everything here mirrors the shader so EditMode goldens can pin the
/// choreography without a camera. World Y; one page = the orthographic camera's full vertical
/// view. The player region is BELOW the split, the enemy region above it.
/// </summary>
public static class HpStripMath
{
	/// <summary>
	/// Sorting order of the strip quad. It must sit below every canvas: the Global Canvas is
	/// -1, and an order-0 sheet with alpha-1 output draws after it and covers it.
	/// </summary>
	public const int SheetSortingOrder = -2;

	public static float PageBottomY(float pageOriginY, float pageHeight)
	{
		return pageOriginY - 0.5f * pageHeight;
	}

	public static float PageTopY(float pageOriginY, float pageHeight)
	{
		return pageOriginY + 0.5f * pageHeight;
	}

	/// <summary>
	/// Split between the player (below) and enemy (above) regions for a player share of the
	/// page combat plays on. The share is clamped: 0 = the page is all enemy, 1 = all player.
	/// </summary>
	public static float BoundaryY(float pageOriginY, float pageHeight, float playerShare)
	{
		return PageBottomY(pageOriginY, pageHeight) + Mathf.Clamp01(playerShare) * pageHeight;
	}

	/// <summary>
	/// Player share of two HP values. NaN when both are zero - that is "no reading", never a
	/// 50/50 situation.
	/// </summary>
	public static float PlayerShare(int playerHp, int enemyHp)
	{
		int total = playerHp + enemyHp;
		return total > 0 ? (float)playerHp / total : float.NaN;
	}

	/// <summary>
	/// World band covered by a share range: the chunk a hit removed or a heal regained.
	/// Y0 is the lower edge and Y1 the upper one, so the fragment can draw it without ordering.
	/// </summary>
	public static void BandForShareRange(float pageOriginY, float pageHeight, float fromShare, float toShare, out float y0, out float y1)
	{
		y0 = BoundaryY(pageOriginY, pageHeight, Mathf.Min(fromShare, toShare));
		y1 = BoundaryY(pageOriginY, pageHeight, Mathf.Max(fromShare, toShare));
	}

	/// <summary>
	/// Hit-shake strength in screen pixels: the canvas bar's formula (share delta x width x
	/// factor), clamped. The presenter converts it to world units with ScreenPxToWorld and
	/// Screen.height (real viewport pixels, never demo pixels).
	/// </summary>
	public static float ShakeStrengthPx(float shareDelta, float screenWidthPx, float amplitudeFactor, float minPx, float maxPx)
	{
		return Mathf.Clamp(shareDelta * screenWidthPx * amplitudeFactor, minPx, maxPx);
	}

	/// <summary>
	/// Peak of DOTween's OutBack curve past its end value, as a fraction of the travel, for an
	/// amplitude parameter. The boundary settle reuses this fraction so "overshoot" keeps the
	/// meaning it had when the settle was a single OutBack tween.
	/// </summary>
	public static float OutBackPeakFraction(float overshoot)
	{
		float s = Mathf.Max(0f, overshoot);
		if (s <= 0f)
		{
			return 0f;
		}
		float u = -2f * s / (3f * (s + 1f));
		return (s + 1f) * u * u * u + s * u * u;
	}

	/// <summary>World units spanned by a count of viewport-height pixels on one page.</summary>
	public static float ScreenPxToWorld(float screenPx, float pageHeightWorld, float screenHeightPx)
	{
		if (screenHeightPx <= 0f)
		{
			return 0f;
		}
		return screenPx / screenHeightPx * pageHeightWorld;
	}

	/// <summary>
	/// World Y a boundary settle overshoots its target by: the OutBack-equivalent share of the
	/// travel, floored at minOvershootScreenPx so small HP steps still produce a readable
	/// overshoot past the target. 0 = no overshoot. The floor is in real viewport pixels, not
	/// demo pixels.
	/// </summary>
	public static float OvershootOverrunWorld(float travelWorld, float overshoot, float pageHeightWorld, float minOvershootScreenPx, float screenHeightPx)
	{
		if (overshoot <= 0f || travelWorld == 0f)
		{
			return 0f;
		}
		float proportional = Mathf.Abs(travelWorld) * OutBackPeakFraction(overshoot);
		float floor = ScreenPxToWorld(Mathf.Max(0f, minOvershootScreenPx), pageHeightWorld, screenHeightPx);
		return Mathf.Max(proportional, floor);
	}

	/// <summary>
	/// Bounds of an active damage ghost band with the live split inside the band so settle
	/// overshoot or shake never exposes a region-colored gap between the split and the band.
	/// The bounds are the interval hull of the collapse anchor, the tween-driven far edge and
	/// the split: while the split stays inside the nominal band the tween curve is unchanged,
	/// and whichever edge the split leaves through extends to follow it.
	/// </summary>
	public static void DamageGhostBandBounds(float pivotY, float farEdgeY, float splitY, out float y0, out float y1)
	{
		y0 = Mathf.Min(Mathf.Min(pivotY, farEdgeY), splitY);
		y1 = Mathf.Max(Mathf.Max(pivotY, farEdgeY), splitY);
	}

	/// <summary>
	/// Progress of a one-page camera travel, read back from the rig's eased position.
	/// Unclamped: the shared OutBack ease overshoots past 1 and callers must see it.
	/// </summary>
	public static float TravelProgress(float rigY, float travelFromRigY, float pageHeight)
	{
		return (rigY - travelFromRigY) / pageHeight;
	}

	/// <summary>Split during the push-up sweep for a travel progress.</summary>
	public static float SweepY(float fromY, float toY, float travelProgress)
	{
		return Mathf.LerpUnclamped(fromY, toY, travelProgress);
	}

	/// <summary>Split height above the viewport bottom, in world units, for a camera at rigY.</summary>
	public static float BoundaryScreenY(float splitY, float rigY, float pageHeight)
	{
		return splitY - PageBottomY(rigY, pageHeight);
	}

	/// <summary>CPU mirror of the shader region test.</summary>
	public static bool IsEnemyRegion(float y, float splitY)
	{
		return y >= splitY;
	}
}
