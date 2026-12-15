using System;
using System.Collections.Generic;
using System.Reflection;
using DefaultNamespace;
using DefaultNamespace.Managers;
using DefaultNamespace.SOScripts;
using NUnit.Framework;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Base fixture for headless combat unit tests.
/// Sets up a full combat logic environment with NullCombatVisuals (no animations, no physical cards).
/// All created objects are destroyed in TearDown.
/// </summary>
public abstract class HeadlessCombatTestFixture
{
	protected CombatManager CombatManager { get; private set; }
	protected NullCombatVisuals NullVisuals { get; private set; }
	protected PlayerStatusSO OwnerStatus { get; private set; }
	protected PlayerStatusSO EnemyStatus { get; private set; }
	protected GameEventStorage GameEventStorage { get; private set; }
	protected ValueTrackerManager ValueTrackerManager { get; private set; }
	protected EffectChainManager EffectChainManager { get; private set; }
	protected CombatLog CombatLog { get; private set; }
	protected CardFactory CardFactory { get; private set; }
	protected DeckTester DeckTester { get; private set; }
	protected CardIDRetriever CardIDRetriever { get; private set; }
	protected CombatInfoDisplayer InfoDisplayer { get; private set; }
	protected CombatFuncs CombatFuncs { get; private set; }

	private readonly List<GameObject> _createdObjects = new List<GameObject>();
	private readonly List<ScriptableObject> _createdScriptables = new List<ScriptableObject>();
	private readonly HashSet<GameObject> _bridged = new HashSet<GameObject>();

	/// <summary>
	/// Pinned default combat seed: GatherDecks reads TestManager.overrideCombatSeed, and without
	/// it the cold-start run seed comes from UnityEngine.Random, so the same test can shuffle
	/// differently in every editor session. Tests that need a different shape set their own seed.
	/// </summary>
	private const int DefaultCombatSeed = 20260101;

	// Shared dummy UI to avoid repeated TextMeshProUGUI creation (triggers TLS allocator warnings)
	private static TMPro.TextMeshProUGUI _sharedDummyText;
	/// <summary>Long-lived preview scene holding the shared dummy UI (see SetupDummyUI).</summary>
	private static Scene _sharedDummyScene;

	//// <summary>
	/// Isolated scene for everything this fixture creates. Building these objects in the ACTIVE
	/// scene marks GameScene dirty, and a dirty scene makes the next Test Runner run raise the
	/// "Scene(s) Have Been Modified" modal, which blocks the main thread so the job reads as
	/// "failed to initialize" (measured 2026-09-19: a full run left GameScene dirty with no user
	/// edit in between). A preview scene is never saved, so the dirt stops at the source.
	/// Validated first in HeadlessCombatRig: 1 -> 0 sceneDirtied events, identical sim results.
	/// </summary>
	private Scene _scene;

