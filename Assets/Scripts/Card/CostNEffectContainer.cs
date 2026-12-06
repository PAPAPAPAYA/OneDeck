using System;
using System.Collections.Generic;
using DefaultNamespace;
using DefaultNamespace.SOScripts;
using UnityEditor;
using UnityEngine;
using UnityEngine.Events;

// UnityEvents cannot return values, so a CheckCost_* cannot report success directly:
// it bumps the fail flag and InvokeEffectEvent reads it.
public class CostNEffectContainer : MonoBehaviour
{
	/// <summary>
	/// Batch-reaction granularity (2026-09-10): the loop guard normally lets a (card, container)
	/// pair fire once per open chain. When a listener reacts to a per-card raised event
	/// (OnFriendlyCardBuried / OnFriendlyCardRevived / OnFriendlyCardGainedAttack /
	/// OnFriendlyCardExiled) and this is set, every DISTINCT context card (the lastCardX
	/// field the raiser loop sets right before raising) may fire the container once each
	/// within the same chain; same-target repeats stay blocked so reactive chains cannot
	/// loop back. Append-only: containers serialize this as an int.
	/// </summary>
	public enum BatchContextSource
	{
		None = 0,
		LastCardBuried = 1,
		LastCardRevived = 2,
		LastCardGainedAttack = 3,
		LastCardExiled = 4
	}
	#region GET MY CARD SCRIPT

	private CardScript _myCardScript;

	private void OnEnable()
	{
		if (GetComponentInParent<CardScript>())
		{
			_myCardScript = GetComponentInParent<CardScript>();
		}
	}

	#endregion


	[Header("Cost Variables")]
	[Tooltip("Cursed Card Type ID, used for specific cost checking")]
	public StringSO cursedCardTypeID;
	[Tooltip("Target Card Type ID for cost checking (e.g., 'fly')")]
	public StringSO targetCardTypeID;
	[Header("Batch Reaction (4.0)")]
	[Tooltip("When set, the loop guard keys on the last raised context card (batch granularity) instead of the legacy once-per-chain rule. Append-only enum.")]
	public BatchContextSource batchContextSource = BatchContextSource.None;

	[Header("Cost and Effect Events")]
	public UnityEvent checkCostEvent;
	[Tooltip("assign effect component's function")]
	public UnityEvent effectEvent;

	[Header("Gate Mirror (4.0)")]
	[Tooltip("Optional: cost fails while this ReviveEffect's per-round gate is spent, so paired cost-paying effects (e.g. exile) do not fire without their payoff.")]
	public ReviveEffect gateSource;

	private int _costNotMetFlag = 0;
	private readonly List<string> _costFailMessages = new();

	public void SetCostNotMet(string failMessage)
	{
		_costNotMetFlag++;
		_costFailMessages.Add(failMessage);
	}

	/// <summary>
	/// Void wrapper for UnityEvent binding compatibility.
	/// Use this when assigning via Inspector or UnityEventTools.
	/// </summary>
	public void InvokeEffectEventVoid()
	{
		InvokeEffectEvent();
	}

