// Outer-loop settle matrix — harness usage reference (2026-12-15)
//
// STATUS: LIVE-TESTED in GameScene Play Mode, Shop phase: 2026-12-20
// [PROBE DONE] pass=78 fail=0 skip=0 after making the wide-row face-size/grid
// check read Pack<i>/Visual/Face instead of the peeking-back-inflated subtree.
// Tier is T3(seed)+T2(driver/snapshot); real pointer/wheel and visual judgement stay T1.
// The harness lives in Assets/Scripts/Editor/PlayTools/ so a probe script does not
// paste a sampler or reflection adapter again. Companion OuterLoopRevealProbe covers OLR-1..7.
//
// Use in GameScene Play Mode, settled Shop phase (T3 seed + T2 handler/snapshot evidence):
//
//   // tools, compile-time types:
//   //   OneDeckPlayTools.OuterLoopPlayFixtures
//   //   OneDeckPlayTools.OuterLoopPreset
//   //   OneDeckPlayTools.OuterLoopMatrixProbe
//   //   OneDeckPlayTools.OuterLoopUiSnapshotReader
//   //   OneDeckPlayTools.OuterLoopProbeKit
//
//   if (!UnityEditor.EditorApplication.isPlaying) return 1;
//   UnityEngine.Application.runInBackground = true;
//   if (!OneDeckPlayTools.OuterLoopPlayFixtures.CanSeed(out string why))
//   {
//   	UnityEngine.Debug.Log("[PROBE SKIP] OLM seed: " + why);
//   	return 1;
//   }
//   OneDeckPlayTools.OuterLoopPlayFixtures.Seed(OneDeckPlayTools.OuterLoopPreset.G1_ThreePicks);
//   // snapshot for one case:
//   var s = OneDeckPlayTools.OuterLoopUiSnapshotReader.Capture();
//   UnityEngine.Debug.Log(s.ToSummary());
//   // whole matrix subset (runs OLM-1..10 + OLM-184):
//   OneDeckPlayTools.OuterLoopMatrixProbe.StartRun();
//   // read the Console for [PROBE PASS|FAIL|SKIP] ... tier=T3(seed)+T2(driver/snapshot)
//   // until [PROBE DONE].
//
// Sandbox: ServerConfig.Active is a disabled clone; four file seams point at
// %TEMP%/OneDeck_OuterLoopPlayTools/session-<time>/ for the Play session. RestoreSandbox()
// on Play exit or the explicit End Sandbox button restores the statics; never restore while a
// seeded mode is live. A fresh Play session is the reset.
// Do not seed while ShopSettleMode.Active; call OuterLoopPlayFixtures.ForceExitForProbe()
// first, or simply restart Play.
//
// Row 7 seam: ShopUXManager.ApplyScrollDeltaForProbe(float) routes through the same
// ApplyScrollDelta(float) path as HandleCameraScroll. It is T2 only; the real wheel is
// still a manual T1 check. Presets: G1_ThreePicks, G1_LastPick, G1_ZeroPacks, G4_Exit,
// G8_WideRow (4 slots), G10_FixedXp5 (4 slots; name kept for compatibility, one seeded 升级 pack), Graduated_WithPicks, G21_MaxSlots
// (14 upgrade frames for checklist row 184; row 183 is out of scope).
