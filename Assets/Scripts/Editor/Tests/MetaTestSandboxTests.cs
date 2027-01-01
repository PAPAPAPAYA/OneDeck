using System;
using System.Collections.Generic;
using System.IO;
using DefaultNamespace.Managers;
using NUnit.Framework;
using UnityEngine;

public class MetaTestSandboxTests
{
	private MetaConfigSO _cfg;
	private string _tempDir;

	[SetUp]
	public void SetUp()
	{
		MetaTestSandbox.Restore();
		_tempDir = Path.Combine(Path.GetTempPath(), "onedeck_sandbox_tests_" + Guid.NewGuid().ToString("N"));
		Directory.CreateDirectory(_tempDir);
		MetaProgressStore.OverrideFilePathForTests = Path.Combine(_tempDir, "meta_progress.json");
		MetaProgressStore.ResetForTests();
		CompendiumUnlockNotice.ClearForTests();
		_cfg = ScriptableObject.CreateInstance<MetaConfigSO>();
	}

	[TearDown]
	public void TearDown()
	{
		MetaTestSandbox.Restore();
		MetaProgressStore.OverrideFilePathForTests = null;
		MetaProgressStore.ResetForTests();
		CompendiumUnlockNotice.ClearForTests();
		if (!string.IsNullOrEmpty(_tempDir) && Directory.Exists(_tempDir)) Directory.Delete(_tempDir, true);
		if (_cfg != null) UnityEngine.Object.DestroyImmediate(_cfg);
	}

	private static List<MetaCardRef> Pool()
	{
		return new List<MetaCardRef>
		{
			new MetaCardRef { TypeID = "C1", Rarity = EnumStorage.Rarity.Common },
			new MetaCardRef { TypeID = "U1", Rarity = EnumStorage.Rarity.Uncommon },
			new MetaCardRef { TypeID = "R1", Rarity = EnumStorage.Rarity.Rare },
		};
	}

	[Test]
	public void CreateProfile_Fresh_IsEmpty()
	{
		MetaProgress p = MetaTestSandbox.CreateProfile(MetaTestProfile.Fresh, Pool(), _cfg);
		Assert.AreEqual(0, p.owned.Count);
		Assert.AreEqual(0, p.metaTiers.Count);
		Assert.AreEqual(0f, p.careerXp);
		Assert.AreEqual(0, p.picksGranted);
		Assert.AreEqual(0, p.fixedUnlocks.Count, "Fresh owns no fixed unlocks");
		Assert.AreEqual(0, p.concludedRuns);
	}

	[Test]
	public void CreateProfile_AllCards_OwnsTheWholePool_ButQueuesOnlyNonCommons()
	{
		var pool = Pool();
		pool.Add(pool[1]);
		pool.Add(null);
		var queued = new List<string>();
		MetaProgress p = MetaTestSandbox.CreateProfile(MetaTestProfile.AllCards, pool, _cfg, queued);

		CollectionAssert.AreEquivalent(new[] { "C1", "U1", "R1" }, p.owned);
		CollectionAssert.AreEquivalent(new[] { "U1", "R1" }, queued);
		Assert.AreEqual(0, p.metaTiers.Count);
	}

	[Test]
	public void CreateProfile_AllTiers_ReadsPositiveCapsFromConfig()
	{
		_cfg.roster = new[]
		{
			new MetaRosterEntry { id = "hp", cap = 3 },
			new MetaRosterEntry { id = "funds", cap = 2 },
			new MetaRosterEntry { id = "income", cap = 0 },
			new MetaRosterEntry { id = "", cap = 5 },
			new MetaRosterEntry { id = "sreroll", cap = 1 },
			null,
		};
		MetaProgress p = MetaTestSandbox.CreateProfile(MetaTestProfile.AllTiers, Pool(), _cfg);

		Assert.AreEqual(3, p.MetaTier("hp"));
		Assert.AreEqual(2, p.MetaTier("funds"));
		Assert.AreEqual(0, p.MetaTier("income"));
		Assert.AreEqual(1, p.MetaTier("sreroll"));
		Assert.AreEqual(0, p.MetaTier("xp"));
		Assert.AreEqual(0, p.owned.Count);
	}

