using System.Collections;
using System.Collections.Generic;
using DefaultNamespace.Managers;
using TMPro;
using UnityEditor;
using UnityEngine;

namespace OneDeckPlayTools
{
	/// <summary>
	/// OLM-1..10 + OLM-184 coroutine probe. A plain class, not a MonoBehaviour: editor-assembly
	/// MonoBehaviours cannot be AddComponent'ed, so StartRun() drives the iterator on the
	/// always-alive CombatManager via StartCoroutine. Every PASS carries the honest tier: T3 seed
	/// (progress/session/phase) + T2 snapshot/driver. A real cursor/wheel path and the real
	/// run-end landing remain manual T1 checks.
	/// </summary>
	public sealed class OuterLoopMatrixProbe
	{
		public static bool Running { get; private set; }
		public static string LastSummary { get; private set; } = "";

		private int _pass;
		private int _fail;
		private int _skip;
		private bool _seedOk;
		private bool _flowOk;
		private const string Tier = "tier=T3(seed)+T2(driver/snapshot)";

		public static void StartRun()
		{
			if (!EditorApplication.isPlaying)
			{
				Debug.LogWarning("[PROBE SKIP] OLM - not in Play Mode");
				return;
			}
			if (Running || OuterLoopRevealProbe.Running || OuterLoopSrerollProbe.Running)
			{
				Debug.LogWarning("[PROBE SKIP] OLM - a run is already active");
				return;
			}
			if (CombatManager.Me == null)
			{
				Debug.LogError("[PROBE FAIL] OLM - CombatManager.Me missing; cannot start");
				return;
			}
			// Editor-assembly MonoBehaviours cannot be AddComponent'ed, so the iterator rides on
			// the always-alive CombatManager host; Running flips only after the host is secured,
			// so a failed start never wedges the window button until a domain reload.
			Running = true;
			CombatManager.Me.StartCoroutine(new OuterLoopMatrixProbe().RunAll());
		}

		private IEnumerator RunAll()
		{
			_pass = _fail = _skip = 0;
			LastSummary = "";
			Application.runInBackground = true;
			int startFrame = Time.frameCount;
			Debug.Log("[PROBE START] OLM-1..10 + OLM-184 | " + Tier);
			yield return null;
			if (Time.frameCount == startFrame)
				Debug.LogWarning("[PROBE NOTE] frameCount did not climb on the first frame; check Application.runInBackground");

			yield return Case1To3();
			yield return Case4();
			yield return Case5();
			yield return Case6();
			yield return Case7();
			yield return Case8();
			yield return Case9();
			yield return Case10();
			yield return Case184();

			OuterLoopPlayFixtures.ForceExitForProbe();
			LastSummary = "pass=" + _pass + " fail=" + _fail + " skip=" + _skip;
			Debug.Log("[PROBE COVERAGE] OLM-1..10 + OLM-184 | " + Tier + " | T1 manual legs stay open");
			Debug.Log("[PROBE DONE] " + LastSummary);
			Running = false;
		}

		private void Check(bool ok, string id, string detail)
		{
			if (ok)
			{
				_pass++;
				Debug.Log("[PROBE PASS] " + id + " | " + Tier + " " + detail);
			}
			else
			{
				_fail++;
				Debug.LogError("[PROBE FAIL] " + id + " | " + Tier + " " + detail);
			}
		}

		private void Skip(string id, string reason)
		{
			_skip++;
			Debug.Log("[PROBE SKIP] " + id + " | " + reason);
		}

		private void SkipRows(string reason, params string[] ids)
		{
			for (int i = 0; i < ids.Length; i++) Skip(ids[i], reason);
		}

		private IEnumerator Reseed(OuterLoopPreset preset, bool includeUtility = false)
		{
			OuterLoopPlayFixtures.ForceExitForProbe();
			yield return null;
			_seedOk = OuterLoopPlayFixtures.Seed(preset, 0, includeUtility);
			if (_seedOk) yield return OuterLoopProbeKit.Sleep(0.55f);
		}

		private IEnumerator ClaimFirstPackAndFlipAll()
		{
			_flowOk = false;
			List<PhysButton> buttons = OuterLoopProbeKit.PackButtons();
			if (buttons == null || buttons.Count == 0) yield break;
			OuterLoopProbeKit.Click(buttons[0]);
			var spreadWait = new OuterLoopWait();
			yield return spreadWait.Run(() => OuterLoopProbeKit.SpreadItems().Count > 0, 2f);
			if (!spreadWait.ok) yield break;
			yield return OuterLoopProbeKit.Sleep(0.75f);
			List<GameObject> items = OuterLoopProbeKit.SpreadItems();
			if (items.Count == 0) yield break;
			for (int i = 0; i < items.Count; i++)
			{
				OuterLoopProbeKit.Flip(items[i]);
				yield return null;
			}
			var enabledWait = new OuterLoopWait();
			yield return enabledWait.Run(() =>
			{
				PhysButton b = ConfirmButton();
				return b != null && b.gameObject.activeInHierarchy && !b.IsDisabled;
			}, 3f);
			_flowOk = enabledWait.ok;
		}

