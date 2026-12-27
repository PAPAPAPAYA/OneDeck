using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Editor-only pilot for inspecting real card prefab wiring and running one card in a disposable
/// headless sandbox. The bench never enters Play Mode.
/// </summary>
public sealed class CardBenchWindow : EditorWindow
{
	private List<CardBenchCardInfo> _cards = new List<CardBenchCardInfo>();
	private string _search = "";
	private string _selectedPath = "";
	private Vector2 _listScroll;
	private Vector2 _detailScroll;

	private int _seed = 1;
	private bool _mainOnEnemySide;
	private int _ownerHp = 30;
	private int _enemyHp = 30;
	private string _supportingCardIds = "";

	private CardBenchSession _session;
	private CardBenchActionResult _lastResult;
	private string _sessionError = "";
	private string _statusMessage = "";
	private bool _showCounters;
	private bool _showLogs;
	private readonly Dictionary<string, int> _counterDraft = new Dictionary<string, int>();
	private bool _counterDraftDirty;
	private bool _catalogDirty;
	private List<CardBenchCardInfo> _visibleCardsSource;
	private string _visibleSearchFor;
	private readonly List<CardBenchCardInfo> _visibleCards = new List<CardBenchCardInfo>();
	private CardBenchSnapshot _snapshotTextSource;
	private string _snapshotText = "";

	[MenuItem("Tools/Benches/Card Bench")]
	public static void Open()
	{
		var window = GetWindow<CardBenchWindow>();
		window.titleContent = new GUIContent("Card Bench");
		window.minSize = new Vector2(1060f, 640f);
		window.Show();
	}

	private void OnEnable()
	{
		EditorApplication.projectChanged += OnProjectChanged;
		ReloadCatalog();
	}

	private void OnDisable()
	{
		EditorApplication.projectChanged -= OnProjectChanged;
		DisposeSession();
	}

	private void OnProjectChanged()
	{
		_catalogDirty = true;
		Repaint();
	}

	private CardBenchCardInfo SelectedInfo
	{
		get
		{
			if (string.IsNullOrEmpty(_selectedPath)) return null;
			foreach (CardBenchCardInfo info in _cards)
			{
				if (info.AssetPath == _selectedPath) return info;
			}
			return null;
		}
	}

	private void ReloadCatalog()
	{
		CardBenchCatalog.Refresh();
		_cards = new List<CardBenchCardInfo>(CardBenchCatalog.ActiveCards);
		if (SelectedInfo == null) _selectedPath = "";
	}

	private void OnGUI()
	{
		if (_cards == null) ReloadCatalog();
		if (_catalogDirty)
		{
			_catalogDirty = false;
			ReloadCatalog();
		}
		DrawHeader();
		EditorGUILayout.BeginHorizontal(GUILayout.ExpandHeight(true));
		EditorGUILayout.BeginVertical(GUILayout.Width(350f), GUILayout.ExpandHeight(true));
		DrawCatalog();
		EditorGUILayout.EndVertical();
		EditorGUILayout.BeginVertical(GUILayout.ExpandWidth(true), GUILayout.ExpandHeight(true));
		_detailScroll = EditorGUILayout.BeginScrollView(_detailScroll);
		DrawSelectedInfo();
		DrawSetup();
		DrawActions();
		DrawReport();
		EditorGUILayout.EndScrollView();
		EditorGUILayout.EndVertical();
		EditorGUILayout.EndHorizontal();
	}

	private void DrawHeader()
	{
		EditorGUILayout.LabelField("Card Bench", EditorStyles.boldLabel);
		EditorGUILayout.HelpBox(
			"Pilot: inspect real 4.0 card prefab wiring and run one card in a disposable headless combat sandbox. "
			+ "This is not Play Mode and does not run the full combat loop.",
			MessageType.None);
	}