	[Test]
	public void CreateProfile_Combined_GrantsCardsAndAllTiers()
	{
		var queued = new List<string>();
		MetaProgress p = MetaTestSandbox.CreateProfile(MetaTestProfile.AllCardsAndTiers, Pool(), _cfg, queued);

		Assert.AreEqual(3, p.owned.Count);
		Assert.AreEqual(2, queued.Count);
		Assert.AreEqual(3, p.MetaTier("hp"));
		Assert.AreEqual(2, p.MetaTier("xp"));
		Assert.AreEqual(1, p.MetaTier("sreroll"));
	}

	[Test]
	public void CreateProfile_UnknownValue_Throws()
	{
		Assert.Throws<System.ArgumentOutOfRangeException>(
			() => MetaTestSandbox.CreateProfile((MetaTestProfile)99, Pool(), _cfg));
	}

	[Test]
	public void TryApply_InstallsDisabledCloneAndRedirectsAllMirrors()
	{
		ServerConfig original = ServerConfig.Active;
		bool originalEnabled = original != null && original.enabled;
		bool originalCommits = original != null && original.uploadMetaCommits;
		bool originalFetch = original != null && original.fetchOpponentDecks;
		string oldMeta = MetaProgressStore.OverrideFilePathForTests;
		string oldOutbox = UploadOutbox.OverrideFilePathForTests;

		Assert.IsTrue(MetaTestSandbox.TryApply(MetaTestProfile.AllCardsAndTiers, false, Pool(), _cfg));

		string temp = MetaTestSandbox.SandboxDirectory;
		Assert.IsTrue(MetaTestSandbox.Active);
		Assert.IsTrue(MetaTestSandbox.BlocksServerTraffic);
		Assert.AreEqual(MetaTestProfile.AllCardsAndTiers, MetaTestSandbox.ActiveProfile);
		Assert.IsNotNull(temp);
		Assert.IsTrue(Directory.Exists(temp));
		Assert.AreNotSame(original, ServerConfig.Active);
		Assert.IsFalse(ServerConfig.Active.enabled);
		Assert.IsFalse(ServerConfig.Active.uploadMetaCommits);
		Assert.IsFalse(ServerConfig.Active.fetchOpponentDecks);
		if (original != null)
		{
			Assert.AreEqual(originalEnabled, original.enabled);
			Assert.AreEqual(originalCommits, original.uploadMetaCommits);
			Assert.AreEqual(originalFetch, original.fetchOpponentDecks);
		}
		Assert.IsTrue(MetaProgressStore.OverrideFilePathForTests.StartsWith(temp));
		Assert.IsTrue(RunRecorder.OverrideDirectoryForTests == temp);
		Assert.IsTrue(OpponentDeckCache.OverrideDirectoryForTests == temp);
		Assert.IsTrue(UploadOutbox.OverrideFilePathForTests.StartsWith(temp));
		Assert.IsTrue(File.Exists(MetaProgressStore.OverrideFilePathForTests));
		Assert.AreEqual(3, MetaProgressStore.Current.owned.Count);
		Assert.AreEqual(3, MetaProgressStore.Current.MetaTier("hp"));
		Assert.AreEqual(0, CompendiumUnlockNotice.PendingCount);

		MetaTestSandbox.Restore();
		Assert.IsFalse(MetaTestSandbox.Active);
		Assert.IsFalse(MetaTestSandbox.BlocksServerTraffic);
		Assert.AreEqual(MetaTestProfile.Off, MetaTestSandbox.ActiveProfile);
		Assert.AreSame(original, ServerConfig.Active);
		Assert.AreEqual(oldMeta, MetaProgressStore.OverrideFilePathForTests);
		Assert.AreEqual(oldOutbox, UploadOutbox.OverrideFilePathForTests);
		Assert.IsFalse(Directory.Exists(temp));
	}

