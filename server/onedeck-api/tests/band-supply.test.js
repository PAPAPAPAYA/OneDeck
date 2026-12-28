'use strict';

/**
 * Target-band candidate supply tests for GET /api/decks/opponents:
 * - perSession upper bound raised to 10 while default stays 2 and legacy path stays intact
 * - optional targetRating/battleIndex/mmrSpread/depthStepPerBand interval selection using
 *   band-compensated EffectiveRating = uploader_mmr + depthStepPerBand * (session - battleIndex)
 * - interval-first ordering inside the existing maturity tiers (soft -> hardRest -> rest),
 *   filling short intervals from nearest-outside candidates so starved bands never go empty
 * - SQL-level interval sampling so in-band decks win even when rare inside a random overfetch
 * - minSession window lower bound, flag/self exclusion, flaggedDeckIds metadata
 *
 * Same pattern as matching.test.js: DATA_DIR must be set BEFORE requiring server.js;
 * throwaway SQLite db. Registration uses distinct X-Forwarded-For IPs because server.js
 * sets trust proxy and rate-limits account registration per IP.
 */

const test = require('node:test');
const assert = require('node:assert');
const fs = require('node:fs');
const os = require('node:os');
const path = require('node:path');

const TMP = fs.mkdtempSync(path.join(os.tmpdir(), 'onedeck-api-bandsupply-test-'));
process.env.DATA_DIR = TMP;

const { app, db } = require('../server.js');

const GAME_VERSION = 'bandsupplytest';

let base = '';
let server = null;
let ipSeq = 1;
let viewer = null;
const uploaders = [];

function nextIp()
{
	ipSeq += 1;
	return '10.77.0.' + ipSeq;
}

