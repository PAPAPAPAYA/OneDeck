'use strict';

/**
 * OneDeck async-PvP backend.
 *
 * Endpoints:
 *   POST /api/players/register   - create player (username -> playerId)
 *   POST /api/decks              - upload a ghost deck snapshot
 *   GET  /api/decks/opponents    - batch-fetch opponent decks by session range
 *   POST /api/matches/report     - report a battle result (idempotent by reportId)
 *   POST /api/loop-reports       - report a confirmed infinity loop against a ghost deck
 *   POST /api/stats/snapshot     - upload lifetime cumulative stats (idempotent upsert)
 *   POST /api/runs               - upload one full run record (idempotent by runId)
 *   POST /api/cards/catalog      - upload card metadata for a game version (upsert)
 *   GET  /api/health             - liveness probe
 *   GET  /admin                  - HTML dashboard (?token=...)
 *   GET  /admin/run/:id          - per-run detail (?token=...)
 *   POST /admin/decks/unflag     - lift a deck / fingerprint flag (?token=...)
 *
 * Stack: Express + better-sqlite3, single file by design (same deployment model as pkidle).
 * Auth model: playerId is the credential (async ghost PvP tolerates this).
 * Admin token: env ADMIN_TOKEN, or auto-generated to DATA_DIR/admin_token.txt on first boot.
 *
 * Infinity gate (plan §20, 2026-09-19): a deck that loops forever by itself must never be
 * served as a ghost. Flagging keys on the deck's card MULTISET fingerprint, not on deck_id —
 * deck uploads dedupe on (fingerprint, game_version, session_num), so cross-session or
 * cross-version re-uploads still insert new rows and a row-level flag would be evaded by them.
 * A confirmed report (verdict = EnemyDeck) registers the fingerprint and flags every matching
 * row; later uploads of the same content are flagged at insert. Evidence-only
 * reports (no verdict) are stored in loop_reports and change no state.
 * Trust: one report flags (user ruling 2026-09-19, continuing §7.6 automation) — every report
 * carries its reporter for the audit trail, and an admin can lift the flag.
 */

const path = require('path');
const fs = require('fs');
const crypto = require('crypto');
const express = require('express');
const Database = require('better-sqlite3');

// ---------------------------------------------------------------------------
// Config
// ---------------------------------------------------------------------------

const PORT = parseInt(process.env.PORT || '3000', 10);
const HOST = process.env.HOST || '127.0.0.1';
const DATA_DIR = process.env.DATA_DIR || path.join(__dirname, '..', 'data');
const DB_PATH = path.join(DATA_DIR, 'onedeck.db');

fs.mkdirSync(DATA_DIR, { recursive: true });

function loadAdminToken()
{
	if (process.env.ADMIN_TOKEN) return process.env.ADMIN_TOKEN;
	const tokenPath = path.join(DATA_DIR, 'admin_token.txt');
	try
	{
		const existing = fs.readFileSync(tokenPath, 'utf8').trim();
		if (existing) return existing;
	}
	catch { /* first boot */ }
	const generated = crypto.randomBytes(24).toString('hex');
	fs.writeFileSync(tokenPath, generated, { mode: 0o600 });
	console.log('[onedeck-api] generated admin token, stored at ' + tokenPath);
	return generated;
}

const ADMIN_TOKEN = loadAdminToken();

// ---------------------------------------------------------------------------
// Database
// ---------------------------------------------------------------------------

const db = new Database(DB_PATH);
db.pragma('journal_mode = WAL');

db.exec(`
CREATE TABLE IF NOT EXISTS players (
	player_id TEXT PRIMARY KEY,
	username TEXT NOT NULL,
	username_norm TEXT NOT NULL UNIQUE,
	-- Account-level counters (2026-12-13 matching plan): games_played feeds the maturity
	-- filter, attack_wins the visible showcase band. Neither resets per game version.
	games_played INTEGER NOT NULL DEFAULT 0,
	attack_wins INTEGER NOT NULL DEFAULT 0,
	created_at TEXT NOT NULL
);

-- Hidden rating (plan-pvp-strength-matching-2026-12-13). Version-scoped: a content bump
-- re-enters placement instead of carrying a stale skill estimate across card changes.
CREATE TABLE IF NOT EXISTS player_ratings (
	player_id TEXT NOT NULL,
	game_version TEXT NOT NULL,
	mmr INTEGER NOT NULL DEFAULT 1000,
	mmr_games INTEGER NOT NULL DEFAULT 0,
	updated_at TEXT NOT NULL,
	PRIMARY KEY (player_id, game_version)
);

CREATE TABLE IF NOT EXISTS decks (
	deck_id INTEGER PRIMARY KEY AUTOINCREMENT,
	player_id TEXT NOT NULL,
	username TEXT NOT NULL,
	game_version TEXT NOT NULL,
	session_num INTEGER NOT NULL,
	hp_max INTEGER NOT NULL DEFAULT 0,
	win_amount INTEGER NOT NULL DEFAULT 0,
	heart_left INTEGER NOT NULL DEFAULT 0,
	-- Upload-time rating snapshot. Nullable so pre-matching rows stay identifiable and the
	-- backfill can fill them; the API falls back to 1000 / 0 when NULL.
	uploader_mmr INTEGER,
	uploader_games INTEGER,
	card_type_ids TEXT NOT NULL,
	defense_wins INTEGER NOT NULL DEFAULT 0,
	defense_losses INTEGER NOT NULL DEFAULT 0,
	-- D2 ruling (2026-11-26): a draw no longer credits a defense win/loss; it lands here.
	defense_draws_natural INTEGER NOT NULL DEFAULT 0,
	defense_draws_forced INTEGER NOT NULL DEFAULT 0,
	pool_eligible INTEGER NOT NULL DEFAULT 1,
	fingerprint TEXT NOT NULL DEFAULT '',
	flag INTEGER NOT NULL DEFAULT 0,
	flag_reason TEXT NOT NULL DEFAULT '',
	flagged_at TEXT,
	created_at TEXT NOT NULL
);
CREATE INDEX IF NOT EXISTS idx_decks_match ON decks(game_version, session_num);

CREATE TABLE IF NOT EXISTS match_reports (
	report_id TEXT PRIMARY KEY,
	player_id TEXT NOT NULL,
	opponent_deck_id INTEGER NOT NULL,
	won INTEGER NOT NULL,
	session_num INTEGER NOT NULL,
	game_version TEXT NOT NULL,
	-- Draw accounting (2026-11-26 draw plan): 'natural'/'forced' are draws, 'abnormal' is a
	-- non-contest void; HP columns are display/audit data, never the draw authority.
	draw_kind TEXT NOT NULL DEFAULT '',
	owner_hp INTEGER,
	enemy_hp INTEGER,
	-- Matching audit (2026-12-13): the rating before/after, the opponent deck's upload-time
	-- rating, the intended target, the picked slate slot and the bounty the client paid.
	-- Legacy clients leave the optional fields NULL and the rating still updates.
	player_mmr_before INTEGER,
	player_mmr_after INTEGER,
	opponent_rating INTEGER,
	target_rating INTEGER,
	pick_slot INTEGER,
	bounty INTEGER,
	offered_deck_ids TEXT NOT NULL DEFAULT '[]',
	created_at TEXT NOT NULL
);

CREATE TABLE IF NOT EXISTS stats_snapshots (
	player_id TEXT NOT NULL,
	kind TEXT NOT NULL,
	game_version TEXT NOT NULL,
	card_type_id TEXT NOT NULL,
	session_num INTEGER NOT NULL,
	appear INTEGER NOT NULL DEFAULT 0,
	bought INTEGER NOT NULL DEFAULT 0,
	util_appear INTEGER NOT NULL DEFAULT 0,
	util_bought INTEGER NOT NULL DEFAULT 0,
	combats INTEGER NOT NULL DEFAULT 0,
	wins INTEGER NOT NULL DEFAULT 0,
	losses INTEGER NOT NULL DEFAULT 0,
	-- Nullable on purpose: legacy clients omit the draw counters and the upsert COALESCE
	-- keeps the stored values (the enemySource pattern).
	draws_natural INTEGER,
	draws_forced INTEGER,
	updated_at TEXT NOT NULL,
	PRIMARY KEY (player_id, kind, game_version, card_type_id, session_num)
);

CREATE TABLE IF NOT EXISTS stats_meta (
	player_id TEXT NOT NULL,
	game_version TEXT NOT NULL,
	total_shop_visits INTEGER NOT NULL DEFAULT 0,
	total_rerolls INTEGER NOT NULL DEFAULT 0,
	enemy_source_server INTEGER DEFAULT 0,
	enemy_source_local INTEGER DEFAULT 0,
	enemy_source_pool INTEGER DEFAULT 0,
	updated_at TEXT NOT NULL,
	PRIMARY KEY (player_id, game_version)
);

CREATE TABLE IF NOT EXISTS snapshot_batches (
	batch_id INTEGER PRIMARY KEY AUTOINCREMENT,
	player_id TEXT NOT NULL,
	game_version TEXT NOT NULL,
	uploaded_at TEXT NOT NULL,
	payload TEXT NOT NULL
);

CREATE TABLE IF NOT EXISTS runs (
	run_id TEXT PRIMARY KEY,
	player_id TEXT NOT NULL,
	game_version TEXT NOT NULL,
	started_at TEXT,
	ended_at TEXT,
	result TEXT NOT NULL,
	final_session INTEGER NOT NULL DEFAULT 0,
	hearts_left INTEGER NOT NULL DEFAULT 0,
	final_deck TEXT NOT NULL DEFAULT '[]',
	seen_pool_pct REAL NOT NULL DEFAULT 0,
	uploaded_at TEXT NOT NULL
);

CREATE TABLE IF NOT EXISTS run_shop_visits (
	id INTEGER PRIMARY KEY AUTOINCREMENT,
	run_id TEXT NOT NULL,
	session_num INTEGER NOT NULL,
	offered TEXT NOT NULL DEFAULT '[]',
	utility_offered TEXT NOT NULL DEFAULT '[]',
	bought TEXT NOT NULL DEFAULT '[]',
	reroll_count INTEGER NOT NULL DEFAULT 0,
	seen_pool_pct REAL NOT NULL DEFAULT 0,
	hp_max INTEGER NOT NULL DEFAULT 0,
	gold_enter INTEGER NOT NULL DEFAULT 0,
	gold_after_payday INTEGER NOT NULL DEFAULT 0,
	gold_exit INTEGER NOT NULL DEFAULT 0,
	ts TEXT
);
CREATE INDEX IF NOT EXISTS idx_visits_run ON run_shop_visits(run_id);

CREATE TABLE IF NOT EXISTS run_combats (
	id INTEGER PRIMARY KEY AUTOINCREMENT,
	run_id TEXT NOT NULL,
	session_num INTEGER NOT NULL,
	won INTEGER NOT NULL,
	hearts_left INTEGER NOT NULL DEFAULT 0,
	rounds INTEGER NOT NULL DEFAULT 0,
	opponent_deck_id INTEGER,
	per_card TEXT NOT NULL DEFAULT '[]',
	-- Draw accounting (2026-11-26 draw plan): natural = both HP <= 0, forced = an L0 budget-cap
	-- conclusion (with forced_reason + reveals + seed); abnormal = non-contest void.
	draw_kind TEXT NOT NULL DEFAULT '',
	forced_reason TEXT NOT NULL DEFAULT '',
	owner_hp INTEGER,
	enemy_hp INTEGER,
	reveals INTEGER NOT NULL DEFAULT 0,
	combat_seed INTEGER NOT NULL DEFAULT 0,
	ts TEXT
);
CREATE INDEX IF NOT EXISTS idx_combats_run ON run_combats(run_id);

CREATE TABLE IF NOT EXISTS card_catalog (
	game_version TEXT NOT NULL,
	card_type_id TEXT NOT NULL,
	name TEXT NOT NULL DEFAULT '',
	tags TEXT NOT NULL DEFAULT '[]',
	rarity TEXT NOT NULL DEFAULT '',
	cost INTEGER NOT NULL DEFAULT 0,
	updated_at TEXT NOT NULL,
	PRIMARY KEY (game_version, card_type_id)
);

-- Infinity gate evidence (plan §20). loop_reports is append-only proof; the flag itself lives
-- on decks.flag, keyed by the content fingerprint so a re-upload cannot dodge it.
CREATE TABLE IF NOT EXISTS loop_reports (
	report_id TEXT PRIMARY KEY,
	deck_id INTEGER NOT NULL,
	reporter_player_id TEXT NOT NULL,
	game_version TEXT NOT NULL,
	fingerprint TEXT NOT NULL DEFAULT '',
	verdict TEXT NOT NULL DEFAULT '',
	seed INTEGER NOT NULL DEFAULT 0,
	signals TEXT NOT NULL DEFAULT '',
	payload TEXT NOT NULL DEFAULT '',
	created_at TEXT NOT NULL
);
CREATE INDEX IF NOT EXISTS idx_loop_reports_deck ON loop_reports(deck_id);

CREATE TABLE IF NOT EXISTS flagged_fingerprints (
	fingerprint TEXT PRIMARY KEY,
	first_deck_id INTEGER NOT NULL DEFAULT 0,
	report_count INTEGER NOT NULL DEFAULT 0,
	created_at TEXT NOT NULL,
	updated_at TEXT NOT NULL
);

-- Combo library (plan §4/§21, P4). One row per PROVEN minimum card set: the match-time check
-- withholds any deck that CONTAINS the set (multiset containment), so an offender cannot dodge
-- the gate by padding their deck. Ingested automatically from a report whose evidence carries a
-- 1-minimal, multi-seed-stable, untruncated result (§7.6); admin retire/reactivate afterwards.
CREATE TABLE IF NOT EXISTS combos (
	combo_key TEXT PRIMARY KEY,
	cards TEXT NOT NULL,
	status TEXT NOT NULL DEFAULT 'active',
	first_report_id TEXT NOT NULL DEFAULT '',
	report_count INTEGER NOT NULL DEFAULT 0,
	created_at TEXT NOT NULL,
	updated_at TEXT NOT NULL,
	retired_at TEXT,
	retired_reason TEXT NOT NULL DEFAULT ''
);

-- Outer loop state (docs/OuterLoop_Design_Of_Record.md 12). v1 is client-authoritative:
-- the client rolls pack contents and commits through the outbox; open_id makes a commit
-- idempotent and the merge is monotonic (xp / tier / unlock never regress).
CREATE TABLE IF NOT EXISTS player_unlocks (
	player_id TEXT NOT NULL,
	card_type_id TEXT NOT NULL,
	source TEXT NOT NULL DEFAULT '',
	granted_at TEXT NOT NULL,
	PRIMARY KEY (player_id, card_type_id)
);
CREATE TABLE IF NOT EXISTS player_meta (
	player_id TEXT NOT NULL,
	key TEXT NOT NULL,
	tier INTEGER NOT NULL DEFAULT 0,
	updated_at TEXT NOT NULL,
	PRIMARY KEY (player_id, key)
);
CREATE TABLE IF NOT EXISTS player_xp (
	player_id TEXT PRIMARY KEY,
	xp REAL NOT NULL DEFAULT 0,
	picks_granted INTEGER NOT NULL DEFAULT 0,
	legacy_migrated INTEGER NOT NULL DEFAULT 0,
	concluded_runs INTEGER NOT NULL DEFAULT 0,
	updated_at TEXT NOT NULL
);
CREATE TABLE IF NOT EXISTS pack_opens (
	player_id TEXT NOT NULL,
	open_id TEXT NOT NULL,
	payload TEXT NOT NULL DEFAULT '',
	created_at TEXT NOT NULL,
	PRIMARY KEY (player_id, open_id)
);
-- Fixed (G-ladder) unlock catalog keys, one row per obtained key (plan-meta-fixed-unlock-cards-
-- 2026-12-21 §4.5.3). Keys are client-declared; the server only bounds length/count - the client
-- Merge filters against its own catalog. A SEPARATE axis from player_unlocks (card typeIDs).
CREATE TABLE IF NOT EXISTS player_fixed_unlocks (
	player_id TEXT NOT NULL,
	unlock_key TEXT NOT NULL,
	obtained_at TEXT NOT NULL,
	PRIMARY KEY (player_id, unlock_key)
);
`);

