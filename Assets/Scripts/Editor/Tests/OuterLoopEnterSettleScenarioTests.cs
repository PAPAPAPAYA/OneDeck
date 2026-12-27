using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using DefaultNamespace.Managers;
using NUnit.Framework;
using OneDeckPlayTools;
using UnityEngine;

public class OuterLoopEnterSettleScenarioTests
{
	[Test]
	public void Presets_BuildUnclaimedPickWalkSessionsWithExpectedCrossingsAndRestingFill()
	{
		using (var sandbox = new StoreSandbox())
		{
			MetaConfigSO cfg = sandbox.Cfg;
			List<MetaCardRef> pool = BuildPool();

			MetaProgress progress0 = new MetaProgress();
			MetaSettleSession s0 = OuterLoopEnterSettleScenario.PrepareBankedSession(progress0, pool, cfg,
				4, 0, OuterLoopEnterSettleScenario.Presets[0].preCareerXp,
				OuterLoopEnterSettleScenario.Presets[0].xpGain, out int prePicks0, out int granted0);
			Assert.AreEqual(0, prePicks0);
			Assert.AreEqual(2, granted0, "0.4 + 2.8 = 3.2 crosses CumNeed(1)=1 and CumNeed(2)=2 only");
			Assert.AreEqual(2, progress0.picksGranted);
			Assert.AreEqual(3.2f, progress0.careerXp, 1e-4f);
			Assert.AreEqual(2.8f, s0.Xp, 1e-4f);
			Assert.AreEqual(2, s0.Picks.Count);
			Assert.AreEqual(0, s0.CurrentPick);
			Assert.IsFalse(s0.AllClaimed);
			Assert.IsEmpty(s0.FixedUnlockIds, "pre-obtaining due rungs keeps FixedUnlockIds empty");
			Assert.AreEqual(ShopSettleMode.SettleEntryRoute.PickWalk,
				ShopSettleMode.RouteForSession(s0, ShopSettleMode.PackPanelShown(s0.Picks.Count, true), false, 0));
			Assert.AreSame(s0, MetaProgressStore.PendingSettlement);

			// Leftover resting fill sits at 60% of segment 3: (3.2 - CumNeed(2)=2) / Need(3)=2 = 0.6.
			Assert.AreEqual(0.6f, ShopSettleMode.XpBar01(progress0, cfg), 1e-4f);
			float popInSec = 0.2f + (s0.Picks[0].Row.Count - 1) * 0.05f;
			XpEntryAnimPlanResult plan0 = ShopSettleMode.XpEntryAnimPlan(
				progress0.careerXp - s0.Xp, progress0.careerXp,
				progress0.picksGranted - s0.PicksGranted, cfg, 3.5f, 0.35f, 0.12f, popInSec);
			int thresholdWaypoints = 0;
			int leftoverWaypoints = 0;
			for (int i = 0; i < plan0.waypoints.Count; i++)
			{
				XpEntryAnimWaypoint wp = plan0.waypoints[i];
				if (wp.crossesThreshold)
				{
					thresholdWaypoints++;
					Assert.AreEqual(1f, ShopSettleMode.XpBar01(wp.toXp, prePicks0 + i, cfg), 1e-4f,
						"each threshold waypoint must read 100% on segment anchor pre+k-1 during hold");
				}
				else
				{
					leftoverWaypoints++;
					Assert.AreEqual(0.6f, ShopSettleMode.XpBar01(wp.toXp, progress0.picksGranted, cfg), 1e-4f);
				}
			}
			Assert.AreEqual(2, thresholdWaypoints);
			Assert.AreEqual(1, leftoverWaypoints);

			MetaProgress progress1 = new MetaProgress();
			MetaSettleSession s1 = OuterLoopEnterSettleScenario.PrepareBankedSession(progress1, pool, cfg,
				4, 0, OuterLoopEnterSettleScenario.Presets[1].preCareerXp,
				OuterLoopEnterSettleScenario.Presets[1].xpGain, out int prePicks1, out int granted1);
			Assert.AreEqual(0, prePicks1);
			Assert.AreEqual(2, granted1);
			Assert.AreEqual(2.0f, progress1.careerXp, 1e-4f);
			Assert.AreEqual(1.6f, s1.Xp, 1e-4f);
			Assert.AreEqual(0f, ShopSettleMode.XpBar01(progress1, cfg), 1e-5f,
				"exact threshold landing must rest at 0 after the final hold");

			MetaProgress progress2 = new MetaProgress();
			MetaSettleSession s2 = OuterLoopEnterSettleScenario.PrepareBankedSession(progress2, pool, cfg,
				4, 0, OuterLoopEnterSettleScenario.Presets[2].preCareerXp,
				OuterLoopEnterSettleScenario.Presets[2].xpGain, out int prePicks2, out int granted2);
			Assert.AreEqual(0, prePicks2);
			Assert.AreEqual(4, granted2, "0.3 + 5.7 = 6.0 crosses CumNeed(1..4) = 1,2,4,6");
			Assert.AreEqual(6.0f, progress2.careerXp, 1e-4f);
			Assert.AreEqual(4, progress2.picksGranted);
			Assert.AreEqual(0f, ShopSettleMode.XpBar01(progress2, cfg), 1e-5f);
		}
	}

