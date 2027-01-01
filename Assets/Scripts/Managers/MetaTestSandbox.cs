using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace DefaultNamespace.Managers
{
	/// <summary>
	/// Meta progression states available to the TestManager startup sandbox. Off is the release value.
	/// </summary>
	public enum MetaTestProfile
	{
		Off = 0,
		Fresh = 1,
		AllCards = 2,
		AllTiers = 3,
		AllCardsAndTiers = 4,
	}

	/// <summary>
	/// Runtime host for the outer-loop test profiles. It redirects the local mirror, run journal,
	/// opponent cache and upload outbox to a temp folder, swaps ServerConfig.Active for a disabled
	/// clone, and keeps MetaStateClient from restoring real progress while the sandbox is active.
	/// Restore is idempotent and must run when Play ends; no real save file is deleted or rewritten.
	/// Fresh also resets the cross-run milestone counter for the sandbox session and restores it on exit.
	/// </summary>
	public static class MetaTestSandbox
	{
		private static bool _active;
		private static UnityEngine.Object _owner;
		private static MetaTestProfile _profile;
		private static string _sandboxDir;
		private static ServerConfig _originalServerConfig;
		private static ServerConfig _sandboxServerConfig;
		private static string _previousMetaOverride;
		private static string _previousRunOverride;
		private static string _previousOpponentOverride;
		private static string _previousOutboxOverride;
		private static IntSO _originalConcludedRuns;
		private static int _originalConcludedRunsValue;

		public static bool Active { get { return _active; } }
		public static bool BlocksServerTraffic { get { return _active; } }
		public static MetaTestProfile ActiveProfile { get { return _profile; } }
		public static string SandboxDirectory { get { return _sandboxDir; } }

		/// <summary>
		/// Bumped whenever the test profile changes or the sandbox is restored. Async callbacks capture
		/// this token so a response started before a reset cannot merge into the replacement profile.
		/// </summary>
		public static int Revision { get; private set; }

		/// <summary>Resolve the scene dependencies and apply a profile; used by TestManager at Play start.</summary>
		public static bool TryApply(MetaTestProfile profile, bool queueUnlockReveals, UnityEngine.Object owner)
		{
			if (profile == MetaTestProfile.Off)
			{
				Restore(owner);
				return true;
			}
			PhaseManager phase = UnityEngine.Object.FindFirstObjectByType<PhaseManager>(FindObjectsInactive.Include);
			ShopManager shop = UnityEngine.Object.FindFirstObjectByType<ShopManager>(FindObjectsInactive.Include);
			List<MetaCardRef> pool = shop != null && shop.shopPoolRef != null
				? MetaPoolProvider.Build(shop.shopPoolRef)
				: new List<MetaCardRef>();
			MetaConfigSO cfg = phase != null ? phase.metaConfig : null;
			return TryApply(profile, queueUnlockReveals, pool, cfg, owner,
				phase != null ? phase.concludedRuns : null);
		}

		/// <summary>Apply a profile from an explicit pool/config; EditMode tests use this overload.
		/// The optional concludedRuns is reset by Fresh and snapshotted for every active profile.</summary>
		public static bool TryApply(MetaTestProfile profile, bool queueUnlockReveals, IList<MetaCardRef> pool,
			MetaConfigSO cfg, UnityEngine.Object owner = null, IntSO concludedRuns = null)
		{
			if (profile == MetaTestProfile.Off)
			{
				Restore(owner);
				return true;
			}
			if (profile != MetaTestProfile.Fresh && profile != MetaTestProfile.AllCards
				&& profile != MetaTestProfile.AllTiers && profile != MetaTestProfile.AllCardsAndTiers)
			{
				Debug.LogWarning("[MetaTestSandbox] unknown profile " + profile);
				return false;
			}
			bool needsCards = profile == MetaTestProfile.AllCards || profile == MetaTestProfile.AllCardsAndTiers;
			bool needsTiers = profile == MetaTestProfile.AllTiers || profile == MetaTestProfile.AllCardsAndTiers;
			if (needsCards && (pool == null || pool.Count == 0))
			{
				Debug.LogWarning("[MetaTestSandbox] " + profile + " needs a non-empty ShopManager.shopPoolRef");
				return false;
			}
			if (needsTiers && cfg == null)
			{
				Debug.LogWarning("[MetaTestSandbox] " + profile + " needs PhaseManager.metaConfig");
				return false;
			}

			var unlockedForReveal = new List<string>();
			MetaProgress progress = CreateProfile(profile, pool, cfg, unlockedForReveal);
			try
			{
				EnsureSandbox(owner, concludedRuns);
				_sandboxServerConfig.enabled = false;
				_sandboxServerConfig.uploadMetaCommits = false;
				_sandboxServerConfig.fetchOpponentDecks = false;

				CompendiumUnlockNotice.ClearForTests();
				MetaProgressStore.PendingSettlement = null;
				MetaProgressStore.Replace(progress);
				MetaProgressStore.Save();
				if (queueUnlockReveals)
				{
					for (int i = 0; i < unlockedForReveal.Count; i++)
						CompendiumUnlockNotice.MarkUnlocked(unlockedForReveal[i]);
				}

				// Fresh must behave like a new account: run shape and slot ladders read obtained
				// fixedUnlocks (empty in every profile until obtained), and Fresh also zeroes G
				// so leftover concluded runs from an earlier session do not drive Due presentation.
				if (profile == MetaTestProfile.Fresh && concludedRuns != null) concludedRuns.value = 0;
				_profile = profile;
				Revision++;
				Debug.Log("[MetaTestSandbox] applied " + profile + " cards=" + progress.owned.Count
					+ " tiers=" + progress.metaTiers.Count + " queuedReveals="
					+ (queueUnlockReveals ? unlockedForReveal.Count : 0) + " concludedRuns="
					+ (concludedRuns != null ? concludedRuns.value.ToString() : "unwired")
					+ " temp=" + _sandboxDir);
				return true;
			}
			catch (Exception e)
			{
				Debug.LogError("[MetaTestSandbox] apply failed: " + e.GetType().Name + ": " + e.Message);
				Debug.LogException(e);
				Restore(owner);
				return false;
			}
		}

		/// <summary>
		/// Builds a new profile without touching the live store. AllCards owns every pool id (including
		/// Commons) because roll exhaustion checks the whole pool; only newly owned non-Commons enter
		/// unlockedForReveal, since Commons are already open in the compendium.
		/// </summary>
		public static MetaProgress CreateProfile(MetaTestProfile profile, IList<MetaCardRef> pool,
			MetaConfigSO cfg, List<string> unlockedForReveal = null)
		{
			if (profile != MetaTestProfile.Off && profile != MetaTestProfile.Fresh
				&& profile != MetaTestProfile.AllCards && profile != MetaTestProfile.AllTiers
				&& profile != MetaTestProfile.AllCardsAndTiers)
			{
				throw new ArgumentOutOfRangeException("profile", profile, null);
			}
			var progress = new MetaProgress();
			bool grantCards = profile == MetaTestProfile.AllCards || profile == MetaTestProfile.AllCardsAndTiers;
			bool grantTiers = profile == MetaTestProfile.AllTiers || profile == MetaTestProfile.AllCardsAndTiers;
			if (grantCards && pool != null)
			{
				for (int i = 0; i < pool.Count; i++)
				{
					MetaCardRef card = pool[i];
					if (card == null || string.IsNullOrEmpty(card.TypeID)) continue;
					if (!progress.owned.Add(card.TypeID)) continue;
					if (card.Rarity != EnumStorage.Rarity.Common)
					{
						if (unlockedForReveal != null) unlockedForReveal.Add(card.TypeID);
					}
				}
			}
			if (grantTiers && cfg != null && cfg.roster != null)
			{
				for (int i = 0; i < cfg.roster.Length; i++)
				{
					MetaRosterEntry entry = cfg.roster[i];
					if (entry == null || string.IsNullOrEmpty(entry.id) || entry.cap <= 0) continue;
					if (entry.cap > progress.MetaTier(entry.id)) progress.metaTiers[entry.id] = entry.cap;
				}
			}
			return progress;
		}

		private static void EnsureSandbox(UnityEngine.Object owner, IntSO concludedRuns)
		{
			if (_active)
			{
				_owner = owner;
				return;
			}
			string sandboxDir = Path.Combine(Path.GetTempPath(), "OneDeck_MetaTestSandbox",
				"session-" + DateTime.Now.ToString("yyyyMMdd-HHmmss") + "-" + Guid.NewGuid().ToString("N").Substring(0, 8));
			Directory.CreateDirectory(sandboxDir);

			ServerConfig originalServerConfig = ServerConfig.Active;
			ServerConfig sandboxServerConfig = UnityEngine.Object.Instantiate(originalServerConfig);
			sandboxServerConfig.name = "MetaTestSandboxServerConfig";
			sandboxServerConfig.hideFlags = HideFlags.DontSave;
			sandboxServerConfig.enabled = false;
			sandboxServerConfig.uploadMetaCommits = false;
			sandboxServerConfig.fetchOpponentDecks = false;

			// Publish restorable state before swapping globals so a setter failure cannot leave
			// the real profile redirected with Restore unable to undo it.
			_sandboxDir = sandboxDir;
			_originalServerConfig = originalServerConfig;
			_sandboxServerConfig = sandboxServerConfig;
			_previousMetaOverride = MetaProgressStore.OverrideFilePathForTests;
			_previousRunOverride = RunRecorder.OverrideDirectoryForTests;
			_previousOpponentOverride = OpponentDeckCache.OverrideDirectoryForTests;
			_previousOutboxOverride = UploadOutbox.OverrideFilePathForTests;
			_originalConcludedRuns = concludedRuns;
			_originalConcludedRunsValue = concludedRuns != null ? concludedRuns.value : 0;
			_owner = owner;
			_active = true;
			try
			{
				ServerConfig.Active = sandboxServerConfig;
				MetaProgressStore.OverrideFilePathForTests = Path.Combine(sandboxDir, "meta_progress.json");
				RunRecorder.OverrideDirectoryForTests = sandboxDir;
				OpponentDeckCache.OverrideDirectoryForTests = sandboxDir;
				UploadOutbox.OverrideFilePathForTests = Path.Combine(sandboxDir, "outbox.json");
			}
			catch
			{
				Restore(owner);
				throw;
			}
			Debug.Log("[MetaTestSandbox] temp=" + _sandboxDir + " server=disabled-clone; overrides=meta,runs,opponent-cache,outbox");
		}

		/// <summary>Restore the real statics. A non-null owner only restores a sandbox it applied.</summary>
		public static void Restore(UnityEngine.Object owner = null)
		{
			if (!_active) return;
			if (owner != null && _owner != null && !ReferenceEquals(owner, _owner)) return;

			// Close the journal while the active override still points at an existing sandbox:
			// the non-LIFO restores below could otherwise leave the quit snapshot aimed at a
			// deleted directory (or, once overrides are null, at the real persistentDataPath).
			CloseOpenRunJournalForSandboxTeardown();
			string sandboxDir = _sandboxDir;
			ServerConfig.Active = _originalServerConfig;
			MetaProgressStore.OverrideFilePathForTests = SanitizePreviousFile(_previousMetaOverride);
			RunRecorder.OverrideDirectoryForTests = SanitizePreviousDir(_previousRunOverride);
			OpponentDeckCache.OverrideDirectoryForTests = SanitizePreviousDir(_previousOpponentOverride);
			UploadOutbox.OverrideFilePathForTests = SanitizePreviousFile(_previousOutboxOverride);
			// No PendingSettlement setter call here: restoring OverrideFilePathForTests already
			// cleared the cached pending session and forced a reload, whereas the setter would
			// Save() and write pendingSettlement: null into the restored (possibly real) file.
			CompendiumUnlockNotice.ClearForTests();
			if (_sandboxServerConfig != null) UnityEngine.Object.DestroyImmediate(_sandboxServerConfig);
			if (_originalConcludedRuns != null) _originalConcludedRuns.value = _originalConcludedRunsValue;

			_sandboxServerConfig = null;
			_originalServerConfig = null;
			_originalConcludedRuns = null;
			_originalConcludedRunsValue = 0;
			_sandboxDir = null;
			_active = false;
			_owner = null;
			_profile = MetaTestProfile.Off;
			Revision++;
			try
			{
				if (!string.IsNullOrEmpty(sandboxDir) && Directory.Exists(sandboxDir)) Directory.Delete(sandboxDir, true);
			}
			catch (Exception e)
			{
				Debug.LogWarning("[MetaTestSandbox] temp cleanup failed: " + e.Message);
			}
			Debug.Log("[MetaTestSandbox] restored");
		}

		/// <summary>
		/// Editor Play teardown restores run from PlayModeStateChange hooks whose order is not
		/// LIFO: a later restore can hand the overrides back a sandbox dir an earlier restore
		/// just deleted, and the Application.quitting journal close would then write into a
		/// missing directory or, unguarded, the real persistentDataPath/outbox. Closing the
		/// still-open journal here writes the abandoned snapshot into the sandbox that is about
		/// to be removed; every later close (other restores, Application.quitting) is an
		/// idempotent no-op. No-op outside Play so EditMode tests and manual window restores
		/// never touch a journal.
		/// </summary>
		public static void CloseOpenRunJournalForSandboxTeardown()
		{
			if (!Application.isPlaying) return;
			try
			{
				PhaseManager phase = UnityEngine.Object.FindFirstObjectByType<PhaseManager>();
				if (phase != null) phase.CloseOpenRunJournalForQuit();
			}
			catch (Exception e)
			{
				Debug.LogWarning("[MetaTestSandbox] quit journal close failed: " + e.Message);
			}
		}

		private static string SanitizePreviousDir(string path)
		{
			return !string.IsNullOrEmpty(path) && Directory.Exists(path) ? path : null;
		}

		private static string SanitizePreviousFile(string path)
		{
			return !string.IsNullOrEmpty(path) && Directory.Exists(Path.GetDirectoryName(path)) ? path : null;
		}

#if UNITY_EDITOR
		[UnityEditor.InitializeOnLoadMethod]
		private static void InstallPlayModeHook()
		{
			UnityEditor.EditorApplication.playModeStateChanged -= OnPlayModeStateChanged;
			UnityEditor.EditorApplication.playModeStateChanged += OnPlayModeStateChanged;
		}

		private static void OnPlayModeStateChanged(UnityEditor.PlayModeStateChange change)
		{
			if (change == UnityEditor.PlayModeStateChange.ExitingPlayMode) Restore();
		}
#endif
	}
}
