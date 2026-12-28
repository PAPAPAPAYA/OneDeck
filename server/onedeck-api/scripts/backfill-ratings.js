'use strict';

/**
 * One-off backfill for the matching dark data (plan-pvp-strength-matching-2026-12-13 S1).
 *
 * Why a script instead of a boot migration: replaying every historical match report through the
 * Elo update is heavy and order-dependent, and it must not run on every restart. The live server
 * migrates only the schema; this fills the ratings exactly once.
 *
 * What it does:
 *   1. For every (player, game_version) that has match reports but no rating row, replay the
 *      reports in created_at order through the same Elo formula and write player_ratings.
 *   2. Rewrite the audit columns on those historical reports (player_mmr_before/after).
 *   3. Fill players.games_played / attack_wins with their absolute historical counts.
 *   4. Fill decks.uploader_mmr/uploader_games where NULL (pre-matching uploads) from the
 *      uploader's final version rating and account games.
 *
 * The replay is an approximation: a historical deck's uploader_mmr is the uploader's rating
 * AFTER the replay (the rating at upload time was never stored), and a historical player win
 * has no ownerHpMax, so its margin is 1.0 - the same value the live server would have used for
 * a legacy report. Neither affects the going-forward updates.
 *
 * Run it once, right after the S1 server has booted at least once (the schema must exist).
 * Stop the service first (pm2 stop) - the absolute counter writes use MAX() so a concurrent run
 * insert cannot be lowered, but a quiet DB is still the clean option.
 *
 * Usage (on the box, from the folder holding server.js):
 *   node scripts/backfill-ratings.js --dry-run
 *   node scripts/backfill-ratings.js
 *   node scripts/backfill-ratings.js /var/www/onedeck/data/onedeck.db
 */

const fs = require('fs');
const path = require('path');
const Database = require('better-sqlite3');

const args = process.argv.slice(2);
const dryRun = args.includes('--dry-run');
const explicit = args.find((a) => !a.startsWith('--'));
const source = explicit
	|| path.join(process.env.DATA_DIR || path.join(__dirname, '..', '..', 'data'), 'onedeck.db');

if (!fs.existsSync(source))
{
	console.error('[backfill-ratings] db does not exist: ' + source);
	process.exit(1);
}

const db = new Database(source);
db.pragma('journal_mode = WAL');

// Same constants and formula as server.js (mmrExpected / mmrDelta / matchMargin). The server is
// single-file by design, so this one-off duplicates the pure math instead of starting it.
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

function matchMargin(won, drawKind, hp, hpMax)
{
	if (drawKind !== '') return 1;
	if (hp === null || hp < 0 || hpMax <= 0) return 1;
	return Math.min(1.5, Math.max(0.5, 0.5 + Math.min(1, hp / hpMax)));
}

function tableNames()
{
	return db.prepare("SELECT name FROM sqlite_master WHERE type = 'table'").all().map((r) => r.name);
}

function columnNames(table)
{
	return db.prepare('PRAGMA table_info(' + table + ')').all().map((c) => c.name);
}

// The schema comes from the S1 server boot; refuse rather than half-migrate here.
{
	const tables = tableNames();
	const decks = columnNames('decks');
	const reports = columnNames('match_reports');
	const missing = [];
	if (!tables.includes('player_ratings')) missing.push('player_ratings');
	if (!decks.includes('uploader_mmr')) missing.push('decks.uploader_mmr');
	if (!reports.includes('player_mmr_before')) missing.push('match_reports.player_mmr_before');
	if (missing.length > 0)
	{
		console.error('[backfill-ratings] schema missing: ' + missing.join(', '));
		console.error('[backfill-ratings] boot the S1 server once (it runs ensureColumn) and retry.');
		db.close();
		process.exit(1);
	}
}

const playersToRate = db.prepare(`
	SELECT DISTINCT r.player_id, r.game_version
	FROM match_reports r
	LEFT JOIN player_ratings p
		ON p.player_id = r.player_id AND p.game_version = r.game_version
	WHERE p.player_id IS NULL
	ORDER BY r.player_id, r.game_version
`).all();

const deckById = db.prepare('SELECT deck_id, uploader_mmr, hp_max FROM decks WHERE deck_id = ?');
const reportsOf = db.prepare(`
	SELECT * FROM match_reports
	WHERE player_id = ? AND game_version = ?
	ORDER BY created_at ASC, rowid ASC
`);
const insertRating = db.prepare(`
	INSERT OR IGNORE INTO player_ratings (player_id, game_version, mmr, mmr_games, updated_at)
	VALUES (?, ?, ?, ?, ?)
`);
const updateReportAudit = db.prepare(`
	UPDATE match_reports
	SET player_mmr_before = ?, player_mmr_after = ?, opponent_rating = ?
	WHERE report_id = ?
`);

