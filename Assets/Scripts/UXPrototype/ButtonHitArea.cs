using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Pure geometry source of truth for the unified button hit area: static rest-face
/// footprint expanded by HitPadWorld on every side, with pairwise midpoint-tangent
/// retreat between overlapping neighbours (never shrinking inside the rest face).
/// Kept free of scene/physics queries so EditMode tests can verify the exact math.
/// </summary>
public static class ButtonHitArea
{
	public const float HitPadWorld = 0.12f;

	/// <summary>
	/// Unified pill corner radius in world units: every ResultPillButton Face/Shadow locks its
	/// 9-slice corners to this screen circle so code-built capsules match the world buttons'
	/// corner look at any canvas scale (Plan A ruling 2027-01-01).
	/// </summary>
	public const float CornerRadiusWorld = 0.20f;

	/// <summary>Reference world camera orthographic half-height used to project world padding into uGUI reference pixels.</summary>
	public const float ReferenceCameraHalfHeight = 6.06f;

	public const float OverlapTolerance = 1e-4f;

	public static Rect ComputeDesiredRect(Vector2 center, Vector2 faceSize, float pad)
	{
		Vector2 size = faceSize + new Vector2(pad * 2f, pad * 2f);
		return new Rect(center - size * 0.5f, size);
	}

	public static Rect ComputeDesiredWorldRect(Vector2 faceCenterWorld, Vector2 faceSizeWorld, float padWorld)
	{
		return ComputeDesiredRect(faceCenterWorld, faceSizeWorld, padWorld);
	}

	/// <summary>
	/// Converts a canvas scale factor and screen height into uGUI reference pixels
	/// matching HitPadWorld world units on the orthographic reference camera.
	/// </summary>
	public static float ComputePillPadRef(float canvasScaleFactor, float screenHeight)
	{
		float refPxPerWorldUnit = Mathf.Max(1f, screenHeight) / (2f * ReferenceCameraHalfHeight);
		return HitPadWorld * refPxPerWorldUnit / Mathf.Max(0.01f, canvasScaleFactor);
	}

	/// <summary>
	/// Converts a world rect into a root-local BoxCollider2D offset/size pair using the
	/// root world position and lossy scale (buttons have no root rotation).
	/// </summary>
	public static void ComputeLocalColliderFromWorldRect(Rect worldRect, Vector3 rootWorldPos,
		Vector3 rootLossyScale, out Vector2 offset, out Vector2 size)
	{
		float ax = SafeAbsScale(rootLossyScale.x);
		float ay = SafeAbsScale(rootLossyScale.y);
		float sx = Mathf.Abs(rootLossyScale.x) < 1e-6f ? 1f : rootLossyScale.x;
		float sy = Mathf.Abs(rootLossyScale.y) < 1e-6f ? 1f : rootLossyScale.y;
		size = new Vector2(worldRect.width / ax, worldRect.height / ay);
		offset = new Vector2((worldRect.center.x - rootWorldPos.x) / sx,
			(worldRect.center.y - rootWorldPos.y) / sy);
	}

	public static Rect ToWorldRect(Vector3 rootWorldPos, Vector3 rootLossyScale, Vector2 localOffset, Vector2 localSize)
	{
		Vector2 size = new Vector2(localSize.x * SafeAbsScale(rootLossyScale.x), localSize.y * SafeAbsScale(rootLossyScale.y));
		Vector2 center = new Vector2(rootWorldPos.x + localOffset.x * rootLossyScale.x,
			rootWorldPos.y + localOffset.y * rootLossyScale.y);
		return new Rect(center - size * 0.5f, size);
	}

	/// <summary>
	/// Deterministic Gauss-Seidel relaxation over pairs in input order. A pair resolves
	/// only when both entries are enabled; disabled entries keep their desired rect and
	/// never pull a live neighbour's expansion back. Both sides meet at the midpoint of
	/// their overlapping span, clamped to their own faceRect so the face is never invaded.
	/// </summary>
	public static List<Rect> ResolveNonOverlap(IList<Rect> desiredRects, IList<Rect> faceRects, IList<bool> enabled, int maxRounds = 12)
	{
		var result = new List<Rect>(desiredRects.Count);
		for (int i = 0; i < desiredRects.Count; i++) result.Add(desiredRects[i]);

		for (int round = 0; round < maxRounds; round++)
		{
			bool moved = false;
			for (int i = 0; i < result.Count; i++)
			{
				for (int j = i + 1; j < result.Count; j++)
				{
					if (enabled != null && (!IsEnabled(enabled, i) || !IsEnabled(enabled, j))) continue;
					Rect a = result[i];
					Rect b = result[j];
					float overlapX = Mathf.Min(a.xMax, b.xMax) - Mathf.Max(a.xMin, b.xMin);
					float overlapY = Mathf.Min(a.yMax, b.yMax) - Mathf.Max(a.yMin, b.yMin);
					if (overlapX <= OverlapTolerance || overlapY <= OverlapTolerance) continue;

					if (overlapX <= overlapY)
					{
						bool iLeft = a.center.x < b.center.x || (Mathf.Abs(a.center.x - b.center.x) <= 1e-6f && i < j);
						Rect left = iLeft ? a : b;
						Rect right = iLeft ? b : a;
						int li = iLeft ? i : j;
						int ri = iLeft ? j : i;
						float mid = 0.5f * (Mathf.Max(left.xMin, right.xMin) + Mathf.Min(left.xMax, right.xMax));
						float leftMax = Mathf.Max(faceRects[li].xMax, Mathf.Min(left.xMax, mid));
						float rightMin = Mathf.Min(faceRects[ri].xMin, Mathf.Max(right.xMin, mid));
						Rect nextLeft = new Rect(left.xMin, left.yMin, Mathf.Max(faceRects[li].width, leftMax - left.xMin), left.height);
						Rect nextRight = new Rect(rightMin, right.yMin, Mathf.Max(faceRects[ri].width, right.xMax - rightMin), right.height);
						if (iLeft) { result[i] = nextLeft; result[j] = nextRight; }
						else { result[j] = nextLeft; result[i] = nextRight; }
					}
					else
					{
						bool iBelow = a.center.y < b.center.y || (Mathf.Abs(a.center.y - b.center.y) <= 1e-6f && i < j);
						Rect bottom = iBelow ? a : b;
						Rect top = iBelow ? b : a;
						int bi = iBelow ? i : j;
						int ti = iBelow ? j : i;
						float mid = 0.5f * (Mathf.Max(bottom.yMin, top.yMin) + Mathf.Min(bottom.yMax, top.yMax));
						float bottomMax = Mathf.Max(faceRects[bi].yMax, Mathf.Min(bottom.yMax, mid));
						float topMin = Mathf.Min(faceRects[ti].yMin, Mathf.Max(top.yMin, mid));
						Rect nextBottom = new Rect(bottom.xMin, bottom.yMin, bottom.width, Mathf.Max(faceRects[bi].height, bottomMax - bottom.yMin));
						Rect nextTop = new Rect(top.xMin, topMin, top.width, Mathf.Max(faceRects[ti].height, top.yMax - topMin));
						if (iBelow) { result[i] = nextBottom; result[j] = nextTop; }
						else { result[j] = nextBottom; result[i] = nextTop; }
					}
					moved = true;
				}
			}
			if (!moved) break;
		}
		return result;
	}

	private static bool IsEnabled(IList<bool> enabled, int index)
	{
		return index >= enabled.Count || enabled[index];
	}

	private static float SafeAbsScale(float scale)
	{
		float abs = Mathf.Abs(scale);
		return abs < 1e-6f ? 1e-6f : abs;
	}
}
