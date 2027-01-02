using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using DefaultNamespace.Managers;
using TMPro;
using UnityEditor;
using UnityEngine;

namespace OneDeckPlayTools
{
	/// <summary>
	/// Play-mode probe OSP-1..8 for the Outer Loop Playground self-pick presets (13..16) and
	/// self-pick gift presets (17..19). Editor-only; launched explicitly by the user in Play Mode
	/// via Tools/Play/Outer Loop Self-Pick Probe (OSP) or the Playground window button. All writes
	/// (meta files, PlayerPrefs, purse, deck SO, CompendiumUnlockNotice) run inside the fixture
	/// sandbox and are restored in finally.
	/// </summary>
	public sealed class OuterLoopSelfPickProbe
	{
		private const string Tier = "T2";
		private int _pass;
		private int _fail;
		private int _skip;

		public static bool Running { get; private set; }
		public static string LastSummary { get; private set; } = "";

		[MenuItem("Tools/Play/Outer Loop Self-Pick Probe (OSP)")]
		public static void StartRun()
		{
			if (Running || OuterLoopMatrixProbe.Running || OuterLoopRevealProbe.Running || OuterLoopSrerollProbe.Running)
			{
				Debug.LogWarning("[PROBE SKIP] OSP | another probe is already running; OSP request ignored");
				return;
			}
			if (!EditorApplication.isPlaying)
			{
				Debug.LogWarning("[PROBE SKIP] OSP | requires Play Mode (GameScene)");
				return;
			}
			if (CombatManager.Me == null)
			{
				Debug.LogError("[PROBE SKIP] OSP | CombatManager.Me is null; cannot host coroutine");
				return;
			}
			Running = true;
			CombatManager.Me.StartCoroutine(new OuterLoopSelfPickProbe().RunAll());
		}

		// ------------------------------------------------------------------ pure predicates (also EditMode-tested)

		public static bool IsOppositeSideOfTooltip(float focusScreenX, float selectScreenX, float tooltipScreenX)
		{
			if (float.IsNaN(focusScreenX) || float.IsInfinity(focusScreenX)) return false;
			if (float.IsNaN(selectScreenX) || float.IsInfinity(selectScreenX)) return false;
			if (float.IsNaN(tooltipScreenX) || float.IsInfinity(tooltipScreenX)) return false;
			return (selectScreenX - focusScreenX) * (tooltipScreenX - focusScreenX) < 0f;
		}

		/// <summary>
		/// Verifies a per-frame distance-to-target series converges to the target without a teleport
		/// jump. Non-increasing progress may wiggle by at most 5% of initial distance per frame;
		/// any adjacent change must stay within maxJumpRatio of initial distance and last must be smaller than first.
		/// </summary>
		public static bool FlightConvergesWithoutSnap(IList<float> distances, float maxJumpRatio)
		{
			if (distances == null || distances.Count < 2) return false;
			if (float.IsNaN(maxJumpRatio) || float.IsInfinity(maxJumpRatio) || maxJumpRatio <= 0f || maxJumpRatio > 1f)
				return false;
			float first = distances[0];
			if (float.IsNaN(first) || float.IsInfinity(first) || first <= 0.0001f) return false;
			float maxStep = Mathf.Max(0.0001f, first * maxJumpRatio);
			float maxBackslide = first * 0.05f;
			for (int i = 0; i < distances.Count; i++)
			{
				float d = distances[i];
				if (float.IsNaN(d) || float.IsInfinity(d) || d < -0.0001f) return false;
				if (i > 0)
				{
					float prev = distances[i - 1];
					if (d - prev > maxBackslide) return false;
					if (Mathf.Abs(d - prev) > maxStep) return false;
				}
			}
			return distances[distances.Count - 1] < first;
		}

		// ------------------------------------------------------------------ coroutine driver

		private IEnumerator RunAll()
		{
			_pass = _fail = _skip = 0;
			LastSummary = "";
			bool prevRunInBackground = Application.runInBackground;
			float prevTimeScale = Time.timeScale;
			Application.runInBackground = true;
			Time.timeScale = 1f;
			int startFrame = Time.frameCount;
			LastSummary = "";
			Debug.Log("[PROBE START] OSP-1..8 self-pick & gifts | " + Tier);
			yield return null;
			if (Time.frameCount == startFrame)
				Debug.LogWarning("[PROBE NOTE] frameCount did not climb on the first frame; check Application.runInBackground");
			try
			{
				OuterLoopPlayFixtures.EnsureSandbox();
				yield return PumpRow("OSP-1", OSP1_G5PendingSlot0AndLocks());
				yield return PumpRow("OSP-2", OSP2_PickerFiltersShadowsCancel());
				yield return PumpRow("OSP-3", OSP3_ConfirmFlightLandingSellBuy());
				yield return PumpRow("OSP-4", OSP4_UpgradeOnlyPending());
				yield return PumpRow("OSP-5", OSP5_BothPendingEscAndPartialLocks());
				yield return PumpRow("OSP-6", OSP6_G9RangeAndSparseOwned());
				yield return PumpRow("OSP-7", OSP7_ExpiryAndEmptyPoolFallback());
				yield return PumpRow("OSP-8", OSP8_SettleGiftsAndCrossRun());
				FinishSummary();
			}
			finally
			{
				// Why: C# forbids yield inside finally; every cleanup step is synchronous and RestoreSandbox
				// exits settle, clears flight/tweens/locks and restores prefs/SOs/mirror before Save.
				OuterLoopPlayFixtures.ForceExitForProbe();
				OuterLoopPlayFixtures.RestoreSandbox();
				Application.runInBackground = prevRunInBackground;
				Time.timeScale = prevTimeScale;
				bool completed = !string.IsNullOrEmpty(LastSummary);
				if (!completed)
					LastSummary = "aborted (exception; see Console) pass=" + _pass + " fail=" + _fail + " skip=" + _skip;
				Running = false;
				Debug.Log("[PROBE DONE] " + LastSummary);
			}
			Debug.Log("[PROBE COVERAGE] OSP-1..8 | " + Tier + " | T1 human eye check stays open (plan §9)");
		}

		private IEnumerator PumpRow(string id, IEnumerator row)
		{
			while (true)
			{
				bool moved;
				try
				{
					moved = row.MoveNext();
				}
				catch (Exception e)
				{
					_fail++;
					Debug.LogError("[PROBE FAIL] " + id + " | " + Tier + " threw " + e.GetType().Name + ": " + e.Message
						+ "\n" + e.StackTrace);
					yield break;
				}
				if (!moved) yield break;
				object current = row.Current;
				if (current is IEnumerator nested)
					yield return PumpRow(id, nested);
				else
					yield return current;
			}
		}

		private void FinishSummary()
		{
			LastSummary = "pass=" + _pass + " fail=" + _fail + " skip=" + _skip;
		}

		private void Check(List<string> problems, bool condition, string label)
		{
			if (!condition) problems.Add(label);
		}

		private void FinishRow(string id, List<string> problems, string detail)
		{
			if (problems.Count == 0)
			{
				_pass++;
				Debug.Log("[PROBE PASS] " + id + " | " + Tier + " " + detail);
			}
			else
			{
				_fail++;
				Debug.LogError("[PROBE FAIL] " + id + " | " + Tier + " " + string.Join("; ", problems.ToArray())
					+ (string.IsNullOrEmpty(detail) ? "" : " | " + detail));
			}
		}

		// ------------------------------------------------------------------ shared helpers

		private static ShopUXManager UX => ShopUXManager.Instance;
		private static ShopManager Shop => ShopManager.me;
		private static PauseMenu Pause => PauseMenu.Instance;

		private static PhaseManager FindPhase()
		{
			return UnityEngine.Object.FindFirstObjectByType<PhaseManager>(FindObjectsInactive.Include);
		}

		private static int DeckCountOf(string typeID)
		{
			if (Shop == null || Shop.playerDeckRef == null || Shop.playerDeckRef.deck == null) return 0;
			int n = 0;
			for (int i = 0; i < Shop.playerDeckRef.deck.Count; i++)
			{
				CardScript cs = ScriptOf(Shop.playerDeckRef.deck[i]);
				if (cs != null && cs.cardTypeID == typeID) n++;
			}
			return n;
		}

		private static CardScript ScriptOf(GameObject go)
		{
			if (go == null) return null;
			CardPhysObjScript phys = go.GetComponent<CardPhysObjScript>();
			if (phys != null && phys.cardImRepresenting != null) return phys.cardImRepresenting;
			CardScript direct = go.GetComponent<CardScript>();
			if (direct != null) return direct;
			return go.GetComponentInChildren<CardScript>();
		}

		private static int CountOccupying(List<GameObject> deck)
		{
			if (deck == null) return 0;
			int n = 0;
			for (int i = 0; i < deck.Count; i++)
			{
				CardScript cs = ScriptOf(deck[i]);
				if (cs != null && cs.occupiesDeckSlot) n++;
			}
			return n;
		}

		private static List<CardScript> ListCardScripts(List<GameObject> list)
		{
			var result = new List<CardScript>();
			if (list != null)
			{
				for (int i = 0; i < list.Count; i++)
				{
					CardScript cs = list[i] != null ? list[i].GetComponent<CardScript>() : null;
					if (cs != null) result.Add(cs);
				}
			}
			return result;
		}

		private static PhysButton TrackButton(ShopSelfPickTrack track)
		{
			ShopUXManager ux = UX;
			if (ux == null) return null;
			return OuterLoopPlayReflection.GetField<PhysButton>(ux,
				track == ShopSelfPickTrack.Deck ? "_selfPickDeckButton" : "_selfPickUpgradeButton");
		}

		private static GameObject TrackButtonRoot(ShopSelfPickTrack track)
		{
			ShopUXManager ux = UX;
			if (ux == null) return null;
			return OuterLoopPlayReflection.GetField<GameObject>(ux,
				track == ShopSelfPickTrack.Deck ? "_selfPickDeckButtonRoot" : "_selfPickUpgradeButtonRoot");
		}

		private static TextMeshPro TrackStar(ShopSelfPickTrack track)
		{
			ShopUXManager ux = UX;
			if (ux == null) return null;
			return OuterLoopPlayReflection.GetField<TextMeshPro>(ux,
				track == ShopSelfPickTrack.Deck ? "_selfPickDeckStar" : "_selfPickUpgradeStar");
		}

		private static GameObject TrackFlyingCard()
		{
			return UX != null ? OuterLoopPlayReflection.GetField<GameObject>(UX, "_selfPickFlyingCard") : null;
		}

