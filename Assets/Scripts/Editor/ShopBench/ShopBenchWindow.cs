using System;
using System.Collections.Generic;
using System.Text;
using DefaultNamespace.Managers;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Editor-only manual bench for the two systems Card Bench does not reach:
/// (1) Utility passives through UtilityShopBonus.Compute / ShopBoardPipeline.GenerateBoard,
/// (2) the meta victory settlement through MetaSettleService + a sandboxed MetaProgressStore save round-trip.
/// It never enters Play Mode and never writes the real meta mirror.
/// </summary>
public sealed class ShopBenchWindow : EditorWindow
{
	private const string WindowTitle = "Shop & Save Bench";

	private int _tab;
	private int _selectedUtility;
	private readonly List<string> _utilityIds = new List<string>();
	private ShopBenchUtilityState _utility;
	private ShopBenchMetaState _meta;

	private int _wins = 5;
	private int _losses;
	private int _target = 5;
	private int _games = 10;
	private string _savePath = "";
	private string _saveReport = "";
	private string _status = "";
	private Vector2 _utilityScroll;
	private Vector2 _metaScroll;

	[MenuItem("Tools/Benches/Shop & Save Bench")]
	public static void Open()
	{
		ShopBenchWindow window = GetWindow<ShopBenchWindow>();
		window.titleContent = new GUIContent(WindowTitle);
		window.minSize = new Vector2(660, 560);
		window.Show();
	}

	private void OnEnable()
	{
		ShopBenchCatalog.Refresh();
		_utility = new ShopBenchUtilityState();
		_meta = new ShopBenchMetaState(1);
		_savePath = ShopBenchSaveBench.DefaultPath;
		RebuildUtilityIds();
		_utility.Recompute();
	}

	private void RebuildUtilityIds()
	{
		_utilityIds.Clear();
		foreach (ShopBenchUtilityInfo info in ShopBenchCatalog.Utilities) _utilityIds.Add(info.CardTypeId);
		_selectedUtility = Mathf.Clamp(_selectedUtility, 0, Mathf.Max(0, _utilityIds.Count - 1));
	}

	private void OnGUI()
	{
		_tab = GUILayout.Toolbar(_tab, new[] { "Utility", "Victory & Save" });
		if (!string.IsNullOrEmpty(_status)) EditorGUILayout.HelpBox(_status, MessageType.Info);
		if (!string.IsNullOrEmpty(ShopBenchCatalog.LastError))
			EditorGUILayout.HelpBox("Catalog error: " + ShopBenchCatalog.LastError, MessageType.Error);
		if (_tab == 0) DrawUtilityTab();
		else DrawVictoryTab();
	}

