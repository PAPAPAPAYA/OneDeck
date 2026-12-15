using System;
using System.Collections.Generic;
using DefaultNamespace.Managers;
using UnityEngine;
using UnityEngine.Serialization;

public class CardScript : MonoBehaviour
{
	[Header("Card Info")]
	[HideInInspector]
	public int cardID;
	[Tooltip("Unique identifier for card type, used for win rate statistics (renaming does not affect)")]
	public string cardTypeID;
	[Tooltip("Display name for this card. If left empty, the GameObject name will be used.")]
	public string displayName;
	[TextArea]
	public string cardDesc;
	public EnumStorage.Rarity rarity;
	[Tooltip("Shop roll weight multiplier for this specific card. Applied on top of rarity weight. 1 = default, 0 = never appears, 2 = twice as likely")]
	public float shopRollWeightMultiplier = 1f;

	[Header("Card Art (v13)")]
	[Tooltip("Per-card face art shown when this card is owned by the player. Null falls back to the shared physical-card template sprite")]
	public Sprite ownerCardFaceSprite;
	[Tooltip("Per-card face art shown when this card is owned by the opponent. Null falls back to the shared physical-card template sprite")]
	public Sprite opponentCardFaceSprite;

	public string GetDisplayName()
	{
		return string.IsNullOrEmpty(displayName) ? gameObject.name : displayName;
	}
	[FormerlySerializedAs("takeUpSpace")]
	[Tooltip("Whether this card exists as a physical deck card: shown in the shop deck band, sellable, instantiated into the combat deck")]
	public bool physicalDeckCard = true;
	[Tooltip("Whether buying this card consumes a deckSize slot. Slot-free cards (utility passives) skip the buy-capacity check but stay physical")]
	public bool occupiesDeckSlot = true;
	[Tooltip("Whether this is the round start marker card (Start Card)")]
	public bool isStartCard = false;
	
	public bool IsNeutralCard => isStartCard;
	
	public bool CanBeAffectedByEffects => !IsNeutralCard && myStatusRef != null;
	
	[HideInInspector]
	public bool isMinion = false;
	[HideInInspector]
	public PlayerStatusSO myStatusRef;
	[HideInInspector]
	public PlayerStatusSO theirStatusRef;
	[Header("Status Effects")]
	public List<EnumStorage.StatusEffect> myStatusEffects;
	public List<EnumStorage.StatusEffect> displayMyStatusEffects;
	private bool _hasDisplaySnapshot = false;
	[Header("Tags")]
	public List<EnumStorage.Tag> myTags;

	[Header("Life")]
	[Tooltip("How many times this card may be revealed per round. 0 = current behavior (once per round).")]
	public int lifeMax = 0;
	[HideInInspector]
	public int currentLife = 0;

	[Header("Attack")]
	[Tooltip("Base attack printed on the card face (per-prefab constant).")]
	public int printedAttack;
	[Tooltip("Permanent attack growth (merges the former Power / attack-growth mechanic). Persists across rounds within a combat; not persisted across combats.")]
	[HideInInspector]
	public int attackGrowth;
	[Tooltip("This-round temporary attack modifier (e.g. -2 this round). Cleared at each round start.")]
	[HideInInspector]
	public int attackModThisRound;
	[Tooltip("Permanent extra attack segments (attack +N times). Stackable; preserved through bury/stage.")]
	public int extraAttackTimes;
	[Tooltip("This-round extra attack segments (attack +N times this round). Cleared at each round start.")]
	[HideInInspector]
	public int attackTimesModThisRound;

	/// <summary>
	/// Card type (plans/plan-card-type-status-2026-09-02.md; Status -> Token rename in
	/// plans/plan-cardtype-shiti-xianxiang-2026-09-14.md): Creature = attack-bearing creature
	/// (invariant: creature ⟺ ATK column non-empty); Token = token derivatives
	/// (believer RIFT + curse JU_ON) — NOT creatures, they drop out of every creature
	/// predicate (bury-N-creatures, BATTLE_HORN aura, ...).
	/// Explicit field — never inferred from components.
	/// </summary>
	public EnumStorage.CardType cardType = EnumStorage.CardType.None;

	public bool IsCreature => cardType == EnumStorage.CardType.Creature;

	/// <summary>
	/// Passive marker: never revealed, immovable, excluded from movement-effect selection pools.
	/// </summary>
	public bool isPassive = false;

	/// <summary>
	/// Revive-pool type wildcard (fatigue loop-breaker ammo, 2026-09-16,
	/// plans/plan-fatigue-revive-wildcard-2026-09-16.md): the carrier passes any
	/// ReviveEffect CreatureFilter type line, so infinite revive loops keep surfacing
	/// fatigue cards and re-pay the fatigue damage on every re-reveal. Consulted ONLY
	/// by ReviveEffect.PassesPredicateFilters; Bury/Stage filters, creature auras,
	/// damage predicates and face/tooltip display are untouched.
	/// </summary>
	[Tooltip("ReviveEffect pool wildcard: passes any CreatureFilter type line (revive gate only).")]
	public bool wildcardTypeFilter = false;

