using System;
using System.Collections.Generic;
using System.Reflection;
using DefaultNamespace;
using DefaultNamespace.Managers;
using DefaultNamespace.SOScripts;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;

public sealed class CardBenchSupportSpec
{
	public CardBenchCardInfo Info;
	public bool OwnerSide;

	public CardBenchSupportSpec(CardBenchCardInfo info, bool ownerSide)
	{
		Info = info;
		OwnerSide = ownerSide;
	}
}

/// <summary>Configuration used to build one fresh sandbox; edits never mutate a live session.</summary>
public sealed class CardBenchOptions
{
	public int Seed = 1;
	public bool MainOnEnemySide;
	public int OwnerHp = 30;
	public int EnemyHp = 30;
	public string SupportingCardIds = "";

	public void Validate()
	{
		if (Seed == 0) throw new ArgumentException("Seed must be non-zero. The manual pilot primitives do not consume RNG yet; the seed is reserved for the deck/shuffle path.");
		if (OwnerHp <= 0) throw new ArgumentException("Owner HP must be positive.");
		if (EnemyHp <= 0) throw new ArgumentException("Enemy HP must be positive.");
	}

	/// <summary>Detached copy so a live session never observes later edits to the caller's object.</summary>
	public CardBenchOptions Copy()
	{
		return new CardBenchOptions
		{
			Seed = Seed,
			MainOnEnemySide = MainOnEnemySide,
			OwnerHp = OwnerHp,
			EnemyHp = EnemyHp,
			SupportingCardIds = SupportingCardIds,
		};
	}

	/// <summary>
	/// One cardTypeID per line (commas and semicolons also separate). owner:/enemy: prefixes
	/// override the main card's side. The list is ordered bottom to top; the main card is placed
	/// on top of it.
	/// </summary>
	public List<CardBenchSupportSpec> ParseSupportCards()
	{
		var result = new List<CardBenchSupportSpec>();
		string raw = (SupportingCardIds ?? "").Trim();
		if (raw.Length == 0) return result;
		string[] tokens = raw.Split(new[] { '\n', '\r', ';', ',' }, StringSplitOptions.RemoveEmptyEntries);
		foreach (string token in tokens)
		{
			string value = token.Trim();
			if (value.Length == 0) continue;
			bool ownerSide = !MainOnEnemySide;
			string id = value;
			if (value.StartsWith("owner:", StringComparison.OrdinalIgnoreCase))
			{
				ownerSide = true;
				id = value.Substring("owner:".Length).Trim();
			}
			else if (value.StartsWith("enemy:", StringComparison.OrdinalIgnoreCase))
			{
				ownerSide = false;
				id = value.Substring("enemy:".Length).Trim();
			}

			CardBenchCardInfo info = CardBenchCatalog.Find(id);
			if (info == null)
				throw new ArgumentException("Unknown active 4.0 support card '" + id + "'.");
			result.Add(new CardBenchSupportSpec(info, ownerSide));
		}
		return result;
	}
}

/// <summary>How an explicit Fire reaches GameEventStorage listeners in production.</summary>
public enum CardBenchEventRoute
{
	Self,
	Global,
	MainCardSide,
}

/// <summary>
/// One disposable Card Bench sandbox. It owns a HeadlessCombatRig, real 4.0 prefab instances,
/// and an application-log subscription for the duration of the session. UI and EditMode tests
/// share this class; it never enters Play Mode.
/// </summary>
public sealed class CardBenchSession : IDisposable
{
	private const string StartCardPath = "Assets/Prefabs/Cards/System/StartCard.prefab";

	private readonly List<GameObject> _instances = new List<GameObject>();
	private readonly List<CardBenchLogEntry> _capturedLogs = new List<CardBenchLogEntry>();
	private readonly List<string> _declaredEventFields = new List<string>();
	private readonly HashSet<string> _declaredEventSet = new HashSet<string>(StringComparer.Ordinal);
	private readonly HashSet<GameObject> _bridgedCards = new HashSet<GameObject>();
	private int _droppedLogCount;

