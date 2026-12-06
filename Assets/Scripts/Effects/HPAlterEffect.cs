using System;
using System.Collections.Generic;
using DefaultNamespace;
using DefaultNamespace.Managers;
using DefaultNamespace.SOScripts;
using UnityEngine;

/// <summary>
/// [IMPORTANT WARNING] All damage methods (DecreaseTheirHp, DecreaseMyHp, etc.) automatically add baseDmg.value!
/// If you pass specific damage values through parameters, set baseDmg to 0 or leave empty in Inspector, otherwise it will cause double damage.
/// For example: baseDmg.value=2 and calling DecreaseTheirHp(2) will cause 4 damage.
/// </summary>
public class HPAlterEffect : EffectScript
{
	#region Fields

	[Tooltip("Base damage value - All damage methods automatically add this! Use negative numbers for damage < base damage")]
	public IntSO baseDmg;
	[HideInInspector]
	public int dmgAmountAlter = 0;
	[HideInInspector]
	public int healAmountAlter = 0;
	
	[Tooltip("Mark if damage is caused by status effect (status effect damage doesn't trigger attack animation)")]
	public bool isStatusEffectDamage = false;
	
	[Tooltip("DEPRECATED: do not add on new effects/prefabs - 4.0 attack cards use the attack attribute (printedAttack) instead. Legacy addend still applied by DecreaseMyHp/DecreaseTheirHp/AttackEffect on old prefabs.")]
	public int extraDmg = 0;
	
	[Header("Status Effect Count Configuration")]
	[Tooltip("Status effect type to count")]
	public EnumStorage.StatusEffect statusEffectToCheck;
	
	[Header("Based on IntSO")]
	[Tooltip("IntSO used when this card belongs to the owner/player")]
	public IntSO ownerIntSO;
	[Tooltip("IntSO used when this card belongs to the enemy")]
	public IntSO enemyIntSO;
	
	[Header("Dynamic Damage Display")]
	[Tooltip("Key used for <dmg:key> placeholders. Leave empty to act as the default <dmg> source. Do NOT include the 'dmg:' prefix; for <dmg:foo>, enter 'foo'.")]
	public string damageDisplayKey = "";
	[Tooltip("Optional real-time damage source to append in parentheses at the end of the card description")]
	public DynamicDmgDisplaySource dynamicDmgDisplaySource = DynamicDmgDisplaySource.None;
	[Tooltip("If true, self Power multiplies the displayed damage (e.g. X hits each dealing 1+Power). Otherwise self Power is added.")]
	public bool dynamicDmgDisplayMultiplyByPower = false;
	
	public enum DynamicDmgDisplaySource
	{
		None,
		TotalPowerCount,
		FriendlyCardCount,
		OpponentBuriedCount
	}
	
	#endregion
	
	#region Private Helpers
	
	private void DmgCalculator()
	{
		var parentCardScript = GetComponentInParent<CardScript>();
		foreach (var myTag in parentCardScript.myStatusEffects)
		{
			if (myTag == EnumStorage.StatusEffect.Power)
			{
				dmgAmountAlter++;
			}
		}

		dmgAmountAlter += baseDmg != null ? baseDmg.value : 0;
	}

	private int CountPower(CardScript card)
	{
		int count = 0;
		if (card == null || card.myStatusEffects == null) return 0;
		foreach (var se in card.myStatusEffects)
		{
			if (se == EnumStorage.StatusEffect.Power)
				count++;
		}
		return count;
	}

	private void ProcessShieldNHp(int dmgAmount, PlayerStatusSO status)
	{
		status.shield -= dmgAmount;
		if (status.shield < 0)
		{
			var hpDecreaseAmount = status.shield;
			status.hp += hpDecreaseAmount;
			status.shield = 0;
		}
	}
	
	private int ProcessDamage(int totalDmg, PlayerStatusSO targetStatus)
	{
		int hpBefore = targetStatus.hp;
		ProcessShieldNHp(totalDmg, targetStatus);
		targetStatus.hp = Mathf.Clamp(targetStatus.hp, 0, targetStatus.hpMax);
		return hpBefore - targetStatus.hp;
	}