	[Header("Utility Passive")]
	public EnumStorage.UtilityKind utilityKind = EnumStorage.UtilityKind.None;
	[Tooltip("Generic param slot 1, meaning depends on utilityKind: Income = payday bonus, RerollDiscount = gold off, OddsUtility = board chance percent, ...")]
	public int utilityValue;
	[Tooltip("Generic param slot 2, meaning depends on utilityKind: RaritySlotR/ReservedTag = guaranteed once per N boards, RerollDiscount = once per N rerolls, ...")]
	public int utilityValue2;
	[Tooltip("RarityWeight only: per-rarity weight multiplier applied on top of the session table. Missing rarity = unchanged. Multiple weight cards multiply per rarity.")]
	public List<UtilityRarityWeightMult> utilityRarityWeightMults = new List<UtilityRarityWeightMult>();
	[Tooltip("ReservedTag only: the tag this card's guaranteed slot rolls for.")]
	public EnumStorage.Tag reservedTag = EnumStorage.Tag.None;

	[Serializable]
	public class UtilityRarityWeightMult
	{
		public EnumStorage.Rarity rarity;
		public float mult = 1f;
	}

	[System.NonSerialized]
	private Func<int> _attackResolver;

	[System.NonSerialized]
	private bool _resolvingAttack;

	[System.NonSerialized]
	private int? _displayAttack;

	[System.NonSerialized]
	private int? _displayAttackTimes;

	[HideInInspector]
	public int attackSnapshotValue = -1;

	/// <summary>
	/// Whether this card holds the attack attribute (attack participates in damage settlement).
	/// Drives the mixed Power+attack invariant check; independent of face display.
	/// </summary>
	public bool HasAttackAttribute => _attackResolver != null || printedAttack != 0 || attackGrowth != 0 || attackModThisRound != 0 || extraAttackTimes != 0 || attackTimesModThisRound != 0;

	[Tooltip("Show the attack value on the face even at 0 (JU_ON curse token — 2026-09-02 ruling, carried by this flag since the 2026-09-14 Status -> Token rename).")]
	public bool alwaysShowAttack = false;

	public bool HasAttackDisplay => cardType == EnumStorage.CardType.Creature || HasAttackAttribute || alwaysShowAttack;

	/// <summary>
	/// Deck-resident shop utility passive: no combat-time effect chain, so excluded from
	/// result-screen per-card stats (they would only ever be all-zero rows). Deck-slot
	/// purchase cards never enter the deck, so they need no flag.
	/// </summary>
	public bool IsUtilityPassive => isPassive && utilityKind != EnumStorage.UtilityKind.None;

	/// <summary>
	/// Single settlement entry point. Precedence: attack snapshot > curse override >
	/// dynamic resolver > base + growth + this-round mod (+ grave aura), floored at 0.
	/// The 0 floor (2026-12-06 ruling) makes negative attack an illegal state: weaken /
	/// steal ticks keep writing raw values into the ledgers (debt semantics — a later
	/// buff must repay the debt before the effective total rises), only the read is
	/// clamped. A write-port budget clamp cannot guarantee this invariant: a tick that
	/// is legal while a grave aura is armed exposes a negative raw total once the aura
	/// expires at round reset.
	/// </summary>
	public int GetAttack()
	{
		int value;
		if (attackSnapshotValue >= 0)
		{
			value = attackSnapshotValue;
		}
		else
		{
			// RELIC_GRAVE_CURSE override — see GetCurseAttackOverride. Its -1 is the
			// inactive sentinel and must stay ahead of the floor below (flooring it
			// would turn "inactive" into "attack 0" and short-circuit the plain sum).
			int curseOverride = GetCurseAttackOverride();
			if (curseOverride >= 0)
			{
				value = curseOverride;
			}
			else if (_attackResolver == null)
			{
				value = printedAttack + attackGrowth + attackModThisRound + GetGraveCreatureAttackAura();
			}
			// Cycle cut: a reentry while this card's own resolver is still on the stack (a resolver
			// graph reading this card's attack, e.g. two FriendlyCardTotal carriers reading each
			// other) resolves to the base attack instead of recursing forever. The flag is cleared
			// even if the resolver throws.
			else if (_resolvingAttack)
			{
				value = printedAttack + attackGrowth + attackModThisRound;
			}
			else
			{
				_resolvingAttack = true;
				try { value = _attackResolver() + GetGraveCreatureAttackAura(); }
				finally { _resolvingAttack = false; }
			}
		}
		return value < 0 ? 0 : value;
	}

	/// <summary>
	/// RELIC_GRAVE_CURSE override: -1 when not applicable, otherwise the armed side's graveyard
	/// card count (index below the start card, all cards — creatures and non-creatures).
	/// A side's flag arms the override for the OPPOSITE side's curse card.
	/// </summary>
	private int GetCurseAttackOverride()
	{
		var tracker = ValueTrackerManager.me;
		var cm = CombatManager.Me;
		if (tracker == null || cm == null || myStatusRef == null || cm.ownerPlayerStatusRef == null) return -1;
		var storage = GameEventStorage.me;
		if (storage == null || storage.curseCardTypeID == null || string.IsNullOrEmpty(storage.curseCardTypeID.value)) return -1;
		if (cardTypeID != storage.curseCardTypeID.value) return -1;
		if (myStatusRef == cm.ownerPlayerStatusRef)
		{
			if (cm.enemyPlayerStatusRef == null) return -1;
			var enemyFlag = tracker.curseAttackOverrideEnemyThisRoundRef;
			if (enemyFlag == null || enemyFlag.value <= 0) return -1;
			return CountGraveyardCardsOf(cm.enemyPlayerStatusRef);
		}
		var ownerFlag = tracker.curseAttackOverrideOwnerThisRoundRef;
		if (ownerFlag == null || ownerFlag.value <= 0) return -1;
		return CountGraveyardCardsOf(cm.ownerPlayerStatusRef);
	}

