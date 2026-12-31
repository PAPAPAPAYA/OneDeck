using System.Collections.Generic;
using System.IO;
using DefaultNamespace.Managers;
using NUnit.Framework;
using UnityEngine;

/// <summary>
/// Guaranteed self-pick gift cards on G5/G7 settlement: session-time draw, reroll/resume
/// stability, non-interference with pack rows, autoClaim bypass grant and idempotent flip grant.
/// </summary>
public class SelfPickGiftSettleTests
{
	private MetaConfigSO _cfg;
	private MetaProgress _progress;
	private List<MetaCardRef> _metaPool;
	private readonly List<GameObject> _prefabs = new List<GameObject>();
	private string _tempDir;

	[SetUp]
	public void SetUp()
	{
		_cfg = ScriptableObject.CreateInstance<MetaConfigSO>();
		_cfg.fixedUnlockOfferCap = 64;
		_progress = new MetaProgress();
		_metaPool = new List<MetaCardRef>();
		_tempDir = Path.Combine(Path.GetTempPath(), "onedeck_self_pick_gift_tests_" + System.Guid.NewGuid().ToString("N"));
		Directory.CreateDirectory(_tempDir);
		MetaProgressStore.OverrideFilePathForTests = Path.Combine(_tempDir, "meta_progress.json");
		MetaProgressStore.ResetForTests();
		CompendiumUnlockNotice.ClearForTests();
		ShopSelfPickService.ClearForTests();
		BuildPrefabs();
	}

	[TearDown]
	public void TearDown()
	{
		ShopSelfPickService.ClearForTests();
		MetaProgressStore.OverrideFilePathForTests = null;
		MetaProgressStore.ResetForTests();
		CompendiumUnlockNotice.ClearForTests();
		for (int i = 0; i < _prefabs.Count; i++)
		{
			if (_prefabs[i] != null) Object.DestroyImmediate(_prefabs[i]);
		}
		_prefabs.Clear();
		UnityEngine.Object.DestroyImmediate(_cfg);
		if (!string.IsNullOrEmpty(_tempDir) && Directory.Exists(_tempDir)) Directory.Delete(_tempDir, true);
	}

	private void BuildPrefabs()
	{
		AddPrefab("GAU1", EnumStorage.Rarity.Uncommon, true, EnumStorage.UtilityKind.None);
		AddPrefab("GAU2", EnumStorage.Rarity.Uncommon, true, EnumStorage.UtilityKind.None);
		AddPrefab("GAU3", EnumStorage.Rarity.Uncommon, true, EnumStorage.UtilityKind.None);
		AddPrefab("GAR1", EnumStorage.Rarity.Rare, true, EnumStorage.UtilityKind.None);
		AddPrefab("GBU1", EnumStorage.Rarity.Uncommon, true, EnumStorage.UtilityKind.HpMax);
		AddPrefab("GBU2", EnumStorage.Rarity.Uncommon, true, EnumStorage.UtilityKind.Income);
		AddPrefab("GBR1", EnumStorage.Rarity.Rare, true, EnumStorage.UtilityKind.RaritySlotR);
		AddPrefab("GCU1", EnumStorage.Rarity.Uncommon, false, EnumStorage.UtilityKind.None);
	}

	private void AddPrefab(string id, EnumStorage.Rarity rarity, bool passive, EnumStorage.UtilityKind kind)
	{
		GameObject go = new GameObject(id);
		CardScript script = go.AddComponent<CardScript>();
		script.cardTypeID = id;
		script.rarity = rarity;
		script.isPassive = passive;
		script.utilityKind = kind;
		_prefabs.Add(go);
		_metaPool.Add(new MetaCardRef
		{
			TypeID = id,
			Rarity = rarity,
			Tags = new[] { EnumStorage.Tag.Passive },
			IsCombat = true,
			IsUtility = !script.occupiesDeckSlot
		});
	}

	// Catalog ids strictly before the G5 / G7 / G9 entries, so Due(games) reaches the new entry.
	private static string[] EarlierThanG5()
	{
		return new[]
		{
			MetaFixedUnlockCatalog.DirectedPackId, MetaFixedUnlockCatalog.GoldPackId,
			MetaFixedUnlockCatalog.SlotG4Id, MetaFixedUnlockCatalog.CeilingG4Id,
			MetaFixedUnlockCatalog.RunShapeG4Id
		};
	}

