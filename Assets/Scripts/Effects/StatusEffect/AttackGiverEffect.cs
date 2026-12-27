using System.Collections.Generic;
using UnityEngine;

namespace DefaultNamespace.Effects
{
	/// <summary>
	/// Attack-giver counterpart of StatusEffectGiverEffect (attack-attribute redesign).
	/// Grants permanent attack (CardScript.ModifyAttack) instead of status effect layers;
	/// the attack-gain event family, per-card stats and AttackChange animation capture all
	/// live in EffectScript.ApplyAttackCore. Target-selection helpers are inherited.
	/// </summary>
	public class AttackGiverEffect : StatusEffectGiverEffect
	{
		/// <summary>
		/// Attack granting has no status-effect receive restrictions (no stacking limit and no
		/// statusEffectToGive gate): any card may receive permanent attack. The enhancement target pool
		/// is shaped by PassesDamageFilter (IsCreature || HasAttackAttribute) / the target predicate, not by
		/// CanReceiveStatusEffect — which would otherwise always reject cards when
		/// statusEffectToGive is None (the field is meaningless for attack granting).
		/// </summary>
		protected override bool CanReceiveStatusEffect(CardScript cardScript, EnumStorage.StatusEffect effect)
		{
			return true;
		}

		public virtual void GiveSelfAttack(int amount)
		{
			if (amount <= 0) return;
			// Masked self (IgnoresAttackBuffs): ApplyAttackCore logs the immune line and
			// returns false — skip the batch capture so nothing plays.
			if (ApplyAttackCore(myCardScript, amount, statusEffectParticlePrefab, particleYOffset))
			{
				CaptureBatchStatusEffectAnimation(new List<CardScript> { myCardScript }, amount);
			}
		}

		public virtual void DoubleOwnAttack()
		{
			int currentAttack = myCardScript.GetAttack();
			if (currentAttack <= 0) return;
			if (ApplyAttackCore(myCardScript, currentAttack, statusEffectParticlePrefab, particleYOffset))
			{
				CaptureBatchStatusEffectAnimation(new List<CardScript> { myCardScript }, currentAttack);
			}
		}

		/// <summary>
		/// Give permanent attack to random friendly cards — same selection semantics as
		/// GiveStatusEffect: the friendly pool is shuffled, then one random card is picked
		/// per point of attack (the same card may be picked multiple times).
		/// </summary>
		public virtual void GiveAttack(int amount)
		{
			if (amount <= 0) return;

			var cardsToGiveTag = new List<GameObject>();
			UtilityFuncManagerScript.CopyGameObjectList(combatManager.combinedDeckZone, cardsToGiveTag, true);
			if (includeSelf) cardsToGiveTag.Add(myCard);
			if (combatManager.revealZone != null && !cardsToGiveTag.Contains(combatManager.revealZone))
			{
				if (combatManager.revealZone != myCard || includeSelf)
					cardsToGiveTag.Add(combatManager.revealZone);
			}
			cardsToGiveTag = UtilityFuncManagerScript.ShuffleList(cardsToGiveTag);
			for (var i = cardsToGiveTag.Count - 1; i >= 0; i--)
			{
				var targetCardScript = cardsToGiveTag[i].GetComponent<CardScript>();
				if (ShouldSkipCard(targetCardScript) || !MatchesTargetFilter(targetCardScript, target) ||
				    !PassesDamageFilter(targetCardScript) ||
				    targetCardScript.IgnoresAttackBuffs) // masked cards are never grant targets
					cardsToGiveTag.RemoveAt(i);
			}
			if (cardsToGiveTag.Count <= 0) return;
			if (spreadEvenly) amount = Mathf.Clamp(amount, 0, cardsToGiveTag.Count);

			var guard = CombatBudgetGuard.Me;
			int allowed = guard != null ? guard.ConsumeCascadeWorkUpTo(amount) : amount;
			if (allowed <= 0 || (guard != null && guard.CascadeWorkTripped)) return;

			var targetCards = new List<CardScript>();
			for (var i = 0; i < allowed; i++)
			{
				CardScript targetCardScript = spreadEvenly
					? cardsToGiveTag[i].GetComponent<CardScript>()
					: cardsToGiveTag[Rng.Next(RngChannel.Target, cardsToGiveTag.Count)].GetComponent<CardScript>();
				targetCards.Add(targetCardScript);
			}

			foreach (var t in targetCards)
			{
				ApplyAttackCore(t, 1, statusEffectParticlePrefab, particleYOffset);
			}

			CaptureBatchStatusEffectAnimation(targetCards, 1);
		}