// S0 (2026-09-04): migrate dbs created before the new columns (e.g. the live ECS db).
// Fresh dbs already get the columns from CREATE TABLE above; this is a no-op there.
function ensureColumn(table, columnDdl)
{
	const cols = db.prepare('PRAGMA table_info(' + table + ')').all().map((c) => c.name);
	const name = columnDdl.split(/\s+/)[0];
	if (cols.includes(name)) return false;
	db.exec('ALTER TABLE ' + table + ' ADD COLUMN ' + columnDdl);
	return true;
}
ensureColumn('run_combats', 'rounds INTEGER NOT NULL DEFAULT 0');
ensureColumn('run_combats', 'opponent_deck_id INTEGER');
ensureColumn('run_combats', "series TEXT NOT NULL DEFAULT '[]'");
// Draw accounting (2026-11-26 draw plan). Additive only; natural/forced are draws and abnormal
// is a void, HP columns are display/audit data, and combat_seed uses the full int32 range
// (Rng.StableHash is signed).
ensureColumn('run_combats', "draw_kind TEXT NOT NULL DEFAULT ''");
ensureColumn('run_combats', "forced_reason TEXT NOT NULL DEFAULT ''");
ensureColumn('run_combats', 'owner_hp INTEGER');
ensureColumn('run_combats', 'enemy_hp INTEGER');
ensureColumn('run_combats', 'reveals INTEGER NOT NULL DEFAULT 0');
ensureColumn('run_combats', 'combat_seed INTEGER NOT NULL DEFAULT 0');
ensureColumn('match_reports', "draw_kind TEXT NOT NULL DEFAULT ''");
ensureColumn('match_reports', 'owner_hp INTEGER');
ensureColumn('match_reports', 'enemy_hp INTEGER');
ensureColumn('stats_snapshots', 'draws_natural INTEGER');
ensureColumn('stats_snapshots', 'draws_forced INTEGER');
	ensureColumn('decks', 'defense_draws_natural INTEGER NOT NULL DEFAULT 0');
	ensureColumn('decks', 'defense_draws_forced INTEGER NOT NULL DEFAULT 0');
	// Draw plan rev.4 【1】 (2026-12-26): ghost-pool eligibility is separate from upload. Casual
	// uploads from test_ accounts default to pool_eligible = 0 so they cannot pollute matchmaking;
	// deliberate GhostPoolPublisherWindow uploads pass poolEligible: true and are served normally.
	if (ensureColumn('decks', 'pool_eligible INTEGER NOT NULL DEFAULT 1'))
	{
		db.prepare("UPDATE decks SET pool_eligible = 0 WHERE LOWER(username) LIKE 'test_%'").run();
	}
// Nullable-with-default: the upsert INSERTs NULL when a legacy client omits enemySource,
// so these must accept NULL (COALESCE in DO UPDATE keeps the stored value then).
ensureColumn('stats_meta', 'enemy_source_server INTEGER DEFAULT 0');
ensureColumn('stats_meta', 'enemy_source_local INTEGER DEFAULT 0');
ensureColumn('stats_meta', 'enemy_source_pool INTEGER DEFAULT 0');
ensureColumn('run_shop_visits', 'hp_max INTEGER NOT NULL DEFAULT 0');
// Infinity gate (plan §20). Fresh dbs get these from CREATE TABLE above; pre-existing ones
// (the live ECS db) come through here. The index is created AFTER the columns exist — an index
// on a not-yet-added column would abort boot.
ensureColumn('decks', "fingerprint TEXT NOT NULL DEFAULT ''");
ensureColumn('decks', 'flag INTEGER NOT NULL DEFAULT 0');
ensureColumn('decks', "flag_reason TEXT NOT NULL DEFAULT ''");
ensureColumn('decks', 'flagged_at TEXT');
db.exec('CREATE INDEX IF NOT EXISTS idx_decks_fingerprint ON decks(fingerprint)');
// Fixed unlock plan (2026-12-21): G high-water rides player_xp; CREATE TABLE above covers fresh
// dbs, this covers the pre-plan live db.
ensureColumn('player_xp', 'concluded_runs INTEGER NOT NULL DEFAULT 0');

// Matching (plan-pvp-strength-matching-2026-12-13 S1). decks.uploader_mmr/uploader_games stay
// nullable on purpose: NULL marks a pre-matching upload, which is exactly what the backfill
// script rewrites. player_ratings itself is created in the CREATE TABLE block above.
ensureColumn('players', 'games_played INTEGER NOT NULL DEFAULT 0');
ensureColumn('players', 'attack_wins INTEGER NOT NULL DEFAULT 0');
ensureColumn('decks', 'uploader_mmr INTEGER');
ensureColumn('decks', 'uploader_games INTEGER');
ensureColumn('match_reports', 'player_mmr_before INTEGER');
ensureColumn('match_reports', 'player_mmr_after INTEGER');
ensureColumn('match_reports', 'opponent_rating INTEGER');
ensureColumn('match_reports', 'target_rating INTEGER');
ensureColumn('match_reports', 'pick_slot INTEGER');
ensureColumn('match_reports', 'bounty INTEGER');
ensureColumn('match_reports', "offered_deck_ids TEXT NOT NULL DEFAULT '[]'");

// Backfill: rows that predate the fingerprint column cannot be matched by a report until they
// have one. Cheap (decks are few) and idempotent, so it runs on every boot over the leftovers.
{
	const stale = db.prepare("SELECT deck_id, card_type_ids FROM decks WHERE fingerprint = ''").all();
	if (stale.length > 0)
	{
		const setFp = db.prepare('UPDATE decks SET fingerprint = ? WHERE deck_id = ?');
		const backfill = db.transaction(() =>
		{
			let n = 0;
			for (const row of stale)
			{
				const fp = deckFingerprint(row.card_type_ids);
				if (!fp) continue;
				setFp.run(fp, row.deck_id);
				n++;
			}
			return n;
		});
		console.log('[onedeck-api] backfilled ' + backfill() + ' deck fingerprint(s)');
	}
}

// Upload idempotency on (fingerprint, game_version, session_num): collapse legacy duplicates
// before creating the partial unique index, otherwise pre-existing duplicate groups would make
// CREATE UNIQUE INDEX fail and abort boot. The oldest row survives so existing deck_id references
// (e.g. match_reports.opponent_deck_id) stay valid; flag and pool_eligible merge monotonically so
// collapsing rows can never un-flag an offender or exclude an already published ghost.
{
	const dedupeExistingDecks = db.transaction(() =>
	{
		const groups = db.prepare(`SELECT fingerprint, game_version, session_num, MIN(deck_id) AS survivor_id
			FROM decks WHERE fingerprint != ''
			GROUP BY fingerprint, game_version, session_num HAVING COUNT(*) > 1`).all();
		if (groups.length === 0) return 0;

		const rowStmt = db.prepare('SELECT * FROM decks WHERE deck_id = ?');
		const siblingsStmt = db.prepare(`SELECT * FROM decks
			WHERE fingerprint = ? AND game_version = ? AND session_num = ? ORDER BY deck_id`);
		const updateSurvivor = db.prepare(`UPDATE decks
			SET pool_eligible = ?, flag = ?, flag_reason = ?, flagged_at = ? WHERE deck_id = ?`);
		const deleteRow = db.prepare('DELETE FROM decks WHERE deck_id = ?');
		const knownFpStmt = db.prepare('SELECT 1 AS hit FROM flagged_fingerprints WHERE fingerprint = ?');

		let removed = 0;
		for (const group of groups)
		{
			const rows = siblingsStmt.all(group.fingerprint, group.game_version, group.session_num);
			const survivor = rowStmt.get(group.survivor_id);
			const mergedPool = rows.some((r) => (r.pool_eligible === null ? 1 : r.pool_eligible) === 1) ? 1 : 0;
			const known = knownFpStmt.get(group.fingerprint) !== undefined;
			const mergedFlag = (rows.some((r) => r.flag === 1) || known) ? 1 : 0;
			let reason = survivor.flag_reason || '';
			let flaggedAt = survivor.flagged_at || null;
			if (mergedFlag === 1)
			{
				if (!reason)
				{
					const withReason = rows.find((r) => r.flag_reason);
					reason = withReason ? withReason.flag_reason : 'auto: merged flagged duplicate';
				}
				if (!flaggedAt)
				{
					const withTime = rows.find((r) => r.flagged_at);
					flaggedAt = withTime ? withTime.flagged_at : new Date().toISOString();
				}
			}
			updateSurvivor.run(mergedPool, mergedFlag, reason, flaggedAt, survivor.deck_id);
			for (const r of rows)
			{
				if (r.deck_id === survivor.deck_id) continue;
				deleteRow.run(r.deck_id);
				removed++;
			}
		}
		return removed;
	});
	const removedDecks = dedupeExistingDecks();
	if (removedDecks > 0) console.log('[onedeck-api] deduplicated ' + removedDecks + ' duplicate deck row(s)');
	db.exec("CREATE UNIQUE INDEX IF NOT EXISTS idx_decks_dedup_key ON decks(fingerprint, game_version, session_num) WHERE fingerprint != ''");
}