	[SetUp]
	public virtual void SetUp()
	{
		CleanupSingletons();
		_scene = EditorSceneManager.NewPreviewScene();

		// Pinned seed: production reads TestManager.overrideCombatSeed in GatherDecks.
		var tmObj = CreateGameObject("TestManager");
		var tm = tmObj.AddComponent<TestManager>();
		tm.overrideCombatSeed = DefaultCombatSeed;
		TestManager.Me = tm;

		OwnerStatus = CreateScriptableObject<PlayerStatusSO>();
		OwnerStatus.hp = 100;
		OwnerStatus.hpMax = 100;
		OwnerStatus.shield = 0;

		EnemyStatus = CreateScriptableObject<PlayerStatusSO>();
		EnemyStatus.hp = 100;
		EnemyStatus.hpMax = 100;
		EnemyStatus.shield = 0;

		var cmObj = CreateGameObject("TestCombatManager");
		CombatManager = cmObj.AddComponent<CombatManager>();
		CombatManager.Me = CombatManager;
		CombatManager.ownerPlayerStatusRef = OwnerStatus;
		CombatManager.enemyPlayerStatusRef = EnemyStatus;
		CombatManager.combinedDeckZone = new List<GameObject>();

		var pdp = CreateGameObject("PlayerDeckParent");
		CombatManager.playerDeckParent = pdp;
		var edp = CreateGameObject("EnemyDeckParent");
		CombatManager.enemyDeckParent = edp;

		NullVisuals = new NullCombatVisuals();
		CombatManager.SetVisualsOverride(NullVisuals);

		var cirObj = CreateGameObject("TestCardIDRetriever");
		CardIDRetriever = cirObj.AddComponent<CardIDRetriever>();
		CardIDRetriever.Me = CardIDRetriever;

		var vtmObj = CreateGameObject("TestValueTrackerManager");
		ValueTrackerManager = vtmObj.AddComponent<ValueTrackerManager>();
		global::ValueTrackerManager.me = ValueTrackerManager;
		ValueTrackerManager.ownerCardCountInDeckRef = CreateScriptableObject<IntSO>();
		ValueTrackerManager.enemyCardCountInDeckRef = CreateScriptableObject<IntSO>();
		ValueTrackerManager.ownerCardsBuriedCountRef = CreateScriptableObject<IntSO>();
		ValueTrackerManager.enemyCardsBuriedCountRef = CreateScriptableObject<IntSO>();
		ValueTrackerManager.stagedOwnerRef = CreateScriptableObject<IntSO>();
		ValueTrackerManager.stagedEnemyRef = CreateScriptableObject<IntSO>();
		ValueTrackerManager.ownerRevivedCountRef = CreateScriptableObject<IntSO>();
		ValueTrackerManager.enemyRevivedCountRef = CreateScriptableObject<IntSO>();
		ValueTrackerManager.ownerRevivedCountThisRoundRef = CreateScriptableObject<IntSO>();
		ValueTrackerManager.enemyRevivedCountThisRoundRef = CreateScriptableObject<IntSO>();
		ValueTrackerManager.creatureAttackTimesAuraOwnerThisRoundRef = CreateScriptableObject<IntSO>();
		ValueTrackerManager.creatureAttackTimesAuraEnemyThisRoundRef = CreateScriptableObject<IntSO>();
		ValueTrackerManager.creaturesBuriedByOwnerThisRoundRef = CreateScriptableObject<IntSO>();
		ValueTrackerManager.creaturesBuriedByEnemyThisRoundRef = CreateScriptableObject<IntSO>();
		ValueTrackerManager.graveCreatureAuraOwnerThisRoundRef = CreateScriptableObject<IntSO>();
		ValueTrackerManager.graveCreatureAuraEnemyThisRoundRef = CreateScriptableObject<IntSO>();
		ValueTrackerManager.friendlyExiledByOwnerThisRoundRef = CreateScriptableObject<IntSO>();
		ValueTrackerManager.friendlyExiledByEnemyThisRoundRef = CreateScriptableObject<IntSO>();
		ValueTrackerManager.curseAttackOverrideOwnerThisRoundRef = CreateScriptableObject<IntSO>();
		ValueTrackerManager.curseAttackOverrideEnemyThisRoundRef = CreateScriptableObject<IntSO>();
		ValueTrackerManager.bloodPactOwnerThisRoundRef = CreateScriptableObject<IntSO>();
		ValueTrackerManager.bloodPactEnemyThisRoundRef = CreateScriptableObject<IntSO>();
		ValueTrackerManager.riftOverrideOwnerThisRoundRef = CreateScriptableObject<IntSO>();
		ValueTrackerManager.riftOverrideEnemyThisRoundRef = CreateScriptableObject<IntSO>();
		ValueTrackerManager.lastAppliedStatusEffectRef = CreateScriptableObject<StatusEffectSO>();
		ValueTrackerManager.lastAppliedStatusEffectAmountRef = CreateScriptableObject<IntSO>();

		var gesObj = CreateGameObject("TestGameEventStorage");
		GameEventStorage = gesObj.AddComponent<GameEventStorage>();
		global::GameEventStorage.me = GameEventStorage;
		GameEventStorage.onTheirPlayerTookDmg = CreateScriptableObject<GameEvent>();
		GameEventStorage.onMyPlayerTookDmg = CreateScriptableObject<GameEvent>();
		GameEventStorage.onTheirPlayerHealed = CreateScriptableObject<GameEvent>();
		GameEventStorage.onMyPlayerHealed = CreateScriptableObject<GameEvent>();
		GameEventStorage.onMyPlayerShieldUpped = CreateScriptableObject<GameEvent>();
		GameEventStorage.onTheirPlayerShieldUpped = CreateScriptableObject<GameEvent>();
		GameEventStorage.onAnyCardRevealed = CreateScriptableObject<GameEvent>();
		GameEventStorage.onHostileCardRevealed = CreateScriptableObject<GameEvent>();
		GameEventStorage.afterShuffle = CreateScriptableObject<GameEvent>();
		GameEventStorage.beforeRoundStart = CreateScriptableObject<GameEvent>();
		GameEventStorage.beforeStartCardReveal = CreateScriptableObject<GameEvent>();
		GameEventStorage.onRoundEnd = CreateScriptableObject<GameEvent>();
		GameEventStorage.onAnyCardAttacked = CreateScriptableObject<GameEvent>();
		GameEventStorage.onAnyFriendlyCardAttacked = CreateScriptableObject<GameEvent>();
		GameEventStorage.onAnyCardGotPower = CreateScriptableObject<GameEvent>();
		GameEventStorage.onFriendlyCardGotPower = CreateScriptableObject<GameEvent>();
		GameEventStorage.onEnemyCardGotPower = CreateScriptableObject<GameEvent>();
		GameEventStorage.onMeGotStatusEffect = CreateScriptableObject<GameEvent>();
		GameEventStorage.onMeGotPower = CreateScriptableObject<GameEvent>();
		GameEventStorage.onMeRevealed = CreateScriptableObject<GameEvent>();
		GameEventStorage.onMeBought = CreateScriptableObject<GameEvent>();
		GameEventStorage.onMeStaged = CreateScriptableObject<GameEvent>();
		GameEventStorage.onMeBuried = CreateScriptableObject<GameEvent>();
		GameEventStorage.onAnyCardBuried = CreateScriptableObject<GameEvent>();
		GameEventStorage.onFriendlyCardBuried = CreateScriptableObject<GameEvent>();
		GameEventStorage.onMeRevived = CreateScriptableObject<GameEvent>();
		GameEventStorage.onAnyCardRevived = CreateScriptableObject<GameEvent>();
		GameEventStorage.onFriendlyCardRevived = CreateScriptableObject<GameEvent>();
		GameEventStorage.onEnemyCardRevived = CreateScriptableObject<GameEvent>();
		GameEventStorage.onFriendlyCardExiled = CreateScriptableObject<GameEvent>();
		GameEventStorage.onFriendlyFlyExiled = CreateScriptableObject<GameEvent>();
		GameEventStorage.onFriendlyMinionAdded = CreateScriptableObject<GameEvent>();
		GameEventStorage.onEnemyCurseCardRevealed = CreateScriptableObject<GameEvent>();
		GameEventStorage.onEnemyCurseCardGotPower = CreateScriptableObject<GameEvent>();
		GameEventStorage.onEnemyCurseCardGainedAttack = CreateScriptableObject<GameEvent>();
		GameEventStorage.onAnyCardGainedAttack = CreateScriptableObject<GameEvent>();
		GameEventStorage.onMeGainedAttack = CreateScriptableObject<GameEvent>();
		GameEventStorage.onFriendlyCardGainedAttack = CreateScriptableObject<GameEvent>();
		GameEventStorage.onEnemyCardGainedAttack = CreateScriptableObject<GameEvent>();
		GameEventStorage.onThisTagResolverAttached = CreateScriptableObject<GameEvent>();
		GameEventStorage.curseCardTypeID = CreateScriptableObject<StringSO>();
		GameEventStorage.curseCardPrefab = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>(
			"Assets/Prefabs/Cards/3.0 no cost (current)/_DONT INCLUDE/Token/JU_ON.prefab");

		var ecmObj = CreateGameObject("TestEffectChainManager");
		EffectChainManager = ecmObj.AddComponent<EffectChainManager>();
		global::EffectChainManager.Me = EffectChainManager;
		EffectChainManager.openedEffectRecorders = new List<GameObject>();
		EffectChainManager.closedEffectRecorders = new List<GameObject>();
		var recPrefab = CreateGameObject("EffectRecorderPrefab");
		recPrefab.AddComponent<EffectRecorder>();
		EffectChainManager.effectRecorderPrefab = recPrefab;
		EffectChainManager.sessionNumberRef = CreateScriptableObject<IntSO>();

		var dtObj = CreateGameObject("TestDeckTester");
		DeckTester = dtObj.AddComponent<DeckTester>();
		DefaultNamespace.Managers.DeckTester.me = DeckTester;
		DeckTester.deckADmgOutputs_ToOpp = new List<float>();
		DeckTester.deckADmgOutputs_ToSelf = new List<float>();
		DeckTester.deckBDmgOutputs_ToOpp = new List<float>();
		DeckTester.deckBDmgOutputs_ToSelf = new List<float>();

		CombatLog = CombatManager.GetComponent<CombatLog>();
		global::CombatLog.me = CombatLog;

		CardFactory = CombatManager.GetComponent<CardFactory>();
		CardFactory.me = CardFactory;
		CardFactory.combatManager = CombatManager;

		CombatFuncs = CombatManager.GetComponent<CombatFuncs>();
		CombatFuncs.me = CombatFuncs;

		InfoDisplayer = CombatManager.GetComponent<CombatInfoDisplayer>();
		CombatInfoDisplayer.me = InfoDisplayer;

		// Force-set private fields on CombatManager in case OnEnable didn't fire reliably in Edit Mode
		var infoField = typeof(CombatManager).GetField("_infoDisplayer", BindingFlags.NonPublic | BindingFlags.Instance);
		if (infoField != null) infoField.SetValue(CombatManager, InfoDisplayer);
		var funcsField = typeof(CombatManager).GetField("_combatFuncs", BindingFlags.NonPublic | BindingFlags.Instance);
		if (funcsField != null) funcsField.SetValue(CombatManager, CombatFuncs);

		// Force-set CombatFuncs._combatManager so ReturnPlayerCardScripts() doesn't NRE
		var cfCmField = typeof(CombatFuncs).GetField("_combatManager", BindingFlags.NonPublic | BindingFlags.Instance);
		if (cfCmField != null) cfCmField.SetValue(CombatFuncs, CombatManager);

		// Dummy UI to prevent NullReferenceException in RefreshDeckInfo / ShowCardInfo
		SetupDummyUI();

		// Set phase to Combat so combat coroutines (e.g. PlayRecorderAnimationsAndWait) run normally in headless tests.
		// MonoBehaviour.Update is not automatically invoked in Edit Mode tests, so this does not cause unwanted side effects.
		var gamePhaseSo = CreateScriptableObject<GamePhaseSO>();
		gamePhaseSo.currentGamePhase = EnumStorage.GamePhase.Combat;
		CombatManager.currentGamePhaseRef = gamePhaseSo;
		InfoDisplayer.gamePhase = gamePhaseSo;

		CombatManager.roundNumRef = CreateScriptableObject<IntSO>();
		CombatManager.combatFinished = CreateScriptableObject<BoolSO>();
	}

