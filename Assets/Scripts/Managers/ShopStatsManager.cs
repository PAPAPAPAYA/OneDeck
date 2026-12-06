using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnityEngine;

namespace DefaultNamespace.Managers
{
	[Serializable]
	public class CardShopStats
	{
		public string cardTypeID;
		public string cardName;
		public int appearCount;
		public int boughtCount;
		public int utilityBoardAppearCount;
		public int utilityBoardBoughtCount;


		public float PurchaseRate => appearCount > 0 ? (float)boughtCount / appearCount : 0f;
		
		public override string ToString()
		{
			return $"[{cardTypeID}] {cardName}: Purchase Rate {PurchaseRate:P1} ({boughtCount} bought/{appearCount} appeared)";
		}
	}

	/// <summary>
	/// Per-(card, session) shop bucket used for the stats snapshot upload (plan §2.7).
	/// The flat cardStats totals stay the display/CSV source of truth.
	/// </summary>
	[Serializable]
	public class ShopSessionStats
	{
		public string cardTypeID;
		public int sessionNum;
		public int appear;
		public int bought;
		public int utilAppear;
		public int utilBought;
	}

	[Serializable]
	public class ShopStatsData
	{
		public List<CardShopStats> cardStats = new List<CardShopStats>();
		public List<ShopSessionStats> sessionCardStats = new List<ShopSessionStats>();
		public int totalShopVisits;
		public int totalRerolls;
		public string lastUpdated;

		public ShopStatsData()
		{
			lastUpdated = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss");
		}
	}

	/// <summary>
	/// Shop stats manager
	/// Features:
	/// 1. Record card appear count and bought count in shop
	/// 2. Record shop visit count and reroll count
	/// 3. Save to local JSON
	/// 4. Export CSV report
	/// 
	/// Shortcuts (used in Game view):
	/// - Ctrl+Shift+P: Print stats report
	/// - Ctrl+Shift+E: Export CSV file
	/// - Ctrl+Shift+R: Reset stats
	/// </summary>
	public class ShopStatsManager : MonoBehaviour
	{
		#region Singleton
		public static ShopStatsManager Me;
		#endregion

		[Header("System Switch")]
		public bool enableStats = true;
		public bool resetOnStart = false;

		[Header("Debug")]
		[SerializeField] private bool printOnSave = true;

		private ShopStatsData _statsData;
		private string _jsonPath;
		private string _csvPath;

		private bool _pendingSave = false;

		/// <summary>Test seam: when set, overrides the persistentDataPath directory for the stats JSON/CSV files.</summary>
		public static string OverrideDirectoryForTests;

		// Per-visit staging buffer (2026-09-05): shop stats only reach the lifetime counters
		// via CommitStagedVisit(), which PhaseManager calls at the combat settlement point -
		// a visit whose combat never finishes contributes nothing to shop_stats.json or the
		// stats snapshot upload (plans/plan-combat-completion-upload-gate-2026-09-06.md).
		[Serializable]
		private class StagedCardStats
		{
			public string cardTypeID;
			public string cardName;
			public int appear;
			public int bought;
			public int utilAppear;
			public int utilBought;
		}
		private readonly List<StagedCardStats> _stagedCards = new List<StagedCardStats>();
		private int _stagedRerolls;
		private bool _stagedVisit;

		private void Awake()
		{
			Me = this;
			EnsureInitialized();

			if (resetOnStart)
			{
				ResetStats();
			}
		}

		// Lazy init: Awake does not run for AddComponent in EditMode tests, so every public
		// entry point initializes on demand; idempotent in play mode where Awake pre-inits.
		private bool _initialized;

		private void EnsureInitialized()
		{
			if (_initialized) return;
			string dataDir = OverrideDirectoryForTests ?? Application.persistentDataPath;
			_jsonPath = Path.Combine(dataDir, "shop_stats.json");
			_csvPath = Path.Combine(dataDir, "shop_stats.csv");
			LoadStats();
			_initialized = true;
		}

		public void RecordCardAppeared(string cardTypeID, string cardName = "", bool onUtilityBoard = false)
		{
			if (!enableStats) return;
			EnsureInitialized();

			var stat = GetOrCreateStagedStat(cardTypeID, cardName);
			stat.appear++;
			if (onUtilityBoard) stat.utilAppear++;
		}

		public void RecordCardBought(string cardTypeID, string cardName = "", bool onUtilityBoard = false)
		{
			if (!enableStats) return;
			EnsureInitialized();

			var stat = GetOrCreateStagedStat(cardTypeID, cardName);
			stat.bought++;
			if (onUtilityBoard) stat.utilBought++;
		}