	private void DrawUtilityTab()
	{
		if (_utility == null) return;
		EditorGUILayout.LabelField("Utility sandbox (Editor only)", EditorStyles.boldLabel);
		EditorGUILayout.HelpBox("Owned UTILITY_* copies feed UtilityShopBonus.Compute and one seeded ShopBoardPipeline.GenerateBoard. No ShopManager scene object is created.", MessageType.None);
		if (_utilityIds.Count == 0)
		{
			EditorGUILayout.LabelField("No utility prefabs found under " + ShopBenchCatalog.CardsRoot);
			return;
		}

		int selected = EditorGUILayout.Popup("Utility to add", _selectedUtility, _utilityIds.ToArray());
		if (selected != _selectedUtility) _selectedUtility = selected;
		ShopBenchUtilityInfo info = ShopBenchCatalog.Find(_utilityIds[_selectedUtility]);
		if (info != null) EditorGUILayout.HelpBox(ShopBenchReport.DescribeUtilityInfo(info), MessageType.None);

		using (new EditorGUILayout.HorizontalScope())
		{
			if (GUILayout.Button("Add 1 copy"))
			{
				_utility.Add(_utilityIds[_selectedUtility]);
				_utility.Recompute();
				_status = "";
			}
			if (GUILayout.Button("Remove 1 copy"))
			{
				_utility.Remove(_utilityIds[_selectedUtility]);
				_utility.Recompute();
				_status = "";
			}
			if (GUILayout.Button("Clear all"))
			{
				_utility.Clear();
				_utility.Recompute();
			}
			if (GUILayout.Button("Recompute"))
			{
				_utility.Recompute();
				_status = _utility.LastError;
			}
		}

		var owned = new List<string>();
		foreach (KeyValuePair<string, int> pair in _utility.Counts) owned.Add(pair.Key + " x" + pair.Value);
		owned.Sort(StringComparer.Ordinal);
		EditorGUILayout.LabelField("Owned (" + _utility.Counts.Count + " kinds): " + (owned.Count == 0 ? "(none)" : string.Join(", ", owned)));

		EditorGUILayout.Space();
		EditorGUILayout.LabelField("Inputs", EditorStyles.boldLabel);
		using (new EditorGUILayout.HorizontalScope())
		{
			using (new EditorGUILayout.VerticalScope())
			{
				_utility.Inputs.Seed = EditorGUILayout.IntField("Seed", _utility.Inputs.Seed);
				_utility.Inputs.SessionNum = Mathf.Max(1, EditorGUILayout.IntField("Session number", _utility.Inputs.SessionNum));
				_utility.Inputs.BoardIndex = Mathf.Max(0, EditorGUILayout.IntField("Board index", _utility.Inputs.BoardIndex));
				_utility.Inputs.CombatSlots = Mathf.Max(0, EditorGUILayout.IntField("Combat slots", _utility.Inputs.CombatSlots));
				_utility.Inputs.UtilitySlots = Mathf.Max(0, EditorGUILayout.IntField("Utility slots", _utility.Inputs.UtilitySlots));
				_utility.Inputs.MixedPool = EditorGUILayout.Toggle("Mixed pool", _utility.Inputs.MixedPool);
				_utility.Inputs.UtilityBoardChancePercent = EditorGUILayout.FloatField("Utility board chance %", _utility.Inputs.UtilityBoardChancePercent);
				_utility.Inputs.DeckSizeAtCeiling = EditorGUILayout.Toggle("Deck size at ceiling", _utility.Inputs.DeckSizeAtCeiling);
				_utility.Inputs.UpgradeCapAtCeiling = EditorGUILayout.Toggle("Upgrade cap at ceiling", _utility.Inputs.UpgradeCapAtCeiling);
				_utility.Inputs.ForceRare = EditorGUILayout.Toggle("Force rare", _utility.Inputs.ForceRare);
			}
			using (new EditorGUILayout.VerticalScope())
			{
				_utility.Inputs.PayCheckBase = EditorGUILayout.IntField("Paycheck base", _utility.Inputs.PayCheckBase);
				_utility.Inputs.HpMaxOg = EditorGUILayout.IntField("HP max base", _utility.Inputs.HpMaxOg);
				_utility.Inputs.DeckSizeOg = EditorGUILayout.IntField("Deck size base", _utility.Inputs.DeckSizeOg);
				_utility.Inputs.DeckSizeCeiling = EditorGUILayout.IntField("Deck size ceiling", _utility.Inputs.DeckSizeCeiling);
				_utility.Inputs.UpgradeCapOg = EditorGUILayout.IntField("Upgrade cap base", _utility.Inputs.UpgradeCapOg);
				_utility.Inputs.UpgradeCapCeiling = EditorGUILayout.IntField("Upgrade cap ceiling", _utility.Inputs.UpgradeCapCeiling);
				_utility.Inputs.SlotPurchases = Mathf.Max(0, EditorGUILayout.IntField("Deck slot purchases", _utility.Inputs.SlotPurchases));
				_utility.Inputs.UpgradeSlotPurchases = Mathf.Max(0, EditorGUILayout.IntField("Upgrade slot purchases", _utility.Inputs.UpgradeSlotPurchases));
				_utility.Inputs.PaidRerollsThisVisit = Mathf.Max(0, EditorGUILayout.IntField("Paid rerolls this visit", _utility.Inputs.PaidRerollsThisVisit));
				_utility.Inputs.MetaIncomeBonus = EditorGUILayout.IntField("Meta income bonus", _utility.Inputs.MetaIncomeBonus);
				_utility.Inputs.MetaHpBonus = EditorGUILayout.IntField("Meta HP bonus", _utility.Inputs.MetaHpBonus);
			}
		}

		using (new EditorGUILayout.HorizontalScope())
		{
			if (GUILayout.Button("Recompute bonus + numbers + board"))
			{
				_utility.Recompute();
				_status = _utility.LastError;
			}
			if (GUILayout.Button("Copy report"))
				EditorGUIUtility.systemCopyBuffer = BuildUtilityText();
		}

		_utilityScroll = EditorGUILayout.BeginScrollView(_utilityScroll, GUILayout.ExpandHeight(true));
		EditorGUILayout.TextArea(BuildUtilityText(), GUILayout.ExpandHeight(true));
		EditorGUILayout.EndScrollView();
	}