	/// <summary>
	/// Count cards of the given side resting in the graveyard (index below the start card).
	/// Utility passives are excluded (plan step 6 audit): they rest on the grave side but never
	/// fight - counting them would silently feed the enemy RELIC_GRAVE_CURSE override per
	/// purchased utility card. NOTE: ValueTrackerManager's inGrave counters and the deck-population
	/// axis (ownerCardCountInDeck) still count passives by design ("occupies a slot = population").
	/// </summary>
	private int CountGraveyardCardsOf(PlayerStatusSO side)
	{
		var cm = CombatManager.Me;
		if (cm == null || side == null) return 0;
		var deck = cm.combinedDeckZone;
		if (deck == null) return 0;
		int startCardIndex = -1;
		for (int i = 0; i < deck.Count; i++)
		{
			var cardScript = deck[i].GetComponent<CardScript>();
			if (cardScript != null && cardScript.isStartCard) { startCardIndex = i; break; }
		}
		if (startCardIndex < 0) return 0;
		int count = 0;
		for (int i = 0; i < startCardIndex; i++)
		{
			var cardScript = deck[i].GetComponent<CardScript>();
			if (cardScript == null) continue;
			if (cardScript.myStatusRef != side) continue;
			if (CombatManager.ShouldSkipEffectProcessing(cardScript)) continue;
			if (cardScript.IsUtilityPassive) continue;
			count++;
		}
		return count;
	}

	/// <summary>
	/// RELIC_GRAVE_LORD (4.0 step-5): friendly creatures resting in the graveyard (index below
	/// the start card) get +N attack from their side's per-round grave aura. 0 outside combat.
	/// </summary>
	private int GetGraveCreatureAttackAura()
	{
		if (!IsCreature) return 0;
		var tracker = ValueTrackerManager.me;
		var cm = CombatManager.Me;
		if (tracker == null || cm == null || myStatusRef == null) return 0;
		var deck = cm.combinedDeckZone;
		if (deck == null) return 0;

		int myIndex = deck.IndexOf(gameObject);
		if (myIndex < 0) return 0;
		int startCardIndex = -1;
		for (int i = 0; i < deck.Count; i++)
		{
			var cardScript = deck[i].GetComponent<CardScript>();
			if (cardScript != null && cardScript.isStartCard) { startCardIndex = i; break; }
		}
		if (startCardIndex < 0 || myIndex >= startCardIndex) return 0;

		var aura = myStatusRef == cm.ownerPlayerStatusRef
			? tracker.graveCreatureAuraOwnerThisRoundRef
			: tracker.graveCreatureAuraEnemyThisRoundRef;
		return aura != null ? aura.value : 0;
	}

	public void SetAttackResolver(Func<int> resolver)
	{
		_attackResolver = resolver;
	}

	/// <summary>
	/// True when GetAttack() resolves through a branch that does NOT absorb attackGrowth /
	/// attackModThisRound (snapshot hold / dynamic resolver / curse override). Every buff
	/// write path gates on this, so a masked card never gains, shows, or loses a value it
	/// will never deal (plan-attack-buff-consistency-2026-11-26).
	/// </summary>
	public bool IgnoresAttackBuffs =>
		attackSnapshotValue >= 0 || _attackResolver != null || GetCurseAttackOverride() >= 0;

	/// <summary>
	/// Attack value for display. Returns the frozen snapshot while a display snapshot is
	/// active (logic phase / animation playback), otherwise the live GetAttack() — so the
	/// card face never jumps at logic time (attack changes commit per animation request).
	/// Masked cards (IgnoresAttackBuffs) bypass the snapshot entirely: the face always
	/// reads live GetAttack(), so back-derived baselines and AttackChange deltas cannot
	/// put a value the settlement will never deal onto the face.
	/// </summary>
	public int GetAttackForDisplay()
	{
		if (IgnoresAttackBuffs) return GetAttack();
		// Floor the frozen read too (same 0 floor as GetAttack): the playback baseline is
		// back-derived linearly (RecorderAnimationPlayer: GetAttack() - pendingDeltas), so
		// _displayAttack itself can go negative while the ledger walk stays correct. The
		// stored value stays raw — only the read is clamped, so per-request delta stepping
		// keeps its exact arithmetic.
		int frozen = _displayAttack ?? GetAttack();
		return frozen < 0 ? 0 : frozen;
	}

	/// <summary>
	/// Card-face x±y split (2026-12-06): base = printedAttack, modifier = effective
	/// post-base delta (growth + this-round mod + grave aura) back-derived from the
	/// already-floored display total. Takes the total in (call GetAttackForDisplay once
	/// at the caller) so per-frame face refresh does not re-run the aura/curse scans.
	/// Returns false for masked cards (IgnoresAttackBuffs: dynamic resolver / snapshot
	/// hold / curse override) — their buff writes are gated off, so the face prints the
	/// plain total; out values are normalized to base=total, modifier=0 so cache keys
	/// stay distinct from an unmasked card that happens to sum to the same total.
	/// </summary>
	public bool TryGetAttackSplitForDisplay(int displayAttack, out int baseAttack, out int modifier)
	{
		if (IgnoresAttackBuffs)
		{
			baseAttack = displayAttack;
			modifier = 0;
			return false;
		}
		baseAttack = printedAttack;
		modifier = displayAttack - printedAttack;
		return true;
	}

