using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEngine;
using UnityEngine.Networking;

/// <summary>
/// Editor Play Ghost Pool Publisher (draw plan rev.4 ruling 【1】).
/// Window: Tools > Play > Ghost Pool Publisher.
///
/// What it gives the developer:
/// - Explicit Play-mode telemetry isolation controls (EditorPlayTelemetryIsolation): experiment
///   in Play without leaking test runs / win rates / auto deck snapshots into real telemetry.
/// - Record the player's CURRENT deck in Editor Play (cardTypeIDs + sessionNum + hpMax + winAmount
///   + heartLeft) — or paste manual cardTypeIDs — into local named recordings under Library/
///   (never shipped, never written to Assets or Resources).
/// - Publish selected recordings to ANY server's ghost pool on demand via direct POST /api/decks
///   with poolEligible: true (explicit operator action — bypasses CombatCompletionGate and the
///   automatic upload switches on purpose, while still respecting server fingerprint/flag gates).
/// - Optional dedicated test_gp... publisher identity so published ghosts do not collide with
///   your own real PlayerIdentity's own_deck exclusion.
/// </summary>
public class GhostPoolPublisherWindow : EditorWindow
{
	private const string PrefPlayerId = "OneDeck.GhostPublisher.PlayerId";
	private const string PrefUsername = "OneDeck.GhostPublisher.Username";
	private const string PrefTargetLocal = "OneDeck.GhostPublisher.TargetLocal";

	// JsonUtility silently omits non-[Serializable] list element classes from the serialized output.
	[Serializable]
	private class Recording
	{
		public string name;
		public string gameVersion;
		public int sessionNum;
		public int hpMax;
		public int winAmount;
		public int heartLeft;
		public List<string> cardTypeIDs = new List<string>();
		public string savedUtc;
		public string lastUploadInfo;
		public string lastUploadedBaseUrl = "";
		public string lastUploadedContentKey = "";
	}

	[Serializable]
	private class RecordingFile
	{
		public List<Recording> items = new List<Recording>();
	}

	[Serializable]
	private class RegisterBody
	{
		public string username;
	}

	[Serializable]
	private class RegisterResponse
	{
		public string playerId;
		public string username;
	}

	[Serializable]
	private class DeckPostBody
	{
		public string playerId;
		public string gameVersion;
		public int sessionNum;
		public int hpMax;
		public int winAmount;
		public int heartLeft;
		public string[] cardTypeIDs;
		public bool poolEligible;
	}

	[Serializable]
	private class DeckPostResponse
	{
		public int deckId;
		public bool flagged;
		public bool poolEligible;
		public bool deduped;
	}

	private sealed class BatchUploadProgress
	{
		public int dispatched;
		public int skipped;
		public int completed;
	}

	private sealed class PendingRequest
	{
		public UnityWebRequest request;
		public Action<long, string> onDone;
	}

	private RecordingFile _recordings = new RecordingFile();
	private Vector2 _scroll;
	private string _status = "";
	private string _recordName = "";
	private string _gameVersion = "";
	private int _sessionNum = 1;
	private int _hpMax = 30;
	private int _winAmount = 0;
	private int _heartLeft = 3;
	private string _manualIdsText = "";
	private string _customLocalBaseUrl = "";
	private string _customProdBaseUrl = "";
	private bool _targetLocal = true;
	private bool _forceReupload;
	private bool _loadedRecordings;
	private BatchUploadProgress _batchProgress;

	private readonly List<PendingRequest> _pendingRequests = new List<PendingRequest>();

	[MenuItem("Tools/Play/Ghost Pool Publisher")]
	public static void Open()
	{
		GhostPoolPublisherWindow window = GetWindow<GhostPoolPublisherWindow>();
		window.titleContent = new GUIContent("Ghost Pool Publisher");
		window.Show();
	}

	internal static string OverrideRecordingsFilePathForTests;

	private static string RecordingsFilePath
	{
		get { return Path.GetFullPath(Path.Combine(Application.dataPath, "../Library/OneDeckGhostPool/recordings.json")); }
	}

	private static string EffectiveRecordingsFilePath
	{
		get { return string.IsNullOrEmpty(OverrideRecordingsFilePathForTests) ? RecordingsFilePath : OverrideRecordingsFilePathForTests; }
	}

