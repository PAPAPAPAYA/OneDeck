using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using DefaultNamespace.Managers;
using UnityEditor;
using UnityEngine;

namespace OneDeckPlayTools
{
	/// <summary>
	/// OLSR-1..3 / OLG5-1..4 probes for the Plan A sreroll (转运, per-visit shop free rerolls) and
	/// G5 (反悔, fixed_g5_settle_reroll) features. Plain class, not a MonoBehaviour: Start*() drives
	/// the iterator on the always-alive CombatManager via StartCoroutine. Every seed goes through
	/// OuterLoopPlayFixtures (sandbox mirror under %TEMP%), and the finally block exits any active
	/// settle and calls RestoreSandbox(), which reloads the real save from disk. Driving is T2
	/// (PhysButton clicks, flip-card clicks, snapshot reflection); T1 human eye check stays manual.
	/// </summary>
	public sealed class OuterLoopSrerollProbe
	{
		public static bool Running { get; private set; }
		public static string LastSummary { get; private set; } = "";

		private const string Tier = "tier=T3(seed)+T2(driver/snapshot)";
		private const string SettleRerollId = "fixed_g5_settle_reroll";
		private const string SrerollId = "sreroll";
		private const string RegressionId = "RC-20261230-g5-settle-reroll-dim-disable";

		private int _pass;
		private int _fail;
		private int _skip;
		private bool _seedOk;
		private RegressionEvidenceRun _evidence;

		// Sibling leaves, NOT children of "Tools/Play/Outer Loop Playground": a submenu path under the
		// window's menu item turns that item into a submenu folder, so its Open() never runs.
		[MenuItem("Tools/Play/Outer Loop Sreroll & G5 Probe (OLSR/OLG5)")]
		public static void StartRun() { StartInternal(true, true); }

		[MenuItem("Tools/Play/Outer Loop Sreroll Suite (OLSR-1..3)")]
		public static void StartSrerollRun() { StartInternal(true, false); }

		[MenuItem("Tools/Play/Outer Loop G5 Reroll Suite (OLG5-1..4)")]
		public static void StartG5Run() { StartInternal(false, true); }

		private static void StartInternal(bool runOlsr, bool runOlg5)
		{
			if (!EditorApplication.isPlaying)
			{
				Debug.LogWarning("[PROBE SKIP] OLSR/OLG5 - not in Play Mode");
				return;
			}
			if (Running || OuterLoopMatrixProbe.Running || OuterLoopRevealProbe.Running)
			{
				Debug.LogWarning("[PROBE SKIP] OLSR/OLG5 - a probe run is already active");
				return;
			}
			if (CombatManager.Me == null)
			{
				Debug.LogError("[PROBE FAIL] OLSR/OLG5 - CombatManager.Me missing; cannot start");
				return;
			}
			Running = true;
			CombatManager.Me.StartCoroutine(new OuterLoopSrerollProbe().RunAll(runOlsr, runOlg5));
		}

		// ------------------------------------------------------------------ pure predicates

		/// <summary>G5 settle reroll: same pick, same granted count, RowRevision +1, OpenId moved.</summary>
		public static bool RerollPreservedPickAndAdvancedRevision(int curBefore, int curAfter,
			int grantedBefore, int grantedAfter, int revBefore, int revAfter, string openBefore, string openAfter)
		{
			return curBefore == curAfter && grantedBefore == grantedAfter
				&& revAfter == revBefore + 1 && !string.IsNullOrEmpty(openAfter) && openAfter != openBefore;
		}

		/// <summary>The rev suffix rides on BaseOpenId: OpenId == BaseOpenId + "-r" + revision.</summary>
		public static bool OpenIdFollowsRevision(string baseOpenId, int revision, string openId)
		{
			return !string.IsNullOrEmpty(baseOpenId) && openId == baseOpenId + "-r" + revision;
		}

		/// <summary>Shop free reroll: one free reroll consumed (from a positive balance), paid counter and purse untouched.</summary>
		public static bool FreeRerollConsumedWithoutPayment(int freeBefore, int freeAfter, int paidBefore,
			int paidAfter, int purseBefore, int purseAfter)
		{
			return freeBefore > 0 && freeAfter == freeBefore - 1 && paidAfter == paidBefore && purseAfter == purseBefore;
		}

		/// <summary>Claim-time roster cap: a granted id rises exactly one tier and never passes cap.</summary>
		public static bool ClaimRespectsRosterCap(int tierBefore, int tierAfter, int cap, bool granted)
		{
			if (cap <= 0 || tierAfter > cap) return false;
			return granted ? tierAfter == tierBefore + 1 : tierAfter == tierBefore;
		}

		// ------------------------------------------------------------------ coroutine driver

		private IEnumerator RunAll(bool runOlsr, bool runOlg5)
		{
			_pass = _fail = _skip = 0;
			LastSummary = "";
			_evidence = runOlg5
				? new RegressionEvidenceRun("outerloop-sreroll-" + DateTime.Now.ToString("yyyyMMdd-HHmmss"))
				: null;
			Application.runInBackground = true;
			int startFrame = Time.frameCount;
			Debug.Log("[PROBE START] " + (runOlsr ? "OLSR-1..3 " : "") + (runOlg5 ? "OLG5-1..4 " : "")
				+ "sreroll / G5 | " + Tier);
			yield return null;
			if (Time.frameCount == startFrame)
				Debug.LogWarning("[PROBE NOTE] frameCount did not climb on the first frame; check Application.runInBackground");
			try
			{
				OuterLoopPlayFixtures.EnsureSandbox();
				if (runOlsr) yield return SrerollSuite();
				if (runOlg5) yield return G5Suite();
				FinishSummary();
			}
			finally
			{
				// Exit is synchronous and clears PendingSettlement through the saving setter while the
				// override still points at the sandbox file; RestoreSandbox then resets the fake
				// progress in memory, restores the override to the real path and reloads it from disk.
				// No yields here: C# forbids yield return inside a finally block.
				OuterLoopPlayFixtures.ForceExitForProbe();
				OuterLoopPlayFixtures.RestoreSandbox();
				bool completed = !string.IsNullOrEmpty(LastSummary);
				if (string.IsNullOrEmpty(LastSummary))
					LastSummary = "aborted (exception; see Console) pass=" + _pass + " fail=" + _fail + " skip=" + _skip;
				if (_evidence != null)
				{
					// Only a fully completed G5 suite with no failures or skips is decisive evidence
					// for the dim-close regression; aborted or skipped runs must not self-certify.
					bool ok = completed && _fail == 0 && _skip == 0;
					string detail = "OLSR/OLG5 Play probe " + LastSummary + " (" + Tier + ")";
					if (ok) _evidence.Pass(RegressionId, "T2", detail);
					else _evidence.Fail(RegressionId, "T2", detail);
					_evidence.Dispose();
					_evidence = null;
				}
				Running = false;
			}
			Debug.Log("[PROBE COVERAGE] OLSR/OLG5 | " + Tier + " | T1 human eye check stays open");
			Debug.Log("[PROBE DONE] " + LastSummary);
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
			Debug.LogWarning("[PROBE SKIP] " + id + " | " + reason);
		}

