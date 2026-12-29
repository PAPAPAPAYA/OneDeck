'use strict';

/**
 * Deck upload deduplication tests: idempotent POST /api/decks on (fingerprint, game_version,
 * session_num) and the boot-time duplicate cleanup + partial unique index migration.
 * DATA_DIR must be set BEFORE requiring server.js: the module resolves DB_PATH at load time.
 */

const test = require('node:test');
const assert = require('node:assert');
const fs = require('node:fs');
const os = require('node:os');
const path = require('node:path');
const net = require('node:net');
const { spawn, spawnSync } = require('node:child_process');
const Database = require('better-sqlite3');

const SERVER_DIR = path.resolve(__dirname, '..');
const SERVER_JS = path.join(SERVER_DIR, 'server.js');

const TMP = fs.mkdtempSync(path.join(os.tmpdir(), 'onedeck-api-dedup-'));
process.env.DATA_DIR = TMP;

const { app, db } = require('../server.js');

const GAME_VERSION = 'dedup-test-1.0';
let base = '';
let server = null;
let adminToken = '';
const players = {};

test.before(async () =>
{
	server = app.listen(0, '127.0.0.1');
	await new Promise((resolve) => server.once('listening', resolve));
	base = 'http://127.0.0.1:' + server.address().port;
	adminToken = fs.readFileSync(path.join(TMP, 'admin_token.txt'), 'utf8').trim();

	const names = ['dd_real_a', 'dd_real_b', 'test_dedup_c', 'dd_victim'];
	for (const name of names)
	{
		const r = await post('/api/players/register', { username: name });
		assert.strictEqual(r.status, 201, JSON.stringify(r.body));
		players[name] = r.body.playerId;
	}
});

test.after(() =>
{
	if (server) server.close();
	db.close();
	fs.rmSync(TMP, { recursive: true, force: true });
});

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

async function upload(playerId, cardTypeIDs, opts = {})
{
	const r = await post('/api/decks', {
		playerId,
		gameVersion: opts.gameVersion || GAME_VERSION,
		sessionNum: opts.sessionNum === undefined ? 1 : opts.sessionNum,
		hpMax: opts.hpMax === undefined ? 30 : opts.hpMax,
		winAmount: opts.winAmount === undefined ? 2 : opts.winAmount,
		heartLeft: opts.heartLeft === undefined ? 3 : opts.heartLeft,
		cardTypeIDs,
		poolEligible: opts.poolEligible,
	});
	assert.strictEqual(r.status, 201, 'upload must return 201 even when deduped: ' + JSON.stringify(r.body));
	return r.body;
}

function rowCountFor(cards, sessionNum, gameVersion = GAME_VERSION)
{
	const fp = require('crypto').createHash('sha256')
		.update(cards.slice().sort().join('\u0001')).digest('hex').slice(0, 16);
	return db.prepare('SELECT COUNT(*) AS c FROM decks WHERE fingerprint = ? AND game_version = ? AND session_num = ?')
		.get(fp, gameVersion, sessionNum).c;
}

test('same content re-upload (including shuffled order) reuses deckId with 201 and deduped:true', async () =>
{
	const cards = ['DEDUP_A1', 'DEDUP_A2', 'DEDUP_A2', 'DEDUP_A3'];
	const first = await upload(players.dd_real_a, cards, { sessionNum: 3 });
	assert.strictEqual(first.deduped, false);
	assert.strictEqual(first.flagged, false);
	assert.strictEqual(first.poolEligible, true);

	const second = await upload(players.dd_real_a, ['DEDUP_A2', 'DEDUP_A3', 'DEDUP_A2', 'DEDUP_A1'], { sessionNum: 3 });
	assert.strictEqual(second.deduped, true, 'same multiset in different order dedupes');
	assert.strictEqual(second.deckId, first.deckId);
	assert.strictEqual(rowCountFor(cards, 3), 1, 'decks table gains only one row');

	// Different sessionNum or gameVersion still creates its own row.
	const otherSession = await upload(players.dd_real_a, cards, { sessionNum: 4 });
	assert.strictEqual(otherSession.deduped, false);
	assert.notStrictEqual(otherSession.deckId, first.deckId);
	const otherVersion = await upload(players.dd_real_a, cards, { sessionNum: 3, gameVersion: GAME_VERSION + '-alt' });
	assert.strictEqual(otherVersion.deduped, false);
	assert.notStrictEqual(otherVersion.deckId, first.deckId);
	assert.strictEqual(rowCountFor(cards, 3), 1);

	// Parameter validation stays unchanged.
	const bad = await post('/api/decks', { playerId: players.dd_real_a, gameVersion: GAME_VERSION, sessionNum: 3, cardTypeIDs: [] });
	assert.strictEqual(bad.status, 400);
	assert.strictEqual(bad.body.error, 'invalid_card_list');
});