const gamesRows = db.prepare(`
	SELECT player_id, COUNT(*) AS n FROM runs
	WHERE result IN ('victory', 'defeat') GROUP BY player_id
`).all();
const winRows = db.prepare(`
	SELECT player_id, COUNT(*) AS n FROM match_reports WHERE won = 1 GROUP BY player_id
`).all();
const setGames = db.prepare('UPDATE players SET games_played = MAX(games_played, ?) WHERE player_id = ?');
const setWins = db.prepare('UPDATE players SET attack_wins = MAX(attack_wins, ?) WHERE player_id = ?');

const nullDecksStmt = db.prepare(`
	SELECT d.deck_id, d.player_id, d.game_version, p.mmr AS mmr, pl.games_played AS games
	FROM decks d
	LEFT JOIN player_ratings p
		ON p.player_id = d.player_id AND p.game_version = d.game_version
	LEFT JOIN players pl ON pl.player_id = d.player_id
	WHERE d.uploader_mmr IS NULL
`);
const setDeckSnapshot = db.prepare(`
	UPDATE decks SET uploader_mmr = ?, uploader_games = ?
	WHERE deck_id = ? AND uploader_mmr IS NULL
`);

let replayedReports = 0;
let seededRatings = 0;
let filledDecks = 0;

function replayAll()
{
	const tx = db.transaction(() =>
	{
		for (const group of playersToRate)
		{
			let mmr = MMR_ENTRY;
			let games = 0;
			for (const report of reportsOf.all(group.player_id, group.game_version))
			{
				const deck = deckById.get(report.opponent_deck_id);
				const opponentRating = deck && deck.uploader_mmr !== null ? deck.uploader_mmr : MMR_ENTRY;
				const drawKind = report.draw_kind || '';
				// Forced draws and abnormal voids are non-contests (same rule as live /api/matches/report).
				const rated = drawKind !== 'forced' && drawKind !== 'abnormal';
				const score = drawKind === 'natural' || drawKind === 'forced' ? 0.5 : (report.won ? 1 : 0);
				const won = report.won === 1;
				const hp = won ? report.owner_hp : report.enemy_hp;
				const hpMax = won ? 0 : (deck ? deck.hp_max : 0);
				const margin = matchMargin(won, drawKind, hp, hpMax);
				const before = mmr;
				if (rated)
				{
					mmr = Math.max(MMR_FLOOR, mmr + mmrDelta(mmr, opponentRating, score, margin, games));
					games++;
				}
				updateReportAudit.run(before, mmr, opponentRating, report.report_id);
				replayedReports++;
			}
			const info = insertRating.run(group.player_id, group.game_version, mmr, games, new Date().toISOString());
			if (info.changes > 0) seededRatings++;
		}

		for (const row of gamesRows) setGames.run(row.n, row.player_id);
		for (const row of winRows) setWins.run(row.n, row.player_id);
		// Query AFTER the ratings exist: the snapshot takes the uploader's final rating.
		const nullDecks = nullDecksStmt.all();
		filledDecks = nullDecks.length;
		for (const deck of nullDecks)
		{
			setDeckSnapshot.run(
				deck.mmr !== null && deck.mmr !== undefined ? deck.mmr : MMR_ENTRY,
				deck.games !== null && deck.games !== undefined ? deck.games : 0,
				deck.deck_id);
		}
	});
	tx();
}

if (dryRun)
{
	console.log('[backfill-ratings] DRY RUN on ' + source);
	console.log('[backfill-ratings] would seed ' + playersToRate.length + ' player/version rating(s)');
	console.log('[backfill-ratings] would rewrite ' + playersToRate
		.reduce((n, g) => n + reportsOf.all(g.player_id, g.game_version).length, 0) + ' report(s)');
	console.log('[backfill-ratings] would fill ' + nullDecksStmt.all().length + ' deck snapshot(s)');
	console.log('[backfill-ratings] games rows ' + gamesRows.length + ', win rows ' + winRows.length);
}
else
{
	replayAll();
	console.log('[backfill-ratings] seeded ' + seededRatings + ' rating(s), replayed '
		+ replayedReports + ' report(s)');
	console.log('[backfill-ratings] filled ' + filledDecks + ' deck snapshot(s)');
	console.log('[backfill-ratings] counters: ' + gamesRows.length + ' games rows, '
		+ winRows.length + ' win rows');
}

db.close();
