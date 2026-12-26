// Shop Roll-Feedback Play Probe — unity-playmode-verify worked example
//
// Covers the five Play items of RegressionChecklist row 172:
//   1 buy a utility passive -> its panel card pulses (first copy, real buy path)
//   2 reroll signatures: hit = emphasize, miss = shake, ~0.1 s stagger, kind isolation
//   3 entry playback: bypass branch (waits the entry settle) + transition-latched branch
//   4 half-price discount: struck price appears + the owning passive emphasizes
//     (both halves are forced independently here for determinism; their simultaneity is a
//      production call-order property — ApplyBoardDiscount appends the outcome to the same
//      LastRollOutcomes the entry/reroll playback consumes. Observe it in the T1 entry run.)
//   5 utilityRollFeedbackEnabled = false -> total silence (positive control = case 2)
//
// STATUS: ITEMS 1-2,4-5 LIVE-VERIFIED 2026-12-06; entry timing rewritten after the
// 2026-12-06 c6b8a518 change (always waits the settle; a transition latch extends the wait).
// Case 3 is static-verified 2026-12-20, not rerun here. Item 3's real phase-entry leg (T1)
// remains pending. Never-clears backstop is settle + EntryTransitionSafetyCap (3 s).
// Case 1 was verified on a cleaned runtime deck with shelf slot 0 substituted (T3 shelf
// setup, T1 BuyFunc path) after 8 rerolls failed to offer a utility (the owned-pool was dry).
//
// Usage:
// 1. Enter Play Mode in GameScene and settle in the SHOP phase (no reroll in flight).
// 2. Paste this ENTIRE file into execute_code (compiler auto / omitted).
// 3. Wait ~14 s for [PROBE DONE], then read_console filtered on "[PROBE".
// 4. Case 1 mutates the shop (buys one passive) and runs last; it is not restored.
//
// Case map (tiers per unity-playmode-verify §2.1):
//   1 T1  2 T3 via the public playback hook  3 T2 hook + T3 latch (T1 phase-entry pending)
//   4 T3  5 T3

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
ShopUXManager ux = ShopUXManager.Instance;
if (shop == null || ux == null)
{
	UnityEngine.Debug.Log("[PROBE FAIL] ShopManager.me / ShopUXManager.Instance is null");
	return 1;
}
if (shop.gamePhaseRef == null || shop.gamePhaseRef.currentGamePhase != EnumStorage.GamePhase.Shop)
{
	UnityEngine.Debug.Log("[PROBE FAIL] Not in the Shop phase — this probe is shop-scoped");
	return 1;
}

int pass = 0, fail = 0, skip = 0;

// ==========================================
// 1. Tracks + sampler (one entry per target per frame)
// ==========================================
var targets = new System.Collections.Generic.List<UnityEngine.GameObject>();
var baseScales = new System.Collections.Generic.List<UnityEngine.Vector3>();
var sampleT = new System.Collections.Generic.List<System.Collections.Generic.List<float>>();
var sampleS = new System.Collections.Generic.List<System.Collections.Generic.List<UnityEngine.Vector3>>();
var sampleR = new System.Collections.Generic.List<System.Collections.Generic.List<float>>();
bool detectionProven = false;

void Track(UnityEngine.GameObject go)
{
	targets.Add(go);
	baseScales.Add(go != null ? go.transform.localScale : UnityEngine.Vector3.zero);
	sampleT.Add(new System.Collections.Generic.List<float>());
	sampleS.Add(new System.Collections.Generic.List<UnityEngine.Vector3>());
	sampleR.Add(new System.Collections.Generic.List<float>());
}

void ClearTracks()
{
	targets.Clear();
	baseScales.Clear();
	sampleT.Clear();
	sampleS.Clear();
	sampleR.Clear();
}

System.Collections.IEnumerator Sample(float seconds)
{
	float end = UnityEngine.Time.unscaledTime + seconds;
	while (UnityEngine.Time.unscaledTime < end)
	{
		float now = UnityEngine.Time.unscaledTime;
		for (int i = 0; i < targets.Count; i++)
		{
			if (targets[i] == null) continue;
			sampleT[i].Add(now);
			sampleS[i].Add(targets[i].transform.localScale);
			sampleR[i].Add(UnityEngine.Mathf.DeltaAngle(0f, targets[i].transform.localEulerAngles.z));
		}
		yield return null;
	}
}

