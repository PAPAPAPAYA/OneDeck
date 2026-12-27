using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using System.Text;
using DefaultNamespace.Managers;
using UnityEditor;
using UnityEngine;

namespace OneDeckPlayTools
{
	public sealed class OuterLoopEnterSettlePreset
	{
		public readonly string name;
		public readonly float preCareerXp;
		public readonly float xpGain;
		public readonly int games;

		public OuterLoopEnterSettlePreset(string name, float preCareerXp, float xpGain, int games)
		{
			this.name = name;
			this.preCareerXp = preCareerXp;
			this.xpGain = xpGain;
			this.games = games;
		}

		public float FinalCareerXp { get { return Mathf.Max(preCareerXp, preCareerXp + xpGain); } }
	}

	/// <summary>
	/// Playground scenario that lands directly on a freshly entered settle visit with banked career XP
	/// and settleEntryXpAnim enabled for that EnterShop, so the segmented XP entry animation (including
	/// the full-fill hold, reset-to-zero and leftover segments) can be inspected without a Result page
	/// round-trip. T3(progress/session/phase) + T2(EnterShop/spawn); it is not the real run-end landing.
	/// </summary>
	public static class OuterLoopEnterSettleScenario
	{
		public static readonly OuterLoopEnterSettlePreset[] Presets =
		{
			new OuterLoopEnterSettlePreset("XP Cross 2 + Leftover (0.4 -> 3.2)", 0.4f, 2.8f, 4),
			new OuterLoopEnterSettlePreset("XP Exact Last Threshold (0.4 -> 2.0)", 0.4f, 1.6f, 4),
			new OuterLoopEnterSettlePreset("XP Cross 4 Segments (0.3 -> 6.0)", 0.3f, 5.7f, 4)
		};

		private const BindingFlags InstanceFlags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

		public static string LastSummary { get; private set; } = "";
		public static string LastSampleSummary { get; private set; } = "";
		public static bool Sampling { get; private set; }

		/// <summary>
		/// Mirrors CanSeed except that an active ShopSettleMode is allowed, because Enter() exits an
		/// active settle visit synchronously before re-entering (one-click replay).
		/// </summary>
		public static bool CanEnter(out string reason)
		{
			if (!EditorApplication.isPlaying)
			{
				reason = "not in Play Mode";
				return false;
			}
			if (PhaseTransitionDriver.IsTransitioning)
			{
				reason = "PhaseTransitionDriver is transitioning";
				return false;
			}
			PhaseManager phase = UnityEngine.Object.FindFirstObjectByType<PhaseManager>(FindObjectsInactive.Include);
			ShopManager shop = ShopManager.me;
			if (phase == null || shop == null || ShopUXManager.Instance == null)
			{
				reason = "missing PhaseManager / ShopManager / ShopUXManager";
				return false;
			}
			if (phase.currentGamePhaseRef == null || phase.currentGamePhaseRef.Value() != EnumStorage.GamePhase.Shop)
			{
				reason = "not in the Shop phase";
				return false;
			}
			if (phase.metaConfig == null)
			{
				reason = "PhaseManager.metaConfig is null";
				return false;
			}
			PhaseTransitionConfigSO cfg = PhaseTransitionConfigSO.Me;
			if (cfg == null || !cfg.settleModeEnabled)
			{
				reason = "PhaseTransitionConfigSO.settleModeEnabled is off";
				return false;
			}
			if (!PhaseTransitionDriver.Available)
			{
				reason = "PhaseTransitionDriver.Available is false";
				return false;
			}
			reason = "";
			return true;
		}

