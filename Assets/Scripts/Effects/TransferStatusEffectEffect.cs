using System.Collections.Generic;
using DefaultNamespace.SOScripts;
using UnityEngine;

namespace DefaultNamespace.Effects
{
	public class TransferStatusEffectEffect : EffectScript
	{
		[Header("Transfer Config")]
		[Tooltip("true = transfer from friendly, false = transfer from hostile")]
		public bool isFromFriendly = true;

		[Tooltip("Status effect type to transfer")]
		public EnumStorage.StatusEffect statusEffectToTransfer;

		[Tooltip("Hostile curse card's Card Type ID")]
		public StringSO curseCardTypeID;

		[Header("Status Effect Config")]
		[Tooltip("Status effect resolver script (optional)")]
		public GameObject statusEffectResolverPrefab;

		[Tooltip("Particle system played when gaining status effect (optional)")]
		public ParticleSystem statusEffectParticlePrefab;

		[Tooltip("Y-axis offset of the particle system")]
		public float particleYOffset = 0f;

		public void TransferAllStatusEffectToHostileCurse()
		{
			if (statusEffectToTransfer == EnumStorage.StatusEffect.None)
			{
				return;
			}

			if (curseCardTypeID == null || string.IsNullOrEmpty(curseCardTypeID.value))
			{
				return;
			}

			CardScript targetCurseCard = FindHostileCurseCard();
			if (targetCurseCard == null)
			{
				return;
			}

			List<CardScript> sourceCards = FindSourceCardsWithStatusEffect();
			if (sourceCards.Count == 0)
			{
				return;
			}

			int totalTransferCount = 0;
			foreach (var card in sourceCards)
			{
				totalTransferCount += EnumStorage.GetStatusEffectCount(card.myStatusEffects, statusEffectToTransfer);
			}

			if (totalTransferCount <= 0)
			{
				return;
			}

			TransferStatusEffects(sourceCards, targetCurseCard, totalTransferCount);
		}

		public void TransferOneStatusEffectToSelf(bool fromFriendly)
		{
			if (statusEffectToTransfer == EnumStorage.StatusEffect.None)
			{
				return;
			}

			PlayerStatusSO targetStatusRef = fromFriendly ? myCardScript.myStatusRef : myCardScript.theirStatusRef;

			List<CardScript> sourceCards = new List<CardScript>();

			foreach (var card in combatManager.combinedDeckZone)
			{
				var cardScript = card.GetComponent<CardScript>();
				if (cardScript == null) continue;
				if (CombatManager.ShouldSkipEffectProcessing(cardScript)) continue;
				if (cardScript.myStatusRef != targetStatusRef) continue;
				if (cardScript == myCardScript) continue;

				int count = EnumStorage.GetStatusEffectCount(cardScript.myStatusEffects, statusEffectToTransfer);
				if (count > 0)
				{
					sourceCards.Add(cardScript);
				}
			}

			if (combatManager.revealZone != null)
			{
				var revealCardScript = combatManager.revealZone.GetComponent<CardScript>();
				if (revealCardScript != null &&
				    !CombatManager.ShouldSkipEffectProcessing(revealCardScript) &&
				    revealCardScript.myStatusRef == targetStatusRef &&
				    revealCardScript != myCardScript)
				{
					int count = EnumStorage.GetStatusEffectCount(revealCardScript.myStatusEffects, statusEffectToTransfer);
					if (count > 0 && !sourceCards.Exists(c => c.gameObject == combatManager.revealZone))
					{
						sourceCards.Add(revealCardScript);
					}
				}
			}

			int totalTransferCount = sourceCards.Count;
			if (totalTransferCount <= 0)
			{
				return;
			}

			// Capture animation sequence before executing logic so playback order is:
			// PopUpBatch(sources) -> PopUp(self) -> Projectile(sources -> self) ->
			// SlotInBatch(sources) -> SlotIn(self) -> StatusEffectChange(all affected cards)
			var recorderGo = EffectChainManager.Me != null ? EffectChainManager.Me.currentEffectRecorder : null;
			var recorder = recorderGo != null ? recorderGo.GetComponent<EffectRecorder>() : null;
			bool hasRecorder = recorder != null && RecorderAnimationPlayer.me != null;

			if (hasRecorder)
			{
				// Snapshot display state before mutating so card text updates are deferred until animation completes
				foreach (var sourceCard in sourceCards)
				{
					sourceCard.SnapshotDisplayState();
				}

				var amounts = new List<int>();
				for (int i = 0; i < sourceCards.Count; i++) amounts.Add(1);
				CaptureBatchStatusEffectTransferAnimation(sourceCards, myCardScript, statusEffectToTransfer, amounts);
			}

			foreach (var card in sourceCards)
			{
				for (int i = card.myStatusEffects.Count - 1; i >= 0; i--)
				{
					if (card.myStatusEffects[i] == statusEffectToTransfer)
					{
						card.myStatusEffects.RemoveAt(i);
						break;
					}
				}

				if (!hasRecorder)
				{
					CaptureStatusEffectChangeAnimationRequest(card.gameObject, statusEffectToTransfer, -1);
				}
			}

			ApplyStatusEffectCore(
				myCardScript, statusEffectToTransfer, totalTransferCount,
				statusEffectResolverPrefab, statusEffectParticlePrefab, particleYOffset, totalTransferCount,
				suppressLog: true);

			LogTransferToSelfEffect(sourceCards, totalTransferCount, fromFriendly);

			CombatInfoDisplayer.me?.RefreshDeckInfo();
		}