	private static string[] EarlierThanG7()
	{
		var list = new List<string>(EarlierThanG5()) { MetaFixedUnlockCatalog.SelfPickDeckG5Id, MetaFixedUnlockCatalog.CeilingG6Id };
		return list.ToArray();
	}

	private static string[] EarlierThanG9()
	{
		var list = new List<string>(EarlierThanG7())
		{
			MetaFixedUnlockCatalog.SelfPickUpgradeG7Id, MetaFixedUnlockCatalog.SlotG8Id,
			MetaFixedUnlockCatalog.RowWidthId, MetaFixedUnlockCatalog.RunShapeG8Id
		};
		return list.ToArray();
	}

	[Test]
	public void BeginSession_G5_DrawsUnownedDeckGift_KeptOutOfFixedUnlocksAndPicks()
	{
		MetaSettleSession session = MetaSettleService.BeginSession(_progress, _metaPool, _cfg, 5,
			new System.Random(11), 0, 1, 0f, _prefabs);
		Assert.That(session.FixedUnlockIds, Does.Contain(MetaFixedUnlockCatalog.SelfPickDeckG5Id));
		Assert.That(new[] { "GAU1", "GAU2", "GAU3" }, Does.Contain(session.SelfPickDeckGiftId));
		Assert.IsTrue(string.IsNullOrEmpty(session.SelfPickUpgradeGiftId));
		Assert.IsFalse(session.FixedUnlockIds.Contains(session.SelfPickDeckGiftId));
		Assert.IsFalse(_progress.owned.Contains(session.SelfPickDeckGiftId));
		for (int i = 0; i < session.Picks.Count; i++)
		{
			for (int j = 0; j < session.Picks[i].Row.Count; j++)
			{
				Assert.That(session.Picks[i].Row[j].MetaIds, Has.None.EqualTo(session.SelfPickDeckGiftId));
			}
		}
	}

	[Test]
	public void BeginSession_G7_DrawsUpgradeGift_AndG9NeverGifts()
	{
		AddFixed(_progress, EarlierThanG7());
		MetaSettleSession g7 = MetaSettleService.BeginSession(_progress, _metaPool, _cfg, 7,
			new System.Random(5), 0, 0, 0f, _prefabs);
		Assert.That(g7.FixedUnlockIds, Does.Contain(MetaFixedUnlockCatalog.SelfPickUpgradeG7Id));
		Assert.That(new[] { "GBU1", "GBU2" }, Does.Contain(g7.SelfPickUpgradeGiftId));
		Assert.IsTrue(string.IsNullOrEmpty(g7.SelfPickDeckGiftId));

		AddFixed(_progress, EarlierThanG9());
		MetaSettleSession g9 = MetaSettleService.BeginSession(_progress, _metaPool, _cfg, 9,
			new System.Random(5), 1, 0, 0f, _prefabs);
		Assert.That(g9.FixedUnlockIds, Does.Contain(MetaFixedUnlockCatalog.SelfPickDeckRangeG9Id));
		Assert.IsTrue(string.IsNullOrEmpty(g9.SelfPickDeckGiftId), "G9 never grants a guaranteed gift");
		Assert.IsTrue(string.IsNullOrEmpty(g9.SelfPickUpgradeGiftId));
	}