	private static readonly Dictionary<string, FieldInfo> GameEventFields =
		BuildFieldMap(typeof(GameEventStorage), typeof(GameEvent));
	private static readonly Dictionary<string, FieldInfo> IntCounterFields =
		BuildFieldMap(typeof(global::ValueTrackerManager), typeof(IntSO));
	private static readonly Dictionary<string, CardBenchEventRoute> EventRoutes = BuildEventRoutes();

	private HeadlessCombatRig _rig;
	private CardFactory _factory;
	private GameObject _main;
	private bool _revealedTriggered;
	private bool _disposed;

	public CardBenchCardInfo Info { get; private set; }
	public CardBenchOptions Options { get; private set; }
	public CardBenchSnapshot Current { get; private set; }
	public IReadOnlyList<CardBenchLogEntry> SetupLogs { get; private set; } = new List<CardBenchLogEntry>();
	public IReadOnlyList<string> StaticWarnings { get; private set; } = new List<string>();
	public IReadOnlyList<string> DeclaredEventFields { get { return _declaredEventFields; } }
	public int ActionCount { get; private set; }

	/// <summary>False after Dispose or after another headless rig tears down the shared singletons.</summary>
	public bool IsAlive
	{
		get
		{
			return !_disposed && _rig != null && _rig.CombatManager != null && _rig.GameEventStorage != null
				&& _rig.ValueTrackerManager != null && _rig.EffectChainManager != null;
		}
	}

	public bool CanReveal
	{
		get
		{
			return IsAlive && _rig.CombatManager.revealZone == null
				&& _rig.CombatManager.combinedDeckZone.Count > 0;
		}
	}

	public bool CanTriggerRevealed
	{
		get { return IsAlive && _rig.CombatManager.revealZone != null && !_revealedTriggered; }
	}

	public bool CanPlaceRevealed
	{
		get { return IsAlive && _rig.CombatManager.revealZone != null; }
	}

	public static CardBenchSession Launch(string cardTypeId, CardBenchOptions options)
	{
		CardBenchCardInfo info = CardBenchCatalog.Find(cardTypeId);
		if (info == null)
			throw new ArgumentException("Unknown active 4.0 card '" + cardTypeId + "'.");
		return new CardBenchSession(info, options ?? new CardBenchOptions());
	}

	public static CardBenchSession Launch(CardBenchCardInfo info, CardBenchOptions options)
	{
		if (info == null) throw new ArgumentNullException(nameof(info));
		return new CardBenchSession(info, options ?? new CardBenchOptions());
	}

	private CardBenchSession(CardBenchCardInfo info, CardBenchOptions options)
	{
		Info = info;
		Options = (options ?? new CardBenchOptions()).Copy();
		Application.logMessageReceived += OnApplicationLog;
		try
		{
			BuildSandbox();
			StaticWarnings = CardBenchDiagnostics.Inspect(_main);
			Current = CaptureState();
			SetupLogs = new List<CardBenchLogEntry>(_capturedLogs);
			_capturedLogs.Clear();
		}
		catch
		{
			Dispose();
			throw;
		}
	}

	private void BuildSandbox()
	{
		Options.Validate();
		_rig = HeadlessCombatRig.Create();
		_rig.OwnerStatus.hpMax = Options.OwnerHp;
		_rig.OwnerStatus.hp = Options.OwnerHp;
		_rig.OwnerStatus.shield = 0;
		_rig.EnemyStatus.hpMax = Options.EnemyHp;
		_rig.EnemyStatus.hp = Options.EnemyHp;
		_rig.EnemyStatus.shield = 0;
		_rig.SetCombatSeed(Options.Seed);
		_rig.EnableProductionTriggerWiring();

		_factory = _rig.CombatManager.GetComponent<CardFactory>();
		if (_factory == null) throw new InvalidOperationException("The headless rig has no CardFactory.");

		GameObject startPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(StartCardPath);
		if (startPrefab == null) throw new InvalidOperationException("Missing start card prefab at " + StartCardPath);
		GameObject start = _factory.CreateLogicalCard(startPrefab, null, null,
			_rig.CombatManager.playerDeckParent.transform, "Start Card");
		if (start == null) throw new InvalidOperationException("Could not create the start card instance.");
		_instances.Add(start);
		_rig.CombatManager.combinedDeckZone.Add(start);

		foreach (CardBenchSupportSpec support in Options.ParseSupportCards())
		{
			AddPrefabToDeck(support.Info, support.OwnerSide);
		}
		_main = AddPrefabToDeck(Info, !Options.MainOnEnemySide);

		DiscoverAndBridgeNewCards();

		foreach (GameEventListener listener in _main.GetComponentsInChildren<GameEventListener>(true))
		{
			string field = FindStorageField(listener.@event);
			if (field != null && _declaredEventSet.Add(field)) _declaredEventFields.Add(field);
		}
		_declaredEventFields.Sort(StringComparer.Ordinal);
	}