		private static bool TrackVisualActive(ShopSelfPickTrack track)
		{
			TextMeshPro star = TrackStar(track);
			GameObject btnRoot = TrackButtonRoot(track);
			return (star != null && star.gameObject.activeInHierarchy) || (btnRoot != null && btnRoot.activeInHierarchy);
		}

		private static List<string> ShelfTypeIds()
		{
			var ids = new List<string>();
			if (Shop != null && Shop.currentShopItemDeckRef != null && Shop.currentShopItemDeckRef.deck != null)
			{
				for (int i = 0; i < Shop.currentShopItemDeckRef.deck.Count; i++)
				{
					GameObject go = Shop.currentShopItemDeckRef.deck[i];
					if (go != null) ids.Add(go.name);
				}
			}
			return ids;
		}

		private static string JoinIds(IEnumerable<string> ids)
		{
			return string.Join(",", ids.ToArray());
		}

		private static CompendiumCardView FindView(CompendiumPage page, string typeID)
		{
			if (page == null || page.Views == null) return null;
			for (int i = 0; i < page.Views.Count; i++)
			{
				CompendiumCardView v = page.Views[i];
				if (v != null && v.Entry != null && v.Entry.CardTypeID == typeID) return v;
			}
			return null;
		}

		private static List<string> OwnedCandidateIdsSorted(ShopSelfPickTrack track, bool includeRare)
		{
			MetaProgress progress = MetaProgressStore.Current;
			HashSet<string> owned = progress != null && progress.owned != null
				? new HashSet<string>(progress.owned, StringComparer.Ordinal)
				: new HashSet<string>(StringComparer.Ordinal);
			var ids = new List<string>();
			IList<GameObject> pool = ShopSelfPickService.ResolvePoolPrefabs();
			for (int i = 0; pool != null && i < pool.Count; i++)
			{
				CardScript cs = pool[i] != null ? pool[i].GetComponent<CardScript>() : null;
				if (cs == null || string.IsNullOrEmpty(cs.cardTypeID)) continue;
				bool ok = track == ShopSelfPickTrack.Deck
					? ShopSelfPickService.IsDeckCandidate(cs, includeRare)
					: ShopSelfPickService.IsUpgradeCandidate(cs);
				if (ok && owned.Contains(cs.cardTypeID) && !ids.Contains(cs.cardTypeID)) ids.Add(cs.cardTypeID);
			}
			ids.Sort(StringComparer.Ordinal);
			return ids;
		}

		private static IEnumerator EnsureUnpausedAndReady()
		{
			if (GamePause.IsOpen) GamePause.Close();
			for (int i = 0; i < 3; i++) yield return null;
		}

		private IEnumerator OpenPickerViaButton(ShopSelfPickTrack track, float timeoutSeconds)
		{
			ShopUXManager ux = UX;
			if (ux == null) yield break;
			ux.RefreshSelfPickSlotUI();
			yield return EnsureUnpausedAndReady();
			PhysButton btn = TrackButton(track);
			if (btn == null || !btn.gameObject.activeInHierarchy) yield break;
			OuterLoopProbeKit.Click(btn);
			var wait = new OuterLoopWait();
			yield return wait.Run(() =>
			{
				PauseMenu pm = Pause;
				return pm != null && pm.IsSelfPickCompendiumOpen
					&& pm.CompendiumPage != null && pm.CompendiumPage.IsOpen;
			}, timeoutSeconds);
		}

		private static IEnumerator WaitLanding(ShopSelfPickTrack track, string typeID, float timeoutSeconds)
		{
			ShopUXManager ux = UX;
			Vector3 targetPos = ux != null ? ux.GetSelfPickSlotWorldPosition(track) : Vector3.zero;
			var wait = new OuterLoopWait();
			yield return wait.Run(() =>
			{
				if (ShopSelfPickService.GetState(track) != ShopSelfPickTrackState.Completed) return false;
				if (TrackFlyingCard() != null) return false;
				if (Pause != null && Pause.IsSelfPickCompendiumOpen) return false;
				if (DeckCountOf(typeID) != 1) return false;
				return FindPhysicalAtSlot(track, typeID, targetPos, out _) != null;
			}, timeoutSeconds);
		}

		private static GameObject FindPhysicalAtSlot(ShopSelfPickTrack track, string typeID, Vector3 targetPos, out int count)
		{
			count = 0;
			GameObject best = null;
			IReadOnlyList<GameObject> list = UX == null ? null
				: (track == ShopSelfPickTrack.Deck ? UX.SpawnedPlayerCards : UX.SpawnedUtilityCards);
			if (list == null) return null;
			for (int i = 0; i < list.Count; i++)
			{
				GameObject go = list[i];
				if (go == null) continue;
				CardScript cs = ScriptOf(go);
				if (cs == null || cs.cardTypeID != typeID) continue;
				count++;
				if (Vector3.Distance(go.transform.position, targetPos) <= 0.06f) best = go;
			}
			return best;
		}

		private static CompendiumCardView FocusView(CompendiumPage page, CompendiumCardView view)
		{
			if (page == null || view == null) return null;
			view.TriggerClick();
			page.CompleteFocusTweensForTests();
			return view;
		}

		private static void ClickSelectButton(CompendiumPage page)
		{
			CompendiumWorldButton btn = page != null ? page.SelfPickSelectButton : null;
			if (btn == null) return;
			btn.PointerDown();
			btn.PointerUp(true);
		}

		// ------------------------------------------------------------------ OSP-1

		private IEnumerator OSP1_G5PendingSlot0AndLocks()
		{
			var problems = new List<string>();
			bool seeded = OuterLoopPlayFixtures.Seed(OuterLoopPreset.SelfPickG5_PendingU, 101, true);
			Check(problems, seeded, "seed G5 preset returned false");
			yield return OuterLoopProbeKit.Sleep(0.45f);

			ShopManager shop = Shop;
			ShopUXManager ux = UX;
			PhaseManager phase = FindPhase();
			Check(problems, !ShopSettleMode.Active, "ShopSettleMode.Active should be false");
			Check(problems, phase != null && phase.sessionNum != null && phase.sessionNum.value == 0, "sessionNum != 0");
			Check(problems, ShopSelfPickService.GetState(ShopSelfPickTrack.Deck) == ShopSelfPickTrackState.Pending, "Deck not Pending");
			Check(problems, ShopSelfPickService.GetState(ShopSelfPickTrack.Upgrade) == ShopSelfPickTrackState.Inactive, "Upgrade not Inactive");
			Check(problems, !ShopSelfPickService.DeckIncludesRare, "DeckIncludesRare should be false at G5");
			Check(problems, ShopSelfPickService.StarTextFor(ShopSelfPickTrack.Deck) == "✦✦", "Deck StarTextFor != ✦✦");

			TextMeshPro deckStar = TrackStar(ShopSelfPickTrack.Deck);
			TextMeshPro upStar = TrackStar(ShopSelfPickTrack.Upgrade);
			GameObject upBtnRoot = TrackButtonRoot(ShopSelfPickTrack.Upgrade);
			PhysButton deckBtn = TrackButton(ShopSelfPickTrack.Deck);
			Check(problems, deckStar != null && deckStar.gameObject.activeInHierarchy && deckStar.text == "✦✦", "deck star visual");
			Check(problems, upStar == null || !upStar.gameObject.activeInHierarchy, "upgrade star should be hidden");
			Check(problems, upBtnRoot == null || !upBtnRoot.activeInHierarchy, "upgrade button root should be hidden");
			Check(problems, deckBtn != null && deckBtn.gameObject.activeInHierarchy, "deck self-pick button missing");
			if (deckBtn != null)
			{
				Check(problems, deckBtn.label != null && deckBtn.label.text == "自选被动", "deck button label != 自选被动");
				Check(problems, string.IsNullOrEmpty(deckBtn.hoverText), "deck button hoverText should stay empty");
				Transform deckFaceTr = deckBtn.transform.Find("Visual/Face");
				if (deckFaceTr != null && deckBtn.label != null)
				{
					SpriteRenderer deckFaceSr = deckFaceTr.GetComponent<SpriteRenderer>();
					float deckFaceWorldWidth = deckFaceSr != null ? deckFaceSr.size.x * deckFaceTr.lossyScale.x : 0f;
					float deckLabelWorldWidth = deckBtn.label.textBounds.size.x * deckBtn.label.transform.lossyScale.x;
					Check(problems, deckFaceWorldWidth >= deckLabelWorldWidth + 0.3f,
						"deck self-pick face " + deckFaceWorldWidth.ToString("F2") + " too narrow for label " + deckLabelWorldWidth.ToString("F2"));
				}
			}

			int targetSlots = shop != null && shop.deckSize != null ? ShopSelfPickService.StarterDeckTargetSlots(shop.deckSize.value) : -1;
			int occupying = shop != null && shop.playerDeckRef != null ? CountOccupying(shop.playerDeckRef.deck) : -1;
			Check(problems, occupying == targetSlots, "occupying " + occupying + " != target " + targetSlots + " (ZOMBIE -1)");
			Check(problems, shop != null && shop.deckSize != null && occupying == shop.deckSize.value - 1, "ZOMBIE fill not deckSize - 1");

			IReadOnlyList<GameObject> emptySlots = ux != null ? ux.SpawnedEmptySlots : null;
			Vector3 slot0Pos = ux != null ? ux.GetSelfPickSlotWorldPosition(ShopSelfPickTrack.Deck) : Vector3.zero;
			Check(problems, emptySlots != null && emptySlots.Count > 0 && emptySlots[0] != null
				&& emptySlots[0].activeInHierarchy, "slot-0 empty frame missing/inactive");
			if (emptySlots != null && emptySlots.Count > 0 && emptySlots[0] != null && ux != null)
			{
				Vector2 a = new Vector2(emptySlots[0].transform.position.x, emptySlots[0].transform.position.y);
				Vector2 b = new Vector2(slot0Pos.x, slot0Pos.y);
				Check(problems, Vector2.Distance(a, b) <= 0.05f, "slot-0 empty frame XY offset");
			}
			Vector3 slot1Pos = ux != null ? (Vector3)OuterLoopPlayReflection.Call(ux, "GetPlayerDeckSlotPosition", 1) : Vector3.zero;
			if (ux != null && ux.SpawnedPlayerCards != null && ux.SpawnedPlayerCards.Count > 0)
			{
				Vector2 firstCard = new Vector2(ux.SpawnedPlayerCards[0].transform.position.x, ux.SpawnedPlayerCards[0].transform.position.y);
				Vector2 slot1 = new Vector2(slot1Pos.x, slot1Pos.y);
				Check(problems, Vector2.Distance(firstCard, slot1) <= 0.06f, "first physical card not starting at slot 1");
			}

			Check(problems, ShopSelfPickService.IsBuyOrRerollBlocked, "IsBuyOrRerollBlocked false");
			if (shop != null && shop.purse != null)
			{
				shop.purse.value = Mathf.Max(shop.purse.value, 50);
				ux?.RefreshSelfPickSlotUI();
				yield return null;

				int deckBefore = shop.playerDeckRef != null ? shop.playerDeckRef.deck.Count : -1;
				int purseBefore = shop.purse.value;
				shop.BuyFunc(0);
				Check(problems, (shop.playerDeckRef != null ? shop.playerDeckRef.deck.Count : -2) == deckBefore,
					"BuyFunc changed deck count while locked");
				Check(problems, shop.purse.value == purseBefore, "BuyFunc changed purse while locked");

				string shelfBefore = JoinIds(ShelfTypeIds());
				int freeBefore = shop.FreeRerollsLeft;
				int paidBefore = shop.PaidRerollsThisVisit;
				shop.Reroll();
				Check(problems, JoinIds(ShelfTypeIds()) == shelfBefore, "Reroll changed shelf while locked");
				Check(problems, shop.FreeRerollsLeft == freeBefore && shop.PaidRerollsThisVisit == paidBefore,
					"Reroll consumed reroll counter while locked");
				Check(problems, shop.purse.value == purseBefore, "Reroll changed purse while locked");

				bool anyPriceDisabled = false;
				if (ux.SpawnedShopCards != null)
				{
					for (int i = 0; i < ux.SpawnedShopCards.Count; i++)
					{
						ShopCardView view = ux.SpawnedShopCards[i] != null ? ux.SpawnedShopCards[i].GetComponent<ShopCardView>() : null;
						if (view == null) continue;
						PhysButton priceBtn = OuterLoopPlayReflection.GetField<PhysButton>(view, "_priceButton");
						if (priceBtn != null && priceBtn.IsDisabled) anyPriceDisabled = true;
					}
				}
				Check(problems, anyPriceDisabled || ux.SpawnedShopCards == null || ux.SpawnedShopCards.Count == 0,
					"no shelf price button disabled");
				PhysButton rerollBtn = ShopSectionPanels.Instance != null
					? OuterLoopPlayReflection.GetField<PhysButton>(ShopSectionPanels.Instance, "_rerollButton") : null;
				if (rerollBtn != null) Check(problems, rerollBtn.IsDisabled, "reroll button not disabled");

				int zombieIndex = -1;
				GameObject zombiePhys = null;
				if (shop.playerDeckRef != null)
				{
					for (int i = 0; i < shop.playerDeckRef.deck.Count; i++)
					{
						CardScript cs = ScriptOf(shop.playerDeckRef.deck[i]);
						if (cs != null && cs.occupiesDeckSlot)
						{
							zombieIndex = i;
							if (ux.SpawnedPlayerCards != null)
							{
								for (int j = 0; j < ux.SpawnedPlayerCards.Count; j++)
								{
									CardScript pcs = ScriptOf(ux.SpawnedPlayerCards[j]);
									if (pcs != null && pcs.cardTypeID == cs.cardTypeID)
									{
										zombiePhys = ux.SpawnedPlayerCards[j];
										break;
									}
								}
							}
							break;
						}
					}
				}
				Check(problems, zombieIndex >= 0, "no occuping card to sell");
				if (zombieIndex >= 0)
				{
					CardScript sellScript = ScriptOf(shop.playerDeckRef.deck[zombieIndex]);
					int expectedRefund = sellScript != null ? shop.GetCardPrice(sellScript) / 2 : 0;
					int purseBeforeSell = shop.purse.value;
					shop.SellFunc(zombieIndex, zombiePhys);
					Check(problems, shop.purse.value == purseBeforeSell + expectedRefund, "sell ZOMBIE refund mismatch");
					int afterOccupying = CountOccupying(shop.playerDeckRef != null ? shop.playerDeckRef.deck : null);
					Check(problems, afterOccupying == occupying - 1, "ZOMBIE count did not drop by 1 after sell");
					yield return OuterLoopProbeKit.Sleep(0.35f);
					Check(problems, ShopSelfPickService.IsSlotPending(ShopSelfPickTrack.Deck)
						&& TrackVisualActive(ShopSelfPickTrack.Deck), "sell broke slot-0 reservation");
				}
			}
			PhysButton leave = OuterLoopProbeKit.LeaveButton();
			Check(problems, leave != null && !leave.IsDisabled, "Leave shop button missing/disabled");
			FinishRow("OSP-1", problems, "G5 PendingU slot-0 reservation, ZOMBIE -1, buy/reroll lock, sell allowed");
		}