	[Test]
	public void GiftDraw_DoesNotDisturbPackRowRng_AndRerollKeepsGiftId()
	{
		var progressA = new MetaProgress();
		var progressB = new MetaProgress();
		MetaSettleSession withGift = MetaSettleService.BeginSession(progressA, _metaPool, _cfg, 5,
			new System.Random(77), 0, 8, 0f, _prefabs);
		MetaSettleSession withoutGift = MetaSettleService.BeginSession(progressB, _metaPool, _cfg, 5,
			new System.Random(77), 0, 8, 0f, null);
		Assert.IsTrue(string.IsNullOrEmpty(withoutGift.SelfPickDeckGiftId));
		Assert.Greater(withGift.Picks.Count, 0, "test needs granted picks to compare rows");
		Assert.AreEqual(withGift.Picks.Count, withoutGift.Picks.Count);
		for (int i = 0; i < withGift.Picks.Count; i++)
		{
			Assert.AreEqual(withoutGift.Picks[i].Row.Count, withGift.Picks[i].Row.Count, "pack row width unchanged");
			for (int j = 0; j < withGift.Picks[i].Row.Count; j++)
			{
				Assert.AreEqual(OfferSignature(withoutGift.Picks[i].Row[j]), OfferSignature(withGift.Picks[i].Row[j]),
					"gift draw must not shift the pack row rng sequence");
			}
		}

		string giftBefore = withGift.SelfPickDeckGiftId;
		// Resuming from persisted meta progress must keep the pre-drawn gift untouched.
		MetaProgressStore.PendingSettlement = withGift;
		MetaProgressStore.Save();
		MetaProgressStore.Load();
		MetaSettleSession resumed = MetaProgressStore.PendingSettlement;
		Assert.IsNotNull(resumed);
		Assert.AreEqual(giftBefore, resumed.SelfPickDeckGiftId, "resumed session keeps the pre-drawn gift");
		Assert.IsFalse(resumed.SelfPickDeckGiftGranted);
		// The settle-reroll path exists only when the G5 settle-reroll feature is present; when it
		// is compiled in, rerolling the current row must not redraw or clear the gift either.
		var reroll = typeof(MetaSettleService).GetMethod("TryRerollCurrentRow", new[]
		{
			typeof(MetaSettleSession), typeof(MetaProgress), typeof(List<MetaCardRef>), typeof(MetaConfigSO), typeof(System.Random)
		});
		var rerollUnlock = typeof(MetaFixedUnlockCatalog).GetField("SettleRerollId");
		if (reroll != null && rerollUnlock != null)
		{
			progressA.fixedUnlocks.Add((string)rerollUnlock.GetValue(null));
			object ok = reroll.Invoke(null, new object[] { withGift, progressA, _metaPool, _cfg, new System.Random(3) });
			Assert.IsTrue(ok is bool && (bool)ok, "reroll probe should succeed when the settle-reroll path is compiled in");
			Assert.AreEqual(giftBefore, withGift.SelfPickDeckGiftId, "reroll must not redraw or clear the gift");
		}
	}

	private static string OfferSignature(MetaOffer offer)
	{
		if (offer == null) return "null";
		return offer.Kind + ":" + offer.DirectedKind + ":" + string.Join(",", offer.MetaIds);
	}

	private MetaSettleSession BuildSessionWithGift(string giftId, string unlockId, out MetaProgress progress)
	{
		progress = new MetaProgress();
		return new MetaSettleSession
		{
			FixedUnlockIds = new List<string> { unlockId },
			SelfPickDeckGiftId = unlockId == MetaFixedUnlockCatalog.SelfPickDeckG5Id ? giftId : null,
			SelfPickUpgradeGiftId = unlockId == MetaFixedUnlockCatalog.SelfPickUpgradeG7Id ? giftId : null
		};
	}

	[Test]
	public void PendingGifts_StayMountedWhileUngrantedEvenAfterTileObtained_ThenClearOnceGrantedOrCommitted()
	{
		MetaSettleSession session = BuildSessionWithGift("GAU1", MetaFixedUnlockCatalog.SelfPickDeckG5Id, out MetaProgress progress);
		List<ShopSelfPickPendingGift> pending = ShopSelfPickService.PendingGifts(session);
		Assert.AreEqual(1, pending.Count);
		Assert.AreEqual("GAU1", pending[0].TypeID);
		Assert.AreEqual(ShopSelfPickTrack.Deck, pending[0].Track);

		// Tile flipped (fixed unlock written) but the gift card not flipped yet: still pending.
		MetaSettleService.MarkFixedUnlockObtained(session, progress, MetaFixedUnlockCatalog.SelfPickDeckG5Id);
		Assert.IsTrue(progress.fixedUnlocks.Contains(MetaFixedUnlockCatalog.SelfPickDeckG5Id));
		Assert.AreEqual(1, ShopSelfPickService.PendingGifts(session).Count);
		Assert.IsFalse(progress.owned.Contains("GAU1"), "gift only enters owned when flipped");

		Assert.IsTrue(ShopSelfPickService.GrantSelfPickGift(session, progress, "GAU1", ShopSelfPickTrack.Deck));
		Assert.IsTrue(progress.owned.Contains("GAU1"));
		Assert.IsTrue(session.SelfPickDeckGiftGranted);
		Assert.AreEqual(0, ShopSelfPickService.PendingGifts(session).Count, "granted gifts never respawn");
		Assert.IsFalse(ShopSelfPickService.GrantSelfPickGift(session, progress, "GAU1", ShopSelfPickTrack.Deck),
			"second flip grant is a no-op");
		Assert.AreEqual(1, CountOwned(progress, "GAU1"));

		MetaSettleSession committed = BuildSessionWithGift("GBU1", MetaFixedUnlockCatalog.SelfPickUpgradeG7Id, out _);
		committed.Committed = true;
		Assert.AreEqual(0, ShopSelfPickService.PendingGifts(committed).Count);
	}