		public virtual void GiveAllFriendlyAttack(int amount)
		{
			if (amount <= 0) return;

			var targetCards = CollectFriendlyCards(filterCanReceive: true, includeSelf: includeSelf);
			// Masked cards never receive attack growth — exclude them from the grant pool.
			targetCards.RemoveAll(c => c == null || c.IgnoresAttackBuffs);
			if (targetCards.Count <= 0) return;

			foreach (var card in targetCards)
			{
				ApplyAttackCore(card, amount, statusEffectParticlePrefab, particleYOffset);
			}

			CaptureBatchStatusEffectAnimation(targetCards, amount);
		}

		/// <summary>
		/// Give permanent attack to the friendly creature with the lowest attack
		/// (RELIC_TRAINER / SACRIFICE_WEAKEST; legacy POWER_TRANSFER shares this pool).
		/// Creature-only per the 4.0 "friendly creature" wording; 0-attack creatures stay
		/// eligible because the glossary counts ATK 0 as attack-bearing. Ties are random.
		/// </summary>
		public virtual void GiveFriendlyCardWithMinAttack(int amount)
		{
			if (amount <= 0) return;

			var target = CardScript.FindCardWithMinAttack(
				combatManager.combinedDeckZone,
				combatManager.revealZone,
				c => !ShouldSkipCard(c) &&
				     MatchesTargetFilter(c, this.target) &&
				     PassesDamageFilter(c) &&
				     c.myStatusRef == myCardScript.myStatusRef &&
				     c.IsCreature &&
				     !c.IgnoresAttackBuffs && // masked cards are never grant targets
				     (includeSelf || c != myCardScript));
			if (target == null) return;

			ApplyAttackCore(target, amount, statusEffectParticlePrefab, particleYOffset);
			CaptureBatchStatusEffectAnimation(new List<CardScript> { target }, amount);
		}

		public virtual void GiveAttackToLastXCards()
		{
			if (lastXCardsCount <= 0 || statusEffectLayerCount <= 0) return;
			var combinedDeck = combatManager.combinedDeckZone;
			int startIndex;
			if (combatManager.revealZone != null && combatManager.revealZone == myCard)
			{
				startIndex = combinedDeck.Count - 1;
			}
			else
			{
				int currentIndex = -1;
				for (int i = 0; i < combinedDeck.Count; i++)
				{
					if (combinedDeck[i] == myCard)
					{
						currentIndex = i;
						break;
					}
				}
				if (currentIndex < 0) return;
				startIndex = currentIndex - 1;
			}
			var targetCards = new List<CardScript>();
			int cardsGiven = 0;
			for (int i = startIndex; i >= 0 && cardsGiven < lastXCardsCount; i--)
			{
				var targetCard = combinedDeck[i];
				var targetCardScript = targetCard.GetComponent<CardScript>();
				if (ShouldSkipCard(targetCardScript)) continue;
				if (!PassesDamageFilter(targetCardScript)) continue;
				if (targetCardScript.IgnoresAttackBuffs) continue; // masked cards are never grant targets
				targetCards.Add(targetCardScript);
				cardsGiven++;
			}
			if (targetCards.Count <= 0) return;

			foreach (var t in targetCards)
			{
				ApplyAttackCore(t, statusEffectLayerCount, statusEffectParticlePrefab, particleYOffset);
			}

			CaptureBatchStatusEffectAnimation(targetCards, statusEffectLayerCount);
		}

