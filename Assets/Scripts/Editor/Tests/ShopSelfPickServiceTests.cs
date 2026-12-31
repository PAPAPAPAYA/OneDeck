using System.Collections.Generic;
using System.IO;
using DefaultNamespace.Managers;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Self-pick pure logic: real ShopPoolRef classification, unowned gift draw determinism, the
/// session-0 run state machine, purchase lock and starter-fill target.
/// </summary>
public class ShopSelfPickServiceTests
{
	private const string ShopPoolAssetPath = "Assets/SORefs/ShopRefs/ShopPoolRef.asset";

	private readonly List<GameObject> _created = new List<GameObject>();
	private string _tempDir;

	[SetUp]
	public void SetUp()
	{
		_tempDir = Path.Combine(Path.GetTempPath(), "onedeck_self_pick_tests_" + System.Guid.NewGuid().ToString("N"));
		Directory.CreateDirectory(_tempDir);
		MetaProgressStore.OverrideFilePathForTests = Path.Combine(_tempDir, "meta_progress.json");
		MetaProgressStore.ResetForTests();
		ShopSelfPickService.ClearForTests();
	}

	[TearDown]
	public void TearDown()
	{
		ShopSelfPickService.ClearForTests();
		MetaProgressStore.OverrideFilePathForTests = null;
		MetaProgressStore.ResetForTests();
		for (int i = 0; i < _created.Count; i++)
		{
			if (_created[i] != null) Object.DestroyImmediate(_created[i]);
		}
		_created.Clear();
		if (!string.IsNullOrEmpty(_tempDir) && Directory.Exists(_tempDir)) Directory.Delete(_tempDir, true);
	}

	private GameObject MakeCard(string id, EnumStorage.Rarity rarity, bool passive, EnumStorage.UtilityKind utilityKind)
	{
		GameObject go = new GameObject(id);
		CardScript script = go.AddComponent<CardScript>();
		script.cardTypeID = id;
		script.rarity = rarity;
		script.isPassive = passive;
		script.utilityKind = utilityKind;
		_created.Add(go);
		return go;
	}

	private List<GameObject> MakeSyntheticPool()
	{
		return new List<GameObject>
		{
			MakeCard("AU2", EnumStorage.Rarity.Uncommon, true, EnumStorage.UtilityKind.None),
			MakeCard("AU1", EnumStorage.Rarity.Uncommon, true, EnumStorage.UtilityKind.None),
			MakeCard("AR1", EnumStorage.Rarity.Rare, true, EnumStorage.UtilityKind.None),
			MakeCard("BU1", EnumStorage.Rarity.Uncommon, true, EnumStorage.UtilityKind.HpMax),
			MakeCard("BU2", EnumStorage.Rarity.Uncommon, true, EnumStorage.UtilityKind.Income),
			MakeCard("BR1", EnumStorage.Rarity.Rare, true, EnumStorage.UtilityKind.RaritySlotR),
			MakeCard("CU1", EnumStorage.Rarity.Uncommon, false, EnumStorage.UtilityKind.None)
		};
	}

	[Test]
	public void RealShopPool_ClassifiesDeckAndUpgradePassives()
	{
		DeckSO shopPool = AssetDatabase.LoadAssetAtPath<DeckSO>(ShopPoolAssetPath);
		Assert.IsNotNull(shopPool, "ShopPoolRef asset missing at " + ShopPoolAssetPath);
		List<GameObject> deckUncommon = ShopSelfPickService.CollectPool(shopPool.deck, ShopSelfPickTrack.Deck, false);
		List<GameObject> deckWithRare = ShopSelfPickService.CollectPool(shopPool.deck, ShopSelfPickTrack.Deck, true);
		List<GameObject> upgradeUncommon = ShopSelfPickService.CollectPool(shopPool.deck, ShopSelfPickTrack.Upgrade, false);

		Assert.AreEqual(9, deckUncommon.Count, "A-class Uncommon deck passive pool size");
		Assert.AreEqual(8, deckWithRare.Count - deckUncommon.Count, "A-class Rare deck passive pool size");
		Assert.AreEqual(17, deckWithRare.Count, "A-class U+R deck pool size");
		Assert.AreEqual(10, upgradeUncommon.Count, "B-class Uncommon shop passive pool size");

		for (int i = 0; i < deckWithRare.Count; i++)
		{
			CardScript script = deckWithRare[i].GetComponent<CardScript>();
			Assert.IsTrue(script.occupiesDeckSlot, script.cardTypeID + " must occupy a deck slot");
			Assert.IsFalse(script.IsUtilityPassive, script.cardTypeID + " must not be a utility passive");
		}
		for (int i = 0; i < upgradeUncommon.Count; i++)
		{
			CardScript script = upgradeUncommon[i].GetComponent<CardScript>();
			Assert.IsTrue(script.IsUtilityPassive, script.cardTypeID + " must be a utility passive");
			Assert.IsFalse(script.occupiesDeckSlot, script.cardTypeID + " must not occupy a deck slot");
		}
	}