		private void SkipRows(string reason, params string[] ids)
		{
			for (int i = 0; i < ids.Length; i++) Skip(ids[i], reason);
		}

		private void FinishSummary()
		{
			LastSummary = "pass=" + _pass + " fail=" + _fail + " skip=" + _skip;
		}

		private IEnumerator Reseed(OuterLoopPreset preset)
		{
			OuterLoopPlayFixtures.ForceExitForProbe();
			yield return null;
			_seedOk = OuterLoopPlayFixtures.Seed(preset, 0, false);
			if (_seedOk)
			{
				yield return OuterLoopProbeKit.Sleep(0.55f);
				yield return WaitInputReady(3f);
			}
		}

		// ------------------------------------------------------------------ reflection helpers

		private static MetaSettleSession Session()
		{
			ShopSettleMode mode = ShopSettleMode.Me;
			return mode != null ? OuterLoopPlayReflection.GetField<MetaSettleSession>(mode, "_session") : null;
		}

		private static PhysButton ConfirmButton()
		{
			ShopSettleMode mode = ShopSettleMode.Me;
			return mode != null ? OuterLoopPlayReflection.GetField<PhysButton>(mode, "_confirmButton") : null;
		}

		private static PhysButton SettleRerollButton()
		{
			ShopSettleMode mode = ShopSettleMode.Me;
			return mode != null ? OuterLoopPlayReflection.GetField<PhysButton>(mode, "_settleRerollButton") : null;
		}

		private static MetaConfigSO Cfg()
		{
			PhaseManager phase = UnityEngine.Object.FindFirstObjectByType<PhaseManager>(FindObjectsInactive.Include);
			return phase != null ? phase.metaConfig : null;
		}

		private static ShopManager Shop()
		{
			return ShopManager.me;
		}

		private static string SrerollName()
		{
			ShopSettleMode mode = ShopSettleMode.Me;
			return mode != null ? mode.MetaName(SrerollId) : SrerollId;
		}

		private static string SrerollEffect()
		{
			ShopSettleMode mode = ShopSettleMode.Me;
			return mode != null ? "> " + mode.MetaEffect(SrerollId) : "";
		}

		private static OuterLoopSpreadSnapshot FindTile(OuterLoopUiSnapshot snapshot, string metaTileName)
		{
			if (snapshot == null || snapshot.spread == null) return null;
			for (int i = 0; i < snapshot.spread.Count; i++)
			{
				OuterLoopSpreadSnapshot item = snapshot.spread[i];
				if (item != null && item.metaTileName == metaTileName) return item;
			}
			return null;
		}

		private static OuterLoopSpreadSnapshot FindSpreadByName(OuterLoopUiSnapshot snapshot, string objectName)
		{
			if (snapshot == null || snapshot.spread == null) return null;
			for (int i = 0; i < snapshot.spread.Count; i++)
			{
				OuterLoopSpreadSnapshot item = snapshot.spread[i];
				if (item != null && item.objectName == objectName) return item;
			}
			return null;
		}

		private static int PacksOverlappingButton(OuterLoopUiSnapshot snapshot, OuterLoopRect buttonRect)
		{
			if (snapshot == null || snapshot.packs == null || !buttonRect.valid) return 0;
			int overlaps = 0;
			for (int i = 0; i < snapshot.packs.Count; i++)
			{
				OuterLoopRect packRect = snapshot.packs[i].faceRect;
				if (packRect.valid && buttonRect.Overlaps(packRect, 0.001f)) overlaps++;
			}
			return overlaps;
		}

		private static bool InvokeResetVisitCounters(ShopManager shop)
		{
			if (shop == null) return false;
			MethodInfo method = typeof(ShopManager).GetMethod("ResetVisitCounters",
				BindingFlags.Instance | BindingFlags.NonPublic);
			if (method == null) return false;
			method.Invoke(shop, null);
			return true;
		}

		// ------------------------------------------------------------------ UI drive helpers

		/// <summary>Bounded wait for the reference-counted shop input gate to release after a transition.</summary>
		private IEnumerator WaitInputReady(float timeoutSeconds)
		{
			var wait = new OuterLoopWait();
			yield return wait.Run(() => ShopSettleMode.Active && !ShopInputGate.Blocked && !GamePause.GameplayBlocked, timeoutSeconds);
		}

		/// <summary>Clicks the reveal confirm button once the input gate and button state allow it.</summary>
		private IEnumerator ClickConfirmWhenReady(float timeoutSeconds)
		{
			yield return WaitInputReady(timeoutSeconds);
			PhysButton confirm = ConfirmButton();
			if (confirm != null && confirm.gameObject.activeInHierarchy && !confirm.IsDisabled)
				OuterLoopProbeKit.Click(confirm);
		}

		/// <summary>Clicks pack <paramref name="packIndex"/> via its real PhysButton and waits for the spread.</summary>
		private IEnumerator OpenPack(int packIndex, OuterLoopWait spreadWait)
		{
			spreadWait.ok = false;
			// Claim transitions block the gate for ~0.6s; a fixed sleep let the press get swallowed
			// (OLSR-3d spread=0). Wait for the gate, then re-read the list because the old buttons
			// may already be destroyed by the rebuild.
			yield return WaitInputReady(3f);
			List<PhysButton> buttons = OuterLoopProbeKit.PackButtons();
			if (buttons == null || packIndex < 0 || packIndex >= buttons.Count) yield break;
			PhysButton pack = buttons[packIndex];
			if (pack == null || !pack.gameObject.activeInHierarchy || pack.IsDisabled) yield break;
			OuterLoopProbeKit.Click(pack);
			yield return spreadWait.Run(() => OuterLoopProbeKit.SpreadItems().Count > 0, 2f);
			if (spreadWait.ok) yield return OuterLoopProbeKit.Sleep(0.75f);
		}

