using System;
using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using TestWriteRead;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// EditMode tests for enemy max-HP resolution in DeckSaver.
/// Default-pool and debug enemies derive hpMax from the shared session baseline growth plus
/// deck HP-passive formula (never player meter/meta bonuses); server ghosts trust candidate.hpMax.
/// </summary>
public class DefaultEnemyHpGrowthTests
{
	private const string GameScenePath = "Assets/Scenes/GameScene.unity";

	private readonly List<UnityEngine.Object> _toDestroy = new List<UnityEngine.Object>();
	private string _tempDir;
	private ServerConfig _previousServerConfig;
	private ShopManager _previousShopManager;
	private string _previousCacheDirOverride;

	private GameObject _saverGo;
	private DeckSaver _saver;
	private DeckSO _enemyDeck;
	private PlayerStatusSO _enemyStatus;
	private IntSO _sessionNumber;
	private GameObject _shopGo;
	private ShopManager _shop;

	[SetUp]
	public void SetUp()
	{
		_toDestroy.Clear();
		Assert.IsFalse(TutorialManager.IsTutorialActive, "Harness precondition: tutorial must be inactive.");

		_previousServerConfig = ServerConfig.Active;
		_previousShopManager = ShopManager.me;
		_previousCacheDirOverride = OpponentDeckCache.OverrideDirectoryForTests;

		_tempDir = Path.Combine(Path.GetTempPath(), "onedeck_default_enemy_hp_" + Guid.NewGuid().ToString("N"));
		Directory.CreateDirectory(_tempDir);
		OpponentDeckCache.OverrideDirectoryForTests = _tempDir;
		OpponentDeckCache.ResetCacheForTests();

		// FetchEnabled gates the local cache branch in DeckSaver; TakeCandidate itself only reads
		// the in-memory cache in OverrideDirectoryForTests and never touches the network.
		var config = CreateTracked<ServerConfig>();
		config.enabled = true;
		config.fetchOpponentDecks = true;
		ServerConfig.Active = config;

		_shopGo = Track(new GameObject("TestShopManager"));
		_shop = _shopGo.AddComponent<ShopManager>();
		_shop.hpMaxGrowthPerStep = 2;
		_shop.sessionsPerHpMaxStep = 1;
		ShopManager.me = _shop;

		_enemyDeck = CreateDeckSo();
		_enemyStatus = CreateStatus(25);
		_sessionNumber = CreateIntSo(0);

		_saverGo = Track(new GameObject("TestDeckSaver"));
		_saver = _saverGo.AddComponent<DeckSaver>();
		_saver.enemyDeckToPopulate = _enemyDeck;
		_saver.enemyStatusRef = _enemyStatus;
		_saver.playerStatusRef = CreateStatus(25);
		_saver.sessionNumber = _sessionNumber;
		_saver.useDebugEnemyDeck = false;
		_saver.onlyGhostEnemyDeck = false;
		_saver.defaultEnemyDeckPool = new List<DeckSaver.EnemyDeckPoolEntry>();
	}

	[TearDown]
	public void TearDown()
	{
		ShopManager.me = _previousShopManager;
		ServerConfig.Active = _previousServerConfig;
		OpponentDeckCache.ResetCacheForTests();
		OpponentDeckCache.OverrideDirectoryForTests = _previousCacheDirOverride;

		for (int i = _toDestroy.Count - 1; i >= 0; i--)
		{
			if (_toDestroy[i] != null)
			{
				UnityEngine.Object.DestroyImmediate(_toDestroy[i]);
			}
		}
		_toDestroy.Clear();

		if (!string.IsNullOrEmpty(_tempDir) && Directory.Exists(_tempDir))
		{
			Directory.Delete(_tempDir, true);
		}
	}

	[Test]
	public void GameScene_EnemyHpConfig_IsWiredToExpectedDefaults()
	{
		WithSceneWiring((sceneSaver, sceneShop) =>
		{
			Assert.IsNotNull(sceneSaver.enemyStatusRef, "DeckSaver.enemyStatusRef must be wired.");
			Assert.AreEqual(25, sceneSaver.enemyStatusRef.hpMaxOg, "Enemy base max HP asset value.");
			Assert.IsNotNull(sceneSaver.sessionNumber, "DeckSaver.sessionNumber must be wired.");
			Assert.AreEqual(10, sceneSaver.defaultEnemyDeckPool.Count, "Expected 10 session pool entries.");
			foreach (var entry in sceneSaver.defaultEnemyDeckPool)
			{
				Assert.IsNotNull(entry);
				Assert.IsNotNull(entry.decks);
				Assert.Greater(entry.decks.Count, 0, "Pool entry must offer at least one DeckSO.");
				foreach (var deck in entry.decks)
				{
					Assert.IsNotNull(deck);
					Assert.IsNotNull(deck.deck);
					Assert.Greater(deck.deck.Count, 0, "Default pool DeckSO must not be empty.");
				}
			}

			Assert.AreEqual(2, sceneShop.hpMaxGrowthPerStep, "Scene ShopManager hpMaxGrowthPerStep.");
			Assert.AreEqual(1, sceneShop.sessionsPerHpMaxStep, "Scene ShopManager sessionsPerHpMaxStep.");
		});
	}

