# Archived Tools

Retired (`archived`) and superseded (`deprecated`) scripts kept for historical reference and
reproducibility of past analyses, not for routine pipelines. Every script in this directory (including
subdirectories) must carry a `Status` header (`archived` with a `Note`, or `deprecated` with a
`Superseded-By` pointer) and validate via `python tools/scripts/build_tool_index.py --check`.

Authoritative per-file index (with `Superseded-By` / `Note` for each entry): `docs/ToolIndex.md`.

Layout and highlights:

- `outer_loop_sim.py`: models the retired 2026-11-28 pack `g` x `p_gold` economy from
	`docs/archive/OuterLoop_MetaProgression_Design_2026-11-28.md`.
- Executed DO-NOT-RERUN prefab migrations: `apply_revive_gate_prefabs.py`, `apply_revive_gate_prefabs_2.py`,
	`apply_rr_gate_mirror.py`, `make_test_loop_hub.py` (each records its originating plan in `Note`).
- Superseded comparators and extractors (`Status: deprecated`, `Superseded-By` points to the live tool):
	`compare_*.py`, `compare_cards.py`, `side_by_side.py` -> `tools/check_consistency.py`;
	`extract_cards_4_0.py`, `inventory_cards.py`, `analyze_prefabs.py`, `check_prefabs.py` ->
	`tools/scripts/extract_card_prefabs.py`; `_sync_descs*.js`, `notion_set_unity_status_40db.js` ->
	`tools/outputs/notion_push_40db.js`.
- Executed one-off Notion page/description/rename scripts (`notion_*`, `_refresh_notion_token_once.js`),
	one-off Obsidian vault passes (`create_index_notes.py`, `obsidian_related_to.py`,
	`update_obsidian_card_tags.py`), ad-hoc report charting (`battle_chart.py`), and retired April static
	test-plan generation (`generate_test_plans.py`).
- `mcp_call.py` (`deprecated`): hand-rolled HTTP MCP client superseded by native in-session MCP tools.
- `pose-refs-water-walk/`: self-contained bundle of 19 helper scripts for the 2026-11-05 water-walk /
	pool-exit art pose reference study, kept together as a historical snapshot.