		private IEnumerator FlipAllAndWaitConfirm(OuterLoopWait confirmWait)
		{
			confirmWait.ok = false;
			List<GameObject> items = OuterLoopProbeKit.SpreadItems();
			if (items.Count == 0) yield break;
			for (int i = 0; i < items.Count; i++)
			{
				OuterLoopProbeKit.Flip(items[i]);
				yield return null;
			}
			yield return confirmWait.Run(() =>
			{
				PhysButton b = ConfirmButton();
				return b != null && b.gameObject.activeInHierarchy && !b.IsDisabled;
			}, 3f);
		}

		/// <summary>Clicks the reveal confirm button and waits until the session reaches the next pick.</summary>
		private IEnumerator ClickConfirmAndWaitPick(int expectedPick, OuterLoopWait pickWait)
		{
			pickWait.ok = false;
			yield return WaitInputReady(3f);
			PhysButton confirm = ConfirmButton();
			if (confirm == null || !confirm.gameObject.activeInHierarchy || confirm.IsDisabled) yield break;
			OuterLoopProbeKit.Click(confirm);
			yield return pickWait.Run(() =>
			{
				MetaSettleSession s = Session();
				return ShopSettleMode.Active && s != null && s.CurrentPick == expectedPick;
			}, 1.5f);
			if (!pickWait.ok) yield break;
			var dimWait = new OuterLoopWait();
			yield return dimWait.Run(() => !ShopSettleMode.RevealDimVisible && Session() != null && Session().CurrentPick == expectedPick, 2f);
			yield return OuterLoopProbeKit.Sleep(0.25f);
		}

		// ------------------------------------------------------------------ OLSR-1..3