	[Test]
	public void DrawUnownedGift_OnlyUnownedUncommon_Deterministic_AndNullWhenExhausted()
	{
		List<GameObject> pool = MakeSyntheticPool();
		MetaProgress progress = new MetaProgress();
		string first = ShopSelfPickService.DrawUnownedGift(pool, progress, ShopSelfPickTrack.Deck, new System.Random(1234));
		string second = ShopSelfPickService.DrawUnownedGift(pool, progress, ShopSelfPickTrack.Deck, new System.Random(1234));
		Assert.AreEqual(first, second, "same pool+rng state must draw the same gift id");
		Assert.That(new[] { "AU1", "AU2" }, Does.Contain(first));

		progress.owned.Add("AU1");
		Assert.AreEqual("AU2", ShopSelfPickService.DrawUnownedGift(pool, progress, ShopSelfPickTrack.Deck, new System.Random(7)),
			"owned cards are excluded from the gift pool");

		string upgrade = ShopSelfPickService.DrawUnownedGift(pool, progress, ShopSelfPickTrack.Upgrade, new System.Random(9));
		Assert.That(new[] { "BU1", "BU2" }, Does.Contain(upgrade), "gift never rolls a Rare");

		progress.owned.Add("AU2");
		progress.owned.Add("BU1");
		progress.owned.Add("BU2");
		Assert.IsNull(ShopSelfPickService.DrawUnownedGift(pool, progress, ShopSelfPickTrack.Deck, new System.Random(1)));
		Assert.IsNull(ShopSelfPickService.DrawUnownedGift(pool, progress, ShopSelfPickTrack.Upgrade, new System.Random(1)));
	}

	[Test]
	public void RunState_UnlockDerivation_G9OverridesDeckPoolAndStars_AndSingleCompletion()
	{
		ShopSelfPickRunState g5 = ShopSelfPickRunState.CreateForRun(new[] { MetaFixedUnlockCatalog.SelfPickDeckG5Id });
		Assert.AreEqual(ShopSelfPickTrackState.Pending, g5.DeckState);
		Assert.AreEqual(ShopSelfPickTrackState.Inactive, g5.UpgradeState);
		Assert.IsFalse(g5.DeckIncludesRare);

		ShopSelfPickRunState g7 = ShopSelfPickRunState.CreateForRun(new[] { MetaFixedUnlockCatalog.SelfPickUpgradeG7Id });
		Assert.AreEqual(ShopSelfPickTrackState.Inactive, g7.DeckState);
		Assert.AreEqual(ShopSelfPickTrackState.Pending, g7.UpgradeState);

		ShopSelfPickRunState g9 = ShopSelfPickRunState.CreateForRun(new[]
		{
			MetaFixedUnlockCatalog.SelfPickDeckG5Id, MetaFixedUnlockCatalog.SelfPickDeckRangeG9Id
		});
		Assert.IsTrue(g9.DeckIncludesRare);
		Assert.AreEqual(ShopSelfPickTrackState.Pending, g9.DeckState);

		ShopSelfPickService.OverrideForTests(g9);
		Assert.AreEqual(ShopSelfPickService.DeckRareStarText, ShopSelfPickService.StarTextFor(ShopSelfPickTrack.Deck));
		Assert.AreEqual("✦✦✦", ShopSelfPickService.StarTextFor(ShopSelfPickTrack.Deck));
		Assert.IsTrue(ShopSelfPickService.MarkCompleted(ShopSelfPickTrack.Deck));
		Assert.IsFalse(ShopSelfPickService.MarkCompleted(ShopSelfPickTrack.Deck), "a track completes at most once per run");
		Assert.AreEqual(ShopSelfPickTrackState.Completed, ShopSelfPickService.GetState(ShopSelfPickTrack.Deck));
	}

	[Test]
	public void RunState_SessionPastZero_ExpiresPending_ButKeepsCompleted()
	{
		ShopSelfPickService.OverrideForTests(ShopSelfPickRunState.CreateForRun(new[]
		{
			MetaFixedUnlockCatalog.SelfPickDeckG5Id, MetaFixedUnlockCatalog.SelfPickUpgradeG7Id
		}));
		Assert.IsTrue(ShopSelfPickService.IsSlotPending(ShopSelfPickTrack.Deck));
		ShopSelfPickService.EnsureSynced(0);
		Assert.IsTrue(ShopSelfPickService.IsSlotPending(ShopSelfPickTrack.Deck), "session 0 keeps the slot pending");
		Assert.IsTrue(ShopSelfPickService.MarkCompleted(ShopSelfPickTrack.Upgrade));
		ShopSelfPickService.EnsureSynced(1);
		Assert.AreEqual(ShopSelfPickTrackState.Expired, ShopSelfPickService.GetState(ShopSelfPickTrack.Deck));
		Assert.AreEqual(ShopSelfPickTrackState.Completed, ShopSelfPickService.GetState(ShopSelfPickTrack.Upgrade));
	}