	/// <summary>
	/// Apply a signed attack delta to the frozen display value (attack-attribute counterpart
	/// of ApplyDisplayDelta). Commits happen as AttackChange requests play; the display
	/// snapshot is cleared by CommitDisplayState so the face falls back to live GetAttack().
	/// No-op for masked cards (hygiene — the read-port guard above is the load-bearing check;
	/// this keeps _displayAttack free of phantom deltas for masked cards).
	/// </summary>
	public void CommitAttackDisplayDelta(int delta)
	{
		if (IgnoresAttackBuffs) return;
		_displayAttack = (_displayAttack ?? GetAttack()) + delta;
	}

	/// <summary>xN-badge counterpart of GetAttackForDisplay (same snapshot rule, same reason).</summary>
	public int GetAttackTimesForDisplay()
	{
		return _displayAttackTimes ?? GetAttackTimes();
	}

	/// <summary>xN-badge counterpart of CommitAttackDisplayDelta.</summary>
	public void CommitAttackTimesDisplayDelta(int delta)
	{
		_displayAttackTimes = (_displayAttackTimes ?? GetAttackTimes()) + delta;
	}

	public static CardScript FindCardWithMaxAttack(List<GameObject> deck, GameObject revealZone, Predicate<CardScript> filter)
	{
		return FindCardWithExtremeAttack(deck, revealZone, filter, preferMax: true);
	}

	public static CardScript FindCardWithMinAttack(List<GameObject> deck, GameObject revealZone, Predicate<CardScript> filter)
	{
		return FindCardWithExtremeAttack(deck, revealZone, filter, preferMax: false);
	}

	private static CardScript FindCardWithExtremeAttack(List<GameObject> deck, GameObject revealZone, Predicate<CardScript> filter, bool preferMax)
	{
		var candidates = new List<CardScript>();
		if (deck != null)
		{
			foreach (var cardObj in deck)
			{
				if (cardObj == null) continue;
				var cardScript = cardObj.GetComponent<CardScript>();
				if (cardScript == null || (filter != null && !filter(cardScript))) continue;
				candidates.Add(cardScript);
			}
		}
		if (revealZone != null)
		{
			var revealCardScript = revealZone.GetComponent<CardScript>();
			if (revealCardScript != null && !candidates.Contains(revealCardScript) &&
			    (filter == null || filter(revealCardScript)))
			{
				candidates.Add(revealCardScript);
			}
		}
		if (candidates.Count == 0) return null;

		int extreme = preferMax ? int.MinValue : int.MaxValue;
		foreach (var card in candidates)
		{
			int attack = card.GetAttack();
			if (preferMax ? attack > extreme : attack < extreme) extreme = attack;
		}

		var tied = new List<CardScript>();
		foreach (var card in candidates)
		{
			if (card.GetAttack() == extreme) tied.Add(card);
		}

		tied = UtilityFuncManagerScript.ShuffleList(tied);
		return tied.Count > 0 ? tied[0] : null;
	}

	/// <summary>
	/// Permanent attack change (enhance / weaken / transfer / siphon). Stackable, kept until combat ends.
	/// No-op for masked cards (IgnoresAttackBuffs): their settlement never absorbs growth, so
	/// the ledger must stay 0 — this keeps the enhancedOnly / onlyEnhanced predicates correct
	/// without touching their read sites and leaves no hidden residue behind if the resolver
	/// later unbinds (2026-11-26 write gate).
	/// </summary>
	public void ModifyAttack(int delta)
	{
		if (IgnoresAttackBuffs) return;
		attackGrowth += delta;
	}

	public void ModifyAttackThisRound(int delta)
	{
		if (IgnoresAttackBuffs) return;
		attackModThisRound += delta;
	}

	/// <summary>
	/// Number of attack segments per attack action (1 + permanent + this-round extra segments).
	/// Creatures add their side's per-round attack-times aura (4.0 E7, BATTLE_HORN): the aura
	/// is a faction-level modifier, so creatures generated later in the same round are covered too.
	/// </summary>
	public int GetAttackTimes()
	{
		int times = 1 + extraAttackTimes + attackTimesModThisRound;
		if (IsCreature)
		{
			times += GetCreatureAttackTimesAura();
		}
		return times;
	}

	/// <summary>
	/// Faction-relative per-round creature attack-times aura (4.0 E7). 0 when the trackers are
	/// absent (shop context / headless setups without ValueTrackerManager) or outside combat.
	/// </summary>
	private int GetCreatureAttackTimesAura()
	{
		var tracker = ValueTrackerManager.me;
		if (tracker == null || CombatManager.Me == null || myStatusRef == null) return 0;
		var aura = myStatusRef == CombatManager.Me.ownerPlayerStatusRef
			? tracker.creatureAttackTimesAuraOwnerThisRoundRef
			: tracker.creatureAttackTimesAuraEnemyThisRoundRef;
		return aura != null ? aura.value : 0;
	}