	internal int RecordingCount
	{
		get { return _recordings.items.Count; }
	}

	internal string GetRecordingSummaryText(int index)
	{
		Recording r = _recordings.items[index];
		int count = r.cardTypeIDs != null ? r.cardTypeIDs.Count : 0;
		return r.name + " — " + count + " 张 · session " + r.sessionNum + " · " + r.gameVersion;
	}

	internal string GetRecordingParamsText(int index)
	{
		Recording r = _recordings.items[index];
		return "hpMax=" + r.hpMax + " · winAmount=" + r.winAmount + " · heartLeft=" + r.heartLeft;
	}

	internal string GetRecordingCardIdsText(int index)
	{
		List<string> ids = _recordings.items[index].cardTypeIDs;
		return ids == null ? "" : string.Join(", ", ids);
	}

	internal void ReloadRecordingsFromDisk()
	{
		_loadedRecordings = true;
		_recordings = new RecordingFile();
		LoadRecordings();
	}

	internal string CurrentRecordNameForTests => _recordName;
	internal string CurrentStatusForTests => _status;

	internal void SetSessionNumOnlyForTests(int sessionNum)
	{
		_sessionNum = sessionNum;
	}

	internal void ReplaceRecordingCardsForTests(int index, List<string> cards)
	{
		_recordings.items[index].cardTypeIDs = new List<string>(cards);
	}

	internal void SetTargetUrlsForTests(bool targetLocal, string localUrl, string prodUrl)
	{
		_targetLocal = targetLocal;
		_customLocalBaseUrl = localUrl;
		_customProdBaseUrl = prodUrl;
	}

	internal void SetManualFormForTests(string recordName, string gameVersion, int sessionNum, int hpMax, int winAmount, int heartLeft, string manualIdsText)
	{
		_recordName = recordName;
		_gameVersion = gameVersion;
		_sessionNum = sessionNum;
		_hpMax = hpMax;
		_winAmount = winAmount;
		_heartLeft = heartLeft;
		_manualIdsText = manualIdsText;
	}

	internal bool SaveManualListRecording()
	{
		List<string> manualIds = ParseManualIds(_manualIdsText);
		if (manualIds.Count == 0)
		{
			SetStatus("手动 cardTypeID 列表为空。");
			return false;
		}
		return SaveRecording(manualIds);
	}

	internal void FillFormFromRecording(int index)
	{
		Recording r = _recordings.items[index];
		_recordName = r.name;
		_gameVersion = r.gameVersion;
		_sessionNum = r.sessionNum;
		_hpMax = r.hpMax;
		_winAmount = r.winAmount;
		_heartLeft = r.heartLeft;
		_manualIdsText = r.cardTypeIDs != null ? string.Join("\n", r.cardTypeIDs) : "";
	}

	private void EnsureLoaded()
	{
		if (_loadedRecordings) return;
		_loadedRecordings = true;
		_targetLocal = EditorPrefs.GetBool(PrefTargetLocal, true);
		ServerConfig asset = Resources.Load<ServerConfig>("ServerConfig");
		_customLocalBaseUrl = asset != null ? asset.localBaseUrl : "http://127.0.0.1:3000";
		_customProdBaseUrl = asset != null ? asset.productionBaseUrl : "http://8.153.150.197";
		LoadRecordings();
	}

	private void OnEnable()
	{
		EnsureLoaded();
		_gameVersion = DeckNetworkClient.GameVersion;
		EditorApplication.update += OnEditorUpdate;
	}

	private void OnDisable()
	{
		EditorApplication.update -= OnEditorUpdate;
		if (_pendingRequests != null)
		{
			foreach (PendingRequest p in _pendingRequests)
			{
				try { if (p.request != null) { p.request.Abort(); p.request.Dispose(); } }
				catch { /* disposing window */ }
			}
			_pendingRequests.Clear();
		}
	}