		public void TransferAllAttackToHostileCurse()
		{
			if (curseCardTypeID == null || string.IsNullOrEmpty(curseCardTypeID.value))
			{
				return;
			}

			CardScript targetCurseCard = FindHostileCurseCard();
			if (targetCurseCard == null)
			{
				return;
			}

			List<CardScript> sourceCards = FindSourceCardsWithAttack();
			if (sourceCards.Count == 0)
			{
				return;
			}

			int totalTransferCount = 0;
			foreach (var card in sourceCards)
			{
				totalTransferCount += card.GetAttack();
			}

			if (totalTransferCount <= 0)
			{
				return;
			}

			TransferAttacks(sourceCards, targetCurseCard, totalTransferCount);
		}

		public void TransferOneAttackToSelf()
		{
			PlayerStatusSO targetStatusRef = myCardScript.myStatusRef;

			List<CardScript> sourceCards = new List<CardScript>();

			foreach (var card in combatManager.combinedDeckZone)
			{
				var cardScript = card.GetComponent<CardScript>();
				if (cardScript == null) continue;
				if (CombatManager.ShouldSkipEffectProcessing(cardScript)) continue;
				if (cardScript.myStatusRef != targetStatusRef) continue;
				if (cardScript == myCardScript) continue;

				if (cardScript.GetAttack() > 0)
				{
					sourceCards.Add(cardScript);
				}
			}

			if (combatManager.revealZone != null)
			{
				var revealCardScript = combatManager.revealZone.GetComponent<CardScript>();
				if (revealCardScript != null &&
				    !CombatManager.ShouldSkipEffectProcessing(revealCardScript) &&
				    revealCardScript.myStatusRef == targetStatusRef &&
				    revealCardScript != myCardScript)
				{
					if (revealCardScript.GetAttack() > 0 && !sourceCards.Exists(c => c.gameObject == combatManager.revealZone))
					{
						sourceCards.Add(revealCardScript);
					}
				}
			}

			int totalTransferCount = sourceCards.Count;
			if (totalTransferCount <= 0)
			{
				return;
			}

			var recorderGo = EffectChainManager.Me != null ? EffectChainManager.Me.currentEffectRecorder : null;
			var recorder = recorderGo != null ? recorderGo.GetComponent<EffectRecorder>() : null;
			bool hasRecorder = recorder != null && RecorderAnimationPlayer.me != null;

			if (hasRecorder)
			{
				var amounts = new List<int>();
				for (int i = 0; i < sourceCards.Count; i++) amounts.Add(1);
				CaptureBatchStatusEffectTransferAnimation(sourceCards, myCardScript, EnumStorage.StatusEffect.Power, amounts);
			}

			foreach (var card in sourceCards)
			{
				card.ModifyAttack(-1);
			}

			ApplyAttackCore(myCardScript, totalTransferCount, statusEffectParticlePrefab, particleYOffset, suppressLog: true);

			LogTransferAttackToSelfEffect(sourceCards, totalTransferCount);

			CombatInfoDisplayer.me?.RefreshDeckInfo();
		}

