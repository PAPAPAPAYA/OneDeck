using System;
using System.Collections.Generic;
using DefaultNamespace.Managers;
using TestWriteRead;
using UnityEngine;

/// <summary>
/// World-space opponent-select page builder (plan plan-opponent-select-page-2026-10-06
/// §4.3, 2026-10-10 revision): instantiates one OpponentSelectPanel v2 per ghost
/// candidate at the layout-plan measured positions (side-by-side, single candidate
/// centered), fills each panel from its candidate (key cards per
/// <see cref="OpponentKeyCardSelector"/>, username / hpMax on the enemy plate,
/// bountyPlaceholder on the select button) and pairs the page's input block. The panel
/// visual identity lives entirely in the prefab — this class only pushes strings and
/// actions (binder doctrine). Picks are reported through <see cref="onPicked"/>; the
/// transition wiring (ConsumeCandidate + leg2) is S3.
/// </summary>
public class OpponentSelectPage : MonoBehaviour
{
	// Layout plan §2 measured page-local positions (wu).
	public const float PanelPitchX = 4.90f;
	public const float PanelY = 0.36f;

	private const string RootName = "Opponent Select Page";

	public static OpponentSelectPage Instance { get; private set; }

	/// <summary>Index into Candidates — wired by the S3 transition (Consume + leg2).</summary>
	public Action<int> onPicked;

	public readonly List<OpponentSelectPanel> PanelViews = new List<OpponentSelectPanel>();
	public readonly List<OpponentDeckEntry> Candidates = new List<OpponentDeckEntry>();
	/// <summary>Per panel: the slate's victory bounty (parallel to Candidates; 0 = no payout).</summary>
	public readonly List<int> Bounties = new List<int>();
	/// <summary>Per panel: the instantiated key-card faces (null where a slot stayed empty) — S3 takeoff origins.</summary>
	public readonly List<GameObject[]> KeyCardFaces = new List<GameObject[]>();

	private readonly List<FaceRestPose> _faceRestPoses = new List<FaceRestPose>();
	private bool _holdsCombatBlock;
	/// <summary>F9 (2026-11-29): one-shot guard — Picked must never launch leg2 twice.</summary>
	private bool _pickConsumed;

	private struct FaceRestPose
	{
		public ShopCardView View;
		public Vector3 Position;
		public Vector3 Scale;

		public FaceRestPose(ShopCardView view, Vector3 position, Vector3 scale)
		{
			View = view;
			Position = position;
			Scale = scale;
		}
	}

	/// <summary>The picked panel's enemy plate root — the S3 leg2 flight object.</summary>
	public Transform PickedPlate { get; private set; }
	/// <summary>The picked panel's key-card faces — the S3 spawn-at-takeoff origins.</summary>
	public GameObject[] PickedFaces { get; private set; }

	/// <summary>
	/// Leg2 preparation (driver, at pick): records the flight objects (the picked panel's
	/// enemy plate + key-card faces). 2026-11-29 fix1: the panels are NO LONGER hidden —
	/// the page stays mounted as fixed world content and the leg2 camera travel (one full
	/// page up) carries it out through the viewport's bottom edge naturally; only the plate
	/// flies and the claimed faces hide at their clone takeoff ticks (FaceToHide in the
	/// driver's delayed calls). The page teardown happens after landing, when the whole
	/// page is already off-viewport. 2026-11-30 revision B (user Play finding): NO button
	/// is dimmed here either — the pick-time both-button disabled dim read as a pressed-
	/// state cross-panel reaction; the one-shot pick is enforced by the synchronous
	/// in-stack ShopInputGate.Block (leg2 launch) + the _pickConsumed flag alone.
	/// </summary>
	// VISUAL-FIX(2026-11-29): the selection page vanished in a hard cut at the pick.
	//   Cause:    PrepareLeg2Flights SetActive(false)'d the unpicked panels and the picked
	//             panel's panelBg/selectButton — everything not flying was removed in a
	//             single frame while the camera was still parked on the selection page.
	//   Affects:  OpponentSelectPage.PrepareLeg2Flights only. The plate flight, the face
	//             claim/hide-at-takeoff, the dwell gates (FlightInProgress / ShopInputGate)
	//             and the landing teardown are untouched.
	//   Regress:  Selection leg2: the whole page (unpicked panels included) scrolls out
	//             through the screen's bottom edge with the camera (the travel is exactly
	//             one page = 2*ortho, so the page is fully off-viewport by landing and the
	//             teardown is invisible); buttons keep their authored look while the page
	//             exits (revision B — no pick-time dim); hover stays gated by
	//             FlightInProgress during the travel.
	//   Related:  plan-opponent-select-page-2026-10-06.md §4.4, docs/RegressionChecklist.md rows 166/167
	public void PrepareLeg2Flights(int pickedIndex)
	{
		if (pickedIndex < 0 || pickedIndex >= PanelViews.Count) return;
		OpponentSelectPanel view = PanelViews[pickedIndex];
		if (view == null) return;
		PickedPlate = view.plateNameBinding != null ? view.plateNameBinding.transform : null;
		PickedFaces = pickedIndex < KeyCardFaces.Count ? KeyCardFaces[pickedIndex] : null;
	}