	[Test]
	public void TryApply_QueueUnlockReveals_QueuesOnlyGrantedNonCommons()
	{
		Assert.IsTrue(MetaTestSandbox.TryApply(MetaTestProfile.AllCards, true, Pool(), _cfg));
		Assert.AreEqual(2, CompendiumUnlockNotice.PendingCount);
		Assert.IsTrue(CompendiumUnlockNotice.IsPending("U1"));
		Assert.IsTrue(CompendiumUnlockNotice.IsPending("R1"));
		Assert.IsFalse(CompendiumUnlockNotice.IsPending("C1"));
	}

	[Test]
	public void TryApply_Fresh_ClearsPreviousProfileAndOverwritesSandboxMirror()
	{
		Assert.IsTrue(MetaTestSandbox.TryApply(MetaTestProfile.AllCardsAndTiers, true, Pool(), _cfg));
		string temp = MetaTestSandbox.SandboxDirectory;
		string mirrorPath = MetaProgressStore.OverrideFilePathForTests;
		MetaProgressStore.Current.careerXp = 99f;
		MetaProgressStore.Current.picksGranted = 7;
		MetaProgressStore.Current.fixedUnlocks.Add(MetaFixedUnlockCatalog.GoldPackId);
		MetaProgressStore.PendingSettlement = new MetaSettleSession();
		Assert.AreEqual(2, CompendiumUnlockNotice.PendingCount);

		Assert.IsTrue(MetaTestSandbox.TryApply(MetaTestProfile.Fresh, true, Pool(), _cfg));

		Assert.AreEqual(temp, MetaTestSandbox.SandboxDirectory);
		Assert.AreEqual(MetaTestProfile.Fresh, MetaTestSandbox.ActiveProfile);
		Assert.AreEqual(0, MetaProgressStore.Current.owned.Count);
		Assert.AreEqual(0, MetaProgressStore.Current.metaTiers.Count);
		Assert.AreEqual(0f, MetaProgressStore.Current.careerXp);
		Assert.AreEqual(0, MetaProgressStore.Current.picksGranted);
		Assert.AreEqual(0, MetaProgressStore.Current.fixedUnlocks.Count, "Fresh clears fixedUnlocks");
		Assert.IsNull(MetaProgressStore.PendingSettlement);
		Assert.AreEqual(0, CompendiumUnlockNotice.PendingCount);

		// Re-reading the temp mirror must show Fresh, not the previous preset that Save wrote.
		MetaProgressStore.OverrideFilePathForTests = mirrorPath;
		Assert.AreEqual(0, MetaProgressStore.Current.owned.Count);
		Assert.AreEqual(0, MetaProgressStore.Current.metaTiers.Count);
	}

	[Test]
	public void TryApply_MissingRequiredDependency_FailsWithoutInstalling()
	{
		ServerConfig original = ServerConfig.Active;
		Assert.IsFalse(MetaTestSandbox.TryApply(MetaTestProfile.AllCards, false,
			new List<MetaCardRef>(), _cfg));
		Assert.IsFalse(MetaTestSandbox.Active);
		Assert.AreSame(original, ServerConfig.Active);
		Assert.IsFalse(MetaTestSandbox.TryApply(MetaTestProfile.AllTiers, false, Pool(), null));
		Assert.IsFalse(MetaTestSandbox.Active);
		Assert.AreSame(original, ServerConfig.Active);
	}

	[Test]
	public void FetchAndMerge_WhileSandboxActive_CompletesWithoutNetwork()
	{
		Assert.IsTrue(MetaTestSandbox.TryApply(MetaTestProfile.Fresh, false, Pool(), _cfg));
		int calls = 0;
		MetaProgress result = new MetaProgress();
		MetaStateClient.FetchAndMerge(progress => { calls++; result = progress; });
		Assert.AreEqual(1, calls);
		Assert.IsNull(result);
	}

