using System.Collections;
using System.Collections.Generic;
using DefaultNamespace.Managers;
using UnityEditor;
using UnityEngine;

namespace OneDeckPlayTools
{
	/// <summary>
	/// OLR-1..7 reveal-dim coroutine probe. A plain class, not a MonoBehaviour: editor-assembly
	/// MonoBehaviours cannot be AddComponent'ed, so StartRun() drives the iterator on the
	/// always-alive CombatManager via StartCoroutine. It codifies the settle reveal checks:
	/// full-viewport dim and centered spread at the normal enlarge size at rest and from a scrolled
	/// camera, wheel lock only while the dim is visible, deck/Upgrades cards and price buttons
	/// silenced behind the dim, fade/exit cleanup, no-pack end states, and rapid reveal-after-reveal.
	/// Driving is T2 reflection; seeds are T3. A real OS cursor/wheel path and human visual judgement
	/// remain manual T1 checks.
	/// </summary>
	public sealed class OuterLoopRevealProbe
	{
		public static bool Running { get; private set; }
		public static string LastSummary { get; private set; } = "";

		private const string Tier = "tier=T3(seed)+T2(driver/snapshot)";
		private const string NextPackText = "下一卡包";
		private const string StartNewRunText = "开始新局";
		private const string LeaveShopText = "离开商店";

		private int _pass;
		private int _fail;
		private int _skip;
		private bool _seedOk;

		// Sibling leaf, NOT a child of "Tools/Play/Outer Loop Playground": a submenu path under the
		// window's menu item turns that item into a submenu folder, so its Open() never runs.
		[MenuItem("Tools/Play/Outer Loop Reveal Suite (OLR-1..7)")]
		public static void StartRun()
		{
			if (!EditorApplication.isPlaying)
			{
				Debug.LogWarning("[PROBE SKIP] OLR - not in Play Mode");
				return;
			}
			if (Running || OuterLoopMatrixProbe.Running || OuterLoopSrerollProbe.Running)
			{
				Debug.LogWarning("[PROBE SKIP] OLR - a probe run is already active");
				return;
			}
			if (CombatManager.Me == null)
			{
				Debug.LogError("[PROBE FAIL] OLR - CombatManager.Me missing; cannot start");
				return;
			}
			Running = true;
			CombatManager.Me.StartCoroutine(new OuterLoopRevealProbe().RunAll());
		}

		private IEnumerator RunAll()
		{
			_pass = _fail = _skip = 0;
			LastSummary = "";
			Application.runInBackground = true;
			int startFrame = Time.frameCount;
			Debug.Log("[PROBE START] OLR-1..7 settle reveal dim | " + Tier);
			yield return null;
			if (Time.frameCount == startFrame)
				Debug.LogWarning("[PROBE NOTE] frameCount did not climb on the first frame; check Application.runInBackground");

			try
			{
				yield return RestRevealAndNormalExit();
				yield return TileRevealAndMidFadeExit();
				yield return NoDimEndStates();
				FinishSummary();
			}
			finally
			{
				OuterLoopPlayFixtures.ForceExitForProbe();
				if (string.IsNullOrEmpty(LastSummary))
					LastSummary = "aborted (exception; see Console) pass=" + _pass + " fail=" + _fail + " skip=" + _skip;
				Running = false;
			}
			Debug.Log("[PROBE COVERAGE] OLR-1..7 | " + Tier + " | T1 real cursor/wheel and human look stay open");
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
			Debug.Log("[PROBE SKIP] " + id + " | " + reason);
		}

		private void SkipRows(string reason, params string[] ids)
		{
			for (int i = 0; i < ids.Length; i++) Skip(ids[i], reason);
		}

		private IEnumerator Reseed(OuterLoopPreset preset)
		{
			OuterLoopPlayFixtures.ForceExitForProbe();
			yield return null;
			_seedOk = OuterLoopPlayFixtures.Seed(preset, 0, false);
			if (_seedOk) yield return OuterLoopProbeKit.Sleep(0.55f);
		}

		private void FinishSummary()
		{
			LastSummary = "pass=" + _pass + " fail=" + _fail + " skip=" + _skip;
		}