		public void RecordShopVisit()
		{
			if (!enableStats) return;
			EnsureInitialized();

			_stagedVisit = true;
		}

		public void RecordReroll()
		{
			if (!enableStats) return;
			EnsureInitialized();

			_stagedRerolls++;
		}

		public void CommitStagedVisit()
		{
			EnsureInitialized();
			if (_statsData == null) return;
			if (_stagedCards.Count == 0 && _stagedRerolls == 0 && !_stagedVisit) return;

			int sessionNum = StatsSnapshotUploader.CurrentSessionNum();
			foreach (StagedCardStats staged in _stagedCards)
			{
				// flat card totals (display / CSV source of truth)
				CardShopStats stat = GetOrCreateCardStat(staged.cardTypeID, staged.cardName);
				stat.appearCount += staged.appear;
				stat.boughtCount += staged.bought;
				stat.utilityBoardAppearCount += staged.utilAppear;
				stat.utilityBoardBoughtCount += staged.utilBought;

				// per-(card, session) bucket for the stats snapshot upload (plan §2.7)
				ShopSessionStats bucket = _statsData.sessionCardStats.Find(
					s => s.cardTypeID == staged.cardTypeID && s.sessionNum == sessionNum);
				if (bucket == null)
				{
					bucket = new ShopSessionStats
					{
						cardTypeID = staged.cardTypeID,
						sessionNum = sessionNum,
						appear = 0,
						bought = 0,
						utilAppear = 0,
						utilBought = 0
					};
					_statsData.sessionCardStats.Add(bucket);
				}
				bucket.appear += staged.appear;
				bucket.bought += staged.bought;
				bucket.utilAppear += staged.utilAppear;
				bucket.utilBought += staged.utilBought;
			}
			if (_stagedVisit) _statsData.totalShopVisits++;
			_statsData.totalRerolls += _stagedRerolls;

			_stagedCards.Clear();
			_stagedRerolls = 0;
			_stagedVisit = false;

			_pendingSave = true;
			StatsSnapshotUploader.MarkDirty();
		}

		public void Flush()
		{
			EnsureInitialized();
			if (_pendingSave)
			{
				SaveStats();
				_pendingSave = false;
			}
		}

		private CardShopStats GetOrCreateCardStat(string cardTypeID, string cardName = "")
		{
			var stat = _statsData.cardStats.Find(s => s.cardTypeID == cardTypeID);
			if (stat == null)
			{
				stat = new CardShopStats
				{
					cardTypeID = cardTypeID,
					cardName = cardName,
					appearCount = 0,
					boughtCount = 0
				};
				_statsData.cardStats.Add(stat);
			}
			else if (string.IsNullOrEmpty(stat.cardName) && !string.IsNullOrEmpty(cardName))
			{
				stat.cardName = cardName;
			}
			return stat;
		}

		private StagedCardStats GetOrCreateStagedStat(string cardTypeID, string cardName = "")
		{
			var stat = _stagedCards.Find(s => s.cardTypeID == cardTypeID);
			if (stat == null)
			{
				stat = new StagedCardStats
				{
					cardTypeID = cardTypeID,
					cardName = cardName
				};
				_stagedCards.Add(stat);
			}
			else if (string.IsNullOrEmpty(stat.cardName) && !string.IsNullOrEmpty(cardName))
			{
				stat.cardName = cardName;
			}
			return stat;
		}

		public CardShopStats GetCardStats(string cardTypeID)
		{
			EnsureInitialized();
			return _statsData.cardStats.Find(s => s.cardTypeID == cardTypeID);
		}

		public List<ShopSessionStats> GetSessionStatsForUpload()
		{
			EnsureInitialized();
			return _statsData.sessionCardStats;
		}

		public int GetTotalShopVisitsForUpload()
		{
			EnsureInitialized();
			return _statsData.totalShopVisits;
		}

		public int GetTotalRerollsForUpload()
		{
			EnsureInitialized();
			return _statsData.totalRerolls;
		}

		public float GetPurchaseRate(string cardTypeID)
		{
			EnsureInitialized();
			var stat = GetCardStats(cardTypeID);
			if (stat == null || stat.appearCount == 0) return 0f;
			return stat.PurchaseRate;
		}

		#region Data Persistence