	private string BuildUtilityText()
	{
		if (_utility == null) return "";
		var sb = new StringBuilder();
		sb.AppendLine("== Utility bench ==");
		sb.AppendLine("seed " + _utility.Inputs.Seed + " | session " + _utility.Inputs.SessionNum + " | board " + _utility.Inputs.BoardIndex);
		sb.AppendLine();
		sb.AppendLine("-- derived numbers --");
		sb.AppendLine(ShopBenchReport.DescribeNumbers(_utility.Numbers));
		sb.AppendLine();
		sb.AppendLine("-- bonus --");
		sb.AppendLine(ShopBenchReport.DescribeBonus(_utility.Bonus));
		sb.AppendLine();
		sb.AppendLine("-- board preview --");
		sb.AppendLine(ShopBenchReport.DescribeBoard(_utility.Board, _utility.Inputs));
		if (!string.IsNullOrEmpty(_utility.LastError)) sb.AppendLine("ERROR: " + _utility.LastError);
		return sb.ToString();
	}

	private void DrawVictoryTab()
	{
		if (_meta == null) return;
		EditorGUILayout.LabelField("Victory / meta settlement sandbox (Editor only)", EditorStyles.boldLabel);
		EditorGUILayout.HelpBox("Runs the real MetaSettleService.ApplyRunEnd / ClaimPick on an in-memory MetaProgress with a seeded System.Random. The Save round-trip uses MetaProgressStore.OverrideFilePathForTests and restores the store afterwards, so the real mirror is never written.", MessageType.None);

		if (!_meta.IsReady)
		{
			EditorGUILayout.HelpBox("MetaConfig or the shop pool is missing.", MessageType.Error);
			return;
		}

		int seed = EditorGUILayout.IntField("Seed", _meta.Seed);
		if (seed != _meta.Seed)
		{
			_meta.Seed = seed;
			_meta.ResetRng();
		}

		EditorGUILayout.LabelField("MetaProgress tiers", EditorStyles.boldLabel);
		if (_meta.Config.roster != null)
		{
			foreach (MetaRosterEntry entry in _meta.Config.roster)
			{
				if (entry == null) continue;
				int current = _meta.Progress.MetaTier(entry.id);
				int next = EditorGUILayout.IntSlider(entry.id + " (0-" + entry.cap + ")", current, 0, entry.cap);
				if (next != current) _meta.Progress.metaTiers[entry.id] = next;
			}
		}
		using (new EditorGUILayout.HorizontalScope())
		{
			if (GUILayout.Button("Reset sandbox progress"))
			{
				_meta.ResetSandbox();
				_saveReport = "";
				_status = "";
			}
			if (GUILayout.Button("Copy progress summary"))
				EditorGUIUtility.systemCopyBuffer = ShopBenchReport.DescribeProgress(_meta.Progress, _meta.Config);
		}

		EditorGUILayout.Space();
		EditorGUILayout.LabelField("Run-end result → settlement", EditorStyles.boldLabel);
		using (new EditorGUILayout.HorizontalScope())
		{
			_wins = Mathf.Max(0, EditorGUILayout.IntField("Wins", _wins));
			_losses = Mathf.Max(0, EditorGUILayout.IntField("Losses", _losses));
			_target = Mathf.Max(1, EditorGUILayout.IntField("Win target", _target));
			_games = Mathf.Max(1, EditorGUILayout.IntField("Games played", _games));
		}
		using (new EditorGUILayout.HorizontalScope())
		{
			if (GUILayout.Button("ApplyRunEnd (start settlement)"))
			{
				try
				{
					_meta.ApplyRunEnd(_wins, _losses, _target, _games);
					_status = "";
				}
				catch (Exception ex)
				{
					_status = ex.GetType().Name + ": " + ex.Message;
				}
			}
			if (GUILayout.Button("Reset RNG + re-run"))
			{
				_meta.ResetRng();
				try
				{
					_meta.ApplyRunEnd(_wins, _losses, _target, _games);
					_status = "";
				}
				catch (Exception ex)
				{
					_status = ex.GetType().Name + ": " + ex.Message;
				}
			}
		}

		if (_meta.Session != null && !_meta.Session.AllClaimed)
		{
			EditorGUILayout.LabelField("Current row (pick " + _meta.Session.CurrentPick + ") — click to claim an offer:", EditorStyles.boldLabel);
			List<MetaOffer> row = _meta.CurrentRow();
			if (row != null)
			{
				for (int i = 0; i < row.Count; i++)
				{
					if (GUILayout.Button("[" + i + "] " + ShopBenchReport.DescribeOffer(row[i], _meta.Progress, _meta.Config)))
					{
						try
						{
							_meta.Claim(i);
							_status = "";
						}
						catch (Exception ex)
						{
							_status = ex.GetType().Name + ": " + ex.Message;
						}
					}
				}
			}
		}

		EditorGUILayout.Space();
		EditorGUILayout.LabelField("Save round-trip (MetaProgressStore.Save → Load via temp override)", EditorStyles.boldLabel);
		_savePath = EditorGUILayout.TextField("Sandbox save path", _savePath);
		using (new EditorGUILayout.HorizontalScope())
		{
			if (GUILayout.Button("Save → reload → compare"))
			{
				ShopBenchSaveResult result = ShopBenchSaveBench.RoundTrip(_meta.Progress, _savePath);
				_saveReport = BuildSaveText(result);
				_status = "";
			}
			if (GUILayout.Button("Default path")) _savePath = ShopBenchSaveBench.DefaultPath;
			if (GUILayout.Button("Copy meta report"))
				EditorGUIUtility.systemCopyBuffer = BuildMetaText();
		}

		_metaScroll = EditorGUILayout.BeginScrollView(_metaScroll, GUILayout.ExpandHeight(true));
		EditorGUILayout.TextArea(BuildMetaText(), GUILayout.ExpandHeight(true));
		EditorGUILayout.EndScrollView();
	}

