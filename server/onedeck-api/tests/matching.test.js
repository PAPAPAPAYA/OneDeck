'use strict';

/**
 * Matching dark-data tests (plan-pvp-strength-matching-2026-12-13 S1): upload-time rating
 * snapshots, the per-combat Elo update (placement K, HP margin, draws), the audit columns,
 * version scoping, the account counters, and the opponents response metadata.
 *
 * Same pattern as draws.test.js: DATA_DIR must be set BEFORE requiring server.js; throwaway
 * SQLite db; the two players are shared across tests on purpose (registration is rate-limited).
 */

const test = require('node:test');
const assert = require('node:assert');
const fs = require('node:fs');
const os = require('node:os');
const path = require('node:path');

const TMP = fs.mkdtempSync(path.join(os.tmpdir(), 'onedeck-api-matching-test-'));
process.env.DATA_DIR = TMP;

const { app, db } = require('../server.js');

const GAME_VERSION = 'matchtest';
const GAME_VERSION_2 = 'matchtest2';

let base = '';
let server = null;
let attacker = '';
let uploader = '';
let deckId = 0;

test.before(async () =>
{
	server = app.listen(0, '127.0.0.1');
	await new Promise((resolve) => server.once('listening', resolve));
	base = 'http://127.0.0.1:' + server.address().port;

	const a = await post('/api/players/register', { username: 'odtest_attacker' });
	assert.strictEqual(a.status, 201, JSON.stringify(a.body));
	attacker = a.body.playerId;
	const u = await post('/api/players/register', { username: 'odtest_uploader' });
	assert.strictEqual(u.status, 201, JSON.stringify(u.body));
	uploader = u.body.playerId;

	const deck = await post('/api/decks', {
		playerId: uploader,
		gameVersion: GAME_VERSION,
		sessionNum: 2,
		hpMax: 25,
		winAmount: 1,
		heartLeft: 3,
		cardTypeIDs: ['CARD_A', 'CARD_B'],
	});
	assert.strictEqual(deck.status, 201, JSON.stringify(deck.body));
	deckId = deck.body.deckId;
});

test.after(() =>
{
	if (server) server.close();
	db.close();
	fs.rmSync(TMP, { recursive: true, force: true });
});

// --------------------------------------------------------------------------- helpers

async function post(pathname, body)
{
	const response = await fetch(base + pathname, {
		method: 'POST',
		headers: { 'Content-Type': 'application/json' },
		body: JSON.stringify(body),
	});
	let json = null;
	try { json = await response.json(); } catch { /* non-json */ }
	return { status: response.status, body: json };
}

async function get(pathname)
{
	const response = await fetch(base + pathname);
	let json = null;
	try { json = await response.json(); } catch { /* non-json */ }
	return { status: response.status, body: json };
}

function reportBody(overrides)
{
	return Object.assign({
		playerId: attacker,
		opponentDeckId: deckId,
		won: true,
		sessionNum: 2,
		gameVersion: GAME_VERSION,
		ownerHp: 20,
		enemyHp: 0,
	}, overrides);
}

function ratingRow(playerId, version)
{
	return db.prepare('SELECT * FROM player_ratings WHERE player_id = ? AND game_version = ?')
		.get(playerId, version || GAME_VERSION);
}

function reportRow(reportId)
{
	return db.prepare('SELECT * FROM match_reports WHERE report_id = ?').get(reportId);
}

function playerRow(playerId)
{
	return db.prepare('SELECT * FROM players WHERE player_id = ?').get(playerId || attacker);
}

function deckRow(id)
{
	return db.prepare('SELECT * FROM decks WHERE deck_id = ?').get(id);
}

// --------------------------------------------------------------------------- tests

test('first win: placement K 40, no ownerHpMax -> margin 1, +20', async () =>
{
	const response = await post('/api/matches/report', reportBody({ reportId: 'matchtest-report-1' }));
	assert.strictEqual(response.status, 201, JSON.stringify(response.body));

	const rating = ratingRow(attacker);
	assert.strictEqual(rating.mmr, 1020);
	assert.strictEqual(rating.mmr_games, 1);

	const row = reportRow('matchtest-report-1');
	assert.strictEqual(row.player_mmr_before, 1000);
	assert.strictEqual(row.player_mmr_after, 1020);
	assert.strictEqual(row.opponent_rating, 1000);
	assert.strictEqual(row.won, 1);
	assert.strictEqual(playerRow().attack_wins, 1);
});