	private GameObject AddPrefabToDeck(CardBenchCardInfo info, bool ownerSide)
	{
		GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(info.AssetPath);
		if (prefab == null) throw new InvalidOperationException("Missing prefab at " + info.AssetPath);
		PlayerStatusSO mine = ownerSide ? _rig.OwnerStatus : _rig.EnemyStatus;
		PlayerStatusSO theirs = ownerSide ? _rig.EnemyStatus : _rig.OwnerStatus;
		Transform parent = (ownerSide ? _rig.CombatManager.playerDeckParent : _rig.CombatManager.enemyDeckParent).transform;
		GameObject instance = _factory.CreateLogicalCard(prefab, mine, theirs, parent, info.CardTypeId);
		if (instance == null) throw new InvalidOperationException("Could not create card " + info.CardTypeId);
		_instances.Add(instance);
		_rig.CombatManager.combinedDeckZone.Add(instance);
		return instance;
	}

	/// <summary>
	/// Bridges cards that production effects spawned or summoned since the last action. Without
	/// this pass their effect references stay null in Edit Mode and they silently do nothing.
	/// </summary>
	private void DiscoverAndBridgeNewCards()
	{
		if (!IsAlive) return;
		Scene scene = _rig.CombatManager.gameObject.scene;
		if (!scene.IsValid()) return;
		foreach (GameObject root in scene.GetRootGameObjects())
		{
			if (root == null) continue;
			foreach (CardScript card in root.GetComponentsInChildren<CardScript>(true))
			{
				if (card != null) BridgeCardInstance(card.gameObject);
			}
		}
	}

	private void BridgeCardInstance(GameObject card)
	{
		if (card == null || !_bridgedCards.Add(card)) return;
		_rig.BridgeCard(card);
		foreach (AttackResolverSource resolver in card.GetComponentsInChildren<AttackResolverSource>(true))
		{
			// EditMode Instantiate does not run OnEnable reliably; bind the same live resolver here.
			resolver.RefreshAttackResolver();
		}
		if (!_instances.Contains(card)) _instances.Add(card);
	}

	private static Dictionary<string, FieldInfo> BuildFieldMap(Type owner, Type fieldType)
	{
		var map = new Dictionary<string, FieldInfo>(StringComparer.Ordinal);
		foreach (FieldInfo field in owner.GetFields(BindingFlags.Public | BindingFlags.Instance))
		{
			if (field.FieldType == fieldType) map[field.Name] = field;
		}
		return map;
	}