		private IEnumerator RestRevealAndNormalExit()
		{
			yield return Reseed(OuterLoopPreset.G1_ThreePicks);
			if (!_seedOk)
			{
				SkipRows("seed failed", "OLR-1a", "OLR-1b", "OLR-1c", "OLR-1d", "OLR-2a", "OLR-2b", "OLR-2c",
					"OLR-3a", "OLR-3b", "OLR-3c", "OLR-3d", "OLR-3e", "OLR-4a", "OLR-4b", "OLR-5a", "OLR-5b", "OLR-7a");
				yield break;
			}
			OuterLoopUiSnapshot rest = OuterLoopUiSnapshotReader.Capture();
			bool clean = rest.modeActive && rest.packs.Count == 3 && !ShopSettleMode.RevealDimVisible
				&& DimRenderer() == null && rest.leaveButtonLabel == LeaveShopText && rest.leaveButtonDisabled;
			Check(clean, "OLR-1a", "beforeClaim " + StateText(rest) + " dimFieldNull=" + (DimRenderer() == null));
			if (rest.packs.Count == 0) { SkipRows("no pack button", "OLR-1b", "OLR-1c"); yield break; }

			OuterLoopProbeKit.Click(OuterLoopProbeKit.PackButtons()[0]);
			var appear = new OuterLoopWait();
			yield return appear.Run(() => ShopSettleMode.RevealDimVisible && DimRenderer() != null, 2f);
			if (!appear.ok)
			{
				SkipRows("reveal dim did not start", "OLR-1b", "OLR-1c", "OLR-3a", "OLR-3b", "OLR-3c", "OLR-3d",
					"OLR-4a", "OLR-4b", "OLR-1d", "OLR-3e", "OLR-2b", "OLR-7a", "OLR-2c", "OLR-5a", "OLR-5b", "OLR-2a");
				yield break;
			}
			yield return OuterLoopProbeKit.Sleep(0.75f);
			OuterLoopUiSnapshot s = OuterLoopUiSnapshotReader.Capture();
			SpriteRenderer dim = DimRenderer();
			Camera cam = Camera.main;
			bool covered = DimCovers(dim, cam, out string coverDetailRest);
			ShopUXManager ux = ShopUXManager.Instance;
			Color full = GameColorPalette.SettleDimColor;
			bool tone = dim != null && Mathf.Abs(dim.color.r - full.r) <= 0.01f
				&& Mathf.Abs(dim.color.g - full.g) <= 0.01f && Mathf.Abs(dim.color.b - full.b) <= 0.01f
				&& Mathf.Abs(dim.color.a - full.a) <= 0.01f;
			Check(covered && tone, "OLR-1b", "covered=" + covered + " " + coverDetailRest
				+ " color=" + ColorText(dim != null ? dim.color : Color.clear) + " target=" + ColorText(full));
			bool centered = SpreadCentered(cam, out string centerDetailRest);
			List<GameObject> spreadItems = OuterLoopProbeKit.SpreadItems();
			bool enlargeSized = spreadItems.Count > 0 && spreadItems.Count == s.spread.Count;
			float worstScale = 0f;
			for (int i = 0; i < spreadItems.Count; i++)
			{
				float itemScale = spreadItems[i].transform.localScale.x;
				worstScale = Mathf.Max(worstScale, Mathf.Abs(itemScale - ux.physCardEnlargeSize));
				if (Mathf.Abs(itemScale - ux.physCardEnlargeSize) > 0.03f) enlargeSized = false;
			}
			Check(centered && s.spread.Count == s.spreadTotal && s.spread.Count > 0 && enlargeSized, "OLR-1c",
				"spread=" + s.spread.Count + " spreadTotal=" + s.spreadTotal + " " + centerDetailRest
				+ " enlargeSized=" + enlargeSized + " targetScale=" + ux.physCardEnlargeSize.ToString("0.###")
				+ " worstScaleDelta=" + worstScale.ToString("0.####"));

			float offRest = ux.CameraScrollOffsetY;
			float appliedRest = ux.ApplyScrollDeltaForProbe(-1f);
			yield return null;
			float offRestAfter = ux.CameraScrollOffsetY;
			Check(Mathf.Abs(appliedRest) < 0.0001f && Mathf.Abs(offRestAfter - offRest) < 0.001f
				&& Mathf.Abs(offRest) < 0.05f, "OLR-3a",
				"rest offset=" + offRest.ToString("0.##") + " applied=" + appliedRest.ToString("0.##")
				+ " after=" + offRestAfter.ToString("0.##"));

			for (int i = 0; i < spreadItems.Count; i++)
			{
				OuterLoopProbeKit.Flip(spreadItems[i]);
				yield return null;
			}
			var readyWait = new OuterLoopWait();
			yield return readyWait.Run(() =>
			{
				PhysButton b = ConfirmButton();
				return b != null && b.gameObject.activeInHierarchy && !b.IsDisabled;
			}, 3f);
			yield return null;
			OuterLoopUiSnapshot afterFlip = OuterLoopUiSnapshotReader.Capture();
			string sortDetail2a;
			bool sortOk2a = RevealSortOrderOk(DimRenderer(), out sortDetail2a);
			bool nextReady = readyWait.ok && afterFlip.forwardReady && afterFlip.flipped == afterFlip.spreadTotal
				&& afterFlip.confirmButtonActive && afterFlip.confirmButtonLabel == NextPackText && !afterFlip.confirmButtonDisabled
				&& afterFlip.leaveButtonLabel == LeaveShopText && afterFlip.leaveButtonDisabled
				&& afterFlip.leaveButtonInputSuppressed && sortOk2a;
			Check(nextReady, "OLR-2a", "waitOk=" + readyWait.ok + " sort=" + sortDetail2a + " " + StateText(afterFlip));
			if (!nextReady) yield break;

			GameObject previewCard = ux.SpawnedPlayerCards != null && ux.SpawnedPlayerCards.Count > 0
				? ux.SpawnedPlayerCards[0] : null;
			ShopCardView view = previewCard != null ? previewCard.GetComponent<ShopCardView>() : null;
			if (view == null)
			{
				Skip("OLR-3b", "no deck card ShopCardView");
				Skip("OLR-3c", "no deck card ShopCardView");
			}
			else
			{
				int baseSort = MaxSortingOrder(view.gameObject);
				bool baseGate = ShopInputGate.Blocked;
				OuterLoopPlayReflection.Call(view, "OnMouseDown");
				OuterLoopPlayReflection.Call(view, "OnMouseUp");
				OuterLoopPlayReflection.Call(view, "TryArmHoverLift");
				yield return OuterLoopProbeKit.Sleep(0.3f);
				OuterLoopUiSnapshot locked = OuterLoopUiSnapshotReader.Capture();
				int lockedSort = MaxSortingOrder(view.gameObject);
				bool bodyLocked = view != null && !view.IsEnlarged && !view.IsHoverLifted
					&& ShopInputGate.Blocked == baseGate && lockedSort == baseSort
					&& ShopSettleMode.RevealDimVisible && locked.forwardReady;
				Check(bodyLocked, "OLR-3b", "enlarged=" + (view != null && view.IsEnlarged)
					+ " hoverLifted=" + (view != null && view.IsHoverLifted) + " gate=" + baseGate
					+ "->" + ShopInputGate.Blocked + " maxSort=" + lockedSort + " base=" + baseSort
					+ " dimVisible=" + ShopSettleMode.RevealDimVisible + " ready=" + locked.forwardReady);
				int ownedButtons = 0;
				int silenced = 0;
				for (int i = 0; i < locked.sells.Count; i++)
				{
					OuterLoopSellSnapshot sell = locked.sells[i];
					if (sell.group != "deck" && sell.group != "upgrades") continue;
					if (!sell.hasPriceButton) continue;
					ownedButtons++;
					if (sell.disabled && sell.inputSuppressed) silenced++;
				}
				Check(ownedButtons > 0 && silenced == ownedButtons, "OLR-3c",
					"ownedButtons=" + ownedButtons + " silenced=" + silenced
					+ " dimVisible=" + ShopSettleMode.RevealDimVisible);
			}

			SpriteRenderer dimNow = DimRenderer();
			bool noDimCollider = dimNow != null && dimNow.GetComponent<Collider2D>() == null;
			bool emptyFound = FindEmptyViewportPoint(Camera.main, out float emptyVx, out float emptyVy, out int emptyOverlaps);
			Check(noDimCollider && emptyFound, "OLR-3d", "dimCollider=" + (dimNow != null && dimNow.GetComponent<Collider2D>() != null)
				+ " emptyAt=(" + emptyVx.ToString("0.0") + "," + emptyVy.ToString("0.0") + ") overlaps=" + emptyOverlaps);

			PhysButton forwardButton = ConfirmButton();
			if (forwardButton == null || forwardButton.IsDisabled)
			{
				SkipRows("forward button unavailable", "OLR-4a", "OLR-4b", "OLR-1d", "OLR-3e", "OLR-2b", "OLR-7a", "OLR-2c", "OLR-5a", "OLR-5b");
				yield break;
			}
			OuterLoopProbeKit.Click(forwardButton);
			OuterLoopUiSnapshot fading = OuterLoopUiSnapshotReader.Capture();
			float fadeOff = ux.CameraScrollOffsetY;
			float fadeWheel = ux.ApplyScrollDeltaForProbe(-1f);
			yield return null;
			float fadeOffAfter = ux.CameraScrollOffsetY;
			bool inFlight = ShopSettleMode.RevealDimVisible && fading.currentPick == 1 && fading.pickCount == 3
				&& fading.packs.Count == 3 && !fading.exitScheduled && Mathf.Abs(fadeWheel) < 0.0001f
				&& Mathf.Abs(fadeOffAfter - fadeOff) < 0.001f;
			Check(inFlight, "OLR-4a", "dimVisible=" + ShopSettleMode.RevealDimVisible + " " + StateText(fading)
				+ " wheel=" + fadeWheel.ToString("0.##") + " offset=" + fadeOff.ToString("0.##") + "->" + fadeOffAfter.ToString("0.##"));

			var fadeWait = new OuterLoopWait();
			yield return fadeWait.Run(() => !ShopSettleMode.RevealDimVisible, 2f);
			yield return null;
			OuterLoopUiSnapshot unlocked = OuterLoopUiSnapshotReader.Capture();
			SpriteRenderer fadedDim = DimRenderer();
			float unlockOff = ux.CameraScrollOffsetY;
			float unlockWheel = ux.ApplyScrollDeltaForProbe(-1f);
			yield return null;
			float unlockOffAfter = ux.CameraScrollOffsetY;
			bool scrollRestored = fadeWait.ok && !ShopSettleMode.RevealDimVisible && fadedDim != null
				&& fadedDim.color.a <= 0.01f && unlocked.packs.Count == 3 && unlocked.currentPick == 1
				&& Mathf.Abs(unlockWheel) > 0.05f && unlockOffAfter < unlockOff - 0.05f;
			Check(scrollRestored, "OLR-4b", "waitOk=" + fadeWait.ok + " dimVisible=" + ShopSettleMode.RevealDimVisible
				+ " alpha=" + (fadedDim != null ? fadedDim.color.a.ToString("0.###") : "null") + " " + StateText(unlocked)
				+ " wheel=" + unlockWheel.ToString("0.##") + " offset=" + unlockOff.ToString("0.##") + "->" + unlockOffAfter.ToString("0.##"));
			if (unlockOffAfter > -0.5f)
			{
				SkipRows("wheel did not reach the scrolled view", "OLR-1d", "OLR-3e", "OLR-2b", "OLR-7a", "OLR-2c", "OLR-5a", "OLR-5b");
				yield break;
			}

			List<PhysButton> scrolledButtons = OuterLoopProbeKit.PackButtons();
			if (scrolledButtons.Count == 0) { SkipRows("no pack button after scroll", "OLR-1d", "OLR-3e", "OLR-2b", "OLR-7a", "OLR-2c", "OLR-5a", "OLR-5b"); yield break; }
			OuterLoopProbeKit.Click(scrolledButtons[0]);
			var scrolledAppear = new OuterLoopWait();
			yield return scrolledAppear.Run(() => ShopSettleMode.RevealDimVisible && DimRenderer() != null, 2f);
			yield return OuterLoopProbeKit.Sleep(0.75f);
			OuterLoopUiSnapshot scrolled = OuterLoopUiSnapshotReader.Capture();
			Camera camScrolled = Camera.main;
			SpriteRenderer dimScrolled = DimRenderer();
			bool scrolledCovered = DimCovers(dimScrolled, camScrolled, out string coverDetailScrolled);
			bool scrolledCentered = SpreadCentered(camScrolled, out string centerDetailScrolled);
			bool scrolledFull = dimScrolled != null && Mathf.Abs(dimScrolled.color.a - TargetAlpha()) <= 0.01f;
			Check(scrolledAppear.ok && scrolledCovered && scrolledCentered && scrolledFull, "OLR-1d",
				"waitOk=" + scrolledAppear.ok + " covered=" + scrolledCovered + " " + coverDetailScrolled
				+ " centered=" + scrolledCentered + " " + centerDetailScrolled + " alpha="
				+ (dimScrolled != null ? dimScrolled.color.a.ToString("0.###") : "null") + " offset=" + scrolled.scrollOffsetY.ToString("0.##"));

			float scrolledOff = ux.CameraScrollOffsetY;
			float scrolledWheel = ux.ApplyScrollDeltaForProbe(1f);
			yield return null;
			float scrolledOffAfter = ux.CameraScrollOffsetY;
			Check(scrolledOff < -0.5f && Mathf.Abs(scrolledWheel) < 0.0001f && Mathf.Abs(scrolledOffAfter - scrolledOff) < 0.001f,
				"OLR-3e", "scrolled offset=" + scrolledOff.ToString("0.##") + " wheel(+1)=" + scrolledWheel.ToString("0.##")
				+ " after=" + scrolledOffAfter.ToString("0.##") + " dimVisible=" + ShopSettleMode.RevealDimVisible);

			List<GameObject> scrolledItems = OuterLoopProbeKit.SpreadItems();
			for (int i = 0; i < scrolledItems.Count; i++)
			{
				OuterLoopProbeKit.Flip(scrolledItems[i]);
				yield return null;
			}
			var scrolledReady = new OuterLoopWait();
			yield return scrolledReady.Run(() =>
			{
				PhysButton b = ConfirmButton();
				return b != null && b.gameObject.activeInHierarchy && !b.IsDisabled;
			}, 3f);
			yield return null;
			OuterLoopUiSnapshot scrolledAfterFlip = OuterLoopUiSnapshotReader.Capture();
			bool scrolledNextReady = scrolledReady.ok && scrolledAfterFlip.forwardReady
				&& scrolledAfterFlip.flipped == scrolledAfterFlip.spreadTotal
				&& scrolledAfterFlip.confirmButtonActive && scrolledAfterFlip.confirmButtonLabel == NextPackText
				&& !scrolledAfterFlip.confirmButtonDisabled
				&& scrolledAfterFlip.leaveButtonLabel == LeaveShopText && scrolledAfterFlip.leaveButtonDisabled;
			Check(scrolledNextReady, "OLR-2b", "waitOk=" + scrolledReady.ok + " " + StateText(scrolledAfterFlip));
			if (!scrolledNextReady) yield break;

			SpriteRenderer reuseDim = DimRenderer();
			PhysButton rapidButton = ConfirmButton();
			if (reuseDim == null || rapidButton == null || rapidButton.IsDisabled) { Skip("OLR-7a", "no dim or enabled confirm button before rapid pick"); yield break; }
			OuterLoopProbeKit.Click(rapidButton);
			yield return null;
			List<PhysButton> repickButtons = OuterLoopProbeKit.PackButtons();
			if (repickButtons.Count == 0) { SkipRows("no pack button during fade-out", "OLR-7a", "OLR-2c", "OLR-5a", "OLR-5b"); yield break; }
			OuterLoopProbeKit.Click(repickButtons[0]);
			yield return null;
			OuterLoopUiSnapshot repickNow = OuterLoopUiSnapshotReader.Capture();
			SpriteRenderer repickDim = DimRenderer();
			bool sameInstance = repickDim != null && repickDim.GetInstanceID() == reuseDim.GetInstanceID();
			bool repickShown = ShopSettleMode.RevealDimVisible && sameInstance && repickNow.currentPick == 3
				&& repickNow.pickCount == 3 && repickNow.packs.Count == 0 && CountRevealDims() == 1;
			var reuseWait = new OuterLoopWait();
			yield return reuseWait.Run(() => ShopSettleMode.RevealDimVisible && DimRenderer() != null
				&& Mathf.Abs(DimRenderer().color.a - TargetAlpha()) <= 0.01f && OuterLoopProbeKit.SpreadItems().Count > 0, 2f);
			if (reuseWait.ok) yield return OuterLoopProbeKit.Sleep(0.8f);
			OuterLoopUiSnapshot reuseLate = OuterLoopUiSnapshotReader.Capture();
			SpriteRenderer dimLate = DimRenderer();
			float reuseOff = ux.CameraScrollOffsetY;
			float reuseWheel = ux.ApplyScrollDeltaForProbe(1f);
			yield return null;
			float reuseOffAfter = ux.CameraScrollOffsetY;
			bool reused = repickShown && reuseWait.ok && ShopSettleMode.RevealDimVisible && dimLate != null
				&& dimLate.GetInstanceID() == reuseDim.GetInstanceID() && Mathf.Abs(dimLate.color.a - TargetAlpha()) <= 0.01f
				&& CountRevealDims() == 1 && reuseLate.currentPick == 3 && reuseLate.spread.Count > 0 && reuseLate.flipped == 0
				&& reuseLate.leaveButtonLabel == LeaveShopText && reuseLate.leaveButtonDisabled
				&& reuseOff < -0.5f && Mathf.Abs(reuseWheel) < 0.0001f && Mathf.Abs(reuseOffAfter - reuseOff) < 0.001f;
			Check(reused, "OLR-7a", "sameInstance=" + sameInstance + " repickShown=" + repickShown + " waitOk=" + reuseWait.ok
				+ " alpha=" + (dimLate != null ? dimLate.color.a.ToString("0.###") : "null") + " dimObjects=" + CountRevealDims()
				+ " " + StateText(reuseLate) + " wheel=" + reuseWheel.ToString("0.##") + " offset=" + reuseOff.ToString("0.##") + "->" + reuseOffAfter.ToString("0.##"));
			if (!reused) yield break;

			List<GameObject> lastItems = OuterLoopProbeKit.SpreadItems();
			for (int i = 0; i < lastItems.Count; i++)
			{
				OuterLoopProbeKit.Flip(lastItems[i]);
				yield return null;
			}
			var finalReady = new OuterLoopWait();
			yield return finalReady.Run(() =>
			{
				PhysButton b = ConfirmButton();
				return b != null && b.gameObject.activeInHierarchy && !b.IsDisabled;
			}, 3f);
			yield return null;
			OuterLoopUiSnapshot finalFlip = OuterLoopUiSnapshotReader.Capture();
			bool endReady = finalReady.ok && finalFlip.forwardReady && finalFlip.flipped == finalFlip.spreadTotal
				&& finalFlip.confirmButtonActive && finalFlip.confirmButtonLabel == StartNewRunText
				&& !finalFlip.confirmButtonDisabled
				&& finalFlip.leaveButtonLabel == LeaveShopText && finalFlip.leaveButtonDisabled;
			Check(endReady, "OLR-2c", "waitOk=" + finalReady.ok + " " + StateText(finalFlip));
			if (!endReady) yield break;

			PhysButton exitButton = ConfirmButton();
			float exitOff = ux.CameraScrollOffsetY;
			OuterLoopProbeKit.Click(exitButton);
			OuterLoopUiSnapshot exitNow = OuterLoopUiSnapshotReader.Capture();
			float exitWheel = ux.ApplyScrollDeltaForProbe(1f);
			yield return null;
			float exitOffLocked = ux.CameraScrollOffsetY;
			bool exitLock = ShopSettleMode.RevealDimVisible && exitNow.exitScheduled && exitNow.leaveButtonDisabled
				&& exitOff < -0.5f && Mathf.Abs(exitWheel) < 0.0001f && Mathf.Abs(exitOffLocked - exitOff) < 0.001f;
			Check(exitLock, "OLR-5a", "dimVisible=" + ShopSettleMode.RevealDimVisible + " scheduled=" + exitNow.exitScheduled
				+ " disabled=" + exitNow.leaveButtonDisabled + " wheel=" + exitWheel.ToString("0.##")
				+ " offset=" + exitOff.ToString("0.##") + "->" + exitOffLocked.ToString("0.##"));

			var exitWait = new OuterLoopWait();
			yield return exitWait.Run(() => !ShopSettleMode.Active, 2f);
			yield return null;
			yield return OuterLoopProbeKit.Sleep(0.25f);
			OuterLoopUiSnapshot afterExit = OuterLoopUiSnapshotReader.Capture();
			SpriteRenderer leftoverDim = ShopSettleMode.Me != null
				? OuterLoopPlayReflection.GetField<SpriteRenderer>(ShopSettleMode.Me, "_dim") : null;
			float exitAfterOff = ux.CameraScrollOffsetY;
			float exitDir = exitAfterOff < -0.05f ? 1f : -1f;
			float exitAfterWheel = ux.ApplyScrollDeltaForProbe(exitDir);
			yield return null;
			float exitAfterOffMoved = ux.CameraScrollOffsetY;
			Transform optionsAfter = ShopChrome.FindOptionsButton();
			bool optionsOrderRestored = optionsAfter == null || MaxSortingOrder(optionsAfter.gameObject) <= 0;
			bool cleanExit = exitWait.ok && !ShopSettleMode.Active && !ShopSettleMode.RevealDimVisible && leftoverDim == null
				&& CountRevealDims() == 0 && !ShopInputGate.Blocked && !afterExit.modeActive && afterExit.shopPanelActive
				&& afterExit.leaveButtonLabel == LeaveShopText && MetaProgressStore.PendingSettlement == null
				&& optionsOrderRestored;
			bool wheelAfterExit = Mathf.Abs(exitAfterWheel) > 0.05f && Mathf.Abs(exitAfterOffMoved - exitAfterOff) > 0.05f;
			Check(cleanExit && wheelAfterExit, "OLR-5b", "waitOk=" + exitWait.ok + " dimVisible=" + ShopSettleMode.RevealDimVisible
				+ " dimNull=" + (leftoverDim == null) + " dimObjects=" + CountRevealDims() + " gate=" + ShopInputGate.Blocked
				+ " active=" + ShopSettleMode.Active + " shopPanel=" + afterExit.shopPanelActive
				+ " leave=[" + afterExit.leaveButtonLabel + "] wheel=" + exitAfterWheel.ToString("0.##")
				+ " offset=" + exitAfterOff.ToString("0.##") + "->" + exitAfterOffMoved.ToString("0.##"));
		}