		private IEnumerator SrerollSuite()
		{
			yield return Reseed(OuterLoopPreset.G11_SrerollUpgradePack);
			if (!_seedOk)
			{
				SkipRows("seed failed", "OLSR-1a", "OLSR-1b", "OLSR-1c", "OLSR-1d", "OLSR-1e",
					"OLSR-2a", "OLSR-2b", "OLSR-2c", "OLSR-3a", "OLSR-3b", "OLSR-3c", "OLSR-3d");
				yield break;
			}
			OuterLoopUiSnapshot start = OuterLoopUiSnapshotReader.Capture();
			MetaSettleSession session = Session();
			MetaProgress progress = MetaProgressStore.Current;
			MetaConfigSO cfg = Cfg();
			ShopManager shop = Shop();
			bool metaFirst = start.packs.Count == 4 && start.offerRowWidth == 4
				&& start.packs[0].offerKind == (int)MetaOfferKind.Meta && start.packs[0].metaIds == "sreroll|xp"
				&& start.packs[1].offerKind == (int)MetaOfferKind.Meta && start.packs[1].metaIds == "sreroll|hp";
			Check(metaFirst && session != null && progress != null && cfg != null && shop != null, "OLSR-1a",
				"packs=" + start.packs.Count + " rowWidth=" + start.offerRowWidth
				+ " pack0=[" + (start.packs.Count > 0 ? start.packs[0].metaIds : "") + "]"
				+ " pack1=[" + (start.packs.Count > 1 ? start.packs[1].metaIds : "") + "]");
			Check(start.settleRerollUnlocked && start.settleRerollButtonActive && !start.settleRerollButtonDisabled
				&& start.settleRerollButtonLabel == ShopSettleMode.SettleRerollLabel(1), "OLSR-1b",
				"unlocked=" + start.settleRerollUnlocked + " active=" + start.settleRerollButtonActive
				+ " disabled=" + start.settleRerollButtonDisabled + " label=[" + start.settleRerollButtonLabel + "]");
			if (!metaFirst || session == null || progress == null || cfg == null || shop == null) yield break;

			int freeBefore = shop.FreeRerollsLeft;
			int tierBefore = progress.MetaTier(SrerollId);
			string srerollName = SrerollName();
			string srerollEffect = SrerollEffect();
			var spreadWait = new OuterLoopWait();
			var confirmWait = new OuterLoopWait();
			var pickWait = new OuterLoopWait();
			yield return OpenPack(0, spreadWait);
			OuterLoopUiSnapshot spread = OuterLoopUiSnapshotReader.Capture();
			OuterLoopSpreadSnapshot srerollTile = FindTile(spread, srerollName);
			bool faceOk = spreadWait.ok && spread.revealDimVisible && srerollTile != null && srerollTile.metaFacePresent
				&& srerollTile.metaTileCaption == MetaCardFaceView.UpgradeCaption
				&& srerollTile.metaTileEffect == srerollEffect
				&& !string.IsNullOrEmpty(srerollTile.metaTileArt)
				&& srerollTile.metaTileArt.ToLowerInvariant().Contains(SrerollId);
			Check(faceOk, "OLSR-1c", "spread=" + spread.spread.Count + " dim=" + spread.revealDimVisible + " sreroll=["
				+ (srerollTile != null ? srerollTile.metaTileName + "/" + srerollTile.metaTileCaption + "/"
					+ srerollTile.metaTileEffect + "/" + srerollTile.metaTileArt : "none")
				+ "] expectedEffect=[" + srerollEffect + "]");
			int freeAfterClaim = shop.FreeRerollsLeft;
			bool claimOk = progress.MetaTier(SrerollId) == tierBefore + 1 && session.CurrentPick == 1
				&& session.Picks[0].Claimed && freeAfterClaim == freeBefore + 1;
			Check(claimOk, "OLSR-1e", "tier=" + tierBefore + "->" + progress.MetaTier(SrerollId) + " pick=" + session.CurrentPick
				+ " claimed=" + session.Picks[0].Claimed + " free=" + freeBefore + "->" + freeAfterClaim);
			if (!spreadWait.ok) yield break;
			yield return FlipAllAndWaitConfirm(confirmWait);
			if (!confirmWait.ok) { SkipRows("confirm not enabled after reveal", "OLSR-1d"); yield break; }
			yield return ClickConfirmAndWaitPick(1, pickWait);
			OuterLoopUiSnapshot pick2 = OuterLoopUiSnapshotReader.Capture();
			bool pick2Ok = pickWait.ok && pick2.currentPick == 1 && pick2.offerRowWidth == 4 && pick2.packs.Count == 4
				&& pick2.headerPlain == "卡包 2/2"
				&& pick2.packs[0].offerKind == (int)MetaOfferKind.Meta && pick2.packs[0].metaIds == "sreroll|funds";
			Check(pick2Ok, "OLSR-1d", "pick=" + pick2.currentPick + " width=" + pick2.offerRowWidth + " packs=" + pick2.packs.Count
				+ " header=[" + pick2.headerPlain + "] pack0=[" + (pick2.packs.Count > 0 ? pick2.packs[0].metaIds : "") + "]");

			// OLSR-3c: the pre-rolled second 升级 pack still lists sreroll, but the live ClaimPick
			// guard caps it at tier 1; only its partner (funds) is granted.
			int fundsBefore = progress.MetaTier("funds");
			int srerollBeforeSecond = progress.MetaTier(SrerollId);
			int cap = cfg.RosterCap(SrerollId);
			string fundsName = ShopSettleMode.Me != null ? ShopSettleMode.Me.MetaName("funds") : "funds";
			yield return OpenPack(0, spreadWait);
			OuterLoopUiSnapshot cappedSpread = OuterLoopUiSnapshotReader.Capture();
			OuterLoopSpreadSnapshot fundsTile = FindTile(cappedSpread, fundsName);
			bool capClaimOk = spreadWait.ok && progress.MetaTier("funds") == fundsBefore + 1
				&& progress.MetaTier(SrerollId) == srerollBeforeSecond
				&& srerollBeforeSecond == cap && cappedSpread.currentPick == 2 && session.AllClaimed
				&& FindTile(cappedSpread, srerollName) == null
				&& cappedSpread.spread.Count == 1 && fundsTile != null;
			Check(capClaimOk, "OLSR-3c", "funds=" + fundsBefore + "->" + progress.MetaTier("funds") + " sreroll="
				+ srerollBeforeSecond + "->" + progress.MetaTier(SrerollId) + " cap=" + cap
				+ " spread=" + cappedSpread.spread.Count + " tile=["
				+ (fundsTile != null ? fundsTile.metaTileName + "/" + fundsTile.metaTileArt : "none")
				+ "] pick=" + cappedSpread.currentPick + " allClaimed=" + cappedSpread.allClaimed);

			// Leave the settle through the real confirm path: the last pick is claimed, so OnForward
			// schedules Exit (no next pick to walk) and the shop phase is active again.
			var exitWait = new OuterLoopWait();
			if (spreadWait.ok)
			{
				yield return FlipAllAndWaitConfirm(confirmWait);
				if (confirmWait.ok) yield return ClickConfirmWhenReady(3f);
			}
			yield return exitWait.Run(() => !ShopSettleMode.Active, 3f);
			yield return OuterLoopProbeKit.Sleep(0.2f);

			// OLSR-2: shop free reroll economy (sreroll grants it; consuming it never charges).
			shop = Shop();
			int freeGranted = shop != null ? shop.FreeRerollsLeft : -1;
			int metaGrant = MetaBonuses.ShopFreeRerolls();
			Check(exitWait.ok && shop != null && shop.purse != null && freeGranted >= 1 && metaGrant >= 1
				&& freeGranted >= metaGrant, "OLSR-2a", "settleExited=" + exitWait.ok + " free=" + freeGranted
				+ " metaGrant=" + metaGrant + " srerollTier=" + (MetaProgressStore.Current != null ? MetaProgressStore.Current.MetaTier(SrerollId) : -1));
			if (shop != null && shop.purse != null)
			{
				shop.purse.value = 50;
				int freeBeforeReroll = shop.FreeRerollsLeft;
				int paidBeforeReroll = shop.PaidRerollsThisVisit;
				int purseBeforeReroll = shop.purse.value;
				shop.Reroll();
				bool consumed = FreeRerollConsumedWithoutPayment(freeBeforeReroll, shop.FreeRerollsLeft,
					paidBeforeReroll, shop.PaidRerollsThisVisit, purseBeforeReroll, shop.purse.value);
				Check(consumed, "OLSR-2b", "free=" + freeBeforeReroll + "->" + shop.FreeRerollsLeft + " paid="
					+ paidBeforeReroll + "->" + shop.PaidRerollsThisVisit + " purse=" + purseBeforeReroll + "->"
					+ shop.purse.value + " price=" + shop.RerollPrice);
				// Next visit: the private per-visit counter reset re-grants the sreroll allowance.
				bool resetOk = InvokeResetVisitCounters(shop);
				int freeAfterReset = shop.FreeRerollsLeft;
				shop.purse.value = 50;
				int freeBeforeSecond = shop.FreeRerollsLeft;
				int paidBeforeSecond = shop.PaidRerollsThisVisit;
				shop.Reroll();
				bool consumedAgain = resetOk && freeAfterReset == freeGranted
					&& FreeRerollConsumedWithoutPayment(freeBeforeSecond, shop.FreeRerollsLeft, paidBeforeSecond,
						shop.PaidRerollsThisVisit, 50, shop.purse.value);
				Check(consumedAgain, "OLSR-2c", "reset=" + resetOk + " freeAfterReset=" + freeAfterReset + " granted="
					+ freeGranted + " free=" + freeBeforeSecond + "->" + shop.FreeRerollsLeft + " paid="
					+ paidBeforeSecond + "->" + shop.PaidRerollsThisVisit + " purse=50->" + shop.purse.value);
			}
			else
			{
				Skip("OLSR-2b", "ShopManager.me or purse missing");
				Skip("OLSR-2c", "ShopManager.me or purse missing");
			}

			// OLSR-3a/b/d: G11_SrerollCapped preset (sreroll already at cap before the session rolls).
			yield return Reseed(OuterLoopPreset.G11_SrerollCapped);
			if (!_seedOk) { SkipRows("seed failed", "OLSR-3a", "OLSR-3b", "OLSR-3d"); yield break; }
			session = Session();
			progress = MetaProgressStore.Current;
			cfg = Cfg();
			OuterLoopUiSnapshot capped = OuterLoopUiSnapshotReader.Capture();
			int cap2 = cfg != null ? cfg.RosterCap(SrerollId) : -1;
			string[] seededIds = capped.packs.Count > 0 && !string.IsNullOrEmpty(capped.packs[0].metaIds)
				? capped.packs[0].metaIds.Split('|') : new string[0];
			bool seededNoSreroll = capped.packs.Count == 4 && capped.packs[0].offerKind == (int)MetaOfferKind.Meta
				&& seededIds.Length == 2 && Array.IndexOf(seededIds, SrerollId) < 0;
			Check(progress != null && cfg != null && session != null && cap2 >= 1
				&& progress.MetaTier(SrerollId) == cap2 && seededNoSreroll, "OLSR-3a", "tier="
				+ (progress != null ? progress.MetaTier(SrerollId) : -1) + " cap=" + cap2 + " seededPack=["
				+ (capped.packs.Count > 0 ? capped.packs[0].metaIds : "") + "] packs=" + capped.packs.Count);
			bool rollsOk = progress != null && cfg != null;
			string rollDetail = "no progress/config";
			if (rollsOk)
			{
				var rng = new System.Random(12345);
				int draws = 0;
				rollDetail = "";
				for (int i = 0; i < 100; i++)
				{
					List<string> pack = MetaRollService.RollMetaPack(progress, cfg, rng);
					if (pack == null || pack.Count == 0) { rollsOk = false; rollDetail = "empty pack at draw " + i; break; }
					draws++;
					var seen = new HashSet<string>();
					for (int j = 0; j < pack.Count; j++)
					{
						string id = pack[j];
						if (id == SrerollId) { rollsOk = false; rollDetail = "sreroll returned at draw " + i; break; }
						if (!seen.Add(id)) { rollsOk = false; rollDetail = "duplicate '" + id + "' at draw " + i; break; }
						if (cfg.RosterCap(id) <= 0) { rollsOk = false; rollDetail = "zero-cap id '" + id + "' at draw " + i; break; }
					}
					if (!rollsOk) break;
				}
				if (rollsOk) rollDetail = "draws=" + draws + " srerollSeen=0 duplicates=0";
			}
			Check(rollsOk, "OLSR-3b", rollDetail);
			if (progress != null && cfg != null && session != null && seededIds.Length == 2)
			{
				string firstId = seededIds[0];
				string secondId = seededIds[1];
				int firstBefore = progress.MetaTier(firstId);
				int secondBefore = progress.MetaTier(secondId);
				int srerollBefore = progress.MetaTier(SrerollId);
				yield return OpenPack(0, spreadWait);
				OuterLoopUiSnapshot capSpread = OuterLoopUiSnapshotReader.Capture();
				bool grantedOk = spreadWait.ok && progress.MetaTier(firstId) == firstBefore + 1
					&& progress.MetaTier(secondId) == secondBefore + 1
					&& progress.MetaTier(SrerollId) == srerollBefore
					&& capSpread.spread.Count == 2 && FindTile(capSpread, srerollName) == null;
				Check(grantedOk, "OLSR-3d", "ids=" + firstId + "," + secondId + " tiers=" + firstBefore + "->"
					+ progress.MetaTier(firstId) + "," + secondBefore + "->" + progress.MetaTier(secondId)
					+ " sreroll=" + srerollBefore + "->" + progress.MetaTier(SrerollId) + " spread=" + capSpread.spread.Count);
			}
			else Skip("OLSR-3d", "capped preset preconditions failed");
		}

