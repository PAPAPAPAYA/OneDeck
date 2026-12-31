using DefaultNamespace.Managers;
using UnityEditor;
using UnityEngine;

namespace OneDeckPlayTools
{
	/// <summary>
	/// Editor-only Play entry for the outer-loop settle matrix. Preset buttons seed the sandboxed
	/// T3/T2 states; the same tools are callable from execute_code via OuterLoopPlayFixtures.
	/// This window is not a player build surface and never creates or edits scene assets.
	/// </summary>
	public sealed class OuterLoopPlaygroundWindow : EditorWindow
	{
		private int _seed;
		private bool _includeUtility;
		private float _xpPreCareerXp = 0.4f;
		private float _xpGain = 2.8f;
		private int _xpGames = 4;
		private string _lastAction = "";
		private OuterLoopUiSnapshot _snapshot;
		private string _snapshotError = "";
		private Vector2 _scroll;
		private double _nextRefresh;

		[MenuItem("Tools/Play/Outer Loop Playground")]
		public static void Open()
		{
			GetWindow<OuterLoopPlaygroundWindow>("Outer Loop Playground");
		}

		private void OnEnable()
		{
			EditorApplication.update += Tick;
			EditorApplication.playModeStateChanged += OnPlayModeChanged;
		}

		private void OnDisable()
		{
			EditorApplication.update -= Tick;
			EditorApplication.playModeStateChanged -= OnPlayModeChanged;
			// Never lift the sandbox while seeded state is still live: a later 开始新局 would Save
			// the seeded progress to the real mirror. Play exit (fixture hook / this window's
			// handler) or the explicit End Sandbox button restores the statics.
			if (!EditorApplication.isPlaying) OuterLoopPlayFixtures.RestoreSandbox();
		}

		private void OnPlayModeChanged(PlayModeStateChange change)
		{
			if (change == PlayModeStateChange.ExitingPlayMode)
			{
				OuterLoopPlayFixtures.RestoreSandbox();
				_snapshot = null;
				Repaint();
			}
		}

		private void Tick()
		{
			if (!EditorApplication.isPlaying) return;
			if (EditorApplication.timeSinceStartup < _nextRefresh) return;
			_nextRefresh = EditorApplication.timeSinceStartup + 0.3;
			RefreshSnapshot();
			Repaint();
		}

		private void RefreshSnapshot()
		{
			try
			{
				_snapshot = OuterLoopUiSnapshotReader.Capture();
				_snapshotError = "";
			}
			catch (System.Exception e)
			{
				_snapshot = null;
				_snapshotError = e.GetType().Name + ": " + e.Message;
			}
		}

		private void Seed(OuterLoopPreset preset)
		{
			_lastAction = OuterLoopPlayFixtures.Seed(preset, _seed, _includeUtility)
				? "Seeded " + preset + " - " + OuterLoopPlayFixtures.LastSummary
				: "Seed failed: " + preset + " (see Console)";
			RefreshSnapshot();
			Repaint();
		}

		private void StageResultToShop()
		{
			_lastAction = OuterLoopResultToShopScenario.Stage()
				? "Staged fresh G1 run end - wait for the Result button to arm, then click it"
				: "Result -> Shop stage failed: " + OuterLoopResultToShopScenario.LastSummary;
			RefreshSnapshot();
			Repaint();
		}

		private void EnterXpPreset(int index)
		{
			_lastAction = OuterLoopEnterSettleScenario.EnterPreset(index)
				? "Entered settle XP preset - " + OuterLoopEnterSettleScenario.LastSummary
				: "Enter XP preset failed: " + OuterLoopEnterSettleScenario.LastSummary;
			RefreshSnapshot();
			Repaint();
		}

		private void EnterCustomXp()
		{
			_lastAction = OuterLoopEnterSettleScenario.Enter(_xpPreCareerXp, _xpGain, _xpGames, _seed)
				? "Entered custom XP settle - " + OuterLoopEnterSettleScenario.LastSummary
				: "Enter custom XP failed: " + OuterLoopEnterSettleScenario.LastSummary;
			RefreshSnapshot();
			Repaint();
		}

		private string CustomXpPreviewLabel()
		{
			float preXp = Mathf.Max(0f, _xpPreCareerXp);
			float finalXp = preXp + Mathf.Max(0f, _xpGain);
			PhaseManager phase = Object.FindFirstObjectByType<PhaseManager>();
			MetaConfigSO cfg = phase != null ? phase.metaConfig : null;
			if (cfg == null) return "finalXp=" + finalXp.ToString("0.##") + " (metaConfig missing)";
			int prePicks = MetaRollService.PicksCrossed(preXp, 0, cfg);
			int granted = MetaRollService.PicksCrossed(finalXp, prePicks, cfg);
			float restFill = ShopSettleMode.XpBar01(finalXp, prePicks + granted, cfg);
			return "prePicks=" + prePicks + " granted=" + granted + " finalXp=" + finalXp.ToString("0.##")
				+ " restingFill=" + (restFill * 100f).ToString("0.#") + "%";
		}