	[TearDown]
	public virtual void TearDown()
	{
		foreach (var obj in _createdObjects)
		{
			if (obj != null)
				UnityEngine.Object.DestroyImmediate(obj);
		}
		_createdObjects.Clear();

		foreach (var so in _createdScriptables)
		{
			if (so != null)
				UnityEngine.Object.DestroyImmediate(so);
		}
		_createdScriptables.Clear();
		_bridged.Clear();

		CleanupSingletons();
		if (_scene.IsValid()) EditorSceneManager.ClosePreviewScene(_scene);
	}

	[OneTimeTearDown]
	public void OneTimeTearDown()
	{
		if (_sharedDummyText != null)
		{
			UnityEngine.Object.DestroyImmediate(_sharedDummyText.gameObject);
			_sharedDummyText = null;
		}
		if (_sharedDummyScene.IsValid())
		{
			EditorSceneManager.ClosePreviewScene(_sharedDummyScene);
			_sharedDummyScene = default(Scene);
		}
	}

	private void CleanupSingletons()
	{
		if (CombatManager.Me != null)
		{
			var cm = CombatManager.Me;
			CombatManager.Me = null;
			if (cm != null) UnityEngine.Object.DestroyImmediate(cm.gameObject);
		}
		if (RecorderAnimationPlayer.me != null)
		{
			var rap = RecorderAnimationPlayer.me;
			RecorderAnimationPlayer.me = null;
			if (rap != null && rap.gameObject != null) UnityEngine.Object.DestroyImmediate(rap.gameObject);
		}
		if (global::ValueTrackerManager.me != null)
		{
			var vtm = global::ValueTrackerManager.me;
			global::ValueTrackerManager.me = null;
			if (vtm != null) UnityEngine.Object.DestroyImmediate(vtm.gameObject);
		}
		if (global::GameEventStorage.me != null)
		{
			var ges = global::GameEventStorage.me;
			global::GameEventStorage.me = null;
			if (ges != null) UnityEngine.Object.DestroyImmediate(ges.gameObject);
		}
		if (DefaultNamespace.Managers.DeckTester.me != null)
		{
			var dt = DefaultNamespace.Managers.DeckTester.me;
			DefaultNamespace.Managers.DeckTester.me = null;
			if (dt != null) UnityEngine.Object.DestroyImmediate(dt.gameObject);
		}
		if (DefaultNamespace.Managers.CardIDRetriever.Me != null)
		{
			var cir = DefaultNamespace.Managers.CardIDRetriever.Me;
			DefaultNamespace.Managers.CardIDRetriever.Me = null;
			if (cir != null) UnityEngine.Object.DestroyImmediate(cir.gameObject);
		}
		if (global::EffectChainManager.Me != null)
		{
			var ecm = global::EffectChainManager.Me;
			global::EffectChainManager.Me = null;
			if (ecm != null) UnityEngine.Object.DestroyImmediate(ecm.gameObject);
		}
		if (CombatInfoDisplayer.me != null)
		{
			var cid = CombatInfoDisplayer.me;
			CombatInfoDisplayer.me = null;
			if (cid != null && cid.gameObject != null) UnityEngine.Object.DestroyImmediate(cid.gameObject);
		}
		if (global::CombatLog.me != null)
		{
			var cl = global::CombatLog.me;
			global::CombatLog.me = null;
			if (cl != null && cl.gameObject != null) UnityEngine.Object.DestroyImmediate(cl.gameObject);
		}
		if (CombatFuncs.me != null) CombatFuncs.me = null;
		if (CardFactory.me != null) CardFactory.me = null;

		// Statics the fixture does not own but that would leak across test classes.
		TestManager.Me = null;
		ShopManager.me = null;
		ShopStatsManager.Me = null;
		CombatPerCardStatsTracker.Me = null;
		ShopUXManager.Instance = null;
		typeof(CombatBudgetGuard)
			.GetProperty("Me", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic)
			?.SetValue(null, null);
		typeof(CombatArrangementCycleDetector)
			.GetProperty("Me", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic)
			?.SetValue(null, null);
	}

