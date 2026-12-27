using System.Collections.Generic;
using DefaultNamespace.Managers;
using UnityEngine;

/// <summary>
/// Data pump for a built ShopHudPage (plan-shop-hud-prefab-widgets §3.3): Collect()
/// gathers the page's HudTextBinding / HudActionBinding children once and wires every
/// action button; Refresh() pushes the same shop stats the old ShopChrome.Refresh read
/// (:316-371) through the per-key format strings baked in the prefab. Execute() carries
/// the two actions verbatim from the old chrome (:200-215): LeaveShop with the
/// PhaseTransitionDriver wrap + legacy hard-cut fallback, and the runtime pause overlay.
/// Visual identity of the widgets is entirely prefab data — this class only pushes
/// strings and invokes actions.
/// </summary>
public class ShopHudBinder : MonoBehaviour
{
	private HudTextBinding[] _textBindings;
	private HudActionBinding[] _actionBindings;
	private HudCountBinding[] _countBindings;
	private HudIntCountBinding[] _intCountBindings;
	private readonly HashSet<HudTextBinding.BindingKey> _countedKeys = new HashSet<HudTextBinding.BindingKey>();
	private PhaseManager _phaseManager;

	/// <summary>
	/// One-time collection after the page instance is built (inactive roots included —
	/// the page starts hidden). PhaseManager resolves the same way the old chrome Build
	/// did (warn + inert exit when missing).
	/// </summary>
	public void Collect()
	{
		_textBindings = GetComponentsInChildren<HudTextBinding>(true);
		_actionBindings = GetComponentsInChildren<HudActionBinding>(true);
		_countBindings = GetComponentsInChildren<HudCountBinding>(true);
		_intCountBindings = GetComponentsInChildren<HudIntCountBinding>(true);
		_countedKeys.Clear();
		foreach (HudIntCountBinding counter in _intCountBindings)
		{
			if (counter == null) continue;
			_countedKeys.Add(counter.key);
			if (counter.target == null && counter.GetComponent<HudTextBinding>() == null)
			{
				TestManager.LogWarning("[ShopHudBinder] HudIntCountBinding without target or sibling HudTextBinding — key " + counter.key + " stays blank");
			}
		}
		foreach (HudActionBinding action in _actionBindings)
		{
			if (action.button == null)
			{
				TestManager.LogWarning("[ShopHudBinder] HudActionBinding without a PhysButton — action inert");
				continue;
			}
			HudActionBinding.ActionKey key = action.key;
			action.button.SetWorldAction(() => Execute(key));
			// Options opens the pause modal with M-Open; generic press and release hits would stack on it.
			action.button.SetGenericPressSfx(key != HudActionBinding.ActionKey.Options);
		}
		_phaseManager = FindFirstObjectByType<PhaseManager>();
		if (_phaseManager == null)
		{
			TestManager.LogWarning("[ShopChrome] PhaseManager not found in scene — exit button inert");
		}
	}

