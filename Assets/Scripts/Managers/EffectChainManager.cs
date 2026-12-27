using System;
using System.Collections.Generic;
using DefaultNamespace;
using UnityEngine;
using DefaultNamespace.Managers;

public class EffectChainManager : MonoBehaviour
{
	#region SINGLETON

	public static EffectChainManager Me;

	private void Awake()
	{
		Me = this;
	}

	#endregion
	[Header("NEED TO ASSIGN")]
	public GameObject effectRecorderPrefab;
	public IntSO sessionNumberRef;
	[Header("VIEW ONLY")]
	public int chainNumber;
	public GameObject currentEffectRecorder
	{
		get { return recorderStack.Count > 0 ? recorderStack[recorderStack.Count - 1] : null; }
	}
	public GameObject currentEffectRecorderParent; // tracks current chain parent
	public GameObject lastEffectObject; // tracks last effect inst
	public List<GameObject> openedEffectRecorders; // tracks opened effect containers
	public List<GameObject> closedEffectRecorders; // tracks closed effect containers
	public int chainDepth; // anti-loop backstop; accumulates per reveal-cascade, reset only via ResetGenerationGuards at phase/reveal boundaries
	// Anti-loop backstop value. 99 = original stack-safety fuse. The 2026-09-14 "12" tightening
	// only ever changed a log variable, never enforcement; kept 99 until legit-cascade depth
	// data justifies a tighter per-cascade budget.
	public const int ChainDepthLimit = 99;

	// Generation-scoped loop-guard history: one entry per PASSING (card, effect, context)
	// invocation. Deliberately NOT cleared by CloseOpenedChain — mid-cascade chain closes
	// (SameCardDifferentObject / cost-fail shake) must not re-arm the loop guard; that re-arm
	// is what sustained the 2026-09-13 bury-recursion stack overflow. Cleared only by
	// ResetGenerationGuards; EndAttackSegmentScope removes segment entries so per-segment
	// attack-event refires (plans/plan-per-segment-attack-events-2026-09-05.md) keep working.
	private readonly List<GuardEntry> generationGuardHistory = new List<GuardEntry>();

	private struct GuardEntry
	{
		public GameObject card;
		public GameObject effect;
		public GameObject contextTarget;
	}
	
	// Stack to track nested recorder creation. Each InvokeEffectEvent pushes its recorder,
	// then pops it after effect execution. This prevents currentEffectRecorder from being
	// overwritten by synchronous reactive effects triggered during execution.
	private List<GameObject> recorderStack = new List<GameObject>();
	
	/// <summary>
	/// Opens a new chain generation when none is open, or when the same card invokes a
	/// different effect object; opening closes the opened chains and clears
	/// currentEffectRecorderParent.
	/// </summary>
	public void CheckShouldIStartANewChain(GameObject myCard, GameObject myEffectObj)
	{
		var shouldIMakeANewChain = false;
		bool sameCardDiffObj = false;
		
		if (openedEffectRecorders.Count == 0) // if no opened chains
		{
			shouldIMakeANewChain = true;
		}
		else
		{
			sameCardDiffObj = SameCardDifferentObject(myCard, myEffectObj);
			if (sameCardDiffObj)
			{
				shouldIMakeANewChain = true;
			}
		}

		if (shouldIMakeANewChain)
		{
			CloseOpenedChain();
			currentEffectRecorderParent = null;
		}
	}
	
	private bool SameCardDifferentObject(GameObject myCard, GameObject myEffectInst)
	{
		foreach (var chain in openedEffectRecorders)
		{
			if (chain == null) continue;
			var openedChainScript = chain.GetComponent<EffectRecorder>();
			if (openedChainScript == null) continue;
			bool sameCard = openedChainScript.cardObject.Equals(myCard);
			bool sameEffect = openedChainScript.effectObject.Equals(myEffectInst);

			if (sameCard && !sameEffect)
			{
				TestManager.Log("[EffectChainManager] SameCardDifferentObject hit card=[" + myCard.name + "] newEffect=[" + myEffectInst.name + "] closing chain#" + openedChainScript.chainID + "[" + openedChainScript.effectObject.name + "] (recorder grouping only; loop guard persists)");
				return true;
			}
		}
		return false;
	}