test('duplicate reportId never double-updates the rating', async () =>
{
	const response = await post('/api/matches/report', reportBody({ reportId: 'matchtest-report-1' }));
	assert.strictEqual(response.status, 200, JSON.stringify(response.body));
	assert.strictEqual(response.body.deduped, true);
	assert.strictEqual(ratingRow(attacker).mmr, 1020);
	assert.strictEqual(ratingRow(attacker).mmr_games, 1);
});

test('player win with ownerHpMax uses the winner HP margin', async () =>
{
	await post('/api/matches/report', reportBody({
		reportId: 'matchtest-report-2', ownerHp: 15, ownerHpMax: 20,
	}));
	const rating = ratingRow(attacker);
	assert.strictEqual(rating.mmr, 1044);
	assert.strictEqual(rating.mmr_games, 2);
	const row = reportRow('matchtest-report-2');
	assert.strictEqual(row.player_mmr_before, 1020);
	assert.strictEqual(row.player_mmr_after, 1044);
});

test('ghost win uses the deck hp_max for the margin', async () =>
{
	await post('/api/matches/report', reportBody({
		reportId: 'matchtest-report-3', won: false, ownerHp: 0, enemyHp: 25,
	}));
	const rating = ratingRow(attacker);
	assert.strictEqual(rating.mmr, 1010);
	assert.strictEqual(rating.mmr_games, 3);
	assert.strictEqual(playerRow().attack_wins, 2);
});

test('natural draw scores 0.5 and still counts as a rated game', async () =>
{
	await post('/api/matches/report', reportBody({
		reportId: 'matchtest-report-4', drawKind: 'natural', ownerHp: 0, enemyHp: 0,
	}));
	const rating = ratingRow(attacker);
	assert.strictEqual(rating.mmr, 1009);
	assert.strictEqual(rating.mmr_games, 4);
	assert.strictEqual(deckRow(deckId).defense_draws_natural, 1);
});

test('forced draw is audited but leaves the rating alone', async () =>
{
	await post('/api/matches/report', reportBody({
		reportId: 'matchtest-report-5', drawKind: 'forced', ownerHp: 0, enemyHp: 0,
	}));
	const rating = ratingRow(attacker);
	assert.strictEqual(rating.mmr, 1009);
	assert.strictEqual(rating.mmr_games, 4);
	const row = reportRow('matchtest-report-5');
	assert.strictEqual(row.player_mmr_before, 1009);
	assert.strictEqual(row.player_mmr_after, 1009);
	assert.strictEqual(deckRow(deckId).defense_draws_forced, 1);
});

test('ratings are scoped by game_version', async () =>
{
	const deckV2 = await post('/api/decks', {
		playerId: uploader,
		gameVersion: GAME_VERSION_2,
		sessionNum: 2,
		hpMax: 25,
		winAmount: 1,
		heartLeft: 3,
		cardTypeIDs: ['CARD_A', 'CARD_B'],
	});
	assert.strictEqual(deckV2.status, 201, JSON.stringify(deckV2.body));

	const mmrV1Before = ratingRow(attacker, GAME_VERSION).mmr;
	const ok = await post('/api/matches/report', reportBody({
		reportId: 'matchtest-report-6', opponentDeckId: deckV2.body.deckId, gameVersion: GAME_VERSION_2,
	}));
	assert.strictEqual(ok.status, 201, JSON.stringify(ok.body));
	assert.strictEqual(ratingRow(attacker, GAME_VERSION_2).mmr, 1020);
	assert.strictEqual(ratingRow(attacker, GAME_VERSION).mmr, mmrV1Before);

	const mmrV2Before = ratingRow(attacker, GAME_VERSION_2).mmr;
	const mismatch = await post('/api/matches/report', reportBody({
		reportId: 'matchtest-report-6-cross', gameVersion: GAME_VERSION_2,
	}));
	assert.strictEqual(mismatch.status, 400);
	assert.strictEqual(mismatch.body.error, 'game_version_mismatch');
	assert.strictEqual(ratingRow(attacker, GAME_VERSION_2).mmr, mmrV2Before);
	assert.strictEqual(reportRow('matchtest-report-6-cross'), undefined);
});