	private void OnEditorUpdate()
	{
		if (_pendingRequests == null || _pendingRequests.Count == 0) return;
		for (int i = _pendingRequests.Count - 1; i >= 0; i--)
		{
			PendingRequest p = _pendingRequests[i];
			if (p.request == null || !p.request.isDone) continue;
			_pendingRequests.RemoveAt(i);
			long status = (long)p.request.responseCode;
			string body = p.request.downloadHandler != null ? p.request.downloadHandler.text : p.request.error;
			if (status == 0 && string.IsNullOrEmpty(body)) body = p.request.error;
			try { p.request.Dispose(); } catch { }
			try { p.onDone?.Invoke(status, body ?? string.Empty); }
			catch (Exception e) { Debug.LogWarning("[GhostPoolPublisher] callback error: " + e); }
		}
		Repaint();
	}

	private string ActiveTargetBaseUrl
	{
		get
		{
			string raw = _targetLocal ? _customLocalBaseUrl : _customProdBaseUrl;
			return (raw ?? string.Empty).Trim().TrimEnd('/');
		}
	}

	private void OnGUI()
	{
		EnsureLoaded();
		_scroll = EditorGUILayout.BeginScrollView(_scroll);

		EditorGUILayout.LabelField("1. Editor Play 遥测硬隔离 (Play 内自动生效，不修改 ServerConfig.asset)", EditorStyles.boldLabel);
		EditorGUI.BeginChangeCheck();
		bool isolate = EditorGUILayout.Toggle("开启 Play 遥测隔离（默认开）", EditorPlayTelemetryIsolation.IsolateTelemetry);
		ServerEnvironment env = (ServerEnvironment)EditorGUILayout.EnumPopup("隔离期匹配环境", EditorPlayTelemetryIsolation.TargetEnvironment);
		bool fetchOpponents = EditorGUILayout.Toggle("隔离期从服务器拉取对手 ghost", EditorPlayTelemetryIsolation.FetchOpponents);
		bool includeSelf = EditorGUILayout.Toggle("隔离期允许匹配到自己上传的 ghost", EditorPlayTelemetryIsolation.OpponentsIncludeSelf);
		if (EditorGUI.EndChangeCheck())
		{
			EditorPlayTelemetryIsolation.IsolateTelemetry = isolate;
			if (Application.isPlaying) EditorPlayTelemetryIsolation.ApplyLivePlaySettings(env, fetchOpponents, includeSelf);
			else
			{
				EditorPlayTelemetryIsolation.TargetEnvironment = env;
				EditorPlayTelemetryIsolation.FetchOpponents = fetchOpponents;
				EditorPlayTelemetryIsolation.OpponentsIncludeSelf = includeSelf;
			}
		}
		EditorGUILayout.HelpBox(
			"隔离期：Run/卡牌胜率/MMR/商店自动卡组快照全部不上传、不写正式本地统计文件（写 *_editor_play 隔离文件）；"
			+ "仍可正常拉取 ghost 对战，循环证据(loop report)仍会记录。退出 Play 自动恢复原配置。\n当前状态: "
			+ (Application.isPlaying
				? (ServerConfig.SessionTelemetryIsolated ? "已隔离" : "未隔离")
				+ " · env=" + (ServerConfig.Active != null ? ServerConfig.Active.environment.ToString() : "?")
				+ " · url=" + (ServerConfig.Active != null ? ServerConfig.Active.BaseUrl : "?")
				: "未在 Play 中（下次进 Play 生效）"),
			MessageType.Info);

		EditorGUILayout.Space();
		EditorGUILayout.LabelField("2. 上传目标与发布者身份", EditorStyles.boldLabel);
		EditorGUI.BeginChangeCheck();
		bool targetLocal = EditorGUILayout.Toggle("上传到本地 Local ghost 池（否则生产 Production）", _targetLocal);
		if (EditorGUI.EndChangeCheck())
		{
			_targetLocal = targetLocal;
			EditorPrefs.SetBool(PrefTargetLocal, _targetLocal);
		}
		_customLocalBaseUrl = EditorGUILayout.TextField("Local Base URL", _customLocalBaseUrl);
		_customProdBaseUrl = EditorGUILayout.TextField("Production Base URL", _customProdBaseUrl);
		EditorGUILayout.LabelField("本次上传目标 URL", ActiveTargetBaseUrl);

		string publisherId = EditorPrefs.GetString(PrefPlayerId, "");
		string publisherName = EditorPrefs.GetString(PrefUsername, "");
		EditorGUILayout.LabelField("发布者身份", string.IsNullOrEmpty(publisherId)
			? "(未设置)" : publisherName + " (" + publisherId.Substring(0, Mathf.Min(8, publisherId.Length)) + "…)");
		EditorGUILayout.BeginHorizontal();
		if (GUILayout.Button("创建独立发布者身份 (test_gp…)"))
		{
			RegisterPublisherIdentity();
		}
		if (GUILayout.Button("使用当前玩家 PlayerIdentity"))
		{
			if (!PlayerIdentity.HasIdentity) SetStatus("当前没有 PlayerIdentity（需先进入过游戏一次生成身份）");
			else
			{
				EditorPrefs.SetString(PrefPlayerId, PlayerIdentity.PlayerId);
				EditorPrefs.SetString(PrefUsername, PlayerIdentity.Username);
				SetStatus("已改用当前玩家身份上传；注意：matching 默认排除自己的 ghost（own_deck），除非你勾选上方 includeSelf。");
			}
		}
		EditorGUILayout.EndHorizontal();
		if (!string.IsNullOrEmpty(publisherId) && publisherId == PlayerIdentity.PlayerId)
		{
			EditorGUILayout.HelpBox("正在使用你自己的 PlayerIdentity：上传到 ghost 池后默认不会匹配给你自己（own_deck）。推荐用「创建独立发布者身份」，或勾选上方「允许匹配到自己上传的 ghost」。", MessageType.Warning);
		}

		EditorGUILayout.Space();
		EditorGUILayout.LabelField("3. 录制卡组", EditorStyles.boldLabel);
		_recordName = EditorGUILayout.TextField("卡组标签名 (备注)", _recordName);
		_gameVersion = EditorGUILayout.TextField("gameVersion（需与对手匹配查询一致）", _gameVersion);
		_sessionNum = EditorGUILayout.IntField("sessionNum（对手查询默认取 0..maxSession）", Mathf.Clamp(_sessionNum, 0, 99));
		_hpMax = EditorGUILayout.IntField("hpMax", Mathf.Max(0, _hpMax));

		if (GUILayout.Button("录制当前 Play 中的玩家卡组", GUILayout.Height(28)))
		{
			RecordFromLivePlayerDeck();
		}

		EditorGUILayout.LabelField("手动录入 cardTypeID（每行一个，非 Play 也可用）", EditorStyles.miniBoldLabel);
		_manualIdsText = EditorGUILayout.TextArea(_manualIdsText, GUILayout.MinHeight(56));
		if (GUILayout.Button("保存手动列表为录制"))
		{
			SaveManualListRecording();
		}

		EditorGUILayout.Space();
		EditorGUILayout.LabelField("4. 已录制卡组（存于 Library/OneDeckGhostPool/recordings.json）", EditorStyles.boldLabel);
		if (_recordings.items.Count == 0)
		{
			EditorGUILayout.LabelField("(暂无录制)");
		}
		else
		{
			_forceReupload = EditorGUILayout.Toggle("强制重传已上传卡组（默认跳过未变更的已上传卡组）", _forceReupload);
			if (GUILayout.Button("全部上传到 ghost 池（" + ActiveTargetBaseUrl + "）"))
			{
				UploadAllRecordings(_forceReupload);
			}
			for (int i = _recordings.items.Count - 1; i >= 0; i--)
			{
				Recording r = _recordings.items[i];
				EditorGUILayout.BeginVertical(EditorStyles.helpBox);
				EditorGUILayout.LabelField(GetRecordingSummaryText(i), EditorStyles.boldLabel);
				EditorGUILayout.LabelField(GetRecordingParamsText(i), EditorStyles.miniLabel);
				EditorGUILayout.SelectableLabel(GetRecordingCardIdsText(i), EditorStyles.wordWrappedLabel);
				if (!string.IsNullOrEmpty(r.lastUploadInfo))
					EditorGUILayout.LabelField("上次上传: " + r.lastUploadInfo, EditorStyles.miniLabel);
				EditorGUILayout.BeginHorizontal();
				if (GUILayout.Button("上传填充 ghost 池"))
				{
					UploadRecording(r, _forceReupload);
				}
				if (GUILayout.Button("载入到表单", GUILayout.Width(90)))
				{
					FillFormFromRecording(i);
				}
				if (GUILayout.Button("删除", GUILayout.Width(64)))
				{
					_recordings.items.RemoveAt(i);
					SaveRecordingsToDisk();
					EditorGUILayout.EndHorizontal();
					EditorGUILayout.EndVertical();
					break;
				}
				EditorGUILayout.EndHorizontal();
				EditorGUILayout.EndVertical();
			}
		}

		if (!string.IsNullOrEmpty(_status))
		{
			EditorGUILayout.Space();
			EditorGUILayout.HelpBox(_status, MessageType.None);
		}

		EditorGUILayout.EndScrollView();
	}