		/// <summary>
		/// Pure session builder shared by Enter() and EditMode tests. Banks preCareerXp and xpGain onto
		/// progress in the same order as MetaSettleService.ApplyRunEnd, pre-obtains fixed rungs below
		/// games (so FixedUnlockIds is empty and the route is PickWalk), and starts an unclaimed session.
		/// prePicks is derived from preCareerXp so careerXp, picksGranted and segment anchor never disagree.
		/// </summary>
		public static MetaSettleSession PrepareBankedSession(MetaProgress progress, List<MetaCardRef> pool,
			MetaConfigSO cfg, int games, int seed, float preCareerXp, float xpGain, out int prePicks, out int granted)
		{
			if (progress == null) throw new ArgumentNullException("progress");
			if (cfg == null) throw new ArgumentNullException("cfg");
			games = Mathf.Max(1, games);
			preCareerXp = Mathf.Max(0f, preCareerXp);
			xpGain = Mathf.Max(0f, xpGain);

			List<MetaFixedUnlockDef> due = MetaFixedUnlockCatalog.Due(games, progress.fixedUnlocks);
			for (int i = 0; i < due.Count; i++)
			{
				if (progress.fixedUnlocks.Contains(due[i].Id)) continue;
				progress.fixedUnlocks.Add(due[i].Id);
				if (due[i].Id == MetaFixedUnlockCatalog.XpGainId && progress.MetaTier("xp") < 1)
					progress.AddMetaTier("xp");
			}

			progress.careerXp = preCareerXp;
			progress.picksGranted = MetaRollService.PicksCrossed(preCareerXp, 0, cfg);
			prePicks = progress.picksGranted;

			progress.careerXp = preCareerXp + xpGain;
			granted = MetaRollService.PicksCrossed(progress.careerXp, prePicks, cfg);
			int firstPickIndex = prePicks + 1;
			progress.picksGranted = prePicks + granted;

			int chosenSeed = seed > 0 ? seed : 1;
			return MetaSettleService.BeginSession(progress, pool, cfg, games,
				new System.Random(chosenSeed), firstPickIndex, granted, xpGain);
		}

		public static bool EnterPreset(int presetIndex)
		{
			if (presetIndex < 0 || presetIndex >= Presets.Length) return false;
			OuterLoopEnterSettlePreset preset = Presets[presetIndex];
			return Enter(preset.preCareerXp, preset.xpGain, preset.games, 0);
		}