		private List<CardScript> FindSourceCardsWithAttack()
		{
			var result = new List<CardScript>();
			PlayerStatusSO targetStatusRef = isFromFriendly ? myCardScript.myStatusRef : myCardScript.theirStatusRef;

			foreach (var card in combatManager.combinedDeckZone)
			{
				var cardScript = card.GetComponent<CardScript>();
				if (cardScript == null) continue;

				if (CombatManager.ShouldSkipEffectProcessing(cardScript)) continue;

				if (cardScript.myStatusRef != targetStatusRef) continue;

				// When transferring from friendly, exclude the hostile curse card type itself from source
				if (isFromFriendly &&
				    curseCardTypeID != null &&
				    !string.IsNullOrEmpty(curseCardTypeID.value) &&
				    cardScript.cardTypeID == curseCardTypeID.value)
				{
					continue;
				}

				if (cardScript.GetAttack() > 0)
				{
					result.Add(cardScript);
				}
			}

			if (combatManager.revealZone != null)
			{
				var revealCardScript = combatManager.revealZone.GetComponent<CardScript>();
				if (revealCardScript != null &&
				    !CombatManager.ShouldSkipEffectProcessing(revealCardScript) &&
				    revealCardScript.myStatusRef == targetStatusRef &&
				    !(isFromFriendly && curseCardTypeID != null && !string.IsNullOrEmpty(curseCardTypeID.value) && revealCardScript.cardTypeID == curseCardTypeID.value) &&
				    revealCardScript.GetAttack() > 0 &&
				    !result.Exists(c => c.gameObject == combatManager.revealZone))
				{
					result.Add(revealCardScript);
				}
			}

			return result;
		}

		private void TransferAttacks(List<CardScript> sourceCards, CardScript targetCard, int totalCount)
		{
			var amountsPerSource = new List<int>();
			foreach (var card in sourceCards)
			{
				amountsPerSource.Add(card.GetAttack());
			}

			var recorderGo = EffectChainManager.Me != null ? EffectChainManager.Me.currentEffectRecorder : null;
			var recorder = recorderGo != null ? recorderGo.GetComponent<EffectRecorder>() : null;
			bool hasRecorder = recorder != null && RecorderAnimationPlayer.me != null;
			if (hasRecorder)
			{
				foreach (var card in sourceCards)
				{
					card.SnapshotDisplayState();
				}

				// Capture transfer animation before mutating state
				CaptureBatchStatusEffectTransferAnimation(sourceCards, targetCard, EnumStorage.StatusEffect.Power, amountsPerSource);
			}

			for (int i = 0; i < sourceCards.Count; i++)
			{
				var card = sourceCards[i];
				int removedCount = amountsPerSource[i];
				if (removedCount > 0)
				{
					card.ModifyAttack(-removedCount);
				}
			}

			ApplyAttackCore(targetCard, totalCount, statusEffectParticlePrefab, particleYOffset, suppressLog: true);

			LogTransferAttackEffect(sourceCards, targetCard, totalCount);

			CombatInfoDisplayer.me?.RefreshDeckInfo();
		}

		private void LogTransferAttackToSelfEffect(List<CardScript> sourceCards, int totalCount)
		{
			string thisCardOwnerString = GetMyCardOwnerPrefix();
			string thisCardColor = GetMyCardOwnerColor();

			AppendLog(
				"// " + thisCardOwnerString +
				"<color=" + thisCardColor + ">" + myCard.name + "</color>]从" +
				"<color=" + GameColorPalette.Me.friendly.Hex + ">友方</color>卡牌吸收了" +
				GameColorPalette.Me.highlight.OpenTag + totalCount + "</color>点攻击力");
		}

