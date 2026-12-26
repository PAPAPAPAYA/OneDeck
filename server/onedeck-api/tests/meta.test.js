'use strict';

/**
 * Outer-loop server state (plan C, docs/OuterLoop_Design_Of_Record.md 12).
 *
 * Covers the four tables (player_unlocks / player_meta / player_xp / pack_opens), the
 * GET /api/meta/state read, the idempotent POST /api/meta/commit (a replayed open_id never
 * applies twice, and the merge is monotonic: xp / picks / tiers / unlocks never regress),
 * catalog validation of unlock ids, and the one-time legacy full unlock for accounts that
 * already uploaded a run.
 *
 * Same pattern as draws.test.js: DATA_DIR must be set BEFORE requiring server.js; throwaway
 * SQLite db; registration is rate-limited, so players are shared across tests on purpose.
 */

const test = require('node:test');
const assert = require('node:assert');
const fs = require('node:fs');
const os = require('node:os');
const path = require('node:path');

const TMP = fs.mkdtempSync(path.join(os.tmpdir(), 'onedeck-api-meta-test-'));
process.env.DATA_DIR = TMP;

const { app, db } = require('../server.js');

const GAME_VERSION = 'metatest';

let base = '';
let server = null;
let player = '';

test.before(async () =>
{
	server = app.listen(0, '127.0.0.1');
	await new Promise((resolve) => server.once('listening', resolve));
	base = 'http://127.0.0.1:' + server.address().port;

	const response = await post('/api/players/register', { username: 'odtest_metap' });
	assert.strictEqual(response.status, 201, 'register -> ' + JSON.stringify(response.body));
	player = response.body.playerId;

	const catalog = await post('/api/cards/catalog', {
		playerId: player,
		gameVersion: GAME_VERSION,
		cards: [
			{ cardTypeID: 'META_A', name: 'A', rarity: 'Uncommon', tags: [], cost: 0 },
			{ cardTypeID: 'META_B', name: 'B', rarity: 'Uncommon', tags: [], cost: 0 },
			{ cardTypeID: 'META_R', name: 'R', rarity: 'Rare', tags: [], cost: 0 },
		],
	});
	assert.strictEqual(catalog.status, 200, 'catalog -> ' + JSON.stringify(catalog.body));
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

async function state(playerId)
{
	return get('/api/meta/state?playerId=' + encodeURIComponent(playerId) + '&gameVersion=' + GAME_VERSION);
}

// --------------------------------------------------------------------------- tests

test('fresh account starts empty and is not legacy-migrated', async () =>
{
	const response = await state(player);
	assert.strictEqual(response.status, 200);
	assert.strictEqual(response.body.xp, 0);
	assert.strictEqual(response.body.picksGranted, 0);
	assert.strictEqual(response.body.legacyMigrated, false);
	assert.strictEqual(response.body.concludedRuns, 0, 'a fresh account has concluded no runs');
	assert.deepStrictEqual(response.body.fixedUnlocks, [], 'a fresh account owns no fixed unlocks');
	assert.deepStrictEqual(response.body.unlocks, []);
	assert.deepStrictEqual(response.body.meta, {});
});

test('commit applies xp, picks, unlocks and tiers', async () =>
{
	const response = await post('/api/meta/commit', {
		playerId: player,
		openId: 'open-1',
		gameVersion: GAME_VERSION,
		xp: 2,
		picksGranted: 2,
		unlocks: ['META_A', 'META_B'],
		meta: { xp: 1 },
	});
	assert.strictEqual(response.status, 200);
	assert.strictEqual(response.body.duplicate, false);
	assert.strictEqual(response.body.xp, 2);
	assert.strictEqual(response.body.picksGranted, 2);
	assert.deepStrictEqual(response.body.unlocks, ['META_A', 'META_B']);
	assert.deepStrictEqual(response.body.meta, { xp: 1 });
	assert.strictEqual(response.body.concludedRuns, 0, 'omitted concludedRuns defaults to 0');
	assert.deepStrictEqual(response.body.fixedUnlocks, [], 'omitted fixedUnlocks defaults to empty');
});

test('a replayed open_id is a no-op even with a different payload', async () =>
{
	const response = await post('/api/meta/commit', {
		playerId: player,
		openId: 'open-1',
		gameVersion: GAME_VERSION,
		xp: 999,
		picksGranted: 99,
		unlocks: ['META_R'],
		meta: { xp: 2 },
	});
	assert.strictEqual(response.status, 200);
	assert.strictEqual(response.body.duplicate, true, 'same open_id must never apply twice');
	assert.strictEqual(response.body.xp, 2, 'the stored state wins over the replay payload');
	assert.deepStrictEqual(response.body.unlocks, ['META_A', 'META_B']);
	assert.deepStrictEqual(response.body.meta, { xp: 1 });
});

test('the merge is monotonic: older client state never regresses the account', async () =>
{
	const response = await post('/api/meta/commit', {
		playerId: player,
		openId: 'open-2',
		gameVersion: GAME_VERSION,
		xp: 1,
		picksGranted: 1,
		unlocks: ['META_A'],
		meta: { xp: 1, hp: 2 },
	});
	assert.strictEqual(response.status, 200);
	assert.strictEqual(response.body.xp, 2, 'xp is a max-merge');
	assert.strictEqual(response.body.picksGranted, 2);
	assert.deepStrictEqual(response.body.meta, { hp: 2, xp: 1 });
	assert.deepStrictEqual(response.body.unlocks, ['META_A', 'META_B']);
});

test('unknown card ids are dropped, not stored, and never 400 the batch', async () =>
{
	const response = await post('/api/meta/commit', {
		playerId: player,
		openId: 'open-3',
		gameVersion: GAME_VERSION,
		xp: 3,
		picksGranted: 3,
		unlocks: ['META_R', 'META_GHOST'],
		meta: {},
	});
	assert.strictEqual(response.status, 200);
	assert.deepStrictEqual(response.body.ignored, ['META_GHOST']);
	assert.deepStrictEqual(response.body.unlocks, ['META_A', 'META_B', 'META_R']);
});

test('malformed commits are rejected', async () =>
{
	const noOpenId = await post('/api/meta/commit', { playerId: player, xp: 1, picksGranted: 1 });
	assert.strictEqual(noOpenId.status, 400);

	const badXp = await post('/api/meta/commit', {
		playerId: player, openId: 'open-bad-xp', xp: -5, picksGranted: 1,
	});
	assert.strictEqual(badXp.status, 400);

	const unknownPlayer = await post('/api/meta/commit', {
		playerId: 'no-such-player', openId: 'open-x', xp: 1, picksGranted: 1,
	});
	assert.strictEqual(unknownPlayer.status, 401);

	const badFixed = await post('/api/meta/commit', {
		playerId: player, openId: 'open-bad-fixed', xp: 1, picksGranted: 1,
		fixedUnlocks: 'fixed_g1_directed_packs',
	});
	assert.strictEqual(badFixed.status, 400);
	assert.strictEqual(badFixed.body.error, 'invalid_fixed_unlocks');
});

test('legacy accounts get a one-time full unlock of their version catalog', async () =>
{
	const registered = await post('/api/players/register', { username: 'odtest_metaleg' });
	assert.strictEqual(registered.status, 201);
	const legacyPlayer = registered.body.playerId;

	// "already played": one uploaded run exists (economy doc 12 condition).
	db.prepare(`INSERT INTO runs (run_id, player_id, game_version, result, uploaded_at)
		VALUES (?, ?, ?, ?, ?)`).run('legacy-run-1', legacyPlayer, GAME_VERSION, 'victory', new Date().toISOString());

	const response = await state(legacyPlayer);
	assert.strictEqual(response.status, 200);
	assert.strictEqual(response.body.legacyMigrated, true);
	assert.deepStrictEqual(response.body.unlocks, ['META_A', 'META_B', 'META_R']);

	const sources = db.prepare('SELECT DISTINCT source FROM player_unlocks WHERE player_id = ?')
		.all(legacyPlayer).map((r) => r.source);
	assert.deepStrictEqual(sources, ['legacy']);
});

test('a new account that commits does not get the legacy unlock', async () =>
{
	const registered = await post('/api/players/register', { username: 'odtest_metanew' });
	const freshPlayer = registered.body.playerId;

	const commit = await post('/api/meta/commit', {
		playerId: freshPlayer,
		openId: 'fresh-1',
		gameVersion: GAME_VERSION,
		xp: 1,
		picksGranted: 1,
		unlocks: ['META_A'],
		meta: {},
	});
	assert.strictEqual(commit.status, 200);
	assert.strictEqual(commit.body.legacyMigrated, false);
	assert.deepStrictEqual(commit.body.unlocks, ['META_A']);
});

// Fixed unlock plan (2026-12-21): concludedRuns is a MAX high-water mark, fixedUnlocks is a union
// kept apart from the owned card list. Both ride the existing commit and are optional on the wire.

test('concludedRuns and fixedUnlocks round-trip through commit and state', async () =>
{
	const response = await post('/api/meta/commit', {
		playerId: player,
		openId: 'open-fixed-1',
		gameVersion: GAME_VERSION,
		xp: 3,
		picksGranted: 3,
		concludedRuns: 10,
		fixedUnlocks: ['fixed_g10_xp_gain', 'fixed_g4_deck_slot', 'fixed_g4_deck_slot'],
		unlocks: [],
		meta: {},
	});
	assert.strictEqual(response.status, 200, JSON.stringify(response.body));
	assert.strictEqual(response.body.duplicate, false);
	assert.strictEqual(response.body.concludedRuns, 10);
	assert.deepStrictEqual([...response.body.fixedUnlocks].sort(),
		['fixed_g10_xp_gain', 'fixed_g4_deck_slot'], 'duplicate ids collapse');
	assert.deepStrictEqual(response.body.unlocks, ['META_A', 'META_B', 'META_R'],
		'fixed unlock ids must not leak into the owned card list');

	const read = await state(player);
	assert.strictEqual(read.status, 200);
	assert.strictEqual(read.body.concludedRuns, 10);
	assert.deepStrictEqual([...read.body.fixedUnlocks].sort(),
		['fixed_g10_xp_gain', 'fixed_g4_deck_slot']);
});

test('a replayed open_id leaves concludedRuns and fixedUnlocks untouched', async () =>
{
	const response = await post('/api/meta/commit', {
		playerId: player,
		openId: 'open-fixed-1',
		gameVersion: GAME_VERSION,
		xp: 999,
		picksGranted: 99,
		concludedRuns: 999,
		fixedUnlocks: ['fixed_g20_deck_ceiling'],
	});
	assert.strictEqual(response.status, 200);
	assert.strictEqual(response.body.duplicate, true, 'same open_id must never apply twice');
	assert.strictEqual(response.body.concludedRuns, 10);
	assert.deepStrictEqual([...response.body.fixedUnlocks].sort(),
		['fixed_g10_xp_gain', 'fixed_g4_deck_slot']);
});

test('concludedRuns max-merges and fixedUnlocks unions across devices', async () =>
{
	const lower = await post('/api/meta/commit', {
		playerId: player,
		openId: 'open-fixed-2',
		gameVersion: GAME_VERSION,
		xp: 3,
		picksGranted: 3,
		concludedRuns: 4,
		fixedUnlocks: ['fixed_g1_directed_packs'],
	});
	assert.strictEqual(lower.status, 200, JSON.stringify(lower.body));
	assert.strictEqual(lower.body.concludedRuns, 10, 'a lower concluded count never regresses');
	assert.deepStrictEqual([...lower.body.fixedUnlocks].sort(),
		['fixed_g10_xp_gain', 'fixed_g1_directed_packs', 'fixed_g4_deck_slot']);
	assert.deepStrictEqual(lower.body.unlocks, ['META_A', 'META_B', 'META_R']);

	const higher = await post('/api/meta/commit', {
		playerId: player,
		openId: 'open-fixed-3',
		gameVersion: GAME_VERSION,
		xp: 3,
		picksGranted: 3,
		concludedRuns: 12,
	});
	assert.strictEqual(higher.status, 200, JSON.stringify(higher.body));
	assert.strictEqual(higher.body.concludedRuns, 12, 'a higher concluded count is kept');
	assert.deepStrictEqual([...higher.body.fixedUnlocks].sort(),
		['fixed_g10_xp_gain', 'fixed_g1_directed_packs', 'fixed_g4_deck_slot'],
		'omitted fixedUnlocks keeps the stored union');
});

test('malformed fixed unlock keys are dropped, not stored, without a 400', async () =>
{
	const filtered = await post('/api/meta/commit', {
		playerId: player,
		openId: 'open-fixed-4',
		gameVersion: GAME_VERSION,
		xp: 3,
		picksGranted: 3,
		concludedRuns: 12,
		fixedUnlocks: ['fixed_g6_deck_ceiling', 'bad key', '<script>'],
	});
	assert.strictEqual(filtered.status, 200, JSON.stringify(filtered.body));
	assert.deepStrictEqual([...filtered.body.fixedUnlocks].sort(),
		['fixed_g10_xp_gain', 'fixed_g1_directed_packs', 'fixed_g4_deck_slot', 'fixed_g6_deck_ceiling']);

	const wrongType = await post('/api/meta/commit', {
		playerId: player,
		openId: 'open-fixed-bad',
		gameVersion: GAME_VERSION,
		xp: 3,
		picksGranted: 3,
		fixedUnlocks: 'fixed_g6_deck_ceiling',
	});
	assert.strictEqual(wrongType.status, 400);
	assert.strictEqual(wrongType.body.error, 'invalid_fixed_unlocks');
});
