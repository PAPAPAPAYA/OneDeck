using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace OneDeckPlayTools
{
	public class RegressionReviewWindow : EditorWindow
	{
		private bool _onlyPending = true;
		private int _groupModeIndex;
		private string _search = "";
		private string _manualSearch = "";
		private bool _manualOpen;
		private readonly Dictionary<string, bool> _groupFoldouts = new Dictionary<string, bool>(StringComparer.Ordinal);
		private readonly Dictionary<string, bool> _rowExpanded = new Dictionary<string, bool>(StringComparer.Ordinal);
		private readonly Dictionary<string, string> _notes = new Dictionary<string, string>(StringComparer.Ordinal);
		private Vector2 _scroll;
		private List<RcCatalogEntry> _allActive;
		private string _projectRoot;

		public static RegressionReviewWindow OpenAndFocus(string sessionId = null)
		{
			var win = GetWindow<RegressionReviewWindow>("Regression Review");
			win.minSize = new Vector2(560, 360);
			if (!string.IsNullOrEmpty(sessionId))
			{
				RegressionReviewStore.EnsureLoaded();
				if (!string.Equals(RegressionReviewStore.SessionId, sessionId, StringComparison.Ordinal))
				{
					RegressionReviewStore.LoadSession(sessionId);
				}
			}
			win.Show();
			win.Focus();
			win.Repaint();
			return win;
		}

		private void OnEnable()
		{
			RegressionReviewStore.EnsureLoaded();
			RegressionReviewStore.Changed += OnStoreChanged;
			EnsureActiveCache();
		}

		private void OnDisable()
		{
			RegressionReviewStore.Changed -= OnStoreChanged;
		}

		private void OnStoreChanged()
		{
			if (this != null) Repaint();
		}

		private void OnInspectorUpdate()
		{
			// Keeps save status and debounce countdown fresh while the user watches the background writer.
			if (RegressionVerdictWriter.IsRunning || RegressionVerdictWriter.PendingCount > 0 || RegressionVerdictWriter.HasError) Repaint();
		}

		private void EnsureActiveCache()
		{
			if (_allActive != null) return;
			_projectRoot = Directory.GetParent(Application.dataPath).FullName;
			_allActive = RcMarkdownParser.LoadAllActiveFromDisk(_projectRoot);
			foreach (ScenarioProbeMatch m in RegressionReviewStore.Matches)
			{
				RcCatalogEntry rc = _allActive.FirstOrDefault(e => e.RcId == m.RcId);
				if (rc == null) continue;
				if (string.IsNullOrEmpty(m.CheckText)) m.CheckText = rc.CheckText;
				if (string.IsNullOrEmpty(m.Title) || m.Title == m.RcId) m.Title = rc.Title;
				if (string.IsNullOrEmpty(m.Category)) m.Category = rc.Category;
				if (string.IsNullOrEmpty(m.EditMode)) m.EditMode = rc.EditMode;
				m.Play = rc.Play;
			}
		}

		private void OnGUI()
		{
			EnsureActiveCache();
			RegressionReviewStore.EnsureLoaded();
			RegressionVerdictWriter.PendingCount.ToString();

			DrawHeader();
			DrawErrorBanner();
			EditorGUILayout.Space(4);
			_scroll = EditorGUILayout.BeginScrollView(_scroll);
			DrawMatchedGroups();
			EditorGUILayout.Space(10);
			DrawManualSection();
			EditorGUILayout.EndScrollView();
		}

		private void DrawHeader()
		{
			EditorGUILayout.BeginVertical(EditorStyles.helpBox);
			EditorGUILayout.BeginHorizontal();
			EditorGUILayout.LabelField("Session:", GUILayout.Width(56));
			List<string> sessions = RegressionReviewStore.ListSavedSessions();
			if (!sessions.Contains(RegressionReviewStore.SessionId) && !string.IsNullOrEmpty(RegressionReviewStore.SessionId)) sessions.Insert(0, RegressionReviewStore.SessionId);
			if (sessions.Count == 0) sessions.Add(RegressionReviewStore.SessionId ?? "");
			int sel = Math.Max(0, sessions.IndexOf(RegressionReviewStore.SessionId));
			int picked = EditorGUILayout.Popup(sel, sessions.ToArray(), GUILayout.Width(230));
			if (sessions.Count > 0 && picked != sel && !string.IsNullOrEmpty(sessions[picked]))
			{
				RegressionReviewStore.LoadSession(sessions[picked]);
			}
			int passed, failed, pending;
			ComputeCounts(out passed, out failed, out pending);
			EditorGUILayout.LabelField($"已通过 {passed} · 未通过 {failed} · 待判定 {pending}", EditorStyles.boldLabel);
			EditorGUILayout.EndHorizontal();

			EditorGUILayout.BeginHorizontal();
			_onlyPending = EditorGUILayout.ToggleLeft(new GUIContent("只看待判定", "勾选时隐藏已标为通过的命中条目"), _onlyPending, GUILayout.Width(110));
			_groupModeIndex = EditorGUILayout.Popup(_groupModeIndex, new[] { "按场景组", "按 Category" }, GUILayout.Width(105));
			EditorGUILayout.LabelField("搜索:", GUILayout.Width(34));
			_search = EditorGUILayout.TextField(_search);
			EditorGUILayout.EndHorizontal();

			EditorGUILayout.BeginHorizontal();
			EditorGUILayout.LabelField(RegressionVerdictWriter.StatusText(), GUILayout.MinWidth(120));
			GUILayout.FlexibleSpace();
			if (GUILayout.Button("立即提交判定", GUILayout.Width(120))) RegressionVerdictWriter.FlushNow();
			EditorGUILayout.EndHorizontal();

			if (RegressionReviewStore.FrameStarved)
			{
				EditorGUILayout.HelpBox("检测到观察窗口内 Unity 帧未推进（编辑器可能未在前台）。这不代表场景未触发，可保持 Game 视图聚焦后重看。", MessageType.Warning);
			}
			EditorGUILayout.EndVertical();
		}

		private void ComputeCounts(out int passed, out int failed, out int pending)
		{
			var countedIds = new HashSet<string>(StringComparer.Ordinal);
			passed = 0; failed = 0; pending = 0;
			foreach (ScenarioProbeMatch m in RegressionReviewStore.Matches)
			{
				if (!countedIds.Add(m.RcId)) continue;
				SavedVerdictInfo v = RegressionReviewStore.GetVerdict(m.RcId);
				string state = v != null && !string.IsNullOrEmpty(v.Result) ? v.Result : m.Verdict;
				if (state == "pass") passed++;
				else if (state == "fail") failed++;
				else pending++;
			}
			foreach (RcCatalogEntry e in _allActive)
			{
				if (countedIds.Contains(e.RcId)) continue;
				SavedVerdictInfo v = RegressionReviewStore.GetVerdict(e.RcId);
				if (v == null || string.IsNullOrEmpty(v.Result)) continue;
				countedIds.Add(e.RcId);
				if (v.Result == "pass") passed++;
				else if (v.Result == "fail") failed++;
			}
		}

		private void DrawErrorBanner()
		{
			if (!RegressionVerdictWriter.HasError) return;
			EditorGUILayout.BeginVertical(EditorStyles.helpBox);
			GUI.color = new Color(1f, 0.86f, 0.86f);
			EditorGUILayout.HelpBox(RegressionVerdictWriter.LastErrorSummary + "\n" + RegressionVerdictWriter.LastErrorTail, MessageType.Error);
			GUI.color = Color.white;
			EditorGUILayout.BeginHorizontal();
			GUILayout.FlexibleSpace();
			if (GUILayout.Button("重试", GUILayout.Width(90))) RegressionVerdictWriter.Retry();
			EditorGUILayout.EndHorizontal();
			EditorGUILayout.EndVertical();
		}

		private void DrawMatchedGroups()
		{
			List<ScenarioProbeMatch> all = RegressionReviewStore.Matches;
			if (all.Count == 0)
			{
				EditorGUILayout.LabelField("本次会话暂无精确命中条目（可展开底部“手动补充”搜索任意 active 条目进行判定）", EditorStyles.wordWrappedLabel);
				return;
			}
			Func<ScenarioProbeMatch, string> keyFn = _groupModeIndex == 0
				? m => string.IsNullOrEmpty(m.Group) ? "其他" : m.Group
				: m => string.IsNullOrEmpty(m.Category) ? "其他" : m.Category;

			foreach (IGrouping<string, ScenarioProbeMatch> grp in all.GroupBy(keyFn).OrderBy(g => g.Key, StringComparer.Ordinal))
			{
				int passInGroup = grp.Count(m =>
				{
					SavedVerdictInfo v = RegressionReviewStore.GetVerdict(m.RcId);
					return (v != null ? v.Result : m.Verdict) == "pass";
				});
				if (!_groupFoldouts.TryGetValue(grp.Key, out bool open)) open = true;
				string title = $"{grp.Key} (已通过 {passInGroup} / 共 {grp.Count()})";
				open = EditorGUILayout.Foldout(open, title, true, EditorStyles.foldoutHeader);
				_groupFoldouts[grp.Key] = open;
				if (!open) continue;

				List<ScenarioProbeMatch> rows = grp.Where(MatchesSearchFilter).Where(m =>
				{
					if (!_onlyPending) return true;
					SavedVerdictInfo v = RegressionReviewStore.GetVerdict(m.RcId);
					string state = v != null && !string.IsNullOrEmpty(v.Result) ? v.Result : m.Verdict;
					return state != "pass";
				}).ToList();

				if (rows.Count == 0)
				{
					EditorGUILayout.LabelField("   （当前筛选条件下无待显示条目）", EditorStyles.miniLabel);
					continue;
				}
				foreach (ScenarioProbeMatch m in rows) DrawMatchRow(m);
			}
		}

		private bool MatchesSearchFilter(ScenarioProbeMatch m)
		{
			if (string.IsNullOrWhiteSpace(_search)) return true;
			string q = _search.Trim();
			return ContainsIgnoreCase(m.Title, q) || ContainsIgnoreCase(m.RcId, q) || ContainsIgnoreCase(m.CheckText, q) || ContainsIgnoreCase(m.ScenarioProbeId, q);
		}

		private static bool ContainsIgnoreCase(string text, string q)
		{
			return !string.IsNullOrEmpty(text) && text.IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0;
		}

		private void DrawMatchRow(ScenarioProbeMatch m)
		{
			SavedVerdictInfo verdict = RegressionReviewStore.GetVerdict(m.RcId);
			string state = verdict != null ? verdict.Result : m.Verdict;
			string note = verdict != null ? verdict.Note ?? "" : (m.VerdictNote ?? "");
			string rowKey = m.RcId + "|" + m.ScenarioProbeId;

			Color oldBg = GUI.backgroundColor;
			if (state == "pass") GUI.backgroundColor = new Color(0.78f, 1f, 0.78f);
			EditorGUILayout.BeginVertical(EditorStyles.helpBox);
			GUI.backgroundColor = oldBg;

			EditorGUILayout.BeginHorizontal();
			if (!_rowExpanded.TryGetValue(rowKey, out bool expanded)) expanded = false;
			bool newExpanded = GUILayout.Toggle(expanded, expanded ? "▼" : "▶", EditorStyles.miniLabel, GUILayout.Width(20));
			if (newExpanded != expanded) _rowExpanded[rowKey] = newExpanded;

			GUIStyle titleStyle = new GUIStyle(EditorStyles.linkLabel);
			titleStyle.wordWrap = false;
			if (GUILayout.Button(m.Title, titleStyle, GUILayout.MinWidth(120)))
			{
				OpenRcAsset(m.RcId);
			}
			EditorGUILayout.LabelField($"[{m.Category}]", EditorStyles.miniLabel, GUILayout.Width(70));
			GUI.color = m.EditMode == "fail" ? new Color(1f, 0.45f, 0.45f) : Color.white;
			EditorGUILayout.LabelField($"EditMode:{m.EditMode}", EditorStyles.miniLabel, GUILayout.Width(98));
			GUI.color = Color.white;
			if (m.HitCount > 1) EditorGUILayout.LabelField($"x{m.HitCount}", EditorStyles.boldLabel, GUILayout.Width(34));
			if (m.Sandbox) DrawBadge("Sandbox preset", new Color(1f, 0.88f, 0.5f), 92);
			if (state == "pass" && verdict != null && verdict.Saved) DrawBadge("已落盘", new Color(0.7f, 0.95f, 0.7f), 52);
			else if (!string.IsNullOrEmpty(state) && verdict != null && !verdict.Saved) DrawBadge("待写入", new Color(1f, 0.94f, 0.68f), 52);
			EditorGUILayout.EndHorizontal();

			EditorGUILayout.BeginHorizontal();
			GUILayout.Space(20);
			Color prev = GUI.backgroundColor;
			GUI.backgroundColor = state == "pass" ? new Color(0.45f, 0.9f, 0.45f) : new Color(0.9f, 1f, 0.9f);
			if (GUILayout.Button("✔ 验证通过", GUILayout.Width(110))) ClickVerdict(m.RcId, "pass", note, m.OriginSessionId);
			GUI.backgroundColor = state == "fail" ? new Color(0.95f, 0.4f, 0.4f) : new Color(1f, 0.7f, 0.7f);
			if (GUILayout.Button("✘ 不通过", GUILayout.Width(96))) ClickVerdict(m.RcId, "fail", note, m.OriginSessionId);
			GUI.backgroundColor = prev;
			if (GUILayout.Button("待定", GUILayout.Width(54))) ClearVerdict(m.RcId);
			GUILayout.Label("备注:", GUILayout.Width(30));
			string edited = GUILayout.TextField(note ?? "", GUILayout.MinWidth(80));
			if (!string.Equals(edited, note, StringComparison.Ordinal) && state == "fail")
			{
				ClickVerdict(m.RcId, "fail", edited, m.OriginSessionId);
			}
			else if (!string.Equals(edited, note, StringComparison.Ordinal))
			{
				// Remember draft note locally without queueing until a pass/fail click.
				EditorGUILayout.LabelField("", GUILayout.Width(0));
				SessionState.SetString("OneDeck.RegressionReview.DraftNote." + m.RcId, edited);
			}
			EditorGUILayout.EndHorizontal();

			EditorGUILayout.BeginHorizontal();
			GUILayout.Space(20);
			EditorGUILayout.LabelField("Check: " + (string.IsNullOrEmpty(m.CheckText) ? "(无 Check 文本)" : m.CheckText), EditorStyles.wordWrappedMiniLabel);
			EditorGUILayout.EndHorizontal();
			EditorGUILayout.BeginHorizontal();
			GUILayout.Space(20);
			EditorGUILayout.LabelField("命中: " + FirstLine(m.Evidence), EditorStyles.wordWrappedMiniLabel);
			EditorGUILayout.EndHorizontal();

			if (newExpanded)
			{
				EditorGUI.indentLevel += 2;
				EditorGUILayout.LabelField("ScenarioProbe: " + m.ScenarioProbeId, EditorStyles.wordWrappedMiniLabel);
				EditorGUILayout.LabelField("Evidence: " + m.Evidence, EditorStyles.wordWrappedMiniLabel);
				EditorGUILayout.LabelField("Advisory:", EditorStyles.wordWrappedMiniLabel);
				EditorGUILayout.LabelField(m.Advisory, EditorStyles.wordWrappedMiniLabel);
				EditorGUILayout.LabelField("MatchTime:", m.MatchTimeLocal ?? "");
				EditorGUILayout.BeginHorizontal();
				if (GUILayout.Button("打开 RC 文件", GUILayout.Width(110))) OpenRcAsset(m.RcId);
				if (GUILayout.Button("Ping 到 Project", GUILayout.Width(120))) PingRcAsset(m.RcId);
				EditorGUILayout.EndHorizontal();
				EditorGUI.indentLevel -= 2;
			}
			EditorGUILayout.EndVertical();
			GUI.color = Color.white;
			GUI.backgroundColor = oldBg;
		}

		private static void DrawBadge(string text, Color color, float width)
		{
			GUI.color = color;
			GUILayout.Label(text, EditorStyles.miniLabel, GUILayout.Width(width));
			GUI.color = Color.white;
		}

		private static string FirstLine(string s)
		{
			if (string.IsNullOrEmpty(s)) return "";
			int idx = s.IndexOf('\n');
			return idx >= 0 ? s.Substring(0, idx) : s;
		}

		private void ClickVerdict(string rcId, string result, string note, string originSessionId)
		{
			string effectiveNote = string.IsNullOrEmpty(note) ? SessionState.GetString("OneDeck.RegressionReview.DraftNote." + rcId, "") : note;
			if (string.IsNullOrEmpty(originSessionId)) originSessionId = RegressionReviewStore.SessionId;
			string tier = "T1";
			RcCatalogEntry rc = _allActive.FirstOrDefault(e => e.RcId == rcId);
			if (rc != null && !string.IsNullOrEmpty(rc.PlayTier)) tier = rc.PlayTier;
			RegressionVerdictWriter.Enqueue(rcId, result, effectiveNote, tier, originSessionId);
			Repaint();
		}

		private void ClearVerdict(string rcId)
		{
			SavedVerdictInfo v = RegressionReviewStore.GetVerdict(rcId);
			// 待定 only clears local selection / unsaved click queue; it never writes =pending (reopen uses 重开).
			RegressionVerdictWriter.CancelPending(rcId);
			if (v != null && v.Saved)
			{
				RegressionReviewStore.SetVerdict(rcId, "", "", false, "");
				RegressionReviewStore.Save(RegressionVerdictWriter.QueueSnapshot());
			}
			Repaint();
		}

		private void DrawManualSection()
		{
			HashSet<string> matchedIds = new HashSet<string>(RegressionReviewStore.Matches.Select(m => m.RcId), StringComparer.Ordinal);
			int unmatchedCount = _allActive.Count(e => !matchedIds.Contains(e.RcId));
			_manualOpen = EditorGUILayout.Foldout(_manualOpen, $"本次未精确命中 / 手动补充 ({unmatchedCount})", true, EditorStyles.foldoutHeader);
			if (!_manualOpen) return;

			EditorGUILayout.BeginHorizontal();
			GUILayout.Label("搜索 active RC:", GUILayout.Width(100));
			_manualSearch = EditorGUILayout.TextField(_manualSearch);
			EditorGUILayout.EndHorizontal();
			EditorGUILayout.LabelField("提示：优先列出 Play=pending/fail（上限 30 条）；对已通过的条目点“重开”会显式写入 --manual RC=pending。", EditorStyles.wordWrappedMiniLabel);

			string q = _manualSearch.Trim();
			List<RcCatalogEntry> candidates = _allActive.Where(e =>
			{
				if (string.IsNullOrEmpty(q)) return !matchedIds.Contains(e.RcId);
				return ContainsIgnoreCase(e.Title, q) || ContainsIgnoreCase(e.RcId, q) || ContainsIgnoreCase(e.VerifyBody, q);
			}).OrderByDescending(e => e.Play == "pending" || e.Play == "fail").ThenBy(e => e.RcId, StringComparer.Ordinal).Take(30).ToList();

			foreach (RcCatalogEntry e in candidates)
			{
				SavedVerdictInfo v = RegressionReviewStore.GetVerdict(e.RcId);
				Color prev = GUI.backgroundColor;
				if (v != null && v.Result == "pass") GUI.backgroundColor = new Color(0.82f, 1f, 0.82f);
				EditorGUILayout.BeginVertical(EditorStyles.helpBox);
				GUI.backgroundColor = prev;
				EditorGUILayout.BeginHorizontal();
				if (GUILayout.Button(e.Title, EditorStyles.linkLabel, GUILayout.MinWidth(100))) OpenRcAsset(e.RcId);
				EditorGUILayout.LabelField(e.RcId, EditorStyles.miniLabel, GUILayout.Width(185));
				GUI.color = e.Play == "pass" ? new Color(0.5f, 0.85f, 0.5f) : (e.Play == "fail" ? new Color(1f, 0.5f, 0.5f) : Color.white);
				EditorGUILayout.LabelField("Play:" + e.Play, EditorStyles.miniLabel, GUILayout.Width(78));
				GUI.color = Color.white;
				EditorGUILayout.EndHorizontal();
				if (!string.IsNullOrEmpty(e.CheckText)) EditorGUILayout.LabelField("Check: " + e.CheckText, EditorStyles.wordWrappedMiniLabel);

				EditorGUILayout.BeginHorizontal();
				GUI.backgroundColor = v != null && v.Result == "pass" ? new Color(0.45f, 0.9f, 0.45f) : new Color(0.9f, 1f, 0.9f);
				if (GUILayout.Button("✔ 验证通过", GUILayout.Width(110))) ClickVerdict(e.RcId, "pass", "", RegressionReviewStore.SessionId);
				GUI.backgroundColor = prev;
				if (e.Play == "pass" || (v != null && v.Result == "pass" && v.Saved))
				{
					if (GUILayout.Button("重开 (=pending)", GUILayout.Width(118)))
					{
						RegressionVerdictWriter.Enqueue(e.RcId, "pending", "reopen via manual review", e.PlayTier ?? "T1", RegressionReviewStore.SessionId);
						Repaint();
					}
				}
				if (v != null && !string.IsNullOrEmpty(v.Result))
				{
					string tag = v.Saved ? "已写入" : "待写入";
					EditorGUILayout.LabelField($"{v.Result} ({tag})", EditorStyles.miniLabel, GUILayout.Width(120));
				}
				EditorGUILayout.EndHorizontal();
				EditorGUILayout.EndVertical();
			}
			if (candidates.Count == 30) EditorGUILayout.LabelField("（仅显示前 30 条匹配，输入关键词可缩小范围）", EditorStyles.miniLabel);
		}

		private void OpenRcAsset(string rcId)
		{
			UnityEngine.Object asset = FindRcAssetObject(rcId);
			if (asset != null) AssetDatabase.OpenAsset(asset);
		}

		private void PingRcAsset(string rcId)
		{
			UnityEngine.Object asset = FindRcAssetObject(rcId);
			if (asset != null) EditorGUIUtility.PingObject(asset);
		}

		private static UnityEngine.Object FindRcAssetObject(string rcId)
		{
			foreach (string guid in AssetDatabase.FindAssets(rcId + " t:TextAsset"))
			{
				string path = AssetDatabase.GUIDToAssetPath(guid);
				if (path.EndsWith("/" + rcId + ".md", StringComparison.Ordinal)) return AssetDatabase.LoadAssetAtPath<TextAsset>(path);
			}
			return null;
		}
	}
}