		private static float MeasurePrefabTileFaceWidth(ShopUXManager ux)
		{
			if (ux == null || ux.metaCardPrefab == null) return 0f;
			GameObject probeRoot = new GameObject("OLR2dSizeProbe");
			probeRoot.transform.position = new Vector3(0f, -500f, 0f);
			GameObject face = Object.Instantiate(ux.metaCardPrefab, probeRoot.transform, false);
			MetaCardFaceView view = face.GetComponent<MetaCardFaceView>();
			Vector2 size = view != null ? view.MeasureFaceWorldSize() : Vector2.zero;
			UnityEngine.Object.DestroyImmediate(probeRoot);
			return size.x;
		}

		private IEnumerator TileRevealAndMidFadeExit()
		{
			yield return Reseed(OuterLoopPreset.G10_FixedXp5);
			if (!_seedOk) { SkipRows("seed failed", "OLR-2d", "OLR-2e", "OLR-5c"); yield break; }
			OuterLoopUiSnapshot seeded = OuterLoopUiSnapshotReader.Capture();
			int tileIndex = -1;
			for (int i = 0; i < seeded.packs.Count; i++)
				if (seeded.packs[i].restLabel == "升级") tileIndex = i;
			if (tileIndex < 0)
			{
				SkipRows("no pack labelled 升级", "OLR-2d", "OLR-2e", "OLR-5c");
				yield break;
			}
			List<PhysButton> buttons = OuterLoopProbeKit.PackButtons();
			if (buttons.Count <= tileIndex) { SkipRows("pack button index missing", "OLR-2d", "OLR-2e", "OLR-5c"); yield break; }
			OuterLoopProbeKit.Click(buttons[tileIndex]);
			var appear = new OuterLoopWait();
			yield return appear.Run(() => ShopSettleMode.RevealDimVisible && DimRenderer() != null, 2f);
			yield return OuterLoopProbeKit.Sleep(0.75f);
			OuterLoopUiSnapshot tile = OuterLoopUiSnapshotReader.Capture();
			Camera cam = Camera.main;
			ShopUXManager ux = ShopUXManager.Instance;
			SpriteRenderer dim = DimRenderer();
			bool covered = DimCovers(dim, cam, out string coverDetailTile);
			bool centered = SpreadCentered(cam, out string centerDetailTile);
			List<GameObject> items = OuterLoopProbeKit.SpreadItems();
			bool oneTile = items.Count == 1 && items[0].name.StartsWith("SettleTile_");
			bool tileAlpha = dim != null && Mathf.Abs(dim.color.a - TargetAlpha()) <= 0.01f;
			float tileWidth = oneTile && items[0].GetComponent<BoxCollider2D>() != null
				? items[0].GetComponent<BoxCollider2D>().bounds.size.x : -1f;
			// Tile wrapper scales to spreadScale / physCardSize.x while its collider holds the prefab's
			// authored face width; hardcoded 3.3f belonged to the retired runtime MetaCardFace builder.
			float spreadScale = ux.physCardEnlargeSize > 0f ? ux.physCardEnlargeSize : ux.physCardSize.x;
			float expectedTileWidth = MeasurePrefabTileFaceWidth(ux) * (spreadScale / Mathf.Max(0.0001f, ux.physCardSize.x));
			bool tileSized = oneTile && Mathf.Abs(tileWidth - expectedTileWidth) <= 0.05f;
			Check(appear.ok && oneTile && covered && centered && tileAlpha && tileSized, "OLR-2d",
				"waitOk=" + appear.ok + " oneTile=" + oneTile + " item=" + (items.Count > 0 ? items[0].name : "none")
				+ " covered=" + covered + " " + coverDetailTile + " centered=" + centered + " " + centerDetailTile
				+ " alpha=" + (dim != null ? dim.color.a.ToString("0.###") : "null") + " tileWidth="
				+ tileWidth.ToString("0.###") + " expected=" + expectedTileWidth.ToString("0.###")
				+ " " + StateText(tile));
			if (!oneTile) yield break;

			OuterLoopProbeKit.Flip(items[0]);
			yield return null;
			var readyWait = new OuterLoopWait();
			yield return readyWait.Run(() =>
			{
				PhysButton b = ConfirmButton();
				return b != null && b.gameObject.activeInHierarchy && !b.IsDisabled;
			}, 2f);
			yield return null;
			OuterLoopUiSnapshot flipped = OuterLoopUiSnapshotReader.Capture();
			string sortDetail2e;
			bool sortOk2e = RevealSortOrderOk(DimRenderer(), out sortDetail2e);
			bool ready = readyWait.ok && flipped.forwardReady && flipped.flipped == flipped.spreadTotal
				&& flipped.confirmButtonActive && flipped.confirmButtonLabel == StartNewRunText
				&& !flipped.confirmButtonDisabled
				&& flipped.leaveButtonLabel == LeaveShopText && flipped.leaveButtonDisabled
				&& flipped.leaveButtonInputSuppressed && sortOk2e;
			Check(ready, "OLR-2e", "waitOk=" + readyWait.ok + " sort=" + sortDetail2e + " " + StateText(flipped));
			if (!ready) yield break;

			PhysButton exitButton = ConfirmButton();
			float off = ux.CameraScrollOffsetY;
			float lockedDir = off < -0.05f ? 1f : -1f;
			OuterLoopProbeKit.Click(exitButton);
			OuterLoopUiSnapshot scheduled = OuterLoopUiSnapshotReader.Capture();
			float lockedWheel = ux.ApplyScrollDeltaForProbe(lockedDir);
			bool armed = ShopSettleMode.RevealDimVisible && scheduled.exitScheduled && scheduled.leaveButtonDisabled;
			bool wheelLocked = Mathf.Abs(lockedWheel) < 0.0001f && Mathf.Abs(ux.CameraScrollOffsetY - off) < 0.001f;
			ShopSettleMode mode = ShopSettleMode.Me;
			mode.Exit();
			SpriteRenderer leftoverDim = OuterLoopPlayReflection.GetField<SpriteRenderer>(mode, "_dim");
			object leftoverFade = OuterLoopPlayReflection.GetField<object>(mode, "_dimFade");
			Transform optionsAfterImmediate = ShopChrome.FindOptionsButton();
			bool optionsOrderImmediate = optionsAfterImmediate == null || MaxSortingOrder(optionsAfterImmediate.gameObject) <= 0;
			bool immediateClear = !ShopSettleMode.Active && !ShopSettleMode.RevealDimVisible && leftoverDim == null
				&& leftoverFade == null && !ShopInputGate.Blocked && MetaProgressStore.PendingSettlement == null
				&& optionsOrderImmediate;
			yield return OuterLoopProbeKit.Sleep(0.8f);
			OuterLoopUiSnapshot after = OuterLoopUiSnapshotReader.Capture();
			float afterOff = ux.CameraScrollOffsetY;
			float afterWheel = ux.ApplyScrollDeltaForProbe(lockedDir);
			yield return null;
			float afterMoved = ux.CameraScrollOffsetY;
			bool quiet = !ShopSettleMode.Active && !ShopSettleMode.RevealDimVisible && CountRevealDims() == 0
				&& after.shopPanelActive && after.leaveButtonLabel == LeaveShopText;
			bool wheelBack = Mathf.Abs(afterWheel) > 0.05f && Mathf.Abs(afterMoved - afterOff) > 0.05f;
			Check(armed && wheelLocked && immediateClear && quiet && wheelBack, "OLR-5c",
				"armed=" + armed + " wheelLocked=" + wheelLocked + " dimVisible=" + ShopSettleMode.RevealDimVisible
				+ " active=" + ShopSettleMode.Active + " dimNull=" + (leftoverDim == null) + " fadeNull=" + (leftoverFade == null)
				+ " gate=" + ShopInputGate.Blocked + " dimObjects=" + CountRevealDims() + " quiet=" + quiet
				+ " wheel=" + afterWheel.ToString("0.##") + " offset=" + afterOff.ToString("0.##") + "->" + afterMoved.ToString("0.##"));
		}