	public void ModifyAttackTimes(int delta)
	{
		extraAttackTimes += delta;
	}

	public void ModifyAttackTimesThisRound(int delta)
	{
		if (delta <= 0) return;
		attackTimesModThisRound += delta;
	}

	public void ResetRoundAttackModifiers()
	{
		attackModThisRound = 0;
		attackTimesModThisRound = 0;
	}

	private string _displayCardDesc;
	[System.NonSerialized]
	private List<HPAlterEffect> _cachedHpAlterEffects;
	[System.NonSerialized]
	private Dictionary<string, HPAlterEffect> _hpAlterByKey;
	[System.NonSerialized]
	private HPAlterEffect _defaultHpAlterEffect;
	// One-shot scan gate: HPAlterEffect components are prefab-baked (there is no runtime
	// AddComponent<HPAlterEffect> path), so an empty scan result must not trigger a
	// GetComponentsInChildren rescan on every call — per-frame display callers used to pay
	// that native traversal (plus its log line) for every effect-less card, every frame.
	[System.NonSerialized]
	private bool _hpAlterCacheScanned;

	/// <summary>
	/// Capture a snapshot of current myStatusEffects for display purposes.
	/// Once snapped, GetStatusEffectsForDisplay() returns the snapshotted list
	/// until CommitDisplayState() is called (typically after animation completes).
	/// </summary>
	public void SnapshotDisplayState()
	{
		if (_hasDisplaySnapshot) return;
		if (displayMyStatusEffects == null)
			displayMyStatusEffects = new List<EnumStorage.StatusEffect>();
		displayMyStatusEffects.Clear();
		displayMyStatusEffects.AddRange(myStatusEffects);
		_displayCardDesc = ComputeDynamicCardDesc();
		_displayAttack = GetAttack();
		_hasDisplaySnapshot = true;

		TestManager.Log("[DynamicDamageDisplay] SnapshotDisplayState card=" + GetDisplayName() + " hasSnapshot=" + _hasDisplaySnapshot + " desc=[" + (_displayCardDesc ?? cardDesc) + "]");
		if (_displayCardDesc != null && ContainsAnyDamagePlaceholder(_displayCardDesc))
		{
			TestManager.LogWarning("[DynamicDamageDisplay] SnapshotDisplayState contains raw <dmg>! card=" + GetDisplayName() + " cardDesc=[" + cardDesc + "]");
		}
	}

	public void CommitDisplayState()
	{
		if (displayMyStatusEffects == null)
			displayMyStatusEffects = new List<EnumStorage.StatusEffect>();
		displayMyStatusEffects.Clear();
		displayMyStatusEffects.AddRange(myStatusEffects);
		_displayCardDesc = null;
		_displayAttack = null;
		_displayAttackTimes = null;
		_hasDisplaySnapshot = false;
	}

	/// <summary>
	/// Set the display baseline to the provided list and lock the display snapshot.
	/// Called by RecorderAnimationPlayer before playing animations so that
	/// GetStatusEffectsForDisplay() returns the state before any pending animations.
	/// attackBaseline (optional) freezes the attack print at the pre-animation value;
	/// pass null to keep the existing attack snapshot (e.g. one captured by
	/// SnapshotDisplayState for consume/transfer paths). attackTimesBaseline (optional)
	/// does the same for the attack-segment count (xN badge).
	/// </summary>
	public void SetDisplayBaseline(List<EnumStorage.StatusEffect> baseline, int? attackBaseline = null, int? attackTimesBaseline = null)
	{
		if (displayMyStatusEffects == null)
			displayMyStatusEffects = new List<EnumStorage.StatusEffect>();
		displayMyStatusEffects.Clear();
		if (baseline != null)
			displayMyStatusEffects.AddRange(baseline);
		_displayCardDesc = ComputeDynamicCardDesc(displayMyStatusEffects);
		if (attackBaseline.HasValue)
		{
			_displayAttack = attackBaseline.Value;
		}
		if (attackTimesBaseline.HasValue)
		{
			_displayAttackTimes = attackTimesBaseline.Value;
		}
		_hasDisplaySnapshot = true;

		TestManager.Log("[DynamicDamageDisplay] SetDisplayBaseline card=" + GetDisplayName() + " baselineCount=" + (baseline != null ? baseline.Count : 0) + " _displayCardDesc recomputed=[" + (_displayCardDesc ?? "null") + "]");
		if (_displayCardDesc != null && ContainsAnyDamagePlaceholder(_displayCardDesc))
		{
			TestManager.LogWarning("[DynamicDamageDisplay] SetDisplayBaseline recomputed desc still contains raw <dmg>! card=" + GetDisplayName() + " cardDesc=[" + cardDesc + "]");
		}
	}

	public void ApplyDisplayDelta(EnumStorage.StatusEffect effect, int delta)
	{
		ApplyStatusEffectDeltaToList(displayMyStatusEffects, effect, delta);
		_displayCardDesc = ComputeDynamicCardDesc(displayMyStatusEffects);
		TestManager.Log("[StatusEffectDisplay] ApplyDisplayDelta card=" + GetDisplayName() +
			" effect=" + effect + " delta=" + delta +
			" displayCount=" + (displayMyStatusEffects != null ? displayMyStatusEffects.Count : 0));
	}