	[Test]
	public void GrantSelfPickGift_AlreadyOwnedByPack_StillMarksGrantedWithoutDuplicate()
	{
		MetaSettleSession session = BuildSessionWithGift("GAU1", MetaFixedUnlockCatalog.SelfPickDeckG5Id, out MetaProgress progress);
		progress.owned.Add("GAU1");
		Assert.IsTrue(ShopSelfPickService.GrantSelfPickGift(session, progress, "GAU1", ShopSelfPickTrack.Deck));
		Assert.IsTrue(session.SelfPickDeckGiftGranted);
		Assert.AreEqual(1, CountOwned(progress, "GAU1"));
		Assert.AreEqual(0, ShopSelfPickService.PendingGifts(session).Count);
	}

	private static int CountOwned(MetaProgress progress, string id)
	{
		return progress.owned.Contains(id) ? 1 : 0;
	}

	[Test]
	public void AutoClaimBypass_G5_G7_GrantUnowedGiftIntoOwned_AndG9DoesNot()
	{
		AddFixed(_progress, EarlierThanG5());
		MetaRunEndResult g5 = MetaSettleService.ApplyRunEnd(_progress, _metaPool, _cfg, 0, 0, 2, 5,
			new System.Random(21), true, 0, _prefabs);
		Assert.That(g5.claimedFixedUnlocks, Does.Contain(MetaFixedUnlockCatalog.SelfPickDeckG5Id));
		Assert.That(_progress.fixedUnlocks, Does.Contain(MetaFixedUnlockCatalog.SelfPickDeckG5Id));
		int g5Gifts = CountOwnedIn(_progress, "GAU1") + CountOwnedIn(_progress, "GAU2") + CountOwnedIn(_progress, "GAU3");
		Assert.AreEqual(1, g5Gifts, "G5 bypass settlement must grant one unowned A-class Uncommon passive");
		Assert.AreEqual(1, g5.claimedCards.Count, "only the gift enters claimedCards at this zero-XP bypass");
		Assert.IsFalse(_progress.owned.Contains("GAR1"), "autoClaim gift never grants a Rare");
		Assert.IsFalse(_progress.fixedUnlocks.Contains("GAU1") || _progress.fixedUnlocks.Contains("GAU2")
			|| _progress.fixedUnlocks.Contains("GAU3"), "gift is never written into fixedUnlocks");

		AddFixed(_progress, EarlierThanG7());
		MetaRunEndResult g7 = MetaSettleService.ApplyRunEnd(_progress, _metaPool, _cfg, 0, 0, 2, 7,
			new System.Random(22), true, 0, _prefabs);
		Assert.That(g7.claimedFixedUnlocks, Does.Contain(MetaFixedUnlockCatalog.SelfPickUpgradeG7Id));
		int g7Gifts = CountOwnedIn(_progress, "GBU1") + CountOwnedIn(_progress, "GBU2");
		Assert.AreEqual(1, g7Gifts, "G7 bypass settlement must grant one unowned B-class Uncommon passive");

		int ownedBeforeG9 = _progress.owned.Count;
		AddFixed(_progress, EarlierThanG9());
		MetaRunEndResult g9 = MetaSettleService.ApplyRunEnd(_progress, _metaPool, _cfg, 0, 0, 2, 9,
			new System.Random(23), true, 0, _prefabs);
		Assert.That(g9.claimedFixedUnlocks, Does.Contain(MetaFixedUnlockCatalog.SelfPickDeckRangeG9Id));
		int ownedAfterG9 = _progress.owned.Count;
		// No A-class U/R or B-class U id unknown before G9 may appear solely from G9's unlock.
		Assert.AreEqual(ownedBeforeG9, ownedAfterG9, "G9 settlement grants no guaranteed gift");
	}

	private static int CountOwnedIn(MetaProgress progress, string id)
	{
		return progress.owned.Contains(id) ? 1 : 0;
	}

	private static void AddFixed(MetaProgress progress, IEnumerable<string> ids)
	{
		foreach (string id in ids)
		{
			progress.fixedUnlocks.Add(id);
		}
	}
}