	public void MakeANewEffectRecorder(GameObject myCard, GameObject myEffectInst)
	{
		// chainDepth must NOT reset here: it accumulates across nested invocations within one
		// chain generation so the fuse in EffectCanBeInvoked can actually fire (it was dead
		// code while being reset per recorder). Reset happens in ResetGenerationGuards only.
		chainNumber++;
		var newEffectChain = Instantiate(effectRecorderPrefab, transform);
		var newChainScript = newEffectChain.GetComponent<EffectRecorder>();
		newChainScript.sessionID = sessionNumberRef.value;
		newChainScript.chainID = chainNumber;
		newChainScript.cardObject = myCard;
		newChainScript.effectObject = myEffectInst;
		// Snapshot whether the source card is the currently revealed card. Some effects
		// (e.g. StartCardShuffleEffect) clear CombatManager.revealZone during execution,
		// so the animation phase cannot rely on the live value.
		newChainScript.sourceWasInRevealZone =
			CombatManager.Me != null &&
			CombatManager.Me.revealZone != null &&
			CombatManager.Me.revealZone == myCard;
		// Remember the recorder that was active before creating this one.
		// This ensures reactive effects are parented to the recorder that triggered them.
		var previousRecorder = currentEffectRecorder;
		
		recorderStack.Add(newEffectChain);
		openedEffectRecorders.Add(newEffectChain);
		
		bool isRoot = currentEffectRecorderParent == null;
		if (isRoot)
		{
			currentEffectRecorderParent = newEffectChain;
		}
		else
		{
			// Attach reactive effects as children of the recorder that triggered them,
			// instead of flattening everything under the chain root.
			var parentTransform = previousRecorder != null
				? previousRecorder.transform
				: currentEffectRecorderParent.transform;
			newEffectChain.transform.SetParent(parentTransform);
		}

		string parentName = isRoot ? "ROOT" : (previousRecorder != null ? previousRecorder.GetComponent<EffectRecorder>().chainID.ToString() : currentEffectRecorderParent.GetComponent<EffectRecorder>().chainID.ToString());
		TestManager.Log("[EffectChainManager] MakeANewEffectRecorder chain#" + chainNumber + " card=" + myCard.name + " effect=" + myEffectInst.name + " isRoot=" + isRoot + " parent=" + parentName + " stackSize=" + recorderStack.Count);
	}

	public bool EffectCanBeInvoked(string effectID)
	{
		var currentRec = currentEffectRecorder.GetComponent<EffectRecorder>();
		var myCard = currentRec.cardObject;
		var myEffect = currentRec.effectObject;

		// Batch-reaction granularity (2026-09-10): flagged containers may fire once per
		// DISTINCT context card (the raiser loop sets the matching CombatManager.lastCardX
		// right before raising). Same-target repeats stay blocked so reactive chains cannot
		// loop back into the same card. Unflagged containers keep the legacy once-per-chain rule.
		bool perTarget = false;
		GameObject contextTarget = null;
		var myContainer = myEffect != null ? myEffect.GetComponent<CostNEffectContainer>() : null;
		if (myContainer != null && myContainer.batchContextSource != CostNEffectContainer.BatchContextSource.None)
		{
			contextTarget = ResolveBatchContextTarget(myContainer.batchContextSource);
			perTarget = contextTarget != null;
		}

		var invokedTimes = 0;
		// Match by GameObject reference (instance), not by effectID string; history is
		// generation-scoped (survives mid-cascade CloseOpenedChain), see generationGuardHistory.
		foreach (var entry in generationGuardHistory)
		{
			if (entry.card == myCard &&
			    entry.effect == myEffect &&
			    (!perTarget || entry.contextTarget == contextTarget))
			{
				invokedTimes++;
			}
		}

		bool canInvoke = !(invokedTimes > 0 || openedEffectRecorders.Count == 0) && chainDepth <= ChainDepthLimit;

		// Diagnosability: log the gate values so a silently blocked invocation (no exception,
		// no effect) can be attributed to invokedTimes / openChains / chainDepth.
		TestManager.Log("[EffectChainManager] EffectCanBeInvoked effectID=[" + effectID + "] invokedTimes=" + invokedTimes + " openChains=" + openedEffectRecorders.Count + " chainDepth=" + chainDepth + " canInvoke=" + canInvoke);
		if (PlayModeTrace.IsActive)
		{
			string reason = canInvoke ? null
				: invokedTimes > 0 ? "loop-guard"
				: openedEffectRecorders.Count == 0 ? "no-open-chain"
				: "depth-limit";
			PlayModeTrace.EffectTrigger(myCard, myEffect, effectID, canInvoke, reason, currentRec.chainID,
				canInvoke ? chainDepth + 1 : chainDepth, openedEffectRecorders.Count);
		}

		if (invokedTimes > 0 || openedEffectRecorders.Count == 0)
		{
			return false;
		}

		if (chainDepth > ChainDepthLimit)
		{
			PlayModeTrace.Anomaly("effect-depth-limit", null, "depth=" + chainDepth + " limit=" + ChainDepthLimit);
			TestManager.LogError("[EffectChainManager] ERROR: chain depth reached limit");
			return false;
		}

		currentRec.processedEffectID = effectID;
		currentRec.guardContextTarget = contextTarget;
		generationGuardHistory.Add(new GuardEntry { card = myCard, effect = myEffect, contextTarget = contextTarget });
		chainDepth++;
		return true;
	}