	#endregion

	/// Virtual so AttackEffect can substitute the card attack attribute as the damage source.
	protected virtual int ComputeTotalDamage()
	{
		DmgCalculator();
		return extraDmg + dmgAmountAlter;
	}

	#region Damage Effects
	
	public void DecreaseMyHp()
	{
		int totalDmg = ComputeTotalDamage();
		int baseDmgValue = baseDmg != null ? baseDmg.value : 0;
		TestManager.Log("[DynamicDamageDisplay] DecreaseMyHp frame=" + Time.frameCount + " card=" + myCardScript.GetDisplayName() + " totalDmg=" + totalDmg + " baseDmg=" + baseDmgValue + " extraDmg=" + extraDmg + " powerCount=" + CountPower(myCardScript) + " desc=[" + myCardScript.GetCardDescForDisplay() + "]");
		
		if (isStatusEffectDamage)
		{
			int statusHpLoss = ProcessDamage(totalDmg, myCardScript.myStatusRef);
			CheckDmgTargets_DealingDmgToSelf(totalDmg, statusHpLoss);
			dmgAmountAlter = 0;
			return;
		}
		
		bool isAttackingEnemy = myCardScript.myStatusRef != combatManager.ownerPlayerStatusRef;
		
		var recorderGo = EffectChainManager.Me != null ? EffectChainManager.Me.currentEffectRecorder : null;
		var recorder = recorderGo != null ? recorderGo.GetComponent<EffectRecorder>() : null;
		bool hasRecorder = recorder != null;
		
		var targetStatus = myCardScript.myStatusRef;
		int preHitHp = targetStatus.hp;
		
		// Apply damage immediately so reactive chains and tests see the new state right away.
		int actualHpLoss = ProcessDamage(totalDmg, targetStatus);
		
		// VISUAL-FIX(2026-08-04): HP display jumped at reveal time (25 -> 23 before any
		//   attack animation), then every commit displayed a wrong value until the
		//   pending count drained and the getter fell back to live HP (the "+1
		//   correction" on the last hit).
		//   Cause:    The display snapshot ran AFTER CheckDmgTargets raised the damage
		//             events, so a nested reactive hit (Linger on onTheirPlayerTookDmg,
		//             e.g. ETERNAL_GHOST reacting to SMALL_SCALE_DEATH) resolved FIRST
		//             and its mid-burst preHitHp won the batch freeze.
		//   Affects:  HPAlterEffect.DecreaseMyHp / DecreaseTheirHp snapshot order,
		//             CombatInfoDisplayer freeze value
		//   Regress:  SMALL_SCALE_DEATH + ETERNAL_GHOST: the enemy HP text must stay
		//             at 25 until the first attack animation lands, then step 23 -> 21
		//             -> 20 with no final fallback jump.
		// Freeze the HP display and capture the attack BEFORE raising damage events,
		// so the outermost hit always snapshots first. The animation's onHit commits
		// THIS hit's own actual HP loss (order-independent — see CombatInfoDisplayer).
		// In headless/test mode there is usually no real animation, so we only
		// snapshot when a recorder exists.
		if (hasRecorder)
		{
			CombatInfoDisplayer.me?.SnapshotHpDisplay(targetStatus, preHitHp);
			
			var capturedTarget = targetStatus;
			var capturedHpLoss = actualHpLoss;
			TestManager.Log("[DamageFloater] Capture attack frame=" + Time.frameCount
				+ " card=" + myCardScript.GetDisplayName() + " side="
				+ (targetStatus == combatManager.ownerPlayerStatusRef ? "player" : "enemy")
				+ " actualHpLoss=" + actualHpLoss + " totalDmg=" + totalDmg);
			recorder.animationRequests.Add(new AnimationRequest {
				type = AnimationRequestType.Attack,
				attackerCard = myCard,
				isAttackingEnemy = isAttackingEnemy,
				onHit = () => CombatInfoDisplayer.me?.CommitHpDisplay(capturedTarget, capturedHpLoss),
				onComplete = null
			});
		}
		
		CheckDmgTargets_DealingDmgToSelf(totalDmg, actualHpLoss);
		
		dmgAmountAlter = 0;
	}