		private void LogTransferAttackEffect(List<CardScript> sourceCards, CardScript targetCard, int totalCount)
		{
			string sourceOwner = isFromFriendly ?
				(myCardScript.myStatusRef == combatManager.ownerPlayerStatusRef ? "你的" : "敌方的") :
				(myCardScript.theirStatusRef == combatManager.ownerPlayerStatusRef ? "你的" : "敌方的");

			string thisCardOwnerString = GetMyCardOwnerPrefix();
			string thisCardColor = GetMyCardOwnerColor();
			string targetCardColor = GetCardOwnerColor(targetCard.myStatusRef);

			AppendLog(
				"// " + thisCardOwnerString +
				"<color=" + thisCardColor + ">" + myCard.name + "</color>]将" +
				GameColorPalette.Me.highlight.OpenTag + totalCount + "</color>点攻击力从" +
				"<color=" + (isFromFriendly ? GameColorPalette.Me.friendly.Hex : GameColorPalette.Me.enemy.Hex) + ">" + (isFromFriendly ? "友方" : "敌方") + "</color>卡牌转移到了" +
				"<color=" + targetCardColor + ">" + targetCard.name + "</color>]");
		}

		private string StatusEffectToCN(EnumStorage.StatusEffect effect)
		{
			return effect switch
			{
				EnumStorage.StatusEffect.Infected => "感染",
				EnumStorage.StatusEffect.Mana => "法力",
				EnumStorage.StatusEffect.HeartChanged => "心变",
				EnumStorage.StatusEffect.Power => "力量",
				EnumStorage.StatusEffect.Rest => "休息",
				EnumStorage.StatusEffect.Counter => "计数",
				_ => effect.ToString()
			};
		}

		private void LogTransferToSelfEffect(List<CardScript> sourceCards, int totalCount, bool fromFriendly)
		{
			string thisCardOwnerString = GetMyCardOwnerPrefix();
			string thisCardColor = GetMyCardOwnerColor();
			string effectNameCN = StatusEffectToCN(statusEffectToTransfer);

			AppendLog(
				"// " + thisCardOwnerString +
				"<color=" + thisCardColor + ">" + myCard.name + "</color>]从" +
				"<color=" + (fromFriendly ? GameColorPalette.Me.friendly.Hex : GameColorPalette.Me.enemy.Hex) + ">" + (fromFriendly ? "友方" : "敌方") + "</color>卡牌吸收了" +
				GameColorPalette.Me.highlight.OpenTag + totalCount + "</color>层[" + effectNameCN + "]");
		}

		private CardScript FindHostileCurseCard()
		{
			foreach (var card in combatManager.combinedDeckZone)
			{
				var cardScript = card.GetComponent<CardScript>();
				if (cardScript == null) continue;

				if (CombatManager.ShouldSkipEffectProcessing(cardScript)) continue;

				if (cardScript.myStatusRef == myCardScript.theirStatusRef &&
				    cardScript.cardTypeID == curseCardTypeID.value)
				{
					return cardScript;
				}
			}

			if (combatManager.revealZone != null)
			{
				var revealCardScript = combatManager.revealZone.GetComponent<CardScript>();
				if (revealCardScript != null &&
				    !CombatManager.ShouldSkipEffectProcessing(revealCardScript) &&
				    revealCardScript.myStatusRef == myCardScript.theirStatusRef &&
				    revealCardScript.cardTypeID == curseCardTypeID.value)
				{
					return revealCardScript;
				}
			}

			return null;
		}

		private List<CardScript> FindSourceCardsWithStatusEffect()
		{
			var result = new List<CardScript>();
			PlayerStatusSO targetStatusRef = isFromFriendly ? myCardScript.myStatusRef : myCardScript.theirStatusRef;

			foreach (var card in combatManager.combinedDeckZone)
			{
				var cardScript = card.GetComponent<CardScript>();
				if (cardScript == null) continue;

				if (CombatManager.ShouldSkipEffectProcessing(cardScript)) continue;

				if (cardScript.myStatusRef != targetStatusRef) continue;

				// When transferring from friendly, exclude the hostile curse card type itself from source
				if (isFromFriendly &&
				    curseCardTypeID != null &&
				    !string.IsNullOrEmpty(curseCardTypeID.value) &&
				    cardScript.cardTypeID == curseCardTypeID.value)
				{
					continue;
				}

				if (EnumStorage.GetStatusEffectCount(cardScript.myStatusEffects, statusEffectToTransfer) > 0)
				{
					result.Add(cardScript);
				}
			}

			if (combatManager.revealZone != null)
			{
				var revealCardScript = combatManager.revealZone.GetComponent<CardScript>();
				if (revealCardScript != null &&
				    !CombatManager.ShouldSkipEffectProcessing(revealCardScript) &&
				    revealCardScript.myStatusRef == targetStatusRef &&
				    !(isFromFriendly && curseCardTypeID != null && !string.IsNullOrEmpty(curseCardTypeID.value) && revealCardScript.cardTypeID == curseCardTypeID.value) &&
				    EnumStorage.GetStatusEffectCount(revealCardScript.myStatusEffects, statusEffectToTransfer) > 0 &&
				    !result.Exists(c => c.gameObject == combatManager.revealZone))
				{
					result.Add(revealCardScript);
				}
			}

			return result;
		}

