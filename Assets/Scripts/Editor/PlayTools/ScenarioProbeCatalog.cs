using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using DefaultNamespace;
using UnityEngine;

namespace OneDeckPlayTools
{
	public enum ScenarioProbeDomain
	{
		CombatRecorder,
		ShopState,
		CombatSequence,
		PhaseEdge
	}

	public enum ShopProbeKind
	{
		None,
		Reroll,
		BuyOccupyingCard,
		BuyUtilityPassive,
		BuyDeckSlotMeter,
		ShelfContainsCard,
		BuyShelfSlotIndex
	}

	public enum ProbeAdvisoryKind
	{
		Default,
		ShelfDamagePlaceholder
	}

	public class RequestSnapshot
	{
		public AnimationRequestType Type;
		public List<string> TargetCardTypeIds = new List<string>();
		public int StatusEffectAmount;
		public bool DeferDisplayCommit;
		public bool ApplyDisplayDeltaOnProjectileSpawn;
		public bool AttackTimesChange;
		public bool HasCustomProjectileEnd;
		public int ProjectileCount;
		public int MaxPerTargetProjectileCount;

		public static RequestSnapshot FromRequest(AnimationRequest req)
		{
			var snap = new RequestSnapshot
			{
				Type = req.type,
				StatusEffectAmount = req.statusEffectAmount,
				DeferDisplayCommit = req.deferDisplayCommit,
				ApplyDisplayDeltaOnProjectileSpawn = req.applyDisplayDeltaOnProjectileSpawn,
				AttackTimesChange = req.attackTimesChange,
				HasCustomProjectileEnd = req.customProjectileEndPosition.HasValue,
				ProjectileCount = req.projectileCount,
				MaxPerTargetProjectileCount = req.projectileCountsPerTarget != null && req.projectileCountsPerTarget.Count > 0
					? req.projectileCountsPerTarget.Max()
					: req.projectileCount
			};
			if (req.targetCards != null)
			{
				foreach (GameObject target in req.targetCards)
				{
					string id = CardTypeIdOf(target);
					if (!string.IsNullOrEmpty(id) && !snap.TargetCardTypeIds.Contains(id)) snap.TargetCardTypeIds.Add(id);
				}
			}
			if (req.targetCard != null)
			{
				string id = CardTypeIdOf(req.targetCard);
				if (!string.IsNullOrEmpty(id) && !snap.TargetCardTypeIds.Contains(id)) snap.TargetCardTypeIds.Add(id);
			}
			return snap;
		}

		private static string CardTypeIdOf(GameObject go)
		{
			if (go == null) return null;
			CardScript cs = go.GetComponent<CardScript>();
			return cs != null ? cs.cardTypeID : null;
		}
	}

	public class RequestCondition
	{
		public AnimationRequestType Type;
		public List<string> TargetCardTypeIds;
		public int RequestQuantity = 0;
		public int MinProjectileCount = 1;
		public bool RequireCustomProjectileEnd;
		public int MinTargetCount;
		public bool RequireAttackTimesChange;
		public bool RequireApplyDisplayDeltaOnSpawn;
		public bool RequireDeferDisplayCommit;
		public bool RequireNegativeStatusDelta;

		public bool Matches(RequestSnapshot req)
		{
			if (req == null || req.Type != Type) return false;
			if (Type == AnimationRequestType.StatusEffectProjectile || Type == AnimationRequestType.StatusEffectChange)
			{
				if (MinProjectileCount > 0 && req.MaxPerTargetProjectileCount < MinProjectileCount) return false;
			}
			if (RequireCustomProjectileEnd && !req.HasCustomProjectileEnd) return false;
			if (TargetCardTypeIds != null && TargetCardTypeIds.Count > 0)
			{
				if (!TargetCardTypeIds.Any(t => req.TargetCardTypeIds.Contains(t))) return false;
			}
			if (MinTargetCount > 0 && req.TargetCardTypeIds.Count < MinTargetCount) return false;
			if (RequireAttackTimesChange && !req.AttackTimesChange) return false;
			if (RequireApplyDisplayDeltaOnSpawn && !req.ApplyDisplayDeltaOnProjectileSpawn) return false;
			if (RequireDeferDisplayCommit && !req.DeferDisplayCommit) return false;
			if (RequireNegativeStatusDelta && req.StatusEffectAmount >= 0) return false;
			return true;
		}

		public string Describe()
		{
			var parts = new List<string> { Type.ToString() };
			if (TargetCardTypeIds != null && TargetCardTypeIds.Count > 0) parts.Add("tgt=" + string.Join("/", TargetCardTypeIds));
			if (MinProjectileCount > 1) parts.Add("proj>=" + MinProjectileCount);
			if (RequireCustomProjectileEnd) parts.Add("customEnd");
			if (MinTargetCount > 0) parts.Add("targets>=" + MinTargetCount);
			if (RequireAttackTimesChange) parts.Add("timesChange");
			if (RequireApplyDisplayDeltaOnSpawn) parts.Add("deltaAtSpawn");
			if (RequireNegativeStatusDelta) parts.Add("negDelta");
			return string.Join(" ", parts);
		}
	}

	public class RecorderSnapshot
	{
		public int InstanceId;
		public int ChainId;
		public List<int> AncestorInstanceIds = new List<int>();
		public string SourceCardTypeId;
		public string EffectObjectName;
		public List<string> EffectTypeNames = new List<string>();
		public bool SourceWasInRevealZone;
		public bool IsCostFailRecorder;
		public bool AnimationPlayed;
		public double FirstObservedTime;
		public List<RequestSnapshot> Requests = new List<RequestSnapshot>();
	}

	public class RecorderCondition
	{
		public List<string> SourceCardTypeIds;
		public string EffectObjectName;
		public List<string> EffectTypeNames;
		public bool? SourceWasInRevealZone;
		public bool ExcludeCostFail = true;
		public List<RequestCondition> RequiredRequests = new List<RequestCondition>();