const stmts = {
	playerById: db.prepare('SELECT * FROM players WHERE player_id = ?'),
	playerByName: db.prepare('SELECT * FROM players WHERE username_norm = ?'),
	insertPlayer: db.prepare('INSERT INTO players (player_id, username, username_norm, created_at) VALUES (?, ?, ?, ?)'),
	playerRating: db.prepare('SELECT * FROM player_ratings WHERE player_id = ? AND game_version = ?'),
	upsertPlayerRating: db.prepare(`INSERT INTO player_ratings
		(player_id, game_version, mmr, mmr_games, updated_at)
		VALUES (?, ?, ?, ?, ?)
		ON CONFLICT (player_id, game_version)
		DO UPDATE SET mmr = excluded.mmr, mmr_games = excluded.mmr_games, updated_at = excluded.updated_at`),
	bumpGamesPlayed: db.prepare('UPDATE players SET games_played = games_played + 1 WHERE player_id = ?'),
	bumpAttackWins: db.prepare('UPDATE players SET attack_wins = attack_wins + 1 WHERE player_id = ?'),

	insertDeck: db.prepare(`INSERT INTO decks
		(player_id, username, game_version, session_num, hp_max, win_amount, heart_left,
		 uploader_mmr, uploader_games, card_type_ids, fingerprint, flag, flag_reason, flagged_at, pool_eligible, created_at)
		VALUES (?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?)`),
	deckByDedupKey: db.prepare("SELECT * FROM decks WHERE fingerprint = ? AND game_version = ? AND session_num = ? AND fingerprint != ''"),
	promoteDeckPoolEligible: db.prepare('UPDATE decks SET pool_eligible = 1 WHERE deck_id = ?'),
	flagDeckByIdIfClean: db.prepare(`UPDATE decks SET flag = 1, flag_reason = ?, flagged_at = COALESCE(flagged_at, ?)
		WHERE deck_id = ? AND flag = 0`),
	deckById: db.prepare('SELECT * FROM decks WHERE deck_id = ?'),
	decksByFingerprint: db.prepare('SELECT * FROM decks WHERE fingerprint = ? ORDER BY deck_id'),
	// plan §20: flagged decks are never served; pool_eligible = 0 decks (e.g. casual test_ uploads)
	// are never served either. This is the single dequeue gate for ghosts.
	randomDecks: db.prepare(`SELECT * FROM decks
		WHERE game_version = ? AND session_num = ? AND player_id != ? AND flag = 0 AND COALESCE(pool_eligible, 1) = 1
		ORDER BY RANDOM() LIMIT ?`),
	randomDecksIncludeSelf: db.prepare(`SELECT * FROM decks
		WHERE game_version = ? AND session_num = ? AND flag = 0 AND COALESCE(pool_eligible, 1) = 1
		ORDER BY RANDOM() LIMIT ?`),
	// Band-targeted serving samples the raw uploader_mmr window in SQL (COALESCE defaults legacy
	// NULL ratings to MMR_ENTRY=1000) so in-band decks are found even when rare in a random sample.
	randomDecksInRange: db.prepare(`SELECT * FROM decks
		WHERE game_version = ? AND session_num = ? AND player_id != ? AND flag = 0 AND COALESCE(pool_eligible, 1) = 1
			AND COALESCE(uploader_mmr, 1000) BETWEEN ? AND ?
		ORDER BY RANDOM() LIMIT ?`),
	randomDecksInRangeIncludeSelf: db.prepare(`SELECT * FROM decks
		WHERE game_version = ? AND session_num = ? AND flag = 0 AND COALESCE(pool_eligible, 1) = 1
			AND COALESCE(uploader_mmr, 1000) BETWEEN ? AND ?
		ORDER BY RANDOM() LIMIT ?`),
	nearestOutsideRange: db.prepare(`SELECT * FROM decks
		WHERE game_version = ? AND session_num = ? AND player_id != ? AND flag = 0 AND COALESCE(pool_eligible, 1) = 1
			AND COALESCE(uploader_mmr, 1000) NOT BETWEEN ? AND ?
		ORDER BY ABS(COALESCE(uploader_mmr, 1000) - ?) ASC LIMIT ?`),
	nearestOutsideRangeIncludeSelf: db.prepare(`SELECT * FROM decks
		WHERE game_version = ? AND session_num = ? AND flag = 0 AND COALESCE(pool_eligible, 1) = 1
			AND COALESCE(uploader_mmr, 1000) NOT BETWEEN ? AND ?
		ORDER BY ABS(COALESCE(uploader_mmr, 1000) - ?) ASC LIMIT ?`),
	deckDefenseWin: db.prepare('UPDATE decks SET defense_wins = defense_wins + 1 WHERE deck_id = ?'),
	deckDefenseLoss: db.prepare('UPDATE decks SET defense_losses = defense_losses + 1 WHERE deck_id = ?'),
	// D2 ruling: draws are their own defense counter, split by kind.
	deckDefenseDrawNatural: db.prepare('UPDATE decks SET defense_draws_natural = defense_draws_natural + 1 WHERE deck_id = ?'),
	deckDefenseDrawForced: db.prepare('UPDATE decks SET defense_draws_forced = defense_draws_forced + 1 WHERE deck_id = ?'),

	// --- infinity gate (§20) ---
	fingerprintById: db.prepare('SELECT * FROM flagged_fingerprints WHERE fingerprint = ?'),
	flaggedIdsInRange: db.prepare(`SELECT deck_id FROM decks
		WHERE game_version = ? AND session_num <= ? AND flag = 1`),
	flagDecksByFingerprint: db.prepare(`UPDATE decks
		SET flag = 1, flag_reason = ?, flagged_at = ?
		WHERE fingerprint = ? AND flag = 0`),
	unflagDeckById: db.prepare("UPDATE decks SET flag = 0, flag_reason = '' WHERE deck_id = ?"),
	unflagDecksByFingerprint: db.prepare("UPDATE decks SET flag = 0, flag_reason = '' WHERE fingerprint = ?"),
	listFlaggedDecks: db.prepare(`SELECT deck_id, username, game_version, session_num, fingerprint,
		flag_reason, flagged_at FROM decks WHERE flag = 1 ORDER BY flagged_at DESC LIMIT 200`),
	insertLoopReport: db.prepare(`INSERT OR IGNORE INTO loop_reports
		(report_id, deck_id, reporter_player_id, game_version, fingerprint, verdict, seed, signals, payload, created_at)
		VALUES (?, ?, ?, ?, ?, ?, ?, ?, ?, ?)`),
	listLoopReports: db.prepare(`SELECT r.*, d.username AS deck_username, p.username AS reporter_username
		FROM loop_reports r
		LEFT JOIN decks d ON d.deck_id = r.deck_id
		LEFT JOIN players p ON p.player_id = r.reporter_player_id
		ORDER BY r.created_at DESC LIMIT 200`),
	upsertFingerprint: db.prepare(`INSERT INTO flagged_fingerprints
		(fingerprint, first_deck_id, report_count, created_at, updated_at)
		VALUES (?, ?, 1, ?, ?)
		ON CONFLICT (fingerprint) DO UPDATE SET
			report_count = report_count + 1, updated_at = excluded.updated_at`),
	deleteFingerprint: db.prepare('DELETE FROM flagged_fingerprints WHERE fingerprint = ?'),
	listFingerprints: db.prepare('SELECT * FROM flagged_fingerprints ORDER BY updated_at DESC LIMIT 200'),

	// --- combo library (§21) ---
	comboByKey: db.prepare('SELECT * FROM combos WHERE combo_key = ?'),
	listActiveCombos: db.prepare("SELECT combo_key, cards FROM combos WHERE status = 'active'"),
	listCombos: db.prepare('SELECT * FROM combos ORDER BY updated_at DESC LIMIT 200'),
	upsertCombo: db.prepare(`INSERT INTO combos
		(combo_key, cards, status, first_report_id, report_count, created_at, updated_at)
		VALUES (?, ?, 'active', ?, 1, ?, ?)
		ON CONFLICT (combo_key) DO UPDATE SET
			report_count = report_count + 1, updated_at = excluded.updated_at`),
	retireCombo: db.prepare(`UPDATE combos SET status = 'retired', retired_at = ?, retired_reason = ?,
		updated_at = ? WHERE combo_key = ?`),
	reactivateCombo: db.prepare(`UPDATE combos SET status = 'active', retired_at = NULL,
		retired_reason = '', updated_at = ? WHERE combo_key = ?`),

	insertReport: db.prepare(`INSERT OR IGNORE INTO match_reports
		(report_id, player_id, opponent_deck_id, won, session_num, game_version, draw_kind, owner_hp, enemy_hp,
		 player_mmr_before, player_mmr_after, opponent_rating, target_rating, pick_slot, bounty, offered_deck_ids, created_at)
		VALUES (?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?)`),

	upsertSnapshot: db.prepare(`INSERT INTO stats_snapshots
		(player_id, kind, game_version, card_type_id, session_num,
		 appear, bought, util_appear, util_bought, combats, wins, losses, draws_natural, draws_forced, updated_at)
		VALUES (@playerId, @kind, @gameVersion, @cardTypeId, @sessionNum,
		 @appear, @bought, @utilAppear, @utilBought, @combats, @wins, @losses, @drawsNatural, @drawsForced, @updatedAt)
		ON CONFLICT (player_id, kind, game_version, card_type_id, session_num)
		DO UPDATE SET appear = excluded.appear, bought = excluded.bought,
			util_appear = excluded.util_appear, util_bought = excluded.util_bought,
			combats = excluded.combats, wins = excluded.wins, losses = excluded.losses,
			draws_natural = COALESCE(excluded.draws_natural, stats_snapshots.draws_natural),
			draws_forced = COALESCE(excluded.draws_forced, stats_snapshots.draws_forced),
			updated_at = excluded.updated_at`),
	upsertMeta: db.prepare(`INSERT INTO stats_meta (player_id, game_version, total_shop_visits, total_rerolls,
		enemy_source_server, enemy_source_local, enemy_source_pool, updated_at)
		VALUES (?, ?, ?, ?, ?, ?, ?, ?)
		ON CONFLICT (player_id, game_version)
		DO UPDATE SET total_shop_visits = excluded.total_shop_visits,
			total_rerolls = excluded.total_rerolls,
			enemy_source_server = COALESCE(excluded.enemy_source_server, stats_meta.enemy_source_server),
			enemy_source_local = COALESCE(excluded.enemy_source_local, stats_meta.enemy_source_local),
			enemy_source_pool = COALESCE(excluded.enemy_source_pool, stats_meta.enemy_source_pool),
			updated_at = excluded.updated_at`),
	insertBatch: db.prepare('INSERT INTO snapshot_batches (player_id, game_version, uploaded_at, payload) VALUES (?, ?, ?, ?)'),

	insertRun: db.prepare(`INSERT OR IGNORE INTO runs
		(run_id, player_id, game_version, started_at, ended_at, result,
		 final_session, hearts_left, final_deck, seen_pool_pct, uploaded_at)
		VALUES (?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?)`),
	insertVisit: db.prepare(`INSERT INTO run_shop_visits
		(run_id, session_num, offered, utility_offered, bought, reroll_count,
		 seen_pool_pct, hp_max, gold_enter, gold_after_payday, gold_exit, ts)
		VALUES (?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?)`),
	insertCombat: db.prepare(`INSERT INTO run_combats
		(run_id, session_num, won, hearts_left, rounds, opponent_deck_id, per_card, series, ts,
		 draw_kind, forced_reason, owner_hp, enemy_hp, reveals, combat_seed)
		VALUES (?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?)`),

	upsertCatalog: db.prepare(`INSERT INTO card_catalog
		(game_version, card_type_id, name, tags, rarity, cost, updated_at)
		VALUES (?, ?, ?, ?, ?, ?, ?)
		ON CONFLICT (game_version, card_type_id)
		DO UPDATE SET name = excluded.name, tags = excluded.tags,
			rarity = excluded.rarity, cost = excluded.cost, updated_at = excluded.updated_at`),
	metaXp: db.prepare('SELECT * FROM player_xp WHERE player_id = ?'),
	upsertMetaXp: db.prepare(`INSERT INTO player_xp (player_id, xp, picks_granted, legacy_migrated, concluded_runs, updated_at)
		VALUES (?, ?, ?, ?, ?, ?)
		ON CONFLICT (player_id) DO UPDATE SET
			xp = MAX(player_xp.xp, excluded.xp),
			picks_granted = MAX(player_xp.picks_granted, excluded.picks_granted),
			legacy_migrated = MAX(player_xp.legacy_migrated, excluded.legacy_migrated),
			concluded_runs = MAX(player_xp.concluded_runs, excluded.concluded_runs),
			updated_at = excluded.updated_at`),
	insertUnlock: db.prepare('INSERT OR IGNORE INTO player_unlocks (player_id, card_type_id, source, granted_at) VALUES (?, ?, ?, ?)'),
	unlocksByPlayer: db.prepare('SELECT card_type_id FROM player_unlocks WHERE player_id = ? ORDER BY card_type_id'),
	insertFixedUnlock: db.prepare('INSERT OR IGNORE INTO player_fixed_unlocks (player_id, unlock_key, obtained_at) VALUES (?, ?, ?)'),
	fixedUnlocksByPlayer: db.prepare('SELECT unlock_key FROM player_fixed_unlocks WHERE player_id = ? ORDER BY unlock_key'),
	upsertMetaTier: db.prepare(`INSERT INTO player_meta (player_id, key, tier, updated_at)
		VALUES (?, ?, ?, ?)
		ON CONFLICT (player_id, key) DO UPDATE SET tier = MAX(player_meta.tier, excluded.tier), updated_at = excluded.updated_at`),
	metaTiersByPlayer: db.prepare('SELECT key, tier FROM player_meta WHERE player_id = ? ORDER BY key'),
	insertPackOpen: db.prepare('INSERT OR IGNORE INTO pack_opens (player_id, open_id, payload, created_at) VALUES (?, ?, ?, ?)'),
	packOpenById: db.prepare('SELECT 1 AS hit FROM pack_opens WHERE player_id = ? AND open_id = ?'),
	countPlayerDecks: db.prepare('SELECT COUNT(*) AS n FROM decks WHERE player_id = ?'),
	countPlayerRuns: db.prepare('SELECT COUNT(*) AS n FROM runs WHERE player_id = ?'),
	cardExists: db.prepare('SELECT 1 AS hit FROM card_catalog WHERE game_version = ? AND card_type_id = ?'),
	catalogIdsForVersion: db.prepare('SELECT card_type_id FROM card_catalog WHERE game_version = ?'),
	latestCatalogVersion: db.prepare('SELECT game_version FROM card_catalog ORDER BY updated_at DESC LIMIT 1'),
};

// ---------------------------------------------------------------------------
// Helpers
// ---------------------------------------------------------------------------

function nowIso()
{
	return new Date().toISOString();
}

// Beijing wall clock (UTC+8, fixed offset - no DST in China). Run records use this
// so uploaded_at matches the client-side RunRecorder/UploadOutbox timestamps
// (both switched to UTC+8 on 2026-09-13).
function nowIsoCst8()
{
	return new Date(Date.now() + 8 * 3600 * 1000).toISOString().replace('Z', '+08:00');
}

function isStr(v, min, max)
{
	return typeof v === 'string' && v.length >= min && v.length <= max;
}

function toInt(v, min, max, dflt)
{
	const n = typeof v === 'number' ? v : parseInt(v, 10);
	if (!Number.isFinite(n) || n < min || n > max) return dflt;
	return Math.trunc(n);
}

function toFrac(v)
{
	const n = typeof v === 'number' ? v : parseFloat(v);
	if (!Number.isFinite(n)) return 0;
	return Math.min(1, Math.max(0, n));
}

// Shuffles each candidate tier in place; the maturity preference relies on tier order, so the
// tiers are shuffled separately instead of shuffling the concatenated pool.
function shuffleInPlace(items)
{
	for (let i = items.length - 1; i > 0; i--)
	{
		const j = Math.floor(Math.random() * (i + 1));
		const tmp = items[i];
		items[i] = items[j];
		items[j] = tmp;
	}
}

function strArray(v, maxItems, maxLen)
{
	if (!Array.isArray(v) || v.length > maxItems) return null;
	const out = [];
	for (const item of v)
	{
		if (typeof item !== 'string' || item.length < 1 || item.length > maxLen) return null;
		out.push(item);
	}
	return out;
}

// Draw accounting (2026-11-26 draw plan). '' = not a draw / legacy client. Unknown kinds
// coerce to '' instead of a 400: the client outbox treats every 4xx as a permanent rejection
// and would drop the whole run over one bad field. 'abnormal' is a non-contest void (both sides
// alive with no L0 conclusion latch): audited with won=0 but excluded from draws and results.
const DRAW_KINDS = new Set(['natural', 'forced', 'abnormal']);
const FORCED_REASONS = new Set(['rounds', 'totalReveals', 'cascadeWork']);

function normalizeDrawKind(v)
{
	return typeof v === 'string' && DRAW_KINDS.has(v) ? v : '';
}

function normalizeForcedReason(v, drawKind)
{
	return drawKind === 'forced' && typeof v === 'string' && FORCED_REASONS.has(v) ? v : '';
}

// Bound int or null (absent / garbage / out of range -> NULL, exactly like a legacy row).
function nullableInt(v)
{
	if (typeof v !== 'number' || !Number.isFinite(v)) return null;
	return toInt(v, -1e9, 1e9, null);
}

// Deck content fingerprint: order-independent hash of the cardTypeID MULTISET (duplicates
// count - 2x card X is not 1x card X). Deliberately NOT version-scoped: the same card list
// loops forever in every game version, so one flagged fingerprint covers all of them.
// Accepts an array or the JSON string stored in decks.card_type_ids; '' when unusable.
function deckFingerprint(cardTypeIds)
{
	let ids = cardTypeIds;
	if (typeof ids === 'string')
	{
		try { ids = JSON.parse(ids); } catch { return ''; }
	}
	if (!Array.isArray(ids) || ids.length === 0) return '';
	return crypto.createHash('sha256').update(ids.slice().sort().join('\u0001')).digest('hex').slice(0, 16);
}

// --- Matching (plan-pvp-strength-matching-2026-12-13) ---

const MMR_ENTRY = 1000;
const MMR_FLOOR = 100;
const MMR_PLACEMENT_GAMES = 10;
const MMR_K_PLACEMENT = 40;
const MMR_K_SETTLED = 16;
const MMR_MAX_DELTA = 40;

function mmrExpected(self, opponent)
{
	return 1 / (1 + Math.pow(10, (opponent - self) / 400));
}

function mmrDelta(self, opponent, score, margin, games)
{
	const k = games < MMR_PLACEMENT_GAMES ? MMR_K_PLACEMENT : MMR_K_SETTLED;
	const raw = Math.round(k * margin * (score - mmrExpected(self, opponent)));
	return Math.max(-MMR_MAX_DELTA, Math.min(MMR_MAX_DELTA, raw));
}

// Margin factor: 0.5 + the winner's remaining HP fraction, clamped to [0.5, 1.5]. A draw has no
// winner -> 1.0. A player win needs ownerHpMax (the S2 client sends it); a legacy report without
// it scores 1.0, while a ghost win can use the deck's stored hp_max.
function matchMargin(body, won, drawKind, deck)
{
	if (drawKind !== '') return 1;
	const hp = won ? nullableInt(body.ownerHp) : nullableInt(body.enemyHp);
	const hpMax = won ? toInt(body.ownerHpMax, 0, 9999, 0) : (deck.hp_max || 0);
	if (hp === null || hp < 0 || hpMax <= 0) return 1;
	return Math.min(1.5, Math.max(0.5, 0.5 + Math.min(1, hp / hpMax)));
}

// The only verdict that flags anything: the reporter's headless re-run proved the OPPONENT deck
// loops by itself (plan §20.2). 'None' / 'OwnerDeck' / 'PairOnly' are evidence, never a flag —
// §7.1/§7.2 keep player-owned and pair-only infinities out of the serving filter.
const VERDICT_INFINITE = 'EnemyDeck';

// How many candidates the ghost query pulls per session before the combo containment filter runs
// in JS. Blocked decks are rare, so a wide margin keeps the response full; if a session were ever
// more than 95% blocked the caller simply gets fewer than perSession decks that round.
const CANDIDATE_OVERFETCH = 20;

// Card id -> copy count. Deck contents and combos are both MULTISETS: two copies of a card are
// not one, so every containment test below counts rather than set-memberships.
function countCards(cardTypeIds)
{
	const counts = new Map();
	for (const id of cardTypeIds) counts.set(id, (counts.get(id) || 0) + 1);
	return counts;
}

// Multiset containment: does the deck hold at least every card of the combo, with multiplicity?
function containsMultiset(deckCounts, comboCounts)
{
	for (const [card, needed] of comboCounts)
	{
		if ((deckCounts.get(card) || 0) < needed) return false;
	}
	return true;
}

// Active combo library as count maps, for the match-time containment check. Rebuilt per request
// (the table is tiny and an admin retire must take effect immediately).
function activeComboCounts()
{
	const combos = [];
	for (const row of stmts.listActiveCombos.all())
	{
		let cards = [];
		try { cards = JSON.parse(row.cards); } catch { continue; }
		if (!Array.isArray(cards) || cards.length === 0) continue;
		combos.push({ key: row.combo_key, counts: countCards(cards) });
	}
	return combos;
}