		// ------------------------------------------------------------------ OSP-2

		private IEnumerator OSP2_PickerFiltersShadowsCancel()
		{
			var problems = new List<string>();
			bool seeded = OuterLoopPlayFixtures.Seed(OuterLoopPreset.SelfPickG5_PendingU, 102, true);
			Check(problems, seeded, "seed G5 preset returned false");
			yield return OuterLoopProbeKit.Sleep(0.3f);

			yield return OpenPickerViaButton(ShopSelfPickTrack.Deck, 2f);
			PauseMenu pm = Pause;
			CompendiumPage page = pm != null ? pm.CompendiumPage : null;
			Check(problems, pm != null && pm.IsSelfPickCompendiumOpen, "self-pick compendium not open");
			Check(problems, page != null && page.IsOpen && page.IsSelfPickMode, "page not in self-pick mode");
			Check(problems, ShopInputGate.Blocked, "ShopInputGate not blocked while picker open");
			if (page == null)
			{
				FinishRow("OSP-2", problems, "page missing");
				yield break;
			}
			// Complete the staggered reveal synchronously so TriggerClick routing is live.
			if (page.IsRevealing) page.AdvanceRevealForTests(100000f);
			yield return null;

			Check(problems, page.SelfPickShowTagFilters, "Deck picker should show tag filters");
			Check(problems, page.SelfPickHeaderText == "选择 1 张被动加入卡组", "header mismatch: " + page.SelfPickHeaderText);
			GameObject overlay = OuterLoopPlayReflection.GetField<GameObject>(pm, "_overlay");
			Check(problems, overlay == null || !overlay.activeSelf, "pause overlay visible in self-pick mode");

			bool anyLocked = false;
			bool allCandidates = true;
			for (int i = 0; i < page.Views.Count; i++)
			{
				CompendiumCardView v = page.Views[i];
				if (v == null || v.Entry == null) continue;
				CardScript cs = v.Entry.Card;
				if (cs == null || !ShopSelfPickService.IsDeckCandidate(cs, false) || cs.IsUtilityPassive) allCandidates = false;
				if (!v.Entry.IsUnlocked) anyLocked = true;
			}
			Check(problems, allCandidates, "view contains non-A-U or utility passive candidate");
			Check(problems, anyLocked, "expected locked shadow entries for sparse-owned preset (found none)");

			CompendiumCardView lockedView = null;
			CompendiumCardView ownedView = null;
			for (int i = 0; i < page.Views.Count; i++)
			{
				CompendiumCardView v = page.Views[i];
				if (v == null || v.Entry == null) continue;
				if (!v.Entry.IsUnlocked && lockedView == null) lockedView = v;
				if (v.Entry.IsUnlocked && ownedView == null) ownedView = v;
			}
			if (lockedView != null)
			{
				lockedView.TriggerClick();
				page.CompleteFocusTweensForTests();
				yield return null;
				Check(problems, page.SelfPickSelectButton == null || !page.SelfPickSelectButton.gameObject.activeInHierarchy,
					"locked shadow click showed confirm button");
				Check(problems, pm.IsSelfPickCompendiumOpen && ShopSelfPickService.IsSlotPending(ShopSelfPickTrack.Deck),
					"locked shadow click closed picker or completed slot");
			}

			// Tag filter round trip via public FilterTags/FilterButtons; button labels must not be rarity stars.
			bool noRarityFilterLabel = true;
			for (int i = 0; i < page.FilterButtons.Count; i++)
			{
				string txt = page.FilterButtons[i] != null ? page.FilterButtons[i].LabelText : "";
				if (txt.Contains("✦✦") || txt.Contains("✦✦✦")) noRarityFilterLabel = false;
			}
			Check(problems, noRarityFilterLabel, "rarity star filter label found");

			EnumStorage.Tag chosenTag = EnumStorage.Tag.None;
			for (int i = 0; page.FilterTags != null && i < page.FilterTags.Count; i++)
			{
				EnumStorage.Tag t = page.FilterTags[i];
				if (t == EnumStorage.Tag.None) continue;
				int hits = 0;
				for (int j = 0; j < page.Views.Count; j++)
				{
					if (page.Views[j] != null && page.Views[j].Entry != null && page.Views[j].Entry.HasTag(t)) hits++;
				}
				if (hits > 0 && hits < page.Views.Count) { chosenTag = t; break; }
			}
			Check(problems, chosenTag != EnumStorage.Tag.None, "no selective tag filter available");
			if (chosenTag != EnumStorage.Tag.None)
			{
				page.SelectFilter(chosenTag);
				yield return null;
				int visibleCount = 0;
				bool visibleAllTagged = true;
				for (int j = 0; j < page.Views.Count; j++)
				{
					CompendiumCardView v = page.Views[j];
					if (v == null || !v.gameObject.activeSelf) continue;
					visibleCount++;
					if (v.Entry == null || !v.Entry.HasTag(chosenTag)) visibleAllTagged = false;
				}
				Check(problems, visibleCount > 0 && visibleCount < page.Views.Count && visibleAllTagged,
					"tag filter active subset mismatch");
				page.SelectFilter(EnumStorage.Tag.None);
				yield return null;
				int resetVisible = 0;
				for (int j = 0; j < page.Views.Count; j++)
					if (page.Views[j] != null && page.Views[j].gameObject.activeSelf) resetVisible++;
				Check(problems, resetVisible == page.Views.Count, "tag filter reset did not restore all views");
			}

			if (ownedView != null)
			{
				FocusView(page, ownedView);
				yield return null;
				yield return null;
				CompendiumWorldButton selBtn = page.SelfPickSelectButton;
				Check(problems, selBtn != null && selBtn.gameObject.activeInHierarchy, "select button not active on owned focus");
				if (selBtn != null)
					Check(problems, selBtn.LabelText == "选择", "select button label != 选择: " + selBtn.LabelText);

				Camera worldCam = page.WorldCamera;
				Vector2 tooltipScreen;
				bool tooltipVisible = CardTagTooltip.TryGetPinnedPanelScreenCenter(out tooltipScreen);
				Check(problems, tooltipVisible, "pinned tooltip screen center unavailable after focus");
				if (tooltipVisible && worldCam != null)
				{
					Vector3 focusScreen = worldCam.WorldToScreenPoint(page.FocusTargetWorldPosition);
					Vector3 btnScreen = worldCam.WorldToScreenPoint(selBtn.transform.position);
					Check(problems, IsOppositeSideOfTooltip(focusScreen.x, btnScreen.x, tooltipScreen.x),
						"select button not on opposite screen side of tooltip (focus=" + focusScreen.x
						+ " btn=" + btnScreen.x + " tip=" + tooltipScreen.x + ")");
				}
			}

			// Unfocused HandleBack alone should not close picker; unfocus first, then CloseCompendium.
			page.HandleBack();
			yield return null;
			Check(problems, !page.IsPreviewOpen && pm.IsSelfPickCompendiumOpen, "unfocus via HandleBack closed picker unexpectedly");
			pm.CloseCompendium();
			yield return null;
			yield return null;
			Check(problems, !pm.IsSelfPickCompendiumOpen && !(page != null && page.IsOpen), "picker did not close on cancel");
			Check(problems, !ShopInputGate.Blocked, "ShopInputGate stayed blocked after cancel");
			Check(problems, ShopSelfPickService.IsSlotPending(ShopSelfPickTrack.Deck)
				&& ShopSelfPickService.IsBuyOrRerollBlocked, "cancel completed or unlocked Pending track");

			// Re-open once to verify clean re-entry and CloseCompendium pairing.
			yield return OpenPickerViaButton(ShopSelfPickTrack.Deck, 2f);
			Check(problems, pm.IsSelfPickCompendiumOpen, "re-open failed after cancel");
			pm.CloseCompendium();
			yield return null;
			yield return null;
			Check(problems, !pm.IsSelfPickCompendiumOpen && !ShopInputGate.Blocked, "re-open close leaked state/gate");
			FinishRow("OSP-2", problems, "G5 picker pool, hidden-rarity filters, locked shadows, tooltip-opposite select, cancel");
		}

