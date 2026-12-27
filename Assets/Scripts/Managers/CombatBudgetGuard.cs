using DefaultNamespace.Managers;
using UnityEngine;

/// <summary>Which global budget cap produced the forced conclusion (L0).</summary>
public enum BudgetCapKind
{
	None = 0,
	Rounds,
	TotalReveals,
	CascadeWork
}

/// <summary>
/// Immutable facts latched at the frame a global budget cap trips (draw plan Step 1a).
/// HP is deliberately absent: settlement HP is authoritative and two snapshots would be
/// ambiguous. Lives only until CombatBudgetGuard.ResetState (CombatManager.ExitCombat);
/// ExitCombat copies it into CombatManager.lastCombatConclusion before the reset.
/// </summary>
public class BudgetCapConclusion
{
	public readonly BudgetCapKind kind;
	public readonly int round;
	public readonly int totalReveals;
	public readonly int poolSize;
	public readonly int peakCascadeDepth;

	public BudgetCapConclusion(BudgetCapKind kind, int round, int totalReveals, int poolSize, int peakCascadeDepth)
	{
		this.kind = kind;
		this.round = round;
		this.totalReveals = totalReveals;
		this.poolSize = poolSize;
		this.peakCascadeDepth = peakCascadeDepth;
	}

	/// <summary>run_combats.forced_reason value ("rounds" / "totalReveals" / "cascadeWork"; "" when not a cap trip).</summary>
	public string ForcedReason
	{
		get
		{
			switch (kind)
			{
				case BudgetCapKind.Rounds: return "rounds";
				case BudgetCapKind.TotalReveals: return "totalReveals";
				case BudgetCapKind.CascadeWork: return "cascadeWork";
				default: return string.Empty;
			}
		}
	}

	/// <summary>Human-readable trip reason for the FORCE CONCLUDE COMBAT log line.</summary>
	public string DescribeReason()
	{
		switch (kind)
		{
			case BudgetCapKind.Rounds: return "global round cap hit (round=" + round + ")";
			case BudgetCapKind.TotalReveals: return "global total-reveal cap hit (totalReveals=" + totalReveals + ")";
			case BudgetCapKind.CascadeWork: return "cascade work budget exceeded (totalReveals=" + totalReveals + ")";
			default: return "global budget cap hit";
		}
	}
}

/// <summary>
/// L0 hard-stop budget for infinity defense (plans/plan-infinity-detection-2026-09-17.md,
/// 2026-09-17). Auto-created on the CombatManager GameObject in CombatManager.Awake.
/// Three independent fuses guarantee every combat terminates in bounded time:
/// - Per-round reveal cap: past the cap the rest of the round flips cards WITHOUT effect
///   processing (the Start Card shuffle still fires so the round boundary survives).
/// - Global total-reveal cap / global round cap: latch a forced conclusion. The conclusion is
///   a DRAW (plans/plan-forced-draw-reporting-2026-11-26.md; replaces the §7.7 HP-ratio
///   placeholder): no HP is touched and no heart is lost — PhaseManager resolves
///   CombatOutcome.DrawForced from the ConclusionTripped latch. A global trip ONLY latches
///   (rev.4 ruling 【2】): it never calls ForceConcludeCombat inline and never drains open
///   chains, so in-flight effects and recorder animations finish cleanly and CombatManager
///   settles through RevealCards once !isPlayingEffectAnimations and unpaused.
/// - Round-cap semantics (rev.4 ruling 【2】): maxRounds counts FULL COMPLETED rounds. Round
///   maxRounds is allowed to play to completion; the cap trips when entering round maxRounds + 1
///   (HandleNewRoundStart boundary or a fallback reveal at currentRound > maxRounds).
///   Conclusion.round stores COMPLETED rounds (= maxRounds).
/// Also feeds passive budget telemetry (per-round reveal peak / cascade depth peak /
/// combined pool peak) into the DeterminismDigest for threshold calibration.
/// The per-round bury-cascade cap was dropped by ruling (2026-09-17): the chainDepth fuse
/// already bounds within-cascade recursion.
/// </summary>
public class CombatBudgetGuard : MonoBehaviour
{
	public static CombatBudgetGuard Me { get; private set; }

	private void Awake()
	{
		Me = this;
	}

	[Header("Hard-Stop Budget (0 = disabled)")]
	[Tooltip("Per-round reveal cap; past it the round continues with all non-Start-Card reveal effects skipped.")]
	public int maxRevealsPerRound = 200;
	[Tooltip("Global total-reveal cap for the whole combat; hitting it latches a forced draw settled once animations finish.")]
	public int maxTotalReveals = 1500;
	[Tooltip("Global cap of FULL COMPLETED rounds; combat concludes (forced draw) at the boundary into round maxRounds + 1.")]
	public int maxRounds = 60;

