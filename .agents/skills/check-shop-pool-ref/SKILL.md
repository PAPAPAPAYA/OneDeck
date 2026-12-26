---
name: check-shop-pool-ref
last_reviewed: 2026-12-20
description: Verify that the OneDeck ShopPoolRef ScriptableObject matches the eligible 4.0 shop-card prefabs. Use when the user asks to check, validate, compare, audit, or sync ShopPoolRef against the card prefabs.
---

# Check ShopPoolRef

Run the bundled script to compare `Assets/SORefs/ShopRefs/ShopPoolRef.asset` against the eligible shop-card prefabs under `Assets/Prefabs/Cards/4.0/`.

The eligible set is the three shop rarity folders (`0_Common`, `1_Uncommon`, `2_Rare`). Exclude test cards (`-1_Test`), `_DONT INCLUDE`, and the non-shop default baseline (`_Default cards/ZOMBIE.prefab`). `ZOMBIE` is a playable baseline, not merchandise; never add it to `ShopPoolRef` to silence a diff. The script exits non-zero on any missing or orphaned GUID.

## Usage

From the project root:

```bash
bash .agents/skills/check-shop-pool-ref/scripts/check-shop-pool.sh
```

Or with an explicit project root:

```bash
bash .agents/skills/check-shop-pool-ref/scripts/check-shop-pool.sh "d:/Unity Projects/OneDeck"
```

## What it does

1. Locates the 4.0 card folder (the directory under `Assets/Prefabs/Cards` whose name starts with `4.0`).
2. Collects GUIDs from `.prefab` files in the three shop rarity folders only.
3. Extracts GUIDs from `ShopPoolRef.asset`'s `deck` list.
4. Reports:
   - Total eligible prefab count vs. ShopPoolRef deck count.
   - Prefabs missing from `ShopPoolRef`.
   - `ShopPoolRef` entries that are not a 4.0 prefab (orphaned/removed).