	public static void ApplyStatusEffectDeltaToList(List<EnumStorage.StatusEffect> list, EnumStorage.StatusEffect effect, int delta)
	{
		if (list == null) return;
		if (delta > 0)
		{
			for (int i = 0; i < delta; i++)
				list.Add(effect);
		}
		else if (delta < 0)
		{
			for (int i = 0; i < -delta; i++)
				list.Remove(effect);
		}
	}

	public List<EnumStorage.StatusEffect> GetStatusEffectsForDisplay()
	{
		return _hasDisplaySnapshot ? displayMyStatusEffects : myStatusEffects;
	}

	public bool HasDisplaySnapshot => _hasDisplaySnapshot;

	private void CacheHpAlterEffects()
	{
		if (_hpAlterCacheScanned && _cachedHpAlterEffects != null) return;
		_hpAlterCacheScanned = true;
		HPAlterEffect[] found = GetComponentsInChildren<HPAlterEffect>(true);
		_cachedHpAlterEffects = new List<HPAlterEffect>(found != null ? found : new HPAlterEffect[0]);
		_hpAlterByKey = new Dictionary<string, HPAlterEffect>();
		_defaultHpAlterEffect = null;
		foreach (var hpAlter in _cachedHpAlterEffects)
		{
			if (hpAlter == null) continue;
			string key = hpAlter.damageDisplayKey ?? "";
			if (!string.IsNullOrEmpty(key) && key.StartsWith("dmg:"))
				key = key.Substring(4);
			if (string.IsNullOrEmpty(key))
			{
				if (_defaultHpAlterEffect == null)
					_defaultHpAlterEffect = hpAlter;
			}
			else if (!_hpAlterByKey.ContainsKey(key))
			{
				_hpAlterByKey.Add(key, hpAlter);
			}
		}
		if (_defaultHpAlterEffect == null && _cachedHpAlterEffects.Count > 0)
			_defaultHpAlterEffect = _cachedHpAlterEffects[0];
		TestManager.Log("[DynamicDamageDisplay] CacheHpAlterEffects card=" + GetDisplayName() + " go='" + gameObject.name + "' instanceID=" + gameObject.GetInstanceID() + " childCount=" + transform.childCount + " rawFound=" + (found != null ? found.Length : -1) + " cached=" + _cachedHpAlterEffects.Count + " " + GetHpAlterDiagnosticString());
	}

	private HPAlterEffect GetHpAlterEffectForPlaceholder(string key)
	{
		CacheHpAlterEffects();
		if (string.IsNullOrEmpty(key))
			return _defaultHpAlterEffect;
		HPAlterEffect result;
		if (_hpAlterByKey != null && _hpAlterByKey.TryGetValue(key, out result))
			return result;
		return null;
	}

	/// <summary>
	/// Builds a diagnostic string listing all cached HPAlterEffects and the default source.
	/// Does NOT trigger a cache rebuild to avoid recursion.
	/// </summary>
	private string GetHpAlterDiagnosticString()
	{
		int count = _cachedHpAlterEffects != null ? _cachedHpAlterEffects.Count : -1;
		System.Text.StringBuilder sb = new System.Text.StringBuilder();
		sb.Append("HPAlterCount=").Append(count);
		if (_cachedHpAlterEffects != null)
		{
			sb.Append(" [");
			for (int i = 0; i < _cachedHpAlterEffects.Count; i++)
			{
				var hpAlter = _cachedHpAlterEffects[i];
				if (hpAlter == null) continue;
				if (i > 0) sb.Append(", ");
				sb.Append("{");
				sb.Append("idx=").Append(i);
				sb.Append(" key='").Append(hpAlter.damageDisplayKey ?? "<empty>").Append("'");
				sb.Append(" baseDmg=").Append(hpAlter.baseDmg != null ? hpAlter.baseDmg.value.ToString() : "NULL");
				sb.Append(" go='").Append(hpAlter.gameObject.name).Append("'");
				sb.Append("}");
			}
			sb.Append("]");
		}
		sb.Append(" default='").Append(_defaultHpAlterEffect != null ? (_defaultHpAlterEffect.damageDisplayKey ?? "<empty>") : "NULL").Append("'");
		return sb.ToString();
	}

	public void LogDynamicDamageDiagnostics(string context)
	{
		CacheHpAlterEffects();
		string computedDesc = GetCardDescForDisplay();
		HPAlterEffect[] freshEffects = GetComponentsInChildren<HPAlterEffect>(true);
		TestManager.Log("[DynamicDamageDisplay] DIAGNOSTIC context=" + context +
			" card=" + GetDisplayName() +
			" go='" + gameObject.name + "'" +
			" instanceID=" + gameObject.GetInstanceID() +
			" childCount=" + transform.childCount +
			" freshHpAlterCount=" + (freshEffects != null ? freshEffects.Length : -1) +
			" cachedHpAlterCount=" + (_cachedHpAlterEffects != null ? _cachedHpAlterEffects.Count : -1) +
			"\ncardDesc=[" + cardDesc + "]\ncomputed=[" + computedDesc + "]\n" +
			GetHpAlterDiagnosticString());
	}

	public static bool ContainsAnyDamagePlaceholder(string desc)
	{
		return !string.IsNullOrEmpty(desc) && desc.IndexOf("<dmg") >= 0;
	}

