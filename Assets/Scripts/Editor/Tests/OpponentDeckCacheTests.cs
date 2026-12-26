using System;
using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using TestWriteRead;
using UnityEngine;

/// <summary>
/// Batch B EditMode tests (plan §4): opponent-cache take / discard / per-run dedup
/// semantics and the enemy-source telemetry counters. No test touches the network -
/// prefetch paths are exercised only with the master switch off.
/// </summary>
public class OpponentDeckCacheTests
{
	private string tempDir;
	private ServerConfig config;
	private OpponentMatchingConfigSO matchConfig;

	[SetUp]
	public void SetUp()
	{
		tempDir = Path.Combine(Path.GetTempPath(), "onedeck_opp_cache_test_" + Guid.NewGuid().ToString("N"));
		Directory.CreateDirectory(tempDir);
		OpponentDeckCache.OverrideDirectoryForTests = tempDir;
		// Hermetic identity: the ownership-filter tests previously skipped via Assume on a
		// machine without a saved identity, leaving "never serve your own ghost" untested.
		PlayerIdentity.OverrideDirectoryForTests = tempDir;
		File.WriteAllText(Path.Combine(tempDir, "player_identity.json"),
			"{\"playerId\":\"test_player_id\",\"username\":\"TestOwner\"}");
		PlayerIdentity.ResetForTests();
		// Hermeticity: Load() memoizes, so a static cache left over in the editor domain
		// (real ghost decks from a play session, or an aborted prior run) would survive the
		// directory swap and leak into the temp file via InjectForTests/Save.
		OpponentDeckCache.ResetCacheForTests();

		config = ScriptableObject.CreateInstance<ServerConfig>();
		config.enabled = true;
		config.fetchOpponentDecks = true;
		ServerConfig.Active = config;
		matchConfig = ScriptableObject.CreateInstance<OpponentMatchingConfigSO>();
	}

	[TearDown]
	public void TearDown()
	{
		ServerConfig.Active = null;
		OpponentDeckCache.OverrideDirectoryForTests = null;
		OpponentDeckCache.ResetCacheForTests();
		PlayerIdentity.OverrideDirectoryForTests = null;
		PlayerIdentity.ResetForTests();
		if (Directory.Exists(tempDir)) Directory.Delete(tempDir, true);
		if (config != null) UnityEngine.Object.DestroyImmediate(config);
		if (matchConfig != null) UnityEngine.Object.DestroyImmediate(matchConfig);
	}

	private static OpponentDeckEntry MakeDeck(int deckId, int sessionNum, string username = null,
		List<string> cards = null)
	{
		return new OpponentDeckEntry
		{
			deckId = deckId,
			sessionNum = sessionNum,
			username = username ?? ("ghost" + deckId),
			cardTypeIDs = cards ?? new List<string> { "wolf", "shrine" },
			hpMax = 25
		};
	}

	/// <summary>Wipes both the in-memory and the on-disk cache for a fresh round.</summary>
	private void ResetCacheDisk()
	{
		OpponentDeckCache.ResetCacheForTests();
		string cacheFile = Path.Combine(tempDir, "opponent_cache.json");
		if (File.Exists(cacheFile)) File.Delete(cacheFile);
	}

	[Test]
	public void TakeCandidate_SessionMatch_MarksUsedWithinRun()
	{
		OpponentDeckCache.InjectForTests(MakeDeck(1, 3));
		OpponentDeckCache.InjectForTests(MakeDeck(2, 3));

		// Selection is randomized, so only dedup is asserted order-independently:
		// two takes drain both candidates in any order, the third finds nothing.
		int first = OpponentDeckCache.TakeCandidate(3).deckId;
		int second = OpponentDeckCache.TakeCandidate(3).deckId;
		CollectionAssert.AreEquivalent(new[] { 1, 2 }, new[] { first, second });
		Assert.IsNull(OpponentDeckCache.TakeCandidate(3));
	}

	[Test]
	public void TakeCandidate_SessionMiss_ReturnsNull()
	{
		OpponentDeckCache.InjectForTests(MakeDeck(1, 2));
		Assert.IsNull(OpponentDeckCache.TakeCandidate(3));
	}

	[Test]
	public void TakeCandidate_RandomizesAmongSameSessionCandidates()
	{
		// Fixed seed keeps the run deterministic; across 40 fresh rounds the take must
		// land on a non-insertion-first slot at least once ((1/4)^40 odds against all-first).
		var randomState = UnityEngine.Random.state;
		UnityEngine.Random.InitState(20260913);
		try
		{
			bool hitNonFirst = false;
			for (int round = 0; round < 40 && !hitNonFirst; round++)
			{
				ResetCacheDisk();
				for (int k = 1; k <= 4; k++) OpponentDeckCache.InjectForTests(MakeDeck(round * 10 + k, 3));
				if (OpponentDeckCache.TakeCandidate(3).deckId != round * 10 + 1) hitNonFirst = true;
			}
			Assert.IsTrue(hitNonFirst);
		}
		finally
		{
			// Rng.RunSeed derives from UnityEngine.Random; leaking the seeded state would
			// make later test classes order-dependent.
			UnityEngine.Random.state = randomState;
		}
	}