	/// <summary>
	/// §4.5 bypass decision, single source for the S3 driver branch: the select page runs
	/// only when both masters allow it, no debug deck is forced, and the cache holds at
	/// least one candidate. The peek happens ONCE here — the same list must flow into
	/// <see cref="Bootstrap"/> so the page shows exactly what the decision saw
	/// (PeekSlate randomizes per call). battleCount feeds the authored target curve.
	/// </summary>
	public static bool TryPeekForSession(int sessionNum, int battleCount,
		out List<OpponentDeckEntry> candidates, out List<int> bounties)
	{
		candidates = null;
		bounties = null;
		PhaseTransitionConfigSO cfg = PhaseTransitionConfigSO.Me;
		if (cfg == null || !cfg.enabled || !cfg.selectionPageEnabled) return false;
		if (!PhaseTransitionDriver.Available) return false;  // batch / overrideCombatSeed / NullVisuals
		if (DeckSaver.Me != null && DeckSaver.Me.useDebugEnemyDeck) return false;
		List<int> slateBounties;
		int runNumber = OpponentDeckCache.ResolveRunNumber();
		candidates = OpponentDeckCache.PeekSlate(sessionNum, battleCount, cfg.selectionCandidateCount,
			OpponentMatchingConfigSO.Me, out slateBounties, runNumber: runNumber);
		bounties = slateBounties;
		return candidates != null && candidates.Count > 0;
	}

	/// <summary>Legacy peek without a battle count (curve start) and without bounties.</summary>
	public static bool TryPeekForSession(int sessionNum, out List<OpponentDeckEntry> candidates)
	{
		List<int> bounties;
		return TryPeekForSession(sessionNum, 0, out candidates, out bounties);
	}

	/// <summary>
	/// Build (or rebuild) the page from an already-peeked candidate list. pageY is the
	/// page-local origin in world space (S3 passes the selection-page Y; editor probes
	/// pass 0). Activates and input-blocks the page before returning.
	/// </summary>
	public static OpponentSelectPage Bootstrap(List<OpponentDeckEntry> candidates, float pageY)
	{
		return Bootstrap(candidates, null, pageY);
	}

	/// <summary>Slate bootstrap: bounties is parallel to candidates (null = cfg.bountyPlaceholder).</summary>
	public static OpponentSelectPage Bootstrap(List<OpponentDeckEntry> candidates, List<int> bounties, float pageY)
	{
		if (candidates == null || candidates.Count == 0) return null;
		PhaseTransitionConfigSO cfg = PhaseTransitionConfigSO.Me;
		if (cfg == null || cfg.opponentSelectPanelPrefab == null)
		{
			TestManager.LogWarning("[OpponentSelectPage] config or panel prefab missing — select page skipped");
			return null;
		}

		TeardownStatic();
		GameObject rootGo = new GameObject(RootName);
		rootGo.SetActive(false);
		Instance = rootGo.AddComponent<OpponentSelectPage>();
		rootGo.transform.position = new Vector3(0f, pageY, 0f);
		Instance.Build(candidates, bounties, cfg);
		Instance.Show();
		return Instance;
	}

	/// <summary>Static teardown: unblocks input and destroys the page (idempotent).</summary>
	public static void TeardownStatic()
	{
		if (Instance == null) return;
		Instance.Hide();
		Instance.onPicked = null;
		UnityEngine.Object.Destroy(Instance.gameObject);
		Instance = null;
	}

	public void Show()
	{
		gameObject.SetActive(true);
		if (CombatManager.Me != null)
		{
			CombatManager.Me.BlockInput(this);
			_holdsCombatBlock = true;
		}
	}

	public void Hide()
	{
		ReleaseDwellInputHold();
		gameObject.SetActive(false);
	}