		private static PhysButton ConfirmButton()
		{
			ShopSettleMode mode = ShopSettleMode.Me;
			return mode != null ? OuterLoopPlayReflection.GetField<PhysButton>(mode, "_confirmButton") : null;
		}

		private IEnumerator Case1To3()
		{
			yield return Reseed(OuterLoopPreset.G1_ThreePicks);
			if (!_seedOk)
			{
				SkipRows("seed failed", "OLM-1", "OLM-2", "OLM-3");
				yield break;
			}
			OuterLoopUiSnapshot s = OuterLoopUiSnapshotReader.Capture();
			OuterLoopRect pack = s.Rect("PackPanel");
			OuterLoopRect deck = s.Rect("DeckPanel");
			OuterLoopRect deckHeader = s.Rect("DeckHeader");
			OuterLoopRect upgrades = s.Rect("UpgradesPanel");
			Check(s.modeActive && s.stageOk && s.panelShown && s.packs.Count == 3, "OLM-1a",
				"mode=" + s.modeActive + " stageOk=" + s.stageOk + " panelShown=" + s.panelShown + " packs=" + s.packs.Count);
			Check(pack.valid && deck.valid && deckHeader.valid && !deck.Overlaps(pack, 0.001f) && deckHeader.yMax <= pack.yMin + 0.02f,
				"OLM-1b", "pack=" + pack + " deck=" + deck + " deckHeader=" + deckHeader);
			bool counterExpected = ShopSectionPanels.ShouldShowUpgradeCounter(s.upgradeCap);
			Check(s.upgradesPanelActive && s.upgradesHeaderActive && s.upgradeCounterActive == counterExpected && upgrades.valid, "OLM-1c",
				"upgradesActive=" + s.upgradesPanelActive + " header=" + s.upgradesHeaderActive + " counter=" + s.upgradeCounterActive + " expectedCounter=" + counterExpected + " upgradeCap=" + s.upgradeCap + " rect=" + upgrades);
			Check(!s.dimActive && !s.shopPanelActive && !s.rerollVisible && s.shopBoardCount == 0, "OLM-1d",
				"dim=" + s.dimActive + " shopPanel=" + s.shopPanelActive + " rerollVisible=" + s.rerollVisible + " board=" + s.shopBoardCount);
			Check(s.leaveButtonDisabled && s.leaveButtonLabel == "离开商店", "OLM-1e",
				"leave=[" + s.leaveButtonLabel + "] disabled=" + s.leaveButtonDisabled);

			List<PhysButton> buttons = OuterLoopProbeKit.PackButtons();
			List<TextMeshPro> labels = OuterLoopProbeKit.PackLabels();
			if (buttons.Count == 0 || labels.Count == 0)
			{
				SkipRows("no pack label", "OLM-2", "OLM-3");
				yield break;
			}
			OuterLoopProbeKit.Hover(buttons[0], true);
			yield return null;
			Check(labels[0] != null && labels[0].text == "选择", "OLM-2a", "hoverLabel=[" + (labels[0] != null ? labels[0].text : "null") + "]");
			OuterLoopProbeKit.PressOnly(buttons[0]);
			yield return null;
			yield return OuterLoopProbeKit.Sleep(0.75f);
			OuterLoopUiSnapshot landed = OuterLoopUiSnapshotReader.Capture();
			bool allFaceDown = landed.spread.Count > 0;
			for (int i = 0; i < landed.spread.Count; i++)
				if (landed.spread[i].kind == "card" && landed.spread[i].faceUp) allFaceDown = false;
			Check(landed.spread.Count > 0 && landed.spreadTotal == landed.spread.Count && allFaceDown, "OLM-2b",
				"spread=" + landed.spread.Count + " spreadTotal=" + landed.spreadTotal + " allFaceDown=" + allFaceDown);
			Check(landed.leaveButtonDisabled && landed.leaveButtonLabel == "离开商店", "OLM-2c",
				"beforeFlip leave=[" + landed.leaveButtonLabel + "] disabled=" + landed.leaveButtonDisabled);
			List<GameObject> items = OuterLoopProbeKit.SpreadItems();
			for (int i = 0; i < items.Count - 1; i++)
			{
				OuterLoopProbeKit.Flip(items[i]);
				yield return null;
			}
			yield return OuterLoopProbeKit.Sleep(0.45f);
			PhysButton leave = OuterLoopProbeKit.LeaveButton();
			Check(leave != null && leave.IsDisabled && leave.label.text == "离开商店", "OLM-2d",
				"leave=[" + (leave != null && leave.label != null ? leave.label.text : "null") + "] disabled=" + (leave != null && leave.IsDisabled));
			if (items.Count > 0)
			{
				OuterLoopProbeKit.Flip(items[items.Count - 1]);
				yield return null;
			}
			var wait = new OuterLoopWait();
			yield return wait.Run(() =>
			{
				PhysButton b = ConfirmButton();
				return b != null && b.gameObject.activeInHierarchy && !b.IsDisabled;
			}, 2f);
			leave = OuterLoopProbeKit.LeaveButton();
			PhysButton confirm = ConfirmButton();
			Check(wait.ok && confirm != null && confirm.gameObject.activeInHierarchy && !confirm.IsDisabled
				&& confirm.label != null && confirm.label.text == "下一卡包"
				&& leave != null && leave.IsDisabled && leave.label != null && leave.label.text == "离开商店", "OLM-2e",
				"waitOk=" + wait.ok + " confirm=[" + (confirm != null && confirm.label != null ? confirm.label.text : "null")
				+ "] confirmDisabled=" + (confirm == null || confirm.IsDisabled)
				+ " leave=[" + (leave != null && leave.label != null ? leave.label.text : "null") + "] leaveDisabled=" + (leave == null || leave.IsDisabled));
			if (confirm == null) yield break;

			OuterLoopProbeKit.Click(confirm);
			var next = new OuterLoopWait();
			yield return next.Run(() =>
			{
				ShopSettleMode mode = ShopSettleMode.Me;
				if (mode == null) return false;
				MetaSettleSession session = OuterLoopPlayReflection.GetField<MetaSettleSession>(mode, "_session");
				return session != null && session.CurrentPick == 1;
			}, 1.5f);
			Check(next.ok, "OLM-3a", "waitOk=" + next.ok + " elapsed=" + next.elapsed.ToString("0.###"));
			if (!next.ok) yield break;
			yield return OuterLoopProbeKit.Sleep(0.45f);
			OuterLoopUiSnapshot second = OuterLoopUiSnapshotReader.Capture();
			Check(second.headerPlain == "卡包 2/3" && second.currentPick == 1 && second.pickCount == 3, "OLM-3b",
				"header=[" + second.headerPlain + "] pick=" + second.currentPick + "/" + second.pickCount);
			Check(second.packs.Count == 3 && second.leaveButtonDisabled && second.leaveButtonLabel == "离开商店" && !second.confirmButtonActive, "OLM-3c",
				"packs=" + second.packs.Count + " leave=[" + second.leaveButtonLabel + "] disabled=" + second.leaveButtonDisabled
				+ " confirmActive=" + second.confirmButtonActive);
			Check(second.spread.Count == 0, "OLM-3d", "spreadAfterFlight=" + second.spread.Count);
		}

