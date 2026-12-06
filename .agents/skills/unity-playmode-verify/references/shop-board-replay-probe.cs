// Shop Board Replay Play Probe — unity-playmode-verify worked example
//
// Claim: Shop 1's board must NOT equal Shop 0's board. Before the 2026-12-06 per-visit seed
// fix the Shop channel was re-seeded per combat from hash(RunSeed, sessionNum); Shop 0 and
// Shop 1 both used hash(RunSeed, 0) and Shop 1 replayed Shop 0's board.
//
// STATUS: live-verified 2026-12-06 in GameScene (Play Mode). Pre-fix: FAIL, board0 == board1,
// replay=True, runSeed=-86307107. Post-fix: PASS (per-visit Shop seed; board1 differs).
// Post-fix live record: PASS, runSeed=950199594,
// board0=[UTILITY_DISCOUNT_1,GRAVE_DREDGER,UTILITY_REROLL_1],
// board1=[RIFT_MEDIUM,SYSTEM_INCREASE_UPGRADE_CAP,UTILITY_WEIGHT_U].
//
// Tier: T1(bypass). The normal Shop->Combat path first enters OpponentSelectPage
// (PhaseManager.Update -> OpponentSelectPage.TryPeekForSession); DeckTester.autoSpace does
// NOT pick, so a probe that leaves the transition config on stalls in Shop. This probe
// disables PhaseTransitionConfigSO.Me.enabled to take the documented bypass (legacy hard
// cut). A full T1 with the selection page + camera travel needs an auto-pick and is a
// separate probe.
//
// Usage:
// 1. Enter Play Mode in GameScene and settle in the SHOP phase at session 0.
// 2. Paste this ENTIRE file into execute_code (compiler auto / omitted).
// 3. Wait ~10-20 s for [PROBE DONE], then read_console filtered on "[PROBE".
// 4. The probe starts one real combat (autoSpace + autoReveal, 10x animation speed). Flags
//    and the transition config are restored; no SaveScene. Play exit discards the run.
//
// Case map (tiers per unity-playmode-verify §2.1):
//   SHOP-REPLAY-1 T1(bypass)

// ==========================================
// 0. Session gates
// ==========================================
if (!UnityEditor.EditorApplication.isPlaying)
{
	UnityEngine.Debug.Log("[PROBE FAIL] Must be in Play Mode");
	return 1;
}
UnityEngine.Application.runInBackground = true; // unfocused editor freezes the player loop

ShopManager shop = ShopManager.me;
PhaseManager pm = UnityEngine.Object.FindFirstObjectByType<PhaseManager>();
CombatManager cm = CombatManager.Me;
DefaultNamespace.Managers.DeckTester dt = DefaultNamespace.Managers.DeckTester.me;
PhaseTransitionConfigSO cfg = PhaseTransitionConfigSO.Me;
if (shop == null || pm == null || cm == null || dt == null || cfg == null)
{
	UnityEngine.Debug.Log("[PROBE FAIL] missing singleton shop=" + (shop != null)
		+ " pm=" + (pm != null) + " cm=" + (cm != null) + " dt=" + (dt != null) + " cfg=" + (cfg != null));
	return 1;
}
if (pm.currentGamePhaseRef == null || pm.currentGamePhaseRef.currentGamePhase != EnumStorage.GamePhase.Shop)
{
	UnityEngine.Debug.Log("[PROBE FAIL] Not in the Shop phase: "
		+ (pm.currentGamePhaseRef != null ? pm.currentGamePhaseRef.currentGamePhase.ToString() : "null"));
	return 1;
}
if (pm.sessionNum.value != 0)
{
	UnityEngine.Debug.Log("[PROBE FAIL] Must start at session 0, found " + pm.sessionNum.value);
	return 1;
}

// ==========================================
// 1. Snapshot Shop 0 + flags
// ==========================================
int session0 = pm.sessionNum.value;
var ids0 = new System.Collections.Generic.List<string>();
foreach (var card in shop.currentShopItemDeckRef.deck)
{
	var cs = card != null ? card.GetComponent<CardScript>() : null;
	ids0.Add(cs != null ? cs.cardTypeID : "null");
}