		private IEnumerator NoDimEndStates()
		{
			var endStates = new[]
			{
				new KeyValuePair<OuterLoopPreset, string>(OuterLoopPreset.G1_ZeroPacks, "OLR-6a"),
				new KeyValuePair<OuterLoopPreset, string>(OuterLoopPreset.Graduated_WithPicks, "OLR-6b")
			};
			for (int c = 0; c < endStates.Length; c++)
			{
				yield return Reseed(endStates[c].Key);
				if (!_seedOk) { Skip(endStates[c].Value, "seed failed"); continue; }
				bool everDim = false;
				int maxDims = 0;
				float until = Time.unscaledTime + 0.45f;
				while (Time.unscaledTime < until)
				{
					if (ShopSettleMode.RevealDimVisible || DimRenderer() != null) everDim = true;
					maxDims = Mathf.Max(maxDims, CountRevealDims());
					yield return null;
				}
				OuterLoopUiSnapshot s = OuterLoopUiSnapshotReader.Capture();
				bool noDim = !everDim && maxDims == 0 && !ShopSettleMode.RevealDimVisible && DimRenderer() == null;
				bool state = s.modeActive && s.packs.Count == 0 && s.endState && !s.leaveButtonDisabled
					&& s.leaveButtonLabel == StartNewRunText && s.pendingSettlement && !s.confirmButtonActive;
				Check(noDim && state, endStates[c].Value, "everDim=" + everDim + " maxDims=" + maxDims
					+ " dimVisible=" + ShopSettleMode.RevealDimVisible + " " + StateText(s));
			}
		}