	/// <summary>
	/// Explicit routing table for every GameEventStorage.GameEvent field. Production mixes
	/// Raise, RaiseSpecific and RaiseOwner/RaiseOpponent; a name prefix is not a reliable signal.
	/// </summary>
	private static Dictionary<string, CardBenchEventRoute> BuildEventRoutes()
	{
		var routes = new Dictionary<string, CardBenchEventRoute>(StringComparer.Ordinal);
		foreach (string name in new[]
		{
			"onMeRevealed", "onMeBought", "onThisTagResolverAttached", "onMeStaged", "onMeBuried",
			"onMeRevived", "onMeGotStatusEffect", "onMeGotPower", "onMeGainedAttack",
		}) routes.Add(name, CardBenchEventRoute.Self);
		foreach (string name in new[]
		{
			"onAnyCardRevealed", "afterShuffle", "beforeRoundStart", "onRoundEnd", "beforeStartCardReveal",
			"onAnyCardBuried", "onAnyCardRevived", "onAnyCardGotPower", "onAnyCardGainedAttack",
		}) routes.Add(name, CardBenchEventRoute.Global);
		foreach (string name in new[]
		{
			"onHostileCardRevealed", "onTheirPlayerTookDmg", "onMyPlayerTookDmg", "onTheirPlayerHealed",
			"onMyPlayerHealed", "onMyPlayerShieldUpped", "onTheirPlayerShieldUpped", "onAnyCardAttacked",
			"onAnyFriendlyCardAttacked", "onFriendlyMinionAdded", "onFriendlyCardExiled", "onFriendlyFlyExiled",
			"onFriendlyCardBuried", "onFriendlyCardRevived", "onEnemyCardRevived", "onEnemyCurseCardRevealed",
			"onEnemyCurseCardGotPower", "onEnemyCurseCardGainedAttack", "onFriendlyCardGotPower", "onEnemyCardGotPower",
			"onFriendlyCardGainedAttack", "onEnemyCardGainedAttack",
		}) routes.Add(name, CardBenchEventRoute.MainCardSide);
		return routes;
	}

	/// <summary>False for non-events and for GameEvent fields the bench does not know how to route.</summary>
	public static bool TryGetEventRoute(string fieldName, out CardBenchEventRoute route)
	{
		if (string.IsNullOrEmpty(fieldName))
		{
			route = CardBenchEventRoute.Self;
			return false;
		}
		return EventRoutes.TryGetValue(fieldName, out route);
	}

	private string FindStorageField(GameEvent target)
	{
		if (target == null) return null;
		foreach (FieldInfo field in GameEventFields.Values)
		{
			if (ReferenceEquals(field.GetValue(_rig.GameEventStorage), target)) return field.Name;
		}
		return null;
	}

	public CardBenchSnapshot SetIntCounter(string fieldName, int value)
	{
		ThrowIfDisposed();
		IntSO so = ResolveCounter(fieldName);
		so.value = value;
		Current = CaptureState();
		return Current;
	}

	public CardBenchSnapshot SetIntCounters(IDictionary<string, int> values)
	{
		ThrowIfDisposed();
		if (values == null) throw new ArgumentNullException(nameof(values));
		foreach (KeyValuePair<string, int> pair in values)
		{
			ResolveCounter(pair.Key).value = pair.Value;
		}
		Current = CaptureState();
		return Current;
	}

	private IntSO ResolveCounter(string fieldName)
	{
		if (string.IsNullOrEmpty(fieldName) || !IntCounterFields.TryGetValue(fieldName, out FieldInfo field))
			throw new ArgumentException("Unknown ValueTrackerManager IntSO field '" + fieldName + "'.");
		var so = field.GetValue(_rig.ValueTrackerManager) as IntSO;
		if (so == null) throw new InvalidOperationException("Counter '" + fieldName + "' is null in this rig.");
		return so;
	}

	public CardBenchActionResult RevealNext()
	{
		return Execute("Reveal next card", () =>
		{
			if (_rig.CombatManager.revealZone != null)
				throw new InvalidOperationException("A card is already revealed. Trigger or place it first.");
			if (_rig.CombatManager.combinedDeckZone.Count == 0)
				throw new InvalidOperationException("The deck has no cards left.");
			_rig.RevealTopCard();
			_revealedTriggered = false;
		});
	}

	public CardBenchActionResult TriggerRevealed()
	{
		return Execute("Trigger revealed card", () =>
		{
			if (_rig.CombatManager.revealZone == null)
				throw new InvalidOperationException("No card is revealed.");
			if (_revealedTriggered)
				throw new InvalidOperationException("The revealed card has already been triggered.");
			_revealedTriggered = true;
			try
			{
				_rig.TriggerRevealedCard();
			}
			finally
			{
				CloseEffectChain();
			}
		});
	}

	public CardBenchActionResult PlaceRevealedAtBottom()
	{
		return Execute("Place revealed card at bottom", () =>
		{
			if (_rig.CombatManager.revealZone == null)
				throw new InvalidOperationException("No card is revealed.");
			_rig.PutRevealedCardToBottom();
			_revealedTriggered = false;
		});
	}