	[Test]
	public void TryApply_Fresh_ResetsInheritedConcludedRuns_AndRestoreReturnsOriginal()
	{
		IntSO concluded = ScriptableObject.CreateInstance<IntSO>();
		try
		{
			concluded.valueOg = 8;
			concluded.value = 8;
			concluded.resetOnStart = false;

			Assert.IsTrue(MetaTestSandbox.TryApply(MetaTestProfile.Fresh, false, null, null, null, concluded));

			Assert.AreEqual(0, concluded.value, "Fresh starts at G0 so rung presentation restarts cleanly");
			Assert.AreEqual(0, MetaProgressStore.Current.fixedUnlocks.Count, "Fresh fixedUnlocks is empty so slot grants stay 0");
			MetaTestSandbox.Restore();
			Assert.AreEqual(8, concluded.value, "leaving the sandbox returns the editor's real counter");
		}
		finally
		{
			MetaTestSandbox.Restore();
			UnityEngine.Object.DestroyImmediate(concluded);
		}
	}

	[Test]
	public void TryApply_NonFreshProfiles_LeaveConcludedRunsToTheNormalFlow()
	{
		IntSO concluded = ScriptableObject.CreateInstance<IntSO>();
		try
		{
			concluded.valueOg = 8;
			concluded.value = 8;

			Assert.IsTrue(MetaTestSandbox.TryApply(MetaTestProfile.AllCards, false, Pool(), _cfg, null, concluded));
			Assert.AreEqual(8, concluded.value, "AllCards keeps the editor's run history");
			concluded.value = 12;
			MetaTestSandbox.Restore();
			Assert.AreEqual(8, concluded.value, "Restore rolls back G changes made inside the sandbox");

			Assert.IsTrue(MetaTestSandbox.TryApply(MetaTestProfile.AllTiers, false, Pool(), _cfg, null, concluded));
			Assert.AreEqual(8, concluded.value, "AllTiers also keeps the editor's run history");
			MetaTestSandbox.Restore();
			Assert.AreEqual(8, concluded.value);
		}
		finally
		{
			MetaTestSandbox.Restore();
			UnityEngine.Object.DestroyImmediate(concluded);
		}
	}

	[Test]
	public void TryApply_Fresh_RepeatedApply_KeepsTheOriginalCounterForRestore()
	{
		IntSO concluded = ScriptableObject.CreateInstance<IntSO>();
		try
		{
			concluded.valueOg = 12;
			concluded.value = 12;

			Assert.IsTrue(MetaTestSandbox.TryApply(MetaTestProfile.Fresh, false, null, null, null, concluded));
			concluded.value = 3;
			Assert.IsTrue(MetaTestSandbox.TryApply(MetaTestProfile.Fresh, false, null, null, null, concluded));
			Assert.AreEqual(0, concluded.value, "re-applying Fresh resets the sandbox counter again");
			concluded.value = 5;

			Assert.IsTrue(MetaTestSandbox.TryApply(MetaTestProfile.AllCards, false, Pool(), _cfg, null, concluded));
			Assert.AreEqual(5, concluded.value, "switching profiles does not replace or reset the counter");
			Assert.IsTrue(MetaTestSandbox.TryApply(MetaTestProfile.Fresh, false, Pool(), _cfg, null, concluded));
			Assert.AreEqual(0, concluded.value);

			MetaTestSandbox.Restore();
			Assert.AreEqual(12, concluded.value, "repeated applies must not overwrite the pre-sandbox snapshot");
		}
		finally
		{
			MetaTestSandbox.Restore();
			UnityEngine.Object.DestroyImmediate(concluded);
		}
	}

