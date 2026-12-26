---
name: unity-card-design-documenter
last_reviewed: 2026-12-20
description: Catalog or export OneDeck card designs from a prefab folder into one Markdown document. Use when asked to document/export the current card roster; not for card balance audits or Notion sync.
---

# Unity Card Design Documenter

Generate a dated snapshot from the **current 4.0 prefabs** (`Assets/Prefabs/Cards/4.0/**`) or a user-specified folder. Do not use the retired 3.0 path or the deleted 3.0 batch template.

1. **Choose scope explicitly.** Prefer the active `ShopPoolRef` set when the user means the shop; directory scope includes tests/default baselines. State which denominator was used.
2. **Read serialized data the supported way.** Use the `unity-read-prefab-serialized` skill / `execute_code` with `PrefabUtility.LoadPrefabContents`, real components and `SerializedObject`. Capture root `CardScript`: `cardTypeID`, `displayName`, `cardDesc`, `rarity`, `printedAttack`, `cardType`, `lifeMax`, `isPassive`, `utilityKind`, `physicalDeckCard`, `occupiesDeckSlot`, `myTags`, `myStatusEffects`. Do not query removed 3.0 fields (`isMinion`, `buryCost`, `delayCost`, `exposeCost`, `minionCost*`).
3. **Capture bindings as evidence.** For each root `GameEventListener` record its event asset name, each `CostNEffectContainer`, and persistent-call target type/method/mode/arguments from `effectEvent` (plus pre/check/cost calls where relevant). Do not hard-code a fixed effect-field table; names drift. Emit deterministic UTF-8 JSON or one escaped record per card; keep generation logs reproducible and discard temporary logs if not deliverable.
4. **Render Markdown from the captured data.** Overview with scope/date/count/rarity breakdown; category sections; compact per-card tables: displayName (`cardTypeID`), tags/status, cardDesc, containers → trigger → calls. Show raw values; do not translate bindings into unverified behavior claims. If a standalone generator is kept, it reads the captured snapshot and does not require Unity; read generated Chinese from its file, not the Windows console.
5. **Write one output** at `docs/<Scope>_CardDesign.md` (overwrite by default, no v5/v6 archives). Report sample count and any unparsed components; never silently omit them.

Existing templates in `references/` are output formatting examples only. Any C# template that references 3.0 fields is obsolete; current code is authoritative.
