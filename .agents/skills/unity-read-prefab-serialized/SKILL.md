---
name: unity-read-prefab-serialized
last_reviewed: 2026-12-20
description: Read serialized Unity prefab components, fields, references and UnityEvent calls through Unity MCP execute_code. Use for programmatic inspection of current OneDeck card prefabs and other serialized assets.
---

# Read Prefab Serialized Data

Use the connected Unity Editor (`execute_code`, then `read_console`). The old 3.0 field templates were deleted; inspect the **current** component type and serialize everything you rely on.

1. Load with `AssetDatabase.LoadAssetAtPath<GameObject>(path)` for read-only inspection. For edits use `PrefabUtility.LoadPrefabContents`, save/unload in `finally`.
2. Get root/children with `GetComponent<T>()` / `GetComponentsInChildren<T>(true)`; for dynamic types match `GetType().Name` (do not rely on `Type.GetType("X, Assembly-CSharp")`).
3. Read public fields directly and Unity-managed data through `new SerializedObject(component)`. Do not assume removed fields exist: `rg "public .* fieldName" Assets/Scripts` first.
4. For a UnityEvent, walk `FindProperty("effectEvent").FindPropertyRelative("m_PersistentCalls.m_Calls")`; record each call's `m_TargetAssemblyTypeName`, `m_MethodName`, `m_Mode`, `m_Arguments`, `m_CallState`, and target reference. For arrays/lists record `arraySize` and each element; for enum properties record `enumDisplayNames[enumValueIndex]` and raw int. Emit escaped single-line JSON or UTF-8 file records, including component type and asset path.
5. If a `.cs` file changed first, follow the project's compile-refresh rule; reading a stale assembly is not evidence. Assert expected type/field presence and fail loudly if missing.

Current card root fields include `cardTypeID`, `displayName`, `cardDesc`, `rarity`, `printedAttack`, `cardType`, `lifeMax`, `isPassive`, `utilityKind`, `physicalDeckCard`, `occupiesDeckSlot`, `myTags`, `myStatusEffects` (`Assets/Scripts/Card/CardScript.cs`). Costs (`buryCost`, `delayCost`, `exposeCost`, `minionCost*`) and `isMinion` are retired; use `cardType == Creature` / `IsCreature` when that is the question. Commands and field lists in old prose are examples, not schema—the serialized type is authoritative.