	[Test]
	public void MergeResponse_IncludeSelfOff_PurgesLegacySelfDecks()
	{
		string selfName = PlayerIdentity.Username;

		// Leftovers from the fightOwnGhostsOnly era: own decks sitting in the cache.
		OpponentDeckCache.InjectForTests(MakeDeck(1, 3, selfName));
		OpponentDeckCache.InjectForTests(MakeDeck(2, 3, "someoneElse"));
		config.opponentsIncludeSelf = false;

		OpponentDecksResponse response = new OpponentDecksResponse
		{
			decks = new List<OpponentDeckEntry>
			{
				MakeDeck(3, 3, "someoneElse"),
				MakeDeck(4, 3, selfName)  // a misbehaving server: must be refused, not re-added
			}
		};
		OpponentDeckCache.MergeResponse(response);

		// Draining the session must yield exactly the two foreign decks: the legacy self
		// entry was purged and the response's self deck was skipped.
		List<int> taken = new List<int>();
		for (int i = 0; i < 3; i++)
		{
			OpponentDeckEntry entry = OpponentDeckCache.TakeCandidate(3);
			if (entry != null) taken.Add(entry.deckId);
		}
		CollectionAssert.AreEquivalent(new[] { 2, 3 }, taken);
	}

	[Test]
	public void MergeResponse_FlaggedDeckIds_PurgesCachedCopies()
	{
		OpponentDeckCache.InjectForTests(MakeDeck(1, 3));
		OpponentDeckCache.InjectForTests(MakeDeck(2, 3));
		OpponentDeckCache.InjectForTests(MakeDeck(3, 3));

		OpponentDecksResponse response = new OpponentDecksResponse
		{
			decks = new List<OpponentDeckEntry> { MakeDeck(4, 3) },
			flaggedDeckIds = new List<int> { 2 }
		};
		OpponentDeckCache.MergeResponse(response);

		List<int> taken = new List<int>();
		for (int i = 0; i < 5; i++)
		{
			OpponentDeckEntry entry = OpponentDeckCache.TakeCandidate(3);
			if (entry != null) taken.Add(entry.deckId);
		}
		CollectionAssert.AreEquivalent(new[] { 1, 3, 4 }, taken,
			"the flagged deck is gone; everything else - including the newly fetched ghost - stays");
	}

	[Test]
	public void MergeResponse_FlagListAbsent_KeepsCacheIntact()
	{
		OpponentDeckCache.InjectForTests(MakeDeck(1, 3));
		OpponentDeckCache.MergeResponse(new OpponentDecksResponse { decks = new List<OpponentDeckEntry>() });
		Assert.AreEqual(1, OpponentDeckCache.TakeCandidate(3).deckId);
	}

	[Test]
	public void MergeResponse_BlockedCombos_PurgesCachedDecksThatContainThem()
	{
		OpponentDeckCache.InjectForTests(MakeDeck(1, 3, null, new List<string> { "A", "B", "X", "Y" }));
		OpponentDeckCache.InjectForTests(MakeDeck(2, 3, null, new List<string> { "A", "X", "Y" }));
		OpponentDeckCache.InjectForTests(MakeDeck(3, 3, null, new List<string> { "B", "X", "Y" }));

		OpponentDeckCache.MergeResponse(new OpponentDecksResponse
		{
			decks = new List<OpponentDeckEntry>(),
			blockedCombos = new List<OpponentBlockedCombo>
			{
				new OpponentBlockedCombo { key = "combo-ab", cards = new List<string> { "A", "B" } }
			}
		});

		List<int> taken = new List<int>();
		for (int i = 0; i < 5; i++)
		{
			OpponentDeckEntry entry = OpponentDeckCache.TakeCandidate(3);
			if (entry != null) taken.Add(entry.deckId);
		}
		CollectionAssert.AreEquivalent(new[] { 2, 3 }, taken,
			"only the deck CONTAINING the combo is dropped; half the pair is not a match");
	}

	[Test]
	public void MergeResponse_BlockedCombo_MultisetNotSet()
	{
		// A combo that needs two copies of a card is not satisfied by one (multiset containment).
		OpponentDeckCache.InjectForTests(MakeDeck(1, 3, null, new List<string> { "A", "B" }));
		OpponentDeckCache.InjectForTests(MakeDeck(2, 3, null, new List<string> { "A", "A", "B" }));

		OpponentDeckCache.MergeResponse(new OpponentDecksResponse
		{
			decks = new List<OpponentDeckEntry>(),
			blockedCombos = new List<OpponentBlockedCombo>
			{
				new OpponentBlockedCombo { key = "combo-aab", cards = new List<string> { "A", "A", "B" } }
			}
		});

		List<int> taken = new List<int>();
		for (int i = 0; i < 5; i++)
		{
			OpponentDeckEntry entry = OpponentDeckCache.TakeCandidate(3);
			if (entry != null) taken.Add(entry.deckId);
		}
		CollectionAssert.AreEquivalent(new[] { 1 }, taken,
			"one copy of A does not satisfy a combo needing two");
	}