test('pool_eligible promotes 0 -> 1 via dedup and never downgrades 1 -> 0', async () =>
{
	const cards = ['DEDUP_POOL_A', 'DEDUP_POOL_B'];
	// test_ account without explicit poolEligible defaults to pool_eligible = 0.
	const casual = await upload(players.test_dedup_c, cards, { sessionNum: 5 });
	assert.strictEqual(casual.poolEligible, false);
	assert.strictEqual(db.prepare('SELECT pool_eligible FROM decks WHERE deck_id = ?').get(casual.deckId).pool_eligible, 0);

	// Explicit poolEligible: true (GhostPoolPublisherWindow) upgrades the same row.
	const published = await upload(players.test_dedup_c, cards.slice().reverse(), { sessionNum: 5, poolEligible: true });
	assert.strictEqual(published.deduped, true);
	assert.strictEqual(published.deckId, casual.deckId);
	assert.strictEqual(published.poolEligible, true);
	assert.strictEqual(db.prepare('SELECT pool_eligible FROM decks WHERE deck_id = ?').get(casual.deckId).pool_eligible, 1);

	// Third-party matching can now draw it.
	const served = await get('/api/decks/opponents?playerId=' + players.dd_victim + '&gameVersion=' + GAME_VERSION
		+ '&minSession=5&maxSession=5&perSession=10&includeSelf=0');
	assert.strictEqual(served.status, 200);
	assert.ok(served.body.decks.some((d) => d.deckId === casual.deckId), 'promoted pool deck is served');

	// Reverse order: a later casual/test upload cannot downgrade pool_eligible back to 0.
	const againCasual = await upload(players.test_dedup_c, cards, { sessionNum: 5, poolEligible: false });
	assert.strictEqual(againCasual.deduped, true);
	assert.strictEqual(againCasual.deckId, casual.deckId);
	assert.strictEqual(againCasual.poolEligible, true, 'response reports merged stored pool_eligible');
	assert.strictEqual(db.prepare('SELECT pool_eligible FROM decks WHERE deck_id = ?').get(casual.deckId).pool_eligible, 1);
});