	/// <summary>Pushes every bound key's current value; labels rewrite only on change (diff guard inside the bindings).</summary>
	public void Refresh()
	{
		ShopManager shop = ShopManager.me;
		if (shop == null || _textBindings == null) return;

		int purseValue = shop.purse != null ? shop.purse.value : 0;
		string purse = purseValue.ToString();
		int paydayValue = shop.GetCurrentPayday();
		string payday = paydayValue.ToString();
		shop.GetRarityOddsPercents(out float commonPct, out float uncommonPct, out float rarePct);
		int commonValue = (int)commonPct;
		int uncommonValue = (int)uncommonPct;
		int rareValue = (int)rarePct;
		string common = commonValue.ToString();
		string uncommon = uncommonValue.ToString();
		string rare = rareValue.ToString();
		// Username (ex-ShopPageHud.PollUsername): "???" while unnamed; the binding's diff
		// guard keeps the TMP mesh from rebuilding on unchanged ticks.
		string username = PlayerIdentity.Username;
		if (string.IsNullOrEmpty(username)) username = "???";

		foreach (HudTextBinding binding in _textBindings)
		{
			switch (binding.key)
			{
				case HudTextBinding.BindingKey.Money:
					// HudIntCountBinding owns the same TMP when present — an instant write here
					// would clobber the mid-count text on every refresh tick, so the instant
					// path stays only as the fallback when no counter is wired for this key.
					if (!_countedKeys.Contains(HudTextBinding.BindingKey.Money)) binding.Apply(purse, string.Empty);
					break;
				case HudTextBinding.BindingKey.Income:
					if (!_countedKeys.Contains(HudTextBinding.BindingKey.Income)) binding.Apply(payday, string.Empty);
					break;
				case HudTextBinding.BindingKey.RarityCommon:
					if (!_countedKeys.Contains(HudTextBinding.BindingKey.RarityCommon)) binding.Apply(common, string.Empty);
					break;
				case HudTextBinding.BindingKey.RarityUncommon:
					if (!_countedKeys.Contains(HudTextBinding.BindingKey.RarityUncommon)) binding.Apply(uncommon, string.Empty);
					break;
				case HudTextBinding.BindingKey.RarityRare:
					if (!_countedKeys.Contains(HudTextBinding.BindingKey.RarityRare)) binding.Apply(rare, string.Empty);
					break;
				case HudTextBinding.BindingKey.Username: binding.Apply(username, string.Empty); break;
				case HudTextBinding.BindingKey.Wins:
					// Run shape 2026-12-13: the win target only grades, so the chip carries the
					// win count alone; missing phase data keeps the label untouched.
					if (_phaseManager == null || _phaseManager.wins == null) break;
					binding.Apply(Pad2(_phaseManager.wins.value), string.Empty);
					break;
				case HudTextBinding.BindingKey.RunBattles:
					// sessionNum counts finished battles of the run (AdvanceFromResultToShop).
					if (_phaseManager == null || _phaseManager.sessionNum == null) break;
					int battlesTotal = _phaseManager.BattlesForCurrentRun();
					int battlesDone = Mathf.Clamp(_phaseManager.sessionNum.value, 0, battlesTotal);
					binding.Apply(Pad2(battlesDone), Pad2(battlesTotal));
					break;
				default: break; // reserved keys have no data source yet
			}
		}

		// Keyed count-up counters: the same refresh ticks feed the chips; SetTarget handles
		// first-push snap / mid-count retarget on its own.
		if (_intCountBindings != null)
		{
			foreach (HudIntCountBinding counter in _intCountBindings)
			{
				if (counter == null) continue;
				switch (counter.key)
				{
					case HudTextBinding.BindingKey.Money: counter.SetTarget(purseValue); break;
					case HudTextBinding.BindingKey.Income: counter.SetTarget(paydayValue); break;
					case HudTextBinding.BindingKey.RarityCommon: counter.SetTarget(commonValue); break;
					case HudTextBinding.BindingKey.RarityUncommon: counter.SetTarget(uncommonValue); break;
					case HudTextBinding.BindingKey.RarityRare: counter.SetTarget(rareValue); break;
					default: break; // reserved keys have no data source yet
				}
			}
		}

		// HP pair (ex-ShopPageHud.Refresh): count-up lives inside the binding; Max(1, hpMax)
		// keeps the old divide-safe floor.
		if (_countBindings != null)
		{
			PlayerStatusSO status = CombatManager.Me != null ? CombatManager.Me.ownerPlayerStatusRef : null;
			if (status != null)
			{
				foreach (HudCountBinding count in _countBindings)
				{
					count.SetTarget(status.hp, Mathf.Max(1, status.hpMax));
				}
			}
		}
	}

	/// <summary>Zero-padded two-digit value for the chip labels (string.Format "{0:00}" does not pad an already-string arg).</summary>
	public static string Pad2(int value)
	{
		return value.ToString("00");
	}

	/// <summary>Release-invoked action; the LeaveShop branch is byte-equivalent to the old chrome exit (:206-215).</summary>
	public void Execute(HudActionBinding.ActionKey key)
	{
		switch (key)
		{
			case HudActionBinding.ActionKey.LeaveShop:
				if (_phaseManager == null) return;
				// Phase transition driver (plan-phase-transition-world-camera-2026-09-21): the exit-shop
				// button is THE canonical shop->combat trigger (user ruling 2026-09-21); when the driver
				// is available it wraps these calls in the camera travel, else the legacy hard cut runs.
				// F1 busy guard (plan-phase-transition-audit-fixes-2026-10-02): defensive — the
				// PhysButton is ShopInputGate-blocked during a travel today; never fall through
				// to the legacy hard cut if the driver is busy.
				if (PhaseTransitionDriver.IsTransitioning) return;
				// Select-page branch (plan-opponent-select-page-2026-10-06 4.4/4.5): the peek
				// decides - 0 candidates (or any bypass row) falls through to the combat path.
				int selectSession = ShopManager.me != null && ShopManager.me.sessionNum != null ? ShopManager.me.sessionNum.value : 0;
				List<OpponentDeckEntry> selectCandidates;
				List<int> selectBounties;
				if (OpponentSelectPage.TryPeekForSession(selectSession, _phaseManager.BattlesForRun(), out selectCandidates, out selectBounties)
					&& PhaseTransitionDriver.RequestShopToSelection(_phaseManager, selectCandidates, selectBounties))
				{
					return;
				}
				if (PhaseTransitionDriver.RequestShopToCombat(_phaseManager)) return;
				_phaseManager.ExitingShopPhase();
				_phaseManager.EnteringCombatPhase();
				break;
			case HudActionBinding.ActionKey.Options:
				PauseMenu.EnsureCreated().Open();
				break;
		}
	}
}