	#region Object Creation Helpers

	protected GameObject CreateGameObject(string name)
	{
		var obj = new GameObject(name);
		// Move it out of the active scene right away; see _scene for why.
		SceneManager.MoveGameObjectToScene(obj, _scene);
		_createdObjects.Add(obj);
		return obj;
	}

	protected T CreateScriptableObject<T>() where T : ScriptableObject
	{
		var so = ScriptableObject.CreateInstance<T>();
		_createdScriptables.Add(so);
		return so;
	}

	protected DeckSO CreateDeckSO(List<GameObject> cards)
	{
		var so = ScriptableObject.CreateInstance<DeckSO>();
		_createdScriptables.Add(so);
		so.deck = cards ?? new List<GameObject>();
		return so;
	}

	private void SetupDummyUI()
	{
		if (_sharedDummyText == null)
		{
			if (!_sharedDummyScene.IsValid()) _sharedDummyScene = EditorSceneManager.NewPreviewScene();
			var dummyTextObj = new GameObject("SharedDummyText");
			SceneManager.MoveGameObjectToScene(dummyTextObj, _sharedDummyScene);
			_sharedDummyText = dummyTextObj.AddComponent<TMPro.TextMeshProUGUI>();
		}

		InfoDisplayer.playerStatusDisplay = _sharedDummyText;
		InfoDisplayer.enemyStatusDisplay = _sharedDummyText;
		InfoDisplayer.revealZoneDisplay = _sharedDummyText;
		InfoDisplayer.combatTipsDisplay = _sharedDummyText;
		InfoDisplayer.effectResultDisplay = _sharedDummyText;
		InfoDisplayer.playerDeckDisplay = _sharedDummyText;
		InfoDisplayer.enemyDeckDisplay = _sharedDummyText;
	}