test('conflicting re-upload preserves snapshot stats/defense counters and never clears flag', async () =>
{
	const cards = ['DEDUP_KEEP_A', 'DEDUP_KEEP_B'];
	const first = await upload(players.dd_real_a, cards, { sessionNum: 6, hpMax: 41, winAmount: 7, heartLeft: 4 });
	const before = db.prepare('SELECT * FROM decks WHERE deck_id = ?').get(first.deckId);
	// Simulate MMR change and defense history on the survivor.
	db.prepare('UPDATE decks SET uploader_mmr = 1555, defense_wins = 9, defense_losses = 4, defense_draws_natural = 2 WHERE deck_id = ?')
		.run(first.deckId);
	db.prepare('UPDATE player_ratings SET mmr = 1700 WHERE player_id = ? AND game_version = ?')
		.run(players.dd_real_a, GAME_VERSION);

	// Another player re-uploading identical content must NOT overwrite survivor snapshot fields.
	const second = await upload(players.dd_real_b, cards.slice().reverse(), { sessionNum: 6, hpMax: 12, winAmount: 0, heartLeft: 1 });
	assert.strictEqual(second.deduped, true);
	assert.strictEqual(second.deckId, first.deckId);
	const after = db.prepare('SELECT * FROM decks WHERE deck_id = ?').get(first.deckId);
	assert.strictEqual(after.player_id, before.player_id);
	assert.strictEqual(after.username, before.username);
	assert.strictEqual(after.hp_max, before.hp_max);
	assert.strictEqual(after.win_amount, before.win_amount);
	assert.strictEqual(after.heart_left, before.heart_left);
	assert.strictEqual(after.uploader_mmr, 1555);
	assert.strictEqual(after.defense_wins, 9);
	assert.strictEqual(after.defense_losses, 4);
	assert.strictEqual(after.defense_draws_natural, 2);
	assert.strictEqual(after.created_at, before.created_at);
	assert.strictEqual(after.card_type_ids, before.card_type_ids);

	// Flag a deck via loop-report, then re-upload same content: flag must stay 1 on every row.
	const flagCards = ['DEDUP_FLAG_A', 'DEDUP_FLAG_B', 'DEDUP_FLAG_C'];
	const bad1 = await upload(players.dd_real_a, flagCards, { sessionNum: 7 });
	const rep = await post('/api/loop-reports', {
		playerId: players.dd_victim,
		gameVersion: GAME_VERSION,
		opponentDeckId: bad1.deckId,
		verdict: 'EnemyDeck',
		seed: 99,
		signals: 'test-loop',
		payload: '{}',
	});
	assert.strictEqual(rep.status, 201);
	assert.strictEqual(rep.body.flagged, true);
	const fp = db.prepare('SELECT fingerprint FROM decks WHERE deck_id = ?').get(bad1.deckId).fingerprint;

	// Re-upload same session: dedup hit, flag remains 1.
	const reSameSession = await upload(players.dd_real_b, flagCards.slice().reverse(), { sessionNum: 7 });
	assert.strictEqual(reSameSession.deduped, true);
	assert.strictEqual(reSameSession.deckId, bad1.deckId);
	assert.strictEqual(reSameSession.flagged, true);
	assert.strictEqual(db.prepare('SELECT flag FROM decks WHERE deck_id = ?').get(bad1.deckId).flag, 1);

	// Re-upload different session/version: brand-new row still lands flag=1 and is never served.
	const reCrossSession = await upload(players.dd_real_b, flagCards, { sessionNum: 8 });
	assert.strictEqual(reCrossSession.deduped, false);
	assert.notStrictEqual(reCrossSession.deckId, bad1.deckId);
	assert.strictEqual(reCrossSession.flagged, true);
	assert.strictEqual(db.prepare('SELECT flag FROM decks WHERE deck_id = ?').get(reCrossSession.deckId).flag, 1);
	const crossVersion = await upload(players.dd_real_b, flagCards, { sessionNum: 7, gameVersion: GAME_VERSION + '-v2' });
	assert.strictEqual(crossVersion.deduped, false);
	assert.strictEqual(crossVersion.flagged, true);
	assert.strictEqual(db.prepare('SELECT flag FROM decks WHERE deck_id = ?').get(crossVersion.deckId).flag, 1);

	// Even if an admin unflags ONLY this row while the fingerprint stays registered, a re-upload re-flags it.
	const unflagOne = await fetch(base + '/admin/decks/unflag?token=' + encodeURIComponent(adminToken) + '&deckId=' + bad1.deckId,
		{ method: 'POST', redirect: 'manual' });
	assert.strictEqual(unflagOne.status, 302);
	assert.strictEqual(db.prepare('SELECT flag FROM decks WHERE deck_id = ?').get(bad1.deckId).flag, 0);
	const reflag = await upload(players.dd_real_a, flagCards, { sessionNum: 7 });
	assert.strictEqual(reflag.deduped, true);
	assert.strictEqual(reflag.flagged, true);
	assert.strictEqual(db.prepare('SELECT flag FROM decks WHERE deck_id = ?').get(bad1.deckId).flag, 1);
	assert.ok(db.prepare('SELECT 1 FROM flagged_fingerprints WHERE fingerprint = ?').get(fp), 'fingerprint still registered');

	for (const targetId of [bad1.deckId, reCrossSession.deckId])
	{
		for (let i = 0; i < 5; i++)
		{
			const opp = await get('/api/decks/opponents?playerId=' + players.dd_victim + '&gameVersion=' + GAME_VERSION
				+ '&minSession=7&maxSession=8&perSession=10&includeSelf=1');
			assert.ok(!opp.body.decks.some((d) => d.deckId === targetId), 'flagged deck must never be served');
		}
	}
});