	/// <summary>
	/// Dispatches a real GameEventStorage event that the main card declares in its prefab
	/// listeners. This is an explicit "what if this event fires" control, not a simulated cause:
	/// it can skip an in-game precondition for that event.
	/// </summary>
	public CardBenchActionResult RaiseEvent(string fieldName)
	{
		return Execute("Raise " + fieldName, () =>
		{
			string canonical = null;
			foreach (string known in _declaredEventFields)
			{
				if (string.Equals(known, fieldName, StringComparison.Ordinal))
				{
					canonical = known;
					break;
				}
			}
			if (canonical == null)
				throw new ArgumentException("The main card does not declare GameEventStorage field '" + fieldName + "'.");

			if (!GameEventFields.TryGetValue(canonical, out FieldInfo field))
				throw new InvalidOperationException("GameEventStorage." + canonical + " is not a GameEvent field.");
			var ev = field.GetValue(_rig.GameEventStorage) as GameEvent;
			if (ev == null) throw new InvalidOperationException("GameEventStorage." + canonical + " is not a GameEvent.");
			if (!TryGetEventRoute(canonical, out CardBenchEventRoute route))
				throw new InvalidOperationException("Card Bench has no dispatch route for GameEventStorage field '" + canonical + "'.");
			try
			{
				switch (route)
				{
					case CardBenchEventRoute.Self:
						ev.RaiseSpecific(_main);
						break;
					case CardBenchEventRoute.Global:
						ev.Raise();
						break;
					case CardBenchEventRoute.MainCardSide:
						if (Options.MainOnEnemySide) ev.RaiseOpponent();
						else ev.RaiseOwner();
						break;
					default:
						throw new NotSupportedException("Unhandled Card Bench event route " + route + ".");
				}
			}
			finally
			{
				CloseEffectChain();
			}
		});
	}

	private CardBenchActionResult Execute(string action, Action body)
	{
		ThrowIfDisposed();
		ActionCount++;
		_capturedLogs.Clear();
		_droppedLogCount = 0;
		CardBenchSnapshot before = Current;
		string error = "";
		try
		{
			body();
		}
		catch (Exception ex)
		{
			error = ex.GetType().Name + ": " + ex.Message;
			try
			{
				CloseEffectChain();
			}
			catch
			{
				// Keep the original action exception as the actionable error.
			}
		}

		try
		{
			DiscoverAndBridgeNewCards();
		}
		catch (Exception ex)
		{
			error = AppendError(error, "New-card discovery failed: " + ex.GetType().Name + ": " + ex.Message);
		}

		CardBenchSnapshot after;
		try
		{
			after = CaptureState();
		}
		catch (Exception ex)
		{
			after = before;
			error = AppendError(error, "Snapshot failed: " + ex.GetType().Name + ": " + ex.Message);
		}
		Current = after;
		var result = new CardBenchActionResult
		{
			Action = action,
			Error = error,
			DroppedLogCount = _droppedLogCount,
		};
		result.Diff.AddRange(CardBenchSnapshotDiff.Between(before, after));
		result.Logs.AddRange(_capturedLogs);
		result.Warnings.AddRange(StaticWarnings);
		return result;
	}

	private static string AppendError(string error, string extra)
	{
		return string.IsNullOrEmpty(error) ? extra : error + " | " + extra;
	}

	private void CloseEffectChain()
	{
		EffectChainManager chain = _rig.EffectChainManager;
		if (chain == null) return;
		chain.CloseOpenedChain();
		chain.ResetGenerationGuards();
	}

