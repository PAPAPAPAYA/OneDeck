using System;
using DefaultNamespace.Managers;
using UnityEngine;
using UnityEngine.Networking;

/// <summary>
/// The meta state's client half (plan E5): fetch at startup, merge monotonically into the local
/// mirror, and commit each run-end settlement through the existing outbox (offline-friendly,
/// idempotent by `openId`). Authority note (economy doc 12): the client rolls packs; the server
/// validates ids and merges MAX - so a commit is a cumulative snapshot, never a delta.
/// </summary>
public static class MetaStateClient
{
	public const string StatePath = "/api/meta/state";
	public const string CommitPath = "/api/meta/commit";

	/// <summary>Fetch the server state and merge it into the local mirror. onDone(null) when offline/disabled.</summary>
	public static void FetchAndMerge(Action<MetaProgress> onDone = null)
	{
		if (MetaTestSandbox.BlocksServerTraffic)
		{
			if (onDone != null) onDone(null);
			return;
		}
		var config = ServerConfig.Active;
		if (config == null || !config.enabled || !PlayerIdentity.HasIdentity)
		{
			if (onDone != null) onDone(null);
			return;
		}
		int requestRevision = MetaTestSandbox.Revision;
		string query = "playerId=" + UnityWebRequest.EscapeURL(PlayerIdentity.PlayerId)
			+ "&gameVersion=" + UnityWebRequest.EscapeURL(DeckNetworkClient.GameVersion);
		DeckNetworkClient.Me.GetJson(StatePath, query,
			body =>
			{
				if (MetaTestSandbox.BlocksServerTraffic || requestRevision != MetaTestSandbox.Revision)
				{
					if (onDone != null) onDone(null);
					return;
				}
				var server = MetaStateJson.ParseState(body);
				var local = MetaProgressStore.Current;
				bool changed = Merge(server, local);
				MetaProgressStore.Save();
				Debug.Log("[MetaState] merged xp=" + local.careerXp.ToString("0.##")
					+ " picks=" + local.picksGranted + " owned=" + local.owned.Count
					+ " changed=" + changed);
				if (onDone != null) onDone(local);
			},
			(error, status) =>
			{
				Debug.LogWarning("[MetaState] state fetch failed: " + error + " (" + status + ")");
				if (onDone != null) onDone(null);
			});
	}

	/// <summary>
	/// Queue the concluded settlement's snapshot and try to flush. Sending the FULL mirror is what
	/// makes replays safe: MAX merges cannot regress, and `openId` makes a duplicate a no-op.
	/// fallbackOpenId covers the bypass path (no stored session) - it must be unique per run end.
	/// </summary>
	public static void CommitSettlement(MetaSettleSession session, MetaProgress progress, string fallbackOpenId = null)
	{
		if (progress == null) return;
		if (MetaTestSandbox.BlocksServerTraffic) return;
		var config = ServerConfig.Active;
		if (config == null || !config.enabled) return;
		if (!PlayerIdentity.HasIdentity) return;
		string openId = session != null && !string.IsNullOrEmpty(session.OpenId) ? session.OpenId : fallbackOpenId;
		if (string.IsNullOrEmpty(openId)) openId = "auto-" + progress.picksGranted;
		string json = MetaStateJson.BuildCommitPayload(
			PlayerIdentity.PlayerId, openId, progress.careerXp, progress.picksGranted,
			progress.concludedRuns, progress.owned, progress.fixedUnlocks, progress.metaTiers,
			DeckNetworkClient.GameVersion, "pack");
		// EnqueueRaw: the payload is already JSON (Enqueue would re-serialize a string literal).
		if (!UploadOutbox.IsUploadEnabled(NetUploadKind.MetaCommit)) return;
		UploadOutbox.EnqueueRaw(NetUploadKind.MetaCommit.ToString(), CommitPath, json);
		UploadOutbox.Flush();
	}

		/// <summary>
		/// Server wins on every monotonic axis (xp / picks / tiers / concludedRuns MAX), unlocks and
		/// fixedUnlocks union. Returns whether the local mirror changed. Never lowers a local value:
		/// a lost response cannot roll the player back. Fixed unlock ids are a SEPARATE axis from the
		/// card `unlocks`: unknown catalog ids are dropped and they never fire the compendium notice
		/// (plan §4.5.4).
		/// </summary>
		public static bool Merge(MetaStateJson.State server, MetaProgress local)
		{
			if (server == null || local == null) return false;
			bool changed = false;
			double xp = server.xp;
			if (xp > local.careerXp + 0.0001) { local.careerXp = (float)xp; changed = true; }
			if (server.picksGranted > local.picksGranted) { local.picksGranted = server.picksGranted; changed = true; }
			if (server.concludedRuns > local.concludedRuns) { local.concludedRuns = server.concludedRuns; changed = true; }
			foreach (string id in server.unlocks)
			{
				if (string.IsNullOrEmpty(id)) continue;
				if (local.owned.Add(id))
				{
					changed = true;
					CompendiumUnlockNotice.MarkUnlocked(id);
				}
			}
			foreach (string id in server.fixedUnlocks)
			{
				if (string.IsNullOrEmpty(id) || !MetaFixedUnlockCatalog.IsKnown(id)) continue;
				if (local.fixedUnlocks.Add(id)) changed = true;
			}
			foreach (var pair in server.meta)
			{
				if (local.MetaTier(pair.Key) < pair.Value)
				{
					local.metaTiers[pair.Key] = pair.Value;
					changed = true;
				}
			}
			return changed;
		}
}