	/// <summary>
	/// Resolves the batch context card for a per-target container from the matching
	/// CombatManager.lastCardX field (set by the raiser loop right before raising).
	/// Returns null when the field is unset, falling back to legacy single-fire.
	/// </summary>
	private GameObject ResolveBatchContextTarget(CostNEffectContainer.BatchContextSource source)
	{
		var combat = CombatManager.Me;
		if (combat == null) return null;
		CardScript card = null;
		switch (source)
		{
			case CostNEffectContainer.BatchContextSource.LastCardBuried: card = combat.lastCardBuried; break;
			case CostNEffectContainer.BatchContextSource.LastCardRevived: card = combat.lastCardRevived; break;
			case CostNEffectContainer.BatchContextSource.LastCardGainedAttack: card = combat.lastCardGainedAttack; break;
			case CostNEffectContainer.BatchContextSource.LastCardExiled: card = combat.lastCardExiled; break;
		}
		return card != null ? card.gameObject : null;
	}

	public void PopCurrentRecorder()
	{
		if (recorderStack.Count > 0)
		{
			var popped = recorderStack[recorderStack.Count - 1];
			var poppedRec = popped != null ? popped.GetComponent<EffectRecorder>() : null;
			string poppedName = poppedRec != null ? "chain#" + poppedRec.chainID + "[" + poppedRec.cardObject.name + "]" : "null";
			recorderStack.RemoveAt(recorderStack.Count - 1);
			var newCurrent = currentEffectRecorder;
			string newCurrentName = newCurrent != null ? "chain#" + newCurrent.GetComponent<EffectRecorder>().chainID + "[" + newCurrent.GetComponent<EffectRecorder>().cardObject.name + "]" : "null";
			TestManager.Log("[EffectChainManager] PopCurrentRecorder popped=" + poppedName + " newCurrent=" + newCurrentName + " stackSize=" + recorderStack.Count);
		}
	}

	public void CloseOpenedChain()
	{
		int count = openedEffectRecorders.Count;
		if (count > 0 && !TestManager.TestRunSilence)
		{
			const int MaxLoggedRequestsPerChain = 16;
			int skippedCount = 0;
			var closedChainInfo = new System.Text.StringBuilder();
			foreach (var recorder in openedEffectRecorders)
			{
				if (recorder == null)
				{
					skippedCount++;
					continue;
				}
				var rec = recorder.GetComponent<EffectRecorder>();
				if (rec == null)
				{
					skippedCount++;
					continue;
				}
				string cardName = rec.cardObject != null ? rec.cardObject.name : "null";
				string effectName = rec.effectObject != null ? rec.effectObject.name : "null";
				int reqTotal = rec.animationRequests.Count;
				int reqToLog = Mathf.Min(reqTotal, MaxLoggedRequestsPerChain);
				var reqSb = new System.Text.StringBuilder();
				reqSb.Append("reqs=").Append(reqTotal);
				for (int i = 0; i < reqToLog; i++)
				{
					reqSb.Append('[').Append(i).Append(']').Append(rec.animationRequests[i].type);
				}
				if (reqTotal > reqToLog) reqSb.Append("...(+").Append(reqTotal - reqToLog).Append(" more)");
				closedChainInfo.Append("chain#").Append(rec.chainID).Append('[').Append(cardName).Append('/').Append(effectName).Append('/').Append(reqSb).Append("];");
			}
			TestManager.Log("[EffectChainManager] CloseOpenedChain closing " + count + " recorders (skipped " + skippedCount + " destroyed): " + closedChainInfo);
		}

		UtilityFuncManagerScript.CopyList(openedEffectRecorders, closedEffectRecorders, false);
		openedEffectRecorders.Clear();
		lastEffectObject = null; // also clear last effect object or else after shuffle if same card is revealed or after reveal if same card is legally revealed again, it won't go through
		// chainDepth deliberately NOT reset here (2026-09-17): mid-cascade closes must not
		// re-arm the depth fuse or the loop guard — see generationGuardHistory / ResetGenerationGuards.
		recorderStack.Clear();
		currentEffectRecorderParent = null;

	}