	public string GetCardDescForDisplay()
	{
		string result = _hasDisplaySnapshot
			? (_displayCardDesc ?? ComputeDynamicCardDesc(displayMyStatusEffects))
			: ComputeDynamicCardDesc();
		return result;
	}

	/// <summary>
	/// Cheap change-detection key for <see cref="GetCardDescForDisplay"/>: folds every input the
	/// rendered description can depend on — description string identity, display snapshot,
	/// status-effect list, the dynamic-damage suffix deck counters and every HPAlterEffect's
	/// base/extra damage. An equal key means the next GetCardDescForDisplay() renders the same
	/// text, so per-frame callers can skip the (allocating) computation; CardPhysObjScript
	/// .UpdateCardDescription gates on exactly that.
	/// </summary>
	public int GetCardDescDisplayKey()
	{
		unchecked
		{
			int key = 17;
			key = key * 31 + IdentityHash(cardDesc);
			key = key * 31 + (_hasDisplaySnapshot ? 1 : 0);
			key = key * 31 + IdentityHash(_displayCardDesc);

			var displayList = _hasDisplaySnapshot ? displayMyStatusEffects : myStatusEffects;
			if (displayList != null)
			{
				key = key * 31 + displayList.Count;
				for (int i = 0; i < displayList.Count; i++)
					key = key * 31 + (int)displayList[i];
			}

			var tracker = ValueTrackerManager.me;
			if (tracker != null)
			{
				key = key * 31 + (tracker.totalPowerCountInDeckRef != null ? tracker.totalPowerCountInDeckRef.value : 0);
				key = key * 31 + (tracker.ownerCardCountInDeckRef != null ? tracker.ownerCardCountInDeckRef.value : 0);
				key = key * 31 + (tracker.enemyCardCountInDeckRef != null ? tracker.enemyCardCountInDeckRef.value : 0);
				key = key * 31 + (tracker.ownerCardsBuriedCountRef != null ? tracker.ownerCardsBuriedCountRef.value : 0);
				key = key * 31 + (tracker.enemyCardsBuriedCountRef != null ? tracker.enemyCardsBuriedCountRef.value : 0);
			}

			CacheHpAlterEffects();
			if (_cachedHpAlterEffects != null)
			{
				for (int i = 0; i < _cachedHpAlterEffects.Count; i++)
				{
					var hpAlter = _cachedHpAlterEffects[i];
					if (hpAlter == null) continue;
					key = key * 31 + (hpAlter.baseDmg != null ? hpAlter.baseDmg.value : 0);
					key = key * 31 + hpAlter.extraDmg;
				}
			}
			return key;
		}
	}

	/// <summary>Identity hash (allocation-free) for change detection on string instances.</summary>
	private static int IdentityHash(string value)
	{
		if (value == null) return 0;
		return System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(value) * 31 + value.Length;
	}

	private string ComputeDynamicCardDesc()
	{
		return ComputeDynamicCardDesc(myStatusEffects);
	}

	/// <summary>statusEffects is passed in so display snapshots and baselines stay consistent.</summary>
	private string ComputeDynamicCardDesc(List<EnumStorage.StatusEffect> statusEffects)
	{
		if (string.IsNullOrEmpty(cardDesc))
			return cardDesc;

		string desc = ReplaceDamagePlaceholders(cardDesc, statusEffects);

		if (desc.Contains("<counter>"))
		{
			int counterCount = 0;
			if (statusEffects != null)
			{
				foreach (var se in statusEffects)
				{
					if (se == EnumStorage.StatusEffect.Counter)
						counterCount++;
				}
			}

			string counterStr = counterCount > 0 ? " (-" + counterCount + ")" : "";
			desc = desc.Replace("<counter>", counterStr);
		}

		desc = ReplaceTagPlaceholders(desc);

		return AppendDynamicDamageSuffix(desc, statusEffects);
	}

	/// <summary>
	/// Replaces &lt;tag:EnumName&gt; placeholders with the tag's display name (resolved
	/// via TagTooltipDatabaseSO), so renaming a tag's display name syncs every card
	/// description. No brackets are added — authors write [ ] around the placeholder
	/// when they want the bracketed style. Unparseable placeholders are left as-is
	/// with a warning.
	/// </summary>
	private static string ReplaceTagPlaceholders(string desc)
	{
		if (string.IsNullOrEmpty(desc) || desc.IndexOf("<tag:") < 0)
			return desc;

		System.Text.StringBuilder sb = new System.Text.StringBuilder();
		int i = 0;
		while (i < desc.Length)
		{
			int start = desc.IndexOf("<tag:", i, System.StringComparison.Ordinal);
			if (start < 0)
			{
				sb.Append(desc.Substring(i));
				break;
			}

			sb.Append(desc.Substring(i, start - i));

			int end = desc.IndexOf(">", start);
			if (end < 0)
			{
				sb.Append(desc.Substring(start));
				break;
			}

			string placeholder = desc.Substring(start, end - start + 1);
			string tagName = desc.Substring(start + 5, end - start - 5);
			EnumStorage.Tag tag;
			if (System.Enum.TryParse(tagName, out tag) && System.Enum.IsDefined(typeof(EnumStorage.Tag), tag) && tag != EnumStorage.Tag.None)
			{
				sb.Append(TagTooltipDatabaseSO.GetTagDisplayName(tag));
			}
			else
			{
				TestManager.LogWarning("[TagDisplay] ReplaceTagPlaceholders could not resolve placeholder=" + placeholder);
				sb.Append(placeholder);
			}

			i = end + 1;
		}

		return sb.ToString();
	}