		// ------------------------------------------------------------------ OSP-3

		private IEnumerator OSP3_ConfirmFlightLandingSellBuy()
		{
			var problems = new List<string>();
			bool seeded = OuterLoopPlayFixtures.Seed(OuterLoopPreset.SelfPickG5_PendingU, 103, true);
			Check(problems, seeded, "seed G5 preset returned false");
			yield return OuterLoopProbeKit.Sleep(0.3f);

			List<string> candidates = OwnedCandidateIdsSorted(ShopSelfPickTrack.Deck, false);
			string pickId = candidates.Count > 0 ? candidates[0] : "";
			Check(problems, !string.IsNullOrEmpty(pickId), "no owned A-U candidate");

			yield return OpenPickerViaButton(ShopSelfPickTrack.Deck, 2f);
			CompendiumPage page = Pause != null ? Pause.CompendiumPage : null;
			CompendiumCardView view = FindView(page, pickId);
			Check(problems, view != null && view.Entry.IsUnlocked, "chosen owned candidate view missing/locked");
			if (page == null || view == null)
			{
				FinishRow("OSP-3", problems, "cannot focus candidate");
				yield break;
			}
			FocusView(page, view);
			yield return null;
			CompendiumWorldButton selBtn = page.SelfPickSelectButton;
			Check(problems, selBtn != null && selBtn.gameObject.activeInHierarchy, "select button not active");

			// Use the button hit-area seam (world position of the 选择 button) for the confirm action.
			bool clicked = false;
			try
			{
				if (selBtn != null)
				{
					OuterLoopPlayReflection.Call(page, "TrySelfPickSelectButtonClick", (Vector2)selBtn.transform.position);
					clicked = true;
				}
			}
			catch (Exception e)
			{
				problems.Add("TrySelfPickSelectButtonClick threw " + e.GetType().Name + ": " + e.Message);
			}

			Check(problems, clicked && ShopSelfPickService.GetState(ShopSelfPickTrack.Deck) == ShopSelfPickTrackState.Completed,
				"Deck not Completed immediately after confirm");
			Check(problems, Pause != null && !Pause.IsSelfPickCompendiumOpen, "picker still open right after confirm");
			Check(problems, !ShopSelfPickService.IsBuyOrRerollBlocked, "buy/reroll lock not lifted right after confirm");

			// Frame-by-frame trajectory sampling until flight ends and card lands.
			ShopUXManager ux = UX;
			Vector3 targetPos = ux != null ? ux.GetSelfPickSlotWorldPosition(ShopSelfPickTrack.Deck) : Vector3.zero;
			Vector3 targetScale = ux != null ? ux.GetSelfPickNormalCardScale(ShopSelfPickTrack.Deck) : Vector3.one;
			var distances = new List<float>();
			float elapsed = 0f;
			bool sawFlying = false;
			while (elapsed < 3f)
			{
				GameObject flying = TrackFlyingCard();
				if (flying != null)
				{
					sawFlying = true;
					Vector3 d = flying.transform.position - targetPos;
					if (float.IsNaN(d.x) || float.IsNaN(d.y) || float.IsNaN(flying.transform.localScale.x))
						problems.Add("NaN flight transform at t=" + elapsed.ToString("0.00"));
					distances.Add(d.magnitude);
				}
				else if (sawFlying || distances.Count > 0 || elapsed > 0.2f)
				{
					break;
				}
				elapsed += Time.unscaledDeltaTime > 0f ? Time.unscaledDeltaTime : 0.016f;
				yield return null;
			}
			Check(problems, sawFlying && distances.Count >= 2, "flight visual never observed or too few samples (" + distances.Count + ")");
			yield return WaitLanding(ShopSelfPickTrack.Deck, pickId, 3f);
			GameObject landedProbe = FindPhysicalAtSlot(ShopSelfPickTrack.Deck, pickId, targetPos, out _);
			if (landedProbe != null)
				distances.Add(Vector3.Distance(landedProbe.transform.position, targetPos));
			Check(problems, FlightConvergesWithoutSnap(distances, 0.85f),
				"trajectory not converging without snap (samples=" + distances.Count + ")");

			GameObject landed = FindPhysicalAtSlot(ShopSelfPickTrack.Deck, pickId, targetPos, out int physCount);
			Check(problems, TrackFlyingCard() == null, "_selfPickFlyingCard still present after landing");
			Check(problems, DeckCountOf(pickId) == 1, "deck cardTypeID count != 1 for " + pickId);
			Check(problems, physCount == 1, "physical matching card count != 1 (" + physCount + ")");
			Check(problems, landed != null && Vector3.Distance(landed.transform.position, targetPos) <= 0.05f, "landed position not within 0.05 of slot 0");
			if (landed != null)
			{
				Vector3 ls = landed.transform.localScale;
				Check(problems, Mathf.Abs(ls.x - targetScale.x) <= targetScale.x * 0.02f + 0.001f, "landed scale not within 2%");
			}
			Check(problems, ShopSelfPickService.GetState(ShopSelfPickTrack.Deck) == ShopSelfPickTrackState.Completed
				&& !ShopSelfPickService.IsSlotPending(ShopSelfPickTrack.Deck), "Deck state not Completed/stable");
			yield return OuterLoopProbeKit.Sleep(0.3f);
			Check(problems, !TrackVisualActive(ShopSelfPickTrack.Deck), "Deck star/button still active after Completed");

			// Sell the self-picked card via real SellFunc path: state stays Completed and 自选 stays hidden.
			if (Shop != null && Shop.playerDeckRef != null && Shop.purse != null)
			{
				int idx = -1;
				GameObject physGo = null;
				for (int i = 0; i < Shop.playerDeckRef.deck.Count; i++)
				{
					CardScript cs = ScriptOf(Shop.playerDeckRef.deck[i]);
					if (cs != null && cs.cardTypeID == pickId) { idx = i; break; }
				}
				if (ux.SpawnedPlayerCards != null)
				{
					for (int i = 0; i < ux.SpawnedPlayerCards.Count; i++)
					{
						CardScript cs = ScriptOf(ux.SpawnedPlayerCards[i]);
						if (cs != null && cs.cardTypeID == pickId) { physGo = ux.SpawnedPlayerCards[i]; break; }
					}
				}
				Check(problems, idx >= 0, "self-picked card index not found for sell");
				if (idx >= 0)
				{
					CardScript sellScript = ScriptOf(Shop.playerDeckRef.deck[idx]);
					int expectedRefund = sellScript != null ? Shop.GetCardPrice(sellScript) / 2 : 0;
					int purseBefore = Shop.purse.value;
					Shop.SellFunc(idx, physGo);
					Check(problems, Shop.purse.value == purseBefore + expectedRefund && expectedRefund > 0,
						"sell refund mismatch (got " + (Shop.purse.value - purseBefore) + " expected " + expectedRefund + ")");
					Check(problems, DeckCountOf(pickId) == 0, "self-picked card not removed from deck by sell");
					Check(problems, ShopSelfPickService.GetState(ShopSelfPickTrack.Deck) == ShopSelfPickTrackState.Completed,
						"sell regressed self-pick state from Completed");
					yield return OuterLoopProbeKit.Sleep(0.3f);
					Check(problems, !TrackVisualActive(ShopSelfPickTrack.Deck), "Deck self-pick UI reappeared after sell");
				}

				// Positive lock-lift control: buy an affordable creature card from the shelf.
				Shop.purse.value = Mathf.Max(Shop.purse.value, 50);
				int boughtIdx = -1;
				for (int i = 0; i < Shop.currentShopItemDeckRef.deck.Count; i++)
				{
					GameObject prefab = Shop.currentShopItemDeckRef.deck[i];
					CardScript cs = prefab != null ? prefab.GetComponent<CardScript>() : null;
					if (cs != null && !cs.isPassive && !cs.IsUtilityPassive && cs.occupiesDeckSlot
						&& Shop.GetCardPrice(cs) <= Shop.purse.value)
					{
						boughtIdx = i;
						break;
					}
				}
				if (boughtIdx < 0 && Shop.currentShopItemDeckRef.deck.Count > 0) boughtIdx = 0;
				if (boughtIdx >= 0)
				{
					int deckBefore = Shop.playerDeckRef.deck.Count;
					int purseBefore = Shop.purse.value;
					int price = Shop.GetCardPrice(Shop.currentShopItemDeckRef.deck[boughtIdx].GetComponent<CardScript>());
					Shop.BuyFunc(boughtIdx);
					Check(problems, Shop.playerDeckRef.deck.Count == deckBefore + 1 && Shop.purse.value < purseBefore
						&& price <= purseBefore, "positive buy control failed after self-pick completion");
				}
			}
			FinishRow("OSP-3", problems, "confirm -> flight converge -> slot-0 landing -> sellable & buy unlocked");
		}