	private CardBenchSnapshot CaptureState()
	{
		CombatManager cm = _rig.CombatManager;
		var snapshot = new CardBenchSnapshot
		{
			Round = cm.roundNumRef != null ? cm.roundNumRef.value : 0,
			CardsRevealedThisRound = cm.cardsRevealedThisRound,
			TotalCardsRevealed = cm.totalCardsRevealed,
			OwnerHp = _rig.OwnerStatus.hp,
			OwnerHpMax = _rig.OwnerStatus.hpMax,
			OwnerShield = _rig.OwnerStatus.shield,
			EnemyHp = _rig.EnemyStatus.hp,
			EnemyHpMax = _rig.EnemyStatus.hpMax,
			EnemyShield = _rig.EnemyStatus.shield,
			ClosedRecorderCount = _rig.EffectChainManager.closedEffectRecorders != null
				? _rig.EffectChainManager.closedEffectRecorders.Count : 0,
		};

		var seen = new HashSet<int>();
		for (int i = 0; i < cm.combinedDeckZone.Count; i++)
		{
			AddCardState(snapshot, cm.combinedDeckZone[i], "Deck", i, seen);
		}
		if (cm.revealZone != null) AddCardState(snapshot, cm.revealZone, "Revealed", -1, seen);
		foreach (GameObject instance in _instances)
		{
			if (instance != null) AddCardState(snapshot, instance, "Detached", -1, seen);
		}

		foreach (FieldInfo field in IntCounterFields.Values)
		{
			var so = field.GetValue(_rig.ValueTrackerManager) as IntSO;
			if (so == null) continue;
			snapshot.Counters.Add(new CardBenchCounterState { Name = field.Name, Value = so.value });
		}
		snapshot.Counters.Sort((a, b) => string.Compare(a.Name, b.Name, StringComparison.Ordinal));
		return snapshot;
	}

	private void AddCardState(CardBenchSnapshot snapshot, GameObject cardObject, string zone, int deckIndex,
		HashSet<int> seen)
	{
		if (cardObject == null) return;
		int id = cardObject.GetInstanceID();
		if (!seen.Add(id)) return;
		CardScript card = cardObject.GetComponent<CardScript>();
		if (card == null) return;

		string side = "Neutral";
		if (card.myStatusRef != null)
		{
			if (ReferenceEquals(card.myStatusRef, _rig.OwnerStatus)) side = "Owner";
			else if (ReferenceEquals(card.myStatusRef, _rig.EnemyStatus)) side = "Enemy";
			else side = "Other";
		}
		var state = new CardBenchCardState
		{
			InstanceId = id,
			Label = string.IsNullOrEmpty(card.cardTypeID) ? cardObject.name : card.cardTypeID,
			DisplayName = card.GetDisplayName(),
			Side = side,
			Zone = zone,
			DeckIndex = deckIndex,
			Attack = card.GetAttack(),
			AttackTimes = card.GetAttackTimes(),
			CardType = card.cardType.ToString(),
			HasAttackEffect = cardObject.GetComponentInChildren<AttackEffect>(true) != null,
			LifeCurrent = card.currentLife,
			LifeMax = card.lifeMax,
		};
		if (card.myStatusEffects != null)
		{
			foreach (EnumStorage.StatusEffect status in card.myStatusEffects) state.Statuses.Add(status.ToString());
		}
		if (card.myTags != null)
		{
			foreach (EnumStorage.Tag tag in card.myTags) state.Tags.Add(tag.ToString());
		}
		snapshot.Cards.Add(state);
	}

	private void OnApplicationLog(string condition, string stackTrace, LogType type)
	{
		if (_capturedLogs.Count >= 256)
		{
			_droppedLogCount++;
			return;
		}
		_capturedLogs.Add(new CardBenchLogEntry
		{
			Type = type.ToString(),
			Message = condition,
			StackTrace = stackTrace ?? "",
		});
	}

	private void ThrowIfDisposed()
	{
		if (_disposed) throw new ObjectDisposedException(nameof(CardBenchSession));
	}

	public void Dispose()
	{
		if (_disposed) return;
		_disposed = true;
		Application.logMessageReceived -= OnApplicationLog;
		if (_rig != null)
		{
			foreach (GameObject instance in _instances)
			{
				if (instance == null) continue;
				foreach (GameEventListener listener in instance.GetComponentsInChildren<GameEventListener>(true))
				{
					if (listener != null && listener.@event != null) listener.@event.UnregisterListener(listener);
				}
			}
		}
		try
		{
			if (_rig != null) _rig.Dispose();
		}
		finally
		{
			_rig = null;
			_main = null;
			_factory = null;
			_instances.Clear();
			_bridgedCards.Clear();
		}
	}
}