	/// <summary>True once the per-round cap tripped: reveal effects are skipped until the next round.</summary>
	public bool RoundForceClearActive { get; private set; }

	/// <summary>Set when a global cap tripped; consumed by CombatManager.ForceConcludeCombat.</summary>
	public bool ConcludeRequested { get; private set; }

	/// <summary>
	/// Single forced-conclusion latch (draw plan Step 0 / 1a): true from the trip frame until
	/// ResetState. The ONLY source of truth for a forced conclusion — PhaseManager resolves
	/// CombatOutcome.DrawForced from it and CombatManager.RevealCards retries settlement off it;
	/// there is no pending-conclusion copy anywhere else. Cleared only by ResetState.
	/// </summary>
	public bool ConclusionTripped { get; private set; }

	/// <summary>Facts latched at the trip frame; non-null exactly while ConclusionTripped.</summary>
	public BudgetCapConclusion Conclusion { get; private set; }

	/// <summary>Cascade depth peak seen since the last reset (telemetry; tests read it too).</summary>
	public int PeakCascadeDepth { get; private set; }

	[Header("Cascade Work Budget (0 = telemetry only, no fuse)")]
	[Tooltip("Max atomic loop work units per reveal cascade before latching a forced draw. 0 disables the fuse and only records PeakCascadeWork.")]
	public int maxCascadeWorkUnitsPerCascade = 10000;

	/// <summary>Work units consumed by the current reveal cascade; cleared at generation boundaries.</summary>
	public int CascadeWorkUsed { get; private set; }

	/// <summary>Highest single-cascade work total seen since ResetState (survives cascade resets).</summary>
	public int PeakCascadeWork { get; private set; }

	/// <summary>Sticky latch for this combat once the cascade work budget tripped; cleared only by ResetState.</summary>
	public bool CascadeWorkTripped { get; private set; }

	private bool _concluded;
	private int _lastKnownPoolSize;
	private int _lastKnownRound = 1;

	public void ResetState()
	{
		RoundForceClearActive = false;
		ConcludeRequested = false;
		ConclusionTripped = false;
		Conclusion = null;
		_concluded = false;
		PeakCascadeDepth = 0;
		CascadeWorkUsed = 0;
		PeakCascadeWork = 0;
		CascadeWorkTripped = false;
		_lastKnownPoolSize = 0;
		_lastKnownRound = 1;
	}

	public void ResetCascadeWork()
	{
		if (CascadeWorkUsed > PeakCascadeWork) PeakCascadeWork = CascadeWorkUsed;
		CascadeWorkUsed = 0;
	}

	public int ConsumeCascadeWorkUpTo(int requestedIterations)
	{
		if (requestedIterations <= 0) return 0;
		if (_concluded || CascadeWorkTripped) return 0;

		if (maxCascadeWorkUnitsPerCascade > 0)
		{
			int remaining = maxCascadeWorkUnitsPerCascade - CascadeWorkUsed;
			if (requestedIterations > remaining)
			{
				CascadeWorkUsed = maxCascadeWorkUnitsPerCascade;
				if (CascadeWorkUsed > PeakCascadeWork) PeakCascadeWork = CascadeWorkUsed;
				CascadeWorkTripped = true;
				int totalReveals = CombatManager.Me != null ? CombatManager.Me.totalCardsRevealed : 0;
				LatchGlobalConclusion(
					BudgetCapKind.CascadeWork,
					Mathf.Max(0, _lastKnownRound - 1),
					totalReveals,
					_lastKnownPoolSize,
					_lastKnownRound);
				return 0;
			}
		}

		CascadeWorkUsed += requestedIterations;
		if (CascadeWorkUsed > PeakCascadeWork) PeakCascadeWork = CascadeWorkUsed;
		return requestedIterations;
	}

	public void NotifyRoundStart()
	{
		RoundForceClearActive = false;
	}

	/// <summary>
	/// Round-boundary evaluation (draw plan rev.4 ruling 【2】). currentRoundNumber is the
	/// round ABOUT TO START (1 after the opening shuffle, 61 after 60 full rounds have
	/// completed). Trips only when completedRounds = currentRoundNumber - 1 >= maxRounds,
	/// i.e. round maxRounds itself always plays out. Returns true when the global latch is set.
	/// </summary>
	public bool NotifyRoundStart(int currentRoundNumber, int totalCardsRevealed, int poolSize)
	{
		_lastKnownRound = currentRoundNumber;
		_lastKnownPoolSize = poolSize;
		RoundForceClearActive = false;
		if (_concluded || maxRounds <= 0) return false;
		int completedRounds = currentRoundNumber - 1;
		if (completedRounds < maxRounds) return false;
		LatchGlobalConclusion(BudgetCapKind.Rounds, maxRounds, totalCardsRevealed, poolSize, currentRoundNumber);
		return true;
	}