		private static SpriteRenderer DimRenderer()
		{
			ShopSettleMode mode = ShopSettleMode.Me;
			return mode != null ? OuterLoopPlayReflection.GetField<SpriteRenderer>(mode, "_dim") : null;
		}

		private static PhysButton ConfirmButton()
		{
			ShopSettleMode mode = ShopSettleMode.Me;
			return mode != null ? OuterLoopPlayReflection.GetField<PhysButton>(mode, "_confirmButton") : null;
		}

		private static bool RevealSortOrderOk(SpriteRenderer dim, out string detail)
		{
			if (dim == null) { detail = "dim=null"; return false; }
			PhysButton confirm = ConfirmButton();
			Transform options = ShopChrome.FindOptionsButton();
			PhysButton leave = OuterLoopProbeKit.LeaveButton();
			int dimOrder = dim.sortingOrder;
			int confirmMin = confirm != null ? MinSortingOrder(confirm.gameObject) : int.MinValue;
			int optionsMin = options != null ? MinSortingOrder(options.gameObject) : int.MinValue;
			int leaveMax = leave != null ? MaxSortingOrder(leave.gameObject) : int.MinValue;
			bool ok = dimOrder > 0
				&& confirm != null && confirm.gameObject.activeInHierarchy && confirmMin > dimOrder
				&& (options == null || optionsMin > dimOrder)
				&& (leave == null || leaveMax < dimOrder);
			detail = "dimOrder=" + dimOrder + " confirmMin=" + confirmMin
				+ " optionsMin=" + (options != null ? optionsMin.ToString() : "none")
				+ " leaveMax=" + (leave != null ? leaveMax.ToString() : "none");
			return ok;
		}