	private void DrawCatalog()
	{
		EditorGUILayout.BeginHorizontal();
		EditorGUILayout.LabelField("Card pool", EditorStyles.boldLabel, GUILayout.Width(70f));
		if (GUILayout.Button("Rescan", GUILayout.Width(70f)))
		{
			ReloadCatalog();
			Repaint();
		}
		EditorGUILayout.EndHorizontal();
		_search = EditorGUILayout.TextField(_search ?? "");
		RefreshVisibleCards();
		_listScroll = EditorGUILayout.BeginScrollView(_listScroll, GUILayout.ExpandHeight(true));
		foreach (CardBenchCardInfo info in _visibleCards)
		{
			bool selected = info.AssetPath == _selectedPath;
			bool nowSelected = GUILayout.Toggle(selected, info.DisplayName + "  [" + info.CardTypeId + "]", GUILayout.ExpandWidth(true));
			if (nowSelected && !selected)
			{
				_selectedPath = info.AssetPath;
				Repaint();
			}
		}
		if (_visibleCards.Count == 0) EditorGUILayout.HelpBox("No active 4.0 cards match the search.", MessageType.Info);
		EditorGUILayout.EndScrollView();
		EditorGUILayout.LabelField(_visibleCards.Count + " of " + _cards.Count + " active cards (test folders excluded)",
			EditorStyles.miniLabel);
	}

	private void RefreshVisibleCards()
	{
		string filter = (_search ?? "").Trim();
		if (ReferenceEquals(_visibleCardsSource, _cards) && _visibleSearchFor == filter) return;
		_visibleCardsSource = _cards;
		_visibleSearchFor = filter;
		_visibleCards.Clear();
		foreach (CardBenchCardInfo info in _cards)
		{
			if (filter.Length == 0 || info.SearchableText().IndexOf(filter, StringComparison.OrdinalIgnoreCase) >= 0)
				_visibleCards.Add(info);
		}
	}

	private void DrawSelectedInfo()
	{
		CardBenchCardInfo info = SelectedInfo;
		if (info == null)
		{
			EditorGUILayout.HelpBox("Select a card in the left list to inspect its prefab wiring and launch a sandbox.",
				MessageType.Info);
			return;
		}

		EditorGUILayout.LabelField(info.DisplayName + "  [" + info.CardTypeId + "]", EditorStyles.boldLabel);
		EditorGUILayout.SelectableLabel(info.AssetPath, GUILayout.Height(18f));
		EditorGUILayout.LabelField("Printed ATK " + info.PrintedAttack + " | segments " + (1 + info.ExtraAttackTimes)
			+ " | Life " + info.LifeMax + " | " + info.CardType);
		if (!string.IsNullOrEmpty(info.Description)) EditorGUILayout.HelpBox(info.Description, MessageType.None);

		EditorGUILayout.LabelField("Prefab listener wiring  (" + info.Listeners.Count + ")", EditorStyles.boldLabel);
		foreach (CardBenchWiringEntry entry in info.Listeners)
		{
			string asset = string.IsNullOrEmpty(entry.EventAssetPath) ? "" : "  <- " + entry.EventAssetPath;
			EditorGUILayout.LabelField("• " + entry.EventName + " @ " + entry.ListenerPath + asset);
			EditorGUI.indentLevel++;
			foreach (string response in entry.Responses)
				EditorGUILayout.LabelField(response, EditorStyles.miniLabel);
			if (entry.Responses.Count == 0) EditorGUILayout.LabelField("(no persistent responses)", EditorStyles.miniLabel);
			EditorGUI.indentLevel--;
		}
		if (info.Listeners.Count == 0) EditorGUILayout.LabelField("(no GameEventListener in this prefab)", EditorStyles.miniLabel);

		if (info.EffectWiring.Count > 0)
		{
			EditorGUILayout.LabelField("Container effectEvent wiring", EditorStyles.boldLabel);
			EditorGUI.indentLevel++;
			foreach (string effect in info.EffectWiring) EditorGUILayout.LabelField(effect, EditorStyles.miniLabel);
			EditorGUI.indentLevel--;
		}
	}