		private IEnumerator Case4()
		{
			OuterLoopPreset[] presets = { OuterLoopPreset.G1_LastPick, OuterLoopPreset.G4_Exit, OuterLoopPreset.G8_WideRow };
			int[] expected = { 2, 3, 4 };
			for (int c = 0; c < presets.Length; c++)
			{
				string tag = "OLM-4-" + presets[c];
				yield return Reseed(presets[c]);
				if (!_seedOk) { Skip(tag, "seed failed"); continue; }
				yield return ClaimFirstPackAndFlipAll();
				if (!_flowOk) { Skip(tag, "claim/flip driver did not light the forward button"); continue; }
				PhysButton confirm = ConfirmButton();
				PhysButton leave = OuterLoopProbeKit.LeaveButton();
				OuterLoopUiSnapshot mid = OuterLoopUiSnapshotReader.Capture();
				// 5A contract: claiming the last pack leaves PendingSettlement persisted until Exit();
				// the end screen must stay up (never auto-exit) with 开始新局 lit.
				Check(confirm != null && confirm.gameObject.activeInHierarchy && !confirm.IsDisabled
					&& confirm.label != null && confirm.label.text == "开始新局"
					&& leave != null && leave.IsDisabled && leave.label != null && leave.label.text == "离开商店"
					&& ShopSettleMode.Active && mid.pendingSettlement && mid.pendingSettlementAllClaimed, tag + "a",
					"confirm=[" + (confirm != null && confirm.label != null ? confirm.label.text : "null") + "]"
					+ " leave=[" + (leave != null && leave.label != null ? leave.label.text : "null") + "]"
					+ " active=" + ShopSettleMode.Active + " pending=" + mid.pendingSettlement
					+ " allClaimed=" + mid.pendingSettlementAllClaimed);
				if (confirm == null) continue;
				OuterLoopProbeKit.Click(confirm);
				var exitWait = new OuterLoopWait();
				yield return exitWait.Run(() => !ShopSettleMode.Active, 2f);
				Check(exitWait.ok, tag + "b", "exited=" + exitWait.ok + " elapsed=" + exitWait.elapsed.ToString("0.###"));
				if (!exitWait.ok) continue;
				yield return OuterLoopProbeKit.Sleep(0.4f);
				OuterLoopUiSnapshot after = OuterLoopUiSnapshotReader.Capture();
				Check(!after.modeActive && !after.pendingSettlement && after.shopBoardCount > 0 && after.shopPhysCount == after.shopBoardCount && after.playerPhysCount > 0,
					tag + "c", "board=" + after.shopBoardCount + " shopPhys=" + after.shopPhysCount + " playerPhys=" + after.playerPhysCount
					+ " pending=" + after.pendingSettlement);
				Check(after.deckSize == expected[c] && after.deckSlotFrameCount == expected[c] && after.upgradeCap == expected[c],
					tag + "d", "expected=" + expected[c] + " deckSize=" + after.deckSize + " deckFrames=" + after.deckSlotFrameCount + " upgradeCap=" + after.upgradeCap);
				Check(after.utilitySlotFrameCount == Mathf.Min(after.upgradeCap, after.utilityPanelMaxSlots), tag + "e",
					"frames=" + after.utilitySlotFrameCount + " cap=" + after.upgradeCap + " max=" + after.utilityPanelMaxSlots);
				Check(after.shopPanelActive && after.deckPanelActive && after.upgradesPanelActive && after.rerollVisible, tag + "f",
					"shop=" + after.shopPanelActive + " deck=" + after.deckPanelActive + " upgrades=" + after.upgradesPanelActive + " reroll=" + after.rerollVisible);
				Check(!after.leaveButtonDisabled && after.leaveButtonLabel == "离开商店" && after.lvText == "", tag + "g",
					"leave=[" + after.leaveButtonLabel + "] disabled=" + after.leaveButtonDisabled + " lv=[" + after.lvText + "]");
				Check(after.hp == after.hpMax && after.hpMax > 0 && after.purse > 0, tag + "h",
					"hp=" + after.hp + "/" + after.hpMax + " purse=" + after.purse);
			}
		}