	private void RecordFromLivePlayerDeck()
	{
		if (!Application.isPlaying)
		{
			SetStatus("只有 Play 模式下才能读取当前玩家卡组；Edit 模式下请用下方手动列表。");
			return;
		}
		PhaseManager pm = UnityEngine.Object.FindFirstObjectByType<PhaseManager>();
		RecordFromPhaseManager(pm);
	}

	// EditMode seam: RecordFromLivePlayerDeck gates on Application.isPlaying and scene lookup.
	internal bool RecordFromPhaseManager(PhaseManager pm)
	{
		DeckSO deck = pm != null ? pm.playerDeckRef : null;
		if (deck == null || deck.deck == null || deck.deck.Count == 0)
		{
			SetStatus("未找到 PhaseManager.playerDeckRef 或卡组为空，无法录制。");
			return false;
		}
		var ids = new List<string>();
		foreach (GameObject prefab in deck.deck)
		{
			if (prefab == null) continue;
			CardScript cs = prefab.GetComponent<CardScript>();
			if (cs == null) continue;
			string typeID = !string.IsNullOrEmpty(cs.cardTypeID) ? cs.cardTypeID : cs.name;
			if (!string.IsNullOrEmpty(typeID)) ids.Add(typeID);
		}
		if (pm.sessionNum != null) _sessionNum = Mathf.Clamp(pm.sessionNum.value, 0, 99);
		if (pm.wins != null) _winAmount = Mathf.Max(0, pm.wins.value);
		if (pm.hearts != null) _heartLeft = Mathf.Max(0, pm.hearts.value);
		if (pm.playerStatusRef != null && pm.playerStatusRef.hpMax > 0) _hpMax = pm.playerStatusRef.hpMax;
		if (string.IsNullOrEmpty(_recordName)) _recordName = "play_" + DateTime.Now.ToString("MMdd_HHmmss");
		return SaveRecording(ids);
	}