		// ------------------------------------------------------------------ OSP-4

		private IEnumerator OSP4_UpgradeOnlyPending()
		{
			var problems = new List<string>();
			bool seeded = OuterLoopPlayFixtures.Seed(OuterLoopPreset.SelfPickG7_UpgradeOnlyPending, 104, true);
			Check(problems, seeded, "seed G7 UpgradeOnly preset returned false");
			yield return OuterLoopProbeKit.Sleep(0.45f);

			ShopManager shop = Shop;
			ShopUXManager ux = UX;
			Check(problems, !ShopSettleMode.Active, "ShopSettleMode.Active should be false");
			Check(problems, ShopSelfPickService.GetState(ShopSelfPickTrack.Deck) == ShopSelfPickTrackState.Completed, "Deck not pre-Completed");
			Check(problems, ShopSelfPickService.GetState(ShopSelfPickTrack.Upgrade) == ShopSelfPickTrackState.Pending, "Upgrade not Pending");
			Check(problems, !TrackVisualActive(ShopSelfPickTrack.Deck), "Deck star/button still visible when Completed");
			Check(problems, TrackVisualActive(ShopSelfPickTrack.Upgrade), "Upgrade star/button missing when Pending");
			TextMeshPro upStar = TrackStar(ShopSelfPickTrack.Upgrade);
			Check(problems, upStar != null && upStar.text == "✦✦" && upStar.gameObject.activeInHierarchy, "Upgrade star != ✦✦");
			Check(problems, ShopSelfPickService.IsBuyOrRerollBlocked, "Upgrade Pending should lock buy/reroll");

			int slotOccBefore = shop != null && shop.playerDeckRef != null ? CountOccupying(shop.playerDeckRef.deck) : -1;

			yield return OpenPickerViaButton(ShopSelfPickTrack.Upgrade, 2f);
			CompendiumPage page = Pause != null ? Pause.CompendiumPage : null;
			Check(problems, Pause != null && Pause.IsSelfPickCompendiumOpen, "Upgrade picker not open");
			if (page == null)
			{
				FinishRow("OSP-4", problems, "page missing");
				yield break;
			}
			if (page.IsRevealing) page.AdvanceRevealForTests(100000f);
			yield return null;
			Check(problems, !page.SelfPickShowTagFilters, "Upgrade picker should hide tag filters");
			Check(problems, page.SelfPickHeaderText == "选择 1 张商店被动", "Upgrade header mismatch: " + page.SelfPickHeaderText);
			int activeFilterButtons = 0;
			for (int i = 0; i < page.FilterButtons.Count; i++)
				if (page.FilterButtons[i] != null && page.FilterButtons[i].gameObject.activeInHierarchy) activeFilterButtons++;
			Check(problems, activeFilterButtons == 0, "Upgrade picker shows active filter buttons (" + activeFilterButtons + ")");

			bool allUpgradeCandidates = true;
			int unlockedCount = 0;
			CompendiumCardView firstLocked = null;
			for (int i = 0; i < page.Views.Count; i++)
			{
				CompendiumCardView v = page.Views[i];
				if (v == null || v.Entry == null) continue;
				CardScript cs = v.Entry.Card;
				if (cs == null || !ShopSelfPickService.IsUpgradeCandidate(cs)) allUpgradeCandidates = false;
				if (v.Entry.IsUnlocked) unlockedCount++;
				else if (firstLocked == null) firstLocked = v;
			}
			Check(problems, allUpgradeCandidates && unlockedCount > 0, "Upgrade candidate pool mismatch");
			if (firstLocked != null)
			{
				FocusView(page, firstLocked);
				yield return null;
				Check(problems, page.SelfPickSelectButton == null || !page.SelfPickSelectButton.gameObject.activeInHierarchy,
					"locked Upgrade shadow click showed confirm button");
			}

			List<string> ownedUpgradeIds = OwnedCandidateIdsSorted(ShopSelfPickTrack.Upgrade, false);
			string pickId = ownedUpgradeIds.Count > 0 ? ownedUpgradeIds[0] : "";
			Check(problems, !string.IsNullOrEmpty(pickId), "no owned B-U candidate");
			CompendiumCardView ownedView = FindView(page, pickId);
			Check(problems, ownedView != null && ownedView.Entry.IsUnlocked, "owned B-U view missing/locked");
			if (ownedView != null)
			{
				FocusView(page, ownedView);
				yield return null;
				ClickSelectButton(page);
			}

			yield return WaitLanding(ShopSelfPickTrack.Upgrade, pickId, 3.5f);
			Check(problems, TrackFlyingCard() == null, "Upgrade flying card still present after wait");
			Check(problems, ShopSelfPickService.GetState(ShopSelfPickTrack.Upgrade) == ShopSelfPickTrackState.Completed,
				"Upgrade not Completed after landing");
			Vector3 upSlot0 = ux != null ? ux.GetSelfPickSlotWorldPosition(ShopSelfPickTrack.Upgrade) : Vector3.zero;
			Vector3 upScale = ux != null ? ux.GetSelfPickNormalCardScale(ShopSelfPickTrack.Upgrade) : Vector3.one;
			GameObject landedUp = FindPhysicalAtSlot(ShopSelfPickTrack.Upgrade, pickId, upSlot0, out int upPhysCount);
			Check(problems, landedUp != null && upPhysCount == 1, "Upgrade physical card not at utility slot 0");
			if (landedUp != null)
			{
				CardScript landedCs = ScriptOf(landedUp);
				// Physical prefab used by UX is shop pool entry: read cardTypeID on spawned view if different instance.
				if (landedCs != null && landedCs.cardTypeID != pickId)
					problems.Add("landed utility cardTypeID mismatch: " + landedCs.cardTypeID + " != " + pickId);
				if (ux.SpawnedUtilityCards != null && ux.SpawnedUtilityCards.Count > 0 && landedUp != ux.SpawnedUtilityCards[0])
				{
					// The picked card must sit at visual slot 0 even if spawned list orders differently; position check above already enforces slot 0.
				}
				landedCs = null;
				Vector3 s = landedUp.transform.localScale;
				Check(problems, Mathf.Abs(s.x - upScale.x) <= upScale.x * 0.02f + 0.001f, "landed utility scale mismatch");
			}
			Check(problems, slotOccBefore >= 0 && shop != null && CountOccupying(shop.playerDeckRef.deck) == slotOccBefore,
				"Upgrade self-pick changed player deck slot occupancy");
			if (landedUp != null)
			{
				CardScript c = landedUp.GetComponent<CardPhysObjScript>() != null
					? landedUp.GetComponent<CardPhysObjScript>().cardImRepresenting : null;
				if (c != null) Check(problems, !c.occupiesDeckSlot, "landed utility card occupiesDeckSlot true");
			}
			yield return OuterLoopProbeKit.Sleep(0.3f);
			Check(problems, !TrackVisualActive(ShopSelfPickTrack.Deck) && !TrackVisualActive(ShopSelfPickTrack.Upgrade),
				"self-pick stars/buttons still visible after both tracks Completed");
			Check(problems, !ShopSelfPickService.IsBuyOrRerollBlocked, "buy/reroll still locked after Upgrade Completed");
			FinishRow("OSP-4", problems, "G7 Upgrade-only Pending -> B-U grid no filters -> utility slot-0 landing");
		}

		// ------------------------------------------------------------------ OSP-5

		private IEnumerator OSP5_BothPendingEscAndPartialLocks()
		{
			var problems = new List<string>();
			bool seeded = OuterLoopPlayFixtures.Seed(OuterLoopPreset.SelfPickG7_BothPending, 105, true);
			Check(problems, seeded, "seed G7 BothPending returned false");
			yield return OuterLoopProbeKit.Sleep(0.4f);

			ShopManager shop = Shop;
			Check(problems, ShopSelfPickService.GetState(ShopSelfPickTrack.Deck) == ShopSelfPickTrackState.Pending
				&& ShopSelfPickService.GetState(ShopSelfPickTrack.Upgrade) == ShopSelfPickTrackState.Pending, "both tracks not Pending");
			Check(problems, TrackVisualActive(ShopSelfPickTrack.Deck) && TrackVisualActive(ShopSelfPickTrack.Upgrade),
				"both stars/buttons not visible");
			Check(problems, ShopSelfPickService.IsBuyOrRerollBlocked, "buy/reroll not locked");

			List<string> deckIds = OwnedCandidateIdsSorted(ShopSelfPickTrack.Deck, false);
			string deckPick = deckIds.Count > 0 ? deckIds[0] : "";
			yield return OpenPickerViaButton(ShopSelfPickTrack.Deck, 2f);
			CompendiumPage page = Pause != null ? Pause.CompendiumPage : null;
			if (page != null && page.IsRevealing) page.AdvanceRevealForTests(100000f);
			CompendiumCardView dv = FindView(page, deckPick);
			if (dv != null) FocusView(page, dv);
			yield return null;
			ClickSelectButton(page);
			yield return WaitLanding(ShopSelfPickTrack.Deck, deckPick, 3.5f);
			yield return OuterLoopProbeKit.Sleep(0.35f);

			Check(problems, ShopSelfPickService.GetState(ShopSelfPickTrack.Deck) == ShopSelfPickTrackState.Completed,
				"Deck not Completed after first pick");
			Check(problems, !TrackVisualActive(ShopSelfPickTrack.Deck), "Deck UI still active after Deck Completed");
			Check(problems, ShopSelfPickService.GetState(ShopSelfPickTrack.Upgrade) == ShopSelfPickTrackState.Pending,
				"Upgrade lost Pending after Deck pick");
			Check(problems, TrackVisualActive(ShopSelfPickTrack.Upgrade), "Upgrade star/button disappeared with Deck still Completed");
			Check(problems, ShopSelfPickService.IsBuyOrRerollBlocked, "partial completion lifted buy/reroll lock");

			if (shop != null && shop.purse != null)
			{
				shop.purse.value = Mathf.Max(shop.purse.value, 50);
				int purseBefore = shop.purse.value;
				shop.Reroll();
				Check(problems, shop.purse.value == purseBefore, "Reroll charged purse during partial lock");
			}

			// Two-stage ESC on Upgrade picker: first unfocuses, second closes without opening pause menu.
			yield return OpenPickerViaButton(ShopSelfPickTrack.Upgrade, 2f);
			page = Pause != null ? Pause.CompendiumPage : null;
			if (page != null && page.IsRevealing) page.AdvanceRevealForTests(100000f);
			List<string> upIds = OwnedCandidateIdsSorted(ShopSelfPickTrack.Upgrade, false);
			CompendiumCardView uv = upIds.Count > 0 ? FindView(page, upIds[0]) : null;
			if (uv != null) FocusView(page, uv);
			yield return null;
			Check(problems, page != null && page.IsPreviewOpen, "Upgrade card focus preview not open before ESC 1");
			PauseMenu pm = Pause;
			if (pm != null) pm.HandleBack();
			yield return null;
			Check(problems, page != null && !page.IsPreviewOpen && pm != null && pm.IsSelfPickCompendiumOpen,
				"ESC 1 did not unfocus while keeping picker open");
			Check(problems, !GamePause.IsOpen, "pause menu opened on ESC 1");
			if (pm != null) pm.HandleBack();
			yield return null;
			yield return null;
			Check(problems, pm != null && !pm.IsSelfPickCompendiumOpen && !(page != null && page.IsOpen),
				"ESC 2 did not close picker");
			Check(problems, !GamePause.IsOpen && !GamePause.GameplayBlocked, "pause menu opened on ESC 2 or GamePause blocked");
			Check(problems, !ShopInputGate.Blocked, "ShopInputGate still blocked after ESC 2");
			Check(problems, ShopSelfPickService.IsSlotPending(ShopSelfPickTrack.Upgrade), "ESC close changed Upgrade Pending");

			// Complete Upgrade on second pass to prove clean recovery.
			yield return OpenPickerViaButton(ShopSelfPickTrack.Upgrade, 2f);
			page = Pause != null ? Pause.CompendiumPage : null;
			if (page != null && page.IsRevealing) page.AdvanceRevealForTests(100000f);
			CompendiumCardView uv2 = upIds.Count > 0 ? FindView(page, upIds[0]) : null;
			if (uv2 != null) FocusView(page, uv2);
			yield return null;
			ClickSelectButton(page);
			yield return WaitLanding(ShopSelfPickTrack.Upgrade, upIds.Count > 0 ? upIds[0] : "", 3.5f);
			yield return OuterLoopProbeKit.Sleep(0.35f);
			Check(problems, ShopSelfPickService.GetState(ShopSelfPickTrack.Upgrade) == ShopSelfPickTrackState.Completed
				&& !ShopSelfPickService.IsBuyOrRerollBlocked, "Upgrade completion after ESC recovery failed");
			Check(problems, !TrackVisualActive(ShopSelfPickTrack.Deck) && !TrackVisualActive(ShopSelfPickTrack.Upgrade),
				"stars/buttons visible after both Completed");
			FinishRow("OSP-5", problems, "BothPending partial lock, two-stage ESC (no pause menu), gate release, recovery");
		}