		// ------------------------------------------------------------------ OLG5-1..4

		private IEnumerator G5Suite()
		{
			yield return CaseG5Unlock();
			yield return CaseG5RerollButton();
			yield return CaseG5LockedAndLastPick();
		}

		private IEnumerator CaseG5Unlock()
		{
			yield return Reseed(OuterLoopPreset.G5_SettleRerollUnlock);
			if (!_seedOk)
			{
				SkipRows("seed failed", "OLG5-1a", "OLG5-1b", "OLG5-1c", "OLG5-1d");
				yield break;
			}
			OuterLoopUiSnapshot start = OuterLoopUiSnapshotReader.Capture();
			MetaSettleSession session = Session();
			MetaProgress progress = MetaProgressStore.Current;
			bool pre = session != null && progress != null
				&& session.FixedUnlockIds.Contains(SettleRerollId)
				&& !progress.fixedUnlocks.Contains(SettleRerollId)
				&& !start.settleRerollUnlocked && !start.settleRerollButtonActive && !start.settleRerollButtonPresent
				&& start.packs.Count == 3 && start.offerRowWidth == 3;
			Check(pre, "OLG5-1a", "due=[" + (session != null && session.FixedUnlockIds != null ? string.Join(",", session.FixedUnlockIds.ToArray()) : "")
				+ "] obtained=" + (progress != null && progress.fixedUnlocks.Contains(SettleRerollId))
				+ " unlocked=" + start.settleRerollUnlocked + " buttonActive=" + start.settleRerollButtonActive
				+ " buttonPresent=" + start.settleRerollButtonPresent + " packs=" + start.packs.Count
				+ " width=" + start.offerRowWidth);
			if (!pre) { SkipRows("unlock preset preconditions failed", "OLG5-1b", "OLG5-1c", "OLG5-1d"); yield break; }

			MetaFixedUnlockDef g5Def = MetaFixedUnlockCatalog.Resolve(SettleRerollId);
			string expectName = "", expectEffect = "";
			ShopSettleMode.ResolveFixedUnlockCopy(Cfg(), g5Def, out expectName, out expectEffect);
			var spreadWait = new OuterLoopWait();
			var confirmWait = new OuterLoopWait();
			var pickWait = new OuterLoopWait();
			yield return OpenPack(0, spreadWait);
			OuterLoopUiSnapshot spread = OuterLoopUiSnapshotReader.Capture();
			OuterLoopSpreadSnapshot g5Tile = FindSpreadByName(spread, "SettleUnlock_" + SettleRerollId);
			bool g5OnSpread = spreadWait.ok && spread.revealDimVisible && g5Tile != null && g5Tile.metaFacePresent
				&& g5Tile.metaTileName == expectName && g5Tile.metaTileEffect == "> " + expectEffect
				&& !string.IsNullOrEmpty(g5Tile.metaTileArt);
			Check(g5OnSpread, "OLG5-1b", "spread=" + spread.spread.Count + " dim=" + spread.revealDimVisible + " tile=["
				+ (g5Tile != null ? g5Tile.objectName + "/" + g5Tile.metaTileName + "/" + g5Tile.metaTileEffect + "/" + g5Tile.metaTileArt : "none")
				+ "] expected=[" + expectName + "/" + expectEffect + "]");
			if (!spreadWait.ok) { SkipRows("spread missing", "OLG5-1c", "OLG5-1d"); yield break; }

			yield return FlipAllAndWaitConfirm(confirmWait);
			bool obtained = MetaFixedUnlockCatalog.IsActive(SettleRerollId, MetaProgressStore.Current.fixedUnlocks)
				&& MetaProgressStore.Current.fixedUnlocks.Contains(SettleRerollId);
			Check(confirmWait.ok && obtained, "OLG5-1c", "obtained=" + obtained + " confirmEnabled=" + confirmWait.ok
				+ " fixedUnlocks=[" + string.Join(",", MetaProgressStore.Current.fixedUnlocks.ToArray()) + "]");
			if (!confirmWait.ok) { SkipRows("confirm not enabled after flipping the fixed tile", "OLG5-1d"); yield break; }

			yield return ClickConfirmAndWaitPick(1, pickWait);
			OuterLoopUiSnapshot after = OuterLoopUiSnapshotReader.Capture();
			OuterLoopRect buttonRect = after.Rect("SettleRerollButton");
			int packOverlaps = PacksOverlappingButton(after, buttonRect);
			bool shown = pickWait.ok && after.currentPick == 1 && after.headerPlain == "卡包 2/3"
				&& after.settleRerollUnlocked && after.settleRerollButtonActive && !after.settleRerollButtonDisabled
				&& after.settleRerollButtonLabel == ShopSettleMode.SettleRerollLabel(1)
				&& after.settleRerollSpacingValid && after.settleRerollButtonRightToCounterLeft >= -0.01f
				&& packOverlaps == 0 && after.packs.Count == 3;
			Check(shown, "OLG5-1d", "pick=" + after.currentPick + " header=[" + after.headerPlain + "] unlocked="
				+ after.settleRerollUnlocked + " active=" + after.settleRerollButtonActive + " disabled="
				+ after.settleRerollButtonDisabled + " label=[" + after.settleRerollButtonLabel + "] gap="
				+ (after.settleRerollSpacingValid ? after.settleRerollButtonRightToCounterLeft.ToString("0.###") : "n/a")
				+ " packs=" + after.packs.Count + " packOverlaps=" + packOverlaps);
		}