	[Test]
	public void PrepareBankedSession_PreGrantedSegment_ProducesSamePrePicksAsRuntimeBeginEntryAnimation()
	{
		using (var sandbox = new StoreSandbox())
		{
			// preCareerXp = 2.5 sits inside segment 3 (CumNeed(2)=2, CumNeed(3)=4), so prePicks = 2.
			MetaProgress progress = new MetaProgress();
			MetaSettleSession session = OuterLoopEnterSettleScenario.PrepareBankedSession(progress, BuildPool(),
				sandbox.Cfg, 4, 7, 2.5f, 2.0f, out int prePicks, out int granted);

			Assert.AreEqual(2, prePicks);
			Assert.AreEqual(1, granted, "final 4.5 crosses CumNeed(3)=4 only");
			Assert.AreEqual(3, progress.picksGranted);
			Assert.AreEqual(3, session.FirstPickIndex);
			Assert.AreEqual(1, session.PicksGranted);

			// Exact formulas used by ShopSettleMode.BeginEntryAnimation on the live mode.
			int runtimePrePicks = progress.picksGranted - session.PicksGranted;
			float runtimePreXp = progress.careerXp - session.Xp;
			Assert.AreEqual(prePicks, runtimePrePicks);
			Assert.AreEqual(2.5f, runtimePreXp, 1e-4f);
			Assert.AreEqual(ShopSettleMode.XpBar01(2.5f, 2, sandbox.Cfg),
				ShopSettleMode.XpBar01(runtimePreXp, runtimePrePicks, sandbox.Cfg), 1e-5f);

			// Same explicit seed produces identical rows for deterministic replay.
			MetaSettleSession replay = OuterLoopEnterSettleScenario.PrepareBankedSession(new MetaProgress(),
				BuildPool(), sandbox.Cfg, 4, 7, 2.5f, 2.0f, out _, out _);
			Assert.AreEqual(session.Picks.Count, replay.Picks.Count);
			for (int i = 0; i < session.Picks.Count; i++)
			{
				Assert.AreEqual(session.Picks[i].Row.Count, replay.Picks[i].Row.Count);
				for (int r = 0; r < session.Picks[i].Row.Count; r++)
					Assert.AreEqual(session.Picks[i].Row[r].Kind, replay.Picks[i].Row[r].Kind);
			}
		}
	}

	[Test]
	public void MeasurePaintedXpFill01_ReflectsRenderedWidthAndHiddenEmptyState()
	{
		GameObject root = new GameObject("OuterLoopXpMeasureTestRoot");
		try
		{
			var capGo = new GameObject("Cap", typeof(SpriteRenderer));
			capGo.transform.SetParent(root.transform, false);
			var cap = capGo.GetComponent<SpriteRenderer>();
			var sprite = Sprite.Create(Texture2D.whiteTexture, new Rect(0f, 0f, 4f, 4f), new Vector2(0.5f, 0.5f), 4f);
			try
			{
				cap.drawMode = SpriteDrawMode.Sliced;
				cap.sprite = sprite;

				var bodyGo = new GameObject("Body", typeof(SpriteRenderer));
				bodyGo.transform.SetParent(root.transform, false);
				var body = bodyGo.GetComponent<SpriteRenderer>();
				body.sprite = sprite;

				const float trackLeft = -2f;
				const float trackW = 4f;
				const float radius = 0.25f;

				// Full fill = trackW: cap covers left 2r, body fills the rest to trackLeft + trackW.
				cap.enabled = true;
				body.enabled = true;
				cap.size = new Vector2(2f * radius, 1f);
				cap.transform.localPosition = new Vector3(trackLeft + radius, 0f, 0f);
				float fullBodyW = trackW - radius;
				body.transform.localScale = new Vector3(fullBodyW, 1f, 1f);
				body.transform.localPosition = new Vector3(trackLeft + radius + fullBodyW * 0.5f, 0f, 0f);
				Assert.AreEqual(1f, OuterLoopUiSnapshotReader.MeasurePaintedXpFill01(cap, body, trackLeft, trackW), 1e-4f);

				// Half fill = 0.5 * trackW.
				float halfFill = trackW * 0.5f;
				cap.size = new Vector2(Mathf.Min(halfFill, 2f * radius), 1f);
				cap.transform.localPosition = new Vector3(trackLeft + cap.size.x * 0.5f, 0f, 0f);
				float halfBodyW = halfFill - radius;
				body.transform.localScale = new Vector3(halfBodyW, 1f, 1f);
				body.transform.localPosition = new Vector3(trackLeft + radius + halfBodyW * 0.5f, 0f, 0f);
				Assert.AreEqual(0.5f, OuterLoopUiSnapshotReader.MeasurePaintedXpFill01(cap, body, trackLeft, trackW), 1e-4f);

				// Zero fill with hidden renderers reads 0 even if transforms keep old positions.
				cap.enabled = false;
				body.enabled = false;
				Assert.AreEqual(0f, OuterLoopUiSnapshotReader.MeasurePaintedXpFill01(cap, body, trackLeft, trackW), 1e-5f);

				// A residual 2r stub (pre-fix bug shape) must NOT read as 0.
				cap.enabled = true;
				cap.size = new Vector2(2f * radius, 1f);
				cap.transform.localPosition = new Vector3(trackLeft + radius, 0f, 0f);
				Assert.Greater(OuterLoopUiSnapshotReader.MeasurePaintedXpFill01(cap, body, trackLeft, trackW), 0.05f);
			}
			finally
			{
				UnityEngine.Object.DestroyImmediate(sprite);
			}
		}
		finally
		{
			UnityEngine.Object.DestroyImmediate(root);
		}
	}