int hearts0 = pm.hearts.value;
int heartMax0 = pm.heartMax.value;
bool autoSpace0 = dt.autoSpace;
bool autoReveal0 = cm.autoReveal;
float speed0 = CombatAnimationSpeed.SpeedScale;
bool cfg0 = cfg.enabled;

// ==========================================
// 2. Stimulus: real Shop -> Combat -> Result -> Shop, bypassing the select page
// ==========================================
cfg.enabled = false;            // documented bypass: legacy hard cut, no select page/camera
dt.autoSpace = true;
cm.autoReveal = true;
CombatAnimationSpeed.SpeedScale = 10f;
pm.hearts.value = 3;            // survive a loss so the session still advances
pm.heartMax.value = 3;
UnityEngine.Debug.Log("[PROBE START] SHOP-REPLAY-1 tier=T1(bypass) session0=" + session0
	+ " board0=[" + string.Join(",", ids0) + "] runSeed=" + Rng.RunSeed);

System.Collections.IEnumerator Run()
{
	float deadline = UnityEngine.Time.realtimeSinceStartup + 120f;
	float nextBeat = UnityEngine.Time.realtimeSinceStartup + 5f;
	while (UnityEngine.Time.realtimeSinceStartup < deadline)
	{
		if (pm.sessionNum.value == session0 + 1 && pm.currentGamePhaseRef.currentGamePhase == EnumStorage.GamePhase.Shop)
		{
			var ids1 = new System.Collections.Generic.List<string>();
			foreach (var card in shop.currentShopItemDeckRef.deck)
			{
				var cs = card != null ? card.GetComponent<CardScript>() : null;
				ids1.Add(cs != null ? cs.cardTypeID : "null");
			}

			bool same = ids0.Count == ids1.Count;
			if (same)
			{
				for (int i = 0; i < ids0.Count; i++)
				{
					if (ids0[i] != ids1[i]) { same = false; break; }
				}
			}

			UnityEngine.Debug.Log("[PROBE " + (same ? "FAIL" : "PASS") + "] SHOP-REPLAY-1 tier=T1(bypass)"
				+ " session1=" + pm.sessionNum.value
				+ " board0=[" + string.Join(",", ids0) + "] board1=[" + string.Join(",", ids1) + "]"
				+ " replay=" + same + " runSeed=" + Rng.RunSeed);

			dt.autoSpace = autoSpace0;
			cm.autoReveal = autoReveal0;
			CombatAnimationSpeed.SpeedScale = speed0;
			pm.hearts.value = hearts0;
			pm.heartMax.value = heartMax0;
			cfg.enabled = cfg0;
			UnityEngine.Debug.Log("[PROBE DONE] pass=" + (same ? 0 : 1) + " fail=" + (same ? 1 : 0) + " skip=0");
			yield break;
		}

		if (UnityEngine.Time.realtimeSinceStartup >= nextBeat)
		{
			nextBeat += 5f;
			UnityEngine.Debug.Log("[PROBE WAIT] phase=" + pm.currentGamePhaseRef.currentGamePhase
				+ " session=" + pm.sessionNum.value + " frame=" + UnityEngine.Time.frameCount);
		}
		yield return null;
	}

	UnityEngine.Debug.Log("[PROBE FAIL] SHOP-REPLAY-1 timeout phase=" + pm.currentGamePhaseRef.currentGamePhase
		+ " session=" + pm.sessionNum.value + " frame=" + UnityEngine.Time.frameCount);
	dt.autoSpace = autoSpace0;
	cm.autoReveal = autoReveal0;
	CombatAnimationSpeed.SpeedScale = speed0;
	pm.hearts.value = hearts0;
	pm.heartMax.value = heartMax0;
	cfg.enabled = cfg0;
	UnityEngine.Debug.Log("[PROBE DONE] pass=0 fail=1 skip=0");
}

shop.StartCoroutine(Run());
return 0;