		private IEnumerator Case5()
		{
			yield return Reseed(OuterLoopPreset.G1_ZeroPacks);
			if (!_seedOk) { Skip("OLM-5", "seed failed"); yield break; }
			OuterLoopUiSnapshot s = OuterLoopUiSnapshotReader.Capture();
			OuterLoopNamedRect packRect = s.FindRect("PackPanel");
			Check(!s.panelShown && s.packs.Count == 0 && packRect != null && !packRect.active, "OLM-5a",
				"panelShown=" + s.panelShown + " packs=" + s.packs.Count + " packPanelActive=" + (packRect != null && packRect.active));
			OuterLoopRect deck = s.Rect("DeckPanel");
			OuterLoopRect lv = s.Rect("LvChip");
			Check(s.deckPanelActive && deck.valid && lv.valid && deck.yMax <= lv.yMin + 0.02f, "OLM-5b",
				"deck=" + deck + " lv=" + lv + " deckActive=" + s.deckPanelActive);
			Check(!s.leaveButtonDisabled && s.leaveButtonLabel == "开始新局" && !s.confirmButtonActive, "OLM-5c",
				"leave=[" + s.leaveButtonLabel + "] disabled=" + s.leaveButtonDisabled + " confirmActive=" + s.confirmButtonActive);
			Check(!s.headerActive && string.IsNullOrEmpty(s.headerPlain) && s.packs.Count == 0, "OLM-5d",
				"headerActive=" + s.headerActive + " header=[" + s.headerPlain + "]");
			Check(s.modeActive && s.pendingSettlement && s.pendingSettlementAllClaimed, "OLM-5e",
				"modeActive=" + s.modeActive + " pending=" + s.pendingSettlement + " allClaimed=" + s.pendingSettlementAllClaimed);
			PhysButton endButton = OuterLoopProbeKit.LeaveButton();
			if (endButton != null && !endButton.IsDisabled)
			{
				OuterLoopProbeKit.Click(endButton);
				var endExitWait = new OuterLoopWait();
				yield return endExitWait.Run(() => !ShopSettleMode.Active, 2f);
				OuterLoopUiSnapshot afterEnd = OuterLoopUiSnapshotReader.Capture();
				Check(endExitWait.ok && !afterEnd.pendingSettlement, "OLM-5f",
					"exited=" + endExitWait.ok + " pending=" + afterEnd.pendingSettlement);
			}
		}