	[Test]
	public void MergeResponse_IncludeSelfOn_KeepsSelfDecks()
	{
		string selfName = PlayerIdentity.Username;
		config.opponentsIncludeSelf = true;

		OpponentDecksResponse response = new OpponentDecksResponse
		{
			decks = new List<OpponentDeckEntry> { MakeDeck(1, 3, selfName) }
		};
		OpponentDeckCache.MergeResponse(response);

		OpponentDeckEntry kept = OpponentDeckCache.TakeCandidate(3);
		Assert.IsNotNull(kept);
		Assert.AreEqual(1, kept.deckId);
	}

	[Test]
	public void TakeCandidate_OnlyOwnDecks_RestrictsToSelfAndReturnsNullWhenDry()
	{
		string selfName = PlayerIdentity.Username;
		OpponentDeckCache.InjectForTests(MakeDeck(1, 3, "someoneElse"));
		OpponentDeckCache.InjectForTests(MakeDeck(2, 3, selfName));
		OpponentDeckCache.OnlyOwnDecks = true;

		Assert.AreEqual(2, OpponentDeckCache.TakeCandidate(3).deckId);
		// Own pool dry: the foreign entry stays untouchable and the take returns null
		// (DeckSaver cache-dry semantics: onlyGhostEnemyDeck clears the enemy deck).
		Assert.IsNull(OpponentDeckCache.TakeCandidate(3));
	}

	[Test]
	public void OnRunStarted_ClearsPerRunDedupAndStashedOpponent()
	{
		config.enabled = false;  // keep the prefetch inside OnRunStarted offline

		OpponentDeckCache.InjectForTests(MakeDeck(1, 3));
		OpponentDeckCache.SetCurrentOpponent(MakeDeck(1, 3));
		Assert.IsNotNull(OpponentDeckCache.TakeCandidate(3));

		OpponentDeckCache.OnRunStarted();

		Assert.IsNull(OpponentDeckCache.Current);
		Assert.IsNotNull(OpponentDeckCache.TakeCandidate(3));
	}

	[Test]
	public void OnRunStarted_TakesPrefetchDepthFromRunTier()
	{
		config.enabled = false;  // keep the prefetch inside OnRunStarted offline

		OpponentDeckCache.OnRunStarted(3);
		Assert.AreEqual(3, OpponentDeckCache.PrefetchMaxSession);

		OpponentDeckCache.OnRunStarted(9);
		Assert.AreEqual(9, OpponentDeckCache.PrefetchMaxSession);

		// No run supplied: widest range (offline / test callers).
		OpponentDeckCache.OnRunStarted();
		Assert.AreEqual(OpponentDeckCache.DefaultPrefetchMaxSession, OpponentDeckCache.PrefetchMaxSession);
	}

	[Test]
	public void DiscardCandidate_RemovesWholeDeck()
	{
		OpponentDeckCache.InjectForTests(MakeDeck(1, 3));
		OpponentDeckCache.InjectForTests(MakeDeck(2, 3));

		OpponentDeckCache.DiscardCandidate(1);
		Assert.AreEqual(2, OpponentDeckCache.TakeCandidate(3).deckId);
		Assert.IsNull(OpponentDeckCache.TakeCandidate(3));
	}

	[Test]
	public void SetCurrentOpponent_StashesAndClears()
	{
		OpponentDeckCache.SetCurrentOpponent(MakeDeck(7, 1));
		Assert.AreEqual(7, OpponentDeckCache.Current.deckId);
		Assert.AreEqual("ghost7", OpponentDeckCache.Current.username);

		OpponentDeckCache.SetCurrentOpponent(null);
		Assert.IsNull(OpponentDeckCache.Current);
	}

	[Test]
	public void RecordEnemySource_CountsAndPersistsAcrossReload()
	{
		OpponentDeckCache.RecordEnemySource(OpponentDeckCache.SourceServer);
		OpponentDeckCache.RecordEnemySource(OpponentDeckCache.SourceServer);
		OpponentDeckCache.RecordEnemySource(OpponentDeckCache.SourcePool);

		OpponentDeckCache.ResetCacheForTests();

		OpponentDeckCache.EnemySourceCounters counters = OpponentDeckCache.SourceCounters;
		Assert.AreEqual(2, counters.server);
		Assert.AreEqual(0, counters.local);
		Assert.AreEqual(1, counters.pool);
	}