		private void TransferStatusEffects(List<CardScript> sourceCards, CardScript targetCard, int totalCount)
		{
			var amountsPerSource = new List<int>();
			foreach (var card in sourceCards)
			{
				int count = EnumStorage.GetStatusEffectCount(card.myStatusEffects, statusEffectToTransfer);
				amountsPerSource.Add(count);
			}

			// Snapshot display state before mutating so card text updates are deferred until animation completes
			var recorderGo = EffectChainManager.Me != null ? EffectChainManager.Me.currentEffectRecorder : null;
			var recorder = recorderGo != null ? recorderGo.GetComponent<EffectRecorder>() : null;
			bool hasRecorder = recorder != null && RecorderAnimationPlayer.me != null;
			if (hasRecorder)
			{
				foreach (var card in sourceCards)
				{
					card.SnapshotDisplayState();
				}

				CaptureBatchStatusEffectTransferAnimation(sourceCards, targetCard, statusEffectToTransfer, amountsPerSource);
			}

			for (int i = 0; i < sourceCards.Count; i++)
			{
				var card = sourceCards[i];
				int removedCount = amountsPerSource[i];
				for (int j = card.myStatusEffects.Count - 1; j >= 0 && removedCount > 0; j--)
				{
					if (card.myStatusEffects[j] == statusEffectToTransfer)
					{
						card.myStatusEffects.RemoveAt(j);
						removedCount--;
					}
				}

				if (!hasRecorder)
				{
					CaptureStatusEffectChangeAnimationRequest(card.gameObject, statusEffectToTransfer, -amountsPerSource[i]);
				}
			}

			ApplyStatusEffectCore(
				targetCard, statusEffectToTransfer, totalCount,
				statusEffectResolverPrefab, statusEffectParticlePrefab, particleYOffset, totalCount,
				suppressLog: true);

			LogTransferEffect(sourceCards, targetCard, totalCount);

			CombatInfoDisplayer.me?.RefreshDeckInfo();
		}

		private void LogTransferEffect(List<CardScript> sourceCards, CardScript targetCard, int totalCount)
		{
			string sourceOwner = isFromFriendly ?
				(myCardScript.myStatusRef == combatManager.ownerPlayerStatusRef ? "你的" : "敌方的") :
				(myCardScript.theirStatusRef == combatManager.ownerPlayerStatusRef ? "你的" : "敌方的");

			string thisCardOwnerString = GetMyCardOwnerPrefix();
			string thisCardColor = GetMyCardOwnerColor();
			string targetCardColor = GetCardOwnerColor(targetCard.myStatusRef);

			string effectNameCN = StatusEffectToCN(statusEffectToTransfer);
			AppendLog(
				"// " + thisCardOwnerString +
				"<color=" + thisCardColor + ">" + myCard.name + "</color>]将" +
				GameColorPalette.Me.highlight.OpenTag + totalCount + "</color>层[" + effectNameCN + "]从" +
				"<color=" + (isFromFriendly ? GameColorPalette.Me.friendly.Hex : GameColorPalette.Me.enemy.Hex) + ">" + (isFromFriendly ? "友方" : "敌方") + "</color>卡牌转移到了" +
				"<color=" + targetCardColor + ">" + targetCard.name + "</color>]");
		}
	}
}
