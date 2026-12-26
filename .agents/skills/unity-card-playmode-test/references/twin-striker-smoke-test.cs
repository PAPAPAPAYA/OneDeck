// TWIN_STRIKER Strategy B Smoke Test — unity-card-playmode-test
//
// Purpose: minimal end-to-end regression check for the skill's own template, on a LIVE 4.0
// pool card (the old AVENGER 3.0 smoke card is retired). Run it after editing the skill or
// after combat-system refactors.
//
// Case 2 is the load-bearing one for this skill: it triggers the SAME card instance twice
// in one generation. CloseOpenedChain() preserves the invocation history, so the second
// trigger must be blocked. ResetGenerationGuards() belongs only at real reveal/round boundaries.
//
// Usage:
// 1. Enter Play Mode in GameScene, at combat start (or a dedicated test scene).
// 2. Paste this ENTIRE file into execute_code (compiler: "auto" / omitted).
// 3. Collect results via read_console filtered on "[TEST".
//
// Expected output (static expectation; live smoke is user-gated):
//   [TEST PASS] TWIN-STRIKER-1 Reveal Attack | Expected: 2, Actual: 2
//   [TEST PASS] TWIN-STRIKER-2 Same-Generation Retrigger Blocked | Expected: 0, Actual: 0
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
	// NOTE: do NOT wipe myTags / myStatusEffects — prefab-serialized tags are live config.

	// FALLBACK only: OnEnable() wires myCard/myCardScript/combatManager on Instantiate.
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

	// Synchronous damage mode for tests (AttackEffect inherits HPAlterEffect).
	foreach (HPAlterEffect hae in card.GetComponentsInChildren<HPAlterEffect>(true))
	{
		hae.isStatusEffectDamage = true;
	}

	return card;
};

// Finalize recorders only. Guard history persists until a real reveal/round boundary.
System.Action CloseChain = () =>
{
	if (EffectChainManager.Me != null)
	{
		EffectChainManager.Me.CloseOpenedChain();
		EffectChainManager.Me.lastEffectObject = null;
	}
};

System.Action<GameObject> TriggerRevealedEffect = (card) =>
{
	cm.revealZone = card;
	var triggerMethod = typeof(CombatManager).GetMethod("TriggerRevealedCardEffect", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
	if (triggerMethod != null)
	{
		triggerMethod.Invoke(cm, null);
	}
	else
	{
		UnityEngine.Debug.Log("[TEST WARN] TriggerRevealedCardEffect not found");
	}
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

	UnityEngine.Debug.Log("===== TWIN_STRIKER Strategy B Smoke Test =====");
	string prefabPath = "Assets/Prefabs/Cards/4.0/0_Common/TWIN_STRIKER.prefab";

	GameObject testCard = CreateTestCard(prefabPath, false);
	if (testCard == null) return 1;

	// ---------- TWIN-STRIKER-1: reveal attack (event path) ----------
	{
		cm.enemyPlayerStatusRef.hp = 100;
		int hpBefore = cm.enemyPlayerStatusRef.hp;

		TriggerRevealedEffect(testCard);
		CloseChain();

		int actualDmg = hpBefore - cm.enemyPlayerStatusRef.hp;
		int expectedDmg = testCard.GetComponent<CardScript>().GetAttack() * testCard.GetComponent<CardScript>().GetAttackTimes();
		string result = (actualDmg == expectedDmg) ? "PASS" : "FAIL";
		UnityEngine.Debug.Log("[TEST " + result + "] TWIN-STRIKER-1 Reveal Attack | Expected: " + expectedDmg + ", Actual: " + actualDmg);
	}

	// ---------- TWIN-STRIKER-2: same instance again in the same generation ----------
	// Closing recorders must NOT re-arm the persistent chain-guard history, so this deals 0.
	{
		cm.enemyPlayerStatusRef.hp = 100;
		int hpBefore = cm.enemyPlayerStatusRef.hp;

		TriggerRevealedEffect(testCard);
		CloseChain();

		int actualDmg = hpBefore - cm.enemyPlayerStatusRef.hp;
		int expectedDmg = 0;
		string result = (actualDmg == expectedDmg) ? "PASS" : "FAIL";
		UnityEngine.Debug.Log("[TEST " + result + "] TWIN-STRIKER-2 Same-Generation Retrigger Blocked | Expected: " + expectedDmg + ", Actual: " + actualDmg);
	}

	if (cm.revealZone == testCard) cm.revealZone = null;
	UnityEngine.Object.DestroyImmediate(testCard);
	CloseChain();

	UnityEngine.Debug.Log("===== Tests Complete =====");
}
finally
{
	cm.ownerPlayerStatusRef.hp = prevOwnerHp; cm.ownerPlayerStatusRef.hpMax = prevOwnerHpMax; cm.ownerPlayerStatusRef.shield = prevOwnerShield;
	cm.enemyPlayerStatusRef.hp = prevEnemyHp; cm.enemyPlayerStatusRef.hpMax = prevEnemyHpMax; cm.enemyPlayerStatusRef.shield = prevEnemyShield;
	cm.fatigueRevealThreshold = prevFatigueThreshold;
	if (cm.currentGamePhaseRef != null) cm.currentGamePhaseRef.currentGamePhase = prevPhase;
	CloseChain();
	if (EffectChainManager.Me != null) EffectChainManager.Me.ResetGenerationGuards();
	UnityEngine.Debug.Log("[TEST CLEANUP] State restored (HP/phase/fatigue/chains)");
}
return 0;
