// RIFT_COFFIN Strategy B Test — unity-card-playmode-test
//
// Replaces the retired GRUDGE example (GRUDGE now lives in _DONT INCLUDE/_Recycle Bin/).
// Demonstrates three things on one live card:
//   1. DIRECT InvokeEffectEvent path: the container runs CheckCost_IndexBeforeStartCard,
//      which requires the card to sit BELOW the start card in combinedDeckZone
//      (thisCardIndex < startCardIndex; start card found by scanning isStartCard).
//   2. Faction event path: the listener is bound to OnFriendlyCardExiled — the lingering
//      variant must use RaiseOwner(), never Raise().
//   3. Cost gate negative case: card ABOVE the start dummy => zero buries.
//
// Usage:
// 1. Enter Play Mode in GameScene, at combat start (or a dedicated test scene).
// 2. Paste this ENTIRE file into execute_code (compiler: "auto" / omitted).
// 3. Collect results via read_console filtered on "[TEST".
//
// Expected output (seed-agnostic: which enemy is buried is shuffled, not asserted):
//   [TEST PASS] RIFT-COFFIN-1 Cost Met Buries Enemy | Expected: 1 buried to bottom, Actual: 1
//   [TEST PASS] RIFT-COFFIN-2 Cost Blocked Buries Nothing | Expected: 0, Actual: 0
//   [TEST CLEANUP] State restored (HP/phase/fatigue/chains)

// ==========================================
// 0. Play Mode + focus discipline
// ==========================================
if (!UnityEditor.EditorApplication.isPlaying)
{
	UnityEngine.Debug.Log("[TEST FAIL] Must be in Play Mode");
	return 1;
}
UnityEngine.Application.runInBackground = true;

CombatManager cm = CombatManager.Me;
if (cm == null)
{
	UnityEngine.Debug.Log("[TEST FAIL] CombatManager.Me is null");
	return 1;
}
if (CombatBudgetGuard.Me != null && CombatBudgetGuard.Me.RoundForceClearActive)
{
	UnityEngine.Debug.Log("[TEST FAIL] RoundForceClearActive is ON — L0 budget gate is skipping reveal effects");
	return 1;
}

// ==========================================
// 1. Snapshot live state (restored in finally)
// ==========================================
var prevPhase = cm.currentGamePhaseRef != null ? cm.currentGamePhaseRef.currentGamePhase : EnumStorage.GamePhase.Shop;
int prevOwnerHp = cm.ownerPlayerStatusRef.hp, prevOwnerHpMax = cm.ownerPlayerStatusRef.hpMax, prevOwnerShield = cm.ownerPlayerStatusRef.shield;
int prevEnemyHp = cm.enemyPlayerStatusRef.hp, prevEnemyHpMax = cm.enemyPlayerStatusRef.hpMax, prevEnemyShield = cm.enemyPlayerStatusRef.shield;
int prevFatigueThreshold = cm.fatigueRevealThreshold;

// ==========================================
// 2. Helpers
// ==========================================
System.Func<string, bool, GameObject> CreateTestCard = (prefabPath, isEnemy) =>
{
	GameObject prefab = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath);
	if (prefab == null)
	{
		UnityEngine.Debug.Log("[TEST FAIL] Prefab not found: " + prefabPath);
		return null;
	}

	Transform parent = isEnemy
		? (cm.enemyDeckParent != null ? cm.enemyDeckParent.transform : null)
		: (cm.playerDeckParent != null ? cm.playerDeckParent.transform : null);
	GameObject card = UnityEngine.Object.Instantiate(prefab, parent);
	card.name = prefab.name;
	CardScript cs = card.GetComponent<CardScript>();
	cs.myStatusRef = isEnemy ? cm.enemyPlayerStatusRef : cm.ownerPlayerStatusRef;
	cs.theirStatusRef = isEnemy ? cm.ownerPlayerStatusRef : cm.enemyPlayerStatusRef;
	// NOTE: do NOT wipe myTags / myStatusEffects — RIFT_COFFIN's Linger tag is prefab config.

	foreach (EffectScript effect in card.GetComponentsInChildren<EffectScript>(true))
	{
		var myCardField = typeof(EffectScript).GetField("myCard", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
		if (myCardField != null && myCardField.GetValue(effect) == null)
		{
			myCardField.SetValue(effect, card);
			typeof(EffectScript).GetField("myCardScript", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).SetValue(effect, cs);
			typeof(EffectScript).GetField("combatManager", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).SetValue(effect, cm);
		}
	}

	foreach (HPAlterEffect hae in card.GetComponentsInChildren<HPAlterEffect>(true))
	{
		hae.isStatusEffectDamage = true;
	}

	return card;
};