		private void OnGUI()
		{
			EditorGUILayout.LabelField("Outer Loop Playground (Editor-only)", EditorStyles.boldLabel);
			EditorGUILayout.HelpBox(
				"Play Mode, Shop phase only. Seeds are T3 (progress/session/phase) + T2 (EnterShop/spawn/drivers). "
				+ "They do not prove the real run-end landing, real cursor/wheel or visual judgement; those stay T1 manual.",
				MessageType.Info);

			EditorGUILayout.LabelField("Play Mode", EditorApplication.isPlaying ? "yes" : "no");
			EditorGUILayout.LabelField("Sandbox", OuterLoopPlayFixtures.SandboxActive
				? OuterLoopPlayFixtures.SandboxDir : "(not active - started on first seed)");

			string reason;
			bool canSeed = OuterLoopPlayFixtures.CanSeed(out reason);
			if (!canSeed) EditorGUILayout.HelpBox("Seed unavailable: " + reason, MessageType.Warning);

			_seed = Mathf.Max(0, EditorGUILayout.IntField("Seed (0 = auto)", _seed));
			_includeUtility = EditorGUILayout.Toggle("Include utility passive (row 9)", _includeUtility);

			bool probeRunning = OuterLoopMatrixProbe.Running || OuterLoopRevealProbe.Running
				|| OuterLoopSrerollProbe.Running || OuterLoopSelfPickProbe.Running;
			string stageReason;
			bool canStage = OuterLoopResultToShopScenario.CanStage(out stageReason);
			using (new EditorGUI.DisabledScope(!canSeed || probeRunning))
			{
				EditorGUILayout.LabelField("Presets", EditorStyles.boldLabel);
				OuterLoopPresetInfo[] presets = OuterLoopPlayFixtures.Presets;
				// Keep original 0..12 block untouched in behavior and order; self-pick presets
				// are appended in their own two labeled groups after index 12.
				for (int i = 0; i < presets.Length && i < 13; i++)
				{
					if (GUILayout.Button(presets[i].name)) Seed(presets[i].preset);
				}
				EditorGUILayout.LabelField("Self-Pick: Session 0 Shop (no settle)", EditorStyles.boldLabel);
				for (int i = 13; i < presets.Length && i < 17; i++)
				{
					if (GUILayout.Button(presets[i].name)) Seed(presets[i].preset);
				}
				EditorGUILayout.LabelField("Self-Pick: Settle Gifts", EditorStyles.boldLabel);
				for (int i = 17; i < presets.Length; i++)
				{
					if (GUILayout.Button(presets[i].name)) Seed(presets[i].preset);
				}
				if (GUILayout.Button("Run auto subset (OLM-1..10 + OLM-184)"))
				{
					OuterLoopMatrixProbe.StartRun();
					_lastAction = "Auto subset started - watch the Console for [PROBE ...]";
				}
				if (GUILayout.Button("Run settle reveal suite (OLR-1..7)"))
				{
					OuterLoopRevealProbe.StartRun();
					_lastAction = "Settle reveal suite started - watch the Console for [PROBE ...]";
				}
				if (GUILayout.Button("Run OLSR-1..3 (sreroll)"))
				{
					OuterLoopSrerollProbe.StartSrerollRun();
					_lastAction = "Sreroll probe started - watch the Console for [PROBE ...] (OLSR)";
				}
				if (GUILayout.Button("Run OLG5-1..4 (结算重掷)"))
				{
					OuterLoopSrerollProbe.StartG5Run();
					_lastAction = "G5 settle-reroll probe started - watch the Console for [PROBE ...] (OLG5)";
				}
				if (GUILayout.Button("Run self-pick suite (OSP-1..8)"))
				{
					OuterLoopSelfPickProbe.StartRun();
					_lastAction = "Self-pick probe started - watch the Console for [PROBE ...] (OSP)";
				}
			}
			using (new EditorGUI.DisabledScope(!canStage || probeRunning))
			{
				if (GUILayout.Button("Stage Result -> Shop (fresh G1 run end)")) StageResultToShop();
			}
			if (canSeed && !canStage) EditorGUILayout.HelpBox("Result -> Shop unavailable: " + stageReason, MessageType.Warning);

			string enterXpReason;
			bool canEnterXp = OuterLoopEnterSettleScenario.CanEnter(out enterXpReason);
			using (new EditorGUI.DisabledScope(!canEnterXp || probeRunning))
			{
				EditorGUILayout.LabelField("Just-entered Settle XP Entry (with entry anim)", EditorStyles.boldLabel);
				OuterLoopEnterSettlePreset[] xpPresets = OuterLoopEnterSettleScenario.Presets;
				for (int i = 0; i < xpPresets.Length; i++)
				{
					if (GUILayout.Button(xpPresets[i].name)) EnterXpPreset(i);
				}
				_xpPreCareerXp = Mathf.Max(0f, EditorGUILayout.FloatField("Pre-run career XP", _xpPreCareerXp));
				_xpGain = Mathf.Max(0f, EditorGUILayout.FloatField("Run XP gain", _xpGain));
				_xpGames = Mathf.Max(1, EditorGUILayout.IntField("Games (G)", _xpGames));
				EditorGUILayout.LabelField("Preview", CustomXpPreviewLabel());
				if (GUILayout.Button("Enter Custom XP Settle (replays if already in settle)")) EnterCustomXp();
			}
			if (!canEnterXp && EditorApplication.isPlaying)
				EditorGUILayout.HelpBox("Just-entered XP settle unavailable: " + enterXpReason, MessageType.Info);
			using (new EditorGUI.DisabledScope(!EditorApplication.isPlaying || !ShopSettleMode.Active
				|| OuterLoopEnterSettleScenario.Sampling))
			{
				if (GUILayout.Button("Sample Current XP Entry Anim -> Console"))
				{
					if (OuterLoopEnterSettleScenario.StartSample())
						_lastAction = "Sampling XP entry animation every frame - result will appear in Console as [OUTERLOOP XP SAMPLE]";
				}
			}
			if (!string.IsNullOrEmpty(OuterLoopEnterSettleScenario.LastSampleSummary))
				EditorGUILayout.HelpBox(OuterLoopEnterSettleScenario.LastSampleSummary, MessageType.None);

			using (new EditorGUI.DisabledScope(!EditorApplication.isPlaying))
			{
				if (GUILayout.Button("Refresh snapshot")) RefreshSnapshot();
			}
			using (new EditorGUI.DisabledScope(!EditorApplication.isPlaying))
			{
				if (GUILayout.Button("End sandbox / restore statics")) OuterLoopPlayFixtures.RestoreSandbox();
			}

			if (!string.IsNullOrEmpty(_lastAction)) EditorGUILayout.HelpBox(_lastAction, MessageType.None);
			if (!string.IsNullOrEmpty(OuterLoopPlayFixtures.LastSummary))
				EditorGUILayout.LabelField("Last seed", OuterLoopPlayFixtures.LastSummary);
			if (!string.IsNullOrEmpty(OuterLoopResultToShopScenario.LastSummary))
				EditorGUILayout.LabelField("Last Result -> Shop", OuterLoopResultToShopScenario.LastSummary);
			if (OuterLoopMatrixProbe.Running)
				EditorGUILayout.HelpBox("Matrix probe is running...", MessageType.Info);
			else if (!string.IsNullOrEmpty(OuterLoopMatrixProbe.LastSummary))
				EditorGUILayout.LabelField("Last probe", OuterLoopMatrixProbe.LastSummary);
			if (OuterLoopRevealProbe.Running)
				EditorGUILayout.HelpBox("Settle reveal probe is running...", MessageType.Info);
			else if (!string.IsNullOrEmpty(OuterLoopRevealProbe.LastSummary))
				EditorGUILayout.LabelField("Last reveal probe", OuterLoopRevealProbe.LastSummary);
			if (OuterLoopSrerollProbe.Running)
				EditorGUILayout.HelpBox("Sreroll / G5 probe is running...", MessageType.Info);
			else if (!string.IsNullOrEmpty(OuterLoopSrerollProbe.LastSummary))
				EditorGUILayout.LabelField("Last sreroll probe", OuterLoopSrerollProbe.LastSummary);
			if (OuterLoopSelfPickProbe.Running)
				EditorGUILayout.HelpBox("Self-pick probe (OSP) is running...", MessageType.Info);
			else if (!string.IsNullOrEmpty(OuterLoopSelfPickProbe.LastSummary))
				EditorGUILayout.LabelField("Last self-pick probe", OuterLoopSelfPickProbe.LastSummary);

			EditorGUILayout.LabelField("Live snapshot", EditorStyles.boldLabel);
			if (!string.IsNullOrEmpty(_snapshotError))
				EditorGUILayout.HelpBox("Snapshot error: " + _snapshotError, MessageType.Error);
			_scroll = EditorGUILayout.BeginScrollView(_scroll, GUILayout.MinHeight(140f));
			if (_snapshot != null) EditorGUILayout.TextArea(_snapshot.ToSummary(), GUILayout.ExpandHeight(true));
			else EditorGUILayout.LabelField("(enter Play Mode in GameScene, or press Refresh)");
			EditorGUILayout.EndScrollView();

			using (new EditorGUI.DisabledScope(_snapshot == null))
			{
				if (GUILayout.Button("Copy snapshot JSON"))
				{
					EditorGUIUtility.systemCopyBuffer = _snapshot != null ? _snapshot.ToJson() : "";
					_lastAction = "Snapshot JSON copied";
				}
			}
		}
	}
}