		private void CheckWideRow(OuterLoopUiSnapshot s, int expectedCount, string id)
		{
			OuterLoopRect panel = s.Rect("PackPanel");
			OuterLoopRect upgrades = s.Rect("UpgradesPanel");
			OuterLoopRect deck = s.Rect("DeckPanel");
			ShopUXManager ux = ShopUXManager.Instance;
			var layout = new ShopSettleMode.Layout();
			float expectedFaceW = 3.3f * (ux != null ? ux.physCardSize.x : 0.8f) * layout.packScaleFactor;
			float expectedFaceH = 4.7f * (ux != null ? ux.physCardSize.y : 0.8f) * layout.packScaleFactor;
			float pitchX = ux != null ? ux.xOffset : 2.9f;
			float pitchY = ux != null ? ux.yOffset : 4.5f;
			bool inside = s.packs.Count == expectedCount;
			bool noOverlap = upgrades.valid;
			bool labelsFit = true;
			bool authoredSize = s.packs.Count == expectedCount && expectedCount > 0;
			bool wrapped = s.packs.Count == expectedCount && expectedCount > 0;
			// Grid pitch and authored size use the face itself; peeking backs belong to faceRect only.
			OuterLoopRect firstFace = s.packs.Count > 0 ? s.packs[0].authoredFaceRect : null;
			if (firstFace == null || !firstFace.valid) wrapped = false;
			for (int i = 0; i < s.packs.Count; i++)
			{
				OuterLoopPackSnapshot p = s.packs[i];
				if (p.faceRect == null || !p.faceRect.valid || p.buttonRect == null || !p.buttonRect.valid || p.labelRect == null || !p.labelRect.valid) inside = false;
				else if (panel.valid && !panel.Contains(p.faceRect, 0.05f)) inside = false;
				if (p.faceRect != null && p.faceRect.Overlaps(upgrades, 0f)) noOverlap = false;
				if (p.buttonRect != null && p.buttonRect.Overlaps(upgrades, 0f)) noOverlap = false;
				if (p.labelRect != null && p.labelRect.Overlaps(upgrades, 0f)) noOverlap = false;
				if (p.labelRect == null || !p.labelRect.valid || p.buttonRect == null || !p.buttonRect.valid || !p.buttonRect.Contains(p.labelRect, 0.05f)) labelsFit = false;
				if (p.authoredFaceRect == null || !p.authoredFaceRect.valid
					|| Mathf.Abs(p.authoredFaceRect.Width - expectedFaceW) > 0.05f
					|| Mathf.Abs(p.authoredFaceRect.Height - expectedFaceH) > 0.05f) authoredSize = false;
				if (firstFace != null && firstFace.valid && p.authoredFaceRect != null && p.authoredFaceRect.valid)
				{
					int row = i / 3;
					int col = i % 3;
					float expectedX = firstFace.CenterX + col * pitchX;
					float expectedY = firstFace.CenterY - row * pitchY;
					if (Mathf.Abs(p.authoredFaceRect.CenterX - expectedX) > 0.06f
						|| Mathf.Abs(p.authoredFaceRect.CenterY - expectedY) > 0.06f) wrapped = false;
				}
			}
			bool panelsPinned = panel.valid && upgrades.valid && deck.valid
				&& s.upgradesPanelActive && s.deckPanelActive
				&& Mathf.Abs(panel.yMax - upgrades.yMax) <= 0.12f
				&& Mathf.Abs(panel.yMin - deck.yMax - layout.deckGap) <= 0.12f;
			Check(s.panelShown && s.packs.Count == expectedCount && inside, id + "a",
				"expectedPacks=" + expectedCount + " actual=" + s.packs.Count + " insideColumn=" + inside + " labels=" + string.Join(",", s.packs.ConvertAll(x => x.currentLabel)));
			Check(noOverlap, id + "b", "upgrades=" + upgrades + " packs=" + s.packs.Count + " noOverlap=" + noOverlap);
			Check(labelsFit, id + "c", "labelsFit=" + labelsFit);
			Check(authoredSize && wrapped, id + "d",
				"authoredSize=" + authoredSize + " wrapped=" + wrapped + " expectedFace=" + expectedFaceW.ToString("0.###") + "x"
				+ expectedFaceH.ToString("0.###") + " pitches=" + pitchX.ToString("0.##") + "," + pitchY.ToString("0.##")
				+ " faces=" + string.Join(";", s.packs.ConvertAll(x => x.authoredFaceRect != null ? x.authoredFaceRect.ToString() : "null"))
				+ " stacks=" + string.Join(";", s.packs.ConvertAll(x => x.faceRect != null ? x.faceRect.ToString() : "null")));
			Check(panelsPinned, id + "e",
				"pack=" + panel + " upgrades=" + upgrades + " deck=" + deck + " gap=" + (panel.yMin - deck.yMax).ToString("0.###")
				+ " active(upgrades/deck)=" + s.upgradesPanelActive + "/" + s.deckPanelActive);
		}

		private IEnumerator Case6()
		{
			yield return Reseed(OuterLoopPreset.G8_WideRow);
			if (_seedOk)
			{
				yield return OuterLoopProbeKit.Sleep(0.25f);
				OuterLoopUiSnapshot s = OuterLoopUiSnapshotReader.Capture();
				CheckWideRow(s, 4, "OLM-6a-");
			}
			else Skip("OLM-6a", "G8_WideRow seed failed");

			yield return Reseed(OuterLoopPreset.G10_FixedXp5);
			if (_seedOk)
			{
				yield return OuterLoopProbeKit.Sleep(0.25f);
				OuterLoopUiSnapshot s = OuterLoopUiSnapshotReader.Capture();
				CheckWideRow(s, 4, "OLM-6b-");
			}
			else Skip("OLM-6b", "G10_FixedXp5 seed failed");
		}