	private void DrawSetup()
	{
		EditorGUILayout.Space(10f);
		EditorGUILayout.LabelField("Sandbox setup", EditorStyles.boldLabel);
		EditorGUILayout.HelpBox("Setup fields apply when you press Start fresh sandbox. A live sandbox is not edited in place.",
			MessageType.None);
		_seed = EditorGUILayout.IntField("Seed (reserved; manual actions do not use RNG)", _seed);
		_mainOnEnemySide = EditorGUILayout.Toggle("Main card owned by enemy", _mainOnEnemySide);
		_ownerHp = EditorGUILayout.IntField("Owner starting HP", _ownerHp);
		_enemyHp = EditorGUILayout.IntField("Enemy starting HP", _enemyHp);
		EditorGUILayout.LabelField("Support cards: bottom -> top (main is added on top)");
		EditorGUILayout.LabelField("One cardTypeID per line (commas/semicolons also separate); default side = main side. "
			+ "Prefix owner: or enemy: to override.", EditorStyles.wordWrappedMiniLabel);
		_supportingCardIds = EditorGUILayout.TextArea(_supportingCardIds ?? "", GUILayout.MinHeight(44f));

		EditorGUILayout.BeginHorizontal();
		if (GUILayout.Button("Start fresh sandbox"))
		{
			StartSession();
		}
		using (new EditorGUI.DisabledScope(_session == null))
		{
			if (GUILayout.Button("Dispose sandbox", GUILayout.Width(150f)))
			{
				DisposeSession();
				_lastResult = null;
				_statusMessage = "";
				_sessionError = "";
				Repaint();
			}
		}
		EditorGUILayout.EndHorizontal();
		if (!string.IsNullOrEmpty(_sessionError))
			EditorGUILayout.HelpBox(_sessionError, MessageType.Error);

		if (_session == null) return;
		EditorGUILayout.LabelField("Active sandbox: " + _session.Info.CardTypeId + " | actions " + _session.ActionCount);
		CardBenchCardInfo selected = SelectedInfo;
		if (selected != null && selected.AssetPath != _session.Info.AssetPath)
		{
			EditorGUILayout.HelpBox("The active sandbox is " + _session.Info.CardTypeId + ", not the selected "
				+ selected.CardTypeId + ". Actions, Fire and reports below still target " + _session.Info.CardTypeId
				+ ". Start a fresh sandbox to switch cards.", MessageType.Warning);
		}
		if (!_session.IsAlive)
		{
			EditorGUILayout.HelpBox("This sandbox was torn down by another headless rig (for example an EditMode test run). "
				+ "Dispose it and start a fresh sandbox.", MessageType.Error);
			return;
		}
		_showCounters = EditorGUILayout.Foldout(_showCounters, "Idle state counters (manual setup)", true);
		if (!_showCounters) return;
		EditorGUILayout.HelpBox("Edit counters while idle, then Apply counters. This is manual setup, not an in-game event.",
			MessageType.None);
		foreach (CardBenchCounterState counter in _session.Current.Counters)
		{
			int current = _counterDraft.TryGetValue(counter.Name, out int value) ? value : counter.Value;
			int next = EditorGUILayout.IntField(counter.Name, current);
			if (next != current)
			{
				_counterDraft[counter.Name] = next;
				_counterDraftDirty = true;
			}
		}
		if (GUILayout.Button("Apply counters"))
		{
			try
			{
				_session.SetIntCounters(new Dictionary<string, int>(_counterDraft));
				_sessionError = "";
				_statusMessage = "Applied idle counter values. The snapshot below reflects the new setup.";
				SyncCounterDraft();
			}
			catch (Exception ex)
			{
				_sessionError = ex.GetType().Name + ": " + ex.Message;
			}
			Repaint();
		}
		if (_counterDraftDirty)
		{
			EditorGUILayout.HelpBox("Counter edits are not applied yet. Actions are disabled until you Apply counters or discard the draft.",
				MessageType.Warning);
			if (GUILayout.Button("Discard counter edits")) SyncCounterDraft();
		}
	}