	public void DecreaseMyHpFromStatusEffect(int dmgAmount)
	{
		int totalDmg = dmgAmount + baseDmg.value;
		int actualHpLoss = ProcessDamage(totalDmg, myCardScript.myStatusRef);
		CheckDmgTargets_DealingDmgToSelf(totalDmg, actualHpLoss);
	}

	#endregion
	
	#region Heal Effects
	
	public void IncreaseMyHp(int healAmount)
	{
		myCardScript.myStatusRef.hp += healAmount + healAmountAlter;
		myCardScript.myStatusRef.hp = Mathf.Clamp(myCardScript.myStatusRef.hp, 0, myCardScript.myStatusRef.hpMax);
		CheckHealTargets_HealingSelf(healAmount + healAmountAlter);
		healAmountAlter = 0;
	}
	
	#endregion
	
	#region Damage Effects (Continued)

	public void DecreaseTheirHp_BasedOnLostHp(int baseDmgAmount)
	{
		var extraDmgAmount = (myCardScript.myStatusRef.hpMax - myCardScript.myStatusRef.hp)/2;
		extraDmg += baseDmgAmount + extraDmgAmount;
		DecreaseTheirHp();
		extraDmg = 0;
	}

	public void DecreaseTheirHp_BasedOnInfectedCardsOwned(int baseDmgAmount)
	{
		var infectedCardCount = 0;
		
		List<GameObject> allCards = new();
		UtilityFuncManagerScript.CopyGameObjectList(combatManager.combinedDeckZone, allCards, false);
		if (combatManager.revealZone != null)
		{
			allCards.Add(combatManager.revealZone);
		}
		
		foreach (var card in allCards)
		{
			if (card == null) continue;
			var cardScript = card.GetComponent<CardScript>();
			if (!CombatManager.ShouldSkipEffectProcessing(cardScript) &&
			    cardScript.myStatusRef == myCardScript.myStatusRef && 
			    cardScript.myStatusEffects.Contains(EnumStorage.StatusEffect.Infected))
			{
				infectedCardCount++;
			}
		}
		
		extraDmg += baseDmgAmount + infectedCardCount;
		DecreaseTheirHp();
		extraDmg = 0;
	}

	public void DecreaseTheirHp_BasedOnFriendlyCardTypeCount(string cardTypeID)
	{
		var cardCount = 0;
		
		List<GameObject> allCards = new();
		UtilityFuncManagerScript.CopyGameObjectList(combatManager.combinedDeckZone, allCards, false);
		if (combatManager.revealZone != null)
		{
			allCards.Add(combatManager.revealZone);
		}
		
		foreach (var card in allCards)
		{
			if (card == null) continue;
			var cardScript = card.GetComponent<CardScript>();
			if (!CombatManager.ShouldSkipEffectProcessing(cardScript) &&
			    cardScript.myStatusRef == myCardScript.myStatusRef && 
			    cardScript.cardTypeID == cardTypeID)
			{
				cardCount++;
			}
		}
		
		extraDmg += cardCount;
		DecreaseTheirHp();
		extraDmg = 0;
	}

	public void DecreaseTheirHp_BasedOnFriendlyCardCountInDeck()
	{
		int friendlyCount = 0;
		
		if (ValueTrackerManager.me != null)
		{
			if (myCardScript.myStatusRef == combatManager.ownerPlayerStatusRef)
			{
				if (ValueTrackerManager.me.ownerCardCountInDeckRef != null)
				{
					friendlyCount = ValueTrackerManager.me.ownerCardCountInDeckRef.value;
				}
			}
			else
			{
				if (ValueTrackerManager.me.enemyCardCountInDeckRef != null)
				{
					friendlyCount = ValueTrackerManager.me.enemyCardCountInDeckRef.value;
				}
			}
		}
		
		extraDmg += friendlyCount;
		DecreaseTheirHp();
		extraDmg = 0;
	}