		private IEnumerator Case7()
		{
			yield return Reseed(OuterLoopPreset.G1_ThreePicks);
			if (!_seedOk) { Skip("OLM-7", "seed failed"); yield break; }
			OuterLoopUiSnapshot initial = OuterLoopUiSnapshotReader.Capture();
			ShopUXManager ux = ShopUXManager.Instance;
			float initialOffset = initial.scrollOffsetY;
			float applied = 0f;
			for (int i = 0; i < 40; i++)
			{
				applied = ux.ApplyScrollDeltaForProbe(-1f);
				if (Mathf.Abs(applied) < 0.0001f) break;
			}
			yield return null;
			OuterLoopUiSnapshot floor = OuterLoopUiSnapshotReader.Capture();
			Check(floor.scrollOffsetY < initialOffset - 0.5f && Mathf.Abs(floor.scrollOffsetY - floor.scrollMinY) < 0.05f, "OLM-7a",
				"initial=" + initialOffset.ToString("0.###") + " floor=" + floor.scrollOffsetY.ToString("0.###") + " min=" + floor.scrollMinY.ToString("0.###"));
			Check(floor.playerCardsOnScreen > 0, "OLM-7b", "deckCardsOnScreen=" + floor.playerCardsOnScreen + " floor=" + floor.scrollOffsetY.ToString("0.###"));
			float restoreDelta = (initialOffset - floor.scrollOffsetY) / Mathf.Max(0.0001f, ux.cameraScrollSpeed);
			ux.ApplyScrollDeltaForProbe(restoreDelta);
			yield return null;
			OuterLoopUiSnapshot back = OuterLoopUiSnapshotReader.Capture();
			Check(Mathf.Abs(back.scrollOffsetY - initialOffset) < 0.05f, "OLM-7c",
				"restored=" + back.scrollOffsetY.ToString("0.###") + " wanted=" + initialOffset.ToString("0.###"));
		}

		private IEnumerator Case8()
		{
			yield return Reseed(OuterLoopPreset.G1_ThreePicks);
			if (!_seedOk) { Skip("OLM-8", "seed failed"); yield break; }
			OuterLoopUiSnapshot before = OuterLoopUiSnapshotReader.Capture();
			PhysButton leave = OuterLoopProbeKit.LeaveButton();
			Check(leave != null && leave.IsDisabled && leave.label.text == "离开商店", "OLM-8a",
				"leave=[" + (leave != null && leave.label != null ? leave.label.text : "null") + "] disabled=" + (leave != null && leave.IsDisabled));
			if (leave == null) yield break;
			float denyShift = OuterLoopPlayReflection.GetField<float>(leave, "denyShift");
			OuterLoopVectorTrack track = OuterLoopProbeKit.VisualOffsetTrack(leave, "leaveVisual");
			OuterLoopProbeKit.Hover(leave, true);
			int frame0 = Time.frameCount;
			yield return OuterLoopProbeKit.Sample(0.9f, track);
			Check(Time.frameCount > frame0, "OLM-8-frame", "frame0=" + frame0 + " frame1=" + Time.frameCount);
			Check(track.PeakDistanceFromRest() >= 0.5f * denyShift, "OLM-8b",
				"peak=" + track.PeakDistanceFromRest().ToString("0.####") + " threshold=" + (0.5f * denyShift).ToString("0.####") + " samples=" + track.values.Count);
			Check(track.EndDistanceFromRest() < 0.05f, "OLM-8c", "endOffset=" + track.EndDistanceFromRest().ToString("0.####"));
			OuterLoopProbeKit.Hover(leave, false);
			OuterLoopUiSnapshot after = OuterLoopUiSnapshotReader.Capture();
			Check(ShopSettleMode.Active && after.currentPick == before.currentPick && after.currentPick == 0 && after.spreadTotal == 0, "OLM-8d",
				"active=" + ShopSettleMode.Active + " pick=" + after.currentPick + " spread=" + after.spreadTotal);

			List<PhysButton> buttons = OuterLoopProbeKit.PackButtons();
			List<TextMeshPro> labels = OuterLoopProbeKit.PackLabels();
			if (buttons.Count > 0 && labels.Count > 0)
			{
				OuterLoopProbeKit.Hover(buttons[0], true);
				yield return null;
				Check(labels[0] != null && labels[0].text == "选择", "OLM-8e", "positiveControl=[" + (labels[0] != null ? labels[0].text : "null") + "]");
				OuterLoopProbeKit.Hover(buttons[0], false);
				yield return null;
				Check(labels[0] != null && labels[0].text == before.packs[0].restLabel, "OLM-8f",
					"restored=[" + (labels[0] != null ? labels[0].text : "null") + "]");
			}
			else Skip("OLM-8e", "no pack button for the positive control");
		}