	[Test]
	public void DefaultPool_RealProductionDecks_ScaleHpMaxWithSession()
	{
		WithSceneWiring((sceneSaver, sceneShop) =>
		{
			_shop.hpMaxGrowthPerStep = sceneShop.hpMaxGrowthPerStep;
			_shop.sessionsPerHpMaxStep = sceneShop.sessionsPerHpMaxStep;
			_saver.defaultEnemyDeckPool = new List<DeckSaver.EnemyDeckPoolEntry>(sceneSaver.defaultEnemyDeckPool);

			int[] sessions = { 0, 1, 3, 5, 9, 10, 12 };
			foreach (int session in sessions)
			{
				_sessionNumber.value = session;
				_saver.PopulateEnemyDeckBySessionNumber();

				int expectedPoolIndex = Mathf.Min(session, sceneSaver.defaultEnemyDeckPool.Count - 1);
				Assert.Greater(_enemyDeck.deck.Count, 0, "Session " + session + " must populate a non-empty default deck.");
				Assert.AreEqual(
					expectedPoolIndex + 2,
					_enemyDeck.deck.Count,
					"Session " + session + " must draw from pool index " + expectedPoolIndex + " (clamped past the last pool).");

				Assert.AreEqual(
					25 + 2 * session,
					_enemyStatus.hpMax,
					"Default enemy hpMax must follow baseline session growth at session " + session + " (current pools have 0 HP-passive bonus).");
				Assert.AreEqual(_enemyStatus.hpMax, _enemyStatus.hp, "Enemy enters combat at full HP.");
			}
		});
	}

	[Test]
	public void DefaultPool_RepeatedPopulateSameSession_DoesNotStackOrLeakPreviousHp()
	{
		var card = CreateCardPrefab("plain_zombie");
		var poolDeck = CreateDeckSo(card, card);
		_saver.defaultEnemyDeckPool = new List<DeckSaver.EnemyDeckPoolEntry>
		{
			new DeckSaver.EnemyDeckPoolEntry { decks = new List<DeckSO> { poolDeck } }
		};
		_sessionNumber.value = 4;

		// Simulate hpMax left over from a previous high-HP ghost combat.
		_enemyStatus.hpMax = 99;
		_enemyStatus.hp = 99;

		_saver.PopulateEnemyDeckBySessionNumber();
		Assert.AreEqual(33, _enemyStatus.hpMax);

		_saver.PopulateEnemyDeckBySessionNumber();
		Assert.AreEqual(33, _enemyStatus.hpMax, "Second populate for the same battle must not add growth twice.");
		Assert.AreEqual(33, _enemyStatus.hp);
		Assert.AreEqual(2, _enemyDeck.deck.Count, "Deck must be replaced, not appended.");
	}

	[Test]
	public void DefaultPool_AddsDeckHpPassives_OnlyWhenPassive()
	{
		var hpPassive = CreateCardPrefab("hp_passive", true, EnumStorage.UtilityKind.HpMax, 6);
		var nonPassiveUtility = CreateCardPrefab("hp_nonpassive", false, EnumStorage.UtilityKind.HpMax, 50);
		var poolDeck = CreateDeckSo(hpPassive, nonPassiveUtility);
		_saver.defaultEnemyDeckPool = new List<DeckSaver.EnemyDeckPoolEntry>
		{
			new DeckSaver.EnemyDeckPoolEntry { decks = new List<DeckSO> { poolDeck } }
		};
		_sessionNumber.value = 2;

		_saver.PopulateEnemyDeckBySessionNumber();

		Assert.AreEqual(35, _enemyStatus.hpMax, "Expected 25 base + 2*2 session growth + 6 passive HP; non-passive utilityValue ignored.");
		Assert.AreEqual(35, _enemyStatus.hp);
	}