System.Collections.IEnumerator Settle(float seconds)
{
	ClearTracks();
	yield return new UnityEngine.WaitForSecondsRealtime(seconds);
}

// ==========================================
// 2. Signature readers (ratio-based; see SKILL.md 5.1 panel-scale normalization)
// ==========================================
float PeakScaleRatio(int i)
{
	float peak = 0f;
	for (int k = 0; k < sampleS[i].Count; k++)
	{
		float ratio = baseScales[i].magnitude > 0.0001f
			? sampleS[i][k].magnitude / baseScales[i].magnitude
			: 1f;
		if (ratio > peak) peak = ratio;
	}
	return peak;
}

float MaxAbsRotZ(int i)
{
	float max = 0f;
	for (int k = 0; k < sampleR[i].Count; k++) max = UnityEngine.Mathf.Max(max, UnityEngine.Mathf.Abs(sampleR[i][k]));
	return max;
}

float EndScaleRatio(int i)
{
	if (sampleS[i].Count == 0 || baseScales[i].magnitude <= 0.0001f) return 1f;
	return sampleS[i][sampleS[i].Count - 1].magnitude / baseScales[i].magnitude;
}

float ScaleOnset(int i, float eps)
{
	for (int k = 0; k < sampleS[i].Count; k++)
	{
		float ratio = baseScales[i].magnitude > 0.0001f
			? sampleS[i][k].magnitude / baseScales[i].magnitude
			: 1f;
		if (UnityEngine.Mathf.Abs(ratio - 1f) > eps) return sampleT[i][k];
	}
	return -1f;
}

float RotOnset(int i, float eps)
{
	for (int k = 0; k < sampleR[i].Count; k++)
	{
		if (UnityEngine.Mathf.Abs(sampleR[i][k]) > eps) return sampleT[i][k];
	}
	return -1f;
}

void Assert(bool ok, string id, string detail)
{
	if (ok)
	{
		pass++;
		UnityEngine.Debug.Log("[PROBE PASS] " + id + " | " + detail);
	}
	else
	{
		fail++;
		UnityEngine.Debug.Log("[PROBE FAIL] " + id + " | " + detail);
	}
}

void Skip(string id, string reason)
{
	skip++;
	UnityEngine.Debug.Log("[PROBE SKIP] " + id + " | " + reason);
}

// ==========================================
// 3. Object helpers
// ==========================================
System.Collections.Generic.List<UnityEngine.GameObject> OwnedCards()
{
	var list = new System.Collections.Generic.List<UnityEngine.GameObject>();
	if (ux.SpawnedUtilityCards == null) return list;
	for (int i = 0; i < ux.SpawnedUtilityCards.Count; i++)
	{
		UnityEngine.GameObject go = ux.SpawnedUtilityCards[i];
		if (go == null) continue;
		CardPhysObjScript phys = go.GetComponent<CardPhysObjScript>();
		CardScript cs = phys != null ? phys.cardImRepresenting : null;
		if (cs != null && cs.IsUtilityPassive) list.Add(go);
	}
	return list;
}

CardScript ScriptOf(UnityEngine.GameObject go)
{
	CardPhysObjScript phys = go != null ? go.GetComponent<CardPhysObjScript>() : null;
	return phys != null ? phys.cardImRepresenting : null;
}

EnumStorage.UtilityKind KindOf(UnityEngine.GameObject go)
{
	CardScript cs = ScriptOf(go);
	return cs != null ? cs.utilityKind : EnumStorage.UtilityKind.None;
}

System.Collections.Generic.List<EnumStorage.UtilityKind> DistinctKinds(System.Collections.Generic.List<UnityEngine.GameObject> cards)
{
	var kinds = new System.Collections.Generic.List<EnumStorage.UtilityKind>();
	for (int i = 0; i < cards.Count; i++)
	{
		EnumStorage.UtilityKind k = KindOf(cards[i]);
		if (k != EnumStorage.UtilityKind.None && !kinds.Contains(k)) kinds.Add(k);
	}
	return kinds;
}

UnityEngine.GameObject FindOwnedByType(string cardTypeId)
{
	if (string.IsNullOrEmpty(cardTypeId)) return null;
	for (int i = ux.SpawnedUtilityCards.Count - 1; i >= 0; i--)
	{
		UnityEngine.GameObject go = ux.SpawnedUtilityCards[i];
		if (go == null) continue;
		CardScript cs = ScriptOf(go);
		if (cs != null && cs.cardTypeID == cardTypeId) return go;
	}
	return null;
}