	/// <summary>
	/// Decrease opponent HP based on the opponent's buried card count.
	/// If this card belongs to the owner, deals damage equal to enemyCardsBuriedCountRef.
	/// If this card belongs to the enemy, deals damage equal to ownerCardsBuriedCountRef.
	/// </summary>
	public void DecreaseTheirHp_BasedOnOpponentBuriedCount()
	{
		int buriedCount = 0;

		if (ValueTrackerManager.me != null)
		{
			if (myCardScript.myStatusRef == combatManager.ownerPlayerStatusRef)
			{
				if (ValueTrackerManager.me.enemyCardsBuriedCountRef != null)
				{
					buriedCount = ValueTrackerManager.me.enemyCardsBuriedCountRef.value;
				}
			}
			else
			{
				if (ValueTrackerManager.me.ownerCardsBuriedCountRef != null)
				{
					buriedCount = ValueTrackerManager.me.ownerCardsBuriedCountRef.value;
				}
			}
		}

		extraDmg += buriedCount;
		DecreaseTheirHp();
		extraDmg = 0;
	}

	public void DecreaseTheirHpTimes_BasedOnOpponentBuriedCount()
	{
		int times = 0;

		if (ValueTrackerManager.me != null)
		{
			if (myCardScript.myStatusRef == combatManager.ownerPlayerStatusRef)
			{
				if (ValueTrackerManager.me.enemyCardsBuriedCountRef != null)
				{
					times = ValueTrackerManager.me.enemyCardsBuriedCountRef.value;
				}
			}
			else
			{
				if (ValueTrackerManager.me.ownerCardsBuriedCountRef != null)
				{
					times = ValueTrackerManager.me.ownerCardsBuriedCountRef.value;
				}
			}
		}

		for (int i = 0; i < times; i++)
		{
			DecreaseTheirHp();
		}
	}

	public void DecreaseMyHp_BasedOnMyStatusEffectCount()
	{
		int statusEffectCount = 0;
		
		foreach (var myTag in myCardScript.myStatusEffects)
		{
			if (myTag == statusEffectToCheck)
			{
				statusEffectCount++;
			}
		}
		
		extraDmg += statusEffectCount;
		DecreaseMyHp();
		extraDmg = 0;
	}