	/// <summary>
	/// Phase/reveal boundary reset (CombatManager calls this next to CloseOpenedChain):
	/// clears the generation-scoped loop-guard history and the depth fuse. Mid-cascade
	/// chain closes (SameCardDifferentObject / cost-fail shake) must NOT call this.
	/// </summary>
	public void ResetGenerationGuards()
	{
		if (CombatBudgetGuard.Me != null) CombatBudgetGuard.Me.ResetCascadeWork();
		if (generationGuardHistory.Count > 0 || chainDepth > 0)
		{
			TestManager.Log("[EffectChainManager] ResetGenerationGuards history=" + generationGuardHistory.Count + " chainDepth=" + chainDepth);
		}
		// L0 telemetry (2026-09-17): the value about to be cleared IS the cascade's depth peak.
		if (chainDepth > 0 && CombatBudgetGuard.Me != null)
		{
			CombatBudgetGuard.Me.NotifyCascadeDepth(chainDepth);
		}
		generationGuardHistory.Clear();
		chainDepth = 0;
	}

	#region Attack Segment Scope

	// LIFO stack of the container GO owning each open segment scope (per-segment attack events,
	// plans/plan-per-segment-attack-events-2026-09-05.md). Nested attacks (a reaction that itself
	// attacks) push their own entry so each scope end restores its own owner to lastEffectObject.
	private readonly List<GameObject> _segmentScopeOwnerEffects = new List<GameObject>();

	/// <summary>
	/// Begin an attack-segment scope: pushes a segment recorder as a child of the current
	/// in-progress recorder (or as a root when no chain is open). This segment's Attack capture
	/// and event reactions attach under it. Pair with EndAttackSegmentScope after the segment's
	/// event dispatch completes.
	/// </summary>
	public void BeginAttackSegmentScope(GameObject attackerCard, GameObject attackEffectObj)
	{
		_segmentScopeOwnerEffects.Add(currentEffectRecorder != null
			? currentEffectRecorder.GetComponent<EffectRecorder>()?.effectObject
			: null);
		MakeANewEffectRecorder(attackerCard, attackEffectObj);
	}

	/// <summary>
	/// End the attack-segment scope: pops the segment recorder, then moves every recorder opened
	/// during this segment that is not an in-progress invocation into closedEffectRecorders, so
	/// the same reactor can fire again on the next segment (the pair guard only scans OPENED
	/// chains). Transform parents are preserved — the animation tree still plays
	/// segment-by-segment under the attacker's recorder. lastEffectObject is restored to the
	/// attacking container so a card reacting to its own attack event via the same container
	/// stays blocked on every segment.
	/// </summary>
	public void EndAttackSegmentScope()
	{
		PopCurrentRecorder();
		for (int i = 0; i < openedEffectRecorders.Count; )
		{
			var rec = openedEffectRecorders[i];
			if (rec != null && !recorderStack.Contains(rec))
			{
				openedEffectRecorders.RemoveAt(i);
				closedEffectRecorders.Add(rec);
				RemoveGenerationGuardEntry(rec); // segment scope-closing re-arms the persistent guard for per-segment refires
			}
			else
			{
				i++;
			}
		}
		if (_segmentScopeOwnerEffects.Count > 0)
		{
			int last = _segmentScopeOwnerEffects.Count - 1;
			lastEffectObject = _segmentScopeOwnerEffects[last];
			_segmentScopeOwnerEffects.RemoveAt(last);
		}
	}

	/// <summary>
	/// Removes the guard-history entry recorded by a passing invocation whose recorder is
	/// being scope-closed by EndAttackSegmentScope. Only recorders that actually passed the
	/// guard carry an entry (processedEffectID set); blocked recorders must not remove one.
	/// </summary>
	private void RemoveGenerationGuardEntry(GameObject rec)
	{
		var recScript = rec.GetComponent<EffectRecorder>();
		if (recScript == null || string.IsNullOrEmpty(recScript.processedEffectID)) return;
		for (int i = generationGuardHistory.Count - 1; i >= 0; i--)
		{
			var entry = generationGuardHistory[i];
			if (entry.card == recScript.cardObject &&
			    entry.effect == recScript.effectObject &&
			    entry.contextTarget == recScript.guardContextTarget)
			{
				generationGuardHistory.RemoveAt(i);
				return;
			}
		}
	}

	#endregion
}