		private static float TargetAlpha()
		{
			return GameColorPalette.SettleDimColor.a;
		}

		private static int CountRevealDims()
		{
			SpriteRenderer[] all = Resources.FindObjectsOfTypeAll<SpriteRenderer>();
			int count = 0;
			for (int i = 0; i < all.Length; i++)
				if (all[i] != null && all[i].gameObject != null && all[i].gameObject.name == "SettleRevealDim") count++;
			return count;
		}

		private static bool DimCovers(SpriteRenderer dim, Camera cam, out string detail)
		{
			if (dim == null || cam == null) { detail = "dim/cam null"; return false; }
			Bounds b = dim.bounds;
			Vector3 p = cam.transform.position;
			float halfH = cam.orthographicSize;
			float halfW = halfH * cam.aspect;
			const float tolerance = 0.05f;
			bool ok = b.min.x <= p.x - halfW + tolerance && b.max.x >= p.x + halfW - tolerance
				&& b.min.y <= p.y - halfH + tolerance && b.max.y >= p.y + halfH - tolerance;
			detail = "bounds=[" + b.min.x.ToString("0.##") + "," + b.min.y.ToString("0.##") + ".."
				+ b.max.x.ToString("0.##") + "," + b.max.y.ToString("0.##") + "] view=["
				+ (p.x - halfW).ToString("0.##") + "," + (p.y - halfH).ToString("0.##") + ".."
				+ (p.x + halfW).ToString("0.##") + "," + (p.y + halfH).ToString("0.##") + "]";
			return ok;
		}