	[Test]
	public void DefaultPool_UsesShopManagerGrowthConfig_AndIgnoresPlayerLiveHp()
	{
		_shop.hpMaxGrowthPerStep = 5;
		_shop.sessionsPerHpMaxStep = 2;
		// Player may have bought HP meters / meta HP; default enemy must never mirror player's live hpMax.
		_saver.playerStatusRef.hpMax = 999;
		_saver.playerStatusRef.hp = 999;

		_saver.defaultEnemyDeckPool = new List<DeckSaver.EnemyDeckPoolEntry>
		{
			new DeckSaver.EnemyDeckPoolEntry { decks = new List<DeckSO> { CreateDeckSo(CreateCardPrefab("plain")) } }
		};

		_sessionNumber.value = 4;
		_saver.PopulateEnemyDeckBySessionNumber();
		Assert.AreEqual(35, _enemyStatus.hpMax, "session 4 with 5 growth per 2 sessions -> +5.");

		_sessionNumber.value = 5;
		_saver.PopulateEnemyDeckBySessionNumber();
		Assert.AreEqual(35, _enemyStatus.hpMax, "session 5 is still inside the second 2-session interval.");
	}

	[Test]
	public void DebugEnemyDeck_UsesSessionGrowthFormula()
	{
		var debugCard = CreateCardPrefab("debug_card");
		_saver.useDebugEnemyDeck = true;
		_saver.debugEnemyDeck = CreateDeckSo(debugCard, debugCard);
		_saver.defaultEnemyDeckPool = new List<DeckSaver.EnemyDeckPoolEntry>
		{
			new DeckSaver.EnemyDeckPoolEntry { decks = new List<DeckSO> { CreateDeckSo(CreateCardPrefab("pool_card")) } }
		};
		_sessionNumber.value = 3;
		_enemyStatus.hpMax = 88;
		_enemyStatus.hp = 88;

		_saver.PopulateEnemyDeckBySessionNumber();

		Assert.AreEqual(31, _enemyStatus.hpMax, "Debug enemy should follow 25 base + 2*3 session growth, not a leftover hpMax or bonus table.");
		Assert.AreEqual(31, _enemyStatus.hp);
		Assert.AreEqual(2, _enemyDeck.deck.Count);
		Assert.AreEqual(debugCard, _enemyDeck.deck[0], "Debug branch must still populate debugEnemyDeck cards.");
	}

	[Test]
	public void OnlyGhostEnemyDeck_WithoutGhost_ClearsDeckAndKeepsBaseHp()
	{
		_saver.onlyGhostEnemyDeck = true;
		_enemyDeck.deck.Add(CreateCardPrefab("stale_card"));
		_sessionNumber.value = 5;

		_saver.PopulateEnemyDeckBySessionNumber();

		Assert.AreEqual(0, _enemyDeck.deck.Count, "Ghost-only mode with no ghost must clear the stale enemy deck.");
		Assert.AreEqual(25, _enemyStatus.hpMax, "Empty ghost-only combat keeps base hpMaxOg.");
		Assert.AreEqual(25, _enemyStatus.hp);
	}

	[Test]
	public void Ghost_TrustsCandidateHpMax_WithoutLegacyTableOrPassiveDoubleCount()
	{
		var ghostCard = CreateCardPrefab("SYSTEM_INCREASE_HP_MAX", true, EnumStorage.UtilityKind.HpMax, 50);
		var shopPool = CreateDeckSo(ghostCard);
		_saver.shopPoolRef = shopPool;

		// Pre-fix guard: populate the legacy serialized table via SerializedObject so the pre-fix
		// run fails red on the ghost branch (+3 table bonus), while post-fix deletion leaves prop null.
		var so = new SerializedObject(_saver);
		var legacyProp = so.FindProperty("enemyDeckHpBonuses");
		if (legacyProp != null && legacyProp.isArray)
		{
			legacyProp.arraySize = 1;
			var element = legacyProp.GetArrayElementAtIndex(0);
			element.FindPropertyRelative("cardTypeID").stringValue = "SYSTEM_INCREASE_HP_MAX";
			element.FindPropertyRelative("hpBonusPerCard").intValue = 3;
			so.ApplyModifiedPropertiesWithoutUndo();
		}

		_sessionNumber.value = 3;
		OpponentDeckCache.InjectForTests(new OpponentDeckEntry
		{
			deckId = 501,
			sessionNum = 3,
			username = "ghost_hp",
			cardTypeIDs = new List<string> { "SYSTEM_INCREASE_HP_MAX" },
			hpMax = 40
		});

		_saver.PopulateEnemyDeckBySessionNumber();
		Assert.AreEqual(1, _enemyDeck.deck.Count, "Positive control: ghost branch must inject candidate cards.");
		Assert.AreEqual(ghostCard, _enemyDeck.deck[0], "Positive control: deck must come from the injected ghost.");
		Assert.IsNotNull(OpponentDeckCache.Current, "Positive control: Current opponent must be stashed on the ghost branch.");
		Assert.AreEqual(40, _enemyStatus.hpMax, "Ghost hpMax must equal candidate.hpMax exactly (no card-count HP bonus).");
		Assert.AreEqual(40, _enemyStatus.hp);

		// Leg-2 repeat populate refills from Current; must still match candidate.hpMax.
		_saver.PopulateEnemyDeckBySessionNumber();
		Assert.AreEqual(1, _enemyDeck.deck.Count, "Current-refill positive control: still ghost-populated.");
		Assert.AreEqual(40, _enemyStatus.hpMax, "Current-refill must also preserve candidate.hpMax without stacking bonuses.");
		Assert.AreEqual(40, _enemyStatus.hp);
	}

