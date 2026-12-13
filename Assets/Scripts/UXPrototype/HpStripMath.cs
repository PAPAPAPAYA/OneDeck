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