	private string ReplaceDamagePlaceholders(string desc, List<EnumStorage.StatusEffect> statusEffects)
	{
		if (string.IsNullOrEmpty(desc) || desc.IndexOf("<dmg") < 0)
			return desc;

		System.Text.StringBuilder sb = new System.Text.StringBuilder();
		int i = 0;
		while (i < desc.Length)
		{
			int start = desc.IndexOf("<dmg", i);
			if (start < 0)
			{
				sb.Append(desc.Substring(i));
				break;
			}

			sb.Append(desc.Substring(i, start - i));

			int end = desc.IndexOf(">", start);
			if (end < 0)
			{
				sb.Append(desc.Substring(start));
				break;
			}

			string placeholder = desc.Substring(start, end - start + 1);
			string key = "";
			if (placeholder.Length > 5 && placeholder[4] == ':')
				key = placeholder.Substring(5, placeholder.Length - 6);

			var hpAlter = GetHpAlterEffectForPlaceholder(key);
			if (hpAlter != null && hpAlter.baseDmg != null)
			{
				int baseDmg = hpAlter.baseDmg.value + hpAlter.extraDmg;
				int powerCount = 0;
				if (statusEffects != null)
				{
					foreach (var se in statusEffects)
					{
						if (se == EnumStorage.StatusEffect.Power)
							powerCount++;
					}
				}

				string dmgStr = baseDmg.ToString();
				if (powerCount > 0)
					dmgStr += " (+" + powerCount + ")";

				TestManager.Log("[DynamicDamageDisplay] ReplaceDamagePlaceholders resolved placeholder=" + placeholder + " key='" + key + "' to dmg=" + dmgStr + " on card=" + GetDisplayName());
				sb.Append(dmgStr);
			}
			else
			{
				sb.Append(placeholder);
			}

			i = end + 1;
		}

		return sb.ToString();
	}

	/// <summary>Appends the dynamic damage suffix computed from the live myStatusEffects.</summary>
	private string AppendDynamicDamageSuffix(string desc)
	{
		return AppendDynamicDamageSuffix(desc, myStatusEffects);
	}

	/// <summary>
	/// Appends a parenthesized real-time damage estimate to the description
	/// when the attached HPAlterEffect requests it.
	/// Returns the original description if no source is configured or data is unavailable.
	/// </summary>
	private string AppendDynamicDamageSuffix(string desc, List<EnumStorage.StatusEffect> statusEffects)
	{
		CacheHpAlterEffects();
		var hpAlter = _defaultHpAlterEffect;
		if (hpAlter == null)
			return desc;

		var source = hpAlter.dynamicDmgDisplaySource;
		if (source == HPAlterEffect.DynamicDmgDisplaySource.None)
			return desc;

		if (ValueTrackerManager.me == null || CombatManager.Me == null)
			return desc;

		int selfPowerCount = 0;
		if (statusEffects != null)
		{
			foreach (var se in statusEffects)
			{
				if (se == EnumStorage.StatusEffect.Power)
					selfPowerCount++;
			}
		}

		int baseValue = 0;
		switch (source)
		{
			case HPAlterEffect.DynamicDmgDisplaySource.TotalPowerCount:
				if (ValueTrackerManager.me.totalPowerCountInDeckRef != null)
					baseValue = ValueTrackerManager.me.totalPowerCountInDeckRef.value;
				break;
			case HPAlterEffect.DynamicDmgDisplaySource.FriendlyCardCount:
				if (myStatusRef == CombatManager.Me.ownerPlayerStatusRef)
				{
					if (ValueTrackerManager.me.ownerCardCountInDeckRef != null)
						baseValue = ValueTrackerManager.me.ownerCardCountInDeckRef.value;
				}
				else
				{
					if (ValueTrackerManager.me.enemyCardCountInDeckRef != null)
						baseValue = ValueTrackerManager.me.enemyCardCountInDeckRef.value;
				}
				break;
			case HPAlterEffect.DynamicDmgDisplaySource.OpponentBuriedCount:
				if (myStatusRef == CombatManager.Me.ownerPlayerStatusRef)
				{
					if (ValueTrackerManager.me.enemyCardsBuriedCountRef != null)
						baseValue = ValueTrackerManager.me.enemyCardsBuriedCountRef.value;
				}
				else
				{
					if (ValueTrackerManager.me.ownerCardsBuriedCountRef != null)
						baseValue = ValueTrackerManager.me.ownerCardsBuriedCountRef.value;
				}
				break;
		}

		int totalDmg = hpAlter.dynamicDmgDisplayMultiplyByPower
			? baseValue * (1 + selfPowerCount)
			: baseValue + selfPowerCount;

		return desc + "(当前总伤害:" + totalDmg + ")";
	}

	private void OnEnable()
	{
		cardID = CardIDRetriever.Me.RetrieveCardID();
		if (displayMyStatusEffects == null)
			displayMyStatusEffects = new List<EnumStorage.StatusEffect>();
	}
}