		public static bool Enter(float preCareerXp, float xpGain, int games = 4, int seed = 0)
		{
			string reason;
			if (!CanEnter(out reason))
			{
				LastSummary = "unavailable - " + reason;
				Debug.LogWarning("[OUTERLOOP ENTER-SETTLE] " + LastSummary);
				return false;
			}

			try
			{
				PhaseManager phase = UnityEngine.Object.FindFirstObjectByType<PhaseManager>(FindObjectsInactive.Include);
				ShopManager shop = ShopManager.me;
				ShopUXManager ux = ShopUXManager.Instance;

				// Sandbox BEFORE Exit(): Exit persists MetaProgressStore.Save() and commits the prior
				// session, both of which must land in the sandbox rather than the real mirror.
				OuterLoopPlayFixtures.EnsureSandbox();
				OuterLoopPlayFixtures.CaptureSceneInts(phase, shop);
				if (ShopSettleMode.Active && ShopSettleMode.Me != null)
					ShopSettleMode.Me.Exit();

				List<MetaCardRef> pool = MetaPoolProvider.Build(shop.shopPoolRef);
				if (pool == null || pool.Count == 0) throw new InvalidOperationException("Meta pool is empty");

				MetaProgress progress = new MetaProgress();
				int prePicks;
				int granted;
				MetaSettleSession session = PrepareBankedSession(progress, pool, phase.metaConfig,
					games, seed, preCareerXp, xpGain, out prePicks, out granted);
				MetaProgressStore.Replace(progress);
				MetaProgressStore.PendingSettlement = session;

				if (phase.concludedRuns != null) phase.concludedRuns.value = Mathf.Max(1, games);
				if (phase.sessionNum != null) phase.sessionNum.value = 0;
				OuterLoopPlayReflection.SetField(phase, "_isRunEnded", true);
				if (shop.deckSlotPurchasesRef != null) shop.deckSlotPurchasesRef.value = 0;
				if (shop.upgradeSlotPurchasesRef != null) shop.upgradeSlotPurchasesRef.value = 0;

				// EntryAnimationEnabled() is only checked inside Activate, so restoring the SO value
				// in finally leaves the asset clean while the already-started coroutine plays on.
				PhaseTransitionConfigSO transitionCfg = PhaseTransitionConfigSO.Me;
				bool entryXpAnimWas = transitionCfg.settleEntryXpAnim;
				transitionCfg.settleEntryXpAnim = true;
				try { shop.EnterShop(); }
				finally { transitionCfg.settleEntryXpAnim = entryXpAnimWas; }

				ux.InstantiatePlayerDeckPhysCards();
				ux.InstantiateShopPhysCards();

				if (!ShopSettleMode.Active || ShopSettleMode.Me == null)
					throw new InvalidOperationException("EnterShop did not activate ShopSettleMode");

				bool entryRunning = OuterLoopPlayReflection.GetField<bool>(ShopSettleMode.Me, "_entryAnimRunning");
				LastSummary = "entered settle preXp=" + Mathf.Max(0f, preCareerXp).ToString("0.##")
					+ " xpGain=" + Mathf.Max(0f, xpGain).ToString("0.##")
					+ " finalXp=" + progress.careerXp.ToString("0.##")
					+ " prePicks=" + prePicks + " granted=" + granted + " bankedPicks=" + progress.picksGranted
					+ " G=" + Mathf.Max(1, games) + " entryAnimRunning=" + entryRunning
					+ " tier=T3(progress/session/phase)+T2(EnterShop/spawn)";
				Debug.Log("[OUTERLOOP ENTER-SETTLE] " + LastSummary);
				return true;
			}
			catch (Exception exception)
			{
				LastSummary = "enter failed - " + exception.Message;
				Debug.LogWarning("[OUTERLOOP ENTER-SETTLE] " + exception);
				return false;
			}
		}

		/// <summary>
		/// Records painted XP fill every frame until the entry animation finishes and logs per-m full
		/// frame counts to the Console, so holdSec (0.12s) can be verified without stepping frames.
		/// </summary>
		public static bool StartSample()
		{
			if (!EditorApplication.isPlaying || Sampling || !ShopSettleMode.Active || ShopSettleMode.Me == null)
				return false;
			PhaseManager phase = UnityEngine.Object.FindFirstObjectByType<PhaseManager>(FindObjectsInactive.Include);
			if (phase == null) return false;
			phase.StartCoroutine(SampleEntryAnimationRoutine(phase));
			return true;
		}