	private static List<string> ParseManualIds(string text)
	{
		var list = new List<string>();
		if (string.IsNullOrEmpty(text)) return list;
		foreach (string rawLine in text.Split(new[] { '\r', '\n', ',' }, StringSplitOptions.RemoveEmptyEntries))
		{
			string id = rawLine.Trim();
			if (id.Length > 0) list.Add(id);
		}
		return list;
	}

	private bool SaveRecording(List<string> cardTypeIds)
	{
		string gameVersion = string.IsNullOrEmpty(_gameVersion) ? DeckNetworkClient.GameVersion : _gameVersion;
		int sessionNum = Mathf.Clamp(_sessionNum, 0, 99);
		string key = ComputeRecordingKey(gameVersion, sessionNum, cardTypeIds);
		Recording existing = null;
		foreach (Recording item in _recordings.items)
		{
			if (ComputeRecordingKey(item.gameVersion, item.sessionNum, item.cardTypeIDs) == key)
			{
				existing = item;
				break;
			}
		}

		if (existing != null)
		{
			existing.cardTypeIDs = new List<string>(cardTypeIds);
			existing.gameVersion = gameVersion;
			existing.sessionNum = sessionNum;
			existing.hpMax = Mathf.Max(0, _hpMax);
			existing.winAmount = Mathf.Max(0, _winAmount);
			existing.heartLeft = Mathf.Max(0, _heartLeft);
			existing.savedUtc = DateTime.UtcNow.ToString("o");
			// Empty label box keeps the original label; never mint a fresh timestamp name on overwrite.
			if (!string.IsNullOrEmpty(_recordName)) existing.name = _recordName;
			_recordName = "";
			if (!SaveRecordingsToDisk())
			{
				SetStatus("更新录制卡组失败：未能写入磁盘（详见 Console）。");
				return false;
			}
			SetStatus("已存在相同录制，已原地更新参数（未新增条目）。");
			return true;
		}

		_recordings.items.Add(new Recording
		{
			name = string.IsNullOrEmpty(_recordName)
				? "ghost_" + DateTime.Now.ToString("MMdd_HHmmss")
				: _recordName,
			gameVersion = gameVersion,
			sessionNum = sessionNum,
			hpMax = Mathf.Max(0, _hpMax),
			winAmount = Mathf.Max(0, _winAmount),
			heartLeft = Mathf.Max(0, _heartLeft),
			cardTypeIDs = new List<string>(cardTypeIds),
			savedUtc = DateTime.UtcNow.ToString("o"),
			lastUploadInfo = ""
		});
		// Reset so the next recording auto-names instead of reusing the previous label.
		_recordName = "";
		if (!SaveRecordingsToDisk())
		{
			SetStatus("保存录制卡组失败：未能写入磁盘（详见 Console）。");
			return false;
		}
		SetStatus("已保存录制卡组（" + cardTypeIds.Count + " 张）。");
		return true;
	}

