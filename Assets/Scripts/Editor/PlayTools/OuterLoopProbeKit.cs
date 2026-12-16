using System;
using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;

namespace OneDeckPlayTools
{
	/// <summary>One sampled transform/vector channel (unscaled time, one row per frame).</summary>
	public sealed class OuterLoopVectorTrack
	{
		public string name;
		public Func<Vector3> sample;
		public Vector3 rest;
		public readonly List<float> times = new List<float>();
		public readonly List<Vector3> values = new List<Vector3>();

		public float PeakDistanceFromRest()
		{
			float max = 0f;
			for (int i = 0; i < values.Count; i++) max = Mathf.Max(max, (values[i] - rest).magnitude);
			return max;
		}

		public float EndDistanceFromRest()
		{
			if (values.Count == 0) return 0f;
			return (values[values.Count - 1] - rest).magnitude;
		}
	}

	/// <summary>Bounded wait helper; assign it to a variable and yield return Run(...), then read ok.</summary>
	public sealed class OuterLoopWait
	{
		public bool ok;
		public float elapsed;

		public IEnumerator Run(Func<bool> predicate, float timeoutSeconds)
		{
			float start = Time.unscaledTime;
			ok = predicate();
			while (!ok && Time.unscaledTime - start <= timeoutSeconds)
			{
				yield return null;
				ok = predicate();
			}
			elapsed = Time.unscaledTime - start;
		}
	}

	/// <summary>
	/// Play-mode probe primitives. Pointer drivers call the production private handlers through
	/// reflection (T2): they exercise the same world action, label swap, hover lift and deny wiggle
	/// bodies as OnMouse input, but do not prove collider hit testing or the real OS wheel path.
	/// </summary>
	public static class OuterLoopProbeKit
	{
		public static void Hover(PhysButton button, bool enter)
		{
			if (button == null) throw new ArgumentNullException("button");
			OuterLoopPlayReflection.Call(button, enter ? "PointerEnterCommon" : "PointerExitCommon");
		}

		public static void PressOnly(PhysButton button)
		{
			if (button == null) throw new ArgumentNullException("button");
			OuterLoopPlayReflection.Call(button, "OnMouseDown");
			OuterLoopPlayReflection.Call(button, "FinishPress", true);
		}

		public static void Click(PhysButton button)
		{
			Hover(button, true);
			PressOnly(button);
			// Exit after the press: a synthetic pointer left over a borrowed button makes the next
			// reseed's SetDisabled(false) restore the hover pose and pollutes the rest reference
			// of a later VisualOffsetTrack (OLM-8c).
			Hover(button, false);
		}

		public static void Flip(GameObject item)
		{
			if (item == null) throw new ArgumentNullException("item");
			ShopSettleFlipCard flip = item.GetComponent<ShopSettleFlipCard>();
			if (flip == null) throw new InvalidOperationException("No ShopSettleFlipCard on " + item.name);
			OuterLoopPlayReflection.Call(flip, "OnMouseDown");
		}

		public static IEnumerator Sleep(float seconds)
		{
			float end = Time.unscaledTime + seconds;
			while (Time.unscaledTime < end) yield return null;
		}

		/// <summary>Samples every track once per frame for seconds (unscaled time).</summary>
		public static IEnumerator Sample(float seconds, params OuterLoopVectorTrack[] tracks)
		{
			float end = Time.unscaledTime + seconds;
			while (Time.unscaledTime < end)
			{
				float t = Time.unscaledTime;
				for (int i = 0; i < tracks.Length; i++)
				{
					if (tracks[i] == null || tracks[i].sample == null) continue;
					tracks[i].times.Add(t);
					tracks[i].values.Add(tracks[i].sample());
				}
				yield return null;
			}
			float final = Time.unscaledTime;
			for (int i = 0; i < tracks.Length; i++)
			{
				if (tracks[i] == null || tracks[i].sample == null) continue;
				tracks[i].times.Add(final);
				tracks[i].values.Add(tracks[i].sample());
			}
		}

		public static OuterLoopVectorTrack VisualOffsetTrack(PhysButton button, string name)
		{
			if (button == null) throw new ArgumentNullException("button");
			Transform visual = OuterLoopPlayReflection.GetField<Transform>(button, "_visualGroup");
			var track = new OuterLoopVectorTrack
			{
				name = name,
				sample = () => visual != null ? visual.localPosition : Vector3.zero
			};
			if (visual != null) track.rest = visual.localPosition;
			return track;
		}

		public static PhysButton LeaveButton()
		{
			return ShopChrome.FindLeaveShopButton();
		}

		public static List<PhysButton> PackButtons()
		{
			if (ShopSettleMode.Me == null) return new List<PhysButton>();
			return OuterLoopPlayReflection.GetField<List<PhysButton>>(ShopSettleMode.Me, "_packButtons");
		}

		public static List<TextMeshPro> PackLabels()
		{
			if (ShopSettleMode.Me == null) return new List<TextMeshPro>();
			return OuterLoopPlayReflection.GetField<List<TextMeshPro>>(ShopSettleMode.Me, "_packLabels");
		}

		/// <summary>Live spread objects (cards first, then roster tiles); exclude destroyed entries.</summary>
		public static List<GameObject> SpreadItems()
		{
			var result = new List<GameObject>();
			if (ShopSettleMode.Me == null) return result;
			List<GameObject> cards = OuterLoopPlayReflection.GetField<List<GameObject>>(ShopSettleMode.Me, "_cards");
			List<GameObject> tiles = OuterLoopPlayReflection.GetField<List<GameObject>>(ShopSettleMode.Me, "_tiles");
			if (cards != null) foreach (GameObject go in cards) if (go != null) result.Add(go);
			if (tiles != null) foreach (GameObject go in tiles) if (go != null) result.Add(go);
			return result;
		}
	}
}