		public virtual void GiveAttackToXFriendly()
		{
			if (xFriendlyCount <= 0 || yFriendlyLayerCount <= 0) return;

			var friendlyCards = CollectFriendlyCards(filterCanReceive: true, includeSelf: includeSelf);
			// Printed text is "Enhance N friendly creatures": a Status-type curse that already holds attack passes
			// PassesDamageFilter's HasAttackAttribute branch but is not a creature — the enhance pool must judge pure IsCreature.
			friendlyCards.RemoveAll(c => c == null || !c.IsCreature);
			// Masked cards never receive attack growth — exclude them from the grant pool.
			friendlyCards.RemoveAll(c => c.IgnoresAttackBuffs);
			if (friendlyCards.Count <= 0) return;

			friendlyCards = UtilityFuncManagerScript.ShuffleList(friendlyCards);
			var targetCards = new List<CardScript>();
			int actualCount = Mathf.Min(xFriendlyCount, friendlyCards.Count);
			for (int i = 0; i < actualCount; i++) targetCards.Add(friendlyCards[i]);
			if (targetCards.Count <= 0) return;

			foreach (var t in targetCards)
			{
				ApplyAttackCore(t, yFriendlyLayerCount, statusEffectParticlePrefab, particleYOffset);
			}

			CaptureBatchStatusEffectAnimation(targetCards, yFriendlyLayerCount);
		}

		public virtual void GiveAttackToXFriendly_BasedOnIntSO()
		{
			IntSO intSO = GetIntSOForOwner(ownerIntSO, enemyIntSO);
			if (intSO == null) return;
			if (intSO.value <= 0) return;

			var targetCards = new List<CardScript>();
			var guard = CombatBudgetGuard.Me;
			int times = intSO.value;
			int allowed = guard != null ? guard.ConsumeCascadeWorkUpTo(times) : times;
			if (allowed <= 0 || (guard != null && guard.CascadeWorkTripped)) return;

			for (int i = 0; i < allowed; i++)
			{
				if (guard != null && guard.CascadeWorkTripped) break;
				var friendlyCards = CollectFriendlyCards(filterCanReceive: true, includeSelf: includeSelf);
				// Same creature-only enhance pool as GiveAttackToXFriendly (RIFT_REAPER friendly creatures).
				friendlyCards.RemoveAll(c => c == null || !c.IsCreature);
				// Masked cards never receive attack growth — exclude them from the grant pool.
				friendlyCards.RemoveAll(c => c.IgnoresAttackBuffs);
				if (friendlyCards.Count <= 0) break;

				int randomIndex = Rng.Next(RngChannel.Target, friendlyCards.Count);
				var targetCard = friendlyCards[randomIndex];

				ApplyAttackCore(targetCard, 1, statusEffectParticlePrefab, particleYOffset);
				targetCards.Add(targetCard);
			}

			if (targetCards.Count <= 0) return;


			var uniqueTargets = new List<CardScript>();
			var projectileCountsPerTarget = new List<int>();
			var indexByTarget = new Dictionary<CardScript, int>();
			foreach (var card in targetCards)
			{
				int existingIndex;
				if (!indexByTarget.TryGetValue(card, out existingIndex))
				{
					indexByTarget[card] = uniqueTargets.Count;
					uniqueTargets.Add(card);
					projectileCountsPerTarget.Add(1);
				}
				else
				{
					projectileCountsPerTarget[existingIndex]++;
				}
			}

			CaptureBatchStatusEffectAnimation(uniqueTargets, 1, projectileCountsPerTarget);
		}

		/// <summary>
		/// Give permanent attack to the card that most recently gained attack (WEAPON_SPIRIT
		/// "passive: when a friendly creature is enhanced: enhance that creature by 1" — the enhanced creature gets amplified).
		/// Creatures only; the effect-chain loop guard blocks amplification re-triggers within
		/// the same chain, so each external enhancement reaction fires exactly once.
		/// </summary>
		public virtual void GiveAttackToLastGainedAttack(int amount)
		{
			if (amount <= 0) return;
			var cm = combatManager;
			if (cm == null || cm.lastCardGainedAttack == null) return;
			var target = cm.lastCardGainedAttack;
			if (!target.IsCreature) return;
			if (target.myStatusRef != myCardScript.myStatusRef) return;
			if (CombatManager.ShouldSkipEffectProcessing(target)) return;
			GiveAttackToXFriendlyWithTarget(amount, target);
		}