	[Test]
	public void Restore_PreservesPreSandboxPendingSettlementOnDisk()
	{
		string prePath = Path.Combine(_tempDir, "meta_progress.json");
		MetaProgressStore.OverrideFilePathForTests = prePath;
		var pending = new MetaSettleSession { OpenId = "end-1-0", BaseOpenId = "end-1-0", Games = 1, PicksGranted = 1, Xp = 1f };
		pending.ActiveSnapshotIds.Add(MetaFixedUnlockCatalog.DirectedPackId);
		MetaProgressStore.PendingSettlement = pending;
		Assert.IsTrue(File.Exists(prePath));

		Assert.IsTrue(MetaTestSandbox.TryApply(MetaTestProfile.Fresh, false, Pool(), _cfg));
		Assert.IsNull(MetaProgressStore.PendingSettlement, "sandbox runs with its own clean pending state");
		MetaTestSandbox.Restore();

		// Reassigning the same path forces a fresh disk read without any setter Save in between.
		MetaProgressStore.OverrideFilePathForTests = prePath;
		Assert.IsNotNull(MetaProgressStore.PendingSettlement, "Restore never wrote a null pendingSettlement into the pre-sandbox file");
		Assert.AreEqual("end-1-0", MetaProgressStore.PendingSettlement.OpenId);
		Assert.Contains(MetaFixedUnlockCatalog.DirectedPackId, MetaProgressStore.PendingSettlement.ActiveSnapshotIds);
	}

	[Test]
	public void Restore_DropsOverridesWhosePreviousDirectoryWasDeleted()
	{
		MetaProgressStore.OverrideFilePathForTests = Path.Combine(_tempDir, "meta_progress.json");
		UploadOutbox.OverrideFilePathForTests = Path.Combine(_tempDir, "outbox.json");
		RunRecorder.OverrideDirectoryForTests = _tempDir;
		OpponentDeckCache.OverrideDirectoryForTests = _tempDir;

		Assert.IsTrue(MetaTestSandbox.TryApply(MetaTestProfile.Fresh, false, Pool(), _cfg));
		// Mirror the nested teardown order: an earlier restore already deleted the directory
		// the captured previous overrides point at.
		Directory.Delete(_tempDir, true);

		MetaTestSandbox.Restore();

		Assert.IsFalse(MetaTestSandbox.Active);
		Assert.IsNull(MetaProgressStore.OverrideFilePathForTests, "a deleted previous dir falls back to null, not the dangling path");
		Assert.IsNull(RunRecorder.OverrideDirectoryForTests, "a deleted previous dir falls back to null, not the dangling path");
		Assert.IsNull(OpponentDeckCache.OverrideDirectoryForTests, "a deleted previous dir falls back to null, not the dangling path");
		Assert.IsNull(UploadOutbox.OverrideFilePathForTests, "a deleted previous dir falls back to null, not the dangling path");
	}

	[Test]
	public void Restore_KeepsPreviousOverridesWhenTheirDirectoriesStillExist()
	{
		string metaPath = Path.Combine(_tempDir, "meta_progress.json");
		string outboxPath = Path.Combine(_tempDir, "outbox.json");
		MetaProgressStore.OverrideFilePathForTests = metaPath;
		UploadOutbox.OverrideFilePathForTests = outboxPath;
		RunRecorder.OverrideDirectoryForTests = _tempDir;
		OpponentDeckCache.OverrideDirectoryForTests = _tempDir;

		Assert.IsTrue(MetaTestSandbox.TryApply(MetaTestProfile.Fresh, false, Pool(), _cfg));
		MetaTestSandbox.Restore();

		Assert.AreEqual(metaPath, MetaProgressStore.OverrideFilePathForTests, "an existing previous dir is restored verbatim");
		Assert.AreEqual(_tempDir, RunRecorder.OverrideDirectoryForTests, "an existing previous dir is restored verbatim");
		Assert.AreEqual(_tempDir, OpponentDeckCache.OverrideDirectoryForTests, "an existing previous dir is restored verbatim");
		Assert.AreEqual(outboxPath, UploadOutbox.OverrideFilePathForTests, "an existing previous dir is restored verbatim");
	}
}