		private IEnumerator CaseG5RerollButton()
		{
			yield return Reseed(OuterLoopPreset.G5_SettleRerollReady);
			if (!_seedOk)
			{
				SkipRows("seed failed", "OLG5-2a", "OLG5-2b", "OLG5-2c", "OLG5-2d", "OLG5-3a", "OLG5-3b", "OLG5-3c", "OLG5-3d");
				yield break;
			}
			OuterLoopUiSnapshot before = OuterLoopUiSnapshotReader.Capture();
			MetaSettleSession session = Session();
			MetaProgress progress = MetaProgressStore.Current;
			MetaConfigSO cfg = Cfg();
			PhysButton rerollButton = SettleRerollButton();
			OuterLoopRect buttonRect = before.Rect("SettleRerollButton");
			int packOverlaps = PacksOverlappingButton(before, buttonRect);
			bool readyOk = session != null && progress != null && cfg != null && rerollButton != null
				&& before.currentPick == 0 && before.headerPlain == "卡包 1/3"
				&& before.packs.Count == 3 && before.offerRowWidth == 3 && !before.revealDimVisible
				&& before.settleRerollUnlocked && before.settleRerollButtonActive && !before.settleRerollButtonDisabled
				&& before.settleRerollButtonLabel == ShopSettleMode.SettleRerollLabel(1)
				&& before.settleRerollSpacingValid && before.settleRerollButtonRightToCounterLeft >= -0.01f
				&& packOverlaps == 0;
			Check(readyOk, "OLG5-2a", "pick=" + before.currentPick + " header=[" + before.headerPlain + "] unlocked="
				+ before.settleRerollUnlocked + " active=" + before.settleRerollButtonActive + " disabled="
				+ before.settleRerollButtonDisabled + " label=[" + before.settleRerollButtonLabel + "] gap="
				+ (before.settleRerollSpacingValid ? before.settleRerollButtonRightToCounterLeft.ToString("0.###") : "n/a")
				+ " packs=" + before.packs.Count + " width=" + before.offerRowWidth + " packOverlaps=" + packOverlaps);
			if (!readyOk) { SkipRows("ready preset preconditions failed", "OLG5-2b", "OLG5-2c", "OLG5-2d", "OLG5-3a", "OLG5-3b", "OLG5-3c", "OLG5-3d"); yield break; }

			int curBefore = session.CurrentPick;
			int grantedBefore = session.PicksGranted;
			int revBefore = session.RowRevision;
			string openBefore = session.OpenId;
			string baseOpen = session.BaseOpenId;
			OuterLoopProbeKit.Click(rerollButton);
			yield return OuterLoopProbeKit.Sleep(0.6f);
			OuterLoopUiSnapshot after = OuterLoopUiSnapshotReader.Capture();
			bool revisionOk = RerollPreservedPickAndAdvancedRevision(curBefore, session.CurrentPick,
				grantedBefore, session.PicksGranted, revBefore, session.RowRevision, openBefore, session.OpenId)
				&& OpenIdFollowsRevision(baseOpen, session.RowRevision, session.OpenId);
			Check(revisionOk, "OLG5-2b", "pick=" + curBefore + "->" + session.CurrentPick + " granted=" + grantedBefore
				+ "->" + session.PicksGranted + " rev=" + revBefore + "->" + session.RowRevision + " open=" + openBefore
				+ "->" + session.OpenId + " base=" + baseOpen);
			bool usedUi = after.settleRerollUsed && after.settleRerollButtonActive && after.settleRerollButtonDisabled
				&& after.settleRerollButtonLabel == ShopSettleMode.SettleRerollLabel(0)
				&& after.packs.Count == 3 && after.offerRowWidth == 3 && after.rowRevision == revBefore + 1
				&& after.offerRowOpenId == session.OpenId && after.settleRerollSpacingValid
				&& after.settleRerollButtonRightToCounterLeft >= -0.01f;
			Check(usedUi, "OLG5-2c", "used=" + after.settleRerollUsed + " active=" + after.settleRerollButtonActive
				+ " disabled=" + after.settleRerollButtonDisabled + " label=[" + after.settleRerollButtonLabel + "] packs="
				+ after.packs.Count + " width=" + after.offerRowWidth + " rev=" + after.rowRevision + " open=["
				+ after.offerRowOpenId + "] gap="
				+ (after.settleRerollSpacingValid ? after.settleRerollButtonRightToCounterLeft.ToString("0.###") : "n/a"));

			int revAfterFirst = session.RowRevision;
			string openAfterFirst = session.OpenId;
			int pickAfterFirst = session.CurrentPick;
			if (rerollButton != null && rerollButton.gameObject != null)
			{
				OuterLoopProbeKit.Click(rerollButton);
				yield return null;
			}
			// Service-level guard too: a second TryRerollCurrentRow must be refused once used.
			bool serviceSecond = MetaSettleService.TryRerollCurrentRow(session, progress,
				MetaPoolProvider.Build(Shop().shopPoolRef), cfg, new System.Random(77));
			Check(!serviceSecond && session.RowRevision == revAfterFirst && session.OpenId == openAfterFirst
				&& session.CurrentPick == pickAfterFirst, "OLG5-2d", "serviceSecond=" + serviceSecond + " rev="
				+ revAfterFirst + "->" + session.RowRevision + " open=" + openAfterFirst + "->" + session.OpenId
				+ " pick=" + pickAfterFirst + "->" + session.CurrentPick);

			// OLG5-3a: the used reroll is persisted immediately to the sandbox mirror.
			MetaSettleSession pending = MetaProgressStore.PendingSettlement;
			string sandboxPath = MetaProgressStore.OverrideFilePathForTests;
			string json = !string.IsNullOrEmpty(sandboxPath) && File.Exists(sandboxPath) ? File.ReadAllText(sandboxPath) : "";
			bool persisted = pending != null && pending.SettleRerollUsed && pending.RowRevision == 1
				&& pending.OpenId == session.OpenId && ReferenceEquals(pending, session);
			bool diskOk = json.Contains("\"" + session.OpenId + "\"") && json.Contains("\"SettleRerollUsed\":true");
			Check(persisted && diskOk, "OLG5-3a", "pendingUsed=" + (pending != null && pending.SettleRerollUsed)
				+ " rev=" + (pending != null ? pending.RowRevision : -1) + " openId=[" + (pending != null ? pending.OpenId : "")
				+ "] diskOpenId=" + json.Contains("\"" + session.OpenId + "\"") + " diskUsed="
				+ json.Contains("\"SettleRerollUsed\":true") + " path=" + sandboxPath);

			// OLG5-3b/c/d: fresh seed; reveal dim disables the button and blocks the reroll, and the
			// re-enabled header comes back after the confirm forward.
			yield return Reseed(OuterLoopPreset.G5_SettleRerollReady);
			if (!_seedOk) { SkipRows("seed failed", "OLG5-3b", "OLG5-3c", "OLG5-3d"); yield break; }
			session = Session();
			int revDim = session != null ? session.RowRevision : -1;
			string openDim = session != null ? session.OpenId : "";
			var spreadWait = new OuterLoopWait();
			var confirmWait = new OuterLoopWait();
			var pickWait = new OuterLoopWait();
			yield return OpenPack(0, spreadWait);
			OuterLoopUiSnapshot dim = OuterLoopUiSnapshotReader.Capture();
			bool dimOk = spreadWait.ok && dim.revealDimVisible && ShopSettleMode.RevealDimVisible
				&& dim.settleRerollButtonActive && dim.settleRerollButtonDisabled;
			Check(dimOk, "OLG5-3b", "spread=" + dim.spread.Count + " dim=" + dim.revealDimVisible + " staticDim="
				+ ShopSettleMode.RevealDimVisible + " buttonActive=" + dim.settleRerollButtonActive + " disabled="
				+ dim.settleRerollButtonDisabled);
			if (!spreadWait.ok) { SkipRows("spread missing", "OLG5-3c", "OLG5-3d"); yield break; }
			PhysButton rerollUnderDim = SettleRerollButton();
			if (rerollUnderDim != null)
			{
				OuterLoopProbeKit.Click(rerollUnderDim);
				yield return null;
			}
			ShopSettleMode mode = ShopSettleMode.Me;
			if (mode != null) OuterLoopPlayReflection.Call(mode, "OnSettleReroll");
			yield return null;
			OuterLoopUiSnapshot afterTry = OuterLoopUiSnapshotReader.Capture();
			bool blocked = session != null && session.RowRevision == revDim && session.OpenId == openDim
				&& !session.SettleRerollUsed && afterTry.rowRevision == revDim && afterTry.offerRowOpenId == openDim
				&& !afterTry.settleRerollUsed;
			Check(blocked && dimOk, "OLG5-3c", "rev=" + revDim + "->" + (session != null ? session.RowRevision : -1)
				+ " open=" + openDim + "->" + (session != null ? session.OpenId : "") + " used="
				+ (session != null && session.SettleRerollUsed) + " snapUsed=" + afterTry.settleRerollUsed
				+ " dim=" + afterTry.revealDimVisible);

			yield return FlipAllAndWaitConfirm(confirmWait);
			if (!confirmWait.ok) { SkipRows("confirm not enabled after reveal", "OLG5-3d"); yield break; }
			yield return ClickConfirmAndWaitPick(1, pickWait);
			OuterLoopUiSnapshot resumed = OuterLoopUiSnapshotReader.Capture();
			bool resumedOk = pickWait.ok && !resumed.revealDimVisible && resumed.settleRerollButtonActive
				&& !resumed.settleRerollButtonDisabled && resumed.settleRerollButtonLabel == ShopSettleMode.SettleRerollLabel(1)
				&& !resumed.settleRerollUsed && resumed.currentPick == 1 && resumed.packs.Count == 3;
			Check(resumedOk, "OLG5-3d", "pick=" + resumed.currentPick + " dim=" + resumed.revealDimVisible + " active="
				+ resumed.settleRerollButtonActive + " disabled=" + resumed.settleRerollButtonDisabled + " label=["
				+ resumed.settleRerollButtonLabel + "] used=" + resumed.settleRerollUsed + " packs=" + resumed.packs.Count);
		}