		public bool Matches(RecorderSnapshot snap)
		{
			if (snap == null) return false;
			if (ExcludeCostFail && snap.IsCostFailRecorder) return false;
			if (SourceCardTypeIds != null && SourceCardTypeIds.Count > 0)
			{
				if (string.IsNullOrEmpty(snap.SourceCardTypeId) || !SourceCardTypeIds.Contains(snap.SourceCardTypeId)) return false;
			}
			if (!string.IsNullOrEmpty(EffectObjectName) && !string.Equals(snap.EffectObjectName, EffectObjectName, StringComparison.Ordinal)) return false;
			if (EffectTypeNames != null && EffectTypeNames.Count > 0)
			{
				foreach (string et in EffectTypeNames)
				{
					if (!snap.EffectTypeNames.Contains(et)) return false;
				}
			}
			if (SourceWasInRevealZone.HasValue && snap.SourceWasInRevealZone != SourceWasInRevealZone.Value) return false;
			return AssignRequests(RequiredRequests, 0, new HashSet<int>(), snap.Requests);
		}

		private static bool AssignRequests(List<RequestCondition> conditions, int condIndex, HashSet<int> used, List<RequestSnapshot> requests)
		{
			if (condIndex >= conditions.Count) return true;
			RequestCondition cond = conditions[condIndex];
			// Quantity uses distinct request indices so PopUpBatch + StatusEffectProjectile must both exist.
			int count = cond.RequestQuantity > 0 ? cond.RequestQuantity : 1;
			if (count == 1)
			{
				for (int i = 0; i < requests.Count; i++)
				{
					if (used.Contains(i) || !cond.Matches(requests[i])) continue;
					used.Add(i);
					if (AssignRequests(conditions, condIndex + 1, used, requests)) return true;
					used.Remove(i);
				}
				return false;
			}
			return AssignMulti(conditions, condIndex, cond, requests, 0, new List<int>(), used);
		}

		private static bool AssignMulti(List<RequestCondition> conditions, int condIndex, RequestCondition cond, List<RequestSnapshot> requests, int startIndex, List<int> chosen, HashSet<int> used)
		{
			if (chosen.Count == cond.RequestQuantity)
			{
				foreach (int c in chosen) used.Add(c);
				bool ok = AssignRequests(conditions, condIndex + 1, used, requests);
				foreach (int c in chosen) used.Remove(c);
				return ok;
			}
			for (int i = startIndex; i < requests.Count; i++)
			{
				if (used.Contains(i) || !cond.Matches(requests[i])) continue;
				chosen.Add(i);
				if (AssignMulti(conditions, condIndex, cond, requests, i + 1, chosen, used)) return true;
				chosen.RemoveAt(chosen.Count - 1);
			}
			return false;
		}
	}

	public class SequenceSpec
	{
		public AnimationRequestType FirstRequestType = AnimationRequestType.Shuffle;
		public double SequenceWindowSeconds = 4.0;
		public RecorderCondition SecondRecorder;
	}

	public class ScenarioProbeSpec
	{
		public string Id;
		public string SourceRcId;
		public string Group;
		public ScenarioProbeDomain Domain;
		public double WindowSeconds = 2.0;
		public double CooldownSeconds = 3.0;
		public RecorderCondition Recorder;
		public RecorderCondition LinkedChildRecorder;
		public SequenceSpec Sequence;
		public ShopProbeKind ShopKind;
		public List<string> ShopCardTypeIds;
		public int ShelfIndexMin;
		public int ShelfIndexMax;
		public int ShelfSizeBefore;
		public bool? PhaseFrom;
		public EnumStorage.GamePhase PhaseFromValue;
		public bool HasPhaseFrom;
		public bool RequireAnimationsBeforeCleanEdge;
		public ProbeAdvisoryKind AdvisoryKind;
	}

	public static class ScenarioProbeDomainNames
	{
		public static string GroupCombatStatus = "Combat - 投射物与状态结算";
		public static string GroupCombatStageBury = "Combat - Stage / Bury / 触发";
		public static string GroupPhase = "Phase Transition & End";
		public static string GroupShopRerollBuy = "Shop - 刷新与购买";
		public static string GroupShopHudText = "Shop - HUD 与文本";
	}

	[Serializable]
	public class ScenarioProbeMatch
	{
		public string RcId;
		public string ScenarioProbeId;
		public string Title;
		public string Category;
		public string EditMode;
		public string Play;
		public string Group;
		public string CheckText;
		public string Evidence;
		public string Advisory;
		public string SessionId;
		public string OriginSessionId;
		public string MatchTimeLocal;
		public double LastMatchTime;
		public int HitCount;
		public bool Sandbox;
		public string Verdict = "";
		public string VerdictNote = "";
		public bool VerdictSaved;
	}

	public class ShopCardState
	{
		public int InstanceId;
		public string CardTypeId;
		public string UtilityKind = "";
		public bool IsUtilityPassive;
		public bool OccupiesDeckSlot;
		public bool IsDeckSizeMeter;
		public string CardDesc = "";
		public string DisplayName = "";
	}

	public class ShopSnapshot
	{
		public double Time;
		public EnumStorage.GamePhase Phase = EnumStorage.GamePhase.Shop;
		public bool InShop => Phase == EnumStorage.GamePhase.Shop;
		public List<ShopCardState> Shelf = new List<ShopCardState>();
		public List<ShopCardState> PlayerDeck = new List<ShopCardState>();
		public int FreeRerollsLeft;
		public int PaidRerollsThisVisit;
		public int DeckSlotPurchases;
		public int DeckSize;
		public int MaxDeckSize;
		public bool IsPlayingEffectAnimations;
	}

	public class CooldownTracker
	{
		private readonly Dictionary<string, double> _lastFireTimeByKey = new Dictionary<string, double>();

		public bool TryAcquire(string key, double now, double cooldownSeconds)
		{
			if (_lastFireTimeByKey.TryGetValue(key, out double last) && now - last < cooldownSeconds) return false;
			_lastFireTimeByKey[key] = now;
			return true;
		}