	[Test]
	public void IsBuyOrRerollBlocked_PendingWithSelectablePool_Blocks_AndEmptyPoolDoesNot()
	{
		List<GameObject> pool = MakeSyntheticPool();
		ShopSelfPickService.PoolOverrideForTests = pool;
		ShopSelfPickService.OverrideForTests(ShopSelfPickRunState.CreateForRun(new[] { MetaFixedUnlockCatalog.SelfPickDeckG5Id }));
		ShopSelfPickService.SessionNumOverrideForTests = 0;

		Assert.IsFalse(ShopSelfPickService.IsBuyOrRerollBlocked, "no owned card in the pool: no soft lock");
		MetaProgressStore.Current.owned.Add("AU1");
		Assert.IsTrue(ShopSelfPickService.IsBuyOrRerollBlocked, "pending track with a selectable owned card locks buying/reroll");

		ShopSelfPickService.MarkCompleted(ShopSelfPickTrack.Deck);
		Assert.IsFalse(ShopSelfPickService.IsBuyOrRerollBlocked, "completion unlocks buying/reroll");

		ShopSelfPickService.OverrideForTests(ShopSelfPickRunState.CreateForRun(new[] { MetaFixedUnlockCatalog.SelfPickDeckG5Id }));
		ShopSelfPickService.SessionNumOverrideForTests = 1;
		Assert.IsFalse(ShopSelfPickService.IsBuyOrRerollBlocked);
		Assert.AreEqual(ShopSelfPickTrackState.Expired, ShopSelfPickService.GetState(ShopSelfPickTrack.Deck));
	}

	[Test]
	public void IsBuyOrRerollBlocked_BothTracksPending_RequiresBothResolved()
	{
		List<GameObject> pool = MakeSyntheticPool();
		ShopSelfPickService.PoolOverrideForTests = pool;
		ShopSelfPickService.OverrideForTests(ShopSelfPickRunState.CreateForRun(new[]
		{
			MetaFixedUnlockCatalog.SelfPickDeckG5Id, MetaFixedUnlockCatalog.SelfPickUpgradeG7Id
		}));
		ShopSelfPickService.SessionNumOverrideForTests = 0;
		MetaProgressStore.Current.owned.Add("AU1");
		MetaProgressStore.Current.owned.Add("BU1");
		Assert.IsTrue(ShopSelfPickService.IsBuyOrRerollBlocked);
		ShopSelfPickService.MarkCompleted(ShopSelfPickTrack.Deck);
		Assert.IsTrue(ShopSelfPickService.IsBuyOrRerollBlocked, "the second pending track still holds the lock");
		ShopSelfPickService.MarkCompleted(ShopSelfPickTrack.Upgrade);
		Assert.IsFalse(ShopSelfPickService.IsBuyOrRerollBlocked);
	}

	[Test]
	public void StarterDeckTargetSlots_DeckTrackActiveAlwaysReservesOneSlot()
	{
		ShopSelfPickService.OverrideForTests(ShopSelfPickRunState.CreateForRun(new[] { "unrelated_id" }));
		Assert.AreEqual(8, ShopSelfPickService.StarterDeckTargetSlots(8), "inactive deck track fills the full deck");

		ShopSelfPickService.OverrideForTests(ShopSelfPickRunState.CreateForRun(new[] { MetaFixedUnlockCatalog.SelfPickDeckG5Id }));
		Assert.AreEqual(7, ShopSelfPickService.StarterDeckTargetSlots(8), "pending deck track reserves one slot");
		ShopSelfPickService.MarkCompleted(ShopSelfPickTrack.Deck);
		Assert.AreEqual(7, ShopSelfPickService.StarterDeckTargetSlots(8), "completed never tops the missing ZOMBIE back up");
		ShopSelfPickService.OverrideForTests(ShopSelfPickRunState.CreateForRun(new[] { MetaFixedUnlockCatalog.SelfPickDeckG5Id }));
		ShopSelfPickService.EnsureSynced(2);
		Assert.AreEqual(7, ShopSelfPickService.StarterDeckTargetSlots(8), "expired never tops the missing ZOMBIE back up");
		Assert.AreEqual(0, ShopSelfPickService.StarterDeckTargetSlots(0));
	}
}