	/// <summary>
	/// Dwell release (plan §4.4, 2026-11-26): the page held a CombatManager input block for
	/// its whole lifetime, which kept IsHoverBlockedByCombatState true — hover could never
	/// BEGIN on the selection page (the tooltip never appeared). The block only matters
	/// during the two camera flights (leg2 blocks via the driver's own requester); release
	/// it when the dwell starts and let the flag keep the Block/Unblock pair honest — the
	/// counter does not track requesters, EnterCombat's ResetInputBlock already cleared it,
	/// and Hide must not subtract again.
	/// VISUAL-FIX(2026-11-26): hover tooltip never appeared on the selection page.
	///   Cause:    Show() held CombatManager.BlockInput for the page's whole lifetime —
	///             IsHoverBlockedByCombatState stayed true through the dwell, so
	///             OnMouseEnter armed only a pending hover that never resumed.
	///   Affects:  OpponentSelectPage dwell input hold; PhaseTransitionDriver.
	///             ShopToSelectionRoutine calls this at the leg1 landing.
	///   Regress:  Selection dwell: hover tooltip shows after its delay; lift/enlarge run
	///             (ShopCardView gates on FlightInProgress/ShopInputGate); leg2 re-blocks
	///             via the driver's own requester; Teardown with a released hold subtracts
	///             nothing; combat InputBlockCount unpolluted (test-pinned).
	///   Related:  plans/plan-opponent-select-page-2026-10-06.md §4.4, docs/RegressionChecklist.md row 161
	/// </summary>
	public void ReleaseDwellInputHold()
	{
		if (!_holdsCombatBlock) return;
		_holdsCombatBlock = false;
		if (CombatManager.Me != null) CombatManager.Me.UnblockInput(this);
	}

	/// <summary>
	/// Force every face back to its rest pose (snap, not tween): the leg2 entrance captures
	/// the takeoff origin from the live transform at least a frame later, so a mid-flight
	/// restore tween would be captured mid-pose. Enlarged faces release their gate via
	/// RestoreCard; lifted faces end the lift state via NotifyTargetTaken; the recorded rest
	/// pose is then snapped directly (SetPositionImmediate kills the in-flight tween).
	/// </summary>
	public void EnsureFacesRestored()
	{
		foreach (FaceRestPose face in _faceRestPoses)
		{
			if (face.View == null) continue;
			face.View.NotifyTargetTaken();
			if (face.View.IsEnlarged) face.View.RestoreCard();
			CardPhysObjScript phys = face.View.GetComponent<CardPhysObjScript>();
			if (phys == null) continue;
			phys.SetPositionImmediate(face.Position);
			phys.SetScaleImmediate(face.Scale);
		}
	}

	private void Build(List<OpponentDeckEntry> candidates, List<int> bounties, PhaseTransitionConfigSO cfg)
	{
		int count = candidates.Count;
		for (int i = 0; i < count; i++)
		{
			// Layout plan §2: candidate 0 left, candidate 1 right, single candidate centered.
			float x = count == 1 ? 0f : (i == 0 ? -PanelPitchX : PanelPitchX);
			GameObject panelGo = UnityEngine.Object.Instantiate(cfg.opponentSelectPanelPrefab, transform);
			panelGo.name = "CandidatePanel" + i;
			panelGo.transform.localPosition = new Vector3(x, PanelY, 0f);

			// Legacy callers (no slate) keep the authored placeholder; the slate path owns it.
			int bounty = bounties != null && i < bounties.Count ? bounties[i] : cfg.bountyPlaceholder;
			OpponentSelectPanel view = panelGo.GetComponent<OpponentSelectPanel>();
			Fill(view, candidates[i], bounty);

			int index = i;  // closure over the loop variable
			if (view.selectButton != null) view.selectButton.SetWorldAction(() => Picked(index));

			PanelViews.Add(view);
			Candidates.Add(candidates[i]);
			Bounties.Add(bounty);
		}
	}