	[Test]
	public void StagedEnemySource_CountsOnlyAfterCommit()
	{
		// Staging is memory-only: a reload (e.g. a new run's cache read) drops it.
		OpponentDeckCache.StageEnemySource(OpponentDeckCache.SourceServer);
		OpponentDeckCache.ResetCacheForTests();
		Assert.AreEqual(0, OpponentDeckCache.SourceCounters.server);

		// Only the settlement commit reaches the lifetime counters.
		OpponentDeckCache.StageEnemySource(OpponentDeckCache.SourceServer);
		OpponentDeckCache.CommitStagedEnemySource();
		Assert.AreEqual(1, OpponentDeckCache.SourceCounters.server);

		// Commit consumes the staged source; a second settlement never double-counts.
		OpponentDeckCache.CommitStagedEnemySource();
		Assert.AreEqual(1, OpponentDeckCache.SourceCounters.server);
	}

	[Test]
	public void FetchEnabled_FollowsMasterAndPerKindSwitch()
	{
		Assert.IsTrue(OpponentDeckCache.FetchEnabled);

		config.enabled = false;
		Assert.IsFalse(OpponentDeckCache.FetchEnabled);

		config.enabled = true;
		config.fetchOpponentDecks = false;
		Assert.IsFalse(OpponentDeckCache.FetchEnabled);
	}

	[Test]
	public void CacheFile_PersistsAcrossReload()
	{
		OpponentDeckCache.InjectForTests(MakeDeck(5, 1));
		Assert.AreEqual(5, OpponentDeckCache.TakeCandidate(1).deckId);

		OpponentDeckCache.ResetCacheForTests();
		// usedDeckIds also round-trip: the taken deck stays used after a reload
		Assert.IsNull(OpponentDeckCache.TakeCandidate(1));
	}


	[Test]
	public void MergeResponse_RefreshesRatingMetadataAndPlayerRating()
	{
		OpponentDeckCache.MergeResponse(new OpponentDecksResponse
		{
			decks = new List<OpponentDeckEntry> { MakeRatedDeck(1, 3, 1000), MakeRatedDeck(2, 3, 1050) },
			playerRating = 1100,
		});
		Assert.AreEqual(1100, OpponentDeckCache.PlayerRating);

		OpponentDeckCache.MergeResponse(new OpponentDecksResponse
		{
			decks = new List<OpponentDeckEntry> { MakeRatedDeck(1, 3, 1080) },
			playerRating = 1120,
		});

		Assert.AreEqual(1120, OpponentDeckCache.PlayerRating, "a newer response refreshes the requester rating");
		Assert.AreEqual(1080, OpponentDeckCache.FindEntry(1).rating, "an already-cached deck refreshes in place");
		Assert.IsNotNull(OpponentDeckCache.FindEntry(2), "the refresh must not drop other cached decks");
	}

	[Test]
	public void PeekSlate_RatingPath_PicksFavoredAndChallengeWithBounties()
	{
		int target = OpponentStrengthPlanner.TargetRating(1000, 3, 10, matchConfig);
		OpponentDeckCache.InjectForTests(MakeRatedDeck(1, 3, target - 50));
		OpponentDeckCache.InjectForTests(MakeRatedDeck(2, 3, target));
		OpponentDeckCache.InjectForTests(MakeRatedDeck(3, 3, target + 100));
		SetPlayerRating(1000);

		List<int> bounties;
		List<OpponentDeckEntry> slate = OpponentDeckCache.PeekSlate(3, 10, 2, matchConfig, out bounties);

		Assert.AreEqual(2, slate.Count);
		Assert.AreEqual(2, slate[0].deckId, "favored = nearest to the target");
		Assert.AreEqual(3, slate[1].deckId, "challenge = nearest to target + gap");
		CollectionAssert.AreEqual(new[] { matchConfig.bountyBase, matchConfig.bountyBase + 4 }, bounties);
	}

	[Test]
	public void PeekSlate_WithoutPlayerRating_UsesExactBandAndBaseBounty()
	{
		OpponentDeckCache.InjectForTests(MakeRatedDeck(1, 3, 1000));
		OpponentDeckCache.InjectForTests(MakeRatedDeck(2, 4, 1000));

		List<int> bounties;
		List<OpponentDeckEntry> slate = OpponentDeckCache.PeekSlate(3, 10, 2, matchConfig, out bounties);

		Assert.AreEqual(1, slate.Count, "no rating = the legacy exact-band behavior");
		Assert.AreEqual(3, slate[0].sessionNum);
		Assert.AreEqual(matchConfig.bountyBase, bounties[0]);
	}

	[Test]
	public void PeekSlate_DoesNotMarkUsed()
	{
		OpponentDeckCache.InjectForTests(MakeRatedDeck(1, 3, 1000));
		SetPlayerRating(1000);

		List<int> bounties;
		OpponentDeckCache.PeekSlate(3, 10, 1, matchConfig, out bounties);

		Assert.IsNotNull(OpponentDeckCache.TakeCandidate(3), "a peek must leave the deck available for the take chain");
	}

