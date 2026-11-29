using NUnit.Framework;
using UnityEngine;

/// <summary>
/// EditMode tests for the selection dwell interaction release (2026-11-26, plan §4.4):
/// the page's CombatManager input hold must pair honestly — Show blocks once, the dwell
/// release unblocks once, later Hide/release calls subtract nothing (the counter does not
/// track requesters, and EnterCombat's ResetInputBlock would otherwise be eaten by a
/// stale unblock). EnsureFacesRestored is a safe no-op with no faces. (The lift/enlarge/
/// FlightInProgress gates are headless-untestable — covered by the Play verification row.)
/// </summary>
public class OpponentSelectPageDwellTests : HeadlessCombatTestFixture
{
	[Test]
	public void DwellHold_BlocksOnce_ReleasesOnce_HideDoesNotDoubleSubtract()
	{
		var pageGo = CreateGameObject("test-select-page");
		var page = pageGo.AddComponent<OpponentSelectPage>();

		page.Show();
		Assert.AreEqual(1, CombatManager.Me.InputBlockCount, "Show blocks once");

		page.ReleaseDwellInputHold();
		Assert.AreEqual(0, CombatManager.Me.InputBlockCount, "dwell release unblocks");

		page.ReleaseDwellInputHold();
		Assert.AreEqual(0, CombatManager.Me.InputBlockCount, "second release subtracts nothing");

		page.Hide();
		Assert.AreEqual(0, CombatManager.Me.InputBlockCount, "Hide after a released hold subtracts nothing");
	}

	[Test]
	public void DwellHold_ShowHideWithoutRelease_Pairs()
	{
		var pageGo = CreateGameObject("test-select-page-2");
		var page = pageGo.AddComponent<OpponentSelectPage>();

		page.Show();
		page.Hide();
		Assert.AreEqual(0, CombatManager.Me.InputBlockCount, "Show->Hide pairs");
	}

	[Test]
	public void EnsureFacesRestored_NoFaces_NoThrow()
	{
		var pageGo = CreateGameObject("test-select-page-3");
		var page = pageGo.AddComponent<OpponentSelectPage>();
		Assert.DoesNotThrow(() => page.EnsureFacesRestored());
	}
}