		public double Remaining(string key, double now, double cooldownSeconds)
		{
			if (!_lastFireTimeByKey.TryGetValue(key, out double last)) return 0;
			return Math.Max(0, cooldownSeconds - (now - last));
		}

		public void Clear() => _lastFireTimeByKey.Clear();
	}

	public static class DebouncePolicy
	{
		public const double IdleDelaySeconds = 2.0;

		public static double NextDeadlineAfterClick(double now) => now + IdleDelaySeconds;

		public static bool ShouldFlush(double now, double? nextFlushTime, bool processRunning, bool hasPending)
		{
			return hasPending && !processRunning && nextFlushTime.HasValue && now >= nextFlushTime.Value;
		}
	}

	public static class RecorderMatcher
	{
		public static RecorderSnapshot FindLinkedChild(ScenarioProbeSpec spec, RecorderSnapshot candidate, List<RecorderSnapshot> pool)
		{
			if (spec.LinkedChildRecorder == null || candidate == null) return null;
			foreach (RecorderSnapshot other in pool)
			{
				if (other.InstanceId == candidate.InstanceId) continue;
				if (!other.AncestorInstanceIds.Contains(candidate.InstanceId)) continue;
				if (spec.LinkedChildRecorder.Matches(other)) return other;
			}
			return null;
		}

		public static string BuildRecorderEvidence(ScenarioProbeSpec spec, RecorderSnapshot primary, RecorderSnapshot linkedChild)
		{
			var sb = new StringBuilder();
			sb.Append("card=").Append(primary.SourceCardTypeId ?? "?")
				.Append(" effectObj='").Append(primary.EffectObjectName ?? "?").Append('\'')
				.Append(" types=[").Append(string.Join(",", primary.EffectTypeNames)).Append(']')
				.Append(" chain#").Append(primary.ChainId)
				.Append(" revealZone=").Append(primary.SourceWasInRevealZone)
				.Append(" reqs=(").Append(primary.Requests.Count).Append(")");
			foreach (RequestCondition cond in spec.Recorder.RequiredRequests)
			{
				RequestSnapshot hit = primary.Requests.FirstOrDefault(cond.Matches);
				if (hit != null)
				{
					sb.Append(" | ").Append(cond.Type).Append(" tgt=[").Append(string.Join(",", hit.TargetCardTypeIds))
						.Append("] proj=").Append(hit.MaxPerTargetProjectileCount);
					if (hit.HasCustomProjectileEnd) sb.Append(" customEnd");
				}
			}
			if (linkedChild != null)
			{
				sb.Append(" || linked child chain#").Append(linkedChild.ChainId).Append(" card=").Append(linkedChild.SourceCardTypeId ?? "?")
					.Append(" reqs=[").Append(string.Join(",", linkedChild.Requests.Select(r => r.Type.ToString()).Distinct())).Append(']');
			}
			return sb.ToString();
		}
	}

	public class SequenceProbeTracker
	{
		private readonly SequenceSpec _spec;
		private double? _lastFirstTime;
		private readonly HashSet<int> _seenFirstIds = new HashSet<int>();
		private readonly HashSet<int> _matchedSecondIds = new HashSet<int>();

		public SequenceProbeTracker(SequenceSpec spec)
		{
			_spec = spec;
		}

		public List<RecorderSnapshot> Update(List<RecorderSnapshot> newlyObserved, double now)
		{
			var hits = new List<RecorderSnapshot>();
			foreach (RecorderSnapshot r in newlyObserved)
			{
				if (!_seenFirstIds.Contains(r.InstanceId) && r.Requests.Any(q => q.Type == _spec.FirstRequestType))
				{
					_seenFirstIds.Add(r.InstanceId);
					_lastFirstTime = now;
				}
			}
			if (!_lastFirstTime.HasValue || _spec.SecondRecorder == null) return hits;
			double elapsed = now - _lastFirstTime.Value;
			if (elapsed < 0 || elapsed > _spec.SequenceWindowSeconds) return hits;
			foreach (RecorderSnapshot r in newlyObserved)
			{
				if (_matchedSecondIds.Contains(r.InstanceId)) continue;
				if (_spec.SecondRecorder.Matches(r))
				{
					_matchedSecondIds.Add(r.InstanceId);
					hits.Add(r);
				}
			}
			return hits;
		}
	}

	public class PhaseEdgeTracker
	{
		private ShopSnapshot _prev;
		private double? _lastAnimationsPlayingTime;

		public bool Update(ScenarioProbeSpec spec, ShopSnapshot curr, out string evidence)
		{
			evidence = null;
			if (_prev != null && _prev.Phase == EnumStorage.GamePhase.Combat && _prev.IsPlayingEffectAnimations)
			{
				_lastAnimationsPlayingTime = _prev.Time;
			}
			bool edge = _prev != null && HasEdge(spec, _prev, curr);
			if (edge)
			{
				bool ok = true;
				if (spec.RequireAnimationsBeforeCleanEdge)
				{
					ok = _lastAnimationsPlayingTime.HasValue
						&& curr.Time - _lastAnimationsPlayingTime.Value <= spec.WindowSeconds
						&& !curr.IsPlayingEffectAnimations;
				}
				if (ok)
				{
					string lastAnim = _lastAnimationsPlayingTime.HasValue ? (curr.Time - _lastAnimationsPlayingTime.Value).ToString("0.00") + "s ago" : "never";
					evidence = $"phase {_prev.Phase} -> {curr.Phase}, last isPlayingEffectAnimations=true {lastAnim}, at edge={curr.IsPlayingEffectAnimations}";
					_lastAnimationsPlayingTime = null;
					_prev = curr;
					return true;
				}
			}
			if (curr.Phase == EnumStorage.GamePhase.Combat && curr.IsPlayingEffectAnimations)
			{
				_lastAnimationsPlayingTime = curr.Time;
			}
			_prev = curr;
			return false;
		}

