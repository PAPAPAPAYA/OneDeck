using NUnit.Framework;
using UnityEngine;

/// <summary>
/// EditMode tests for the selection dwell interaction release (2026-11-26, plan §4.4):
/// the page's CombatManager input hold must pair honestly — Show blocks once, the dwell
/// release unblocks once, later Hide/release calls subtract nothing (the counter does not
/// track requesters, and EnterCombat's ResetInputBlock would otherwise be eaten by a
/// stale unblock). EnsureFacesRestored is a safe no-op with no faces. 2026-11-29: plus
/// the leg2 pick preparation (panels stay alive + buttons dimmed + flight objects
/// recorded) and the F9 one-shot pick guard. (The lift/enlarge/FlightInProgress gates
/// are headless-untestable — covered by the Play verification row.)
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

	[Test]
	public void PrepareLeg2Flights_KeepsPanelsAlive_LeavesButtonsUntouched_RecordsPickedFlightObjects()
	{
		// 2026-11-29 fix1 (row 166) + 2026-11-30 revision B (row 167): the page is fixed
		// world content that the leg2 camera travel carries out through the bottom edge —
		// no panel is deactivated at the pick and NO button is dimmed (the both-button dim
		// read as a pressed-state cross-panel reaction in Play); the flight objects (plate
		// + faces) are recorded from the picked panel and the one-shot pick rides the gate
		// + _pickConsumed flag alone.
		var pageGo = CreateGameObject("test-select-page-leg2");
		var page = pageGo.AddComponent<OpponentSelectPage>();

		var plateBindings = new HudTextBinding[2];
		var buttons = new PhysButton[2];
		var panels = new OpponentSelectPanel[2];
		for (int i = 0; i < 2; i++)
		{
			var panelGo = CreateGameObject("test-panel-" + i);
			panels[i] = panelGo.AddComponent<OpponentSelectPanel>();
			var bgGo = CreateGameObject("test-panel-bg-" + i);
			bgGo.transform.SetParent(panelGo.transform, false);
			panels[i].panelBg = bgGo.AddComponent<SpriteRenderer>();
			var plateGo = CreateGameObject("test-panel-plate-" + i);
			plateGo.transform.SetParent(panelGo.transform, false);
			plateBindings[i] = plateGo.AddComponent<HudTextBinding>();
			panels[i].plateNameBinding = plateBindings[i];
			var buttonGo = CreateGameObject("test-panel-select-" + i);
			buttonGo.transform.SetParent(panelGo.transform, false);
			buttons[i] = buttonGo.AddComponent<PhysButton>();
			panels[i].selectButton = buttons[i];
			page.PanelViews.Add(panels[i]);
		}
		var faceA = CreateGameObject("test-face-a");
		var faceB = CreateGameObject("test-face-b");
		page.KeyCardFaces.Add(new[] { faceA });
		page.KeyCardFaces.Add(new[] { faceB });

		page.PrepareLeg2Flights(0);

		Assert.IsTrue(panels[0].gameObject.activeSelf, "picked panel stays alive (scrolls out with the camera)");
		Assert.IsTrue(panels[1].gameObject.activeSelf, "unpicked panel stays alive (scrolls out with the camera)");
		Assert.IsFalse(buttons[0].IsDisabled, "buttons are not dimmed at pick (revision B)");
		Assert.IsFalse(buttons[1].IsDisabled, "buttons are not dimmed at pick (revision B)");
		Assert.AreEqual(plateBindings[0].transform, page.PickedPlate, "plate flight object comes from the picked panel");
		Assert.AreEqual(faceA, page.PickedFaces[0], "face flight objects come from the picked panel");
	}

	[Test]
	public void Picked_IsOneShot_SecondCallDoesNotFireOnPicked()
	{
		// F9 (2026-11-29): a second leg2 coroutine must never launch — Picked is one-shot.
		// Reflection-invoke the private seam (the UI paths are gated by ShopInputGate +
		// SetDisabled; this closes the residual double-invoke window) with a live counter.
		var pageGo = CreateGameObject("test-select-page-pick");
		var page = pageGo.AddComponent<OpponentSelectPage>();
		page.Candidates.Add(new OpponentDeckEntry { deckId = 7, sessionNum = 1 });
		int fired = 0;
		page.onPicked = _ => fired++;

		var method = typeof(OpponentSelectPage).GetMethod("Picked",
			System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
		Assert.NotNull(method, "Picked seam exists");
		method.Invoke(page, new object[] { 0 });
		method.Invoke(page, new object[] { 0 });

		Assert.AreEqual(1, fired, "onPicked fired exactly once across two picks");
	}
}