	private string BuildMetaText()
	{
		if (_meta == null) return "";
		var sb = new StringBuilder();
		sb.AppendLine("== Victory & Save bench ==");
		sb.AppendLine("-- pool --");
		sb.AppendLine(ShopBenchReport.DescribePool(_meta.Config, _meta.Pool, _games, _meta.Progress));
		sb.AppendLine();
		sb.AppendLine("-- progress --");
		sb.AppendLine(ShopBenchReport.DescribeProgress(_meta.Progress, _meta.Config));
		sb.AppendLine();
		sb.AppendLine("-- session --");
		sb.AppendLine(ShopBenchReport.DescribeSession(_meta.Session, _meta.Progress, _meta.Config));
		if (!string.IsNullOrEmpty(_saveReport))
		{
			sb.AppendLine();
			sb.AppendLine("-- save round-trip --");
			sb.AppendLine(_saveReport);
		}
		return sb.ToString();
	}

	private static string BuildSaveText(ShopBenchSaveResult result)
	{
		if (result == null) return "(no result)";
		var sb = new StringBuilder();
		sb.AppendLine("path: " + result.Path);
		sb.AppendLine("reloadMatches: " + result.ReloadMatches);
		if (!string.IsNullOrEmpty(result.Error)) sb.AppendLine("error: " + result.Error);
		if (result.Differences.Count > 0) sb.AppendLine("differences: " + string.Join("; ", result.Differences));
		sb.AppendLine("json:");
		sb.AppendLine(result.Json);
		return sb.ToString();
	}
}