		private static IEnumerator SampleEntryAnimationRoutine(PhaseManager phase)
		{
			Sampling = true;
			try
			{
				ShopSettleMode mode = ShopSettleMode.Me;
				FieldInfo runningField = typeof(ShopSettleMode).GetField("_entryAnimRunning", InstanceFlags);
				FieldInfo crossedField = typeof(ShopSettleMode).GetField("_entryCrossed", InstanceFlags);
				FieldInfo capField = typeof(ShopSettleMode).GetField("_xpCap", InstanceFlags);
				FieldInfo bodyField = typeof(ShopSettleMode).GetField("_xpBody", InstanceFlags);
				FieldInfo trackWField = typeof(ShopSettleMode).GetField("_xpTrackW", InstanceFlags);
				FieldInfo trackLeftField = typeof(ShopSettleMode).GetField("_xpTrackLeft", InstanceFlags);
				if (runningField == null || crossedField == null || capField == null || bodyField == null
					|| trackWField == null || trackLeftField == null)
				{
					LastSampleSummary = "reflection fields missing on ShopSettleMode";
					Debug.LogWarning("[OUTERLOOP XP SAMPLE] " + LastSampleSummary);
					yield break;
				}

				// Allow sampling right after Enter() in the same frame, or up to 5s before a manual Enter.
				float waitDeadline = Time.unscaledTime + 5f;
				while (!(bool)runningField.GetValue(mode) && Time.unscaledTime < waitDeadline)
				{
					if (!ShopSettleMode.Active || mode != ShopSettleMode.Me) break;
					yield return null;
				}
				if (!(bool)runningField.GetValue(mode))
				{
					LastSampleSummary = "entryAnimRunning was false within 5s (already finished, or this settle has no moving XP)";
					Debug.LogWarning("[OUTERLOOP XP SAMPLE] " + LastSampleSummary);
					yield break;
				}

				var totalFrames = new Dictionary<int, int>();
				var fullFrames = new Dictionary<int, int>();
				var lastFill = new Dictionary<int, float>();
				var maxFill = new Dictionary<int, float>();
				var orderedM = new List<int>();

				float deadline = Time.unscaledTime + 15f;
				int peakCrossed = 0;
				while (ShopSettleMode.Active && mode == ShopSettleMode.Me && (bool)runningField.GetValue(mode)
					&& Time.unscaledTime < deadline)
				{
					int m = (int)crossedField.GetValue(mode);
					var cap = capField.GetValue(mode) as SpriteRenderer;
					var body = bodyField.GetValue(mode) as SpriteRenderer;
					float trackW = (float)trackWField.GetValue(mode);
					float trackLeft = (float)trackLeftField.GetValue(mode);
					float painted = OuterLoopUiSnapshotReader.MeasurePaintedXpFill01(cap, body, trackLeft, trackW);
					if (!fullFrames.ContainsKey(m))
					{
						orderedM.Add(m);
						totalFrames[m] = 0;
						fullFrames[m] = 0;
						maxFill[m] = 0f;
					}
					totalFrames[m]++;
					if (painted >= 0.999f) fullFrames[m]++;
					lastFill[m] = painted;
					if (painted > maxFill[m]) maxFill[m] = painted;
					if (m > peakCrossed) peakCrossed = m;
					yield return null;
				}

				float restPainted = 0f;
				if (ShopSettleMode.Active && mode == ShopSettleMode.Me)
				{
					restPainted = OuterLoopUiSnapshotReader.MeasurePaintedXpFill01(
						capField.GetValue(mode) as SpriteRenderer, bodyField.GetValue(mode) as SpriteRenderer,
						(float)trackLeftField.GetValue(mode), (float)trackWField.GetValue(mode));
				}
				MetaProgress progress = MetaProgressStore.Current;
				float restExpected = ShopSettleMode.XpBar01(progress, phase != null ? phase.metaConfig : null);

				// Header text uses 1-based m (卡包 1/m); m=0 is the opening segment before cross 1 arrives.
				var sb = new StringBuilder();
				sb.Append("restPainted=").Append(restPainted.ToString("0.###"))
					.Append(" restExpected=").Append(restExpected.ToString("0.###"))
					.Append(" peakCrossed=").Append(peakCrossed).Append(" [");
				for (int i = 0; i < orderedM.Count; i++)
				{
					int m = orderedM[i];
					if (i > 0) sb.Append("; ");
					sb.Append("m=").Append(m).Append(" fullFrames=").Append(fullFrames[m])
						.Append('/').Append(totalFrames[m]).Append(" max=").Append(maxFill[m].ToString("0.###"))
						.Append(" last=").Append(lastFill[m].ToString("0.###"));
				}
				sb.Append("]");
				LastSampleSummary = sb.ToString();
				Debug.Log("[OUTERLOOP XP SAMPLE] " + LastSampleSummary
					+ " (m=k means header 卡包 1/k is showing; fullFrames is frames with painted fill >= 99.9%)");
			}
			finally
			{
				Sampling = false;
			}
		}
	}
}