function getFreePort()
{
	return new Promise((resolve, reject) =>
	{
		const srv = net.createServer();
		srv.once('error', reject);
		srv.listen(0, '127.0.0.1', () =>
		{
			const port = srv.address().port;
			srv.close(() => resolve(port));
		});
	});
}

async function runServerColdStart(dataDir)
{
	const port = await getFreePort();
	const child = spawn(process.execPath, [SERVER_JS], {
		cwd: SERVER_DIR,
		env: Object.assign({}, process.env, {
			DATA_DIR: dataDir,
			PORT: String(port),
			HOST: '127.0.0.1',
			ADMIN_TOKEN: 'deck-dedup-migration-token',
		}),
		stdio: ['ignore', 'pipe', 'pipe'],
	});
	let logs = '';
	child.stdout.on('data', (d) => { logs += d.toString(); });
	child.stderr.on('data', (d) => { logs += d.toString(); });

	const healthUrl = 'http://127.0.0.1:' + port + '/api/health';
	const deadline = Date.now() + 15000;
	try
	{
		while (Date.now() < deadline)
		{
			if (child.exitCode !== null) throw new Error('server exited early (' + child.exitCode + '):\n' + logs);
			try
			{
				const r = await fetch(healthUrl);
				if (r.status === 200) return;
			}
			catch { /* not listening yet */ }
			await new Promise((r) => setTimeout(r, 100));
		}
		throw new Error('server did not become healthy within 15s:\n' + logs);
	}
	finally
	{
		if (child.exitCode === null)
		{
			const exited = new Promise((resolve) => child.once('exit', resolve));
			child.kill('SIGTERM');
			const timeout = new Promise((resolve) => setTimeout(resolve, 3000));
			await Promise.race([exited, timeout]);
			if (child.exitCode === null) child.kill('SIGKILL');
		}
	}
}