	private void Fill(OpponentSelectPanel view, OpponentDeckEntry candidate, int bounty)
	{
		// Plate: username (??? while unnamed) + the ghost's saved hpMax, entered at full.
		string username = string.IsNullOrEmpty(candidate.username) ? "???" : candidate.username;
		if (view.plateNameBinding != null) view.plateNameBinding.Apply(username, string.Empty);
		int hpMax = candidate.hpMax > 0 ? candidate.hpMax : 20;
		if (view.plateCountBindings != null)
		{
			foreach (HudCountBinding binding in view.plateCountBindings)
				binding.SetTarget(hpMax, Mathf.Max(1, hpMax));
		}

		// Key cards: rule-selected display faces replace the baked placeholders; a slot
		// without a card hides both (short-deck ruling: empty slots stay closed).
		List<CardScript> keys = OpponentKeyCardSelector.Select(ResolveDeckCards(candidate));
		var faces = new GameObject[OpponentKeyCardSelector.KeyCardCount];
		for (int slot = 0; slot < faces.Length; slot++)
		{
			Transform slotTransform = view.cardSlots != null && slot < view.cardSlots.Length ? view.cardSlots[slot] : null;
			if (slotTransform == null) continue;
			GameObject placeholder = view.placeholderCards != null && slot < view.placeholderCards.Length
				? view.placeholderCards[slot]
				: null;
			if (slot >= keys.Count)
			{
				if (placeholder != null) placeholder.SetActive(false);
				continue;
			}
			faces[slot] = CreateKeyCardFace(keys[slot], slotTransform, placeholder);
		}
		KeyCardFaces.Add(faces);

		// Bounty is paid on victory only (R1), so the label must not read as "select +$N".
		if (view.selectLabel != null) view.selectLabel.text = bounty > 0 ? "胜利 +$" + bounty : "选择";
	}

	/// <summary>
	/// Selection key-card logical instance (2026-11-26 B2 ruling, plan §4.3): the face must
	/// preview the card AS COMBAT RENDERS IT, so ownership comes from the same injection
	/// combat uses — CardFactory.CreateLogicalCard with the (enemy, owner) status refs —
	/// not from the prefab asset's serialized myStatusRef (null across the whole pool),
	/// which ApplyColor resolves through its owner branch to the OWNER version.
	/// LOAD-BEARING INVARIANT: the instance is born under an inactive root (Bootstrap
	/// deactivates the page before Build) and is deactivated immediately — the OnEnable
	/// side effects reachable from card prefabs (GameEventListener registration,
	/// CardScript's cardID claim, EffectScript/AttackResolverSource caches) must NEVER run
	/// for these preview instances; never activate them and never parent them under an
	/// active transform. Fallback: any missing dependency returns the prefab asset
	/// untouched (today's owner-version behavior) with a warning — the leg1 coroutine
	/// holds the transition latch with no fallback path, so this seam must never throw.
	/// </summary>
	public static CardScript CreateKeyCardLogical(CardScript prefabCard, Transform parent)
	{
		if (prefabCard == null) return null;
		CombatManager combat = CombatManager.Me;
		if (combat == null || combat.enemyPlayerStatusRef == null || combat.ownerPlayerStatusRef == null || CardFactory.me == null)
		{
			TestManager.LogWarning("[OpponentSelectPage] combat/factory missing — key card preview falls back to the prefab asset (owner version)");
			return prefabCard;
		}
		GameObject instance = CardFactory.me.CreateLogicalCard(prefabCard.gameObject,
			combat.enemyPlayerStatusRef, combat.ownerPlayerStatusRef, parent,
			"KeyCardLogic_" + prefabCard.GetDisplayName());
		if (instance == null)
		{
			TestManager.LogWarning("[OpponentSelectPage] logical instance failed — key card preview falls back to the prefab asset (owner version)");
			return prefabCard;
		}
		instance.SetActive(false);
		return instance.GetComponent<CardScript>();
	}