	#endregion

	#region Combat Helpers

	protected GameObject CreateCard(bool isOwner, string name = null, string cardTypeID = null)
	{
		var cardName = name ?? (isOwner ? "FriendlyCard" : "EnemyCard");
		var card = CreateGameObject(cardName);
		var cs = card.AddComponent<CardScript>();
		cs.myStatusRef = isOwner ? OwnerStatus : EnemyStatus;
		cs.theirStatusRef = isOwner ? EnemyStatus : OwnerStatus;
		cs.myStatusEffects = new List<EnumStorage.StatusEffect>();
		cs.myTags = new List<EnumStorage.Tag>();
		if (cardTypeID != null)
			cs.cardTypeID = cardTypeID;
		return card;
	}

	protected GameObject CreateMinion(bool isOwner, string name = null, string cardTypeID = null)
	{
		var card = CreateCard(isOwner, name, cardTypeID);
		card.GetComponent<CardScript>().isMinion = true;
		return card;
	}

	protected GameObject CreateStartCard()
	{
		var card = CreateGameObject("StartCard");
		var cs = card.AddComponent<CardScript>();
		cs.isStartCard = true;
		cs.myStatusEffects = new List<EnumStorage.StatusEffect>();
		cs.myTags = new List<EnumStorage.Tag>();
		return card;
	}

