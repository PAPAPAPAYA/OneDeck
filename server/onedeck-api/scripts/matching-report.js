'use strict';

/**
 * Read-only matching calibration report (plan-pvp-strength-matching-2026-12-13 §3.3 / S3).
 *
 * Why: the target curve (-147 -> +35) and depthStep (40) are authored numbers. Before tuning
 * them, look at what the live data actually did: rating spread, placement progress, per-band
 * deck strength, and the player win rate by rating gap against the Elo expectation.
 *
 * Reads the audit columns the S1 server/backfill write (`match_reports.player_mmr_before`,
 * `opponent_rating`, `target_rating`, `offered_deck_ids`); never writes. Run it on a copy of the
 * live db:
 *   node scripts/matching-report.js /path/to/onedeck.db
 *
 * An empty db prints zeros; that is not an error.
 */

const fs = require('fs');
const path = require('path');
const Database = require('better-sqlite3');

const explicit = process.argv[2];
const source = explicit
	|| path.join(process.env.DATA_DIR || path.join(__dirname, '..', '..', 'data'), 'onedeck.db');

if (!fs.existsSync(source))
{
	console.error('[matching-report] db does not exist: ' + source);
	process.exit(1);
}

const db = new Database(source, { readonly: true });

function tableNames()
{
	return db.prepare("SELECT name FROM sqlite_master WHERE type = 'table'").all().map((r) => r.name);
}

function columnNames(table)
{
	return db.prepare('PRAGMA table_info(' + table + ')').all().map((c) => c.name);
}

const tables = tableNames();
const reportCols = columnNames('match_reports');
const deckCols = columnNames('decks');
if (!tables.includes('player_ratings') || !reportCols.includes('player_mmr_before')
	|| !deckCols.includes('uploader_mmr'))
{
	console.error('[matching-report] schema missing (boot the S1 server and run backfill first).');
	db.close();
	process.exit(1);
}

function mmrExpected(self, opponent)
{
	return 1 / (1 + Math.pow(10, (opponent - self) / 400));
}

function percentile(sorted, p)
{
	if (sorted.length === 0) return 0;
	const index = Math.min(sorted.length - 1, Math.max(0, Math.round((sorted.length - 1) * p)));
	return sorted[index];
}

const ratings = db.prepare('SELECT mmr, mmr_games FROM player_ratings').all();
const mmrSorted = ratings.map((r) => r.mmr).sort((a, b) => a - b);
const placement = ratings.filter((r) => r.mmr_games < 10).length;
const settled = ratings.length - placement;

console.log('[matching-report] db=' + source);
console.log('[matching-report] rated players: ' + ratings.length
	+ ' (placement ' + placement + ', settled ' + settled + ')');
if (ratings.length > 0)
{
	console.log('[matching-report] mmr min/p25/median/p75/max: '
		+ percentile(mmrSorted, 0) + ' / ' + percentile(mmrSorted, 0.25) + ' / '
		+ percentile(mmrSorted, 0.5) + ' / ' + percentile(mmrSorted, 0.75) + ' / '
		+ percentile(mmrSorted, 1));
}

const deckRows = db.prepare(`SELECT session_num,
		COUNT(*) AS decks,
		SUM(CASE WHEN uploader_mmr IS NULL THEN 1 ELSE 0 END) AS pre_matching,
		AVG(uploader_mmr) AS avg_mmr,
		SUM(defense_wins) AS def_wins,
		SUM(defense_losses) AS def_losses,
		SUM(defense_draws_natural) AS def_draws
	FROM decks GROUP BY session_num ORDER BY session_num`).all();
console.log('[matching-report] decks by band:');
for (const row of deckRows)
{
	const decided = row.def_wins + row.def_losses;
	const ghostWinRate = decided > 0 ? (row.def_wins / decided * 100).toFixed(1) + '%' : '-';
	console.log('  band ' + row.session_num + ': decks=' + row.decks
		+ ' preMatching=' + row.pre_matching
		+ ' avgUploaderMmr=' + (row.avg_mmr === null ? '-' : Math.round(row.avg_mmr))
		+ ' defenseW/L/D=' + row.def_wins + '/' + row.def_losses + '/' + row.def_draws
		+ ' ghostWinRate=' + ghostWinRate);
}

const buckets = [
	{ label: '< -150', min: -Infinity, max: -150 },
	{ label: '-150..-50', min: -150, max: -50 },
	{ label: '-50..50', min: -50, max: 50 },
	{ label: '50..150', min: 50, max: 150 },
	{ label: '> 150', min: 150, max: Infinity },
];
const reports = db.prepare(`SELECT r.player_mmr_before,
		COALESCE(r.opponent_rating, d.uploader_mmr, 1000) AS opponent_rating,
		r.won, r.draw_kind
	FROM match_reports r
	LEFT JOIN decks d ON d.deck_id = r.opponent_deck_id
	WHERE r.player_mmr_before IS NOT NULL`).all();
console.log('[matching-report] reports with a rating audit: ' + reports.length);
const naturalDraws = reports.filter((r) => r.draw_kind === 'natural').length;
const forcedDraws = reports.filter((r) => r.draw_kind === 'forced').length;
const abnormalVoids = reports.filter((r) => r.draw_kind === 'abnormal').length;
for (const bucket of buckets)
{
	let games = 0;
	let wins = 0;
	let expectedSum = 0;
	// Elo expectation at the bucket's midpoint (the tails use +/-200 as their anchor).
	const low = Number.isFinite(bucket.min) ? bucket.min : -250;
	const high = Number.isFinite(bucket.max) ? bucket.max : 250;
	const midpoint = (low + high) / 2;
	for (const report of reports)
	{
		if (report.draw_kind !== '') continue;
		const gap = report.player_mmr_before - report.opponent_rating;
		if (gap < bucket.min || gap >= bucket.max) continue;
		games++;
		if (report.won === 1) wins++;
		expectedSum += mmrExpected(report.player_mmr_before, report.player_mmr_before - midpoint);
	}
	if (games === 0) continue;
	const actual = wins / games * 100;
	const expected = expectedSum / games * 100;
	console.log('  gap ' + bucket.label + ': games=' + games
		+ ' playerWinRate=' + actual.toFixed(1) + '%'
		+ ' eloExpected=' + expected.toFixed(1) + '%');
}
console.log('[matching-report] draws: natural=' + naturalDraws + ' forced=' + forcedDraws + ' abnormalVoids=' + abnormalVoids);

const offered = db.prepare(`SELECT offered_deck_ids, target_rating
	FROM match_reports WHERE offered_deck_ids != '[]'`).all();
console.log('[matching-report] reports with a slate: ' + offered.length);

db.close();