	/// <summary>
	/// One display face from the ghost's real card: PhysicalCardParent instance riding the
	/// authored placeholder transform (it carries the slot centering), prints pushed the
	/// same way CombatUXManager's spawn does, shown face-up immediately.
	/// </summary>
	private GameObject CreateKeyCardFace(CardScript cardScript, Transform slot, GameObject placeholder)
	{
		CombatUXManager ux = CombatUXManager.me;
		if (ux == null)
		{
			TestManager.LogWarning("[OpponentSelectPage] CombatUXManager missing — key card slot left empty");
			return null;
		}
		// 2026-11-29 fix2 (F5): same prefab selection as the leg2 combat clone
		// (PhaseTransitionDriver.SelectPhysicalPrefab) — a minion key card's face and its
		// combat clone share minionPhysicalPrefab, so the takeoff swap stays seamless.
		GameObject prefab = PhaseTransitionDriver.SelectPhysicalPrefab(ux, cardScript);
		if (prefab == null)
		{
			TestManager.LogWarning("[OpponentSelectPage] physicalCardPrefab missing — key card slot left empty");
			return null;
		}
		// VISUAL-FIX(2026-11-26): selection key-card faces showed the OWNER version of the
		//   card (owner palette + owner face sprite) instead of the enemy version.
		//   Cause:    cardImRepresenting was the PREFAB ASSET's CardScript — every card
		//             prefab serializes myStatusRef as null and ApplyColor resolves null
		//             through its owner branch; combat injects myStatusRef = enemy status
		//             inside CreateLogicalCard, a step the page's display-only build skipped.
		//   Affects:  OpponentSelectPage key-card faces only. The logical instances are born
		//             under the inactive page root and immediately deactivated (see
		//             CreateKeyCardLogical) — combat rendering untouched.
		//   Regress:  Selection page: every key-card face renders the enemy version
		//             (opponent sprite + OpponentCardColor); hover tooltip unchanged (field
		//             reads); leg2 face-claiming by cardTypeID still matches; <3 resolvable
		//             cards still hide their slots; null-guard fallback keeps working.
		//   Related:  plans/plan-opponent-select-page-2026-10-06.md §4.3, docs/RegressionChecklist.md row 160
		CardScript logical = CreateKeyCardLogical(cardScript, transform);
		GameObject face = UnityEngine.Object.Instantiate(prefab, slot);
		face.name = "KeyCardFace_" + cardScript.GetDisplayName();
		if (placeholder != null)
		{
			face.transform.localPosition = placeholder.transform.localPosition;
			face.transform.localRotation = placeholder.transform.localRotation;
			face.transform.localScale = placeholder.transform.localScale;
			placeholder.SetActive(false);
		}

		CardPhysObjScript phys = face.GetComponent<CardPhysObjScript>();
		if (phys != null)
		{
			phys.cardImRepresenting = logical;
			if (phys.cardNamePrint != null) phys.cardNamePrint.text = logical.GetDisplayName();
			if (phys.cardDescPrint != null) phys.cardDescPrint.text = logical.GetCardDescForDisplay();
			phys.RefreshAttackDisplay();
			phys.SetFaceUp(true, false);
			// Shop-parity interactions (2026-11-26 ruling): the face rides the SAME
			// ShopCardView hover-lift + click-enlarge systems as the shelf — identical feel
			// by construction. Price display suppressed (selection faces never transact).
			// The phys rest pose is seeded IMMEDIATELY (SetTarget* would run a 0.4s tween in
			// the inactive hierarchy and block lift arming via IsPositionTweenPlaying):
			// lift/enlarge capture their rest pose from TargetPosition/TargetScale, which a
			// directly-placed face never sets otherwise.
			phys.SetPositionImmediate(face.transform.position);
			phys.SetScaleImmediate(face.transform.localScale);
			ShopCardView view = face.AddComponent<ShopCardView>();
			view.suppressPriceDisplay = true;
			_faceRestPoses.Add(new FaceRestPose(view, face.transform.position, face.transform.localScale));
		}
		return face;
	}

	/// <summary>Ghost cardTypeIDs → resolved CardScripts (unresolvable ids are skipped; the pick-time populate guards the whole deck).</summary>
	private static List<CardScript> ResolveDeckCards(OpponentDeckEntry candidate)
	{
		var cards = new List<CardScript>();
		if (candidate == null || candidate.cardTypeIDs == null) return cards;
		DeckSaver saver = DeckSaver.Me;
		foreach (string typeID in candidate.cardTypeIDs)
		{
			if (string.IsNullOrEmpty(typeID)) continue;
			GameObject prefab = saver != null ? saver.GetCardPrefabByTypeID(typeID) : null;
			if (prefab == null) continue;
			CardScript cardScript = prefab.GetComponent<CardScript>();
			if (cardScript != null) cards.Add(cardScript);
		}
		return cards;
	}

	private void Picked(int index)
	{
		// F9 (2026-11-29, revision B 2026-11-30): one-shot — a second leg2 coroutine must
		// never launch (repeat ConsumeCandidate / EnteringCombatPhase). The gate closes
		// synchronously inside the leg2 launch (same call stack) and this flag closes the
		// residual double-invoke window; the pick-time button dim was removed (Play finding).
		if (_pickConsumed) return;
		_pickConsumed = true;
		// Repro probe (2026-11-26 leg2 hard-cut diagnosis): confirms the select PhysButton
		// actually reached the page before the driver's leg2 runs.
		TestManager.Log(string.Format("[PhaseTransition] pick fired: index={0} deckId={1} session={2}",
			index, Candidates[index].deckId, Candidates[index].sessionNum));
		if (onPicked != null) onPicked(index);
	}
}