	protected T CreateEffect<T>(GameObject parentCard) where T : EffectScript
	{
		var effectObj = CreateGameObject(typeof(T).Name);
		effectObj.transform.SetParent(parentCard.transform);
		var effect = effectObj.AddComponent<T>();

		var myCardField = typeof(EffectScript).GetField("myCard", BindingFlags.NonPublic | BindingFlags.Instance);
		myCardField.SetValue(effect, parentCard);

		var myCardScriptField = typeof(EffectScript).GetField("myCardScript", BindingFlags.NonPublic | BindingFlags.Instance);
		myCardScriptField.SetValue(effect, parentCard.GetComponent<CardScript>());

		var combatManagerField = typeof(EffectScript).GetField("combatManager", BindingFlags.NonPublic | BindingFlags.Instance);
		combatManagerField.SetValue(effect, CombatManager);

		return effect;
	}

	protected CostNEffectContainer CreateCostContainer(GameObject parentCard)
	{
		var containerObj = CreateGameObject("CostNEffectContainer");
		containerObj.SetActive(false);
		containerObj.transform.SetParent(parentCard.transform);
		var cnt = containerObj.AddComponent<CostNEffectContainer>();

		var cs = parentCard.GetComponent<CardScript>();
		Assert.IsNotNull(cs, "Parent card must have CardScript for CostNEffectContainer");

		var myCardScriptField = typeof(CostNEffectContainer).GetField("_myCardScript", BindingFlags.NonPublic | BindingFlags.Instance);
		Assert.IsNotNull(myCardScriptField, "Reflection should find _myCardScript field");
		myCardScriptField.SetValue(cnt, cs);

		var verify = myCardScriptField.GetValue(cnt) as CardScript;
		Assert.IsNotNull(verify, "_myCardScript must be set after reflection injection");

		// Initialize UnityEvents (normally populated via Inspector)
		cnt.checkCostEvent = new UnityEngine.Events.UnityEvent();
		cnt.effectEvent = new UnityEngine.Events.UnityEvent();

		containerObj.SetActive(true);
		return cnt;
	}