test('opponent response carries the deck rating and the viewer rating', async () =>
{
	const response = await get('/api/decks/opponents?playerId=' + attacker
		+ '&gameVersion=' + GAME_VERSION + '&maxSession=5&perSession=2');
	assert.strictEqual(response.status, 200, JSON.stringify(response.body));
	assert.strictEqual(response.body.playerRating, 1009);

	const deck = response.body.decks.find((d) => d.deckId === deckId);
	assert.ok(deck, 'the uploaded deck is in the response');
	assert.strictEqual(deck.rating, 1000);
	assert.strictEqual(deck.ratingGames, 0);
	assert.ok(deck.fingerprint && deck.fingerprint.length > 0);
});

test('games_played counts concluded runs once and ignores abandoned ones', async () =>
{
	const runBody = (runId, result) => ({
		playerId: attacker,
		runId,
		gameVersion: GAME_VERSION,
		result,
		finalDeck: ['CARD_A'],
		shopVisits: [],
		combats: [{
			sessionNum: 0, won: true, heartsLeft: 3, rounds: 4, opponentDeckId: 0,
			perCard: [], series: [], ts: '2026-12-13T12:00:00+08:00',
		}],
	});

	await post('/api/runs', runBody('matchtest-run-1', 'victory'));
	assert.strictEqual(playerRow().games_played, 1);

	// A retry is idempotent by run_id.
	await post('/api/runs', runBody('matchtest-run-1', 'victory'));
	assert.strictEqual(playerRow().games_played, 1);

	// Abandoned runs earn no milestone credit.
	await post('/api/runs', runBody('matchtest-run-2', 'abandoned'));
	assert.strictEqual(playerRow().games_played, 1);
});

test('a later deck upload snapshots the uploader rating at upload time', async () =>
{
	// Give the uploader a rated win: the attacker uploads a deck, the uploader reports against it.
	const attackerDeck = await post('/api/decks', {
		playerId: attacker,
		gameVersion: GAME_VERSION,
		sessionNum: 0,
		hpMax: 20,
		winAmount: 0,
		heartLeft: 3,
		cardTypeIDs: ['CARD_C'],
	});
	assert.strictEqual(attackerDeck.status, 201, JSON.stringify(attackerDeck.body));

	await post('/api/matches/report', {
		playerId: uploader,
		reportId: 'matchtest-report-7',
		opponentDeckId: attackerDeck.body.deckId,
		won: true,
		sessionNum: 0,
		gameVersion: GAME_VERSION,
		ownerHp: 20,
		enemyHp: 0,
	});
	const uploaderRating = ratingRow(uploader);
	assert.ok(uploaderRating.mmr > 1000, 'the uploader earned rating from the win');

	const second = await post('/api/decks', {
		playerId: uploader,
		gameVersion: GAME_VERSION,
		sessionNum: 3,
		hpMax: 25,
		winAmount: 2,
		heartLeft: 3,
		cardTypeIDs: ['CARD_A', 'CARD_D'],
	});
	const row = deckRow(second.body.deckId);
	assert.strictEqual(row.uploader_mmr, uploaderRating.mmr);
	assert.strictEqual(row.uploader_games, playerRow(uploader).games_played);
});

test('a pre-matching deck (NULL snapshot) serves the entry rating', async () =>
{
	const info = db.prepare(`INSERT INTO decks
		(player_id, username, game_version, session_num, hp_max, win_amount, heart_left,
		 card_type_ids, created_at)
		VALUES (?, ?, ?, ?, ?, ?, ?, ?, ?)`)
		.run(uploader, 'odtest_uploader', GAME_VERSION, 4, 20, 0, 3,
			JSON.stringify(['CARD_X']), new Date().toISOString());
	const legacyId = Number(info.lastInsertRowid);
	assert.strictEqual(deckRow(legacyId).uploader_mmr, null);

	const response = await get('/api/decks/opponents?playerId=' + attacker
		+ '&gameVersion=' + GAME_VERSION + '&maxSession=5&perSession=2');
	const served = response.body.decks.find((d) => d.deckId === legacyId);
	assert.ok(served, 'the legacy deck is served');
	assert.strictEqual(served.rating, 1000);
	assert.strictEqual(served.ratingGames, 0);
});