	public CostCheckResult InvokeEffectEvent()
	{
		_costNotMetFlag = 0;
		_costFailMessages.Clear();
		checkCostEvent?.Invoke();

		if (_costNotMetFlag > 0)
		{
			var result = new CostCheckResult(false, new List<string>(_costFailMessages));

			// VISUAL-FIX(2026-06-07): Capture shake animation into the effect recorder system
			// so it plays in sequence with other effects (e.g. cost-fail shake before the next
			// succeeding effect's animations). Previously shake was fire-and-forget outside the recorder.
			if (EffectChainManager.Me != null)
			{
				EffectChainManager.Me.CheckShouldIStartANewChain(_myCardScript.gameObject, gameObject);
				EffectChainManager.Me.MakeANewEffectRecorder(_myCardScript.gameObject, gameObject);
				var recorder = EffectChainManager.Me.currentEffectRecorder.GetComponent<EffectRecorder>();
				recorder.isCostFailRecorder = true;
				recorder.animationRequests.Add(new AnimationRequest {
					type = AnimationRequestType.Shake,
					targetCard = _myCardScript.gameObject,
					duration = 0.4f
				});
				EffectChainManager.Me.PopCurrentRecorder();
			}

			CostResultPresenter.me?.PresentCostFailure(result, _myCardScript, this);
			_costFailMessages.Clear();
			return result;
		}

		ValueTrackerManager.me?.UpdateAllTrackers();

		var loopGuardKey = "(" + _myCardScript.cardID + ") " + _myCardScript.gameObject.name + ": " + gameObject.name;
		int openedChains = EffectChainManager.Me != null ? EffectChainManager.Me.openedEffectRecorders.Count : -1;
		int chainDepth = EffectChainManager.Me != null ? EffectChainManager.Me.chainDepth : -1;
		string parentChainID = EffectChainManager.Me != null && EffectChainManager.Me.currentEffectRecorderParent != null ? EffectChainManager.Me.currentEffectRecorderParent.GetComponent<DefaultNamespace.EffectRecorder>().chainID.ToString() : "null";

		if (EffectChainManager.Me.lastEffectObject == gameObject)
		{

			return CostCheckResult.Success(); // prevent effect invoking self
		}
		EffectChainManager.Me.CheckShouldIStartANewChain(_myCardScript.gameObject, gameObject);
		EffectChainManager.Me.MakeANewEffectRecorder(_myCardScript.gameObject, gameObject);

		if (EffectChainManager.Me.EffectCanBeInvoked(loopGuardKey))
		{
			EffectChainManager.Me.lastEffectObject = gameObject;

			// Per-card combat stats: count every successful container invocation (inside the
			// EffectCanBeInvoked branch only — loop-guard early return above must not count).
			CombatPerCardStatsTracker.Me?.RecordTrigger(_myCardScript);

			effectEvent?.Invoke();
		}
		else
		{

		}

		// Pop recorder from stack so outer effects see their own recorder again
		EffectChainManager.Me?.PopCurrentRecorder();

		return CostCheckResult.Success();
	}

	#region check cost funcs

	public void CheckCost_Rested()
	{
		if (!_myCardScript.myStatusEffects.Contains(EnumStorage.StatusEffect.Rest)) return;
		
		for (var i = _myCardScript.myStatusEffects.Count - 1; i >= 0; i--)
		{
			if (_myCardScript.myStatusEffects[i] == EnumStorage.StatusEffect.Rest)
			{
				_myCardScript.myStatusEffects.RemoveAt(i);
				break;
			}
		}
		
		CombatInfoDisplayer.me.RefreshDeckInfo();
		
		_costNotMetFlag++;
		var cardOwnerInfo = CombatInfoDisplayer.me.ReturnCardOwnerInfo(_myCardScript.myStatusRef);
		_costFailMessages.Add(
			"// [休息]状态已消耗," +
			cardOwnerInfo +
			" [" + _myCardScript.gameObject.name + "]跳过本回合\n");
	}

	public void CheckCost_Infected()
	{
		if (_myCardScript.myStatusEffects.Contains(EnumStorage.StatusEffect.Infected))
		{
		}
		else
		{
			_costNotMetFlag++;
		}
	}

	public void CheckCost_Mana(int manaRequired)
	{
		if (EnumStorage.DoesListContainAmountOfStatusEffect(_myCardScript.myStatusEffects, manaRequired, EnumStorage.StatusEffect.Mana)) return;
		_costNotMetFlag++;
		_costFailMessages.Add("// [法力]不足,无法激活[" + _myCardScript.gameObject.name + "]\n");
	}

