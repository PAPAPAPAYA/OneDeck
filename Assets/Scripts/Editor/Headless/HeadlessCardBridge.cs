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
	/// True when the reference already points at one of the fixture's own GameEvent instances.
	/// A clone of a bridged card copies those references; they have an empty name because the
	/// fixture creates them with CreateInstance. Treating them as real assets made
	/// MapRealEventToFixtureEvent log "Unmapped GameEvent asset ''" and left every cloned
	/// listener inert (Card Bench blind spot B, 2026-12-19: SLIME_4.0's copy had no deathrattle).
	/// </summary>
	public static bool IsFixtureEvent(GameEvent real, GameEventStorage storage)
	{
		if (real == null || storage == null) return false;
		foreach (FieldInfo field in typeof(GameEventStorage).GetFields(BindingFlags.Public | BindingFlags.Instance))
		{
			if (field.FieldType == typeof(GameEvent) && ReferenceEquals(field.GetValue(storage), real)) return true;
		}
		return false;
	}

	/// <summary>
	/// Maps a real serialized event asset to the fixture's equivalent instance, or null when
	/// the asset has no fixture counterpart (the listener then stays inert in the fixture).
	/// </summary>
	public static GameEvent MapRealEventToFixtureEvent(GameEvent real, GameEventStorage storage)
	{
		if (real == null) return null;
		if (IsFixtureEvent(real, storage)) return real;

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

	private const string ValueTrackerManagerScriptGuid = "38cabddb164646d4ba57306b2b52ec22";
	private static readonly string GameScenePath = System.IO.Path.Combine(Application.dataPath, "Scenes/GameScene.unity");
	private static Dictionary<ScriptableObject, FieldInfo> s_TrackingAssetFields;

	/// <summary>
	/// Production reads counters through the persistent IntSO assets serialized on GameScene's
	/// ValueTrackerManager, and card prefabs point at those same assets (for example
	/// AttackGiverEffect.ownerIntSO -> FriendlyExiledByOwnerThisRoundRef.asset). The headless
	/// managers use fresh CreateInstance copies instead, so without redirecting the prefab-side
	/// references the two ends disagree: the rig counter is 2 while the effect reads 0. That
	/// silently neutered the 8 cards reading ownerIntSO/enemyIntSO (Card Bench blind spot A,
	/// 2026-12-19). The map is parsed from GameScene because asset file names do not always
	/// match the VTM field names (TotalPowerCountRef vs totalPowerCountInDeckRef, ...).
	/// </summary>
	private static Dictionary<ScriptableObject, FieldInfo> TrackingAssetFields()
	{
		if (s_TrackingAssetFields != null) return s_TrackingAssetFields;
		s_TrackingAssetFields = new Dictionary<ScriptableObject, FieldInfo>();
		if (!System.IO.File.Exists(GameScenePath)) return s_TrackingAssetFields;

		string[] lines = System.IO.File.ReadAllLines(GameScenePath);
		int scriptLine = -1;
		for (int i = 0; i < lines.Length; i++)
		{
			if (lines[i].Contains(ValueTrackerManagerScriptGuid)) { scriptLine = i; break; }
		}
		if (scriptLine < 0) return s_TrackingAssetFields;

		const string reference = ": {fileID: 11400000, guid: ";
		for (int i = scriptLine + 1; i < lines.Length && !lines[i].StartsWith("--- !u!", StringComparison.Ordinal); i++)
		{
			string line = lines[i];
			// Scene YAML indents with two spaces, not tabs.
			if (!line.StartsWith("  ", StringComparison.Ordinal) || line.StartsWith("   ", StringComparison.Ordinal)) continue;
			int colon = line.IndexOf(reference, StringComparison.Ordinal);
			if (colon < 0) continue;
			int guidStart = colon + reference.Length;
			if (guidStart + 32 > line.Length) continue;
			string fieldName = line.Substring(2, colon - 2);
			string guid = line.Substring(guidStart, 32);
			string assetPath = UnityEditor.AssetDatabase.GUIDToAssetPath(guid);
			if (string.IsNullOrEmpty(assetPath)) continue;
			var asset = UnityEditor.AssetDatabase.LoadAssetAtPath<ScriptableObject>(assetPath);
			var field = typeof(ValueTrackerManager).GetField(fieldName, BindingFlags.Public | BindingFlags.Instance);
			if (asset != null && field != null) s_TrackingAssetFields[asset] = field;
		}
		return s_TrackingAssetFields;
	}

	/// <summary>
	/// Redirects serialized references that still point at a production tracking asset to the
	/// headless manager's live IntSO instance, so writes through ValueTrackerManager.me and
	/// reads through effect fields hit the same object. Only asset refs are redirected: the
	/// smoke test that assigns fresh IntSOs before bridging keeps its own instances.
	/// </summary>
	private static void RebindTrackingReferences(GameObject card)
	{
		var tracker = ValueTrackerManager.me;
		var assetFields = TrackingAssetFields();
		if (tracker == null || assetFields.Count == 0) return;

		var assetToRigRef = new Dictionary<ScriptableObject, ScriptableObject>();
		foreach (var pair in assetFields)
		{
			var rigRef = pair.Value.GetValue(tracker) as ScriptableObject;
			if (rigRef != null && !ReferenceEquals(rigRef, pair.Key)) assetToRigRef[pair.Key] = rigRef;
		}
		if (assetToRigRef.Count == 0) return;

		foreach (var component in card.GetComponentsInChildren<Component>(true))
		{
			if (component == null) continue;
			var so = new UnityEditor.SerializedObject(component);
			bool changed = false;
			var property = so.GetIterator();
			while (property.NextVisible(true))
			{
				if (property.propertyType != UnityEditor.SerializedPropertyType.ObjectReference) continue;
				var current = property.objectReferenceValue as ScriptableObject;
				if (current == null || !assetToRigRef.TryGetValue(current, out var rigRef)) continue;
				property.objectReferenceValue = rigRef;
				changed = true;
			}
			if (changed) so.ApplyModifiedPropertiesWithoutUndo();
		}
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

		RebindTrackingReferences(card);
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