		private bool HasEdge(ScenarioProbeSpec spec, ShopSnapshot prev, ShopSnapshot curr)
		{
			if (prev.Phase == curr.Phase) return false;
			if (spec.HasPhaseFrom && prev.Phase != spec.PhaseFromValue) return false;
			return true;
		}
	}

	public static class ShopProbeEvaluator
	{
		public static bool TryMatch(ScenarioProbeSpec spec, ShopSnapshot prev, ShopSnapshot curr, out string evidence, out string dedupeKey)
		{
			evidence = null;
			dedupeKey = spec.Id;
			if (curr == null) return false;

			if (spec.ShopKind == ShopProbeKind.ShelfContainsCard)
			{
				if (!curr.InShop) return false;
				for (int i = 0; i < curr.Shelf.Count; i++)
				{
					ShopCardState c = curr.Shelf[i];
					if (c == null || spec.ShopCardTypeIds == null || !spec.ShopCardTypeIds.Contains(c.CardTypeId)) continue;
					bool hasDmgPlaceholder = !string.IsNullOrEmpty(c.CardDesc) && c.CardDesc.Contains("<dmg");
					evidence = $"shelf[{i}] cardTypeID={c.CardTypeId} raw <dmg placeholder={(hasDmgPlaceholder ? "PRESENT" : "absent")} desc={Snippet(c.CardDesc, 80)}";
					dedupeKey = spec.Id + ":" + c.CardTypeId + ":" + i;
					return true;
				}
				return false;
			}

			if (prev == null || !prev.InShop || !curr.InShop || prev.Phase != EnumStorage.GamePhase.Shop || curr.Phase != EnumStorage.GamePhase.Shop) return false;
			bool counterResetOnReentry = prev.PaidRerollsThisVisit > 0 && curr.PaidRerollsThisVisit == 0;
			if (counterResetOnReentry) return false;
			bool rerollDelta = curr.PaidRerollsThisVisit > prev.PaidRerollsThisVisit || curr.FreeRerollsLeft < prev.FreeRerollsLeft;

			if (spec.ShopKind == ShopProbeKind.Reroll)
			{
				if (!rerollDelta) return false;
				string mode = curr.PaidRerollsThisVisit > prev.PaidRerollsThisVisit ? "paid" : "free";
				evidence = $"{mode} reroll counters: PaidRerollsThisVisit {prev.PaidRerollsThisVisit}->{curr.PaidRerollsThisVisit}, FreeRerollsLeft {prev.FreeRerollsLeft}->{curr.FreeRerollsLeft}, shelf slots {prev.Shelf.Count}->{curr.Shelf.Count}";
				dedupeKey = $"{spec.Id}:paid={curr.PaidRerollsThisVisit}:free={curr.FreeRerollsLeft}";
				return true;
			}

			if (rerollDelta) return false;

			switch (spec.ShopKind)
			{
				case ShopProbeKind.BuyOccupyingCard:
					return TryBuyMatch(prev, curr, spec, s => s.OccupiesDeckSlot && !s.IsDeckSizeMeter, "occupying card bought", out evidence, out dedupeKey);
				case ShopProbeKind.BuyUtilityPassive:
					return TryBuyMatch(prev, curr, spec, s => s.IsUtilityPassive, "utility passive bought", out evidence, out dedupeKey);
				case ShopProbeKind.BuyShelfSlotIndex:
					return TryBuyShelfSlot(prev, curr, spec, out evidence, out dedupeKey);
				case ShopProbeKind.BuyDeckSlotMeter:
					if (curr.DeckSlotPurchases <= prev.DeckSlotPurchases) return false;
					ShopCardState meter = prev.Shelf.FirstOrDefault(s => s.IsDeckSizeMeter && !curr.Shelf.Any(c => c.InstanceId == s.InstanceId));
					if (meter == null) return false;
					evidence = $"deck-size meter '{meter.CardTypeId}' bought: DeckSlotPurchases {prev.DeckSlotPurchases}->{curr.DeckSlotPurchases}, deckSize {prev.DeckSize}->{curr.DeckSize}, maxDeckSize {prev.MaxDeckSize}->{curr.MaxDeckSize}";
					dedupeKey = spec.Id + ":" + meter.InstanceId;
					return true;
			}
			return false;
		}

		private static bool TryBuyMatch(ShopSnapshot prev, ShopSnapshot curr, ScenarioProbeSpec spec, Func<ShopCardState, bool> predicate, string label, out string evidence, out string dedupeKey)
		{
			evidence = null;
			dedupeKey = spec.Id;
			for (int i = 0; i < prev.Shelf.Count; i++)
			{
				ShopCardState s = prev.Shelf[i];
				if (s == null || !predicate(s)) continue;
				if (spec.ShopCardTypeIds != null && spec.ShopCardTypeIds.Count > 0 && !spec.ShopCardTypeIds.Contains(s.CardTypeId)) continue;
				bool inDeckNow = curr.PlayerDeck.Any(p => p.InstanceId == s.InstanceId && s.InstanceId != 0);
				bool removedFromShelf = !curr.Shelf.Any(c => c.InstanceId == s.InstanceId);
				bool wasInDeckBefore = prev.PlayerDeck.Any(p => p.InstanceId == s.InstanceId && s.InstanceId != 0);
				bool bought = inDeckNow && !wasInDeckBefore;
				if (s.IsUtilityPassive) bought = (inDeckNow && !wasInDeckBefore) || (!inDeckNow && removedFromShelf);
				if (!bought) continue;
				int utilBefore = prev.PlayerDeck.Count(p => p.IsUtilityPassive);
				int utilAfter = curr.PlayerDeck.Count(p => p.IsUtilityPassive);
				int occupyBefore = prev.PlayerDeck.Count(p => p.OccupiesDeckSlot && !p.IsDeckSizeMeter);
				int occupyAfter = curr.PlayerDeck.Count(p => p.OccupiesDeckSlot && !p.IsDeckSizeMeter);
				evidence = $"{label}: shelf[{i}] cardTypeID={s.CardTypeId} utilityKind={s.UtilityKind}; occupyingCards {occupyBefore}->{occupyAfter}, utilityCards {utilBefore}->{utilAfter}, deckSize {prev.DeckSize}->{curr.DeckSize}";
				dedupeKey = spec.Id + ":" + s.InstanceId;
				return true;
			}
			return false;
		}