	[Test]
	public void PeekSlate_CollapsesDuplicateFingerprints()
	{
		OpponentDeckEntry first = MakeRatedDeck(1, 3, 1000);
		first.fingerprint = "same-content";
		OpponentDeckEntry twin = MakeRatedDeck(2, 3, 1000);
		twin.fingerprint = "same-content";
		OpponentDeckEntry other = MakeRatedDeck(3, 3, 1000);
		other.fingerprint = "other-content";
		OpponentDeckCache.InjectForTests(first);
		OpponentDeckCache.InjectForTests(twin);
		OpponentDeckCache.InjectForTests(other);
		SetPlayerRating(1000);

		List<int> bounties;
		List<OpponentDeckEntry> slate = OpponentDeckCache.PeekSlate(3, 10, 2, matchConfig, out bounties);

		Assert.AreEqual(2, slate.Count);
		int twins = 0;
		foreach (OpponentDeckEntry deck in slate) if (deck.deckId == 1 || deck.deckId == 2) twins++;
		Assert.AreEqual(1, twins, "the twin upload must not occupy both panels");
		Assert.IsTrue(slate.Exists(d => d.deckId == 3));
	}

	[Test]
	public void ConsumeCandidate_StashesBountySlotAndTelemetry_AndReservesCrossBand()
	{
		OpponentDeckCache.InjectForTests(MakeDeck(9, 4));
		OpponentDeckCache.InjectForTests(MakeDeck(10, 3));

		OpponentDeckCache.ConsumeCandidate(3, 9, 2, 7, 1, 950, new List<int> { 9, 10 });

		Assert.IsTrue(OpponentDeckCache.HasReservedEntry);
		Assert.AreEqual(7, OpponentDeckCache.TakePendingBounty());
		Assert.AreEqual(1, OpponentDeckCache.TakePendingPickSlot());
		Assert.AreEqual(950, OpponentDeckCache.TakePendingTargetRating());
		CollectionAssert.AreEqual(new[] { 9, 10 }, OpponentDeckCache.TakePendingOfferedDeckIds());
		Assert.AreEqual(0, OpponentDeckCache.TakePendingBounty(), "the bounty is consumed exactly once");
		Assert.AreEqual(-1, OpponentDeckCache.TakePendingPickSlot());
		Assert.AreEqual(0, OpponentDeckCache.TakePendingTargetRating());
		Assert.AreEqual(0, OpponentDeckCache.TakePendingOfferedDeckIds().Count);
		Assert.AreEqual(9, OpponentDeckCache.TakeReservedEntry(3).deckId,
			"the reservation is keyed by the battle index, not the deck's band");
	}

	[Test]
	public void OnRunStarted_ClearsPendingBounty()
	{
		config.enabled = false;  // keep the prefetch inside OnRunStarted offline
		OpponentDeckCache.InjectForTests(MakeDeck(1, 3));
		OpponentDeckCache.ConsumeCandidate(3, 1, 0, 5, 1, 900, new List<int> { 1 });

		OpponentDeckCache.OnRunStarted();

		Assert.AreEqual(0, OpponentDeckCache.TakePendingBounty());
		Assert.AreEqual(-1, OpponentDeckCache.TakePendingPickSlot());
		Assert.AreEqual(0, OpponentDeckCache.TakePendingTargetRating());
		Assert.AreEqual(0, OpponentDeckCache.TakePendingOfferedDeckIds().Count);
		Assert.IsFalse(OpponentDeckCache.HasReservedEntry);
	}

	private void SetPlayerRating(int rating)
	{
		OpponentDeckCache.MergeResponse(new OpponentDecksResponse
		{
			decks = new List<OpponentDeckEntry>(),
			playerRating = rating,
		});
	}

	private static OpponentDeckEntry MakeRatedDeck(int deckId, int sessionNum, int rating)
	{
		OpponentDeckEntry deck = MakeDeck(deckId, sessionNum);
		deck.rating = rating;
		return deck;
	}


	[Test]
	public void PeekCandidates_ReturnsUpToN_WithoutMarkingUsed()
	{
		for (int k = 1; k <= 3; k++) OpponentDeckCache.InjectForTests(MakeDeck(k, 3));

		List<OpponentDeckEntry> peeked = OpponentDeckCache.PeekCandidates(3, 2);
		Assert.AreEqual(2, peeked.Count);
		CollectionAssert.AllItemsAreUnique(peeked);

		// Peek must not mark: everything is still takeable afterwards.
		Assert.IsNotNull(OpponentDeckCache.TakeCandidate(3));
		Assert.IsNotNull(OpponentDeckCache.TakeCandidate(3));
		Assert.IsNotNull(OpponentDeckCache.TakeCandidate(3));
		Assert.IsNull(OpponentDeckCache.TakeCandidate(3));
	}

