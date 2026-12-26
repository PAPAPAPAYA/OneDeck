#!/usr/bin/env bash
# Compare ShopPoolRef.deck with sellable 4.0 card prefabs.
# Shop rarity folders are the allowlist; tests, default baselines and retired cards are not merchandise.
# Usage: bash check-shop-pool.sh [project-root]

set -euo pipefail

PROJECT_ROOT="${1:-.}"
cd "$PROJECT_ROOT"

SHOP_POOL="Assets/SORefs/ShopRefs/ShopPoolRef.asset"
CARD_ROOT="Assets/Prefabs/Cards/4.0"

if [ ! -f "$SHOP_POOL" ]; then
	echo "Error: ShopPoolRef not found at $SHOP_POOL" >&2
	exit 1
fi
if [ ! -d "$CARD_ROOT" ]; then
	echo "Error: 4.0 card folder not found at $CARD_ROOT" >&2
	exit 1
fi

work_dir=$(mktemp -d)
trap 'rm -rf "$work_dir"' EXIT
deck_guids="$work_dir/deck_guids"
prefab_guids="$work_dir/prefab_guids"
guid_map="$work_dir/guid_map"
missing="$work_dir/missing"
orphaned="$work_dir/orphaned"

# The deck list ends when the next top-level serialized field starts.
awk '/^  deck:/{flag=1; next} /^  [a-zA-Z_].*:/{flag=0} flag' "$SHOP_POOL" \
	| grep -oE '[0-9a-f]{32}' \
	| sort -u > "$deck_guids"

# Scan only the three shop rarity folders; ZOMBIE is a default baseline, not a shop card.
find "$CARD_ROOT/0_Common" "$CARD_ROOT/1_Uncommon" "$CARD_ROOT/2_Rare" \
	-type f -name '*.prefab' -print0 \
	| while IFS= read -r -d '' prefab; do
		meta="${prefab}.meta"
		if [ -f "$meta" ]; then
			grep -m1 '^guid:' "$meta" | awk '{print $2}' | tr -d '\r'
		fi
	done \
	| sort -u > "$prefab_guids"

find "$CARD_ROOT" -type f -name '*.prefab.meta' -print0 \
	| while IFS= read -r -d '' meta; do
		grep -m1 '^guid:' "$meta" | awk -v m="$meta" '{print $2 "|" m}' | tr -d '\r'
	done > "$guid_map"

prefab_count=$(wc -l < "$prefab_guids" | tr -d ' ')
deck_count=$(wc -l < "$deck_guids" | tr -d ' ')
comm -23 "$prefab_guids" "$deck_guids" > "$missing"
comm -13 "$prefab_guids" "$deck_guids" > "$orphaned"
missing_count=$(wc -l < "$missing" | tr -d ' ')
orphaned_count=$(wc -l < "$orphaned" | tr -d ' ')

echo "=== Summary ==="
echo "Eligible shop prefabs: $prefab_count"
echo "Entries in ShopPoolRef deck: $deck_count"

show_guids() {
	while IFS= read -r guid; do
		meta_path=$(awk -F'|' -v g="$guid" '$1 == g {print $2; exit}' "$guid_map")
		if [ -n "$meta_path" ]; then
			echo "$guid -> ${meta_path%.meta}"
		else
			echo "$guid"
		fi
	done < "$1"
}

echo ""
echo "=== Prefabs NOT in ShopPoolRef (missing: $missing_count) ==="
if [ ! -s "$missing" ]; then echo "None"; else show_guids "$missing"; fi
echo ""
echo "=== ShopPoolRef entries NOT in the eligible shop folders (orphaned: $orphaned_count) ==="
if [ ! -s "$orphaned" ]; then echo "None"; else show_guids "$orphaned"; fi

if [ "$missing_count" -ne 0 ] || [ "$orphaned_count" -ne 0 ]; then
	exit 1
fi