	[Test]
	public void Ghost_WithNonPositiveHpMax_FallsBackToEnemyHpMaxOg()
	{
		var wolfCard = CreateCardPrefab("wolf");
		_saver.shopPoolRef = CreateDeckSo(wolfCard);
		_enemyStatus.hpMaxOg = 25;

		int index = 0;
		foreach (int badHpMax in new[] { 0, -5 })
		{
			OpponentDeckCache.ResetCacheForTests();
			_sessionNumber.value = 3;
			OpponentDeckCache.InjectForTests(new OpponentDeckEntry
			{
				deckId = 600 + index,
				sessionNum = 3,
				username = "ghost_bad_hp",
				cardTypeIDs = new List<string> { "wolf" },
				hpMax = badHpMax
			});
			index++;

			_saver.PopulateEnemyDeckBySessionNumber();

			Assert.AreEqual(1, _enemyDeck.deck.Count, "Positive control: ghost branch must inject candidate cards.");
			Assert.AreEqual(wolfCard, _enemyDeck.deck[0]);
			Assert.IsNotNull(OpponentDeckCache.Current, "Positive control: ghost branch must run rather than default fallback.");
			Assert.AreEqual(25, _enemyStatus.hpMax, "Invalid candidate.hpMax (" + badHpMax + ") must fall back to enemy hpMaxOg, not a hardcoded 20.");
			Assert.AreEqual(25, _enemyStatus.hp);
		}
	}

	private static void WithSceneWiring(Action<DeckSaver, ShopManager> reader)
	{
		var scene = EditorSceneManager.GetSceneByPath(GameScenePath);
		bool openedByTest = false;
		if (!scene.IsValid() || !scene.isLoaded)
		{
			scene = EditorSceneManager.OpenScene(GameScenePath, OpenSceneMode.Additive);
			openedByTest = true;
		}

		try
		{
			DeckSaver ds = null;
			ShopManager sm = null;
			foreach (var root in scene.GetRootGameObjects())
			{
				foreach (var c in root.GetComponentsInChildren<DeckSaver>(true))
				{
					if (ds == null) ds = c;
				}
				foreach (var c in root.GetComponentsInChildren<ShopManager>(true))
				{
					if (sm == null) sm = c;
				}
			}

			Assert.IsNotNull(ds, "GameScene must contain a DeckSaver component.");
			Assert.IsNotNull(sm, "GameScene must contain a ShopManager component.");
			reader(ds, sm);
		}
		finally
		{
			if (openedByTest && scene.IsValid() && scene.isLoaded)
			{
				EditorSceneManager.CloseScene(scene, true);
			}
		}
	}

	private T Track<T>(T obj) where T : UnityEngine.Object
	{
		_toDestroy.Add(obj);
		return obj;
	}

	private T CreateTracked<T>() where T : ScriptableObject
	{
		return Track(ScriptableObject.CreateInstance<T>());
	}

	private IntSO CreateIntSo(int value)
	{
		var so = CreateTracked<IntSO>();
		so.resetOnStart = false;
		so.value = value;
		so.valueOg = value;
		return so;
	}

	private PlayerStatusSO CreateStatus(int hpMaxOg)
	{
		var so = CreateTracked<PlayerStatusSO>();
		so.hpOg = hpMaxOg;
		so.hpMaxOg = hpMaxOg;
		so.shieldOg = 0;
		so.ResetHpMax();
		so.ResetToDefault();
		return so;
	}

	private DeckSO CreateDeckSo(params GameObject[] cards)
	{
		var so = CreateTracked<DeckSO>();
		so.resetOnStart = false;
		so.deck = new List<GameObject>();
		if (cards != null)
		{
			so.deck.AddRange(cards);
		}
		return so;
	}

	private GameObject CreateCardPrefab(
		string cardTypeId,
		bool isPassive = false,
		EnumStorage.UtilityKind utilityKind = EnumStorage.UtilityKind.None,
		int utilityValue = 0)
	{
		var go = Track(new GameObject("Card_" + cardTypeId));
		var script = go.AddComponent<CardScript>();
		script.cardTypeID = cardTypeId;
		script.isPassive = isPassive;
		script.utilityKind = utilityKind;
		script.utilityValue = utilityValue;
		return go;
	}
}