		private IEnumerator Case9()
		{
			yield return Reseed(OuterLoopPreset.G1_LastPick, true);
			if (!_seedOk) { Skip("OLM-9", "seed failed"); yield break; }
			OuterLoopUiSnapshot s = OuterLoopUiSnapshotReader.Capture();
			bool deckAllDisabled = true;
			bool deckHasButton = true;
			int deckCount = 0;
			for (int i = 0; i < s.sells.Count; i++)
			{
				OuterLoopSellSnapshot sell = s.sells[i];
				if (sell.group != "deck") continue;
				deckCount++;
				if (!sell.hasPriceButton) deckHasButton = false;
				if (!sell.disabled) deckAllDisabled = false;
			}
			Check(deckCount > 0 && deckHasButton && deckAllDisabled, "OLM-9a",
				"deckSells=" + deckCount + " hasPriceButton=" + deckHasButton + " allDisabled=" + deckAllDisabled);
			bool upExists = false;
			bool upAllDisabled = true;
			for (int i = 0; i < s.sells.Count; i++)
			{
				OuterLoopSellSnapshot sell = s.sells[i];
				if (sell.group != "upgrades") continue;
				upExists = true;
				if (!sell.disabled) upAllDisabled = false;
			}
			if (upExists) Check(upAllDisabled, "OLM-9b", "upgradesSells=" + s.sells.FindAll(x => x.group == "upgrades").Count + " allDisabled=" + upAllDisabled);
			else Skip("OLM-9b", "no utility passive in the seeded deck");

			ShopUXManager ux = ShopUXManager.Instance;
			if (ux.SpawnedPlayerCards.Count > 0)
			{
				ShopCardView view = ux.SpawnedPlayerCards[0].GetComponent<ShopCardView>();
				PhysButton price = view != null ? OuterLoopPlayReflection.GetField<PhysButton>(view, "_priceButton") : null;
				if (price != null)
				{
					float denyShift = OuterLoopPlayReflection.GetField<float>(price, "denyShift");
					OuterLoopVectorTrack track = OuterLoopProbeKit.VisualOffsetTrack(price, "deckPriceVisual");
					OuterLoopProbeKit.Hover(price, true);
					yield return OuterLoopProbeKit.Sample(0.9f, track);
					Check(track.PeakDistanceFromRest() >= 0.5f * denyShift, "OLM-9c",
						"peak=" + track.PeakDistanceFromRest().ToString("0.####") + " threshold=" + (0.5f * denyShift).ToString("0.####"));
					OuterLoopProbeKit.PressOnly(price);
					yield return null;
					OuterLoopProbeKit.Hover(price, false);
					yield return null;
					OuterLoopUiSnapshot afterAttempt = OuterLoopUiSnapshotReader.Capture();
					Check(afterAttempt.purse == s.purse && afterAttempt.deckTypeIds.Count == s.deckTypeIds.Count, "OLM-9d",
						"purse " + s.purse + "->" + afterAttempt.purse + " deck " + s.deckTypeIds.Count + "->" + afterAttempt.deckTypeIds.Count);
				}
				else Skip("OLM-9c", "no price button on the first deck card");
			}
			else Skip("OLM-9c", "no spawned deck card");

			yield return ClaimFirstPackAndFlipAll();
			if (!_flowOk) { Skip("OLM-9e", "claim/flip driver failed"); yield break; }
			PhysButton confirm = ConfirmButton();
			if (confirm == null || !confirm.gameObject.activeInHierarchy || confirm.IsDisabled)
			{ Skip("OLM-9e", "no enabled confirm button"); yield break; }
			OuterLoopProbeKit.Click(confirm);
			var exitWait = new OuterLoopWait();
			yield return exitWait.Run(() => !ShopSettleMode.Active, 2f);
			if (!exitWait.ok) { Skip("OLM-9e", "exit did not complete"); yield break; }
			yield return OuterLoopProbeKit.Sleep(0.4f);
			OuterLoopUiSnapshot after = OuterLoopUiSnapshotReader.Capture();
			bool anyEnabled = false;
			int enabledIndex = -1;
			for (int i = 0; i < after.sells.Count; i++)
			{
				OuterLoopSellSnapshot sell = after.sells[i];
				if (sell.group == "deck" && sell.hasPriceButton && !sell.disabled) { anyEnabled = true; enabledIndex = sell.index; break; }
			}
			Check(!after.modeActive && !after.pendingSettlement && anyEnabled, "OLM-9e", "modeActive=" + after.modeActive + " pending=" + after.pendingSettlement + " anyDeckSellEnabled=" + anyEnabled);
			if (anyEnabled && enabledIndex >= 0 && enabledIndex < ShopUXManager.Instance.SpawnedPlayerCards.Count)
			{
				ShopCardView view = ShopUXManager.Instance.SpawnedPlayerCards[enabledIndex].GetComponent<ShopCardView>();
				PhysButton price = view != null ? OuterLoopPlayReflection.GetField<PhysButton>(view, "_priceButton") : null;
				if (price != null)
				{
					OuterLoopUiSnapshot beforeSell = OuterLoopUiSnapshotReader.Capture();
					OuterLoopProbeKit.Click(price);
					yield return OuterLoopProbeKit.Sleep(0.3f);
					OuterLoopUiSnapshot afterSell = OuterLoopUiSnapshotReader.Capture();
					Check(afterSell.purse != beforeSell.purse || afterSell.deckTypeIds.Count != beforeSell.deckTypeIds.Count, "OLM-9f",
						"purse " + beforeSell.purse + "->" + afterSell.purse + " deck " + beforeSell.deckTypeIds.Count + "->" + afterSell.deckTypeIds.Count);
				}
			}
			else Skip("OLM-9f", "no enabled deck sell button after exit");
		}