	[Test]
	public void PeekCandidates_SessionAndOwnershipFilters_FollowTakeCandidate()
	{
		string selfName = PlayerIdentity.Username;
		OpponentDeckCache.InjectForTests(MakeDeck(1, 2));
		OpponentDeckCache.InjectForTests(MakeDeck(2, 3, "someoneElse"));
		OpponentDeckCache.InjectForTests(MakeDeck(3, 3, selfName));
		OpponentDeckCache.OnlyOwnDecks = true;

		List<OpponentDeckEntry> peeked = OpponentDeckCache.PeekCandidates(3, 5);
		Assert.AreEqual(1, peeked.Count);
		Assert.AreEqual(3, peeked[0].deckId);
	}

	[Test]
	public void PeekCandidates_RandomizesAcrossRounds()
	{
		// Same手法 as TakeCandidate_RandomizesAmongSameSessionCandidates: a fixed seed and
		// 40 fresh rounds — the first peeked slot must not always be the insertion-first
		// deck ((1/4)^40 odds against all-first).
		var randomState = UnityEngine.Random.state;
		UnityEngine.Random.InitState(20261010);
		try
		{
			bool hitNonFirst = false;
			for (int round = 0; round < 40 && !hitNonFirst; round++)
			{
				ResetCacheDisk();
				for (int k = 1; k <= 4; k++) OpponentDeckCache.InjectForTests(MakeDeck(round * 10 + k, 3));
				if (OpponentDeckCache.PeekCandidates(3, 1)[0].deckId != round * 10 + 1) hitNonFirst = true;
			}
			Assert.IsTrue(hitNonFirst);
		}
		finally
		{
			UnityEngine.Random.state = randomState;
		}
	}

	[Test]
	public void ConsumeCandidate_MarksUsedSetsCurrentAndReserves()
	{
		OpponentDeckCache.InjectForTests(MakeDeck(1, 3));
		OpponentDeckCache.InjectForTests(MakeDeck(2, 3));

		OpponentDeckCache.ConsumeCandidate(3, 2);
		Assert.AreEqual(2, OpponentDeckCache.Current.deckId);
		Assert.IsTrue(OpponentDeckCache.HasReservedEntry);

		// The pick is marked used: the take pool drains to just deck 1 (D3: the unpicked
		// candidate stays reachable).
		List<int> taken = new List<int>();
		for (int i = 0; i < 3; i++)
		{
			OpponentDeckEntry entry = OpponentDeckCache.TakeCandidate(3);
			if (entry != null) taken.Add(entry.deckId);
		}
		CollectionAssert.AreEquivalent(new[] { 1 }, taken);
	}

	[Test]
	public void ConsumeCandidate_SameDeckId_IsIdempotent()
	{
		OpponentDeckCache.InjectForTests(MakeDeck(1, 3));
		OpponentDeckCache.ConsumeCandidate(3, 1);
		OpponentDeckCache.ConsumeCandidate(3, 1);

		// The reservation and Current survive the second consume intact, and the only
		// deck in the pool stays consumed exactly once (take drains to empty, not to a
		// resurrected candidate).
		Assert.IsTrue(OpponentDeckCache.HasReservedEntry);
		Assert.AreEqual(1, OpponentDeckCache.Current.deckId);
		Assert.AreEqual(1, OpponentDeckCache.TakeReservedEntry(3).deckId);
		Assert.IsNull(OpponentDeckCache.TakeCandidate(3));
	}

	[Test]
	public void TakeReservedEntry_HandsOutOnceAndClears()
	{
		OpponentDeckCache.InjectForTests(MakeDeck(1, 3));
		OpponentDeckCache.ConsumeCandidate(3, 1);

		OpponentDeckEntry reserved = OpponentDeckCache.TakeReservedEntry(3);
		Assert.AreEqual(1, reserved.deckId);
		Assert.AreEqual("ghost1", reserved.username);
		Assert.IsFalse(OpponentDeckCache.HasReservedEntry);

		// A second handout finds nothing — populate must fall through, not re-fill.
		Assert.IsNull(OpponentDeckCache.TakeReservedEntry(3));
	}

	[Test]
	public void TakeReservedEntry_SessionMismatch_ClearsSilently()
	{
		OpponentDeckCache.InjectForTests(MakeDeck(1, 3));
		OpponentDeckCache.ConsumeCandidate(3, 1);

		Assert.IsNull(OpponentDeckCache.TakeReservedEntry(4));
		Assert.IsFalse(OpponentDeckCache.HasReservedEntry);
	}

	[Test]
	public void ConsumeCandidate_UnknownOrForeignSessionDeck_IsIgnored()
	{
		OpponentDeckCache.InjectForTests(MakeDeck(1, 3));
		OpponentDeckCache.ConsumeCandidate(4, 1);
		OpponentDeckCache.ConsumeCandidate(3, 99);

		Assert.IsFalse(OpponentDeckCache.HasReservedEntry);
		Assert.IsNull(OpponentDeckCache.Current);
		Assert.IsNotNull(OpponentDeckCache.TakeCandidate(3));
	}