	private void DrawActions()
	{
		EditorGUILayout.Space(10f);
		EditorGUILayout.LabelField("Actions", EditorStyles.boldLabel);
		if (_session == null)
		{
			EditorGUILayout.HelpBox("Start a sandbox to enable the action controls.", MessageType.Info);
			return;
		}

		EditorGUILayout.LabelField("Sandbox target: " + _session.Info.CardTypeId, EditorStyles.boldLabel);
		if (!_session.IsAlive)
		{
			EditorGUILayout.HelpBox("This sandbox is no longer alive (another headless rig tore down the shared singletons). "
				+ "Dispose it and start a fresh sandbox.", MessageType.Error);
			return;
		}
		if (_counterDraftDirty)
			EditorGUILayout.HelpBox("Unapplied counter edits: Apply counters or Discard counter edits before running an action.",
				MessageType.Warning);
		bool blocked = _counterDraftDirty;

		EditorGUILayout.BeginHorizontal();
		using (new EditorGUI.DisabledScope(blocked || !_session.CanReveal))
		{
			if (GUILayout.Button("1. Reveal next")) InvokeAction(() => _session.RevealNext());
		}
		using (new EditorGUI.DisabledScope(blocked || !_session.CanTriggerRevealed))
		{
			if (GUILayout.Button("2. Trigger revealed")) InvokeAction(() => _session.TriggerRevealed());
		}
		using (new EditorGUI.DisabledScope(blocked || !_session.CanPlaceRevealed))
		{
			if (GUILayout.Button("3. Place at bottom")) InvokeAction(() => _session.PlaceRevealedAtBottom());
		}
		EditorGUILayout.EndHorizontal();

		EditorGUILayout.LabelField("Fire a declared event (explicit dispatch; may bypass an in-game precondition)",
			EditorStyles.wordWrappedMiniLabel);
		EditorGUILayout.LabelField("Route: this card only = RaiseSpecific(main) | all listeners = Raise | main card's side only = RaiseOwner/RaiseOpponent by the main card's side.",
			EditorStyles.wordWrappedMiniLabel);
		if (_session.DeclaredEventFields.Count == 0)
		{
			EditorGUILayout.LabelField("(the main card declares no listener events)", EditorStyles.miniLabel);
			return;
		}
		foreach (string field in _session.DeclaredEventFields)
		{
			EditorGUILayout.BeginHorizontal();
			EditorGUILayout.LabelField(field + "   ·   " + DescribeEventRoute(field));
			using (new EditorGUI.DisabledScope(blocked))
			{
				if (GUILayout.Button("Fire", GUILayout.Width(64f))) InvokeAction(() => _session.RaiseEvent(field));
			}
			EditorGUILayout.EndHorizontal();
		}
	}

	private static string DescribeEventRoute(string field)
	{
		if (!CardBenchSession.TryGetEventRoute(field, out CardBenchEventRoute route)) return "no route";
		switch (route)
		{
			case CardBenchEventRoute.Self: return "this card only";
			case CardBenchEventRoute.Global: return "all listeners";
			case CardBenchEventRoute.MainCardSide: return "main card's side only";
			default: return route.ToString();
		}
	}