		// ------------------------------------------------------------------ OSP-6

		private IEnumerator OSP6_G9RangeAndSparseOwned()
		{
			var problems = new List<string>();
			bool seeded = OuterLoopPlayFixtures.Seed(OuterLoopPreset.SelfPickG9_UR_SparseOwned, 106, true);
			Check(problems, seeded, "seed G9 UR preset returned false");
			yield return OuterLoopProbeKit.Sleep(0.35f);

			Check(problems, ShopSelfPickService.DeckIncludesRare, "DeckIncludesRare false on G9 preset");
			Check(problems, ShopSelfPickService.StarTextFor(ShopSelfPickTrack.Deck) == "✦✦✦", "StarTextFor(Deck) != ✦✦✦");
			TextMeshPro star = TrackStar(ShopSelfPickTrack.Deck);
			Check(problems, star != null && star.text == "✦✦✦" && star.gameObject.activeInHierarchy, "Deck star visual != active ✦✦✦");

			yield return OpenPickerViaButton(ShopSelfPickTrack.Deck, 2f);
			CompendiumPage page = Pause != null ? Pause.CompendiumPage : null;
			Check(problems, Pause != null && Pause.IsSelfPickCompendiumOpen && page != null, "G9 Deck picker not open");
			if (page == null)
			{
				FinishRow("OSP-6", problems, "page missing");
				yield break;
			}
			if (page.IsRevealing) page.AdvanceRevealForTests(100000f);
			yield return null;
			Check(problems, page.SelfPickShowTagFilters, "G9 Deck picker should show tag filters");

			bool hasRare = false, hasUncommon = false, hasLocked = false, everyCandidate = true;
			for (int i = 0; i < page.Views.Count; i++)
			{
				CompendiumCardView v = page.Views[i];
				if (v == null || v.Entry == null) continue;
				CardScript cs = v.Entry.Card;
				if (cs == null || !ShopSelfPickService.IsDeckCandidate(cs, true) || cs.IsUtilityPassive) everyCandidate = false;
				if (cs == null) continue;
				if (cs.rarity == EnumStorage.Rarity.Rare) hasRare = true;
				if (cs.rarity == EnumStorage.Rarity.Uncommon) hasUncommon = true;
				if (!v.Entry.IsUnlocked) hasLocked = true;
			}
			Check(problems, hasRare && hasUncommon, "G9 grid lacks R or U A-class passive (R=" + hasRare + " U=" + hasUncommon + ")");
			Check(problems, everyCandidate, "G9 grid contains card outside U+R A-class passive pool");
			Check(problems, hasLocked, "G9 sparse owned should show at least one locked shadow");

			List<string> rareOwned = new List<string>();
			IList<GameObject> pool = ShopSelfPickService.ResolvePoolPrefabs();
			MetaProgress progress = MetaProgressStore.Current;
			for (int i = 0; pool != null && i < pool.Count; i++)
			{
				CardScript cs = pool[i] != null ? pool[i].GetComponent<CardScript>() : null;
				if (cs == null || string.IsNullOrEmpty(cs.cardTypeID)) continue;
				if (cs.rarity != EnumStorage.Rarity.Rare || !ShopSelfPickService.IsDeckCandidate(cs, true)) continue;
				if (progress != null && progress.owned != null && progress.owned.Contains(cs.cardTypeID)
					&& !rareOwned.Contains(cs.cardTypeID)) rareOwned.Add(cs.cardTypeID);
			}
			rareOwned.Sort(StringComparer.Ordinal);
			string pickId = rareOwned.Count > 0 ? rareOwned[0] : "";
			Check(problems, !string.IsNullOrEmpty(pickId), "no owned Rare candidate in curated G9 preset");
			CompendiumCardView view = FindView(page, pickId);
			if (view != null)
			{
				FocusView(page, view);
				yield return null;
				ClickSelectButton(page);
			}
			yield return WaitLanding(ShopSelfPickTrack.Deck, pickId, 3.5f);
			Vector3 slot0 = UX != null ? UX.GetSelfPickSlotWorldPosition(ShopSelfPickTrack.Deck) : Vector3.zero;
			GameObject landed = FindPhysicalAtSlot(ShopSelfPickTrack.Deck, pickId, slot0, out int physCount);
			Check(problems, DeckCountOf(pickId) == 1 && physCount == 1 && landed != null,
				"Rare pick did not land once at Deck slot 0");
			Check(problems, ShopSelfPickService.GetState(ShopSelfPickTrack.Deck) == ShopSelfPickTrackState.Completed
				&& !ShopSelfPickService.IsBuyOrRerollBlocked, "Deck state/lock after Rare pick mismatch");
			yield return OuterLoopProbeKit.Sleep(0.3f);
			Check(problems, !TrackVisualActive(ShopSelfPickTrack.Deck), "Deck star ✦✦✦ still visible after Completed");
			FinishRow("OSP-6", problems, "G9 U+R range, ✦✦✦ star, sparse owned bright/shadow, Rare slot-0 landing");
		}

		// ------------------------------------------------------------------ OSP-7