		public void SaveStats()
		{
			if (!enableStats) return;
			EnsureInitialized();
			if (_statsData == null) return;

			_statsData.lastUpdated = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss");

			try
			{
				string json = JsonUtility.ToJson(_statsData, true);
				File.WriteAllText(_jsonPath, json);
				
				if (printOnSave)
				{
				}
			}
			catch (Exception e)
			{
			}
		}

		public void LoadStats()
		{
			if (File.Exists(_jsonPath))
			{
				try
				{
					string json = File.ReadAllText(_jsonPath);
					_statsData = JsonUtility.FromJson<ShopStatsData>(json);
					
					if (_statsData == null)
					{
						_statsData = new ShopStatsData();
					}
					else
					{
						// Ensure lists are not null (legacy JSON may predate the session buckets)
						if (_statsData.cardStats == null)
							_statsData.cardStats = new List<CardShopStats>();
						if (_statsData.sessionCardStats == null)
							_statsData.sessionCardStats = new List<ShopSessionStats>();
					}
				}
				catch (Exception e)
				{
					_statsData = new ShopStatsData();
				}
			}
			else
			{
				_statsData = new ShopStatsData();
			}
		}

		#endregion

		#region CSV Export

		public void ExportToCSV()
		{
			EnsureInitialized();
			if (_statsData.cardStats.Count == 0)
			{
				return;
			}

			var sb = new StringBuilder();
			
			sb.AppendLine("CardTypeID,CardName,AppearCount,BoughtCount,PurchaseRate,UtilityBoardAppear,UtilityBoardBought,LastUpdated");
			
			var sortedStats = _statsData.cardStats
				.OrderByDescending(s => s.PurchaseRate)
				.ThenByDescending(s => s.appearCount)
				.ToList();
			
			foreach (var stat in sortedStats)
			{
				sb.AppendLine($"{stat.cardTypeID},{stat.cardName},{stat.appearCount},{stat.boughtCount},{stat.PurchaseRate:F4},{stat.utilityBoardAppearCount},{stat.utilityBoardBoughtCount},{_statsData.lastUpdated}");
			}

			try
			{
				File.WriteAllText(_csvPath, sb.ToString(), Encoding.UTF8);
			}
			catch (Exception e)
			{
			}
		}

		#endregion

		#region Query Interface

		public void PrintReport()
		{
			EnsureInitialized();
			if (_statsData.cardStats.Count == 0)
			{
				return;
			}

			
			var sortedStats = _statsData.cardStats
				.OrderByDescending(s => s.PurchaseRate)
				.ThenByDescending(s => s.appearCount)
				.ToList();

			foreach (var stat in sortedStats)
			{
			}
			
		}

		public void ResetStats()
		{
			EnsureInitialized();
			_statsData = new ShopStatsData();
			_pendingSave = false;
			_stagedCards.Clear();
			_stagedRerolls = 0;
			_stagedVisit = false;
			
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
			if (_statsData == null || _statsData.cardStats.Count == 0)
			{
				return "No shop stats data yet.";
			}

			var sb = new StringBuilder();
			sb.AppendLine("=== SHOP STATS ===");
			sb.AppendLine($"Total shop visits: {_statsData.totalShopVisits}");
			sb.AppendLine($"Total rerolls: {_statsData.totalRerolls}");

		int totalAppears = _statsData.cardStats.Sum(s => s.appearCount);
		int utilityAppears = _statsData.cardStats.Sum(s => s.utilityBoardAppearCount);
		int utilityBought = _statsData.cardStats.Sum(s => s.utilityBoardBoughtCount);
		sb.AppendLine($"Utility board share: {(totalAppears > 0 ? (float)utilityAppears / totalAppears : 0f):P1} offers ({utilityAppears}/{totalAppears}), {utilityBought} bought on utility boards");

			var sortedStats = _statsData.cardStats
				.OrderByDescending(s => s.PurchaseRate)
				.ThenByDescending(s => s.appearCount)
				.ToList();

			foreach (var stat in sortedStats)
			{
				sb.AppendLine(stat.ToString());
			}

			sb.AppendLine($"Total cards tracked: {_statsData.cardStats.Count}");
			return sb.ToString();
		}

		#endregion

		#region Lifecycle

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
			
			if (Input.GetKeyDown(KeyCode.R) && Input.GetKey(KeyCode.LeftShift) && Input.GetKey(KeyCode.LeftControl))
			{
				ResetStats();
			}
		}

		private void OnApplicationQuit()
		{
			Flush();
		}

		private void OnDestroy()
		{
			Flush();
		}

		#endregion
	}
}