	// Multiset key shared by local recording dedup and upload-skip tracking: version + session +
	// ordinal-sorted cardTypeIDs (duplicates preserved). Copies before sorting so card display order
	// in the recording is never reordered. Server fingerprint uses the same card multiset, while
	// gameVersion + sessionNum scope it to the server's (fingerprint, game_version, session_num) key.
	internal static string ComputeRecordingKey(string gameVersion, int sessionNum, IList<string> cardTypeIds)
	{
		var sorted = new List<string>();
		if (cardTypeIds != null)
		{
			foreach (string id in cardTypeIds) sorted.Add(id ?? "");
		}
		sorted.Sort(StringComparer.Ordinal);
		string sep = ((char)1).ToString();
		return (gameVersion ?? "") + sep + sessionNum + sep + string.Join(sep, sorted);
	}

	private void LoadRecordings()
	{
		try
		{
			string path = EffectiveRecordingsFilePath;
			if (!File.Exists(path)) return;
			RecordingFile loaded = JsonUtility.FromJson<RecordingFile>(File.ReadAllText(path, Encoding.UTF8));
			if (loaded != null && loaded.items != null) _recordings = loaded;
		}
		catch (Exception e)
		{
			Debug.LogWarning("[GhostPoolPublisher] failed to load recordings: " + e.Message);
		}
	}

	private bool SaveRecordingsToDisk()
	{
		try
		{
			string path = EffectiveRecordingsFilePath;
			string dir = Path.GetDirectoryName(path);
			if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
			File.WriteAllText(path, JsonUtility.ToJson(_recordings, true), new UTF8Encoding(false));
			return true;
		}
		catch (Exception e)
		{
			Debug.LogWarning("[GhostPoolPublisher] failed to save recordings: " + e.Message);
			return false;
		}
	}

	private void RegisterPublisherIdentity()
	{
		string baseUrl = ActiveTargetBaseUrl;
		if (string.IsNullOrEmpty(baseUrl)) { SetStatus("目标 URL 为空。"); return; }
		string username = "test_gp" + Guid.NewGuid().ToString("N").Substring(0, 6);
		string payload = JsonUtility.ToJson(new RegisterBody { username = username });
		SetStatus("正在向 " + baseUrl + " 注册发布者 " + username + " …");
		PostJson(baseUrl + "/api/players/register", payload, (status, body) =>
		{
			if (status == 201)
			{
				RegisterResponse res = JsonUtility.FromJson<RegisterResponse>(body);
				if (res != null && !string.IsNullOrEmpty(res.playerId))
				{
					EditorPrefs.SetString(PrefPlayerId, res.playerId);
					EditorPrefs.SetString(PrefUsername, res.username);
					SetStatus("已创建并保存发布者身份 " + res.username + " (" + res.playerId.Substring(0, 8) + "…)。与正式玩家身份分离，不会触发 own_deck。");
					return;
				}
			}
			SetStatus("注册发布者失败 HTTP " + status + ": " + body + "（如提示 username_taken 请再点一次重试）");
		});
	}