test('cold-start migration backfills, merges duplicate groups safely, then creates partial unique index', async () =>
{
	const seedDir = fs.mkdtempSync(path.join(os.tmpdir(), 'onedeck-dedup-seed-'));
	try
	{
		// Initialize full schema in an isolated DATA_DIR via a child process so requiring server.js
		// does not touch this test file's module-level db connection.
		const init = spawnSync(process.execPath, ['-e',
			'const s = require(' + JSON.stringify(SERVER_JS) + '); s.db.close();'], {
			cwd: SERVER_DIR,
			env: Object.assign({}, process.env, { DATA_DIR: seedDir }),
			encoding: 'utf8',
		});
		assert.strictEqual(init.status, 0, init.stderr || init.stdout);

		const seedDb = new Database(path.join(seedDir, 'onedeck.db'));
		seedDb.exec('DROP INDEX IF EXISTS idx_decks_dedup_key');
		const now = new Date().toISOString();
		seedDb.prepare('INSERT INTO players (player_id, username, username_norm, created_at) VALUES (?, ?, ?, ?)')
			.run('p_mig_1', 'mig_player1', 'mig_player1', now);
		seedDb.prepare('INSERT INTO players (player_id, username, username_norm, created_at) VALUES (?, ?, ?, ?)')
			.run('p_mig_2', 'test_mig2', 'test_mig2', now);

		const crypto = require('crypto');
		const fpOf = (arr) => crypto.createHash('sha256').update(arr.slice().sort().join('\u0001')).digest('hex').slice(0, 16);
		const insertDeck = seedDb.prepare(`INSERT INTO decks
			(player_id, username, game_version, session_num, hp_max, win_amount, heart_left, uploader_mmr, uploader_games,
			 card_type_ids, defense_wins, defense_losses, pool_eligible, fingerprint, flag, flag_reason, flagged_at, created_at)
			VALUES (?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?)`);

		// Group 1: pool_eligible 0 survivor (older) + pool_eligible 1 duplicate. Survivor has empty fingerprint
		// to exercise backfill-before-dedupe ordering.
		const g1a = insertDeck.run('p_mig_2', 'test_mig2', 'mig-v1', 2, 20, 0, 3, 900, 1, JSON.stringify(['M1', 'M2']), 3, 1, 0, '', 0, '', null, now).lastInsertRowid;
		const g1b = insertDeck.run('p_mig_1', 'mig_player1', 'mig-v1', 2, 50, 5, 1, 1400, 20, JSON.stringify(['M2', 'M1']), 0, 0, 1, fpOf(['M1', 'M2']), 0, '', null, now).lastInsertRowid;

		// Group 2: survivor clean flag=0, duplicate flagged flag=1 with reason -> survivor becomes flag=1 with reason.
		const g2a = insertDeck.run('p_mig_1', 'mig_player1', 'mig-v1', 3, 30, 1, 3, 1100, 5, JSON.stringify(['M3', 'M4']), 0, 0, 1, fpOf(['M3', 'M4']), 0, '', null, now).lastInsertRowid;
		const g2b = insertDeck.run('p_mig_2', 'test_mig2', 'mig-v1', 3, 10, 0, 1, 800, 2, JSON.stringify(['M4', 'M3']), 0, 0, 0, fpOf(['M3', 'M4']), 1, 'loop proven', now, now).lastInsertRowid;

		// Group 3: no row flagged yet, but fingerprint already in flagged_fingerprints -> survivor must end flag=1
		// with default merged reason.
		const g3fp = fpOf(['M5', 'M6']);
		seedDb.prepare('INSERT INTO flagged_fingerprints (fingerprint, first_deck_id, report_count, created_at, updated_at) VALUES (?, ?, 1, ?, ?)')
			.run(g3fp, 0, now, now);
		const g3a = insertDeck.run('p_mig_1', 'mig_player1', 'mig-v1', 4, 28, 2, 2, 1000, 3, JSON.stringify(['M5', 'M6']), 0, 0, 1, g3fp, 0, '', null, now).lastInsertRowid;
		const g3b = insertDeck.run('p_mig_1', 'mig_player1', 'mig-v1', 4, 29, 2, 2, 1000, 3, JSON.stringify(['M6', 'M5']), 0, 0, 1, g3fp, 0, '', null, now).lastInsertRowid;

		// Distinct group on different session must remain untouched (and empty fingerprint rows unrelated to groups stay valid).
		const solo = insertDeck.run('p_mig_1', 'mig_player1', 'mig-v1', 5, 30, 0, 3, 1000, 0, JSON.stringify(['M1', 'M2']), 0, 0, 1, fpOf(['M1', 'M2']), 0, '', null, now).lastInsertRowid;

		// Match report pointing at an about-to-be-deleted row? Reference survivor to verify kept references stay intact.
		seedDb.prepare(`INSERT INTO match_reports (report_id, player_id, opponent_deck_id, won, session_num, game_version, created_at)
			VALUES ('mig_rep_1', 'p_mig_1', ?, 1, 2, 'mig-v1', ?)`).run(g1b, now);
		seedDb.close();

		await runServerColdStart(seedDir);

		const migrated = new Database(path.join(seedDir, 'onedeck.db'), { readonly: true });
		try
		{
			const rows1 = migrated.prepare("SELECT * FROM decks WHERE fingerprint = ? AND game_version = 'mig-v1' AND session_num = 2").all(fpOf(['M1', 'M2']));
			assert.strictEqual(rows1.length, 1, 'group 1 collapses to one row');
			assert.strictEqual(rows1[0].deck_id, Math.min(g1a, g1b));
			assert.strictEqual(rows1[0].pool_eligible, 1, 'MAX(pool_eligible) merged');
			assert.strictEqual(rows1[0].flag, 0, 'clean group stays clean');
			assert.strictEqual(rows1[0].player_id, 'p_mig_2', 'survivor keeps its own player_id');
			assert.strictEqual(rows1[0].hp_max, 20, 'survivor keeps its own hp_max');
			assert.strictEqual(rows1[0].uploader_mmr, 900, 'survivor keeps its own uploader_mmr');
			assert.strictEqual(rows1[0].defense_wins, 3, 'defense counters preserved, not summed');
			assert.strictEqual(rows1[0].card_type_ids, JSON.stringify(['M1', 'M2']), 'backfilled survivor keeps original card_type_ids');
			assert.ok(migrated.prepare('SELECT 1 FROM match_reports WHERE report_id = ?').get('mig_rep_1'));

			const rows2 = migrated.prepare("SELECT * FROM decks WHERE fingerprint = ? AND session_num = 3").all(fpOf(['M3', 'M4']));
			assert.strictEqual(rows2.length, 1);
			assert.strictEqual(rows2[0].deck_id, Math.min(g2a, g2b));
			assert.strictEqual(rows2[0].flag, 1, 'flagged duplicate propagates flag=1 to survivor');
			assert.strictEqual(rows2[0].flag_reason, 'loop proven', 'non-empty sibling flag_reason reused');
			assert.ok(rows2[0].flagged_at, 'flagged_at populated');
			assert.strictEqual(rows2[0].pool_eligible, 1, 'MAX(pool_eligible) kept 1');

			const rows3 = migrated.prepare("SELECT * FROM decks WHERE fingerprint = ? AND session_num = 4").all(g3fp);
			assert.strictEqual(rows3.length, 1);
			assert.strictEqual(rows3[0].deck_id, Math.min(g3a, g3b));
			assert.strictEqual(rows3[0].flag, 1, 'flagged_fingerprints membership survives merge');
			assert.strictEqual(rows3[0].flag_reason, 'auto: merged flagged duplicate');
			assert.ok(rows3[0].flagged_at);

			assert.ok(migrated.prepare('SELECT 1 FROM decks WHERE deck_id = ?').get(solo), 'non-duplicate same fingerprint other session untouched');

			// Partial unique index exists and rejects manual duplicate insert for non-empty fingerprint.
			const idx = migrated.prepare("SELECT name FROM sqlite_master WHERE type='index' AND name='idx_decks_dedup_key'").get();
			assert.ok(idx, 'partial unique index created');
			const writeDb = new Database(path.join(seedDir, 'onedeck.db'));
			try
			{
				assert.throws(() =>
				{
					writeDb.prepare(`INSERT INTO decks (player_id, username, game_version, session_num, hp_max, win_amount, heart_left,
						card_type_ids, pool_eligible, fingerprint, flag, flag_reason, created_at)
						VALUES ('p_mig_1', 'mig_player1', 'mig-v1', 2, 30, 0, 3, '["M1","M2"]', 1, ?, 0, '', ?)`).run(fpOf(['M1', 'M2']), now);
				}, /UNIQUE constraint failed/);
			}
			finally { writeDb.close(); }
		}
		finally { migrated.close(); }

		// Second boot with index already in place and no duplicates is safe/idempotent.
		await runServerColdStart(seedDir);
	}
	finally
	{
		fs.rmSync(seedDir, { recursive: true, force: true });
	}
});
