using DG.Tweening;
using UnityEngine;

/// <summary>
/// Phase transition tuning (plan-phase-transition-world-camera-2026-09-21; demo:
/// docs/demo/PhaseTransitionDemo.html params bar :514-521). Lazy singleton loaded from
/// Resources; a MISSING asset is legal and simply disables transitions (Available=false),
/// so headless/test environments never hard-fail on a missing config.
/// Demo px values convert at use: world via PhaseFlightPlanner.PxToWorld (740px page),
/// canvas via PhaseFlightPlanner.DemoPxToCanvasPx.
/// </summary>
public class PhaseTransitionConfigSO : ScriptableObject
{
	public enum EaseMode { Overshoot, Smooth, Linear }

	[Header("Master")]
	[Tooltip("Master switch. Off = today's hard-cut phase changes, zero transition behavior.")]
	public bool enabled = true;
	[Tooltip("Skip transitions for headless/deterministic runs (batch mode, overrideCombatSeed, NullCombatVisuals) so combat sims pay zero tween time.")]
	public bool skipInHeadless = true;

	[Header("Timing (demo: transDur 800ms, cardStagger 70ms)")]
	[Tooltip("Camera travel + all shared flights duration, seconds (demo: 0.8)")]
	[Range(0.3f, 1.6f)] public float transDur = 0.8f;
	[Tooltip("Per-card flight delay, seconds (demo: 0.07)")]
	[Range(0f, 0.22f)] public float cardStagger = 0.07f;

	[Header("Ease (demo default: overshoot 1.7; smooth = cubic-bezier(.2,.7,.3,1) ~ OutQuad)")]
	public EaseMode easeMode = EaseMode.Overshoot;
	[Tooltip("Back-ease overshoot strength, Overshoot mode only (demo: 1.7 = DOTween OutBack default)")]
	[Range(1f, 3f)] public float overshoot = 1.7f;

	[Header("Distances (demo px on the 740px page; demo: cardArc 90, enemySlide 140, PAD 200)")]
	[Tooltip("Deck-card flight arc height, demo px (demo: 90)")]
	public float cardArcDemoPx = 90f;
	[Tooltip("Enemy HUD counter-direction slide-in distance, demo px (demo: 140)")]
	public float enemySlideDemoPx = 140f;
	[Header("Entrance slides (Part C full-dummy coverage; demo px on the 740px page)")]
	[Tooltip("Enemy-card flight clones spawn this far ABOVE their final stack slot before arcing in, demo px. Shipped asset value 1200 ≈ 19.6 wu — far beyond the viewport top, so the clone visibly descends the whole upper half of the screen (the code-side 400 default is a null-cfg fallback only). Since 2026-11-29 the spawn Y is additionally clamped beyond the CURRENT viewport edge (spawnViewportMarginDemoPx). Enemy TAIL clones enter face-down regardless — hidden info; the player-section and key-card takeoff plans spawn face-up and flip mid-arc (fix2, RegressionChecklist row 165).")]
	public float enemyCardSlideDemoPx = 400f;
	[Tooltip("Start-card flight clone spawn height above its slot, demo px (default 400 ≈ half a page — see enemyCardSlideDemoPx). The Start Card clone stays face-up per its spawn rule.")]
	public float startCardSlideDemoPx = 400f;
	[Tooltip("Background padding beyond each page edge for overshoot peek, demo px (demo: 200). v1.1 world topo only.")]
	public float pagePadDemoPx = 200f;

	[Tooltip("Player-card flight clone spawn height BELOW its final stack slot, demo px (selection leg2 only — the player section enters from off-screen bottom, plan §4.4 2026-10-10).")]
	public float playerCardSlideDemoPx = 400f;

	[Header("Entrance spawn clamp (2026-11-29: entrance clones must spawn beyond the CURRENT viewport edge)")]
	[Tooltip("Spawn-clamp margin beyond the current viewport edge, demo px. The clamp guarantees no part of a clone is visible on its spawn frame; 200 px ≈ 3.28 wu covers the card's half height at deck scale. 0 = card center exactly on the edge (half the card still peeks in).")]
	public float spawnViewportMarginDemoPx = 200f;

	[Header("Shop settle mode (plan-outer-loop S1, 2026-12-09)")]
	[Tooltip("Settle-mode master switch: a run-end Result lands in the shop's settle mode (pack offers) instead of the normal shelf. Requires the transition driver; OFF keeps the legacy run-end reset + shelf.")]
	public bool settleModeEnabled = false;
	[Tooltip("Animate the settle entry: rise from the pre-run XP to the banked state, tick the counter at each threshold, then pop the pack row in. OFF = immediate banked render without pop-in.")]
	public bool settleEntryXpAnim = true;

	[Header("Opponent select page (plan-opponent-select-page-2026-10-06 §4.3/§4.6, 2026-10-10)")]
	[Tooltip("Select-page master switch (independent of the transition master above). Off = 离开商店 goes straight to combat, today's behavior.")]
	public bool selectionPageEnabled = false;
	[Tooltip("Ghost candidates shown on the select page. 2 = the layout-plan side-by-side arrangement; 1 centers the single panel (plan O-L2).")]
	[Range(1, 2)] public int selectionCandidateCount = 2;
	[Tooltip("Legacy fallback bounty for Bootstrap callers that pass no slate; the select page now shows the slate's victory bounty (plan-pvp-strength-matching-2026-12-13).")]
	public int bountyPlaceholder = 0;
	[Tooltip("OpponentSelectPanel v2 prefab instantiated once per candidate.")]
	public GameObject opponentSelectPanelPrefab;

	public Ease GetEase()
	{
		switch (easeMode)
		{
			case EaseMode.Smooth: return Ease.OutQuad;
			case EaseMode.Linear: return Ease.Linear;
			default: return Ease.OutBack;
		}
	}

	public Tween ApplyEase(Tween tween)
	{
		if (tween == null) return null;
		if (easeMode == EaseMode.Overshoot) return tween.SetEase(Ease.OutBack, overshoot);
		return tween.SetEase(GetEase());
	}

	private static PhaseTransitionConfigSO _me;
	private static bool _loadAttempted;

	public static PhaseTransitionConfigSO Me
	{
		get
		{
			if (_me == null && !_loadAttempted)
			{
				_loadAttempted = true;
				_me = Resources.Load<PhaseTransitionConfigSO>("PhaseTransitionConfig");
			}
			return _me;
		}
	}
}