	private void UploadAllRecordings(bool force)
	{
		var batch = new BatchUploadProgress();
		_batchProgress = batch;
		foreach (Recording r in _recordings.items.ToArray())
		{
			UploadRecording(r, force, batch);
		}
		if (batch.dispatched == 0) _batchProgress = null;
		SetStatus(FormatBatchSummary(batch));
	}

	private static string FormatBatchSummary(BatchUploadProgress batch)
	{
		string text = "本次上传 " + batch.dispatched + " 项，跳过 " + batch.skipped + " 项未变更已上传卡组";
		if (batch.dispatched > 0)
		{
			text += batch.completed >= batch.dispatched
				? "（已完成）"
				: "（已完成 " + batch.completed + "/" + batch.dispatched + "）";
		}
		return text + "。";
	}

	private void OnBatchItemFinished(BatchUploadProgress batch)
	{
		batch.completed++;
		if (batch.completed >= batch.dispatched && _batchProgress == batch) _batchProgress = null;
		SetStatus(FormatBatchSummary(batch));
	}

	private bool ShouldSkipUpload(Recording r, string baseUrl, string contentKey)
	{
		return !string.IsNullOrEmpty(baseUrl)
			&& r.lastUploadedBaseUrl == baseUrl
			&& !string.IsNullOrEmpty(r.lastUploadedContentKey)
			&& r.lastUploadedContentKey == contentKey;
	}

	// EditMode test seams: exercise skip tracking and 201 response parsing without real HTTP.
	internal bool ShouldSkipUploadForTests(int index, string baseUrl, bool force)
	{
		Recording r = _recordings.items[index];
		string normalizedBase = (baseUrl ?? "").Trim().TrimEnd('/');
		if (force) return false;
		return ShouldSkipUpload(r, normalizedBase, ComputeRecordingKey(r.gameVersion, r.sessionNum, r.cardTypeIDs));
	}

	internal string ApplyUploadSuccessForTests(int index, string baseUrl, string responseBody)
	{
		Recording r = _recordings.items[index];
		string normalizedBase = (baseUrl ?? "").Trim().TrimEnd('/');
		string contentKey = ComputeRecordingKey(r.gameVersion, r.sessionNum, r.cardTypeIDs);
		HandleDeckUploadSuccess(r, normalizedBase, contentKey, responseBody);
		return r.lastUploadInfo;
	}

	internal bool TryUploadRecordingForTests(int index, bool force)
	{
		return UploadRecording(_recordings.items[index], force, null);
	}

	private void UploadRecording(Recording r, bool force)
	{
		UploadRecording(r, force, null);
	}