	public void CheckCost_Power(int powerRequired)
	{
		if (EnumStorage.DoesListContainAmountOfStatusEffect(_myCardScript.myStatusEffects, powerRequired, EnumStorage.StatusEffect.Power)) return;
		_costNotMetFlag++;
		_costFailMessages.Add("// [力量]不足,无法激活[" + _myCardScript.gameObject.name + "]\n");
	}

	[System.Obsolete("Graveyard mechanic removed; kept only for legacy prefab bindings")]
	public void CheckCost_InGrave()
	{
		return;
	}

	public void CheckCost_HasEnemyCardInCombinedDeck(int enemyCardCount)
	{
		int enemyCardFound = 0;
		foreach (var card in CombatManager.Me.combinedDeckZone)
		{
			if (card == null) continue;
			var cardScript = card.GetComponent<CardScript>();
			if (CombatManager.ShouldSkipEffectProcessing(cardScript)) continue;
			if (cardScript.myStatusRef != _myCardScript.myStatusRef)
			{
				enemyCardFound++;
				if (enemyCardFound >= enemyCardCount) break;
			}
		}

		if (enemyCardFound >= enemyCardCount) return;
		
		_costNotMetFlag++;
		_costFailMessages.Add("// 牌库中敌方卡牌不足,无法激活[" + _myCardScript.gameObject.name + "](需要" + enemyCardCount + "张)\n");
	}

	public void CheckCost_Counter(int counterRequired)
	{
		if (EnumStorage.DoesListContainAmountOfStatusEffect(_myCardScript.myStatusEffects, counterRequired, EnumStorage.StatusEffect.Counter)) return;
		_costNotMetFlag++;
		_costFailMessages.Add("// [计数]不足,无法激活[" + _myCardScript.gameObject.name + "](需要" + counterRequired + "层)\n");
	}

	/// <summary>Met when this card's index is lower than the Start Card's (closer to the deck bottom, revealed later).</summary>
	public void CheckCost_IndexBeforeStartCard()
	{
		var combinedDeck = CombatManager.Me.combinedDeckZone;
		
		int thisCardIndex = combinedDeck.IndexOf(_myCardScript.gameObject);
		if (thisCardIndex == -1)
		{
			_costNotMetFlag++;
			_costFailMessages.Add("// [" + _myCardScript.gameObject.name + "]不在牌库中\n");
			return;
		}
		
		int startCardIndex = -1;
		for (int i = 0; i < combinedDeck.Count; i++)
		{
			var cardScript = combinedDeck[i].GetComponent<CardScript>();
			if (cardScript != null && cardScript.isStartCard)
			{
				startCardIndex = i;
				break;
			}
		}
		
		if (startCardIndex == -1)
		{
			_costNotMetFlag++;
			_costFailMessages.Add("// 牌库中没有起始牌,[" + _myCardScript.gameObject.name + "]无法激活\n");
			return;
		}
		
		if (thisCardIndex < startCardIndex) return;
		
		_costNotMetFlag++;
		_costFailMessages.Add("// [" + _myCardScript.gameObject.name + "]不在起始牌之前\n");
	}

	/// <summary>Met when some enemy card matching cursedCardTypeID holds at least [powerCount] Power status effects.</summary>
	/// <param name="powerCount">Required Power status effect count (minimum, inclusive)</param>
	public void CheckCost_EnemyCursedCardHasPower(int powerCount)
	{
		if (cursedCardTypeID == null || string.IsNullOrEmpty(cursedCardTypeID.value))
		{
			_costNotMetFlag++;
			_costFailMessages.Add("// [" + _myCardScript.gameObject.name + "]诅咒卡牌类型ID未设置或为空\n");
			return;
		}

		foreach (var card in CombatManager.Me.combinedDeckZone)
		{
			if (card == null) continue;
			var cardScript = card.GetComponent<CardScript>();
			if (cardScript == null) continue;
			
			if (CombatManager.ShouldSkipEffectProcessing(cardScript)) continue;
			
			if (cardScript.myStatusRef == _myCardScript.myStatusRef) continue;
			
			if (cardScript.cardTypeID != cursedCardTypeID?.value) continue;
			
			int powerAmount = 0;
			foreach (var effect in cardScript.myStatusEffects)
			{
				if (effect == EnumStorage.StatusEffect.Power)
				{
					powerAmount++;
				}
			}
			
			if (powerAmount >= powerCount)
			{
				return;
			}
		}
		
		_costNotMetFlag++;
		_costFailMessages.Add("// 牌库中没有[" + cursedCardTypeID?.value + "]敌方卡牌拥有至少" + powerCount + "层[力量]\n");
	}