ShopBoardPipeline.RollOutcome Outcome(EnumStorage.UtilityKind kind, string cardTypeId, bool fired)
{
	return new ShopBoardPipeline.RollOutcome
	{
		kind = kind,
		sourceCardTypeId = cardTypeId,
		attempted = true,
		fired = fired
	};
}

string ReadPriceText(UnityEngine.GameObject card)
{
	if (card == null) return null;
	PhysButton[] buttons = card.GetComponentsInChildren<PhysButton>(true);
	for (int i = 0; i < buttons.Length; i++)
	{
		if (buttons[i] != null && buttons[i].label != null
			&& !string.IsNullOrEmpty(buttons[i].label.text) && buttons[i].label.text.Contains("$"))
		{
			return buttons[i].label.text;
		}
	}
	return null;
}

bool IsMeterCard(CardScript cs)
{
	if (cs == null) return false;
	return cs.GetComponentInChildren<DeckSizeIncreaseEffect>(true) != null
		|| cs.GetComponentInChildren<UpgradeCapIncreaseEffect>(true) != null
		|| cs.GetComponentInChildren<HpMaxIncreaseEffect>(true) != null;
}

// ==========================================
// 4. Case 2 — roll signatures (hit / miss / isolation / stagger)
// ==========================================
System.Collections.IEnumerator CaseRollSignatures()
{
	var owned = OwnedCards();
	var kinds = DistinctKinds(owned);
	if (kinds.Count == 0)
	{
		Skip("SHOP-ROLL-2", "no owned utility passives — own one before running this probe");
		yield break;
	}

	EnumStorage.UtilityKind hitKind = kinds[0];
	EnumStorage.UtilityKind missKind = kinds.Count > 1 ? kinds[1] : EnumStorage.UtilityKind.None;

	yield return Settle(1.0f);
	ClearTracks();
	for (int i = 0; i < owned.Count; i++) Track(owned[i]);

	var outcomes = new System.Collections.Generic.List<ShopBoardPipeline.RollOutcome>();
	outcomes.Add(Outcome(hitKind, null, true));
	if (missKind != EnumStorage.UtilityKind.None) outcomes.Add(Outcome(missKind, null, false));

	ux.PlayUtilityRollFeedback(outcomes);
	yield return Sample(1.2f);

	int hitCards = 0;
	for (int i = 0; i < targets.Count; i++)
	{
		EnumStorage.UtilityKind k = KindOf(targets[i]);
		float peak = PeakScaleRatio(i);
		float rot = MaxAbsRotZ(i);
		if (k == hitKind)
		{
			hitCards++;
			Assert(peak >= 1.05f, "SHOP-ROLL-2a hit=emphasize",
				"kind=" + k + " idx=" + i + " peakRatio=" + peak.ToString("F2") + " (>=1.05)");
			if (peak >= 1.05f) detectionProven = true;
		}
		else if (missKind != EnumStorage.UtilityKind.None && k == missKind)
		{
			CardPhysObjScript missPhys = targets[i].GetComponent<CardPhysObjScript>();
			float authoredShake = missPhys != null ? missPhys.customShakeAngle : 15f;
			float shakeThreshold = UnityEngine.Mathf.Max(1.0f, authoredShake * 0.5f);
			Assert(rot >= shakeThreshold, "SHOP-ROLL-2b miss=shake",
				"kind=" + k + " idx=" + i + " maxRotZ=" + rot.ToString("F2") + "deg (>= " + shakeThreshold.ToString("F2")
				+ ", authored=" + authoredShake.ToString("F2") + "deg)");
		}
		else
		{
			Assert(peak < 1.02f && rot < 1f, "SHOP-ROLL-2c isolation",
				"kind=" + k + " idx=" + i + " peakRatio=" + peak.ToString("F2") + " maxRotZ=" + rot.ToString("F2")
				+ "deg (must stay at rest)");
		}
	}

	if (missKind == EnumStorage.UtilityKind.None)
	{
		Skip("SHOP-ROLL-2b", "only one utility kind owned — miss/shake half untestable");
	}

	// The playback staggers across its WHOLE spatial plays list (hit and miss interleaved),
	// so collect every moving card, not just the hit kind: a per-kind list doubles each gap.
	var onsets = new System.Collections.Generic.List<float>();
	for (int i = 0; i < targets.Count; i++)
	{
		float onset = ScaleOnset(i, 0.02f);
		float rotOnset = RotOnset(i, 1f);
		if (onset < 0f || (rotOnset >= 0f && rotOnset < onset)) onset = rotOnset;
		if (onset >= 0f) onsets.Add(onset);
	}
	onsets.Sort();
	if (onsets.Count < 2)
	{
		Skip("SHOP-ROLL-2d stagger", "no motion onset detected on 2+ cards — see 2a/2b results");
		yield break;
	}
	float expected = ux.utilityFeedbackStagger;
	float frame = UnityEngine.Mathf.Max(0.0167f, UnityEngine.Time.unscaledDeltaTime) * 1.5f;
	for (int i = 1; i < onsets.Count; i++)
	{
		float gap = onsets[i] - onsets[i - 1];
		Assert(gap >= expected * 0.5f && gap <= expected * 2f + frame, "SHOP-ROLL-2d stagger",
			"gap" + i + "=" + gap.ToString("F3") + "s expected~" + expected.ToString("F3") + "s (+" + frame.ToString("F3") + ")");
	}
}