		private static bool TryBuyShelfSlot(ShopSnapshot prev, ShopSnapshot curr, ScenarioProbeSpec spec, out string evidence, out string dedupeKey)
		{
			evidence = null;
			dedupeKey = spec.Id;
			if (spec.ShelfSizeBefore > 0 && prev.Shelf.Count != spec.ShelfSizeBefore) return false;
			int min = Math.Max(0, spec.ShelfIndexMin);
			int max = Math.Min(prev.Shelf.Count - 1, spec.ShelfIndexMax);
			for (int i = min; i <= max; i++)
			{
				ShopCardState s = prev.Shelf[i];
				if (s == null) continue;
				if (prev.PlayerDeck.Any(p => p.InstanceId == s.InstanceId && s.InstanceId != 0)) continue;
				if (!curr.PlayerDeck.Any(p => p.InstanceId == s.InstanceId && s.InstanceId != 0)) continue;
				evidence = $"row-0 slot shelf[{i}] bought (shelf size was {prev.Shelf.Count}, perRow=3): cardTypeID={s.CardTypeId} moved shelf->playerDeck without reroll";
				dedupeKey = spec.Id + ":" + s.InstanceId;
				return true;
			}
			return false;
		}

		private static string Snippet(string s, int max)
		{
			if (string.IsNullOrEmpty(s)) return "";
			string single = s.Replace("\r", " ").Replace("\n", " ");
			return single.Length <= max ? single : single.Substring(0, max) + "...";
		}
	}

	public class RcCatalogEntry
	{
		public string RcId = "";
		public string AssetPath = "";
		public string Title = "";
		public string Status = "";
		public string Play = "";
		public string Category = "";
		public string EditMode = "";
		public string PlayTier = "T1";
		public string VerifyMode = "";
		public string ScenarioProbe = "";
		public string Window = "";
		public string CheckText = "";
		public string VerifyBody = "";
	}

	public static class RcMarkdownParser
	{
		private static readonly Regex HeaderFieldRegex = new Regex(@"^>\s*([A-Za-z0-9-]+):\s*(.*?)\s*$", RegexOptions.Compiled);
		private static readonly Regex ProbeLineRegex = new Regex(@"^-\s+([A-Za-z]+):\s*(.*?)\s*$", RegexOptions.Compiled);
		private static readonly Regex CheckLabelRegex = new Regex(@"\*\*Check:\*\*\s*", RegexOptions.Compiled);
		private static readonly Regex NextBoldLabelRegex = new Regex(@"\*\*[A-Za-z][A-Za-z0-9 _/-]*:\*\*", RegexOptions.Compiled);

		public static RcCatalogEntry Parse(string rcId, string rawText, string assetPath)
		{
			var entry = new RcCatalogEntry { RcId = rcId, AssetPath = assetPath };
			if (string.IsNullOrEmpty(rawText)) return entry;
			string normalized = rawText.Replace("\r\n", "\n").Replace("\r", "\n");
			string[] lines = normalized.Split('\n');
			bool inProbe = false;
			int verifyStart = -1;
			int verifyEnd = lines.Length;
			for (int i = 0; i < lines.Length; i++)
			{
				string line = lines[i];
				if (line.StartsWith("## "))
				{
					if (inProbe) inProbe = false;
					if (verifyStart >= 0 && verifyEnd == lines.Length) verifyEnd = i;
					if (line == "## Probe") inProbe = true;
					else if (line == "## Verify") verifyStart = i + 1;
					continue;
				}
				Match hm = HeaderFieldRegex.Match(line);
				if (hm.Success)
				{
					string key = hm.Groups[1].Value;
					string val = hm.Groups[2].Value;
					switch (key)
					{
						case "Title": entry.Title = val; break;
						case "Status": entry.Status = val; break;
						case "Play": entry.Play = val; break;
						case "Category": entry.Category = val; break;
						case "EditMode": entry.EditMode = val; break;
						case "PlayTier": entry.PlayTier = val; break;
						case "VerifyMode": entry.VerifyMode = val; break;
					}
					continue;
				}
				if (inProbe)
				{
					Match pm = ProbeLineRegex.Match(line);
					if (!pm.Success) continue;
					string k = pm.Groups[1].Value;
					string v = pm.Groups[2].Value;
					if (k == "ScenarioProbe") entry.ScenarioProbe = v;
					else if (k == "Window") entry.Window = v;
				}
			}
			if (verifyStart >= 0)
			{
				string verify = string.Join("\n", lines.Skip(verifyStart).Take(verifyEnd - verifyStart)).Trim();
				entry.VerifyBody = verify;
				entry.CheckText = ExtractCheckText(verify);
			}
			if (string.IsNullOrEmpty(entry.Title)) entry.Title = rcId;
			return entry;
		}

		public static string ExtractCheckText(string verifySectionBody)
		{
			if (string.IsNullOrEmpty(verifySectionBody)) return "";
			string body = verifySectionBody.Replace("\r\n", "\n").Replace("\r", "\n").Trim();
			Match m = CheckLabelRegex.Match(body);
			if (m.Success)
			{
				int start = m.Index + m.Length;
				string tail = body.Substring(start);
				Match next = NextBoldLabelRegex.Match(tail);
				string check = next.Success ? tail.Substring(0, next.Index) : tail;
				return CollapseWhitespace(check);
			}
			return CollapseWhitespace(body.Length <= 300 ? body : body.Substring(0, 300));
		}

		private static string CollapseWhitespace(string s)
		{
			if (string.IsNullOrEmpty(s)) return "";
			return Regex.Replace(s.Trim(), @"\s+", " ");
		}