	[Test]
	public void OnRunStarted_ClearsReservation()
	{
		config.enabled = false;
		OpponentDeckCache.InjectForTests(MakeDeck(1, 3));
		OpponentDeckCache.ConsumeCandidate(3, 1);
		Assert.IsTrue(OpponentDeckCache.HasReservedEntry);

		OpponentDeckCache.OnRunStarted();

		Assert.IsFalse(OpponentDeckCache.HasReservedEntry);
	}

	[Test]
	public void Load_VersionlessLegacyCacheFile_IsDiscardedAndRewrittenWithCurrentVersion()
	{
		OpponentDeckCache.GameVersionOverrideForTests = "0.3.0";
		string cachePath = Path.Combine(tempDir, "opponent_cache.json");
		File.WriteAllText(cachePath,
			"{\"decks\":[{\"deckId\":30,\"sessionNum\":3,\"username\":\"legacyGhost\",\"cardTypeIDs\":[\"wolf\"],\"hpMax\":25}],\"usedDeckIds\":[30],\"playerRating\":1234}");

		Assert.IsNull(OpponentDeckCache.TakeCandidate(3), "legacy versionless cache entries must not be playable in 0.3.0");
		Assert.AreEqual(0, OpponentDeckCache.PeekCandidates(3, 5).Count);
		List<int> bounties;
		Assert.IsNull(OpponentDeckCache.PeekSlate(3, 10, 3, matchConfig, out bounties));
		Assert.AreEqual(0, OpponentDeckCache.PlayerRating, "legacy MMR must not carry into a new version");

		string rewritten = File.ReadAllText(cachePath);
		StringAssert.Contains("\"gameVersion\":\"0.3.0\"", rewritten);
		StringAssert.Contains("\"playerRating\":0", rewritten);
		StringAssert.DoesNotContain("legacyGhost", rewritten);
	}

	[Test]
	public void Load_OlderVersionCacheFile_IsDiscardedTogetherWithUsedIdsAndRating()
	{
		OpponentDeckCache.GameVersionOverrideForTests = "0.2.0";
		OpponentDeckCache.InjectForTests(MakeDeck(1, 3));
		OpponentDeckCache.InjectForTests(MakeDeck(2, 4));
		OpponentDeckCache.InjectForTests(MakeDeck(3, 5));
		SetPlayerRating(1350);
		Assert.IsNotNull(OpponentDeckCache.TakeCandidate(3));

		SimulateRestart("0.3.0");

		Assert.IsNull(OpponentDeckCache.TakeCandidate(5), "old 0.2.0 unused ghosts must not be served to 0.3.0");
		Assert.AreEqual(0, OpponentDeckCache.PeekCandidates(4, 5).Count);
		List<int> bounties;
		Assert.IsNull(OpponentDeckCache.PeekSlate(4, 10, 3, matchConfig, out bounties));
		Assert.AreEqual(0, OpponentDeckCache.PlayerRating, "0.2.0 MMR must not be reused by 0.3.0");

		// Fresh 0.3.0 prefetch populates cleanly after the reset; old 0.2.0 ids stay gone.
		OpponentDeckCache.MergeResponse(new OpponentDecksResponse
		{
			decks = new List<OpponentDeckEntry> { MakeDeck(99, 4) },
			playerRating = 1000,
		});
		OpponentDeckEntry fresh = OpponentDeckCache.TakeCandidate(4);
		Assert.IsNotNull(fresh);
		Assert.AreEqual(99, fresh.deckId);
		Assert.AreEqual("0.3.0", fresh.gameVersion);
		Assert.IsNull(OpponentDeckCache.FindEntry(1), "discarded 0.2.0 entries must not reappear");
	}

	[Test]
	public void Load_SameVersionCache_RestoresPlayerRatingAndSaveDoesNotClobberIt()
	{
		OpponentDeckCache.GameVersionOverrideForTests = "0.3.0";
		OpponentDeckCache.InjectForTests(MakeDeck(7, 3));
		SetPlayerRating(1425);

		SimulateRestart("0.3.0");
		Assert.AreEqual(1425, OpponentDeckCache.PlayerRating,
			"Load must restore the persisted playerRating (previously dropped, then overwritten with 0 by Save)");

		OpponentDeckEntry taken = OpponentDeckCache.TakeCandidate(3);
		Assert.IsNotNull(taken);
		Assert.AreEqual(7, taken.deckId);
		Assert.AreEqual(1425, OpponentDeckCache.PlayerRating);

		SimulateRestart("0.3.0");
		Assert.AreEqual(1425, OpponentDeckCache.PlayerRating, "a Save after reload must not write playerRating:0 to disk");
		StringAssert.Contains("\"playerRating\":1425", File.ReadAllText(Path.Combine(tempDir, "opponent_cache.json")));
	}