// Does this deck contain any combo in the library? Returns the offending combo key, or ''.
function findContainedCombo(cardTypeIds, combos)
{
	if (combos.length === 0) return '';
	const deckCounts = countCards(cardTypeIds);
	for (const combo of combos)
	{
		if (containsMultiset(deckCounts, combo.counts)) return combo.key;
	}
	return '';
}

// A LoopReport payload carries the minimized set plus its proof flags. Only a 1-minimal,
// multi-seed-stable, untruncated set may enter the combo library: §4 forbids ingesting a
// truncated candidate ("not a proven minimum"), and a set that is not 1-minimal is not
// "these cards, no fewer" — the exact property the library's containment check relies on.
// Two proof tracks satisfy the hazard-source bar: `unbounded` (criterion v2, 2026-09-20, plan §26:
// a periodic run the round boundary did not reset — a gate-bounded repetition reaches 4 cycles and
// must never register) OR (`workExplosion: true` AND `productionWorkExplosion: true` — single-reveal
// cascade work budget tripped on every reproSeed both with fatigue off AND with production fatigue/HP
// parameters; plan-cascade-work-budget-cap-2026-12-27 route A + 2026-12-27 ruling: explosions that only
// happen with fatigue off and a 100M-HP dummy do not hang real clients and must not register).
// Payloads with neither track are refused — older clients cannot register combos.
// Returns { key, cards } or null; unknown/missing flags are treated as "not proven".
function extractProvenCombo(payloadJson)
{
	if (typeof payloadJson !== 'string' || payloadJson === '') return null;
	let report = null;
	try { report = JSON.parse(payloadJson); } catch { return null; }
	if (!report || !Array.isArray(report.mySide) || report.mySide.length === 0) return null;
	if (report.oneMinimal !== true) return null;
	if (report.truncated === true) return null;
	if (report.multiSeedStable === false) return null;
	const hasCriterionV2 = report.unbounded === true;
	const hasProductionWorkExplosion = report.workExplosion === true && report.productionWorkExplosion === true;
	if (!hasCriterionV2 && !hasProductionWorkExplosion) return null;

	const cards = report.mySide.filter((id) => typeof id === 'string' && id.length >= 1 && id.length <= 64);
	if (cards.length !== report.mySide.length) return null;
	const key = deckFingerprint(cards);
	if (key === '') return null;
	return { key, cards };
}

function badRequest(res, code)
{
	return res.status(400).json({ error: code });
}

function getPlayer(playerId)
{
	if (!isStr(playerId, 8, 64)) return null;
	return stmts.playerById.get(playerId) || null;
}

function requirePlayer(req, res)
{
	const playerId = req.method === 'GET' ? req.query.playerId : (req.body && req.body.playerId);
	const player = getPlayer(playerId);
	if (!player)
	{
		res.status(401).json({ error: 'unknown_player' });
		return null;
	}
	return player;
}

// Tiny in-memory per-IP rate limiter (no extra dependency).
function makeRateLimiter(max, windowMs)
{
	const hits = new Map();
	setInterval(() =>
	{
		const now = Date.now();
		for (const [k, v] of hits) if (v.resetAt <= now) hits.delete(k);
	}, windowMs).unref();
	return (req, res, next) =>
	{
		const key = req.ip || 'unknown';
		const now = Date.now();
		let rec = hits.get(key);
		if (!rec || rec.resetAt <= now)
		{
			rec = { count: 0, resetAt: now + windowMs };
			hits.set(key, rec);
		}
		rec.count++;
		if (rec.count > max) return res.status(429).json({ error: 'rate_limited' });
		next();
	};
}

// ---------------------------------------------------------------------------
// App & middleware
// ---------------------------------------------------------------------------

const app = express();
app.disable('x-powered-by');
app.set('trust proxy', true); // real client IP arrives via nginx X-Forwarded-For
// 900kb (2026-11-26 draw plan §5): a reveal-cap forced-draw combat serializes ~176 bytes per
// sample, so 1500 samples alone crossed the old 256kb cap and the client outbox dropped the
// whole run as a permanent 4xx. 900kb stays under nginx's 1 MB client_max_body_size; other
// endpoints bound their own fields (payload <= 200kb, catalog <= 1000 cards).
app.use(express.json({ limit: '900kb' }));
// Admin forms post as urlencoded; every other endpoint is JSON. Parsed separately so a malformed
// form body cannot turn into a json parse error for the API routes.
app.use(express.urlencoded({ extended: false, limit: '16kb' }));
app.use((err, req, res, next) =>
{
	if (err && err.type === 'entity.parse.failed') return badRequest(res, 'invalid_json');
	if (err && err.type === 'entity.too.large') return res.status(413).json({ error: 'payload_too_large' });
	next(err);
});
app.use('/api', makeRateLimiter(300, 60 * 1000));
const registerLimiter = makeRateLimiter(10, 60 * 60 * 1000);

// ---------------------------------------------------------------------------
// API: players
// ---------------------------------------------------------------------------

app.post('/api/players/register', registerLimiter, (req, res) =>
{
	const username = typeof (req.body && req.body.username) === 'string' ? req.body.username.trim() : '';
	const charCount = [...username].length;
	if (charCount < 2 || charCount > 16 || /[\x00-\x1f\x7f]/.test(username))
	{
		return badRequest(res, 'invalid_username');
	}
	const norm = username.toLowerCase();
	if (stmts.playerByName.get(norm)) return res.status(409).json({ error: 'username_taken' });
	const playerId = crypto.randomUUID();
	stmts.insertPlayer.run(playerId, username, norm, nowIso());
	return res.status(201).json({ playerId, username });
});

// ---------------------------------------------------------------------------
// API: ghost decks
// ---------------------------------------------------------------------------

app.post('/api/decks', (req, res) =>
{
	const player = requirePlayer(req, res);
	if (!player) return;
	const ids = strArray(req.body.cardTypeIDs, 100, 64);
	if (!ids || ids.length === 0) return badRequest(res, 'invalid_card_list');
	if (!isStr(req.body.gameVersion, 1, 32)) return badRequest(res, 'invalid_game_version');
	const sessionNum = toInt(req.body.sessionNum, 0, 99, -1);
	if (sessionNum < 0) return badRequest(res, 'invalid_session');
	const hpMax = toInt(req.body.hpMax, 0, 9999, 0);
	const winAmount = toInt(req.body.winAmount, 0, 999, 0);
	const heartLeft = toInt(req.body.heartLeft, 0, 99, 0);
	// Infinity gate (§20): a deck whose content fingerprint is already flagged is stored flagged,
	// so re-uploading a proven-infinite deck cannot smuggle it back into the opponent pool.
	const fingerprint = deckFingerprint(ids);
	const known = fingerprint !== '' && stmts.fingerprintById.get(fingerprint) !== undefined;
	// Upload-time strength snapshot (plan-pvp-strength-matching-2026-12-13 §3.2): the deck keeps
	// the rating its builder had right now, so later rating changes never rewrite this deck.
	const ratingRow = stmts.playerRating.get(player.player_id, req.body.gameVersion);
	const uploaderMmr = ratingRow ? ratingRow.mmr : MMR_ENTRY;
	const uploaderGames = player.games_played || 0;
	// Explicit poolEligible: true (GhostPoolPublisherWindow) always opts into matchmaking; otherwise
	// test_ accounts are excluded by default so casual Play uploads never enter random opponents.
	const poolEligible = req.body.poolEligible === true
		|| !String(player.username || '').toLowerCase().startsWith('test_');
	// Idempotent re-upload: the survivor keeps its original snapshot fields (rating, HP, defense
	// counters, created_at) and mutable gates merge one-way (pool_eligible up, flag up) so a casual
	// or retry upload can never downgrade an already published or already flagged deck.
	const writeDeck = db.transaction(() =>
	{
		const existing = stmts.deckByDedupKey.get(fingerprint, req.body.gameVersion, sessionNum);
		if (!existing)
		{
			const info = stmts.insertDeck.run(
				player.player_id, player.username, req.body.gameVersion, sessionNum,
				hpMax, winAmount, heartLeft, uploaderMmr, uploaderGames, JSON.stringify(ids),
				fingerprint, known ? 1 : 0, known ? 'auto: flagged deck fingerprint (re-upload)' : '',
				known ? nowIso() : null, poolEligible ? 1 : 0, nowIso());
			return { deckId: Number(info.lastInsertRowid), flagged: known, poolEligible, deduped: false };
		}
		if (poolEligible && Number(existing.pool_eligible) !== 1)
		{
			stmts.promoteDeckPoolEligible.run(existing.deck_id);
		}
		if (known && Number(existing.flag) !== 1)
		{
			stmts.flagDeckByIdIfClean.run('auto: flagged deck fingerprint (re-upload)', nowIso(), existing.deck_id);
		}
		const merged = stmts.deckById.get(existing.deck_id);
		const mergedPool = (merged.pool_eligible === null ? 1 : merged.pool_eligible) === 1;
		return { deckId: existing.deck_id, flagged: merged.flag === 1, poolEligible: mergedPool, deduped: true };
	});
	return res.status(201).json(writeDeck());
});

app.get('/api/decks/opponents', (req, res) =>
{
	const player = requirePlayer(req, res);
	if (!player) return;
	if (!isStr(req.query.gameVersion, 1, 32)) return badRequest(res, 'invalid_game_version');
	const maxSession = toInt(req.query.maxSession, 0, 30, 5);
	const perSession = toInt(req.query.perSession, 1, 10, 2);
	const minSession = Math.min(maxSession, toInt(req.query.minSession, 0, 30, 0));
	// includeSelf=1 (client test toggle): drop the self-exclusion so the requester's
	// own decks can come back as opponents.
	const includeSelf = req.query.includeSelf === '1';
	// Band-targeted supply (optional): callers pass targetRating for the battle they are about
	// to enter plus battleIndex (k). A band-s deck then centers on EffectiveRating targetRating,
	// i.e. raw uploader_mmr window shifted by depthStepPerBand * (s - k). Omitting targetRating
	// (or sending a non-numeric value) keeps the legacy random band serving untouched.
	const targetRating = toInt(req.query.targetRating, 100, 4000, -1);
	const targetMode = targetRating >= 100;
	const battleIndex = toInt(req.query.battleIndex, 0, 30, 0);
	const mmrSpread = toInt(req.query.mmrSpread, 0, 1000, 160);
	const depthStepPerBand = toInt(req.query.depthStepPerBand, -200, 200, 40);
	// §21: decks containing an active combo are withheld. The containment test needs the card
	// lists, so the SQL keeps sampling candidates (over-fetched) and the filter runs here.
	const combos = activeComboCounts();
	const candidateLimit = perSession * CANDIDATE_OVERFETCH;
	const decks = [];
	for (let s = minSession; s <= maxSession; s++)
	{
		const gameVersion = req.query.gameVersion;
		let rows;
		let windowLo = 0;
		let windowHi = 0;
		let windowMid = targetRating;
		if (targetMode)
		{
			windowMid = targetRating - depthStepPerBand * (s - battleIndex);
			windowLo = windowMid - mmrSpread;
			windowHi = windowMid + mmrSpread;
			const inRows = includeSelf
				? stmts.randomDecksInRangeIncludeSelf.all(gameVersion, s, windowLo, windowHi, candidateLimit)
				: stmts.randomDecksInRange.all(gameVersion, s, player.player_id, windowLo, windowHi, candidateLimit);
			const outRows = includeSelf
				? stmts.nearestOutsideRangeIncludeSelf.all(gameVersion, s, windowLo, windowHi, windowMid, candidateLimit)
				: stmts.nearestOutsideRange.all(gameVersion, s, player.player_id, windowLo, windowHi, windowMid, candidateLimit);
			// BETWEEN and NOT BETWEEN on COALESCE(...) are disjoint, dedupe by deck_id anyway.
			const seenIds = new Set();
			rows = [];
			for (const r of inRows.concat(outRows))
			{
				if (seenIds.has(r.deck_id)) continue;
				seenIds.add(r.deck_id);
				rows.push(r);
			}
		}
		else
		{
			rows = includeSelf
				? stmts.randomDecksIncludeSelf.all(gameVersion, s, candidateLimit)
				: stmts.randomDecks.all(gameVersion, s, player.player_id, candidateLimit);
		}

		const pickWindowByDeckId = new Map();
		const eligible = [];
		for (const r of rows)
		{
			let cardTypeIDs = [];
			try { cardTypeIDs = JSON.parse(r.card_type_ids); } catch { continue; }
			if (findContainedCombo(cardTypeIDs, combos) !== '') continue;
			eligible.push({
				deckId: r.deck_id,
				sessionNum: r.session_num,
				username: r.username,
				cardTypeIDs,
				hpMax: r.hp_max,
				winAmount: r.win_amount,
				heartLeft: r.heart_left,
				defenseWins: r.defense_wins,
				defenseLosses: r.defense_losses,
				// Matching metadata (S1 dark data; the S2 client consumes it). NULL pre-matching
				// rows fall back to the entry values so old clients and legacy decks keep working.
				rating: r.uploader_mmr !== null ? r.uploader_mmr : MMR_ENTRY,
				ratingGames: r.uploader_games !== null ? r.uploader_games : 0,
				fingerprint: r.fingerprint,
			});
		}
		if (targetMode)
		{
			// Keep pick-window membership off the serialized response objects.
			for (const d of eligible) pickWindowByDeckId.set(d.deckId, d.rating >= windowLo && d.rating <= windowHi);
		}

		// Maturity preference (plan §3.2): a deck from a far more seasoned account is a collection
		// gap, not a skill test. The hard cap is the guard, the soft window is the preference
		// inside it, and a starved band fills from the rest rather than serving nothing.
		const viewerGames = Math.max(1, player.games_played || 0);
		const hardCap = Math.max(20, 2 * viewerGames);
		const softWindow = Math.max(1, 0.5 * viewerGames);
		const hard = eligible.filter((d) => d.ratingGames <= hardCap);
		const soft = hard.filter((d) => Math.abs(d.ratingGames - viewerGames) <= softWindow);
		const hardRest = hard.filter((d) => !soft.includes(d));
		const rest = eligible.filter((d) => !hard.includes(d));
		const orderTier = (list) =>
		{
			if (!targetMode)
			{
				shuffleInPlace(list);
				return list;
			}
			const inWindow = list.filter((d) => pickWindowByDeckId.get(d.deckId) === true);
			const outside = list.filter((d) => pickWindowByDeckId.get(d.deckId) !== true);
			shuffleInPlace(inWindow);
			// Distance to windowMid equals EffectiveRating distance to targetRating; sorting raw MMR
			// against targetRating would mis-rank decks from bands above or below battleIndex.
			outside.sort((a, b) => Math.abs(a.rating - windowMid) - Math.abs(b.rating - windowMid));
			return inWindow.concat(outside);
		};
		const orderedSoft = orderTier(soft);
		const orderedHardRest = orderTier(hardRest);
		const orderedRest = orderTier(rest);
		const pool = orderedSoft.concat(orderedHardRest, orderedRest);
		for (let taken = 0; taken < perSession && taken < pool.length; taken++) decks.push(pool[taken]);
	}
	// Infinity gate (§20): deck ids flagged inside the range this client prefetches, so it can
	// drop already-cached copies. The server cannot know the client's cache, but the prefetch
	// range (sessions 0..maxSession) is exactly where its entries came from.
	const flaggedDeckIds = stmts.flaggedIdsInRange.all(req.query.gameVersion, maxSession).map((r) => r.deck_id);
	// §21: the same for combos — a cached deck that CONTAINS an active combo has to go too, and
	// only the client can test its own cache, so it gets the cards.
	const blockedCombos = stmts.listActiveCombos.all().map((row) =>
	{
		let cards = [];
		try { cards = JSON.parse(row.cards); } catch { /* keep empty */ }
		return { key: row.combo_key, cards: Array.isArray(cards) ? cards : [] };
	});
	const ratingRow = stmts.playerRating.get(player.player_id, req.query.gameVersion);
	return res.json({
		decks,
		flaggedDeckIds,
		blockedCombos,
		playerRating: ratingRow ? ratingRow.mmr : MMR_ENTRY,
	});
});