		public static List<RcCatalogEntry> LoadAllActiveFromDisk(string projectRoot)
		{
			var result = new List<RcCatalogEntry>();
			string dir = Path.Combine(projectRoot, "docs", "regression");
			if (!Directory.Exists(dir)) return result;
			foreach (string file in Directory.GetFiles(dir, "RC-*.md").OrderBy(p => p, StringComparer.Ordinal))
			{
				string id = Path.GetFileNameWithoutExtension(file);
				try
				{
					string text = File.ReadAllText(file);
					RcCatalogEntry e = Parse(id, text, file);
					if (e.Status == "active") result.Add(e);
				}
				catch
				{
					// One unreadable RC file must never stall the review window.
				}
			}
			return result;
		}
	}

	public static class ScenarioProbeCatalog
	{
		public const string GroupCombatStatus = "Combat - 投射物与状态结算";
		public const string GroupCombatStageBury = "Combat - Stage / Bury / 触发";
		public const string GroupPhase = "Phase Transition & End";
		public const string GroupShopRerollBuy = "Shop - 刷新与购买";
		public const string GroupShopHudText = "Shop - HUD 与文本";

		private static readonly List<ScenarioProbeSpec> _specs = BuildSpecs();
		private static readonly Dictionary<string, ScenarioProbeSpec> _byId = _specs.ToDictionary(s => s.Id, StringComparer.Ordinal);

		public static IReadOnlyList<ScenarioProbeSpec> All => _specs;

		public static ScenarioProbeSpec Find(string id)
		{
			if (string.IsNullOrEmpty(id)) return null;
			return _byId.TryGetValue(id, out ScenarioProbeSpec spec) ? spec : null;
		}

		private static RequestCondition Req(AnimationRequestType type, string[] targets = null, int minProj = 1, bool customEnd = false, int minTargets = 0)
		{
			return new RequestCondition
			{
				Type = type,
				TargetCardTypeIds = targets != null ? targets.ToList() : null,
				MinProjectileCount = minProj,
				RequireCustomProjectileEnd = customEnd,
				MinTargetCount = minTargets
			};
		}

		private static ScenarioProbeSpec Rec(string id, string rcId, string group, RecorderCondition cond, double window = 2.0, double cooldown = 3.0, RecorderCondition linked = null)
		{
			return new ScenarioProbeSpec
			{
				Id = id,
				SourceRcId = rcId,
				Group = group,
				Domain = ScenarioProbeDomain.CombatRecorder,
				Recorder = cond,
				LinkedChildRecorder = linked,
				WindowSeconds = window,
				CooldownSeconds = cooldown
			};
		}

		private static ScenarioProbeSpec Shop(string id, string rcId, string group, ShopProbeKind kind, double cooldown = 1.0)
		{
			return new ScenarioProbeSpec
			{
				Id = id,
				SourceRcId = rcId,
				Group = group,
				Domain = ScenarioProbeDomain.ShopState,
				ShopKind = kind,
				CooldownSeconds = cooldown,
				WindowSeconds = 3.0
			};
		}