		/// <summary>
		/// Give permanent attack to the friendly creature that was most recently buried
		/// (SACRIFICE_WEAKEST: "bury the lowest-attack friendly creature; enhance THAT card").
		/// Reads CombatManager.lastCardBuried, which BuryEffect sets right before raising the
		/// bury events, so this is the card the preceding bury moved. Creatures only.
		/// </summary>
		public virtual void GiveAttackToLastBuried(int amount)
		{
			if (amount <= 0) return;
			var cm = combatManager;
			if (cm == null || cm.lastCardBuried == null) return;
			var target = cm.lastCardBuried;
			if (!target.IsCreature) return;
			if (target.myStatusRef != myCardScript.myStatusRef) return;
			if (CombatManager.ShouldSkipEffectProcessing(target)) return;
			GiveAttackToXFriendlyWithTarget(amount, target);
		}

		private void GiveAttackToXFriendlyWithTarget(int amount, CardScript target)
		{
			if (ApplyAttackCore(target, amount, statusEffectParticlePrefab, particleYOffset))
			{
				CaptureBatchStatusEffectAnimation(new List<CardScript> { target }, amount);
			}
		}

		public virtual void GiveAttackToXFriendly_BasedOnStaged(int layerCount)		{
			if (layerCount <= 0) return;
			if (ValueTrackerManager.me == null) return;

			int xCount = 0;
			if (myCardScript.myStatusRef == combatManager.ownerPlayerStatusRef)
			{
				if (ValueTrackerManager.me.stagedOwnerRef != null)
					xCount = ValueTrackerManager.me.stagedOwnerRef.value;
			}
			else
			{
				if (ValueTrackerManager.me.stagedEnemyRef != null)
					xCount = ValueTrackerManager.me.stagedEnemyRef.value;
			}

			if (xCount <= 0) return;

			int originalXFriendlyCount = xFriendlyCount;
			int originalYFriendlyLayerCount = yFriendlyLayerCount;
			xFriendlyCount = xCount;
			yFriendlyLayerCount = layerCount;
			GiveAttackToXFriendly();
			xFriendlyCount = originalXFriendlyCount;
			yFriendlyLayerCount = originalYFriendlyLayerCount;
		}

		/// <summary>
		/// Apply a THIS-ROUND attack modifier to every creature on both sides (WEAKENING_FIELD
		/// "all creatures lose 1 attack this round"). Status-type curse cards are skipped naturally — they are not
		/// creatures (the type system replaced the former curse-typeID exclusion). Uses
		/// CardScript.ModifyAttackThisRound — this is not an enhancement grant, so no attack-gain events
		/// fire (the round reset clears it). Method name kept: WEAKENING_FIELD.prefab binds it by
		/// name via a serialized UnityEvent call.
		/// </summary>
		public virtual void ModifyAllCreatureAttackThisRoundExceptCurse(int delta)
		{
			if (delta == 0) return;
			var deck = combatManager.combinedDeckZone;
			if (deck != null)
			{
				foreach (var cardObj in deck)
				{
					if (cardObj == null) continue;
					var cardScript = cardObj.GetComponent<CardScript>();
					if (cardScript == null || !cardScript.IsCreature) continue;
					if (CombatManager.ShouldSkipEffectProcessing(cardScript)) continue;
					cardScript.ModifyAttackThisRound(delta);
				}
			}
			if (combatManager.revealZone != null)
			{
				var revealScript = combatManager.revealZone.GetComponent<CardScript>();
				if (revealScript != null && revealScript.IsCreature &&
				    !CombatManager.ShouldSkipEffectProcessing(revealScript))
				{
					revealScript.ModifyAttackThisRound(delta);
				}
			}
		}
	}
}