		private IEnumerator Case10()
		{
			yield return Reseed(OuterLoopPreset.Graduated_WithPicks);
			if (!_seedOk) { Skip("OLM-10", "seed failed"); yield break; }
			OuterLoopUiSnapshot s = OuterLoopUiSnapshotReader.Capture();
			Check(s.ownedCount > 0 && !s.panelShown && s.packs.Count == 0 && !s.headerActive, "OLM-10a",
				"owned=" + s.ownedCount + " panelShown=" + s.panelShown + " packs=" + s.packs.Count + " headerActive=" + s.headerActive);
			OuterLoopRect deck = s.Rect("DeckPanel");
			OuterLoopRect lv = s.Rect("LvChip");
			Check(s.deckPanelActive && deck.valid && lv.valid && deck.yMax <= lv.yMin + 0.02f, "OLM-10b",
				"deck=" + deck + " lv=" + lv);
			int expectedLv = s.firstPickIndex - 1;
			Check(s.lvText == "LV" + Mathf.Min(expectedLv, 31), "OLM-10c", "lv=[" + s.lvText + "] expected=LV" + Mathf.Min(expectedLv, 31));
			Check(!s.leaveButtonDisabled && s.leaveButtonLabel == "开始新局" && s.modeActive && s.pendingSettlement, "OLM-10d",
				"leave=[" + s.leaveButtonLabel + "] disabled=" + s.leaveButtonDisabled + " modeActive=" + s.modeActive + " pending=" + s.pendingSettlement);
		}

		private IEnumerator Case184()
		{
			yield return Reseed(OuterLoopPreset.G21_MaxSlots);
			if (!_seedOk) { Skip("OLM-184", "seed failed"); yield break; }
			OuterLoopUiSnapshot s = OuterLoopUiSnapshotReader.Capture();
			Check(s.deckSize == 14 && s.upgradeCap == 14 && s.maxDeckSize == 14 && s.maxUpgradeSlots == 14, "OLM-184a",
				"deck=" + s.deckSize + "/" + s.maxDeckSize + " upgrades=" + s.upgradeCap + "/" + s.maxUpgradeSlots);
			Check(s.utilitySlotFrameCount == 14 && s.utilitySlotFrameCount == Mathf.Min(s.upgradeCap, s.utilityPanelMaxSlots), "OLM-184b",
				"frames=" + s.utilitySlotFrameCount + " cap=" + s.upgradeCap + " panelMax=" + s.utilityPanelMaxSlots);
			Check(s.deckSlotFrameCount == 14 && s.utilitySlotRowCount == 5 && s.deckSlotRowCount == 5, "OLM-184c",
				"deckFrames=" + s.deckSlotFrameCount + " utilityRows=" + s.utilitySlotRowCount + " deckRows=" + s.deckSlotRowCount);
			Check(s.upgradesPanelActive && s.upgradesHeaderActive && s.upgradeCounterActive && s.upgradeCounterText.Contains("14"), "OLM-184d",
				"panel=" + s.upgradesPanelActive + " header=" + s.upgradesHeaderActive + " counterActive=" + s.upgradeCounterActive + " counter=[" + s.upgradeCounterText + "]");
			// Sparse physical decks occupy the band's first row (R3): the floor shows the empty
			// tail rows, so deck-card visibility is asserted at the scroll TOP, not the floor.
			ShopUXManager ux = ShopUXManager.Instance;
			for (int i = 0; i < 40; i++)
			{
				float applied = ux.ApplyScrollDeltaForProbe(-1f);
				if (Mathf.Abs(applied) < 0.0001f) break;
			}
			yield return null;
			OuterLoopUiSnapshot floor = OuterLoopUiSnapshotReader.Capture();
			Check(Mathf.Abs(floor.scrollOffsetY - floor.scrollMinY) < 0.05f, "OLM-184e",
				"scroll=" + floor.scrollOffsetY.ToString("0.###") + " min=" + floor.scrollMinY.ToString("0.###"));
			for (int i = 0; i < 80; i++)
			{
				float applied = ux.ApplyScrollDeltaForProbe(1f);
				if (Mathf.Abs(applied) < 0.0001f) break;
			}
			yield return null;
			OuterLoopUiSnapshot top = OuterLoopUiSnapshotReader.Capture();
			Check(top.playerCardsOnScreen > 0, "OLM-184f",
				"deckOnScreen=" + top.playerCardsOnScreen + " scroll=" + top.scrollOffsetY.ToString("0.###") + " max=" + top.scrollMaxY.ToString("0.###"));
		}
	}
}