		private static bool SpreadCentered(Camera cam, out string detail)
		{
			List<GameObject> items = OuterLoopProbeKit.SpreadItems();
			if (cam == null || items.Count == 0) { detail = "items=" + items.Count + " camNull=" + (cam == null); return false; }
			Vector3 mean = Vector3.zero;
			float maxDy = 0f;
			for (int i = 0; i < items.Count; i++)
			{
				Vector3 p = items[i].transform.position;
				mean += p;
				maxDy = Mathf.Max(maxDy, Mathf.Abs(p.y - cam.transform.position.y));
			}
			mean /= items.Count;
			Vector3 c = cam.transform.position;
			bool ok = Mathf.Abs(mean.x - c.x) <= 0.05f && maxDy <= 0.05f;
			detail = "n=" + items.Count + " mean=(" + mean.x.ToString("0.###") + "," + mean.y.ToString("0.###")
				+ ") cam=(" + c.x.ToString("0.###") + "," + c.y.ToString("0.###") + ") maxDy="
				+ maxDy.ToString("0.###");
			return ok;
		}

		private static int MaxSortingOrder(GameObject root)
		{
			Renderer[] renderers = root.GetComponentsInChildren<Renderer>(true);
			int max = int.MinValue;
			for (int i = 0; i < renderers.Length; i++) max = Mathf.Max(max, renderers[i].sortingOrder);
			return max;
		}