// ---------------------------------------------------------------------------
// API: match reports
// ---------------------------------------------------------------------------

app.post('/api/matches/report', (req, res) =>
{
	const player = requirePlayer(req, res);
	if (!player) return;
	if (!isStr(req.body.reportId, 8, 64)) return badRequest(res, 'invalid_report_id');
	const deckId = toInt(req.body.opponentDeckId, 1, Number.MAX_SAFE_INTEGER, -1);
	if (deckId < 0) return badRequest(res, 'invalid_deck_id');
	const deck = stmts.deckById.get(deckId);
	if (!deck) return res.status(404).json({ error: 'deck_not_found' });
	if (deck.player_id === player.player_id) return badRequest(res, 'own_deck');
	// Draw accounting (2026-11-26 draw plan): drawKind outranks won — a payload carrying a non-empty
	// drawKind (a draw or the abnormal void) always stores won = 0.
	const drawKind = normalizeDrawKind(req.body.drawKind);
	const won = drawKind === '' && req.body.won === true ? 1 : 0;
	const sessionNum = toInt(req.body.sessionNum, 0, 99, deck.session_num);
	// Cross-version guard: a ghost from another game_version must never score MMR or defense
	// stats in this version's pool (stale client caches can hold old-version ghosts). 4xx items
	// are dropped by UploadOutbox without retry, so rejecting cannot wedge the upload queue.
	if (isStr(req.body.gameVersion, 1, 32) && req.body.gameVersion !== deck.game_version)
		return badRequest(res, 'game_version_mismatch');
	const gameVersion = deck.game_version;
	const ratingRow = stmts.playerRating.get(player.player_id, gameVersion);
	const mmrBefore = ratingRow ? ratingRow.mmr : MMR_ENTRY;
	const mmrGames = ratingRow ? ratingRow.mmr_games : 0;
	const opponentRating = deck.uploader_mmr !== null ? deck.uploader_mmr : MMR_ENTRY;
	// Forced draws and the abnormal void are engine conclusions (budget cap / anomalous no-latch
	// finish), not contested results: audit them but leave both rating and placement games alone.
	// Only natural draws score 0.5.
	const rated = drawKind !== 'forced' && drawKind !== 'abnormal';
	const score = drawKind === 'natural' || drawKind === 'forced' ? 0.5 : (won ? 1 : 0);
	const margin = matchMargin(req.body, won, drawKind, deck);
	const mmrAfter = rated
		? Math.max(MMR_FLOOR, mmrBefore + mmrDelta(mmrBefore, opponentRating, score, margin, mmrGames))
		: mmrBefore;
	// Optional S2 telemetry; legacy clients send none of these.
	const offered = Array.isArray(req.body.offeredDeckIds)
		? JSON.stringify(req.body.offeredDeckIds.slice(0, 5).map((id) => toInt(id, 0, Number.MAX_SAFE_INTEGER, 0)))
		: '[]';

	const outcome = db.transaction(() =>
	{
		const info = stmts.insertReport.run(
			req.body.reportId, player.player_id, deckId, won, sessionNum, gameVersion, drawKind,
			nullableInt(req.body.ownerHp), nullableInt(req.body.enemyHp),
			mmrBefore, mmrAfter, opponentRating, nullableInt(req.body.targetRating),
			nullableInt(req.body.pickSlot), nullableInt(req.body.bounty), offered, nowIso());
		if (info.changes === 0) return true;
		if (rated) stmts.upsertPlayerRating.run(player.player_id, gameVersion, mmrAfter, mmrGames + 1, nowIso());
		if (won) stmts.bumpAttackWins.run(player.player_id);
		if (drawKind !== '')
		{
			// D2 ruling: a draw no longer credits the ghost with a defense win/loss; it lands in
			// the matching per-kind draw counter instead. An abnormal void touches no defense
			// counter at all — otherwise a non-contest would fabricate a ghost result.
			if (drawKind === 'natural') stmts.deckDefenseDrawNatural.run(deckId);
			else if (drawKind === 'forced') stmts.deckDefenseDrawForced.run(deckId);
		}
		else if (drawKind !== 'abnormal')
		{
			if (won) stmts.deckDefenseLoss.run(deckId);
			else stmts.deckDefenseWin.run(deckId);
		}
		return false;
	});
	const deduped = outcome();
	if (deduped) return res.json({ ok: true, deduped: true });
	return res.status(201).json({ ok: true });
});

// ---------------------------------------------------------------------------
// API: infinity loop reports (plan §20 evidence table + serving gate)
// ---------------------------------------------------------------------------

app.post('/api/loop-reports', (req, res) =>
{
	const player = requirePlayer(req, res);
	if (!player) return;
	if (!isStr(req.body.gameVersion, 1, 32)) return badRequest(res, 'invalid_game_version');
	const deckId = toInt(req.body.opponentDeckId, 1, Number.MAX_SAFE_INTEGER, -1);
	if (deckId < 0) return badRequest(res, 'invalid_deck_id');
	const deck = stmts.deckById.get(deckId);
	if (!deck) return res.status(404).json({ error: 'deck_not_found' });
	if (deck.player_id === player.player_id) return badRequest(res, 'own_deck');

	const verdict = isStr(req.body.verdict, 0, 32) ? req.body.verdict : '';
	const seed = toInt(req.body.seed, 0, 2147483647, 0);
	const signals = isStr(req.body.signals, 0, 1000) ? req.body.signals : '';
	const payload = isStr(req.body.payload, 0, 200 * 1024) ? req.body.payload : '';
	const fingerprint = deckFingerprint(deck.card_type_ids);

	// Idempotent per (deck, fingerprint, seed, verdict, reporter): a retry of the reporter's own
	// report dedupes, while a SECOND victim of the same deck still adds a row (audit trail).
	const reportId = crypto.createHash('sha256')
		.update(deckId + '|' + fingerprint + '|' + seed + '|' + verdict + '|' + player.player_id)
		.digest('hex').slice(0, 32);
	const accused = verdict === VERDICT_INFINITE && fingerprint !== '';
	// §21: a proven minimum also enters the combo library, which is the check that withholds any
	// deck CONTAINING the cards (P3's content flag alone only covers the exact same card list).
	const combo = accused ? extractProvenCombo(payload) : null;

	const tx = db.transaction(() =>
	{
		const info = stmts.insertLoopReport.run(reportId, deckId, player.player_id, deck.game_version,
			fingerprint, verdict, seed, signals, payload, nowIso());
		if (info.changes === 0) return { deduped: true, flagged: false, rows: 0, combo: null };
		if (!accused) return { deduped: false, flagged: false, rows: 0, combo: null };
		// One confirmed report flags (§20.1 ruling 2): register the fingerprint and flag every
		// row that carries it — the reported row, its twin uploads, and every future upload.
		const flagged = stmts.flagDecksByFingerprint.run('auto: loop report ' + reportId.slice(0, 8), nowIso(), fingerprint);
		stmts.upsertFingerprint.run(fingerprint, deckId, nowIso(), nowIso());
		if (combo)
		{
			// A retired combo stays retired (an admin retired it for a reason — usually a card
			// change); the renewed evidence only bumps report_count, and the log flags it.
			stmts.upsertCombo.run(combo.key, JSON.stringify(combo.cards), reportId, nowIso(), nowIso());
		}
		return { deduped: false, flagged: true, rows: flagged.changes, combo: combo };
	});
	const outcome = tx();
	if (outcome.rows > 0)
	{
		console.log('[onedeck-api] flagged ' + outcome.rows + ' deck row(s) for fingerprint ' + fingerprint
			+ ' (deck ' + deckId + ', reporter ' + player.username + ', verdict ' + verdict + ')');
	}
	let comboStatus = '';
	if (outcome.combo)
	{
		const row = stmts.comboByKey.get(outcome.combo.key);
		comboStatus = row ? row.status : '';
		console.log('[onedeck-api] combo ' + outcome.combo.key + ' [' + outcome.combo.cards.join(',')
			+ '] ' + comboStatus + ' (report ' + reportId.slice(0, 8) + ')');
		if (comboStatus === 'retired')
		{
			console.log('[onedeck-api] WARNING: a retired combo was reported again — cards may not be fixed: '
				+ outcome.combo.key);
		}
	}
	return res.status(outcome.deduped ? 200 : 201).json({
		ok: true, reportId, deduped: outcome.deduped, flagged: outcome.flagged,
		fingerprint, comboKey: outcome.combo ? outcome.combo.key : '', comboStatus,
	});
});

// ---------------------------------------------------------------------------
// API: cumulative stats snapshots (idempotent upsert)
// ---------------------------------------------------------------------------

app.post('/api/stats/snapshot', (req, res) =>
{
	const player = requirePlayer(req, res);
	if (!player) return;
	if (!isStr(req.body.gameVersion, 1, 32)) return badRequest(res, 'invalid_game_version');
	const gameVersion = req.body.gameVersion;
	const shop = Array.isArray(req.body.shop) ? req.body.shop.slice(0, 5000) : [];
	const winrate = Array.isArray(req.body.winrate) ? req.body.winrate.slice(0, 5000) : [];

	let rows = 0;
	const tx = db.transaction(() =>
	{
		for (const r of shop)
		{
			if (!r || !isStr(r.cardTypeID, 1, 64)) continue;
			stmts.upsertSnapshot.run({
				playerId: player.player_id, kind: 'shop', gameVersion,
				cardTypeId: r.cardTypeID, sessionNum: toInt(r.sessionNum, 0, 99, 0),
				appear: toInt(r.appear, 0, 1e9, 0), bought: toInt(r.bought, 0, 1e9, 0),
				utilAppear: toInt(r.utilAppear, 0, 1e9, 0), utilBought: toInt(r.utilBought, 0, 1e9, 0),
				combats: 0, wins: 0, losses: 0,
				// Shop rows carry no draw counters: bind null so the COALESCE upsert never
				// zeroes a winrate row's stored draws.
				drawsNatural: null, drawsForced: null, updatedAt: nowIso(),
			});
			rows++;
		}
		for (const r of winrate)
		{
			if (!r || !isStr(r.cardTypeID, 1, 64)) continue;
			// Draw counters: absent (legacy client) -> null -> the upsert COALESCE keeps the
			// stored values, so a legacy snapshot never zeroes a new client's draws.
			const drawsNatural = typeof r.drawsNatural === 'number' ? toInt(r.drawsNatural, 0, 1e9, 0) : null;
			const drawsForced = typeof r.drawsForced === 'number' ? toInt(r.drawsForced, 0, 1e9, 0) : null;
			stmts.upsertSnapshot.run({
				playerId: player.player_id, kind: 'winrate', gameVersion,
				cardTypeId: r.cardTypeID, sessionNum: toInt(r.sessionNum, 0, 99, 0),
				appear: 0, bought: 0, utilAppear: 0, utilBought: 0,
				combats: toInt(r.combats, 0, 1e9, 0), wins: toInt(r.wins, 0, 1e9, 0),
				losses: toInt(r.losses, 0, 1e9, 0),
				drawsNatural, drawsForced, updatedAt: nowIso(),
			});
			rows++;
		}
		if (req.body.meta && typeof req.body.meta === 'object')
		{
			// enemySource absent (older clients) -> null -> COALESCE keeps existing counters.
			const src = (typeof req.body.meta.enemySource === 'object' && req.body.meta.enemySource) || null;
			stmts.upsertMeta.run(player.player_id, gameVersion,
				toInt(req.body.meta.totalShopVisits, 0, 1e9, 0),
				toInt(req.body.meta.totalRerolls, 0, 1e9, 0),
				src ? toInt(src.server, 0, 1e9, 0) : null,
				src ? toInt(src.local, 0, 1e9, 0) : null,
				src ? toInt(src.pool, 0, 1e9, 0) : null, nowIso());
		}
		const raw = JSON.stringify(req.body);
		stmts.insertBatch.run(player.player_id, gameVersion, nowIso(), raw.slice(0, 200 * 1024));
	});
	tx();
	return res.json({ ok: true, rows });
});

// ---------------------------------------------------------------------------
// API: per-run records (idempotent by runId)
// ---------------------------------------------------------------------------

const RUN_RESULTS = new Set(['victory', 'defeat', 'abandoned']);