	public void DecreaseTheirHp()
	{
		int totalDmg = ComputeTotalDamage();
		int baseDmgValue = baseDmg != null ? baseDmg.value : 0;
		TestManager.Log("[DynamicDamageDisplay] DecreaseTheirHp frame=" + Time.frameCount + " card=" + myCardScript.GetDisplayName() + " totalDmg=" + totalDmg + " baseDmg=" + baseDmgValue + " extraDmg=" + extraDmg + " powerCount=" + CountPower(myCardScript) + " desc=[" + myCardScript.GetCardDescForDisplay() + "]");
		
		if (isStatusEffectDamage)
		{
			int statusHpLoss = ProcessDamage(totalDmg, myCardScript.theirStatusRef);
			CheckDmgTargets_DealingDmgToOpponent(totalDmg, statusHpLoss);
			dmgAmountAlter = 0;
			return;
		}
		
		bool isAttackingEnemy = myCardScript.theirStatusRef != combatManager.ownerPlayerStatusRef;
		
		var recorderGo = EffectChainManager.Me != null ? EffectChainManager.Me.currentEffectRecorder : null;
		var recorder = recorderGo != null ? recorderGo.GetComponent<EffectRecorder>() : null;
		bool hasRecorder = recorder != null;
		
		var targetStatus = myCardScript.theirStatusRef;
		int preHitHp = targetStatus.hp;
		
		// Apply damage immediately so reactive chains and tests see the new state right away.
		int actualHpLoss = ProcessDamage(totalDmg, targetStatus);
		
		// VISUAL-FIX(2026-08-04): HP display jumped at reveal time (25 -> 23 before any
		//   attack animation), then every commit displayed a wrong value until the
		//   pending count drained and the getter fell back to live HP (the "+1
		//   correction" on the last hit).
		//   Cause:    The display snapshot ran AFTER CheckDmgTargets raised the damage
		//             events, so a nested reactive hit (Linger on onTheirPlayerTookDmg,
		//             e.g. ETERNAL_GHOST reacting to SMALL_SCALE_DEATH) resolved FIRST
		//             and its mid-burst preHitHp won the batch freeze.
		//   Affects:  HPAlterEffect.DecreaseMyHp / DecreaseTheirHp snapshot order,
		//             CombatInfoDisplayer freeze value
		//   Regress:  SMALL_SCALE_DEATH + ETERNAL_GHOST: the enemy HP text must stay
		//             at 25 until the first attack animation lands, then step 23 -> 21
		//             -> 20 with no final fallback jump.
		// Freeze the HP display and capture the attack BEFORE raising damage events,
		// so the outermost hit always snapshots first. The animation's onHit commits
		// THIS hit's own actual HP loss (order-independent — see CombatInfoDisplayer).
		// In headless/test mode there is usually no real animation, so we only
		// snapshot when a recorder exists.
		if (hasRecorder)
		{
			CombatInfoDisplayer.me?.SnapshotHpDisplay(targetStatus, preHitHp);
			
			var capturedTarget = targetStatus;
			var capturedHpLoss = actualHpLoss;
			TestManager.Log("[DamageFloater] Capture attack frame=" + Time.frameCount
				+ " card=" + myCardScript.GetDisplayName() + " side="
				+ (targetStatus == combatManager.ownerPlayerStatusRef ? "player" : "enemy")
				+ " actualHpLoss=" + actualHpLoss + " totalDmg=" + totalDmg);
			recorder.animationRequests.Add(new AnimationRequest {
				type = AnimationRequestType.Attack,
				attackerCard = myCard,
				isAttackingEnemy = isAttackingEnemy,
				onHit = () => CombatInfoDisplayer.me?.CommitHpDisplay(capturedTarget, capturedHpLoss),
				onComplete = null
			});
		}
		
		CheckDmgTargets_DealingDmgToOpponent(totalDmg, actualHpLoss);
		
		dmgAmountAlter = 0;
	}

	public void DecreaseTheirHpFromStatusEffect(int dmgAmount)
	{
		int totalDmg = dmgAmount + baseDmg.value;
		int actualHpLoss = ProcessDamage(totalDmg, myCardScript.theirStatusRef);
		CheckDmgTargets_DealingDmgToOpponent(totalDmg, actualHpLoss);
	}

	#region IntSO Based Effects

	/// <summary>
	/// Based on ownerIntSO/enemyIntSO, decrease opponent HP.
	/// Uses ownerIntSO when this card belongs to the owner, otherwise enemyIntSO.
	/// </summary>
	public virtual void DecreaseTheirHp_BasedOnIntSO()
	{
		IntSO intSO = GetIntSOForOwner(ownerIntSO, enemyIntSO);
		if (intSO == null) return;
		if (intSO.value <= 0) return;

		extraDmg += intSO.value;
		DecreaseTheirHp();
		extraDmg = 0;
	}

	public virtual void DecreaseMyHp_BasedOnIntSO()
	{
		IntSO intSO = GetIntSOForOwner(ownerIntSO, enemyIntSO);
		if (intSO == null) return;
		if (intSO.value <= 0) return;

		extraDmg += intSO.value;
		DecreaseMyHp();
		extraDmg = 0;
	}

	public virtual void IncreaseTheirHp_BasedOnIntSO()
	{
		IntSO intSO = GetIntSOForOwner(ownerIntSO, enemyIntSO);
		if (intSO == null) return;
		if (intSO.value <= 0) return;

		IncreaseTheirHp(intSO.value);
	}