test('the maturity filter keeps veteran decks out of a new account band', async () =>
{
	const veteranResponse = await post('/api/players/register', { username: 'odtest_veteran' });
	assert.strictEqual(veteranResponse.status, 201, JSON.stringify(veteranResponse.body));
	const veteran = veteranResponse.body.playerId;
	db.prepare('UPDATE players SET games_played = 100 WHERE player_id = ?').run(veteran);

	const lowA = await post('/api/decks', {
		playerId: uploader, gameVersion: GAME_VERSION, sessionNum: 5,
		hpMax: 20, winAmount: 0, heartLeft: 3, cardTypeIDs: ['CARD_LOW_A'],
	});
	const lowB = await post('/api/decks', {
		playerId: uploader, gameVersion: GAME_VERSION, sessionNum: 5,
		hpMax: 20, winAmount: 0, heartLeft: 3, cardTypeIDs: ['CARD_LOW_B'],
	});
	const high = await post('/api/decks', {
		playerId: veteran, gameVersion: GAME_VERSION, sessionNum: 5,
		hpMax: 25, winAmount: 3, heartLeft: 3, cardTypeIDs: ['CARD_HIGH'],
	});

	const response = await get('/api/decks/opponents?playerId=' + attacker
		+ '&gameVersion=' + GAME_VERSION + '&maxSession=5&perSession=2');
	const band = response.body.decks.filter((d) => d.sessionNum === 5);
	assert.strictEqual(band.length, 2);
	assert.ok(!band.some((d) => d.deckId === high.body.deckId), 'the 100-game deck is filtered out');
	assert.ok(band.some((d) => d.deckId === lowA.body.deckId));
	assert.ok(band.some((d) => d.deckId === lowB.body.deckId));
});

test('a starved band falls back to whatever decks exist', async () =>
{
	const veteran = db.prepare("SELECT player_id FROM players WHERE username = 'odtest_veteran'").get();
	const high = await post('/api/decks', {
		playerId: veteran.player_id, gameVersion: GAME_VERSION, sessionNum: 6,
		hpMax: 25, winAmount: 3, heartLeft: 3, cardTypeIDs: ['CARD_HIGH_2'],
	});

	const response = await get('/api/decks/opponents?playerId=' + attacker
		+ '&gameVersion=' + GAME_VERSION + '&maxSession=6&perSession=2');
	const band = response.body.decks.filter((d) => d.sessionNum === 6);
	assert.ok(band.some((d) => d.deckId === high.body.deckId),
		'the hard filter must not starve a band down to nothing');
});

test('the match report stores the slate telemetry', async () =>
{
	const response = await post('/api/matches/report', reportBody({
		reportId: 'matchtest-report-8',
		gameVersion: GAME_VERSION,
		targetRating: 900,
		offeredDeckIds: [deckId, 9999],
		bounty: 6,
		pickSlot: 1,
	}));
	assert.strictEqual(response.status, 201, JSON.stringify(response.body));

	const row = reportRow('matchtest-report-8');
	assert.strictEqual(row.target_rating, 900);
	assert.strictEqual(row.pick_slot, 1);
	assert.strictEqual(row.bounty, 6);
	assert.strictEqual(row.offered_deck_ids, JSON.stringify([deckId, 9999]));
});

