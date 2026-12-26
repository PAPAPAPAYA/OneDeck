using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using DefaultNamespace.Managers;
using UnityEngine;

namespace TestWriteRead
{
	public class CardWinRateTracker : MonoBehaviour
	{
		#region SINGLETON
		public static CardWinRateTracker Me;

		private void Awake()
		{
			Me = this;
			bool isolated = ServerConfig.SessionTelemetryIsolated;
			_jsonPath = Application.persistentDataPath + (isolated ? "/card_winrate_editor_play.json" : "/card_winrate.json");
			_csvPath = Application.persistentDataPath + (isolated ? "/card_winrate_editor_play.csv" : "/card_winrate.csv");
			LoadData();
			
			if (resetOnStart)
			{
				ClearAllData();
			}
		}
		#endregion

		[Header("System Switch")]
		public bool switchOnTracking = true;
		public bool resetOnStart = false;

		[Header("Debug")]
		[SerializeField] private bool printOnSave = true;

		private CardWinRateData _data;
		private string _jsonPath;
		private string _csvPath;

		private List<string> _currentCombatPlayerCardTypeIDs = new();
		private List<string> _currentCombatEnemyCardTypeIDs = new();

		public void RecordPlayerDeckSnapshot(List<GameObject> playerCardPrefabs)
		{
			if (!switchOnTracking) return;
			
			_currentCombatPlayerCardTypeIDs.Clear();
			
			foreach (var cardPrefab in playerCardPrefabs)
			{
				if (cardPrefab == null) continue;
				
				var cardScript = cardPrefab.GetComponent<CardScript>();
				if (cardScript == null) continue;
				
				string typeID = GetCardTypeID(cardScript);
				if (!string.IsNullOrEmpty(typeID))
				{
					_currentCombatPlayerCardTypeIDs.Add(typeID);
				}
			}
			
			_currentCombatPlayerCardTypeIDs = _currentCombatPlayerCardTypeIDs.Distinct().ToList();
		}

		public void RecordEnemyDeckSnapshot(List<GameObject> enemyCardPrefabs)
		{
			if (!switchOnTracking) return;

			_currentCombatEnemyCardTypeIDs.Clear();

			foreach (var cardPrefab in enemyCardPrefabs)
			{
				if (cardPrefab == null) continue;

				var cardScript = cardPrefab.GetComponent<CardScript>();
				if (cardScript == null) continue;

				string typeID = GetCardTypeID(cardScript);
				if (!string.IsNullOrEmpty(typeID))
				{
					_currentCombatEnemyCardTypeIDs.Add(typeID);
				}
			}

			_currentCombatEnemyCardTypeIDs = _currentCombatEnemyCardTypeIDs.Distinct().ToList();
		}

		/// <summary>
		/// Called at combat end, updates stats for all participating cards.
		/// Draw accounting (draw plan Step 2): every real outcome counts into combats — player
		/// cards take the outcome as-is, enemy cards invert only Win &lt;-&gt; Loss, and both sides
		/// increment the matching draw counter. Abnormal records nothing.
		/// </summary>
		/// <param name="outcome">The combat's resolved outcome (never Abnormal at the call sites that matter).</param>
		/// <param name="sessionNum">Session the fought combat belonged to (plan §2.7 session bucketing)</param>
		public void RecordCombatResult(CombatOutcome outcome, int sessionNum)
		{
			if (!switchOnTracking) return;
			if (outcome == CombatOutcome.Abnormal) return;
			if (_currentCombatPlayerCardTypeIDs.Count == 0 && _currentCombatEnemyCardTypeIDs.Count == 0) return;

			// Enemy cards invert only Win <-> Loss; both sides keep the same draw outcome.
			CombatOutcome enemyOutcome = outcome == CombatOutcome.Win ? CombatOutcome.Loss
				: outcome == CombatOutcome.Loss ? CombatOutcome.Win
				: outcome;

			foreach (var cardTypeID in _currentCombatPlayerCardTypeIDs)
			{
				UpdateCardStats(cardTypeID, outcome);
				UpdateSessionCardStats(cardTypeID, sessionNum, outcome);
			}

			foreach (var cardTypeID in _currentCombatEnemyCardTypeIDs)
			{
				UpdateCardStats(cardTypeID, enemyOutcome);
				UpdateSessionCardStats(cardTypeID, sessionNum, enemyOutcome);
			}

			SaveData();

			if (printOnSave)
			{
			}
		}

		private CardStats GetOrCreateStats(string cardTypeID)
		{
			var existing = _data.allCardStats.Find(s => s.cardTypeID == cardTypeID);
			if (existing != null) return existing;

			var newStats = new CardStats
			{
				cardTypeID = cardTypeID,
				totalCombats = 0,
				wins = 0,
				losses = 0
			};
			_data.allCardStats.Add(newStats);
			return newStats;
		}

		private void UpdateCardStats(string cardTypeID, CombatOutcome outcome)
		{
			var stats = GetOrCreateStats(cardTypeID);
			stats.totalCombats++;

			switch (outcome)
			{
				case CombatOutcome.Win: stats.wins++; break;
				case CombatOutcome.Loss: stats.losses++; break;
				case CombatOutcome.DrawNatural: stats.drawsNatural++; break;
				case CombatOutcome.DrawForced: stats.drawsForced++; break;
			}
		}

