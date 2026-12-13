using System;
using System.Collections.Generic;
using System.Reflection;
using DefaultNamespace;
using DefaultNamespace.Managers;
using DefaultNamespace.SOScripts;
using UnityEngine;
using Object = UnityEngine.Object;

/// <summary>
/// Single prefab-to-headless bridge shared by HeadlessCombatRig and the Edit Mode fixtures.
/// The per-test copies drifted: the legacy copy re-pointed every listener at onMeRevealed,
/// which silently rewrote cross-card triggers (the 2026-09-19 RELIC_CURSE_REVIVAL incident),
/// and the partial mapping table left 17 of the 24 card-bound events falling back to reveal.
/// Mapping is by asset name because the fixture builds its own GameEvent instances; an
/// unmapped event is logged as an error and the listener is left unregistered, so a wrong
/// trigger can never masquerade as production behavior.
/// </summary>
public static class HeadlessCardBridge
{
	/// <summary>Real GameEvent asset name -> GameEventStorage field. Naming exceptions are spelled out.</summary>
	private static readonly Dictionary<string, string> EventFieldByName = new Dictionary<string, string>(StringComparer.Ordinal)
	{
		{ "AfterShuffle", "afterShuffle" },
		{ "BeforeRoundFinished", "beforeRoundStart" }, // asset name is the round-START timepoint
		{ "BeforeStartCardReveal", "beforeStartCardReveal" },
		{ "OnAnyCardBuried", "onAnyCardBuried" },
		{ "OnAnyCardGainedAttack", "onAnyCardGainedAttack" },
		{ "OnAnyCardGotPower", "onAnyCardGotPower" },
		{ "OnAnyCardRevealed", "onAnyCardRevealed" },
		{ "OnAnyCardRevived", "onAnyCardRevived" },
		{ "OnEnemyCardGainedAttack", "onEnemyCardGainedAttack" },
		{ "OnEnemyCardRevived", "onEnemyCardRevived" },
		{ "OnEnemyCurseCardGainedAttack", "onEnemyCurseCardGainedAttack" },
		{ "OnEnemyCurseCardGotPower", "onEnemyCurseCardGotPower" },
		{ "OnFriendlyCardBuried", "onFriendlyCardBuried" },
		{ "OnFriendlyCardExiled", "onFriendlyCardExiled" },
		{ "OnFriendlyCardGainedAttack", "onFriendlyCardGainedAttack" },
		{ "OnFriendlyCardGotPower", "onFriendlyCardGotPower" },
		{ "OnFriendlyCardRevived", "onFriendlyCardRevived" },
		{ "OnFriendlyFlyExiled", "onFriendlyFlyExiled" },
		{ "OnFriendlyMinionAdded", "onFriendlyMinionAdded" },
		{ "OnHostileCardGotPower", "onEnemyCardGotPower" },
		{ "OnHostileCurseRevealed", "onEnemyCurseCardRevealed" },
		{ "OnHostileRevealed", "onHostileCardRevealed" },
		{ "OnMeBought", "onMeBought" },
		{ "OnMeBuried", "onMeBuried" },
		{ "OnMeGainedAttack", "onMeGainedAttack" },
		{ "OnMeGotPower", "onMeGotPower" },
		{ "OnMeGotStatusEffect", "onMeGotStatusEffect" },
		{ "OnMeRevealed", "onMeRevealed" },
		{ "OnMeRevived", "onMeRevived" },
		{ "OnMeStaged", "onMeStaged" },
		{ "OnMyPlayerHealed", "onMyPlayerHealed" },
		{ "OnMyPlayerShieldUpped", "onMyPlayerShieldUpped" },
		{ "OnMyPlayerTookDmg", "onMyPlayerTookDmg" },
		{ "OnRoundEnd", "onRoundEnd" },
		{ "OnTheirPlayerHealed", "onTheirPlayerHealed" },
		{ "OnTheirPlayerShieldUpped", "onTheirPlayerShieldUpped" },
		{ "OnTheirPlayerTookDmg", "onTheirPlayerTookDmg" },
		{ "OnThisTagResolverAttached", "onThisTagResolverAttached" },
		{ "onAnyCardAttacked", "onAnyCardAttacked" },
		{ "onAnyFriendlyCardAttacked", "onAnyFriendlyCardAttacked" },
	};

	/// <summary>
	/// Legacy assets with no GameEventStorage field (the graveyard mechanic was removed).
	/// Only _DEPRECATED prefabs reference them; a warning keeps the debt visible without
	/// failing every scan that happens to pass such a card.
	/// </summary>
	private static readonly HashSet<string> KnownUnmappedEvents = new HashSet<string>(StringComparer.Ordinal)
	{
		"OnMeSentToGrave",
		"OnAnyCardSentToGrave",
	};