	private void DrawReport()
	{
		EditorGUILayout.Space(10f);
		if (!string.IsNullOrEmpty(_statusMessage))
			EditorGUILayout.HelpBox(_statusMessage, MessageType.Info);

		if (_session != null && _session.StaticWarnings != null && _session.StaticWarnings.Count > 0)
		{
			foreach (string warning in _session.StaticWarnings)
				EditorGUILayout.HelpBox(warning, MessageType.Warning);
		}

		if (_lastResult != null)
		{
			EditorGUILayout.LabelField("Last action: " + _lastResult.Action, EditorStyles.boldLabel);
			if (!string.IsNullOrEmpty(_lastResult.Error))
				EditorGUILayout.HelpBox(_lastResult.Error, MessageType.Error);
			if (_lastResult.Diff.Count == 0) EditorGUILayout.LabelField("Observed changes: none");
			else
			{
				EditorGUILayout.LabelField("Observed changes:");
				foreach (string line in _lastResult.Diff) EditorGUILayout.LabelField("• " + line);
			}
			if (_lastResult.Logs.Count > 0)
			{
				int problemCount = 0;
				foreach (CardBenchLogEntry log in _lastResult.Logs)
				{
					if (log.IsProblem || log.Type == "Warning") problemCount++;
				}
				_showLogs = EditorGUILayout.Foldout(_showLogs,
					"Captured Unity logs (" + _lastResult.Logs.Count + ", " + problemCount + " warning/error)", true);
				if (_showLogs)
				{
					foreach (CardBenchLogEntry log in _lastResult.Logs)
					{
						MessageType type = log.IsProblem ? MessageType.Error
							: (log.Type == "Warning" ? MessageType.Warning : MessageType.None);
						EditorGUILayout.HelpBox(log.ToDisplay(), type);
					}
				}
			}
			if (_lastResult.DroppedLogCount > 0)
			{
				EditorGUILayout.LabelField("..." + _lastResult.DroppedLogCount
					+ " more log(s) dropped (256-entry cap). Narrow the action to see them.", EditorStyles.wordWrappedMiniLabel);
			}
		}

		if (_session == null) return;
		EditorGUILayout.Space(6f);
		EditorGUILayout.LabelField("Current snapshot — sandbox " + _session.Info.CardTypeId
			+ " (read back from live sandbox objects)", EditorStyles.boldLabel);
		EditorGUILayout.TextArea(CurrentSnapshotText(), GUILayout.MinHeight(230f));
	}

	private string CurrentSnapshotText()
	{
		CardBenchSnapshot current = _session != null ? _session.Current : null;
		if (!ReferenceEquals(current, _snapshotTextSource))
		{
			_snapshotTextSource = current;
			_snapshotText = current != null ? current.ToText() : "";
		}
		return _snapshotText;
	}

	private void StartSession()
	{
		CardBenchCardInfo info = SelectedInfo;
		if (info == null) return;
		DisposeSession();
		try
		{
			_session = CardBenchSession.Launch(info, new CardBenchOptions
			{
				Seed = _seed,
				MainOnEnemySide = _mainOnEnemySide,
				OwnerHp = _ownerHp,
				EnemyHp = _enemyHp,
				SupportingCardIds = _supportingCardIds,
			});
			_lastResult = null;
			_sessionError = "";
			_statusMessage = "Started a fresh sandbox. Its top card is " + info.CardTypeId + ".";
			SyncCounterDraft();
		}
		catch (Exception ex)
		{
			_session = null;
			_lastResult = null;
			_sessionError = ex.GetType().Name + ": " + ex.Message;
		}
		Repaint();
	}

	private void InvokeAction(Func<CardBenchActionResult> action)
	{
		if (_session == null) return;
		if (_counterDraftDirty)
		{
			_statusMessage = "Apply or discard your pending counter edits before running an action.";
			return;
		}
		try
		{
			_lastResult = action();
			_sessionError = "";
			_statusMessage = "";
			SyncCounterDraft();
		}
		catch (Exception ex)
		{
			_sessionError = ex.GetType().Name + ": " + ex.Message;
		}
		Repaint();
	}

	private void SyncCounterDraft()
	{
		_counterDraft.Clear();
		_counterDraftDirty = false;
		if (_session == null) return;
		foreach (CardBenchCounterState counter in _session.Current.Counters)
			_counterDraft[counter.Name] = counter.Value;
	}

	private void DisposeSession()
	{
		if (_session != null)
		{
			_session.Dispose();
			_session = null;
		}
		_counterDraft.Clear();
		_counterDraftDirty = false;
		_snapshotTextSource = null;
		_snapshotText = "";
	}
}