		private IEnumerator CaseG5LockedAndLastPick()
		{
			yield return Reseed(OuterLoopPreset.G5_SettleRerollLockedG4);
			if (!_seedOk)
			{
				SkipRows("seed failed", "OLG5-4a", "OLG5-4b");
				yield break;
			}
			OuterLoopUiSnapshot locked = OuterLoopUiSnapshotReader.Capture();
			MetaSettleSession session = Session();
			MetaProgress progress = MetaProgressStore.Current;
			MetaConfigSO cfg = Cfg();
			bool g5DueAt4 = false;
			if (progress != null)
			{
				foreach (MetaFixedUnlockDef def in MetaFixedUnlockCatalog.Due(4, progress.fixedUnlocks))
					if (def.Id == SettleRerollId) g5DueAt4 = true;
			}
			bool lockedOk = session != null && progress != null && cfg != null && !g5DueAt4
				&& !progress.fixedUnlocks.Contains(SettleRerollId)
				&& !MetaFixedUnlockCatalog.IsActive(SettleRerollId, progress.fixedUnlocks)
				&& (session.FixedUnlockIds == null || !session.FixedUnlockIds.Contains(SettleRerollId))
				&& !locked.settleRerollUnlocked && !locked.settleRerollButtonActive && !locked.settleRerollButtonPresent;
			Check(lockedOk, "OLG5-4a", "games=" + locked.games + " obtained="
				+ (progress != null && progress.fixedUnlocks.Contains(SettleRerollId)) + " dueAt4=" + g5DueAt4
				+ " fixedIds=[" + (session != null && session.FixedUnlockIds != null ? string.Join(",", session.FixedUnlockIds.ToArray()) : "")
				+ "] unlocked=" + locked.settleRerollUnlocked + " active=" + locked.settleRerollButtonActive
				+ " present=" + locked.settleRerollButtonPresent);
			bool serviceRefused = false;
			if (session != null && progress != null && cfg != null && Shop() != null)
				serviceRefused = !MetaSettleService.TryRerollCurrentRow(session, progress,
					MetaPoolProvider.Build(Shop().shopPoolRef), cfg, new System.Random(11));
			Check(lockedOk && serviceRefused, "OLG5-4b", "serviceRefused=" + serviceRefused + " rev="
				+ (session != null ? session.RowRevision : -1) + " used=" + (session != null && session.SettleRerollUsed));

			// Part B: last unclaimed pick edge on G5_SettleRerollReady (granted = 3).
			yield return Reseed(OuterLoopPreset.G5_SettleRerollReady);
			if (!_seedOk) { SkipRows("seed failed", "OLG5-4c", "OLG5-4d", "OLG5-4e"); yield break; }
			MetaSettleSession s2 = Session();
			if (s2 == null) { SkipRows("no session", "OLG5-4c", "OLG5-4d", "OLG5-4e"); yield break; }
			for (int pick = 0; pick < 2; pick++)
			{
				var spreadWait = new OuterLoopWait();
				var confirmWait = new OuterLoopWait();
				var pickWait = new OuterLoopWait();
				yield return OpenPack(0, spreadWait);
				if (!spreadWait.ok) { Skip("OLG5-4c", "spread missing advancing pick " + pick); yield break; }
				yield return FlipAllAndWaitConfirm(confirmWait);
				if (!confirmWait.ok) { Skip("OLG5-4c", "confirm not enabled advancing pick " + pick); yield break; }
				yield return ClickConfirmAndWaitPick(pick + 1, pickWait);
				if (!pickWait.ok) { Skip("OLG5-4c", "pick wait failed advancing to " + (pick + 1)); yield break; }
			}
			OuterLoopUiSnapshot last = OuterLoopUiSnapshotReader.Capture();
			bool lastOk = s2.CurrentPick == 2 && !s2.AllClaimed && last.currentPick == 2 && last.headerPlain == "卡包 3/3"
				&& last.settleRerollButtonActive && !last.settleRerollButtonDisabled
				&& last.settleRerollButtonLabel == ShopSettleMode.SettleRerollLabel(1) && !last.settleRerollUsed
				&& ShopSettleMode.SettleRerollButtonShouldShow(true, true, true, false, true);
			Check(lastOk, "OLG5-4c", "pick=" + last.currentPick + " allClaimed=" + s2.AllClaimed + " header=["
				+ last.headerPlain + "] active=" + last.settleRerollButtonActive + " disabled=" + last.settleRerollButtonDisabled
				+ " label=[" + last.settleRerollButtonLabel + "] used=" + last.settleRerollUsed);
			if (!lastOk) { SkipRows("last-pick gate failed", "OLG5-4d", "OLG5-4e"); yield break; }

			int revBefore = s2.RowRevision;
			string openBefore = s2.OpenId;
			PhysButton lastButton = SettleRerollButton();
			if (lastButton != null) OuterLoopProbeKit.Click(lastButton);
			yield return OuterLoopProbeKit.Sleep(0.6f);
			bool rerolledOnLast = s2.CurrentPick == 2 && s2.SettleRerollUsed && s2.RowRevision == revBefore + 1
				&& s2.OpenId != openBefore;
			Check(rerolledOnLast, "OLG5-4d", "pick=" + s2.CurrentPick + " used=" + s2.SettleRerollUsed + " rev="
				+ revBefore + "->" + s2.RowRevision + " open=" + openBefore + "->" + s2.OpenId);

			// Claim the last pick: ClaimPick advances CurrentPick to Picks.Count, so the service must
			// refuse a further reroll, SettleRerollButtonShouldShow goes false, and the real confirm
			// exit removes the settle stage (button no longer present or active).
			var sWait = new OuterLoopWait();
			var cWait = new OuterLoopWait();
			yield return OpenPack(0, sWait);
			bool allClaimed = s2.AllClaimed && s2.CurrentPick == 3;
			MetaConfigSO cfg2 = Cfg();
			MetaProgress progress2 = MetaProgressStore.Current;
			bool afterAllRefused = false;
			if (cfg2 != null && progress2 != null && Shop() != null)
				afterAllRefused = !MetaSettleService.TryRerollCurrentRow(s2, progress2,
					MetaPoolProvider.Build(Shop().shopPoolRef), cfg2, new System.Random(13))
					&& s2.RowRevision == revBefore + 1;
			bool pureHidden = !ShopSettleMode.SettleRerollButtonShouldShow(true, true, true, false, false);
			if (sWait.ok) yield return FlipAllAndWaitConfirm(cWait);
			if (cWait.ok) yield return ClickConfirmWhenReady(3f);
			var exitWait = new OuterLoopWait();
			yield return exitWait.Run(() => !ShopSettleMode.Active, 3f);
			OuterLoopUiSnapshot end = OuterLoopUiSnapshotReader.Capture();
			bool hiddenAtEnd = exitWait.ok && !ShopSettleMode.Active && !end.settleRerollButtonActive
				&& !end.settleRerollButtonPresent;
			Check(allClaimed && afterAllRefused && pureHidden && hiddenAtEnd, "OLG5-4e", "allClaimed=" + allClaimed
				+ " pick=" + s2.CurrentPick + " refused=" + afterAllRefused + " pureHidden=" + pureHidden + " exited="
				+ exitWait.ok + " active=" + end.settleRerollButtonActive + " present=" + end.settleRerollButtonPresent);
		}
	}
}