		private IEnumerator OSP7_ExpiryAndEmptyPoolFallback()
		{
			var problems = new List<string>();
			// Subcase A1: G5 Deck Pending expires at sessionNum=1 without ZOMBIE refill.
			bool seeded = OuterLoopPlayFixtures.Seed(OuterLoopPreset.SelfPickG5_PendingU, 107, true);
			Check(problems, seeded, "seed G5 for expiry returned false");
			yield return OuterLoopProbeKit.Sleep(0.35f);
			ShopManager shop = Shop;
			PhaseManager phase = FindPhase();
			IntSO sessionSo = phase != null ? phase.sessionNum : (shop != null ? shop.sessionNum : null);
			IntSO phaseSo = phase != null ? phase.sessionNum : null;
			int zombieBefore = shop != null && shop.playerDeckRef != null ? CountOccupying(shop.playerDeckRef.deck) : -1;

			if (sessionSo != null) sessionSo.value = 1;
			if (shop != null && phase != null) shop.ExitShop();
			yield return null;
			if (shop != null) shop.EnterShop();
			yield return OuterLoopProbeKit.Sleep(0.35f);
			Check(problems, ShopSelfPickService.GetState(ShopSelfPickTrack.Deck) == ShopSelfPickTrackState.Expired,
				"Deck Pending did not become Expired at sessionNum=1");
			Check(problems, !TrackVisualActive(ShopSelfPickTrack.Deck), "Expired Deck star/button still visible");
			Check(problems, !ShopSelfPickService.IsBuyOrRerollBlocked, "Expired track still locks buy/reroll");
			int zombieAfterEnter = shop != null && shop.playerDeckRef != null ? CountOccupying(shop.playerDeckRef.deck) : -1;
			Check(problems, zombieAfterEnter == zombieBefore, "EnterShop refilled ZOMBIE after expiry (" + zombieAfterEnter + " vs " + zombieBefore + ")");

			// Direct re-fill seam at session 0 must NOT revive Expired and must not add ZOMBIEs.
			if (sessionSo != null) sessionSo.value = 0;
			if (phaseSo != null) phaseSo.value = 0;
			try
			{
				OuterLoopPlayReflection.Call(shop, "FillStarterDeckAtNewRunStart");
			}
			catch (Exception e)
			{
				problems.Add("FillStarterDeckAtNewRunStart reflection failed: " + e.Message);
			}
			int zombieAfterFill = shop != null && shop.playerDeckRef != null ? CountOccupying(shop.playerDeckRef.deck) : -1;
			Check(problems, zombieAfterFill == zombieBefore, "FillStarterDeckAtNewRunStart added ZOMBIE for Expired track");
			Check(problems, ShopSelfPickService.GetState(ShopSelfPickTrack.Deck) == ShopSelfPickTrackState.Expired,
				"FillStarterDeckAtNewRunStart revived Expired state");
			if (sessionSo != null) sessionSo.value = 1;
			if (phaseSo != null) phaseSo.value = 1;

			// Subcase A2: G7 BothPending expires both tracks past session 0.
			seeded = OuterLoopPlayFixtures.Seed(OuterLoopPreset.SelfPickG7_BothPending, 108, true);
			Check(problems, seeded, "seed G7 BothPending for expiry returned false");
			yield return OuterLoopProbeKit.Sleep(0.25f);
			shop = Shop;
			phase = FindPhase();
			int bothZombieBefore = shop != null && shop.playerDeckRef != null ? CountOccupying(shop.playerDeckRef.deck) : -1;
			if (shop != null && shop.sessionNum != null) shop.sessionNum.value = 1;
			if (phase != null && phase.sessionNum != null) phase.sessionNum.value = 1;
			ShopSelfPickService.EnsureSynced(1);
			uxRefresh();
			yield return null;
			Check(problems, ShopSelfPickService.GetState(ShopSelfPickTrack.Deck) == ShopSelfPickTrackState.Expired
				&& ShopSelfPickService.GetState(ShopSelfPickTrack.Upgrade) == ShopSelfPickTrackState.Expired,
				"BothPending tracks did not both expire at session 1");
			Check(problems, !TrackVisualActive(ShopSelfPickTrack.Deck) && !TrackVisualActive(ShopSelfPickTrack.Upgrade),
				"Expired BothPending visuals still active");
			Check(problems, CountOccupying(shop.playerDeckRef.deck) == bothZombieBefore, "BothPending expiry changed ZOMBIE count");

			// Subcase B: Upgrade Pending with empty owned Upgrade pool is NOT buy/reroll locked.
			seeded = OuterLoopPlayFixtures.SeedSelfPickEmptyOwnedUpgradeFallback(109);
			Check(problems, seeded, "SeedSelfPickEmptyOwnedUpgradeFallback returned false");
			yield return OuterLoopProbeKit.Sleep(0.35f);
			shop = Shop;
			Check(problems, ShopSelfPickService.GetState(ShopSelfPickTrack.Upgrade) == ShopSelfPickTrackState.Pending,
				"fallback seam Upgrade should still be Pending");
			Check(problems, !ShopSelfPickService.HasSelectablePool(ShopSelfPickTrack.Upgrade),
				"fallback seam HasSelectablePool(Upgrade) should be false");
			Check(problems, !ShopSelfPickService.IsBuyOrRerollBlocked,
				"IsBuyOrRerollBlocked true when owned Upgrade pool empty");

			if (shop != null && shop.purse != null)
			{
				shop.purse.value = Mathf.Max(shop.purse.value, 50);
				int purseBefore = shop.purse.value;
				int freeBefore = shop.FreeRerollsLeft;
				int paidBefore = shop.PaidRerollsThisVisit;
				shop.Reroll();
				bool rerolled = shop.FreeRerollsLeft < freeBefore || shop.PaidRerollsThisVisit > paidBefore
					|| shop.purse.value < purseBefore;
				Check(problems, rerolled, "Reroll() did not execute in empty-Upgrade-pool fallback (unlocked expected)");
			}

			// Opening self-pick page on locked-only entries and closing must not trap ShopInputGate.
			yield return OpenPickerViaButton(ShopSelfPickTrack.Upgrade, 2f);
			if (Pause != null && Pause.IsSelfPickCompendiumOpen)
			{
				Pause.CloseCompendium();
				yield return null;
				yield return null;
			}
			Check(problems, Pause != null && !Pause.IsSelfPickCompendiumOpen && !ShopInputGate.Blocked,
				"empty-pool picker open/close leaked ShopInputGate");
			FinishRow("OSP-7", problems, "Expiry past session 0 (no ZOMBIE refill), empty-Upgrade-pool unlock & gate safety");
		}

		private static void uxRefresh()
		{
			UX?.RefreshSelfPickSlotUI();
		}

		// ------------------------------------------------------------------ OSP-8

		private IEnumerator OSP8_SettleGiftsAndCrossRun()
		{
			// Preset 17: G5 U gift + G5 unlock tile; full exit to Session 0 re-seeds Pending from newly obtained unlock.
			var p5 = new List<string>();
			yield return PumpRow("OSP-8.G5", RunGiftPresetScenario(OuterLoopPreset.SelfPickGiftG5_Due, 110, true, p5));
			FinishRow("OSP-8 (G5)", p5, "G5 unlock tile + U passive gift card -> flip grants owned/notice -> Session 0 Pending");

			// Preset 18: G7 Upgrade gift + 点化 tile; gift grants owned not fixedUnlocks; flip-confirm advances cleanly.
			var p7 = new List<string>();
			yield return PumpRow("OSP-8.G7", RunGiftPresetScenario(OuterLoopPreset.SelfPickGiftG7_Due, 111, false, p7));
			FinishRow("OSP-8 (G7)", p7, "G7 点化 tile + B-U passive gift card -> flip grants owned -> confirm advances");

			// Preset 19: G9 自择 U+R tile only, NO self-pick gift card.
			var p9 = new List<string>();
			yield return PumpRow("OSP-8.G9", RunGiftPresetScenario(OuterLoopPreset.SelfPickGiftG9_NoGift, 112, false, p9));
			FinishRow("OSP-8 (G9)", p9, "G9 ✦✦✦ 自择 tile, zero gift cards, PendingGifts=0, spread advance clean");

			// Pool-exhausted G5: gift pre-roll empty, zero gift cards mounted, spread never strands.
			var pe = new List<string>();
			yield return PumpRow("OSP-8.Exhausted", RunExhaustedGiftScenario(pe));
			FinishRow("OSP-8 (PoolExhausted)", pe, "G5 pool-exhausted negative: gift id empty, no gift card, flip+confirm not stuck");
		}