test('cross-version report never touches MMR, defense counters, or attack_wins; omitted gameVersion falls back', async () =>
{
	const mmrV1Before = ratingRow(attacker, GAME_VERSION).mmr;
	const gamesV1Before = ratingRow(attacker, GAME_VERSION).mmr_games;
	const defenseBefore = deckRow(deckId);
	const attackWinsBefore = playerRow().attack_wins;

	const rejected = await post('/api/matches/report', reportBody({
		reportId: 'matchtest-report-xver-1', gameVersion: '0.3.0', won: true,
	}));
	assert.strictEqual(rejected.status, 400);
	assert.strictEqual(rejected.body.error, 'game_version_mismatch');

	const naturalDrawRejected = await post('/api/matches/report', reportBody({
		reportId: 'matchtest-report-xver-2', gameVersion: '0.3.0', won: false, drawKind: 'natural',
	}));
	assert.strictEqual(naturalDrawRejected.status, 400);
	assert.strictEqual(naturalDrawRejected.body.error, 'game_version_mismatch');

	assert.strictEqual(ratingRow(attacker, '0.3.0'), undefined);
	assert.strictEqual(ratingRow(attacker, GAME_VERSION).mmr, mmrV1Before);
	assert.strictEqual(ratingRow(attacker, GAME_VERSION).mmr_games, gamesV1Before);
	const defenseAfter = deckRow(deckId);
	assert.strictEqual(defenseAfter.defense_wins, defenseBefore.defense_wins);
	assert.strictEqual(defenseAfter.defense_losses, defenseBefore.defense_losses);
	assert.strictEqual(defenseAfter.defense_draws_natural, defenseBefore.defense_draws_natural);
	assert.strictEqual(defenseAfter.defense_draws_forced, defenseBefore.defense_draws_forced);
	assert.strictEqual(playerRow().attack_wins, attackWinsBefore);
	assert.strictEqual(reportRow('matchtest-report-xver-1'), undefined);
	assert.strictEqual(reportRow('matchtest-report-xver-2'), undefined);

	const legacyBody = reportBody({ reportId: 'matchtest-report-xver-legacy' });
	delete legacyBody.gameVersion;
	const legacy = await post('/api/matches/report', legacyBody);
	assert.strictEqual(legacy.status, 201, JSON.stringify(legacy.body));
	assert.strictEqual(reportRow('matchtest-report-xver-legacy').game_version, GAME_VERSION);
});

test('abnormal (non-contest void): stored verbatim, moves neither MMR/games nor defense counters, dedupes', async () =>
{
	const mmrBefore = ratingRow(attacker);
	const defenseBefore = deckRow(deckId);
	const attackWinsBefore = playerRow().attack_wins;

	const response = await post('/api/matches/report', reportBody({
		reportId: 'matchtest-abnormal-void-1', won: false, drawKind: 'abnormal', ownerHp: 8, enemyHp: 8,
	}));
	assert.strictEqual(response.status, 201, JSON.stringify(response.body));

	const mmrAfter = ratingRow(attacker);
	assert.strictEqual(mmrAfter.mmr, mmrBefore.mmr, 'abnormal must not move player mmr');
	assert.strictEqual(mmrAfter.mmr_games, mmrBefore.mmr_games, 'abnormal must not advance placement/mmr_games');
	assert.strictEqual(playerRow().attack_wins, attackWinsBefore);

	const row = reportRow('matchtest-abnormal-void-1');
	assert.strictEqual(row.draw_kind, 'abnormal', 'draw_kind must store abnormal verbatim, not coerce to empty');
	assert.strictEqual(row.won, 0);
	assert.strictEqual(row.player_mmr_before, mmrBefore.mmr);
	assert.strictEqual(row.player_mmr_after, mmrBefore.mmr);
	assert.strictEqual(row.owner_hp, 8);
	assert.strictEqual(row.enemy_hp, 8);

	const defenseAfter = deckRow(deckId);
	assert.strictEqual(defenseAfter.defense_wins, defenseBefore.defense_wins, 'abnormal must not credit a ghost defense win');
	assert.strictEqual(defenseAfter.defense_losses, defenseBefore.defense_losses, 'abnormal must not credit a ghost defense loss');
	assert.strictEqual(defenseAfter.defense_draws_natural, defenseBefore.defense_draws_natural);
	assert.strictEqual(defenseAfter.defense_draws_forced, defenseBefore.defense_draws_forced);

	const replay = await post('/api/matches/report', reportBody({
		reportId: 'matchtest-abnormal-void-1', won: false, drawKind: 'abnormal',
	}));
	assert.strictEqual(replay.status, 200);
	assert.strictEqual(replay.body.deduped, true);
	assert.strictEqual(ratingRow(attacker).mmr, mmrBefore.mmr);
	assert.strictEqual(ratingRow(attacker).mmr_games, mmrBefore.mmr_games);
	assert.deepStrictEqual(deckRow(deckId), defenseAfter, 'dedup replay must not touch any defense counter');
});