	/// <summary>Cascade depth reported by EffectChainManager.ResetGenerationGuards before clearing.</summary>
	public void NotifyCascadeDepth(int depth)
	{
		if (depth > PeakCascadeDepth) PeakCascadeDepth = depth;
	}

	/// <summary>
	/// Called once per revealed card (CombatManager.RevealNextCardCore). Updates the
	/// passive telemetry peaks, then evaluates the per-round and global fuses.
	/// </summary>
	public void NotifyReveal(int cardsRevealedThisRound, int totalCardsRevealed, int poolSize, int currentRound)
	{
		_lastKnownPoolSize = poolSize;
		_lastKnownRound = currentRound;
		DeterminismTracker.RecordBudgetPeaks(cardsRevealedThisRound, PeakCascadeDepth, poolSize);

		if (_concluded) return;

		// Global caps first: they outrank the per-round clear. Round cap here is a fallback for
		// drivers that reveal past the round boundary without calling HandleNewRoundStart:
		// currentRound == maxRounds is round maxRounds IN PROGRESS (not yet completed).
		bool roundCapTripped = maxRounds > 0 && currentRound > maxRounds;
		bool totalRevealCapTripped = maxTotalReveals > 0 && totalCardsRevealed >= maxTotalReveals;
		if (roundCapTripped || totalRevealCapTripped)
		{
			BudgetCapKind kind = roundCapTripped && (!totalRevealCapTripped || currentRound - 1 >= maxRounds)
				? BudgetCapKind.Rounds
				: BudgetCapKind.TotalReveals;
			int completedRounds = roundCapTripped ? currentRound - 1 : currentRound;
			LatchGlobalConclusion(kind, completedRounds, totalCardsRevealed, poolSize, currentRound);
			return;
		}

		if (!RoundForceClearActive && maxRevealsPerRound > 0 && cardsRevealedThisRound >= maxRevealsPerRound)
		{
			RoundForceClearActive = true;
			TestManager.Log("[CombatBudgetGuard] Per-round reveal cap hit (" + cardsRevealedThisRound + " >= " + maxRevealsPerRound
				+ "): skipping reveal effects for the rest of the round (Start Card shuffle still fires)");
			if (PlayModeTrace.IsActive)
			{
				PlayModeTrace.Anomaly("budget-round-cap", null,
					"round=" + currentRound
					+ " roundReveals=" + cardsRevealedThisRound
					+ " max=" + maxRevealsPerRound
					+ " totalReveals=" + totalCardsRevealed
					+ " poolSize=" + poolSize);
			}
			DrainChains();
		}
	}

	private void LatchGlobalConclusion(BudgetCapKind kind, int completedRounds, int totalCardsRevealed, int poolSize, int currentRoundNumber)
	{
		_concluded = true;
		// RoundForceClearActive also suppresses any non-Start-Card trigger that a reactive
		// chain tries to fire before RevealCards settles the latched combat.
		RoundForceClearActive = true;
		ConcludeRequested = true;
		ConclusionTripped = true;
		Conclusion = new BudgetCapConclusion(kind, completedRounds, totalCardsRevealed, poolSize, PeakCascadeDepth);
		TestManager.Log(kind == BudgetCapKind.CascadeWork
			? "[CombatBudgetGuard] Global budget cap latched (kind=CascadeWork, peakWork=" + CascadeWorkUsed + "/" + maxCascadeWorkUnitsPerCascade + ", totalReveals=" + totalCardsRevealed + ") -> settle once animations finish"
			: "[CombatBudgetGuard] Global budget cap latched (kind=" + kind + ", totalReveals=" + totalCardsRevealed + "/" + maxTotalReveals + ", completedRounds=" + completedRounds + "/" + maxRounds + ") -> settle once animations finish");
		if (PlayModeTrace.IsActive)
		{
			PlayModeTrace.Anomaly("budget-global-cap", Conclusion.DescribeReason(),
				"kind=" + Conclusion.kind
				+ " completedRounds=" + Conclusion.round
				+ " roundNumber=" + currentRoundNumber
				+ " totalReveals=" + Conclusion.totalReveals
				+ " poolSize=" + Conclusion.poolSize
				+ " peakCascadeDepth=" + Conclusion.peakCascadeDepth
				+ " maxTotalReveals=" + maxTotalReveals
				+ " maxRounds=" + maxRounds);
		}
	}

	/// <summary>Test/play hook: consume the pending forced-conclusion request.</summary>
	public bool ConsumeConcludeRequest()
	{
		if (!ConcludeRequested) return false;
		ConcludeRequested = false;
		return true;
	}

	private static void DrainChains()
	{
		if (EffectChainManager.Me == null) return;
		EffectChainManager.Me.CloseOpenedChain();
		EffectChainManager.Me.ResetGenerationGuards();
	}
}