async function post(pathname, body, ip)
{
	const headers = { 'Content-Type': 'application/json' };
	if (ip) headers['X-Forwarded-For'] = ip;
	const response = await fetch(base + pathname, {
		method: 'POST',
		headers,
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

function opponentsQuery(params)
{
	const qs = new URLSearchParams(Object.assign({
		playerId: viewer.playerId,
		gameVersion: GAME_VERSION,
		maxSession: '5',
	}, params)).toString();
	return '/api/decks/opponents?' + qs;
}

let cardSeq = 0;

async function uploadDeck(uploader, sessionNum, mmr, games, opts = {})
{
	cardSeq += 1;
	const cardTypeIDs = opts.cardTypeIDs || ['CARD_BAND_' + cardSeq];
	const res = await post('/api/decks', {
		playerId: uploader.playerId,
		gameVersion: opts.gameVersion || GAME_VERSION,
		sessionNum,
		hpMax: 30,
		winAmount: 1,
		heartLeft: 3,
		cardTypeIDs,
		poolEligible: opts.poolEligible === true ? true : undefined,
	}, uploader.ip);
	assert.strictEqual(res.status, 201, 'upload deck -> ' + JSON.stringify(res.body));
	const deckId = res.body.deckId;
	db.prepare('UPDATE decks SET uploader_mmr = ?, uploader_games = ? WHERE deck_id = ?')
		.run(mmr, games, deckId);
	return deckId;
}

function bandIds(responseBody, sessionNum)
{
	return responseBody.decks.filter((d) => d.sessionNum === sessionNum).map((d) => d.deckId);
}

function bandRatings(responseBody, sessionNum)
{
	return responseBody.decks.filter((d) => d.sessionNum === sessionNum).map((d) => d.rating);
}

test.before(async () =>
{
	server = app.listen(0, '127.0.0.1');
	await new Promise((resolve) => server.once('listening', resolve));
	base = 'http://127.0.0.1:' + server.address().port;

	viewer = await registerUser('bsviewer');
	for (let i = 0; i < 12; i++)
	{
		uploaders.push(await registerUser('bsup' + i));
	}
});

test.after(() =>
{
	if (server) server.close();
	db.close();
	fs.rmSync(TMP, { recursive: true, force: true });
});

async function registerUser(username)
{
	const ip = nextIp();
	const res = await post('/api/players/register', { username }, ip);
	assert.strictEqual(res.status, 201, 'register ' + username + ' -> ' + JSON.stringify(res.body));
	return { playerId: res.body.playerId, username, ip };
}

test('perSession cap allows 10 and default legacy path stays unchanged', async () =>
{
	const s = 6;
	for (let i = 0; i < 14; i++)
	{
		await uploadDeck(uploaders[i % uploaders.length], s, 700 + i * 50, 0);
	}

	const ten = await get(opponentsQuery({ maxSession: String(s), minSession: String(s), perSession: '10' }));
	assert.strictEqual(ten.status, 200, JSON.stringify(ten.body));
	assert.strictEqual(bandIds(ten.body, s).length, 10, 'perSession=10 returns 10 decks from a stocked band');

	const def = await get(opponentsQuery({ maxSession: String(s) }));
	assert.strictEqual(def.status, 200);
	assert.strictEqual(bandIds(def.body, s).length, 2, 'omitted perSession still defaults to 2');

	// Legacy random serving ignores MMR when targetRating is not supplied.
	const lowBand = 7;
	for (let i = 0; i < 6; i++)
	{
		await uploadDeck(uploaders[i % uploaders.length], lowBand, 600 + i * 10, 0);
	}
	const legacy = await get(opponentsQuery({ maxSession: String(lowBand), perSession: '3' }));
	assert.strictEqual(legacy.status, 200);
	assert.strictEqual(bandIds(legacy.body, lowBand).length, 3);
});

test('targetRating interval uses band-compensated EffectiveRating and samples inside SQL', async () =>
{
	// Battle k=0, band s=2 -> step*(s-k) = 40*2 = +80.
	// Desired EffectiveRating in [800, 1000] with target=900, spread=100 -> raw uploader_mmr in [720, 920].
	const s = 2;
	const decoys = [];
	for (let i = 0; i < 40; i++)
	{
		// Raw MMR inside naive [800, 1000] but outside compensated [720, 920] (Effective 1005+);
		// a window that forgets depthStep*(s-k) would wrongly treat these as in-target.
		decoys.push(await uploadDeck(uploaders[i % uploaders.length], s, 925 + (i % 15), 0));
	}
	const inBand = [];
	for (let i = 0; i < 24; i++)
	{
		inBand.push(await uploadDeck(uploaders[i % uploaders.length], s, 724 + i * 8, 0));
	}
	const outsideHigh = [];
	for (let i = 0; i < 10; i++)
	{
		// Raw 930 -> Effective 1010 (just above upper bound 1000).
		outsideHigh.push(await uploadDeck(uploaders[i % uploaders.length], s, 930, 0));
	}

	const params = {
		maxSession: String(s),
		minSession: String(s),
		perSession: '10',
		targetRating: '900',
		battleIndex: '0',
		mmrSpread: '100',
		depthStepPerBand: '40',
	};

	const res = await get(opponentsQuery(params));
	assert.strictEqual(res.status, 200, JSON.stringify(res.body));
	assert.strictEqual(res.body.decks.length, 10, 'returns only requested minSession..maxSession band');

	const ids = bandIds(res.body, s);
	const ratings = bandRatings(res.body, s);
	assert.strictEqual(ids.length, 10);
	for (const id of ids)
	{
		assert.ok(inBand.includes(id), 'every returned deck comes from the in-band set, got deckId ' + id);
	}
	for (const r of ratings)
	{
		assert.ok(r >= 720 && r <= 920, 'raw rating ' + r + ' inside compensated [720, 920]');
	}
	assert.ok(!ids.some((id) => decoys.includes(id) || outsideHigh.includes(id)));

	// Repeated draws sample broadly across the interval instead of pinning the same 10 rows.
	const seen = new Set(ids);
	for (let round = 0; round < 4; round++)
	{
		const again = await get(opponentsQuery(params));
		assert.strictEqual(again.status, 200);
		for (const id of bandIds(again.body, s)) seen.add(id);
	}
	assert.ok(seen.size >= 15, 'interval sampling covers the wider pool (distinct seen=' + seen.size + ')');
});

test('thin interval fills from nearest outside candidates so band never starves', async () =>
{
	const s = 8;
	// k=1, s=8 with step=0 -> raw uploader_mmr window [target-80, target+80] = [920, 1080].
	const inBandIds = [];
	for (const mmr of [950, 1000, 1050])
	{
		inBandIds.push(await uploadDeck(uploaders[0], s, mmr, 0));
	}
	const outIds = [];
	for (const mmr of [1110, 1130, 1150, 1170, 1190])
	{
		outIds.push(await uploadDeck(uploaders[1], s, mmr, 0));
	}

	const res = await get(opponentsQuery({
		maxSession: String(s),
		minSession: String(s),
		perSession: '6',
		targetRating: '1000',
		battleIndex: '1',
		mmrSpread: '80',
		depthStepPerBand: '0',
	}));
	assert.strictEqual(res.status, 200);
	assert.strictEqual(res.body.decks.length, 6);
	assert.deepStrictEqual(bandRatings(res.body, s).sort((a, b) => a - b),
		[950, 1000, 1050, 1110, 1130, 1150],
		'3 in-band decks plus the 3 nearest out-of-band decks fill the quota');
});

test('maturity tiers stay outer priority, flag/self/pool_eligible stay excluded, flaggedDeckIds returned', async () =>
{
	const s = 9;
	// k=9, s=9 -> no band offset. target=1000, spread=80 -> [920, 1080].
	const selfDeck = await uploadDeck(viewer, s, 1000, 0);
	const softInA = await uploadDeck(uploaders[2], s, 970, 1);
	const softInB = await uploadDeck(uploaders[3], s, 1030, 2);
	const softOut = [];
	for (const mmr of [1120, 1125, 1130, 1135, 1140])
	{
		softOut.push(await uploadDeck(uploaders[4], s, mmr, 1));
	}
	const restIn = [];
	for (const mmr of [925, 940, 1010, 1060, 1075])
	{
		restIn.push(await uploadDeck(uploaders[5], s, mmr, 500));
	}
	const restOut = [];
	for (const mmr of [1150, 1200, 1250])
	{
		restOut.push(await uploadDeck(uploaders[5], s, mmr, 500));
	}
	const flaggedIn = await uploadDeck(uploaders[6], s, 1000, 1);
	db.prepare('UPDATE decks SET flag = 1 WHERE deck_id = ?').run(flaggedIn);
	const ineligible = await uploadDeck(uploaders[7], s, 1000, 1, { poolEligible: false });
	// Default uploader username does not start with test_, so force pool_eligible=0 to prove the gate.
	db.prepare('UPDATE decks SET pool_eligible = 0 WHERE deck_id = ?').run(ineligible);

	const res = await get(opponentsQuery({
		maxSession: String(s),
		minSession: String(s),
		perSession: '8',
		targetRating: '1000',
		battleIndex: '9',
		mmrSpread: '80',
		depthStepPerBand: '40',
	}));
	assert.strictEqual(res.status, 200);
	const ids = bandIds(res.body, s);
	assert.strictEqual(ids.length, 8);
	assert.ok(!ids.includes(selfDeck), 'own decks excluded by default');
	assert.ok(!ids.includes(flaggedIn), 'flagged decks excluded');
	assert.ok(!ids.includes(ineligible), 'pool_eligible=0 decks excluded');
	assert.ok(res.body.flaggedDeckIds.includes(flaggedIn), 'flaggedDeckIds still reports flagged ids in range');

	const softIds = [softInA, softInB, ...softOut];
	for (const id of softIds)
	{
		assert.ok(ids.includes(id), 'all soft-maturity decks preferred over 500-game rest tier (missing ' + id + ')');
	}
	// The single slot left from the rest tier comes from its in-window candidates (randomly sampled
	// among them), never from its out-of-window candidates while in-window supply remains.
	assert.ok(restIn.some((id) => ids.includes(id)), 'rest-tier filler comes from in-window rest decks');
	assert.ok(!restOut.some((id) => ids.includes(id)), 'out-of-window rest decks are not used while in-window rest decks exist');
});

test('invalid targetRating falls back to legacy serving instead of 400', async () =>
{
	const s = 11;
	for (let i = 0; i < 5; i++)
	{
		await uploadDeck(uploaders[8], s, 500, 0);
	}
	const res = await get(opponentsQuery({
		maxSession: String(s),
		perSession: '3',
		targetRating: 'not-a-number',
	}));
	assert.strictEqual(res.status, 200, 'bad targetRating must not 400 (outbox drops runs on 4xx)');
	assert.strictEqual(bandIds(res.body, s).length, 3, 'legacy band serving still serves stocked band');
});

test('fill distance is measured on band-compensated EffectiveRating, not raw MMR', async () =>
{
	// s=4, k=1, step=40 -> rawOffset = 40*(4-1) = 120. target=1000, spread=60 -> mid=880, window [820, 940].
	// Raw 800 -> Effective 920 (|eff - target| = 80); raw 990 -> Effective 1110 (|eff - target| = 110).
	// Sorting raw MMR by distance to target=1000 would wrongly prefer 990 (dist 10) over 800 (dist 200).
	const s = 4;
	for (const mmr of [850, 900]) // 2 in-band decks, need 2 more from outside
	{
		await uploadDeck(uploaders[9], s, mmr, 0);
	}
	for (const mmr of [990, 800, 760, 1050])
	{
		await uploadDeck(uploaders[10], s, mmr, 0);
	}

	const res = await get(opponentsQuery({
		maxSession: String(s),
		minSession: String(s),
		perSession: '4',
		targetRating: '1000',
		battleIndex: '1',
		mmrSpread: '60',
		depthStepPerBand: '40',
	}));
	assert.strictEqual(res.status, 200);
	assert.deepStrictEqual(bandRatings(res.body, s).sort((a, b) => a - b),
		[800, 850, 900, 990],
		'nearest fill compares EffectiveRating distance via mid = target - depthStep*(s-k)');
});