	private static List<MetaCardRef> BuildPool()
	{
		var pool = new List<MetaCardRef>();
		for (int i = 0; i < 16; i++)
		{
			pool.Add(new MetaCardRef
			{
				TypeID = "outer_loop_xp_test_" + i,
				Rarity = (EnumStorage.Rarity)(i % 3),
				IsCombat = true,
				IsStableTarget = true
			});
		}
		return pool;
	}

	private sealed class StoreSandbox : IDisposable
	{
		private const BindingFlags StaticPrivate = BindingFlags.Static | BindingFlags.NonPublic;
		private readonly string _tempDir;
		private readonly string _previousOverride;
		private readonly MetaProgress _previousCurrent;
		private readonly bool _previousLoaded;
		private readonly MetaSettleSession _previousPending;
		private readonly bool _previousMetaSandboxActive;

		public readonly MetaConfigSO Cfg;

		public StoreSandbox()
		{
			_previousOverride = GetStoreField<string>("_overridePath");
			_previousCurrent = GetStoreField<MetaProgress>("_current");
			_previousLoaded = GetStoreField<bool>("_loaded");
			_previousPending = GetStoreField<MetaSettleSession>("_pendingSettlement");
			_previousMetaSandboxActive = GetStaticField<bool>(typeof(MetaTestSandbox), "_active");

			_tempDir = Path.Combine(Path.GetTempPath(), "OneDeckEnterSettleTests_" + Guid.NewGuid().ToString("N"));
			Directory.CreateDirectory(_tempDir);
			MetaProgressStore.OverrideFilePathForTests = Path.Combine(_tempDir, "meta_progress.json");
			MetaProgressStore.Replace(new MetaProgress());
			SetStoreField("_pendingSettlement", null);
			SetStaticField(typeof(MetaTestSandbox), "_active", true);
			Cfg = ScriptableObject.CreateInstance<MetaConfigSO>();
		}

		public void Dispose()
		{
			try
			{
				SetStoreField("_current", _previousCurrent);
				SetStoreField("_loaded", _previousLoaded);
				SetStoreField("_overridePath", _previousOverride);
				SetStoreField("_pendingSettlement", _previousPending);
				SetStaticField(typeof(MetaTestSandbox), "_active", _previousMetaSandboxActive);
				UnityEngine.Object.DestroyImmediate(Cfg);
			}
			finally
			{
				try
				{
					if (Directory.Exists(_tempDir)) Directory.Delete(_tempDir, true);
				}
				catch (Exception e)
				{
					Debug.LogWarning("[OuterLoopEnterSettleScenarioTests] temp cleanup skipped: " + e.Message);
				}
			}
		}

		private static T GetStoreField<T>(string name)
		{
			return (T)typeof(MetaProgressStore).GetField(name, StaticPrivate).GetValue(null);
		}

		private static void SetStoreField(string name, object value)
		{
			typeof(MetaProgressStore).GetField(name, StaticPrivate).SetValue(null, value);
		}

		private static T GetStaticField<T>(Type type, string name)
		{
			return (T)type.GetField(name, StaticPrivate).GetValue(null);
		}

		private static void SetStaticField(Type type, string name, object value)
		{
			type.GetField(name, StaticPrivate).SetValue(null, value);
		}
	}
}