	public virtual void IncreaseMyHp_BasedOnIntSO()
	{
		IntSO intSO = GetIntSOForOwner(ownerIntSO, enemyIntSO);
		if (intSO == null) return;
		if (intSO.value <= 0) return;

		IncreaseMyHp(intSO.value);
	}

	public virtual void DecreaseTheirHpTimes_BasedOnIntSO()
	{
		IntSO intSO = GetIntSOForOwner(ownerIntSO, enemyIntSO);
		if (intSO == null) return;
		if (intSO.value <= 0) return;

		DecreaseTheirHpTimesX(intSO.value);
	}

	public void DecreaseTheirHpTimesX(int times)
	{
		for (int i = 0; i < times; i++)
		{
			DecreaseTheirHp();
		}
	}

	#endregion
	#endregion

	#region Heal Effects (Continued)
	
	public void IncreaseTheirHp(int healAmount)
	{
		myCardScript.theirStatusRef.hp += healAmount + healAmountAlter;
		myCardScript.theirStatusRef.hp = Mathf.Clamp(myCardScript.theirStatusRef.hp, 0, myCardScript.theirStatusRef.hpMax);
		CheckHealTargets_HealingOpponent(healAmount + healAmountAlter);
		healAmountAlter = 0;
	}
	
	#endregion
	
	#region Result Logging
	
	private void CheckDmgTargets_DealingDmgToOpponent(int dmgAmount, int actualHpLoss)
	{
		// Per-card combat stats: actual HP lost by the victim — shield-soaked and overkill
		// amounts excluded.
		var victimSide = myCardScript.theirStatusRef == combatManager.ownerPlayerStatusRef ? CardFaction.Player : CardFaction.Enemy;
		CombatPerCardStatsTracker.Me?.RecordDamage(myCardScript, actualHpLoss, victimSide);

		if (myCardScript.theirStatusRef == combatManager.ownerPlayerStatusRef)
		{
			AppendLog("// " + GameColorPalette.Me.enemy.OpenTag + "敌方</color>[" + GameColorPalette.Me.enemy.OpenTag + myCard.name + "</color>]对" + GameColorPalette.Me.friendly.OpenTag + "你</color>造成了[" + GameColorPalette.Me.damage.OpenTag + (dmgAmount) + "</color>]点伤害");
			GameEventStorage.me.onMyPlayerTookDmg?.RaiseOwner();
			GameEventStorage.me.onTheirPlayerTookDmg?.RaiseOpponent();
			DeckTester.me.deckBDmgOutputs_ToOpp.Add(dmgAmount);
		}
		else
		{
			AppendLog("// " + GameColorPalette.Me.friendly.OpenTag + "你的</color>[" + GameColorPalette.Me.friendly.OpenTag + myCard.name + "</color>]对" + GameColorPalette.Me.enemy.OpenTag + "敌人</color>造成了[" + GameColorPalette.Me.damage.OpenTag + (dmgAmount) + "</color>]点伤害");
			GameEventStorage.me.onMyPlayerTookDmg?.RaiseOpponent();
			GameEventStorage.me.onTheirPlayerTookDmg?.RaiseOwner();
			DeckTester.me.deckADmgOutputs_ToOpp.Add(dmgAmount);
		}
	}