	public void CheckCost_EnemyCurseCardHasAttack(int requiredAttack)
	{
		if (cursedCardTypeID == null || string.IsNullOrEmpty(cursedCardTypeID.value))
		{
			_costNotMetFlag++;
			_costFailMessages.Add("// [" + _myCardScript.gameObject.name + "]诅咒卡牌类型ID未设置或为空\n");
			return;
		}

		foreach (var card in CombatManager.Me.combinedDeckZone)
		{
			if (card == null) continue;
			var cardScript = card.GetComponent<CardScript>();
			if (cardScript == null) continue;

			if (CombatManager.ShouldSkipEffectProcessing(cardScript)) continue;

			if (cardScript.myStatusRef == _myCardScript.myStatusRef) continue;

			if (cardScript.cardTypeID != cursedCardTypeID?.value) continue;

			if (cardScript.GetAttack() >= requiredAttack)
			{
				return;
			}
		}

		_costNotMetFlag++;
		_costFailMessages.Add("// 牌库中没有[" + cursedCardTypeID?.value + "]敌方卡牌拥有至少" + requiredAttack + "点攻击力\n");
	}

	public void CheckCost_OwnAttack(int requiredAttack)
	{
		if (_myCardScript.GetAttack() >= requiredAttack)
		{
			return;
		}

		_costNotMetFlag++;
		_costFailMessages.Add("// [" + _myCardScript.gameObject.name + "]攻击力不足" + requiredAttack + "\n");
	}

	public void CheckCost_HasOwnCardOfType(int requiredCount)
	{
		if (targetCardTypeID == null || string.IsNullOrEmpty(targetCardTypeID.value))
		{
			_costNotMetFlag++;
			_costFailMessages.Add("// [" + _myCardScript.gameObject.name + "]目标卡牌类型ID未设置或为空\n");
			return;
		}

		int matchingCardFound = 0;
		foreach (var card in CombatManager.Me.combinedDeckZone)
		{
			if (card == null) continue;
			var cardScript = card.GetComponent<CardScript>();
			if (CombatManager.ShouldSkipEffectProcessing(cardScript)) continue;
			if (cardScript.myStatusRef != _myCardScript.myStatusRef) continue;
			if (cardScript.cardTypeID != targetCardTypeID.value) continue;

			matchingCardFound++;
			if (matchingCardFound >= requiredCount) break;
		}

		if (matchingCardFound >= requiredCount) return;

		_costNotMetFlag++;
		_costFailMessages.Add("// 牌库中[" + targetCardTypeID.value + "]友方卡牌不足,无法激活[" + _myCardScript.gameObject.name + "](需要" + requiredCount + "张)\n");
	}

	/// <summary>
	/// Gate-mirror check (RIFT_REVIVER): while the referenced ReviveEffect's per-round gate
	/// is spent, fail the cost so the whole container (exile + revive) stays inert.
	/// </summary>
	public void CheckCost_ReviveGateOpen()
	{
		if (gateSource == null) return;
		if (!gateSource.IsGateSpent()) return;
		_costNotMetFlag++;
		_costFailMessages.Add("// [" + _myCardScript.gameObject.name + "]本回合复活次数已用完\n");
	}

	#endregion
}