	private static readonly FieldInfo EffectMyCard =
		typeof(EffectScript).GetField("myCard", BindingFlags.NonPublic | BindingFlags.Instance);
	private static readonly FieldInfo EffectMyCardScript =
		typeof(EffectScript).GetField("myCardScript", BindingFlags.NonPublic | BindingFlags.Instance);
	private static readonly FieldInfo EffectCombatManager =
		typeof(EffectScript).GetField("combatManager", BindingFlags.NonPublic | BindingFlags.Instance);
	private static readonly FieldInfo ContainerMyCardScript =
		typeof(CostNEffectContainer).GetField("_myCardScript", BindingFlags.NonPublic | BindingFlags.Instance);

	/// <summary>True when an event asset has a fixture counterpart or is a known legacy binding.</summary>
	public static bool HasFixtureMapping(GameEvent real)
	{
		if (real == null) return true;
		return EventFieldByName.ContainsKey(real.name) || KnownUnmappedEvents.Contains(real.name);
	}

	/// <summary>
	/// Maps a real serialized event asset to the fixture's equivalent instance, or null when
	/// the asset has no fixture counterpart (the listener then stays inert in the fixture).
	/// </summary>
	public static GameEvent MapRealEventToFixtureEvent(GameEvent real, GameEventStorage storage)
	{
		if (real == null) return null;

		if (!EventFieldByName.TryGetValue(real.name, out string fieldName))
		{
			if (KnownUnmappedEvents.Contains(real.name))
			{
				Debug.LogWarning("[HeadlessCardBridge] Legacy event '" + real.name + "' has no GameEventStorage field; the listener stays inert.");
			}
			else
			{
				Debug.LogError("[HeadlessCardBridge] Unmapped GameEvent asset '" + real.name
					+ "'; the listener stays inert instead of being mis-fired as onMeRevealed. Add the mapping to HeadlessCardBridge.");
			}
			return null;
		}

		var field = typeof(GameEventStorage).GetField(fieldName, BindingFlags.Public | BindingFlags.Instance);
		var mapped = field != null ? field.GetValue(storage) as GameEvent : null;
		if (mapped == null)
		{
			Debug.LogError("[HeadlessCardBridge] GameEventStorage." + fieldName + " is null; cannot map '" + real.name + "'.");
		}
		return mapped;
	}

	/// <summary>
	/// Injects the runtime-only references the game resolves at spawn, flips persistent calls
	/// from RuntimeOnly to EditorAndRuntime on the INSTANCE, and re-registers listeners against
	/// the fixture's event instances. Idempotent per card instance.
	/// </summary>
	public static void BridgeCard(GameObject card, CombatManager combatManager, GameEventStorage storage, HashSet<GameObject> bridged)
	{
		if (card == null || bridged == null || !bridged.Add(card)) return;

		var cardScript = card.GetComponent<CardScript>();
		if (cardScript == null)
		{
			Debug.LogError("[HeadlessCardBridge] Card prefab '" + card.name + "' has no root CardScript.");
			return;
		}

		foreach (var effect in card.GetComponentsInChildren<EffectScript>(true))
		{
			EffectMyCard?.SetValue(effect, card);
			EffectMyCardScript?.SetValue(effect, cardScript);
			EffectCombatManager?.SetValue(effect, combatManager);
		}

		foreach (var container in card.GetComponentsInChildren<CostNEffectContainer>(true))
		{
			ContainerMyCardScript?.SetValue(container, cardScript);
			ForceEditorCallState(container, "effectEvent");
			ForceEditorCallState(container, "checkCostEvent");
		}

		foreach (var listener in card.GetComponentsInChildren<GameEventListener>(true))
		{
			ForceEditorCallState(listener, "response");
			var target = MapRealEventToFixtureEvent(listener.@event, storage);
			if (target == null) continue;
			listener.@event = target;
			target.RegisterListener(listener);
		}
	}

	/// <summary>Flips one UnityEvent field's persistent calls from RuntimeOnly to EditorAndRuntime (instance copy only).</summary>
	public static void ForceEditorCallState(Object owner, string fieldPath)
	{
		var so = new UnityEditor.SerializedObject(owner);
		var calls = so.FindProperty(fieldPath + ".m_PersistentCalls.m_Calls");
		if (calls == null) return;
		for (int i = 0; i < calls.arraySize; i++)
		{
			var state = calls.GetArrayElementAtIndex(i).FindPropertyRelative("m_CallState");
			if (state != null) state.intValue = 1;
		}
		so.ApplyModifiedPropertiesWithoutUndo();
	}
}