		private IEnumerator RunGiftPresetScenario(OuterLoopPreset preset, int seed, bool crossRunToSessionZero, List<string> problems)
		{
			bool seeded = OuterLoopPlayFixtures.Seed(preset, seed, true);
			Check(problems, seeded, "Seed returned false for " + preset);
			if (!seeded) yield break;
			yield return OuterLoopProbeKit.Sleep(0.2f);

			MetaSettleSession session = MetaProgressStore.PendingSettlement;
			OuterLoopPresetInfo info = OuterLoopPlayFixtures.Info(preset);
			Check(problems, ShopSettleMode.Active && session != null, "ShopSettleMode.Active or session missing");
			if (session == null) yield break;

			string fixedId = preset == OuterLoopPreset.SelfPickGiftG5_Due ? MetaFixedUnlockCatalog.SelfPickDeckG5Id
				: preset == OuterLoopPreset.SelfPickGiftG7_Due ? MetaFixedUnlockCatalog.SelfPickUpgradeG7Id
				: MetaFixedUnlockCatalog.SelfPickDeckRangeG9Id;
			Check(problems, session.FixedUnlockIds != null && session.FixedUnlockIds.Contains(fixedId),
				"FixedUnlockIds missing " + fixedId + " (has: " + (session.FixedUnlockIds == null ? "null" : string.Join(",", session.FixedUnlockIds.ToArray())) + ")");

			string giftId = preset == OuterLoopPreset.SelfPickGiftG5_Due ? session.SelfPickDeckGiftId
				: preset == OuterLoopPreset.SelfPickGiftG7_Due ? session.SelfPickUpgradeGiftId : "";
			ShopSelfPickTrack giftTrack = preset == OuterLoopPreset.SelfPickGiftG5_Due ? ShopSelfPickTrack.Deck : ShopSelfPickTrack.Upgrade;
			if (preset == OuterLoopPreset.SelfPickGiftG9_NoGift)
			{
				Check(problems, string.IsNullOrEmpty(session.SelfPickDeckGiftId) && string.IsNullOrEmpty(session.SelfPickUpgradeGiftId),
					"G9 preset should have no gift ids");
				Check(problems, ShopSelfPickService.PendingGifts(session).Count == 0, "G9 PendingGifts not empty");
			}
			else
			{
				Check(problems, !string.IsNullOrEmpty(giftId), "gift id empty for " + preset);
				Check(problems, !MetaProgressStore.Current.owned.Contains(giftId), "gift id already owned pre-flip");
			}

			// Claim a pack via its real PhysButton so RevealClaimed mounts fixed tiles and gift card on first reveal.
			yield return ClaimPackAndWaitSpread(4f);
			List<GameObject> spread = OuterLoopProbeKit.SpreadItems();
			Check(problems, spread.Count > 0, "spread empty after pack claim");

			GameObject tileGo = FindSpreadObject(spread, "SettleUnlock_" + fixedId);
			Check(problems, tileGo != null, "fixed unlock tile SettleUnlock_" + fixedId + " not in first spread");
			if (tileGo != null)
			{
				OuterLoopUiSnapshot snap = OuterLoopUiSnapshotReader.Capture();
				bool foundMeta = false;
				for (int i = 0; i < snap.spread.Count; i++)
				{
					if (snap.spread[i].objectName == tileGo.name)
					{
						foundMeta = true;
						Check(problems, snap.spread[i].metaTileCaption == MetaFixedUnlockCatalog.Caption,
							"fixed tile caption != 解锁: " + snap.spread[i].metaTileCaption);
						// Expectation comes from the same single-exit helper the settle face renders,
						// so grouped names (自择 LV1/LV2) stay in sync without hardcoding.
						MetaFixedUnlockDef fixedDef = MetaFixedUnlockCatalog.Resolve(fixedId);
						string expectedTileName = MetaCardDisplayName.FixedUnlockDisplayName(null, fixedDef);
						Check(problems, snap.spread[i].metaTileName == expectedTileName,
							"tile name != " + expectedTileName + ": " + snap.spread[i].metaTileName);
						if (fixedId == MetaFixedUnlockCatalog.SelfPickDeckRangeG9Id)
							Check(problems, snap.spread[i].metaTileEffect != null && snap.spread[i].metaTileEffect.Contains("✦✦✦"),
								"G9 tile effect lacks ✦✦✦: " + snap.spread[i].metaTileEffect);
						Check(problems, snap.spread[i].metaTileArt != null && snap.spread[i].metaTileArt.Contains("self_pick"),
							"tile art not self_pick: " + snap.spread[i].metaTileArt);
						break;
					}
				}
				Check(problems, foundMeta, "tile missing from snapshot spread meta");
			}

			GameObject giftGo = !string.IsNullOrEmpty(giftId) ? FindSpreadObject(spread, "SettleCard_" + giftId) : null;
			if (!string.IsNullOrEmpty(giftId))
			{
				Check(problems, giftGo != null, "gift card GameObject SettleCard_" + giftId + " not in spread");
				if (giftGo != null)
				{
					CardScript giftScript = ScriptOf(giftGo);
					Check(problems, giftScript != null && giftScript.cardTypeID == giftId, "gift CardScript cardTypeID mismatch");
					if (giftScript != null)
					{
						if (giftTrack == ShopSelfPickTrack.Deck)
							Check(problems, ShopSelfPickService.IsDeckCandidate(giftScript, false), "G5 gift is not U-only A-class passive");
						else
							Check(problems, ShopSelfPickService.IsUpgradeCandidate(giftScript), "G7 gift is not B-class U utility passive");
					}
					Check(problems, giftGo.GetComponentInChildren<MetaCardFaceView>(true) == null,
						"gift card uses MetaCardFaceView (should be ordinary passive card face)");
					OuterLoopUiSnapshot snapG = OuterLoopUiSnapshotReader.Capture();
					for (int i = 0; i < snapG.spread.Count; i++)
					{
						if (snapG.spread[i].objectName == giftGo.name)
							Check(problems, snapG.spread[i].metaTileCaption != MetaFixedUnlockCatalog.Caption,
								"gift card shows 解锁 caption");
					}
				}
			}
			else
			{
				// Count exact pending gifts via service instead of raw SettleCard_ prefix (normal pack cards share prefix).
				int giftCardsInSpread = ShopSelfPickService.PendingGifts(session).Count;
				Check(problems, giftCardsInSpread == 0, "expected zero pending gift cards in spread");
			}

			int flippedBeforeGift = OuterLoopPlayReflection.GetField<int>(ShopSettleMode.Me, "_flipped");
			if (giftGo != null)
			{
				OuterLoopProbeKit.Flip(giftGo);
				var giftWait = new OuterLoopWait();
				yield return giftWait.Run(() =>
				{
					if (giftTrack == ShopSelfPickTrack.Deck) return session.SelfPickDeckGiftGranted;
					return session.SelfPickUpgradeGiftGranted;
				}, 4f);
				Check(problems, giftTrack == ShopSelfPickTrack.Deck ? session.SelfPickDeckGiftGranted : session.SelfPickUpgradeGiftGranted,
					"gift granted flag not set after flipping gift card");
				Check(problems, MetaProgressStore.Current.owned.Contains(giftId), "gift TypeID missing from progress.owned");
				Check(problems, MetaProgressStore.Current.fixedUnlocks == null || !MetaProgressStore.Current.fixedUnlocks.Contains(giftId),
					"gift TypeID wrongly added to fixedUnlocks");
				Check(problems, new List<string>(CompendiumUnlockNotice.Snapshot()).Contains(giftId),
					"CompendiumUnlockNotice missing gift TypeID");
				Check(problems, ShopSelfPickService.PendingGifts(session).Count == 0, "PendingGifts still non-empty after gift flip");
				int flippedAfterGift = OuterLoopPlayReflection.GetField<int>(ShopSettleMode.Me, "_flipped");
				Check(problems, flippedAfterGift == flippedBeforeGift + 1, "gift flip did not increment _flipped exactly once ("
					+ flippedBeforeGift + " -> " + flippedAfterGift + ")");
				// Second RequestReveal on already-flipped card must be a no-op.
				ShopSettleFlipCard gf = giftGo.GetComponent<ShopSettleFlipCard>();
				if (gf != null) gf.RequestReveal();
				yield return OuterLoopProbeKit.Sleep(0.5f);
				int flippedTwice = OuterLoopPlayReflection.GetField<int>(ShopSettleMode.Me, "_flipped");
				Check(problems, flippedTwice == flippedAfterGift, "second flip double-counted _flipped");
			}

			// Flip every remaining item and advance via bottom confirm; loop over remaining pick rounds if any.
			for (int round = 0; round < 6 && ShopSettleMode.Active; round++)
			{
				yield return FlipCurrentSpreadAndConfirm(8f, problems);
				if (!ShopSettleMode.Active) break;
				// Next pick may show pack row again: claim one more pack through its PhysButton.
				yield return ClaimPackAndWaitSpread(4f);
			}

			if (crossRunToSessionZero)
			{
				var exitWait = new OuterLoopWait();
				yield return exitWait.Run(() => !ShopSettleMode.Active, 6f);
				Check(problems, !ShopSettleMode.Active, "settle did not exit after all pick rounds for G5 preset");
				ShopManager shop = Shop;
				Check(problems, shop != null && shop.GetSessionNum() == 0, "after settle exit sessionNum != 0 (cross-run)");
				yield return OuterLoopProbeKit.Sleep(0.4f);
				Check(problems, ShopSelfPickService.GetState(ShopSelfPickTrack.Deck) == ShopSelfPickTrackState.Pending,
					"new run InitializeNewRun did not set Deck Pending after G5 unlock obtained");
				Check(problems, MetaProgressStore.Current.owned.Contains(giftId), "gift card ownership lost after cross-run ResetRun");
				Check(problems, ShopSelfPickService.HasSelectablePool(ShopSelfPickTrack.Deck), "Deck selectable pool false at Session 0");
			}
		}

		private IEnumerator RunExhaustedGiftScenario(List<string> problems)
		{
			bool seeded = OuterLoopPlayFixtures.SeedSelfPickGiftPoolExhaustedG5(113);
			Check(problems, seeded, "SeedSelfPickGiftPoolExhaustedG5 returned false");
			if (!seeded) yield break;
			yield return OuterLoopProbeKit.Sleep(0.2f);
			MetaSettleSession session = MetaProgressStore.PendingSettlement;
			Check(problems, ShopSettleMode.Active && session != null, "settle not active in exhausted G5 scenario");
			if (session == null) yield break;
			Check(problems, string.IsNullOrEmpty(session.SelfPickDeckGiftId), "exhausted G5 SelfPickDeckGiftId should be empty");
			Check(problems, ShopSelfPickService.PendingGifts(session).Count == 0, "exhausted G5 PendingGifts should be empty");

			yield return ClaimPackAndWaitSpread(4f);
			List<GameObject> spread = OuterLoopProbeKit.SpreadItems();
			Check(problems, spread.Count > 0, "exhausted G5 spread empty");
			Check(problems, FindSpreadObject(spread, "SettleUnlock_" + MetaFixedUnlockCatalog.SelfPickDeckG5Id) != null,
				"exhausted G5 still mounts its fixed unlock tile");

			for (int round = 0; round < 6 && ShopSettleMode.Active; round++)
			{
				yield return FlipCurrentSpreadAndConfirm(8f, problems);
				if (!ShopSettleMode.Active) break;
				yield return ClaimPackAndWaitSpread(4f);
			}
			var w = new OuterLoopWait();
			yield return w.Run(() => !ShopSettleMode.Active, 6f);
			Check(problems, !ShopSettleMode.Active, "exhausted G5 settle stuck and failed to exit");
		}

		private static GameObject FindSpreadObject(List<GameObject> spread, string name)
		{
			for (int i = 0; i < spread.Count; i++)
			{
				if (spread[i] != null && string.Equals(spread[i].name, name, StringComparison.Ordinal)) return spread[i];
			}
			return null;
		}

		private IEnumerator ClaimPackAndWaitSpread(float timeoutSeconds)
		{
			if (!ShopSettleMode.Active || ShopSettleMode.Me == null) yield break;
			// If spread is already showing (or auto-settle already claimed), never claim twice.
			if (OuterLoopProbeKit.SpreadItems().Count == 0)
			{
				var gateWait = new OuterLoopWait();
				yield return gateWait.Run(() => !ShopInputGate.Blocked && !GamePause.GameplayBlocked, timeoutSeconds);
				List<PhysButton> packs = OuterLoopProbeKit.PackButtons();
				PhysButton pick = null;
				for (int i = 0; i < packs.Count; i++)
				{
					if (packs[i] != null && packs[i].gameObject.activeInHierarchy && !packs[i].IsDisabled) { pick = packs[i]; break; }
				}
				if (pick != null) OuterLoopProbeKit.Click(pick);
			}
			var spreadWait = new OuterLoopWait();
			yield return spreadWait.Run(() => OuterLoopProbeKit.SpreadItems().Count > 0, timeoutSeconds);
			var gateAfter = new OuterLoopWait();
			yield return gateAfter.Run(() => !ShopInputGate.Blocked && !GamePause.GameplayBlocked, timeoutSeconds);
			yield return OuterLoopProbeKit.Sleep(0.25f);
		}

		private IEnumerator FlipCurrentSpreadAndConfirm(float timeoutSeconds, List<string> problems)
		{
			List<GameObject> spread = OuterLoopProbeKit.SpreadItems();
			for (int i = 0; i < spread.Count; i++)
			{
				GameObject go = spread[i];
				if (go == null) continue;
				ShopSettleFlipCard f = go.GetComponent<ShopSettleFlipCard>();
				if (f != null && !f.Flipped) f.RequestReveal();
			}
			PhysButton confirm = ShopSettleMode.Me != null
				? OuterLoopPlayReflection.GetField<PhysButton>(ShopSettleMode.Me, "_confirmButton") : null;
			int flippedTotal = spread.Count;
			var readyWait = new OuterLoopWait();
			yield return readyWait.Run(() =>
			{
				if (!ShopSettleMode.Active) return true;
				int done = OuterLoopPlayReflection.GetField<int>(ShopSettleMode.Me, "_flipped");
				bool fwd = OuterLoopPlayReflection.GetField<bool>(ShopSettleMode.Me, "_forwardReady");
				return done >= Mathf.Max(1, flippedTotal) && fwd
					&& confirm != null && confirm.gameObject.activeInHierarchy && !confirm.IsDisabled
					&& !ShopInputGate.Blocked && !GamePause.GameplayBlocked;
			}, timeoutSeconds);
			bool readyNow = OuterLoopPlayReflection.GetField<bool>(ShopSettleMode.Me, "_forwardReady");
			int flippedNow = OuterLoopPlayReflection.GetField<int>(ShopSettleMode.Me, "_flipped");
			Check(problems, readyNow && flippedNow >= Mathf.Max(1, flippedTotal) && confirm != null && !confirm.IsDisabled,
				"confirm not ready after flipping all (flipped=" + flippedNow + " fwd=" + readyNow + ")");
			if (readyNow && confirm != null && !confirm.IsDisabled && ShopSettleMode.Active)
			{
				OuterLoopProbeKit.Click(confirm);
				// Wait until forward consumed (spread cleared or settle exited) before next round.
				var nextWait = new OuterLoopWait();
				yield return nextWait.Run(() => !ShopSettleMode.Active || OuterLoopProbeKit.SpreadItems().Count == 0, 4f);
			}
		}
	}
}
