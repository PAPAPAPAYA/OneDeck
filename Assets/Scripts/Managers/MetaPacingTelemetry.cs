using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace DefaultNamespace.Managers
{
	/// <summary>
	/// Append-only JSONL telemetry for FTUE matchmaking pacing (plan-ftue-unlock-pacing-2026-12-22 §4.5 / 3a ruling).
	/// Writes meta_pacing_log.jsonl next to other meta logs so expected vs actual win rate by account run
	/// can be compared offline. Record-only: never alters matchmaking or applies pity/failure compensation.
	/// EditMode tests never touch Application.persistentDataPath unless OverrideDirectoryForTests is set.
	/// </summary>
	public static class MetaPacingTelemetry
	{
		public const string LogFileName = "meta_pacing_log.jsonl";

		public static string OverrideDirectoryForTests;

		public static string LogFilePath
		{
			get { return Path.Combine(OverrideDirectoryForTests ?? Application.persistentDataPath, LogFileName); }
		}

		private static bool warnedOnce;

		[Serializable]
		private class FtueSlateDto
		{
			public string @event;
			public string utc;
			public int runNumber;
			public int battleIndex;
			public int battleCount;
			public int playerRating;
			public int targetOffset;
			public int targetRating;
			public float targetExpectedWinRate;
			public int candidateCount;
			public int minCandidateEffectiveRating;
			public bool preferWeakest;
			public List<int> chosenDeckIds;
			public List<int> chosenEffectiveRatings;
			public List<float> chosenExpectedWinRates;
			public List<int> bounties;
		}

		[Serializable]
		private class FtueBattleResultDto
		{
			public string @event;
			public string utc;
			public int runNumber;
			public int battleIndex;
			public string outcome;
			public int bounty;
			public int targetRating;
			public int opponentEffectiveRating;
			public int playerRating;
			public float actualExpectedWinRate;
		}

		public static void LogSlate(int runNumber, int battleIndex, int battleCount, int playerRating,
			int targetOffset, int targetRating, List<OpponentDeckEntry> window, List<OpponentDeckEntry> chosen,
			List<int> bounties, bool preferWeakest, OpponentMatchingConfigSO cfg = null)
		{
			try
			{
				if (!CanWriteNow()) return;

				int candidateCount = window != null ? window.Count : 0;
				int minEffective = 0;
				bool foundEffective = false;
				if (window != null)
				{
					for (int i = 0; i < window.Count; i++)
					{
						OpponentDeckEntry d = window[i];
						if (d == null) continue;
						int eff = OpponentStrengthPlanner.EffectiveRating(d, battleIndex, cfg);
						if (!foundEffective || eff < minEffective)
						{
							minEffective = eff;
							foundEffective = true;
						}
					}
				}

				var dto = new FtueSlateDto
				{
					@event = "ftue_slate",
					utc = DateTime.UtcNow.ToString("o"),
					runNumber = runNumber,
					battleIndex = battleIndex,
					battleCount = battleCount,
					playerRating = playerRating,
					targetOffset = targetOffset,
					targetRating = targetRating,
					targetExpectedWinRate = OpponentStrengthPlanner.ExpectedWinRate(playerRating, targetRating),
					candidateCount = candidateCount,
					minCandidateEffectiveRating = foundEffective ? minEffective : 0,
					preferWeakest = preferWeakest,
					chosenDeckIds = new List<int>(),
					chosenEffectiveRatings = new List<int>(),
					chosenExpectedWinRates = new List<float>(),
					bounties = bounties != null ? new List<int>(bounties) : new List<int>()
				};

				if (chosen != null)
				{
					for (int i = 0; i < chosen.Count; i++)
					{
						OpponentDeckEntry d = chosen[i];
						int eff = d != null ? OpponentStrengthPlanner.EffectiveRating(d, battleIndex, cfg) : 0;
						dto.chosenDeckIds.Add(d != null ? d.deckId : 0);
						dto.chosenEffectiveRatings.Add(eff);
						dto.chosenExpectedWinRates.Add(d != null ? OpponentStrengthPlanner.ExpectedWinRate(playerRating, eff) : 0f);
					}
				}

				AppendLine(JsonUtility.ToJson(dto));
			}
			catch (Exception e)
			{
				WarnOnce(e);
			}
		}

		public static void LogBattleResult(int runNumber, int battleIndex, string outcome, int bounty,
			int targetRating, int opponentEffectiveRating, int playerRating)
		{
			try
			{
				if (!CanWriteNow()) return;

				var dto = new FtueBattleResultDto
				{
					@event = "ftue_battle_result",
					utc = DateTime.UtcNow.ToString("o"),
					runNumber = runNumber,
					battleIndex = battleIndex,
					outcome = outcome ?? "",
					bounty = bounty,
					targetRating = targetRating,
					opponentEffectiveRating = opponentEffectiveRating,
					playerRating = playerRating,
					actualExpectedWinRate = opponentEffectiveRating > 0
						? OpponentStrengthPlanner.ExpectedWinRate(playerRating, opponentEffectiveRating)
						: 0f
				};

				AppendLine(JsonUtility.ToJson(dto));
			}
			catch (Exception e)
			{
				WarnOnce(e);
			}
		}

		public static void ResetForTests()
		{
			OverrideDirectoryForTests = null;
			warnedOnce = false;
		}

		private static bool CanWriteNow()
		{
			// EditMode tests run outside Play Mode; never write into the developer's real log without an explicit override.
			return Application.isPlaying || !string.IsNullOrEmpty(OverrideDirectoryForTests);
		}

		private static void AppendLine(string jsonLine)
		{
			string path = LogFilePath;
			string dir = Path.GetDirectoryName(path);
			if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
			File.AppendAllText(path, jsonLine + "\n", new System.Text.UTF8Encoding(false));
		}

		private static void WarnOnce(Exception e)
		{
			if (warnedOnce) return;
			warnedOnce = true;
			Debug.LogWarning("[MetaPacingTelemetry] Failed to write pacing log: " + e.Message);
		}
	}
}