app.post('/api/runs', (req, res) =>
{
	const player = requirePlayer(req, res);
	if (!player) return;
	if (!isStr(req.body.runId, 8, 64)) return badRequest(res, 'invalid_run_id');
	if (!isStr(req.body.gameVersion, 1, 32)) return badRequest(res, 'invalid_game_version');
	if (!RUN_RESULTS.has(req.body.result)) return badRequest(res, 'invalid_result');
	const finalDeck = strArray(req.body.finalDeck || [], 200, 64);
	if (finalDeck === null) return badRequest(res, 'invalid_final_deck');
	const shopVisits = Array.isArray(req.body.shopVisits) ? req.body.shopVisits.slice(0, 100) : [];
	const combats = Array.isArray(req.body.combats) ? req.body.combats.slice(0, 100) : [];

	const visits = [];
	for (const v of shopVisits)
	{
		if (!v || typeof v !== 'object') return badRequest(res, 'invalid_shop_visit');
		const offered = strArray(v.offered || [], 50, 64);
		const utilityOffered = strArray(v.utilityOffered || [], 50, 64);
		const bought = strArray(v.bought || [], 50, 64);
		if (offered === null || utilityOffered === null || bought === null) return badRequest(res, 'invalid_shop_visit');
		visits.push({
			sessionNum: toInt(v.sessionNum, 0, 99, 0),
			offered, utilityOffered, bought,
			rerollCount: toInt(v.rerollCount, 0, 99, 0),
			seenPoolPct: toFrac(v.seenPoolPct),
			hpMax: toInt(v.hpMax, 0, 9999, 0),
			goldEnter: toInt(v.goldEnter, 0, 999999, 0),
			goldAfterPayday: toInt(v.goldAfterPayday, 0, 999999, 0),
			goldExit: toInt(v.goldExit, 0, 999999, 0),
			ts: isStr(v.ts, 1, 40) ? v.ts : null,
		});
	}

	const combatsClean = [];
	for (const c of combats)
	{
		if (!c || typeof c !== 'object') return badRequest(res, 'invalid_combat');
		const perCard = Array.isArray(c.perCard) ? c.perCard.slice(0, 200) : [];
		const perCardClean = [];
		for (const p of perCard)
		{
			if (!p || !isStr(p.cardTypeID, 1, 64)) return badRequest(res, 'invalid_combat');
			// S0 splits damage by side; legacy payloads with only damageDealt map onto damageToOpponent.
			let dmgOpp;
			if (p.damageToOpponent === undefined && p.damageToSelf === undefined && p.damageDealt !== undefined)
			{
				dmgOpp = toInt(p.damageDealt, 0, 1e9, 0);
			}
			else
			{
				dmgOpp = toInt(p.damageToOpponent, 0, 1e9, 0);
			}
			perCardClean.push({
				cardTypeID: p.cardTypeID,
				triggers: toInt(p.triggers, 0, 1e6, 0),
				damageToOpponent: dmgOpp,
				damageToSelf: toInt(p.damageToSelf, 0, 1e9, 0),
			});
		}
		const opponentDeckId = toInt(c.opponentDeckId, 1, Number.MAX_SAFE_INTEGER, 0);
		// Per-reveal combat series (HP/shield/deck curves + reveal sequence). Legacy
		// clients omit the field entirely; cap samples at 500 per combat.
		const series = Array.isArray(c.series) ? c.series.slice(0, 500) : [];
		const seriesClean = [];
		for (const s of series)
		{
			if (!s || typeof s !== 'object') return badRequest(res, 'invalid_combat');
			seriesClean.push({
				revealIndex: toInt(s.revealIndex, 0, 1e6, 0),
				roundNum: toInt(s.roundNum, 0, 999, 0),
				ownerHP: toInt(s.ownerHP, 0, 1e9, 0),
				enemyHP: toInt(s.enemyHP, 0, 1e9, 0),
				ownerShield: toInt(s.ownerShield, 0, 1e9, 0),
				enemyShield: toInt(s.enemyShield, 0, 1e9, 0),
				ownerDeckSize: toInt(s.ownerDeckSize, 0, 999, 0),
				enemyDeckSize: toInt(s.enemyDeckSize, 0, 999, 0),
				side: toInt(s.side, 0, 2, 0),
				cardTypeID: isStr(s.cardTypeID, 0, 64) ? s.cardTypeID : '',
			});
		}
		const combatDrawKind = normalizeDrawKind(c.drawKind);
		combatsClean.push({
			sessionNum: toInt(c.sessionNum, 0, 99, 0),
			// Draw accounting (2026-11-26 draw plan): drawKind outranks won — a payload with
			// both stores as a draw (won = 0). forced_reason is only meaningful on a forced
			// draw. combat_seed uses the FULL int32 range — the loop-report precedent's
			// 0..2147483647 clamp would zero half the signed seeds.
			won: combatDrawKind !== '' ? 0 : (c.won === true ? 1 : 0),
			heartsLeft: toInt(c.heartsLeft, 0, 99, 0),
			rounds: toInt(c.rounds, 0, 999, 0),
			opponentDeckId: opponentDeckId > 0 ? opponentDeckId : null,
			perCard: perCardClean,
			series: seriesClean,
			drawKind: combatDrawKind,
			forcedReason: normalizeForcedReason(c.forcedReason, combatDrawKind),
			ownerHp: nullableInt(c.ownerHp),
			enemyHp: nullableInt(c.enemyHp),
			reveals: toInt(c.reveals, 0, 1e9, 0),
			combatSeed: toInt(c.combatSeed, -2147483648, 2147483647, 0),
			ts: isStr(c.ts, 1, 40) ? c.ts : null,
		});
	}

	if (combatsClean.length === 0)
	{
		// Zero-combat runs (quit before the first fight) are never stored. Respond ok
		// (not 4xx) so the client outbox drops the item instead of retrying forever.
		console.log('[onedeck-api] run skipped (no combats): ' + req.body.runId);
		return res.json({ ok: true, skipped: true });
	}

	const tx = db.transaction(() =>
	{
		const info = stmts.insertRun.run(
			req.body.runId, player.player_id, req.body.gameVersion,
			isStr(req.body.startedAt, 1, 40) ? req.body.startedAt : null,
			isStr(req.body.endedAt, 1, 40) ? req.body.endedAt : null,
			req.body.result,
			toInt(req.body.finalSession, 0, 99, 0),
			toInt(req.body.heartsLeft, 0, 99, 0),
			JSON.stringify(finalDeck), toFrac(req.body.seenPoolPct), nowIsoCst8());
		if (info.changes === 0) return false;
		// Account maturity (matching plan §2): only concluded runs count; an abandoned run still
		// stores its combats and reports but earns no milestone credit.
		if (req.body.result !== 'abandoned') stmts.bumpGamesPlayed.run(player.player_id);
		for (const v of visits)
		{
			stmts.insertVisit.run(req.body.runId, v.sessionNum,
				JSON.stringify(v.offered), JSON.stringify(v.utilityOffered), JSON.stringify(v.bought),
				v.rerollCount, v.seenPoolPct, v.hpMax, v.goldEnter, v.goldAfterPayday, v.goldExit, v.ts);
		}
		for (const c of combatsClean)
		{
			stmts.insertCombat.run(req.body.runId, c.sessionNum, c.won, c.heartsLeft, c.rounds,
				c.opponentDeckId, JSON.stringify(c.perCard), JSON.stringify(c.series), c.ts,
				c.drawKind, c.forcedReason, c.ownerHp, c.enemyHp, c.reveals, c.combatSeed);
		}
		return true;
	});
	const inserted = tx();
	if (!inserted) return res.json({ ok: true, deduped: true });
	return res.status(201).json({ ok: true });
});

// ---------------------------------------------------------------------------
// API: card catalog (metadata for server-side analysis)
// ---------------------------------------------------------------------------

app.post('/api/cards/catalog', (req, res) =>
{
	const player = requirePlayer(req, res);
	if (!player) return;
	if (!isStr(req.body.gameVersion, 1, 32)) return badRequest(res, 'invalid_game_version');
	const cards = Array.isArray(req.body.cards) ? req.body.cards.slice(0, 1000) : [];
	if (cards.length === 0) return badRequest(res, 'empty_catalog');
	let rows = 0;
	const tx = db.transaction(() =>
	{
		for (const c of cards)
		{
			if (!c || !isStr(c.cardTypeID, 1, 64)) continue;
			const tags = strArray(c.tags || [], 10, 32) || [];
			stmts.upsertCatalog.run(
				req.body.gameVersion, c.cardTypeID,
				isStr(c.name, 0, 64) ? c.name : '',
				JSON.stringify(tags),
				isStr(c.rarity, 0, 32) ? c.rarity : '',
				toInt(c.cost, 0, 999, 0), nowIso());
			rows++;
		}
	});
	tx();
	return res.json({ ok: true, rows });
});

// ---------------------------------------------------------------------------
// API: outer loop state (docs/OuterLoop_Design_Of_Record.md 12)
// ---------------------------------------------------------------------------

const META_LEGACY_SOURCE = 'legacy';

function metaStateOf(playerId)
{
	const xp = stmts.metaXp.get(playerId);
	const unlocks = stmts.unlocksByPlayer.all(playerId).map((r) => r.card_type_id);
	const fixedUnlocks = stmts.fixedUnlocksByPlayer.all(playerId).map((r) => r.unlock_key);
	const meta = {};
	for (const row of stmts.metaTiersByPlayer.all(playerId)) meta[row.key] = row.tier;
	return {
		playerId,
		xp: xp ? xp.xp : 0,
		picksGranted: xp ? xp.picks_granted : 0,
		legacyMigrated: !!(xp && xp.legacy_migrated),
		concludedRuns: xp ? (xp.concluded_runs || 0) : 0,
		meta,
		unlocks,
		fixedUnlocks,
	};
}

/**
 * Legacy migration (economy doc 12): an account that already uploaded a run or a deck played under
 * the free regime, so it gets a one-time full unlock of the catalog of its version. Brand-new
 * accounts keep an empty row (the 32 default-open Commons live client-side).
 */
function ensureMetaMigrated(playerId, gameVersion)
{
	if (stmts.metaXp.get(playerId)) return;
	const decks = stmts.countPlayerDecks.get(playerId).n;
	const runs = stmts.countPlayerRuns.get(playerId).n;
	const tx = db.transaction(() =>
	{
		if (decks > 0 || runs > 0)
		{
			const latest = stmts.latestCatalogVersion.get();
			const version = isStr(gameVersion, 1, 32) ? gameVersion : (latest ? latest.game_version : '');
			if (version)
			{
				for (const row of stmts.catalogIdsForVersion.all(version))
					stmts.insertUnlock.run(playerId, row.card_type_id, META_LEGACY_SOURCE, nowIso());
			}
			stmts.upsertMetaXp.run(playerId, 0, 0, 1, 0, nowIso());
		}
		else
		{
			stmts.upsertMetaXp.run(playerId, 0, 0, 0, 0, nowIso());
		}
	});
	tx();
}

app.get('/api/meta/state', (req, res) =>
{
	const player = requirePlayer(req, res);
	if (!player) return;
	ensureMetaMigrated(player.player_id, req.query.gameVersion);
	return res.json(metaStateOf(player.player_id));
});

app.post('/api/meta/commit', (req, res) =>
{
	const player = requirePlayer(req, res);
	if (!player) return;
	if (!isStr(req.body.openId, 1, 64)) return badRequest(res, 'invalid_open_id');
	const xp = typeof req.body.xp === 'number' ? req.body.xp : parseFloat(req.body.xp);
	if (!Number.isFinite(xp) || xp < 0 || xp > 1e7) return badRequest(res, 'invalid_xp');
	const picks = toInt(req.body.picksGranted, 0, 100000, -1);
	if (picks < 0) return badRequest(res, 'invalid_picks');
	// Fixed unlock plan (2026-12-21): G high-water and catalog keys. The server does not know the
	// client's catalog - bounds only (count/length/format), never a 400 for unknown keys (the
	// client outbox drops a whole batch on 4xx); the client Merge filters known ids.
	const concludedRuns = toInt(req.body.concludedRuns, 0, 1000000, 0);
	const fixed = strArray(req.body.fixedUnlocks || [], 64, 64);
	if (fixed === null) return badRequest(res, 'invalid_fixed_unlocks');
	const fixedKeys = fixed.filter((k) => /^[A-Za-z0-9_.-]{1,64}$/.test(k));
	const unlocks = strArray(req.body.unlocks || [], 200, 64);
	if (unlocks === null) return badRequest(res, 'invalid_unlocks');
	const gameVersion = isStr(req.body.gameVersion, 1, 32) ? req.body.gameVersion : '';
	const source = isStr(req.body.source, 1, 32) ? req.body.source : 'pack';
	ensureMetaMigrated(player.player_id, gameVersion);
	if (stmts.packOpenById.get(player.player_id, req.body.openId))
		return res.json(Object.assign({ ok: true, duplicate: true, ignored: [] }, metaStateOf(player.player_id)));

	// v1 validation: ids must exist in the catalog of the run's version; unknown ids are dropped
	// instead of a 400 (the client outbox would drop the whole batch on a 4xx).
	const accepted = [];
	const ignored = [];
	for (const id of unlocks)
	{
		if (gameVersion && !stmts.cardExists.get(gameVersion, id)) { ignored.push(id); continue; }
		accepted.push(id);
	}
	const metaIn = req.body.meta && typeof req.body.meta === 'object' && !Array.isArray(req.body.meta) ? req.body.meta : {};
	const tiers = [];
	for (const key of Object.keys(metaIn))
	{
		if (!isStr(key, 1, 32)) continue;
		const tier = toInt(metaIn[key], 0, 99, -1);
		if (tier >= 0) tiers.push([key, tier]);
	}

	const tx = db.transaction(() =>
	{
		stmts.upsertMetaXp.run(player.player_id, xp, picks, 0, concludedRuns, nowIso());
		for (const id of accepted) stmts.insertUnlock.run(player.player_id, id, source, nowIso());
		for (const key of fixedKeys) stmts.insertFixedUnlock.run(player.player_id, key, nowIso());
		for (const t of tiers) stmts.upsertMetaTier.run(player.player_id, t[0], t[1], nowIso());
		stmts.insertPackOpen.run(player.player_id, req.body.openId,
			JSON.stringify({ xp, picks, concludedRuns, unlocks: accepted.length, fixed: fixedKeys.length, meta: tiers.length }), nowIso());
	});
	tx();
	return res.json(Object.assign({ ok: true, duplicate: false, ignored }, metaStateOf(player.player_id)));
});

// ---------------------------------------------------------------------------
// API: health
// ---------------------------------------------------------------------------

app.get('/api/health', (req, res) =>
{
	res.json({ ok: true, uptime: Math.round(process.uptime()), time: nowIso() });
});

// ---------------------------------------------------------------------------
// Admin dashboard (token-gated, server-rendered HTML)
// ---------------------------------------------------------------------------

function requireAdmin(req, res, next)
{
	if (req.query.token !== ADMIN_TOKEN) return res.status(403).send('Forbidden');
	next();
}