	private bool UploadRecording(Recording r, bool force, BatchUploadProgress batch)
	{
		string baseUrl = ActiveTargetBaseUrl;
		if (string.IsNullOrEmpty(baseUrl)) { SetStatus("目标 URL 为空。"); return false; }
		string contentKey = ComputeRecordingKey(r.gameVersion, r.sessionNum, r.cardTypeIDs);
		if (!force && ShouldSkipUpload(r, baseUrl, contentKey))
		{
			if (batch != null) batch.skipped++;
			else SetStatus("已跳过「" + r.name + "」：已上传至当前目标且卡组内容未变更（勾选「强制重传已上传卡组」可强制重传）。");
			return false;
		}
		string publisherId = EditorPrefs.GetString(PrefPlayerId, "");
		if (string.IsNullOrEmpty(publisherId))
		{
			// Fall back to current identity when one already exists; otherwise guide registration.
			if (PlayerIdentity.HasIdentity)
			{
				publisherId = PlayerIdentity.PlayerId;
				EditorPrefs.SetString(PrefPlayerId, publisherId);
				EditorPrefs.SetString(PrefUsername, PlayerIdentity.Username);
			}
			else
			{
				SetStatus("尚未设置发布者身份，请先点击「创建独立发布者身份」。");
				return false;
			}
		}
		if (r.cardTypeIDs == null || r.cardTypeIDs.Count == 0)
		{
			SetStatus("录制卡组「" + r.name + "」没有卡牌。");
			return false;
		}

		if (batch != null) batch.dispatched++;
		var body = new DeckPostBody
		{
			playerId = publisherId,
			gameVersion = r.gameVersion,
			sessionNum = r.sessionNum,
			hpMax = r.hpMax,
			winAmount = r.winAmount,
			heartLeft = r.heartLeft,
			cardTypeIDs = r.cardTypeIDs.ToArray(),
			poolEligible = true
		};
		string json = JsonUtility.ToJson(body);
		SetStatus("正在上传「" + r.name + "」到 " + baseUrl + " …");
		PostJson(baseUrl + "/api/decks", json, (status, responseBody) =>
		{
			if (status == 201)
			{
				string info = HandleDeckUploadSuccess(r, baseUrl, contentKey, responseBody);
				if (batch != null) OnBatchItemFinished(batch);
				else
				{
					bool deduped = info.Contains("复用已有");
					string prefix = deduped ? "服务端已存在相同卡组（幂等复用）：" : "上传成功：";
					SetStatus(prefix + r.name + " → " + info + "\n提示：ghost 在玩家请求 matching 的同一 gameVersion 下按 session 区间投放。");
				}
			}
			else
			{
				string failInfo = FormatUploadFailure(status, baseUrl, responseBody);
				r.lastUploadInfo = failInfo;
				SaveRecordingsToDisk();
				if (batch != null) OnBatchItemFinished(batch);
				else SetStatus("上传「" + r.name + "」失败：" + failInfo);
			}
		});
		return true;
	}

	private string HandleDeckUploadSuccess(Recording r, string baseUrl, string contentKey, string responseBody)
	{
		DeckPostResponse res = JsonUtility.FromJson<DeckPostResponse>(responseBody);
		int deckId = res != null ? res.deckId : 0;
		bool flagged = res != null && res.flagged;
		bool deduped = res != null && res.deduped;
		r.lastUploadedBaseUrl = baseUrl;
		r.lastUploadedContentKey = contentKey;
		string info = deduped
			? "HTTP 201 复用已有 deckId=" + deckId + "（未重复入池）"
			: "HTTP 201 deckId=" + deckId + (flagged ? "" : " · pool_eligible=1，已可入池");
		if (flagged) info += " (已标记违规 flag=1，不会入池！)";
		info += " · " + DateTime.Now.ToString("HH:mm:ss") + " → " + baseUrl;
		r.lastUploadInfo = info;
		SaveRecordingsToDisk();
		return info;
	}

	// HTTP 0 means UnityWebRequest never received an HTTP response (refused/DNS/timeout), so users
	// otherwise confuse a wrong Local/Prod target with a server-side rejection.
	internal static string FormatUploadFailure(long status, string baseUrl, string responseBody)
	{
		string url = string.IsNullOrEmpty(baseUrl) ? "(未知目标 URL)" : baseUrl;
		string body = string.IsNullOrWhiteSpace(responseBody) ? "(无响应正文)" : responseBody;
		string text = "失败 HTTP " + status + " → " + url + ": " + body;
		if (status == 0)
		{
			text += "（无法连接目标主机：若目标是本地 127.0.0.1，请先启动本地后端，或在第 2 区取消勾选 Local 改传生产；若目标是生产，请检查网络连接/代理）";
		}
		return text;
	}

	private void PostJson(string url, string json, Action<long, string> onDone)
	{
		byte[] bytes = Encoding.UTF8.GetBytes(json);
		var req = new UnityWebRequest(url, UnityWebRequest.kHttpVerbPOST);
		req.uploadHandler = new UploadHandlerRaw(bytes);
		req.downloadHandler = new DownloadHandlerBuffer();
		req.SetRequestHeader("Content-Type", "application/json");
		req.timeout = 15;
		_pendingRequests.Add(new PendingRequest { request = req, onDone = onDone });
		req.SendWebRequest();
	}

	private void SetStatus(string text)
	{
		_status = text;
		Repaint();
	}
}