		private static List<ScenarioProbeSpec> BuildSpecs()
		{
			var list = new List<ScenarioProbeSpec>
			{
				Rec("combat.premature.consume_ju_on_stage", "RC-20260613-row20", GroupCombatStatus,
					new RecorderCondition
					{
						SourceCardTypeIds = new List<string> { "PREMATURE" },
						EffectTypeNames = new List<string> { "CurseEffect", "StageEffect" },
						SourceWasInRevealZone = true,
						RequiredRequests = new List<RequestCondition>
						{
							Req(AnimationRequestType.StatusEffectProjectile, new[] { "JU_ON" }, 1, true),
							Req(AnimationRequestType.PopUpBatch),
							Req(AnimationRequestType.SlotInBatch)
						}
					}, 2.0, 3.0),

				Rec("combat.dr_manhattan.consume_to_pos", "RC-20260612-row16", GroupCombatStatus,
					new RecorderCondition
					{
						SourceCardTypeIds = new List<string> { "DR_MANHATTAN" },
						EffectTypeNames = new List<string> { "ConsumeStatusEffect" },
						SourceWasInRevealZone = true,
						RequiredRequests = new List<RequestCondition>
						{
							Req(AnimationRequestType.PopUp, new[] { "DR_MANHATTAN" }),
							Req(AnimationRequestType.StatusEffectProjectile, new[] { "DR_MANHATTAN" }, 1, true),
							Req(AnimationRequestType.SlotIn, new[] { "DR_MANHATTAN" })
						}
					}, 2.0, 3.0),

				Rec("combat.crow_crowd.transfer_to_curse", "RC-20260613-row21", GroupCombatStatus,
					new RecorderCondition
					{
						SourceCardTypeIds = new List<string> { "CROW_CROWD" },
						EffectTypeNames = new List<string> { "TransferStatusEffectEffect" },
						RequiredRequests = new List<RequestCondition>
						{
							Req(AnimationRequestType.PopUpBatch),
							Req(AnimationRequestType.StatusEffectProjectile, new[] { "JU_ON" }),
							Req(AnimationRequestType.SlotInBatch)
						}
					}),

				Rec("combat.power_siphoner.transfer_to_self", "RC-20260613-row22", GroupCombatStatus,
					new RecorderCondition
					{
						SourceCardTypeIds = new List<string> { "POWER_SIPHONER" },
						EffectTypeNames = new List<string> { "TransferStatusEffectEffect" },
						RequiredRequests = new List<RequestCondition>
						{
							Req(AnimationRequestType.PopUpBatch),
							Req(AnimationRequestType.StatusEffectProjectile, new[] { "POWER_SIPHONER" }),
							Req(AnimationRequestType.SlotInBatch)
						}
					}),

				Rec("combat.transfer.status_text_at_spawn", "RC-20260621-row34", GroupCombatStatus,
					new RecorderCondition
					{
						SourceCardTypeIds = new List<string> { "CROW_CROWD", "POWER_SIPHONER" },
						EffectTypeNames = new List<string> { "TransferStatusEffectEffect" },
						RequiredRequests = new List<RequestCondition>
						{
							new RequestCondition
							{
								Type = AnimationRequestType.StatusEffectChange,
								RequireApplyDisplayDeltaOnSpawn = true,
								RequireDeferDisplayCommit = true,
								RequireNegativeStatusDelta = true,
								MinProjectileCount = 1
							},
							Req(AnimationRequestType.StatusEffectProjectile)
						}
					}),

				Rec("combat.weapon_spirit.gain_reaction", "RC-20260620-row29-l109", GroupCombatStatus,
					new RecorderCondition
					{
						SourceCardTypeIds = new List<string> { "WEAPON_SPIRIT" },
						EffectTypeNames = new List<string> { "AttackGainReactionEffect" },
						SourceWasInRevealZone = false,
						RequiredRequests = new List<RequestCondition>
						{
							Req(AnimationRequestType.PopUpBatch),
							Req(AnimationRequestType.StatusEffectProjectile),
							Req(AnimationRequestType.SlotInBatch)
						}
					}),

				Rec("combat.unfinished_robot.double_self_power", "RC-20260702-row42", GroupCombatStatus,
					new RecorderCondition
					{
						SourceCardTypeIds = new List<string> { "UNFINISHED_ROBOT" },
						EffectObjectName = "double self power",
						EffectTypeNames = new List<string> { "AttackGiverEffect" },
						SourceWasInRevealZone = true,
						RequiredRequests = new List<RequestCondition>
						{
							Req(AnimationRequestType.PopUpBatch, new[] { "UNFINISHED_ROBOT" }),
							Req(AnimationRequestType.StatusEffectProjectile, new[] { "UNFINISHED_ROBOT" }),
							Req(AnimationRequestType.SlotInBatch, new[] { "UNFINISHED_ROBOT" })
						}
					}),

				Rec("combat.attack_times.projectile_grant", "RC-20260912-row97", GroupCombatStatus,
					new RecorderCondition
					{
						SourceCardTypeIds = new List<string> { "COMBO_GRANTER", "BATTLE_HORN" },
						EffectTypeNames = new List<string> { "AttackTimesGiverEffect" },
						RequiredRequests = new List<RequestCondition>
						{
							Req(AnimationRequestType.StatusEffectProjectile),
							new RequestCondition { Type = AnimationRequestType.AttackChange, RequireAttackTimesChange = true }
						}
					}),

				Rec("combat.rift_insect.add_temp_pop_slot", "RC-20260717-row48", GroupCombatStatus,
					new RecorderCondition
					{
						SourceCardTypeIds = new List<string> { "RIFT_INSECT" },
						EffectTypeNames = new List<string> { "AddTempCard" },
						RequiredRequests = new List<RequestCondition>
						{
							Req(AnimationRequestType.MoveToPopUpPosition),
							Req(AnimationRequestType.SlotIn)
						}
					}),

				Rec("combat.rift_priest.two_tokens_pop_slot", "RC-20260912-row95", GroupCombatStatus,
					new RecorderCondition
					{
						SourceCardTypeIds = new List<string> { "RIFT_PRIEST" },
						EffectTypeNames = new List<string> { "AddTempCard" },
						SourceWasInRevealZone = true,
						RequiredRequests = new List<RequestCondition>
						{
							new RequestCondition { Type = AnimationRequestType.MoveToPopUpPosition, RequestQuantity = 2 },
							new RequestCondition { Type = AnimationRequestType.SlotIn, RequestQuantity = 2 }
						}
					}, 2.0, 4.0),

				Rec("combat.premature.curse_layers_to_consume_pos", "RC-20260613-row19", GroupCombatStatus,
					new RecorderCondition
					{
						SourceCardTypeIds = new List<string> { "PREMATURE" },
						EffectTypeNames = new List<string> { "CurseEffect" },
						RequiredRequests = new List<RequestCondition>
						{
							Req(AnimationRequestType.PopUpBatch),
							Req(AnimationRequestType.StatusEffectProjectile, new[] { "JU_ON" }, 2, true),
							Req(AnimationRequestType.SlotInBatch)
						}
					}),

				Rec("combat.power_craver.self_amplify_pop_projectile", "RC-20260620-row30-l110", GroupCombatStatus,
					new RecorderCondition
					{
						SourceCardTypeIds = new List<string> { "POWER_CRAVER" },
						EffectTypeNames = new List<string> { "AttackGainReactionEffect" },
						RequiredRequests = new List<RequestCondition>
						{
							Req(AnimationRequestType.PopUpBatch, new[] { "POWER_CRAVER" }),
							Req(AnimationRequestType.StatusEffectProjectile, new[] { "POWER_CRAVER" }),
							Req(AnimationRequestType.SlotInBatch, new[] { "POWER_CRAVER" })
						}
					}),

				Rec("combat.attack_times.multi_segment_no_jump", "RC-20261206-row170", GroupCombatStatus,
					new RecorderCondition
					{
						EffectTypeNames = new List<string> { "AttackTimesGiverEffect" },
						RequiredRequests = new List<RequestCondition>
						{
							Req(AnimationRequestType.StatusEffectProjectile),
							new RequestCondition { Type = AnimationRequestType.AttackChange, RequireAttackTimesChange = true }
						}
					}),

				Rec("combat.spike_skeleton.off_reveal_attack", "RC-20260802-row65-l73", GroupCombatStageBury,
					new RecorderCondition
					{
						SourceCardTypeIds = new List<string> { "SPIKE_SKELETON" },
						EffectTypeNames = new List<string> { "AttackEffect" },
						SourceWasInRevealZone = false,
						RequiredRequests = new List<RequestCondition> { Req(AnimationRequestType.Attack) }
					}),

				Rec("combat.booster_stage_goblin.off_reveal_attack", "RC-20260702-row41", GroupCombatStageBury,
					new RecorderCondition
					{
						SourceCardTypeIds = new List<string> { "BOOSTER" },
						EffectObjectName = "stage friendly",
						EffectTypeNames = new List<string> { "StageEffect" },
						SourceWasInRevealZone = false,
						RequiredRequests = new List<RequestCondition> { Req(AnimationRequestType.MoveToTopPopUpBatch, null, 1, false, 1) }
					}, 4.0, 4.0,
					new RecorderCondition
					{
						SourceCardTypeIds = new List<string> { "GOBLIN_CHARGE_TEAM" },
						EffectTypeNames = new List<string> { "AttackEffect" },
						SourceWasInRevealZone = false,
						RequiredRequests = new List<RequestCondition> { Req(AnimationRequestType.Attack) }
					}),

				Rec("combat.booster.post_shuffle_stage_arc", "RC-20260608-row10", GroupCombatStageBury,
					new RecorderCondition
					{
						SourceCardTypeIds = new List<string> { "BOOSTER" },
						EffectObjectName = "stage friendly",
						EffectTypeNames = new List<string> { "StageEffect" },
						SourceWasInRevealZone = false,
						RequiredRequests = new List<RequestCondition> { Req(AnimationRequestType.MoveToTopPopUpBatch, null, 1, false, 1) }
					}),

				Rec("combat.grave_punch.bury_batch_curve", "RC-20260717-row45", GroupCombatStageBury,
					new RecorderCondition
					{
						SourceCardTypeIds = new List<string> { "GRAVE_PUNCH" },
						EffectObjectName = "bury",
						EffectTypeNames = new List<string> { "BuryEffect" },
						RequiredRequests = new List<RequestCondition> { Req(AnimationRequestType.MoveToBottomBatch) }
					}),

				Rec("combat.booster.bury_batch_z", "RC-20260614-row23", GroupCombatStageBury,
					new RecorderCondition
					{
						SourceCardTypeIds = new List<string> { "BOOSTER" },
						EffectObjectName = "bury friendly",
						EffectTypeNames = new List<string> { "BuryEffect" },
						RequiredRequests = new List<RequestCondition> { Req(AnimationRequestType.MoveToBottomBatch) }
					}),

				Rec("combat.deathbed_grant.driver_strike", "RC-20260917-row104", GroupCombatStageBury,
					new RecorderCondition
					{
						SourceCardTypeIds = new List<string> { "DEATHBED_GRANT" },
						EffectTypeNames = new List<string> { "BuriedCreatureAttackEffect" },
						SourceWasInRevealZone = false,
						RequiredRequests = new List<RequestCondition> { Req(AnimationRequestType.PopUp, new[] { "DEATHBED_GRANT" }) }
					}, 5.0, 4.0,
					new RecorderCondition
					{
						EffectTypeNames = new List<string> { "AttackEffect" },
						SourceWasInRevealZone = false,
						RequiredRequests = new List<RequestCondition> { Req(AnimationRequestType.Attack) }
					}),

				new ScenarioProbeSpec
				{
					Id = "phase.relic_white_banner.after_shuffle",
					SourceRcId = "RC-20260911-row93",
					Group = GroupPhase,
					Domain = ScenarioProbeDomain.CombatSequence,
					WindowSeconds = 4.0,
					CooldownSeconds = 4.0,
					Sequence = new SequenceSpec
					{
						FirstRequestType = AnimationRequestType.Shuffle,
						SequenceWindowSeconds = 4.0,
						SecondRecorder = new RecorderCondition
						{
							SourceCardTypeIds = new List<string> { "RELIC_WHITE_BANNER" },
							EffectObjectName = "stage max attack friendly on round start",
							EffectTypeNames = new List<string> { "StageEffect" },
							RequiredRequests = new List<RequestCondition> { Req(AnimationRequestType.MoveToTopPopUpBatch, null, 1, false, 1) }
						}
					}
				},

				new ScenarioProbeSpec
				{
					Id = "phase.combat_exit.waits_for_animations",
					SourceRcId = "RC-20260619-row26",
					Group = GroupPhase,
					Domain = ScenarioProbeDomain.PhaseEdge,
					WindowSeconds = 3.0,
					CooldownSeconds = 4.0,
					HasPhaseFrom = true,
					PhaseFromValue = EnumStorage.GamePhase.Combat,
					RequireAnimationsBeforeCleanEdge = true
				},

				Shop("shop.reroll.counter_delta", "RC-20260929-row121", GroupShopRerollBuy, ShopProbeKind.Reroll, 0.5),
				Shop("shop.buy.deck_slot_meter", "RC-20261206-row169", GroupShopRerollBuy, ShopProbeKind.BuyDeckSlotMeter, 0.5),
				Shop("shop.buy.occupying_shelf_card", "RC-20260921-row109", GroupShopRerollBuy, ShopProbeKind.BuyOccupyingCard, 0.5),
				Shop("shop.buy.utility_passive", "RC-20261206-row172", GroupShopRerollBuy, ShopProbeKind.BuyUtilityPassive, 0.5),

				new ScenarioProbeSpec
				{
					Id = "shop.shelf.contains_goblin_charge",
					SourceRcId = "RC-20260630-row33-l139",
					Group = GroupShopHudText,
					Domain = ScenarioProbeDomain.ShopState,
					ShopKind = ShopProbeKind.ShelfContainsCard,
					ShopCardTypeIds = new List<string> { "GOBLIN_CHARGE_TEAM" },
					AdvisoryKind = ProbeAdvisoryKind.ShelfDamagePlaceholder,
					WindowSeconds = 5.0,
					CooldownSeconds = 15.0
				},

				new ScenarioProbeSpec
				{
					Id = "shop.buy.shelf_row0_on_four",
					SourceRcId = "RC-20260911-row92",
					Group = GroupShopRerollBuy,
					Domain = ScenarioProbeDomain.ShopState,
					ShopKind = ShopProbeKind.BuyShelfSlotIndex,
					ShelfIndexMin = 0,
					ShelfIndexMax = 2,
					ShelfSizeBefore = 4,
					WindowSeconds = 2.0,
					CooldownSeconds = 0.5
				}
			};
			return list;
		}
	}
}