		private static int MinSortingOrder(GameObject root)
		{
			Renderer[] renderers = root.GetComponentsInChildren<Renderer>(true);
			if (renderers.Length == 0) return int.MaxValue;
			int min = int.MaxValue;
			for (int i = 0; i < renderers.Length; i++) min = Mathf.Min(min, renderers[i].sortingOrder);
			return min;
		}

		private static bool FindEmptyViewportPoint(Camera cam, out float viewportX, out float viewportY, out int overlaps)
		{
			viewportX = viewportY = 0f;
			overlaps = -1;
			if (cam == null) return false;
			float depth = Mathf.Abs(cam.transform.position.z);
			for (int gy = 1; gy <= 9; gy++)
			{
				for (int gx = 1; gx <= 9; gx++)
				{
					float vx = gx / 10f;
					float vy = gy / 10f;
					Vector3 world = cam.ViewportToWorldPoint(new Vector3(vx, vy, depth));
					Collider2D[] hits = Physics2D.OverlapPointAll(new Vector2(world.x, world.y));
					if (hits != null && hits.Length == 0)
					{
						viewportX = vx;
						viewportY = vy;
						overlaps = 0;
						return true;
					}
				}
			}
			return false;
		}

		private static string ColorText(Color c)
		{
			return "(" + c.r.ToString("0.###") + "," + c.g.ToString("0.###") + "," + c.b.ToString("0.###")
				+ "," + c.a.ToString("0.###") + ")";
		}

		private static string StateText(OuterLoopUiSnapshot s)
		{
			return "mode=" + s.modeActive + " pick=" + s.currentPick + "/" + s.pickCount + " packs=" + s.packs.Count
				+ " spread=" + s.spread.Count + " flipped=" + s.flipped + "/" + s.spreadTotal
				+ " ready=" + s.forwardReady + " leave=[" + s.leaveButtonLabel + "] disabled=" + s.leaveButtonDisabled
				+ " confirm=[" + s.confirmButtonLabel + "] active=" + s.confirmButtonActive + " cDisabled=" + s.confirmButtonDisabled
				+ " gate=" + s.shopInputGateBlocked + " offset=" + s.scrollOffsetY.ToString("0.##");
		}
	}
}