		/// <summary>
		/// Update the per-(card, session) bucket used by the stats snapshot upload (plan §2.7).
		/// </summary>
		private void UpdateSessionCardStats(string cardTypeID, int sessionNum, CombatOutcome outcome)
		{
			var stats = _data.sessionCardStats.Find(s => s.cardTypeID == cardTypeID && s.sessionNum == sessionNum);
			if (stats == null)
			{
				stats = new SessionCardStats
				{
					cardTypeID = cardTypeID,
					sessionNum = sessionNum,
					combats = 0,
					wins = 0,
					losses = 0
				};
				_data.sessionCardStats.Add(stats);
			}
			stats.combats++;

			switch (outcome)
			{
				case CombatOutcome.Win: stats.wins++; break;
				case CombatOutcome.Loss: stats.losses++; break;
				case CombatOutcome.DrawNatural: stats.drawsNatural++; break;
				case CombatOutcome.DrawForced: stats.drawsForced++; break;
			}

			StatsSnapshotUploader.MarkDirty();
		}

		public List<SessionCardStats> GetSessionStatsForUpload()
		{
			return _data.sessionCardStats;
		}

		private string GetCardTypeID(CardScript cardScript)
		{
			if (!string.IsNullOrEmpty(cardScript.cardTypeID))
			{
				return cardScript.cardTypeID;
			}
			
			return cardScript.name;
		}

		#region Data Persistence

		private void LoadData()
		{
			if (File.Exists(_jsonPath))
			{
				try
				{
					var json = File.ReadAllText(_jsonPath);
					_data = JsonUtility.FromJson<CardWinRateData>(json);
					if (_data == null)
					{
						_data = new CardWinRateData();
					}
					else
					{
						if (_data.allCardStats == null)
							_data.allCardStats = new List<CardStats>();
					}
				}
				catch (Exception)
				{
					_data = new CardWinRateData();
				}
			}
			else
			{
				_data = new CardWinRateData();
			}
		}

		private void SaveData()
		{
			if (!switchOnTracking) return;
			
			_data.lastUpdated = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss");
			
			try
			{
				var json = JsonUtility.ToJson(_data, true);
				File.WriteAllText(_jsonPath, json);
				if (printOnSave)
				{
				}
			}
			catch (Exception)
			{
			}
		}

		#endregion

		#region CSV Export

		public void ExportToCSV()
		{
			if (_data.allCardStats.Count == 0)
			{
				return;
			}

			var sb = new StringBuilder();
			
			sb.AppendLine("CardTypeID,TotalCombats,Wins,Losses,DrawsNatural,DrawsForced,WinRate,LastUpdated");

			var sortedStats = _data.allCardStats
				.OrderByDescending(s => s.WinRate)
				.ThenByDescending(s => s.totalCombats)
				.ToList();

			foreach (var stat in sortedStats)
			{
				sb.AppendLine($"{stat.cardTypeID},{stat.totalCombats},{stat.wins},{stat.losses},{stat.drawsNatural},{stat.drawsForced},{stat.WinRate:F4},{_data.lastUpdated}");
			}

			try
			{
				File.WriteAllText(_csvPath, sb.ToString(), Encoding.UTF8);
			}
			catch (Exception)
			{
			}
		}

		#endregion

		#region Query Interface

		public CardStats GetCardStats(string cardTypeID)
		{
			return _data.allCardStats.Find(s => s.cardTypeID == cardTypeID);
		}

		public void PrintReport()
		{
			if (_data.allCardStats.Count == 0)
			{
				return;
			}

			
			var sortedStats = _data.allCardStats
				.OrderByDescending(s => s.WinRate)
				.ThenByDescending(s => s.totalCombats)
				.ToList();

			foreach (var stat in sortedStats)
			{
			}
			
		}

		public void ClearAllData()
		{
			_data = new CardWinRateData();
			if (File.Exists(_jsonPath))
			{
				File.Delete(_jsonPath);
			}
			if (File.Exists(_csvPath))
			{
				File.Delete(_csvPath);
			}
		}

		public string GetAllStatsReportString()
		{
			if (_data == null || _data.allCardStats.Count == 0)
			{
				return "No card win rate data yet.";
			}

			var sb = new StringBuilder();
			sb.AppendLine("=== CARD WIN RATE ===");

			var sortedStats = _data.allCardStats
				.OrderByDescending(s => s.WinRate)
				.ThenByDescending(s => s.totalCombats)
				.ToList();

			foreach (var stat in sortedStats)
			{
				sb.AppendLine(stat.ToString());
			}

			sb.AppendLine($"Total cards tracked: {_data.allCardStats.Count}");
			return sb.ToString();
		}

		#endregion

		#region Debug Hotkeys
		// Hotkey instructions (must be active in Game view):
		// Ctrl + Shift + P: Print win rate report to console
		// Ctrl + Shift + E: Export CSV file to persistent path
		// Ctrl + Shift + C: Clear all statistics data (use with caution)

		private void Update()
		{
			if (Input.GetKeyDown(KeyCode.P) && Input.GetKey(KeyCode.LeftShift) && Input.GetKey(KeyCode.LeftControl))
			{
				PrintReport();
			}
			
			if (Input.GetKeyDown(KeyCode.E) && Input.GetKey(KeyCode.LeftShift) && Input.GetKey(KeyCode.LeftControl))
			{
				ExportToCSV();
			}
			
			if (Input.GetKeyDown(KeyCode.C) && Input.GetKey(KeyCode.LeftShift) && Input.GetKey(KeyCode.LeftControl))
			{
				ClearAllData();
			}
		}

		#endregion
	}
}
