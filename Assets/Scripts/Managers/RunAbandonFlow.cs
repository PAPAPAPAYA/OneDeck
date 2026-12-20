using DefaultNamespace.Managers;
using UnityEngine;

/// <summary>
/// Pause-menu 放弃本局 service (plans/plan-abandon-run-2026-12-18.md). Presentation stays in
/// PauseMenu; this class owns availability and the confirmed dispatch, and PhaseManager owns
/// the state surgery (AbandonRunEarly). Static like GamePause: the dispatch is a single
/// synchronous call stack, so there is nothing to update per frame.
/// </summary>
public static class RunAbandonFlow
{
	private static PhaseManager _cachedPhase;
	private static bool _processing;

	/// <summary>Test seam: preview-scene rigs (HeadlessCombatTestFixture) are invisible to the
	/// scene Find, so fixtures inject their PhaseManager here and clear it on teardown.</summary>
	public static PhaseManager PhaseOverrideForTests;

	/// <summary>True between confirm dispatch and the synchronous settle landing. The dispatch
	/// is atomic, so this is a re-entry guard, not an async latch.</summary>
	public static bool Processing => _processing;

	/// <summary>
	/// The pause menu may offer 放弃本局 only while a run is live and not already over: one of
	/// the three gameplay phases, no natural end (_isRunEnded) and no early end latched, no
	/// settlement visit, no mid-flight phase transition (the selection dwell keeps the latch
	/// on, so it is excluded wholesale), and no tutorial. Bypass configs (no settle UI) still
	/// allow the abandon - the dispatch takes the non-UI fail-safe branch.
	/// </summary>
	public static bool CanAbandon
	{
		get
		{
			if (_processing) return false;
			var phase = CachedPhase();
			if (phase == null || phase.currentGamePhaseRef == null) return false;
			switch (phase.currentGamePhaseRef.Value())
			{
				case EnumStorage.GamePhase.Shop:
				case EnumStorage.GamePhase.Combat:
				case EnumStorage.GamePhase.Result:
					break;
				default:
					return false;
			}
			if (phase.IsRunEnded || phase.IsEarlyEnded) return false;
			if (ShopSettleMode.Active) return false;
			if (PhaseTransitionDriver.IsTransitioning) return false;
			if (TutorialManager.IsTutorialActive) return false;
			return true;
		}
	}

	/// <summary>Confirmed-abandon entry from the pause menu. Returns false when the guard
	/// rejects (e.g. the natural run finish settled while the confirmation was open).</summary>
	public static bool ConfirmFromUi()
	{
		if (!CanAbandon) return false;
		var phase = CachedPhase();
		if (phase == null) return false;
		_processing = true;
		try
		{
			return phase.AbandonRunEarly();
		}
		finally
		{
			_processing = false;
		}
	}

	/// <summary>
	/// Salt for an early-end settlement, derived from the abandoned run's journal id with the
	/// project's stable FNV-1a (string.GetHashCode is not stable across processes).
	/// The commit id needs it: early ends never advance ConcludedRuns, so the normal
	/// "end-{games}-{pick}" id repeats across consecutive early ends and the server's open_id
	/// dedupe would silently drop the second settlement's XP/picks. The meta seed shares the
	/// salt as belt-and-braces only - ResetRun re-rolls RunSeed via Rng.NewRun, so the plain
	/// InitMeta(ConcludedRuns) rows already differ per run - keeping both on the same token
	/// keys the early-end roll stream to the abandoned journal.
	/// </summary>
	public static int MetaSeedSalt()
	{
		return unchecked((int)RngDigest.Fnv1a(RngDigest.OffsetBasis, RunRecorder.CurrentRunId));
	}

	/// <summary>Same salt as a short hex token for the settlement commit id.</summary>
	public static string OpenIdSalt()
	{
		return MetaSeedSalt().ToString("x8");
	}

	/// <summary>Salt a stored settlement session's commit id in place (deferred settle-UI path).
	/// RefreshCurrentRow keeps appending its -rN suffix on top of the salted BaseOpenId, so the
	/// normal refresh contract is preserved.</summary>
	public static void SaltSessionId(MetaSettleSession session)
	{
		if (session == null) return;
		session.BaseOpenId = session.BaseOpenId + "-" + OpenIdSalt();
		session.OpenId = session.BaseOpenId;
	}

	/// <summary>Bypass-path commit id for an early end - mirrors the normal "auto-{games}-{picks}"
	/// shape plus the run salt so two consecutive early ends cannot collide.</summary>
	public static string BypassCommitId(int concludedRuns, int picksGranted)
	{
		return "auto-" + concludedRuns + "-" + picksGranted + "-" + OpenIdSalt();
	}

	private static PhaseManager CachedPhase()
	{
		if (PhaseOverrideForTests != null) return PhaseOverrideForTests;
		if (_cachedPhase == null) _cachedPhase = Object.FindFirstObjectByType<PhaseManager>(FindObjectsInactive.Include);
		return _cachedPhase;
	}
}