function esc(s)
{
	return String(s).replace(/&/g, '&amp;').replace(/</g, '&lt;')
		.replace(/>/g, '&gt;').replace(/"/g, '&quot;');
}

const ADMIN_CSS = 'body{background:#0f1115;color:#e6e8ec;font:14px/1.6 sans-serif;margin:24px;}'
	+ 'h1{font-size:22px}h2{font-size:17px;color:#7cc4ff;margin-top:28px;border-bottom:1px solid #2a2f3a;padding-bottom:6px}'
	+ 'table{border-collapse:collapse;margin:8px 0}th,td{border:1px solid #2a2f3a;padding:5px 10px;text-align:left}'
	+ 'th{background:#161a22}td.num{text-align:right}.muted{color:#9aa3b2}'
	+ '.cards{display:flex;gap:12px;flex-wrap:wrap}.card{background:#161a22;border:1px solid #2a2f3a;border-radius:8px;padding:10px 16px}'
	+ '.card b{font-size:20px;display:block}a{color:#7cc4ff}'
	+ 'details.sec{margin-top:28px}'
	+ 'details.sec>summary{cursor:pointer;font-size:17px;color:#7cc4ff;border-bottom:1px solid #2a2f3a;padding-bottom:6px}'
	+ 'details.grp{margin:10px 0}'
	+ 'details.grp>summary{cursor:pointer;color:#9aa3b2}';

function adminPage(title, token, bodyHtml)
{
	return '<!DOCTYPE html><html><head><meta charset="UTF-8"><title>' + esc(title) + '</title><style>'
		+ ADMIN_CSS + '</style></head><body><h1>' + esc(title) + '</h1>' + bodyHtml
		+ '<p class="muted">OneDeck API admin &middot; <a href="/admin?token=' + esc(token) + '">dashboard</a></p></body></html>';
}

// Collapsible dashboard section; title is plain text (escaped here). open pre-expands it.
function section(title, bodyHtml, open)
{
	return '<details class="sec"' + (open ? ' open' : '') + '><summary>' + esc(title) + '</summary>'
		+ bodyHtml + '</details>';
}

// Long per-card stat tables: one collapsed <details> per (version, session) group.
// Rows must arrive pre-sorted so each group is contiguous; labelOf(row) returns
// pre-escaped HTML for the group summary. A single group is auto-opened.
function groupedStatsTable(rows, keyOf, labelOf, header, rowOf)
{
	if (rows.length === 0) return '<p class="muted">no data yet</p>';
	const groups = [];
	let last = null;
	for (const r of rows)
	{
		const k = keyOf(r);
		if (!last || last.key !== k)
		{
			last = { key: k, rows: [] };
			groups.push(last);
		}
		last.rows.push(r);
	}
	return groups.map((g) => '<details class="grp"' + (groups.length === 1 ? ' open' : '')
		+ '><summary>' + labelOf(g.rows[0]) + ' · ' + (g.rows.length === 1 ? '1 row' : g.rows.length + ' rows') + '</summary>'
		+ '<table><tr>' + header + '</tr>' + g.rows.map(rowOf).join('') + '</table></details>').join('');
}

// Infinity gate / combo library (§20/§21): inline POST form. A form (not a link) so a state
// change can never ride on a GET — prefetchers and crawlers must not clear a flag or retire a
// combo. Fields travel in the body; the token stays in the query for requireAdmin.
function adminPostForm(token, path, fields, label, withReasonField)
{
	let html = '<form method="POST" action="' + path + '?token=' + encodeURIComponent(token)
		+ '" style="margin:0;display:flex;gap:4px">';
	for (const key of Object.keys(fields))
	{
		const value = fields[key];
		if (value === undefined || value === null || value === '') continue;
		html += '<input type="hidden" name="' + esc(key) + '" value="' + esc(value) + '">';
	}
	if (withReasonField) html += '<input name="reason" placeholder="reason" size="12">';
	html += '<button type="submit">' + esc(label) + '</button></form>';
	return html;
}

function unflagForm(token, params, label)
{
	return adminPostForm(token, '/admin/decks/unflag', params, label, false);
}

function comboStatusForm(token, comboKey, status, label)
{
	return adminPostForm(token, '/admin/combos/status', { comboKey: comboKey, status: status }, label, status === 'retired');
}

// Read a field from either the form body or the query string (older links put them in the query).
function adminParam(req, name)
{
	if (req.body && typeof req.body[name] === 'string' && req.body[name] !== '') return req.body[name];
	return req.query[name];
}

// Resolve display names from the catalog version with the most rows.
function loadCatalogMap()
{
	const best = db.prepare('SELECT game_version, COUNT(*) AS c FROM card_catalog GROUP BY game_version ORDER BY c DESC LIMIT 1').get();
	const map = new Map();
	if (!best) return map;
	const rows = db.prepare('SELECT card_type_id, name, tags FROM card_catalog WHERE game_version = ?').all(best.game_version);
	for (const r of rows)
	{
		let tags = [];
		try { tags = JSON.parse(r.tags); } catch { /* keep empty */ }
		map.set(r.card_type_id, { name: r.name || r.card_type_id, tags });
	}
	return map;
}

function cardName(catalog, id)
{
	const c = catalog.get(id);
	return c ? c.name : id;
}

// Legacy per-card rows merged damage into damageDealt; S0+ rows carry the split fields.
function dmgOpp(p)
{
	return typeof p.damageToOpponent === 'number' ? p.damageToOpponent : (p.damageDealt || 0);
}

// Owner HP (red) vs enemy HP (orange, shield-inclusive) sparkline across the reveal series.
function hpCurveSvg(series)
{
	if (!Array.isArray(series) || series.length < 2) return '<span class="muted">-</span>';
	const w = 160, h = 40, pad = 2;
	let maxVal = 1;
	for (const s of series)
	{
		maxVal = Math.max(maxVal, s.ownerHP + (s.ownerShield || 0), s.enemyHP + (s.enemyShield || 0));
	}
	const firstIdx = series[0].revealIndex || 0;
	const span = Math.max(1, (series[series.length - 1].revealIndex || firstIdx) - firstIdx);
	const point = (s, hp, shield) =>
	{
		const x = pad + (w - 2 * pad) * (((s.revealIndex || firstIdx) - firstIdx) / span);
		const y = h - pad - (h - 2 * pad) * ((hp + shield) / maxVal);
		return x.toFixed(1) + ',' + y.toFixed(1);
	};
	const ownerLine = series.map((s) => point(s, s.ownerHP || 0, s.ownerShield || 0)).join(' ');
	const enemyLine = series.map((s) => point(s, s.enemyHP || 0, s.enemyShield || 0)).join(' ');
	return '<svg width="' + w + '" height="' + h + '" style="vertical-align:middle">'
		+ '<polyline fill="none" stroke="#e74c3c" stroke-width="1.5" points="' + ownerLine + '"/>'
		+ '<polyline fill="none" stroke="#f39c12" stroke-width="1.5" points="' + enemyLine + '"/>'
		+ '</svg>';
}

app.get('/admin', requireAdmin, (req, res) =>
{
	const token = req.query.token;
	const catalog = loadCatalogMap();
	const count = (sql) => db.prepare(sql).get().c;

	// Overview cards
	const overview = '<div class="cards">'
		+ '<div class="card"><b>' + count('SELECT COUNT(*) AS c FROM players') + '</b>players</div>'
		+ '<div class="card"><b>' + count('SELECT COUNT(*) AS c FROM decks') + '</b>ghost decks</div>'
		+ '<div class="card"><b>' + count('SELECT COUNT(*) AS c FROM match_reports') + '</b>match reports</div>'
		+ '<div class="card"><b>' + count('SELECT COUNT(*) AS c FROM runs') + '</b>runs</div>'
		// Draws (2026-11-26 draw plan): natural + forced, counted from run_combats.
		+ '<div class="card"><b>' + count("SELECT COUNT(*) AS c FROM run_combats WHERE draw_kind = 'natural'") + '</b>natural draws</div>'
		+ '<div class="card"><b>' + count("SELECT COUNT(*) AS c FROM run_combats WHERE draw_kind = 'forced'") + '</b>forced draws</div>'
		+ '<div class="card"><b>' + count('SELECT COUNT(*) AS c FROM decks WHERE flag = 1') + '</b>flagged decks</div>'
		+ '<div class="card"><b>' + count('SELECT COUNT(*) AS c FROM loop_reports') + '</b>loop reports</div>'
		+ '<div class="card"><b>' + count('SELECT COUNT(DISTINCT game_version) AS c FROM decks') + '</b>versions</div>'
		+ '</div>';

	// Shop stats aggregated over latest snapshots of all players.
	// Section folds by default; inside, one <details> per (version, session) group.
	const shopRows = db.prepare(`SELECT game_version, card_type_id, session_num,
		SUM(appear) AS appear, SUM(bought) AS bought,
		SUM(util_appear) AS util_appear, SUM(util_bought) AS util_bought
		FROM stats_snapshots WHERE kind = 'shop'
		GROUP BY game_version, card_type_id, session_num
		ORDER BY game_version, session_num, appear DESC`).all();
	const shopBody = groupedStatsTable(shopRows,
		(r) => r.game_version + '|' + r.session_num,
		(r) => esc(r.game_version) + ' · session ' + r.session_num,
		'<th>card</th><th>seen</th><th>bought</th><th>buy rate</th><th>util seen</th><th>util bought</th>',
		(r) =>
		{
			const rate = r.appear > 0 ? (100 * r.bought / r.appear).toFixed(1) + '%' : '-';
			return '<tr><td>' + esc(cardName(catalog, r.card_type_id)) + '</td><td class="num">' + r.appear
				+ '</td><td class="num">' + r.bought + '</td><td class="num">' + rate
				+ '</td><td class="num">' + r.util_appear + '</td><td class="num">' + r.util_bought + '</td></tr>';
		});
	const shopHtml = section('Shop stats (seen / bought, per session) · ' + shopRows.length + ' rows', shopBody, false);

	// Win rates aggregated over latest snapshots of all players.
	// Section folds by default; inside, one <details> per (version, session) group.
	const winRows = db.prepare(`SELECT game_version, card_type_id, session_num,
		SUM(combats) AS combats, SUM(wins) AS wins, SUM(losses) AS losses,
		SUM(COALESCE(draws_natural, 0)) AS draws_natural, SUM(COALESCE(draws_forced, 0)) AS draws_forced
		FROM stats_snapshots WHERE kind = 'winrate'
		GROUP BY game_version, card_type_id, session_num
		ORDER BY game_version, session_num, combats DESC`).all();
	const winBody = groupedStatsTable(winRows,
		(r) => r.game_version + '|' + r.session_num,
		(r) => esc(r.game_version) + ' · session ' + r.session_num,
		'<th>card</th><th>combats</th><th>wins</th><th>losses</th><th>draws nat</th><th>draws forced</th><th>win rate</th><th>decisive WR</th>',
		(r) =>
		{
			// Draw plan rev.4 【4】: show both wins/combats (legacy) and wins/(wins+losses) (draw-free,
			// same denominator convention as ghost defense WR) so stall-heavy decks are not hidden.
			const rate = r.combats > 0 ? (100 * r.wins / r.combats).toFixed(1) + '%' : '-';
			const decisive = r.wins + r.losses;
			const decisiveRate = decisive > 0 ? (100 * r.wins / decisive).toFixed(1) + '%' : '-';
			return '<tr><td>' + esc(cardName(catalog, r.card_type_id)) + '</td><td class="num">' + r.combats
				+ '</td><td class="num">' + r.wins + '</td><td class="num">' + r.losses
				+ '</td><td class="num">' + r.draws_natural + '</td><td class="num">' + r.draws_forced
				+ '</td><td class="num">' + rate + '</td><td class="num">' + decisiveRate + '</td></tr>';
		});
	const winHtml = section('Card win rates (per session) · ' + winRows.length + ' rows', winBody, false);

	// Ghost decks: defense record per session
	let deckHtml = '<h2>Ghost decks</h2>';
	const deckRows = db.prepare(`SELECT game_version, session_num, COUNT(*) AS n,
		SUM(defense_wins) AS dw, SUM(defense_losses) AS dl,
		SUM(defense_draws_natural) AS ddn, SUM(defense_draws_forced) AS ddf
		FROM decks GROUP BY game_version, session_num ORDER BY game_version, session_num`).all();
	if (deckRows.length === 0)
	{
		deckHtml += '<p class="muted">no decks yet</p>';
	}
	else
	{
		deckHtml += '<table><tr><th>version</th><th>session</th><th>decks</th><th>defense wins</th><th>defense losses</th><th>defense draws nat</th><th>defense draws forced</th><th>defense win rate</th></tr>';
		for (const r of deckRows)
		{
			// Win rate stays a win/loss ratio (dw / (dw + dl)); draws are shown separately,
			// deliberately unlike the card table's all-combats denominator (draw plan §4).
			const total = r.dw + r.dl;
			const rate = total > 0 ? (100 * r.dw / total).toFixed(1) + '%' : '-';
			deckHtml += '<tr><td>' + esc(r.game_version) + '</td><td class="num">' + r.session_num + '</td><td class="num">'
				+ r.n + '</td><td class="num">' + r.dw + '</td><td class="num">' + r.dl + '</td><td class="num">'
				+ r.ddn + '</td><td class="num">' + r.ddf + '</td><td class="num">' + rate + '</td></tr>';
		}
		deckHtml += '</table>';
	}

	// Enemy deck source coverage (S0 telemetry): server ghosts vs local-json fallback vs default pool.
	let srcHtml = '<h2>Enemy deck sources (lifetime per-player counters)</h2>';
	const src = db.prepare(`SELECT COALESCE(SUM(enemy_source_server), 0) AS srv,
		COALESCE(SUM(enemy_source_local), 0) AS loc, COALESCE(SUM(enemy_source_pool), 0) AS pool
		FROM stats_meta`).get();
	if (src.srv + src.loc + src.pool === 0)
	{
		srcHtml += '<p class="muted">no data yet</p>';
	}
	else
	{
		srcHtml += '<table><tr><th>server ghosts</th><th>local json fallback</th><th>default pool</th></tr>'
			+ '<tr><td class="num">' + src.srv + '</td><td class="num">' + src.loc + '</td><td class="num">'
			+ src.pool + '</td></tr></table>';
	}

	// Infinity gate (§20): flagged decks and the loop reports behind them. Section folds by
	// default; the clearing forms are the only mutation in the dashboard.
	let infinityHtml = section('Infinity gate · flagged decks (' + count('SELECT COUNT(*) AS c FROM decks WHERE flag = 1')
		+ ') · loop reports (' + count('SELECT COUNT(*) AS c FROM loop_reports') + ')', (() =>
	{
		let html = '<h2>Flagged decks</h2>';
		const flagRows = stmts.listFlaggedDecks.all();
		if (flagRows.length === 0)
		{
			html += '<p class="muted">no flagged decks</p>';
		}
		else
		{
			html += '<table><tr><th>deck</th><th>owner</th><th>version</th><th>session</th><th>fingerprint</th>'
				+ '<th>reason</th><th>flagged at</th><th>clear row</th><th>clear content</th></tr>';
			for (const f of flagRows)
			{
				html += '<tr><td class="num">' + f.deck_id + '</td><td>' + esc(f.username) + '</td><td>'
					+ esc(f.game_version) + '</td><td class="num">' + f.session_num + '</td><td class="muted">'
					+ esc(f.fingerprint || '-') + '</td><td>' + esc(f.flag_reason || '-') + '</td><td class="muted">'
					+ esc(f.flagged_at || '-') + '</td><td>'
					+ unflagForm(token, { deckId: f.deck_id }, 'clear row') + '</td><td>'
					+ (f.fingerprint ? unflagForm(token, { fingerprint: f.fingerprint }, 'clear content') : '-')
					+ '</td></tr>';
			}
			html += '</table>';
		}

		html += '<h2>Loop reports</h2>';
		const reportRows = stmts.listLoopReports.all();
		if (reportRows.length === 0)
		{
			html += '<p class="muted">no reports</p>';
		}
		else
		{
			html += '<table><tr><th>when</th><th>deck</th><th>owner</th><th>reporter</th><th>verdict</th>'
				+ '<th>seed</th><th>fingerprint</th><th>signals</th><th>payload</th></tr>';
			for (const r of reportRows)
			{
				html += '<tr><td class="muted">' + esc(r.created_at) + '</td><td class="num">' + r.deck_id
					+ '</td><td>' + esc(r.deck_username || '?') + '</td><td>' + esc(r.reporter_username || '?')
					+ '</td><td>' + esc(r.verdict || '-') + '</td><td class="num">' + r.seed + '</td><td class="muted">'
					+ esc(r.fingerprint || '-') + '</td><td>' + esc(r.signals || '-') + '</td><td>'
					+ (r.payload ? '<details><summary>json</summary><pre>' + esc(r.payload) + '</pre></details>' : '-')
					+ '</td></tr>';
			}
			html += '</table>';
		}

		html += '<h2>Flagged fingerprints (content keys)</h2>';
		const fpRows = stmts.listFingerprints.all();
		if (fpRows.length === 0)
		{
			html += '<p class="muted">none</p>';
		}
		else
		{
			html += '<table><tr><th>fingerprint</th><th>reports</th><th>first deck</th><th>updated</th><th>clear content</th></tr>';
			for (const f of fpRows)
			{
				html += '<tr><td class="muted">' + esc(f.fingerprint) + '</td><td class="num">' + f.report_count
					+ '</td><td class="num">' + f.first_deck_id + '</td><td class="muted">' + esc(f.updated_at)
					+ '</td><td>' + unflagForm(token, { fingerprint: f.fingerprint }, 'clear content') + '</td></tr>';
			}
			html += '</table>';
		}

		html += '<h2>Combo library (match-time containment check)</h2>';
		const comboRows = stmts.listCombos.all();
		if (comboRows.length === 0)
		{
			html += '<p class="muted">no combos — reports whose minimized set was not a proven '
				+ 'minimum only flag their own deck content</p>';
		}
		else
		{
			html += '<table><tr><th>combo</th><th>cards</th><th>status</th><th>reports</th><th>updated</th>'
				+ '<th>retired at</th><th>reason</th><th>action</th></tr>';
			for (const c of comboRows)
			{
				let cards = [];
				try { cards = JSON.parse(c.cards); } catch { /* keep empty */ }
				const isActive = c.status === 'active';
				html += '<tr><td class="muted">' + esc(c.combo_key) + '</td><td>'
					+ esc(cards.map((id) => cardName(catalog, id)).join(' + ')) + '</td><td>'
					+ (isActive ? 'active' : 'retired') + '</td><td class="num">' + c.report_count
					+ '</td><td class="muted">' + esc(c.updated_at) + '</td><td class="muted">'
					+ esc(c.retired_at || '-') + '</td><td>' + esc(c.retired_reason || '-') + '</td><td>'
					+ comboStatusForm(token, c.combo_key, isActive ? 'retired' : 'active',
						isActive ? 'retire' : 'reactivate')
					+ '</td></tr>';
			}
			html += '</table>';
		}
		return html;
	})(), false);

	// Draws (2026-11-26 draw plan §4): every settled draw with its kind, from run_combats.
	// LEFT JOIN decks on purpose — a draw against a default-pool opponent has opponent_deck_id
	// NULL and an inner join would silently drop exactly the rows this section exists to show.
	const showTestDraws = req.query.showTestDraws === '1';
	const testToggleUrl = '/admin?token=' + esc(token) + '&showTestDraws=' + (showTestDraws ? '0' : '1');
	const testToggleHtml = '<p class="muted"><a href="' + testToggleUrl + '">'
		+ (showTestDraws ? 'hide test_ accounts' : 'show test_ accounts') + '</a></p>';
	let drawsHtml = section('Draws · natural + forced (L0 conclusions) · latest 50', (() =>
	{
		const drawRows = db.prepare(`SELECT rc.session_num, rc.draw_kind, rc.forced_reason, rc.rounds,
				rc.reveals, rc.owner_hp, rc.enemy_hp, rc.combat_seed, rc.run_id, rc.ts,
				d.deck_id AS opponent_deck_id, d.username AS opponent_username,
				r.game_version, p.username AS player_username
			FROM run_combats rc
			LEFT JOIN runs r ON r.run_id = rc.run_id
			LEFT JOIN players p ON p.player_id = r.player_id
			LEFT JOIN decks d ON d.deck_id = rc.opponent_deck_id
			WHERE rc.draw_kind IN ('natural', 'forced')` + (showTestDraws ? '' : " AND (p.username IS NULL OR p.username NOT LIKE 'test_%')") + `
			ORDER BY rc.id DESC LIMIT 50`).all();
		if (drawRows.length === 0)
		{
			return '<p class="muted">no draws yet' + (showTestDraws ? '' : ' (or hidden test_ accounts)') + '</p>' + testToggleHtml;
		}
		let html = testToggleHtml + '<table><tr><th>when</th><th>kind</th><th>cap reason</th><th>player</th><th>version</th>'
			+ '<th>session</th><th>rounds</th><th>reveals</th><th>HP left</th><th>seed</th><th>opponent deck</th><th>run</th></tr>';
		for (const c of drawRows)
		{
			const hp = (c.owner_hp === null || c.owner_hp === undefined ? '-' : c.owner_hp) + ' / '
				+ (c.enemy_hp === null || c.enemy_hp === undefined ? '-' : c.enemy_hp);
			html += '<tr><td class="muted">' + esc(c.ts || '-') + '</td><td>' + esc(c.draw_kind)
				+ '</td><td>' + esc(c.forced_reason || '-') + '</td><td>' + esc(c.player_username || '?')
				+ '</td><td>' + esc(c.game_version || '?') + '</td><td class="num">' + c.session_num
				+ '</td><td class="num">' + (c.rounds ?? '-') + '</td><td class="num">' + (c.reveals ?? '-')
				+ '</td><td class="num">' + esc(hp) + '</td><td class="num">' + c.combat_seed
				+ '</td><td>' + (c.opponent_deck_id
					? esc(c.opponent_username || ('#' + c.opponent_deck_id)) + ' <span class="muted">#' + c.opponent_deck_id + '</span>'
					: '<span class="muted">default pool</span>')
				+ '</td><td><a href="/admin/run/' + encodeURIComponent(c.run_id || '') + '?token=' + esc(token) + '">'
				+ esc((c.run_id || '').slice(0, 8)) + '</a></td></tr>';
		}
		html += '</table>';
		return html;
	})(), false);

	// Recent runs with archetype derived from final deck tags
	let runHtml = '<h2>Recent runs</h2>';
	const runRows = db.prepare(`SELECT r.*, p.username FROM runs r LEFT JOIN players p ON p.player_id = r.player_id
		ORDER BY r.uploaded_at DESC LIMIT 100`).all();
	const archetypes = new Map(); // tag -> {runs, victories, sumSession}
	if (runRows.length === 0)
	{
		runHtml += '<p class="muted">no runs yet</p>';
	}
	else
	{
		runHtml += '<table><tr><th>run</th><th>player</th><th>version</th><th>result</th><th>final session</th><th>hearts</th><th>deck</th><th>pool seen</th><th>archetype</th><th>uploaded</th></tr>';
		for (const r of runRows)
		{
			let deck = [];
			try { deck = JSON.parse(r.final_deck); } catch { /* keep empty */ }
			const tagCounts = new Map();
			let matchedCards = 0;
			for (const id of deck)
			{
				const c = catalog.get(id);
				if (!c) continue;
				matchedCards++;
				for (const t of c.tags)
				{
					if (t === 'Passive') continue;
					tagCounts.set(t, (tagCounts.get(t) || 0) + 1);
				}
			}
			// Top-2 non-passive tags; stable sort keeps first-seen order on ties.
			const top2 = [...tagCounts.entries()].sort((a, b) => b[1] - a[1]).slice(0, 2);
			const archetypeText = top2.length === 0 ? '-'
				: top2.map(([t, n]) => t + '(' + Math.round(100 * n / matchedCards) + '%)').join(' ');
			const dominant = top2.length > 0 ? top2[0][0] : '-';
			const agg = archetypes.get(dominant) || { runs: 0, victories: 0, sumSession: 0 };
			agg.runs++;
			if (r.result === 'victory') agg.victories++;
			agg.sumSession += r.final_session;
			archetypes.set(dominant, agg);
			runHtml += '<tr><td><a href="/admin/run/' + encodeURIComponent(r.run_id) + '?token=' + esc(token) + '">'
				+ esc(r.run_id.slice(0, 8)) + '</a></td><td>' + esc(r.username || '?') + '</td><td>' + esc(r.game_version)
				+ '</td><td>' + esc(r.result) + '</td><td class="num">' + r.final_session + '</td><td class="num">'
				+ r.hearts_left + '</td><td class="num">' + deck.length + '</td><td class="num">'
				+ (100 * r.seen_pool_pct).toFixed(0) + '%</td><td>' + esc(archetypeText) + '</td><td class="muted">'
				+ esc(r.uploaded_at) + '</td></tr>';
		}
		runHtml += '</table>';
	}

	// Archetype summary
	let archHtml = '<h2>Archetypes (dominant non-passive tag of final deck)</h2>';
	if (archetypes.size === 0)
	{
		archHtml += '<p class="muted">no runs yet (or card catalog not uploaded)</p>';
	}
	else
	{
		archHtml += '<table><tr><th>archetype</th><th>runs</th><th>victories</th><th>victory rate</th><th>avg final session</th></tr>';
		const sorted = [...archetypes.entries()].sort((a, b) => b[1].runs - a[1].runs);
		for (const [tag, a] of sorted)
		{
			archHtml += '<tr><td>' + esc(tag) + '</td><td class="num">' + a.runs + '</td><td class="num">' + a.victories
				+ '</td><td class="num">' + (100 * a.victories / a.runs).toFixed(1) + '%</td><td class="num">'
				+ (a.sumSession / a.runs).toFixed(1) + '</td></tr>';
		}
		archHtml += '</table>';
	}

	res.send(adminPage('OneDeck Admin', token, overview + infinityHtml + drawsHtml + archHtml + shopHtml + winHtml + deckHtml + srcHtml + runHtml));
});

app.get('/admin/run/:id', requireAdmin, (req, res) =>
{
	const token = req.query.token;
	const catalog = loadCatalogMap();
	const run = db.prepare('SELECT r.*, p.username FROM runs r LEFT JOIN players p ON p.player_id = r.player_id WHERE r.run_id = ?').get(req.params.id);
	if (!run) return res.status(404).send(adminPage('Run not found', token, '<p>unknown run id</p>'));

	let deck = [];
	try { deck = JSON.parse(run.final_deck); } catch { /* keep empty */ }
	let html = '<p class="muted">' + esc(run.run_id) + '</p>'
		+ '<div class="cards">'
		+ '<div class="card"><b>' + esc(run.username || '?') + '</b>player</div>'
		+ '<div class="card"><b>' + esc(run.result) + '</b>result</div>'
		+ '<div class="card"><b>' + run.final_session + '</b>final session</div>'
		+ '<div class="card"><b>' + run.hearts_left + '</b>hearts left</div>'
		+ '<div class="card"><b>' + (100 * run.seen_pool_pct).toFixed(0) + '%</b>pool seen</div>'
		+ '</div>'
		+ '<h2>Final deck (' + deck.length + ')</h2><p>'
		+ esc(deck.map((id) => cardName(catalog, id)).join(', ')) + '</p>';

	html += '<h2>Shop visits</h2>';
	const visits = db.prepare('SELECT * FROM run_shop_visits WHERE run_id = ? ORDER BY session_num, id').all(run.run_id);
	if (visits.length === 0)
	{
		html += '<p class="muted">none</p>';
	}
	else
	{
		html += '<table><tr><th>session</th><th>offered</th><th>bought</th><th>rerolls</th><th>pool seen</th><th>hp max</th><th>gold in</th><th>after payday</th><th>gold out</th></tr>';
		for (const v of visits)
		{
			let offered = [];
			let bought = [];
			try { offered = JSON.parse(v.offered); } catch { /* keep empty */ }
			try { bought = JSON.parse(v.bought); } catch { /* keep empty */ }
			html += '<tr><td class="num">' + v.session_num + '</td><td>'
				+ esc(offered.map((id) => cardName(catalog, id)).join(', ')) + '</td><td>'
				+ esc(bought.map((id) => cardName(catalog, id)).join(', ') || '-') + '</td><td class="num">'
				+ v.reroll_count + '</td><td class="num">' + (100 * v.seen_pool_pct).toFixed(0) + '%</td><td class="num">'
				+ (v.hp_max > 0 ? v.hp_max : '-') + '</td><td class="num">'
				+ v.gold_enter + '</td><td class="num">' + v.gold_after_payday + '</td><td class="num">'
				+ v.gold_exit + '</td></tr>';
		}
		html += '</table>';
	}

	html += '<h2>Combats</h2>';
	const combats = db.prepare('SELECT * FROM run_combats WHERE run_id = ? ORDER BY session_num, id').all(run.run_id);
	if (combats.length === 0)
	{
		html += '<p class="muted">none</p>';
	}
	else
	{
		html += '<table><tr><th>session</th><th>result</th><th>HP left</th><th>reveals</th><th>hearts left</th><th>rounds</th><th>vs deck</th><th>HP curve</th><th>top damage cards</th></tr>';
		for (const c of combats)
		{
			let perCard = [];
			try { perCard = JSON.parse(c.per_card); } catch { /* keep empty */ }
			perCard.sort((a, b) => dmgOpp(b) - dmgOpp(a));
			const top = perCard.slice(0, 5)
				.map((p) => cardName(catalog, p.cardTypeID) + ' (' + dmgOpp(p) + ')').join(', ');
			let series = [];
			try { series = JSON.parse(c.series || '[]'); } catch { /* keep empty */ }
			// Draw accounting (2026-11-26 draw plan §4): draw_kind outranks won; a forced draw
			// shows its cap reason. HP columns are display/audit data.
			const resultText = c.won ? 'won'
				: c.draw_kind === 'abnormal' ? 'abnormal (void)'
				: c.draw_kind ? 'draw (' + c.draw_kind + (c.forced_reason ? ': ' + c.forced_reason : '') + ')'
				: 'lost';
			const hpLeft = (c.owner_hp === null || c.owner_hp === undefined ? '-' : c.owner_hp) + ' / '
				+ (c.enemy_hp === null || c.enemy_hp === undefined ? '-' : c.enemy_hp);
			html += '<tr><td class="num">' + c.session_num + '</td><td>' + esc(resultText)
				+ '</td><td class="num">' + esc(hpLeft) + '</td><td class="num">' + (c.reveals ?? '-')
				+ '</td><td class="num">' + c.hearts_left + '</td><td class="num">' + (c.rounds ?? '-')
				+ '</td><td class="num">' + (c.opponent_deck_id || '-')
				+ '</td><td>' + hpCurveSvg(series)
				+ '</td><td>' + esc(top || '-') + '</td></tr>';
		}
		html += '</table>';
	}

	res.send(adminPage('Run ' + run.run_id.slice(0, 8), token, html));
});

// ---------------------------------------------------------------------------
// Admin: lift an infinity flag (plan §20)
// ---------------------------------------------------------------------------

// deckId clears that single row; fingerprint clears the whole content key AND deregisters it, so
// later uploads of the same deck are not auto-flagged again. POST: never a GET state change.
app.post('/admin/decks/unflag', requireAdmin, (req, res) =>
{
	const deckId = toInt(adminParam(req, 'deckId'), 1, Number.MAX_SAFE_INTEGER, 0);
	const fingerprint = isStr(adminParam(req, 'fingerprint'), 1, 64) ? adminParam(req, 'fingerprint') : '';
	if (deckId > 0)
	{
		stmts.unflagDeckById.run(deckId);
		console.log('[onedeck-api] admin cleared flag on deck ' + deckId);
	}
	else if (fingerprint !== '')
	{
		stmts.unflagDecksByFingerprint.run(fingerprint);
		stmts.deleteFingerprint.run(fingerprint);
		console.log('[onedeck-api] admin cleared fingerprint ' + fingerprint);
	}
	else
	{
		return badRequest(res, 'invalid_unflag_target');
	}
	return res.redirect('/admin?token=' + encodeURIComponent(req.query.token));
});

// Combo library review flow (§21). Retiring stops the containment check for cards the admin
// believes are fixed; reactivating restores it. The card set itself is never edited by hand —
// it comes from a proven minimum, and a wrong set means the sim was wrong, not the table.
app.post('/admin/combos/status', requireAdmin, (req, res) =>
{
	const comboKey = isStr(adminParam(req, 'comboKey'), 1, 64) ? adminParam(req, 'comboKey') : '';
	const status = adminParam(req, 'status');
	if (comboKey === '' || !stmts.comboByKey.get(comboKey)) return badRequest(res, 'unknown_combo');
	if (status === 'retired')
	{
		const rawReason = adminParam(req, 'reason');
		const reason = isStr(rawReason, 1, 200) ? rawReason : 'retired by admin';
		stmts.retireCombo.run(nowIso(), reason, nowIso(), comboKey);
		console.log('[onedeck-api] admin retired combo ' + comboKey + ' (' + reason + ')');
	}
	else if (status === 'active')
	{
		stmts.reactivateCombo.run(nowIso(), comboKey);
		console.log('[onedeck-api] admin reactivated combo ' + comboKey);
	}
	else
	{
		return badRequest(res, 'invalid_combo_status');
	}
	return res.redirect('/admin?token=' + encodeURIComponent(req.query.token));
});

// ---------------------------------------------------------------------------
// Fallbacks & startup
// ---------------------------------------------------------------------------

app.use((req, res) => res.status(404).json({ error: 'not_found' }));

// Boot only when run directly (`node server.js`, i.e. how pm2 and the README start it). The
// export path is what lets tests require this file and drive it over an ephemeral port.
if (require.main === module)
{
	const server = app.listen(PORT, HOST, () =>
	{
		console.log('[onedeck-api] listening on http://' + HOST + ':' + PORT);
	});

	function shutdown()
	{
		server.close(() =>
		{
			db.close();
			process.exit(0);
		});
		setTimeout(() => process.exit(0), 3000).unref();
	}
	process.on('SIGTERM', shutdown);
	process.on('SIGINT', shutdown);
}

module.exports = { app, db };
