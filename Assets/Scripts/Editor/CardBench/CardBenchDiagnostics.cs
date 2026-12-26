using System.Collections.Generic;
using System.Text.RegularExpressions;
using DefaultNamespace;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Read-only wiring diagnostics for Card Bench: catches cards that look like attackers but have no
/// AttackEffect child (printed ATK never attacks on its own) and AttackEffect children that nothing
/// on the card references. Works on both prefab assets and live bench instances without side effects.
/// </summary>
public static class CardBenchDiagnostics
{
	// Self-attack segment after stripping <...> tags and whitespace; mentions of 攻击力 / 攻击次数
	// or other cards' attacks never match because the segment must start with 攻击 followed by
	// an optional strike count and then end or hit a comma separator.
	private static readonly Regex SelfAttackSegmentRegex = new Regex(
		@"^攻击([0-9]+次|[x×][0-9]+)?($|[,，])", RegexOptions.Compiled);
	private static readonly Regex RichTextTagRegex = new Regex(@"<[^>]+>", RegexOptions.Compiled);
	private static readonly Regex WhitespaceRegex = new Regex(@"\s+", RegexOptions.Compiled);

	public const string PrefixPrintedAttackNoEffect = "[CardBench/PrintedAttackWithoutAttackEffect]";
	public const string PrefixDescAttackNoEffect = "[CardBench/DescAttackWithoutAttackEffect]";
	public const string PrefixUnboundAttackEffect = "[CardBench/UnboundAttackEffect]";

	public static bool HasSelfAttackClause(string cardDesc)
	{
		if (string.IsNullOrEmpty(cardDesc)) return false;
		string stripped = RichTextTagRegex.Replace(cardDesc, "");
		string[] segments = stripped.Split(';');
		foreach (string rawSegment in segments)
		{
			string segment = WhitespaceRegex.Replace(rawSegment, "");
			if (SelfAttackSegmentRegex.IsMatch(segment)) return true;
		}
		return false;
	}

	public static List<string> Inspect(GameObject cardObject)
	{
		var warnings = new List<string>();
		if (cardObject == null) return warnings;

		CardScript card = cardObject.GetComponent<CardScript>();
		if (card == null) return warnings;

		string id = string.IsNullOrEmpty(card.cardTypeID) ? cardObject.name : card.cardTypeID;
		AttackEffect[] attackEffects = cardObject.GetComponentsInChildren<AttackEffect>(true);
		bool hasAttackEffect = attackEffects.Length > 0;

		if (!hasAttackEffect && (card.printedAttack > 0 || card.attackGrowth > 0))
		{
			warnings.Add(PrefixPrintedAttackNoEffect + " '" + id + "' has printedAttack=" + card.printedAttack
				+ " attackGrowth=" + card.attackGrowth + " but no AttackEffect child: printed ATK never attacks on its own"
				+ " and PerformAttackAs on it silently no-ops.");
		}

		if (!hasAttackEffect && HasSelfAttackClause(card.cardDesc))
		{
			warnings.Add(PrefixDescAttackNoEffect + " '" + id + "' cardDesc declares a self-attack clause but the card has"
				+ " no AttackEffect child: either it only attacks via external PerformAttackAs drivers or its attack is miswired. cardDesc="
				+ card.cardDesc);
		}

		if (hasAttackEffect)
		{
			foreach (AttackEffect attackEffect in attackEffects)
			{
				if (attackEffect == null || IsAttackEffectReferenced(cardObject, attackEffect)) continue;
				warnings.Add(PrefixUnboundAttackEffect + " '" + id + "' AttackEffect at '" + RelativePath(cardObject.transform, attackEffect.transform)
					+ "' is not referenced by any CostNEffectContainer.effectEvent, GameEventListener.response, or serialized component field:"
					+ " it will not attack on reveal/listener triggers unless an external PerformAttackAs drives it.");
			}
		}

		return warnings;
	}

	private static bool IsAttackEffectReferenced(GameObject root, AttackEffect target)
	{
		foreach (CostNEffectContainer container in root.GetComponentsInChildren<CostNEffectContainer>(true))
		{
			if (container != null && UnityEventTargetsReference(container.effectEvent, target)) return true;
		}
		foreach (GameEventListener listener in root.GetComponentsInChildren<GameEventListener>(true))
		{
			if (listener != null && UnityEventTargetsReference(listener.response, target)) return true;
		}

		foreach (MonoBehaviour behaviour in root.GetComponentsInChildren<MonoBehaviour>(true))
		{
			if (behaviour == null || ReferenceEquals(behaviour, target)) continue;
			var so = new SerializedObject(behaviour);
			SerializedProperty prop = so.GetIterator();
			bool enterChildren = true;
			while (prop.Next(enterChildren))
			{
				enterChildren = false;
				if (prop.propertyType != SerializedPropertyType.ObjectReference) continue;
				if (ReferenceEquals(prop.objectReferenceValue, target)) return true;
			}
		}
		return false;
	}

	private static bool UnityEventTargetsReference(UnityEngine.Events.UnityEvent unityEvent, Object target)
	{
		if (unityEvent == null) return false;
		for (int i = 0; i < unityEvent.GetPersistentEventCount(); i++)
		{
			if (ReferenceEquals(unityEvent.GetPersistentTarget(i), target)) return true;
		}
		return false;
	}

	private static string RelativePath(Transform root, Transform target)
	{
		if (target == root) return target.name + " (root)";
		var parts = new List<string>();
		Transform cursor = target;
		while (cursor != null && cursor != root)
		{
			parts.Insert(0, cursor.name);
			cursor = cursor.parent;
		}
		return string.Join("/", parts.ToArray());
	}
}