	private void CheckDmgTargets_DealingDmgToSelf(int dmgAmount, int actualHpLoss)
	{
		// Per-card combat stats: actual HP lost by the victim — shield-soaked and overkill
		// amounts excluded.
		var victimSide = myCardScript.myStatusRef == combatManager.ownerPlayerStatusRef ? CardFaction.Player : CardFaction.Enemy;
		CombatPerCardStatsTracker.Me?.RecordDamage(myCardScript, actualHpLoss, victimSide);

		if (myCardScript.myStatusRef == combatManager.ownerPlayerStatusRef)
		{
			AppendLog("// " + GameColorPalette.Me.friendly.OpenTag + "你的</color>[" + GameColorPalette.Me.friendly.OpenTag + myCard.name + "</color>]对" + GameColorPalette.Me.friendly.OpenTag + "你</color>造成了[" + GameColorPalette.Me.damage.OpenTag + (dmgAmount) + "</color>]点伤害");
			GameEventStorage.me.onMyPlayerTookDmg?.RaiseOwner();
			GameEventStorage.me.onTheirPlayerTookDmg?.RaiseOpponent();
			DeckTester.me.deckADmgOutputs_ToSelf.Add(dmgAmount);
		}
		else
		{
			AppendLog("// " + GameColorPalette.Me.enemy.OpenTag + "敌方</color>[" + GameColorPalette.Me.enemy.OpenTag + myCard.name + "</color>]对" + GameColorPalette.Me.enemy.OpenTag + "敌人</color>造成了[" + GameColorPalette.Me.damage.OpenTag + (dmgAmount) + "</color>]点伤害");
			GameEventStorage.me.onMyPlayerTookDmg?.RaiseOpponent();
			GameEventStorage.me.onTheirPlayerTookDmg?.RaiseOwner();
			DeckTester.me.deckBDmgOutputs_ToSelf.Add(dmgAmount);
		}
	}

	private void CheckHealTargets_HealingSelf(int healAmount)
	{
		if (myCardScript.myStatusRef == combatManager.ownerPlayerStatusRef)
		{
			AppendLog("// " + GameColorPalette.Me.friendly.OpenTag + "你的</color>[" + GameColorPalette.Me.friendly.OpenTag + myCard.name + "</color>]为" + GameColorPalette.Me.friendly.OpenTag + "你</color>恢复了[" + GameColorPalette.Me.heal.OpenTag + (healAmount + healAmountAlter) + "</color>]点生命");
			GameEventStorage.me.onMyPlayerHealed?.RaiseOwner();
			GameEventStorage.me.onTheirPlayerHealed?.RaiseOpponent();
		}
		else
		{
			AppendLog("// " + GameColorPalette.Me.enemy.OpenTag + "敌方</color>[" + GameColorPalette.Me.enemy.OpenTag + myCard.name + "</color>]为" + GameColorPalette.Me.enemy.OpenTag + "敌人</color>恢复了[" + GameColorPalette.Me.heal.OpenTag + (healAmount + healAmountAlter) + "</color>]点生命");
			GameEventStorage.me.onMyPlayerHealed?.RaiseOpponent();
			GameEventStorage.me.onTheirPlayerHealed?.RaiseOwner();
		}
	}

	private void CheckHealTargets_HealingOpponent(int healAmount)
	{
		if (myCardScript.theirStatusRef == combatManager.ownerPlayerStatusRef)
		{
			AppendLog("// " + GameColorPalette.Me.enemy.OpenTag + "敌方</color>[" + GameColorPalette.Me.enemy.OpenTag + myCard.name + "</color>]为" + GameColorPalette.Me.friendly.OpenTag + "你</color>恢复了[" + GameColorPalette.Me.heal.OpenTag + (healAmount + healAmountAlter) + "</color>]点生命");
			GameEventStorage.me.onMyPlayerHealed?.RaiseOwner();
			GameEventStorage.me.onTheirPlayerHealed?.RaiseOpponent();
		}
		else
		{
			AppendLog("// " + GameColorPalette.Me.friendly.OpenTag + "你的</color>[" + GameColorPalette.Me.friendly.OpenTag + myCard.name + "</color>]为" + GameColorPalette.Me.enemy.OpenTag + "敌人</color>恢复了[" + GameColorPalette.Me.heal.OpenTag + (healAmount + healAmountAlter) + "</color>]点生命");
			GameEventStorage.me.onMyPlayerHealed?.RaiseOpponent();
			GameEventStorage.me.onTheirPlayerHealed?.RaiseOwner();
		}
	}
	
	#endregion
}