// ==========================================
// 5. Case 4 — discount strike + owning-passive emphasize
// ==========================================
System.Collections.IEnumerator CaseDiscount()
{
	// 4a/4b: force one board discount and read the price render path.
	UnityEngine.GameObject shelfGo = null;
	CardScript shelfScript = null;
	UnityEngine.GameObject controlGo = null;
	CardPhysObjScript[] all = UnityEngine.Object.FindObjectsByType<CardPhysObjScript>(UnityEngine.FindObjectsSortMode.None);
	for (int i = 0; i < all.Length; i++)
	{
		CardPhysObjScript phys = all[i];
		if (phys == null || phys.shopItemIndex < 0 || phys.cardImRepresenting == null) continue;
		if (!phys.isFaceUp) continue;
		ShopCardView view = phys.GetComponent<ShopCardView>();
		if (view != null && view.suppressPriceDisplay) continue; // stacked copy: no price block
		if (shelfGo == null)
		{
			shelfGo = phys.gameObject;
			shelfScript = phys.cardImRepresenting;
			continue;
		}
		if (controlGo == null && shop.GetBoardDiscount(phys.cardImRepresenting) == 0)
		{
			controlGo = phys.gameObject; // undiscounted control for the plain "$N" assertion
		}
	}

	if (shelfGo == null || shelfScript == null)
	{
		Skip("SHOP-ROLL-4a strike-text", "no physical shelf card found");
	}
	else
	{
		System.Reflection.FieldInfo dictField = typeof(ShopManager).GetField(
			"_boardDiscounts",
			System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
		var dict = dictField != null
			? dictField.GetValue(shop) as System.Collections.Generic.Dictionary<CardScript, int>
			: null;

		if (dict == null)
		{
			Skip("SHOP-ROLL-4a strike-text", "_boardDiscounts dictionary not reachable");
		}
		else
		{
			int off = UnityEngine.Mathf.Max(1, shop.GetCardPrice(shelfScript) / 2);
			bool hadPrevious = dict.TryGetValue(shelfScript, out int previousOff);
			dict[shelfScript] = off;
			yield return null; // let ShopCardView.UpdatePriceDisplay render the branch
			yield return null;

			string priceText = ReadPriceText(shelfGo);
			Assert(priceText != null && priceText.Contains("<s>$"), "SHOP-ROLL-4a strike-text",
				"type=" + shelfScript.cardTypeID + " text=" + (priceText ?? "<null>") + " (expects \"<s>$...\")");

			bool lineVisible = false;
			PriceStrikeLine[] lines = shelfGo.GetComponentsInChildren<PriceStrikeLine>(true);
			for (int i = 0; i < lines.Length; i++)
			{
				UnityEngine.Renderer renderer = lines[i] != null ? lines[i].GetComponent<UnityEngine.Renderer>() : null;
				if (renderer != null && renderer.enabled) lineVisible = true;
			}
			Assert(lineVisible, "SHOP-ROLL-4b strike-line",
				"type=" + shelfScript.cardTypeID + " rendererEnabled=" + lineVisible
				+ " (hidden while the pointer is over the price button)");

			if (controlGo != null)
			{
				string controlText = ReadPriceText(controlGo);
				Assert(controlText != null && !controlText.Contains("<s>"), "SHOP-ROLL-4a2 strike-isolation",
					"control=" + (ScriptOf(controlGo) != null ? ScriptOf(controlGo).cardTypeID : "?")
					+ " text=" + (controlText ?? "<null>") + " (must be plain)");
			}
			else
			{
				Skip("SHOP-ROLL-4a2 strike-isolation", "no second undiscounted shelf card");
			}

			if (hadPrevious) dict[shelfScript] = previousOff;
			else dict.Remove(shelfScript); // restore the forced branch
		}
	}

	// 4c: a discount outcome emphasizes the owning passive, matched by typeID.
	var owned = OwnedCards();
	UnityEngine.GameObject owner = null;
	for (int i = 0; i < owned.Count; i++)
	{
		if (KindOf(owned[i]) == EnumStorage.UtilityKind.RerollDiscount)
		{
			owner = owned[i];
			break;
		}
	}
	if (owner == null)
	{
		Skip("SHOP-ROLL-4c discount-emphasize", "no owned RerollDiscount passive");
		yield break;
	}

	CardScript ownerScript = ScriptOf(owner);
	if (ownerScript == null || string.IsNullOrEmpty(ownerScript.cardTypeID))
	{
		Skip("SHOP-ROLL-4c discount-emphasize", "owning passive has no cardTypeID");
		yield break;
	}

	yield return Settle(0.8f);
	ClearTracks();
	Track(owner);
	var outcomes = new System.Collections.Generic.List<ShopBoardPipeline.RollOutcome>();
	outcomes.Add(Outcome(EnumStorage.UtilityKind.RerollDiscount, ownerScript.cardTypeID, true));
	ux.PlayUtilityRollFeedback(outcomes);
	yield return Sample(0.8f);
	Assert(PeakScaleRatio(0) >= 1.05f, "SHOP-ROLL-4c discount-emphasize",
		"type=" + ownerScript.cardTypeID + " peakRatio=" + PeakScaleRatio(0).ToString("F2") + " (>=1.05)");
}

// ==========================================
// 6. Case 5 — flag off = total silence
// ==========================================
System.Collections.IEnumerator CaseFlagOff()
{
	var owned = OwnedCards();
	var kinds = DistinctKinds(owned);
	if (kinds.Count == 0)
	{
		Skip("SHOP-ROLL-5 flag-off silence", "no owned utility passives");
		yield break;
	}

	EnumStorage.UtilityKind hitKind = kinds[0];
	EnumStorage.UtilityKind missKind = kinds.Count > 1 ? kinds[1] : EnumStorage.UtilityKind.None;

	yield return Settle(0.8f);
	bool previous = ux.utilityRollFeedbackEnabled;
	try
	{
		ux.utilityRollFeedbackEnabled = false;

		ClearTracks();
		for (int i = 0; i < owned.Count; i++) Track(owned[i]);

		var outcomes = new System.Collections.Generic.List<ShopBoardPipeline.RollOutcome>();
		outcomes.Add(Outcome(hitKind, null, true));
		if (missKind != EnumStorage.UtilityKind.None) outcomes.Add(Outcome(missKind, null, false));

		ux.PlayUtilityRollFeedback(outcomes);       // T2 hook
		ux.PlayUtilityRollFeedbackEntry(outcomes);  // T2 hook, entry settle
		CardScript first = ScriptOf(owned[0]);
		if (first != null) ux.PulsePlayerCard(first); // T2 hook, buy pulse

		yield return Sample(0.9f);

		bool silent = true;
		for (int i = 0; i < targets.Count; i++)
		{
			if (PeakScaleRatio(i) >= 1.02f || MaxAbsRotZ(i) >= 1f) silent = false;
		}
		Assert(silent, "SHOP-ROLL-5 flag-off silence",
			"cards=" + targets.Count + " (scale dev < 0.02 and rotZ < 1deg)"
			+ (detectionProven ? "" : " — WARNING: no positive control in this session"));
	}
	finally
	{
		ux.utilityRollFeedbackEnabled = previous;
	}
}

// ==========================================
// 7. Case 3 — entry playback: settle floor + transition-latched wait
// ==========================================
System.Collections.IEnumerator CaseEntry()
{
	var owned = OwnedCards();
	var kinds = DistinctKinds(owned);
	if (kinds.Count == 0)
	{
		Skip("SHOP-ROLL-3 entry", "no owned utility passives");
		yield break;
	}
	if (PhaseTransitionDriver.IsTransitioning)
	{
		Skip("SHOP-ROLL-3 entry", "a real transition is already running — rerun on a settled shop");
		yield break;
	}

	EnumStorage.UtilityKind kind = kinds[0];
	var outcomes = new System.Collections.Generic.List<ShopBoardPipeline.RollOutcome>();
	outcomes.Add(Outcome(kind, null, true));

	// 3a: bypass branch — no transition still waits the full entry settle.
	yield return Settle(0.8f);
	ClearTracks();
	Track(owned[0]);
	float t0 = UnityEngine.Time.unscaledTime;
	ux.PlayUtilityRollFeedbackEntry(outcomes);
	yield return Sample(0.8f);
	float onset = ScaleOnset(0, 0.02f);
	float delay = onset >= 0f ? onset - t0 : -1f;
	float settle = ux.utilityRollFeedbackEntryDelay;
	Assert(delay >= settle - 0.12f && delay <= settle + 0.25f, "SHOP-ROLL-3a entry-settle",
		"delay=" + delay.ToString("F3") + "s expected~" + settle.ToString("F3") + "s (unconditional settle)");

	// 3b: transition-latched branch — the latch keeps the coroutine waiting beyond the settle.
	if (PhaseTransitionDriver.Me == null)
	{
		Skip("SHOP-ROLL-3b entry-transition-wait", "PhaseTransitionDriver absent (transitions disabled/headless)");
		yield break;
	}
	System.Reflection.FieldInfo latch = typeof(PhaseTransitionDriver).GetField(
		"_transitioning",
		System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
	if (latch == null)
	{
		Skip("SHOP-ROLL-3b entry-transition-wait", "_transitioning field not found");
		yield break;
	}

	yield return Settle(0.8f);
	bool previousLatch = (bool)latch.GetValue(PhaseTransitionDriver.Me);
	latch.SetValue(PhaseTransitionDriver.Me, true); // T3: force the latch for the wait loop
	ClearTracks();
	Track(owned[0]);
	float t1 = UnityEngine.Time.unscaledTime;
	ux.PlayUtilityRollFeedbackEntry(outcomes);
	try
	{
		yield return Sample(0.9f);
	}
	finally
	{
		latch.SetValue(PhaseTransitionDriver.Me, previousLatch);
	}
	yield return Sample(1.2f);

	float onset2 = ScaleOnset(0, 0.02f);
	float delay2 = onset2 >= 0f ? onset2 - t1 : -1f;
	Assert(delay2 >= settle + 0.2f, "SHOP-ROLL-3b entry-transition-wait",
		"delay=" + delay2.ToString("F3") + "s > settle=" + settle.ToString("F3") + "s (latch held for 0.9 s)");
}

// ==========================================
// 8. Case 1 — buy pulse (T1, destructive: runs last)
// ==========================================
System.Collections.IEnumerator CaseBuyPulse()
{
	if (shop.currentShopItemDeckRef == null || shop.currentShopItemDeckRef.deck == null)
	{
		Skip("SHOP-ROLL-1 buy-pulse", "shop board deck is null");
		yield break;
	}

	var shelf = shop.currentShopItemDeckRef.deck;
	int index = -1;
	CardScript bought = null;
	for (int i = 0; i < shelf.Count; i++)
	{
		CardScript cs = shelf[i] != null ? shelf[i].GetComponent<CardScript>() : null;
		if (cs != null && cs.isPassive && cs.utilityKind != EnumStorage.UtilityKind.None && !IsMeterCard(cs))
		{
			index = i;
			bought = cs;
			break;
		}
	}
	if (index < 0 || bought == null)
	{
		Skip("SHOP-ROLL-1 buy-pulse", "no utility passive on the current shelf");
		yield break;
	}

	var owned = OwnedCards();
	UnityEngine.GameObject control = null;
	for (int i = 0; i < owned.Count; i++)
	{
		CardScript cs = ScriptOf(owned[i]);
		if (cs != null && cs.cardTypeID == bought.cardTypeID)
		{
			Skip("SHOP-ROLL-1 buy-pulse", "already owns " + bought.cardTypeID
				+ " — the first-copy claim needs a fresh shop");
			yield break;
		}
		if (control == null) control = owned[i]; // negative control: must stay at rest
	}

	int price = shop.GetEffectiveBuyPrice(bought);
	if (shop.purse == null || shop.purse.value < price)
	{
		Skip("SHOP-ROLL-1 buy-pulse", "purse " + (shop.purse != null ? shop.purse.value : -1)
			+ " cannot afford " + bought.cardTypeID + " ($" + price + ")");
		yield break;
	}
	if (shop.upgradeCap != null && shop.playerDeckRef != null
		&& UtilityFuncManagerScript.CountUpgradeCards(shop.playerDeckRef) >= shop.upgradeCap.value)
	{
		Skip("SHOP-ROLL-1 buy-pulse", "upgrade cap full — BuyFunc would early-return");
		yield break;
	}
	if (ShopInputGate.Blocked)
	{
		Skip("SHOP-ROLL-1 buy-pulse", "input gate blocked");
		yield break;
	}

	int purseBefore = shop.purse.value;
	yield return Settle(0.8f);

	shop.BuyFunc(index);

	UnityEngine.GameObject panel = FindOwnedByType(bought.cardTypeID);
	if (panel == null)
	{
		Assert(false, "SHOP-ROLL-1 buy-pulse",
			"no panel instance for " + bought.cardTypeID + " after BuyFunc (purse=" + shop.purse.value + ")");
		yield break;
	}

	ClearTracks();
	Track(panel); // base = pre-DOTween scale (the pulse tween has not stepped this frame)
	if (control != null) Track(control);
	yield return Sample(0.8f);

	float peak = PeakScaleRatio(0);
	float end = EndScaleRatio(0);
	Assert(peak >= 1.05f && UnityEngine.Mathf.Abs(end - 1f) <= 0.05f, "SHOP-ROLL-1 buy-pulse",
		"type=" + bought.cardTypeID + " peakRatio=" + peak.ToString("F2")
		+ " endRatio=" + end.ToString("F2") + " (peak>=1.05, end~1.00)");
	if (control != null)
	{
		Assert(PeakScaleRatio(1) < 1.02f, "SHOP-ROLL-1b buy-pulse isolation",
			"control type=" + (ScriptOf(control) != null ? ScriptOf(control).cardTypeID : "?")
			+ " peakRatio=" + PeakScaleRatio(1).ToString("F2") + " (must stay at rest)");
	}
	else
	{
		Skip("SHOP-ROLL-1b buy-pulse isolation", "no other owned utility card for a control");
	}
	UnityEngine.Debug.Log("[PROBE NOTE] shop mutated: bought " + bought.cardTypeID
		+ ", purse " + purseBefore + " -> " + shop.purse.value + " (not restored)");
}

// ==========================================
// 9. Run order: non-destructive first, buy last
// ==========================================
System.Collections.IEnumerator RunProbes()
{
	float gateWait = 0f;
	while (ShopInputGate.Blocked && gateWait < 10f)
	{
		gateWait += UnityEngine.Time.unscaledDeltaTime;
		yield return null;
	}
	if (ShopInputGate.Blocked)
	{
		Skip("SHOP-ROLL-preflight", "ShopInputGate still blocked after 10 s");
		UnityEngine.Debug.Log("[PROBE DONE] pass=0 fail=0 skip=1");
		yield break;
	}

	ux.RestoreAllEnlargedCards();
	yield return Settle(1.0f);

	yield return CaseRollSignatures();
	yield return CaseDiscount();
	yield return CaseFlagOff();
	yield return CaseEntry();
	yield return CaseBuyPulse();

	UnityEngine.Debug.Log("[PROBE COVERAGE] item1=T1 item2=T3(+T2) "
		+ "item3=T2+T3 (T1 phase-entry still pending) item4=T3 item5=T3");
	UnityEngine.Debug.Log("[PROBE DONE] pass=" + pass + " fail=" + fail + " skip=" + skip);
}

ux.StartCoroutine(RunProbes());
UnityEngine.Debug.Log("[PROBE START] shop roll-feedback probe running; wait for [PROBE DONE]");
return 0;