	protected CardScript RevealTopCard()
	{
		if (CombatManager.combinedDeckZone.Count == 0)
			return null;

		var cardObj = CombatManager.combinedDeckZone[CombatManager.combinedDeckZone.Count - 1];
		CombatManager.combinedDeckZone.RemoveAt(CombatManager.combinedDeckZone.Count - 1);
		CombatManager.revealZone = cardObj;
		CombatManager.cardsRevealedThisRound++;
		CombatManager.totalCardsRevealed++;
		return cardObj.GetComponent<CardScript>();
	}

	protected void PutRevealedCardToBottom()
	{
		if (CombatManager.revealZone == null) return;

		var cardToBottom = CombatManager.revealZone;
		CombatManager.revealZone = null;

		// Mirror production exactly: R2 life cards bounce above the Start Card and consume one
		// life; only lifeless cards (or the no-Start-Card window) go to index 0. A private
		// Insert(0) mirror here silently simulated a different arrangement evolution.
		var cardScript = cardToBottom.GetComponent<CardScript>();
		int destIndex = cardScript != null ? CombatManager.ResolveGravePlacement(cardScript) : 0;
		if (destIndex > 0)
		{
			CombatManager.combinedDeckZone.Insert(destIndex, cardToBottom);
			CombatManager.visuals?.MoveRevealedCardToIndex(cardToBottom, destIndex);
			return;
		}

		CombatManager.combinedDeckZone.Insert(0, cardToBottom);
		CombatManager.visuals?.MoveRevealedCardToBottom(cardToBottom);
	}

	protected void TriggerRevealedCard()
	{
		if (CombatManager.revealZone == null) return;

		var cardScript = CombatManager.revealZone.GetComponent<CardScript>();
		if (cardScript == null) return;

		GameEventStorage.onAnyCardRevealed.Raise();
		GameEventStorage.onMeRevealed.RaiseSpecific(CombatManager.revealZone);

		if (GameEventStorage.curseCardTypeID != null &&
		    !string.IsNullOrEmpty(GameEventStorage.curseCardTypeID.value) &&
		    cardScript.cardTypeID == GameEventStorage.curseCardTypeID.value)
		{
			if (cardScript.myStatusRef == EnemyStatus)
				GameEventStorage.onEnemyCurseCardRevealed.RaiseOwner();
			else
				GameEventStorage.onEnemyCurseCardRevealed.RaiseOpponent();
		}

		if (cardScript.myStatusRef == EnemyStatus)
			GameEventStorage.onHostileCardRevealed.RaiseOwner();
		else
			GameEventStorage.onHostileCardRevealed.RaiseOpponent();
	}

	/// <summary>Shared prefab bridge (runtime refs + serialized listener remap), idempotent per card.</summary>
	protected void BridgeCard(GameObject card)
	{
		HeadlessCardBridge.BridgeCard(card, CombatManager, GameEventStorage, _bridged);
	}

	protected void BridgeAllCards()
	{
		foreach (var card in CombatManager.combinedDeckZone)
		{
			BridgeCard(card);
		}
	}

	/// <summary>Production reveal-count fatigue check, which RevealNextCardCore calls internally.</summary>
	protected void CheckFatigueByRevealCount()
	{
		typeof(CombatManager)
			.GetMethod("CheckFatigueByRevealCount", BindingFlags.NonPublic | BindingFlags.Instance)
			?.Invoke(CombatManager, null);
	}

	#endregion

	#region Event Helpers

	/// <summary>
	/// Register a temporary callback to a GameEvent for test assertion.
	/// Adds a dummy CardScript so RaiseOwner/RaiseOpponent don't NRE.
	/// </summary>
	protected void RegisterEventCallback(GameEvent gameEvent, System.Action callback, PlayerStatusSO listenerOwner = null)
	{
		var obj = CreateGameObject("EventListener");
		var listener = obj.AddComponent<GameEventListener>();
		listener.@event = gameEvent;
		listener.response.AddListener(() => callback());

		var cs = obj.AddComponent<CardScript>();
		cs.myStatusRef = listenerOwner ?? OwnerStatus;
		cs.myStatusEffects = new List<EnumStorage.StatusEffect>();
		cs.myTags = new List<EnumStorage.Tag>();

		gameEvent.RegisterListener(listener);
	}

	#endregion
}