	[Test]
	public void MergeResponse_StampsCurrentGameVersionOnMergedEntries()
	{
		OpponentDeckCache.GameVersionOverrideForTests = "0.3.0";
		OpponentDeckEntry incoming = MakeDeck(50, 3);
		Assert.IsNull(incoming.gameVersion);

		OpponentDeckCache.MergeResponse(new OpponentDecksResponse
		{
			decks = new List<OpponentDeckEntry> { incoming },
			playerRating = 1010,
		});

		Assert.AreEqual("0.3.0", incoming.gameVersion);
		SimulateRestart("0.3.0");
		OpponentDeckEntry peeked = OpponentDeckCache.PeekCandidates(3, 1)[0];
		Assert.AreEqual(50, peeked.deckId);
		Assert.AreEqual("0.3.0", peeked.gameVersion);
	}

	[Test]
	public void DeckSaver_RejectsCrossVersionCandidate_AndAcceptsSameVersionCandidate()
	{
		OpponentDeckCache.GameVersionOverrideForTests = "0.3.0";

		DeckSO enemyDeck = ScriptableObject.CreateInstance<DeckSO>();
		enemyDeck.deck = new List<GameObject>();
		PlayerStatusSO enemyStatus = ScriptableObject.CreateInstance<PlayerStatusSO>();
		enemyStatus.hpMaxOg = 20;
		enemyStatus.ResetHpMax();
		IntSO sessionNumber = ScriptableObject.CreateInstance<IntSO>();
		sessionNumber.value = 3;

		GameObject fakeCard = new GameObject("FakeWolf");
		fakeCard.AddComponent<CardScript>().cardTypeID = "wolf";
		DeckSO shopPool = ScriptableObject.CreateInstance<DeckSO>();
		shopPool.deck = new List<GameObject> { fakeCard };

		GameObject saverGo = new GameObject("DeckSaver");
		try
		{
			DeckSaver saver = saverGo.AddComponent<DeckSaver>();
			saver.enemyDeckToPopulate = enemyDeck;
			saver.enemyStatusRef = enemyStatus;
			saver.sessionNumber = sessionNumber;
			saver.shopPoolRef = shopPool;

			// Take-loop path: a mismatched entry present in memory is refused and discarded.
			OpponentDeckEntry wrongVerTake = MakeDeck(101, 3, null, new List<string> { "wolf" });
			wrongVerTake.gameVersion = "0.2.0";
			OpponentDeckCache.InjectForTests(wrongVerTake);
			Assert.AreEqual("0.2.0", OpponentDeckCache.FindEntry(101).gameVersion);

			saver.PopulateEnemyDeckBySessionNumber();

			Assert.AreEqual(0, enemyDeck.deck.Count, "a 0.2.0 ghost must never be injected into a 0.3.0 combat");
			Assert.IsNull(OpponentDeckCache.Current, "a rejected ghost must never be stashed as Current");
			Assert.IsNull(OpponentDeckCache.FindEntry(101), "the rejected ghost should be discarded from the cache");

			// Select-page reservation path: same Layer 2 guard via TryFillFromCandidate.
			OpponentDeckEntry wrongVerReserved = MakeDeck(102, 3, null, new List<string> { "wolf" });
			wrongVerReserved.gameVersion = "0.2.0";
			OpponentDeckCache.InjectForTests(wrongVerReserved);
			OpponentDeckCache.ConsumeCandidate(3, 102);
			Assert.IsTrue(OpponentDeckCache.HasReservedEntry, "harness precondition: reservation was staged");

			saver.PopulateEnemyDeckBySessionNumber();

			Assert.AreEqual(0, enemyDeck.deck.Count, "a cross-version reserved pick must also be refused");
			Assert.IsNull(OpponentDeckCache.Current);
			Assert.IsFalse(OpponentDeckCache.HasReservedEntry);

			// Positive control: proves the fixture's card database and DeckSaver wiring work.
			OpponentDeckCache.InjectForTests(MakeDeck(103, 3, null, new List<string> { "wolf" }));
			saver.PopulateEnemyDeckBySessionNumber();

			Assert.AreEqual(1, enemyDeck.deck.Count);
			Assert.AreEqual(fakeCard, enemyDeck.deck[0]);
			Assert.AreEqual(25, enemyStatus.hpMax);
			Assert.IsNotNull(OpponentDeckCache.Current);
			Assert.AreEqual(103, OpponentDeckCache.Current.deckId);
		}
		finally
		{
			UnityEngine.Object.DestroyImmediate(saverGo);
			UnityEngine.Object.DestroyImmediate(shopPool);
			UnityEngine.Object.DestroyImmediate(fakeCard);
			UnityEngine.Object.DestroyImmediate(sessionNumber);
			UnityEngine.Object.DestroyImmediate(enemyStatus);
			UnityEngine.Object.DestroyImmediate(enemyDeck);
		}
	}

	private static void SimulateRestart(string gameVersion)
	{
		OpponentDeckCache.ResetCacheForTests();
		OpponentDeckCache.GameVersionOverrideForTests = gameVersion;
	}
}