System.Action CloseChain = () =>
{
	if (EffectChainManager.Me != null)
	{
		EffectChainManager.Me.CloseOpenedChain();
		EffectChainManager.Me.lastEffectObject = null;
	}
};

System.Action<string, bool, bool> LogResult = (caseName, pass, detail) =>
{
	UnityEngine.Debug.Log("[TEST " + (pass ? "PASS" : "FAIL") + "] " + caseName + (detail != null && detail.Length > 0 ? " | " + detail : ""));
};

// ==========================================
// 3. Test cases (state reset + snapshot wrapper)
// ==========================================
try
{
	cm.ownerPlayerStatusRef.hp = 100; cm.ownerPlayerStatusRef.hpMax = 100; cm.ownerPlayerStatusRef.shield = 0;
	cm.enemyPlayerStatusRef.hp = 100; cm.enemyPlayerStatusRef.hpMax = 100; cm.enemyPlayerStatusRef.shield = 0;
	cm.combinedDeckZone.Clear();
	if (cm.revealZone != null)
	{
		UnityEngine.Object.DestroyImmediate(cm.revealZone);
		cm.revealZone = null;
	}
	if (cm.currentGamePhaseRef != null)
	{
		cm.currentGamePhaseRef.currentGamePhase = EnumStorage.GamePhase.Combat;
	}
	cm.fatigueRevealThreshold = 0;
	CloseChain();
	// Harness setup starts a fresh generation, like entering a new reveal boundary.
	if (EffectChainManager.Me != null) EffectChainManager.Me.ResetGenerationGuards();
	if (AnimationStateTracker.me != null && (AnimationStateTracker.me.HasActiveBatch || GamePause.GameplayBlocked))
	{
		UnityEngine.Debug.Log("[TEST FAIL] Playback/pause gate active — raises would be silently queued");
		return 1;
	}

	UnityEngine.Debug.Log("===== RIFT_COFFIN Strategy B Test =====");
	string riftPath = "Assets/Prefabs/Cards/3.0 no cost (current)/Conjure/1_Uncommon/RIFT_COFFIN.prefab";
	string dummyPath = "Assets/Prefabs/Cards/3.0 no cost (current)/General/0_Common/BLACKSMITH.prefab";

	// ---------- RIFT-COFFIN-1: cost met (card below start dummy) => 1 enemy buried to bottom ----------
	{
		GameObject rift = CreateTestCard(riftPath, false);
		GameObject startDummy = CreateTestCard(dummyPath, false);
		GameObject enemyA = CreateTestCard(dummyPath, true);
		GameObject enemyB = CreateTestCard(dummyPath, true);
		if (rift == null || startDummy == null || enemyA == null || enemyB == null) return 1;

		// Runtime stand-in for the Start Card (deck scan uses the isStartCard flag).
		startDummy.GetComponent<CardScript>().isStartCard = true;

		// Deck order (index 0 = bottom): rift(0), startDummy(1), enemyA(2), enemyB(3).
		cm.combinedDeckZone.Clear();
		cm.combinedDeckZone.Add(rift);
		cm.combinedDeckZone.Add(startDummy);
		cm.combinedDeckZone.Add(enemyA);
		cm.combinedDeckZone.Add(enemyB);

		// Faction event path: RIFT_COFFIN listens to OnFriendlyCardExiled (owner side).
		GameEventStorage.me.onFriendlyCardExiled.RaiseOwner();
		CloseChain();

		// Seed-agnostic assertions: BuryTheirCards shuffles eligible candidates (Target channel),
		// so assert the INVARIANT (an enemy card landed at the bottom), not which one.
		int countAfter = cm.combinedDeckZone.Count;
		GameObject bottom = countAfter > 0 ? cm.combinedDeckZone[0] : null;
		bool bottomIsEnemy = bottom != null && bottom.GetComponent<CardScript>().myStatusRef == cm.enemyPlayerStatusRef;
		bool bottomWasNotBottomBefore = bottom != null && (bottom == enemyA || bottom == enemyB);
		LogResult("RIFT-COFFIN-1 Cost Met Buries Enemy",
			countAfter == 4 && bottomIsEnemy && bottomWasNotBottomBefore,
			"Expected: 1 buried to bottom, Actual: " + (bottomIsEnemy ? "1 (" + bottom.name + ")" : "0 (bottom=" + (bottom != null ? bottom.name : "null") + ")"));

		foreach (GameObject go in new[] { rift, startDummy, enemyA, enemyB })
		{
			cm.combinedDeckZone.Remove(go);
			UnityEngine.Object.DestroyImmediate(go);
		}
		CloseChain();
	}

	// ---------- RIFT-COFFIN-2: cost blocked (card above start dummy) => nothing buried ----------
	{
		GameObject rift = CreateTestCard(riftPath, false);
		GameObject startDummy = CreateTestCard(dummyPath, false);
		GameObject enemyA = CreateTestCard(dummyPath, true);
		if (rift == null || startDummy == null || enemyA == null) return 1;

		startDummy.GetComponent<CardScript>().isStartCard = true;

		// Deck order: startDummy(0 = bottom), rift(1), enemyA(2) — rift is ABOVE the start card,
		// so CheckCost_IndexBeforeStartCard must fail and the container must skip its effect.
		cm.combinedDeckZone.Clear();
		cm.combinedDeckZone.Add(startDummy);
		cm.combinedDeckZone.Add(rift);
		cm.combinedDeckZone.Add(enemyA);

		GameEventStorage.me.onFriendlyCardExiled.RaiseOwner();
		CloseChain();

		GameObject bottom = cm.combinedDeckZone.Count > 0 ? cm.combinedDeckZone[0] : null;
		bool bottomUnchanged = bottom == startDummy;
		LogResult("RIFT-COFFIN-2 Cost Blocked Buries Nothing",
			bottomUnchanged,
			"Expected: 0, Actual: " + (bottomUnchanged ? "0" : "buried (bottom=" + (bottom != null ? bottom.name : "null") + ")"));

		foreach (GameObject go in new[] { rift, startDummy, enemyA })
		{
			cm.combinedDeckZone.Remove(go);
			UnityEngine.Object.DestroyImmediate(go);
		}
		CloseChain();
	}

	UnityEngine.Debug.Log("===== Tests Complete =====");
}
finally
{
	cm.ownerPlayerStatusRef.hp = prevOwnerHp; cm.ownerPlayerStatusRef.hpMax = prevOwnerHpMax; cm.ownerPlayerStatusRef.shield = prevOwnerShield;
	cm.enemyPlayerStatusRef.hp = prevEnemyHp; cm.enemyPlayerStatusRef.hpMax = prevEnemyHpMax; cm.enemyPlayerStatusRef.shield = prevEnemyShield;
	cm.fatigueRevealThreshold = prevFatigueThreshold;
	if (cm.currentGamePhaseRef != null) cm.currentGamePhaseRef.currentGamePhase = prevPhase;
	CloseChain();
	UnityEngine.Debug.Log("[TEST CLEANUP] State restored (HP/phase/fatigue/chains)");
}
return 0;
