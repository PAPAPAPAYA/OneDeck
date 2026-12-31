// Status: reference
// Evidence: docs/ClaimBroker.md
// Note: Broker unit test suite: node --test tools/dsh-claim-broker/tests/broker.test.js

import test from 'node:test'
import assert from 'node:assert/strict'
import fs from 'node:fs'
import os from 'node:os'
import path from 'node:path'
import {
	ClaimBroker,
	ClaimError,
	DEFAULT_EDITOR_TOOLS,
	filesOverlap,
	findWorkspaceRoot,
	normalizeEditor,
	normalizeTask,
	normalizeWait,
	pathCovers,
	readLegacyClaims,
	resourcesOverlap,
} from '../lib/broker.js'

class FakeClock {
	constructor() {
		this.time = 1_000_000
		this.nextId = 1
		this.timers = []
	}

	now = () => this.time

	setTimer = (fn, ms) => {
		const handle = { id: this.nextId, at: this.time + Math.max(0, ms), fn, cleared: false }
		this.nextId += 1
		this.timers.push(handle)
		return handle
	}

	clearTimer = (handle) => {
		if (handle) handle.cleared = true
	}

	tick(ms) {
		this.time += ms
		for (let guard = 0; guard < 1000; guard += 1) {
			const due = this.timers
				.filter(timer => !timer.cleared && timer.at <= this.time)
				.sort((a, b) => a.at - b.at || a.id - b.id)[0]
			if (!due) break
			due.cleared = true
			due.fn()
		}
	}
}

async function settle() {
	await Promise.resolve()
	await new Promise(resolve => setImmediate(resolve))
	await Promise.resolve()
	await new Promise(resolve => setImmediate(resolve))
}

function makeHarness(t, options = {}) {
	const root = fs.mkdtempSync(path.join(os.tmpdir(), 'dsh-claim-broker-'))
	const registryDir = path.join(root, '.agent_registry')
	fs.mkdirSync(registryDir, { recursive: true })
	const clock = new FakeClock()
	const wakes = []
	const wake = options.wake ?? (async () => ({ ok: true }))
	const broker = new ClaimBroker({
		root,
		persist: false,
		lock: false,
		now: clock.now,
		setTimer: clock.setTimer,
		clearTimer: clock.clearTimer,
		wake: async info => {
			wakes.push(info)
			return wake(info)
		},
		...(options.broker ?? {}),
	})
	t.after(() => {
		try {
			broker.dispose()
		} catch {
			// Best-effort cleanup after a failed assertion.
		}
		fs.rmSync(root, { recursive: true, force: true })
	})
	return { root, registryDir, clock, wakes, broker }
}

function claim(broker, ownerSessionId, files, extra = {}) {
	return broker.acquire({ ownerSessionId, task: `${ownerSessionId} task`, files, ...extra })
}

test('path helpers and argument normalization follow the public contract', () => {
	assert.equal(pathCovers('.', 'Assets/Anything.cs'), true)
	assert.equal(pathCovers('Assets/Art', 'assets/art/hero.png'), true)
	assert.equal(pathCovers('Assets/A.cs', 'Assets/AB.cs'), false)
	assert.equal(filesOverlap(['Assets/Dir'], ['assets/dir/child.cs']), true)
	assert.equal(filesOverlap(['Assets/a.cs'], ['Assets/b.cs']), false)
	assert.equal(resourcesOverlap({ files: [], editor: ['compile'] }, { files: [], editor: ['tests'] }), true)
	assert.equal(resourcesOverlap({ files: [], editor: ['compile'] }, { files: ['a'], editor: [] }), false)
	assert.equal(normalizeTask('  fix   the thing\tnow  '), 'fix the thing now')
	assert.deepEqual(normalizeEditor([' execute_code ', 'run_tests', 'execute_code']), ['execute_code', 'run_tests'])
	assert.equal(normalizeWait(undefined), undefined)
	assert.deepEqual(normalizeWait({ mode: 'block' }), { mode: 'block', timeoutSeconds: 120 })
	assert.deepEqual(normalizeWait({ mode: 'park' }), { mode: 'park', expiresInSeconds: 1800 })
	assert.throws(() => normalizeTask(''), /CLAIM_INVALID_ARGUMENT/)
	assert.throws(() => normalizeWait({ mode: 'block', timeoutSeconds: 601 }), /CLAIM_INVALID_ARGUMENT/)
	assert.throws(() => normalizeWait({ mode: 'block', expiresInSeconds: 60 }), /CLAIM_INVALID_ARGUMENT/)
	assert.throws(() => normalizeWait({ mode: 'park', expiresInSeconds: 59 }), /CLAIM_INVALID_ARGUMENT/)
	assert.throws(() => normalizeWait({ mode: 'park', timeoutSeconds: 10 }), /CLAIM_INVALID_ARGUMENT/)
	assert.throws(() => normalizeWait({ mode: 'later' }), /CLAIM_INVALID_ARGUMENT/)
})

test('acquire is exclusive, guards writes, and release reopens the path', async (t) => {
	const { broker } = makeHarness(t)
	const target = 'Assets/Scripts/Combat.cs'
	const a = await broker.acquire({
		ownerSessionId: 'session-A',
		task: 'A edits combat',
		files: [target],
		editor: ['execute_code'],
	})
	assert.equal(a.status, 'GRANTED')
	assert.match(a.claim.claimId, /^claim-/)
	assert.deepEqual(a.claim.files, [target])
	assert.equal(a.claim.isMine, true)

	const b = await claim(broker, 'session-B', [target])
	assert.equal(b.status, 'CONFLICT')
	assert.ok(b.blockers.some(blocker => blocker.kind === 'claim' && blocker.claimId === a.claim.claimId))
	assert.equal(broker.release({ ownerSessionId: 'session-B', claimId: a.claim.claimId }).status, 'NOT_OWNER')

	assert.equal(
		broker.guardCheck({ ownerSessionId: 'session-A', toolName: 'write', args: { file_path: target } }),
		undefined,
	)
	const denied = broker.guardCheck({ ownerSessionId: 'session-B', toolName: 'write', args: { file_path: target } })
	assert.match(denied, /^\[CLAIM_CONFLICT\]/)
	assert.match(denied, /session-A/)
	assert.equal(
		broker.guardCheck({ ownerSessionId: 'session-B', toolName: 'write', args: { file_path: 'Assets/Other.cs' } }),
		undefined,
	)
	assert.match(
		broker.guardCheck({ ownerSessionId: 'session-B', toolName: 'execute_code', args: {} }),
		/CLAIM_CONFLICT/,
	)
	assert.equal(
		broker.guardCheck({ ownerSessionId: 'session-A', toolName: 'execute_code', args: {} }),
		undefined,
	)
	assert.equal(
		broker.guardCheck({ ownerSessionId: 'session-B', toolName: 'pwsh', args: { command: 'echo hi' } }),
		undefined,
	)

	assert.equal(broker.release({ ownerSessionId: 'session-A' }).status, 'RELEASED')
	assert.equal(
		broker.guardCheck({ ownerSessionId: 'session-B', toolName: 'write', args: { file_path: target } }),
		undefined,
	)
	assert.equal((await claim(broker, 'session-B', [target])).status, 'GRANTED')
	assert.equal(broker.release({ ownerSessionId: 'session-A' }).status, 'NO_CLAIM')
})

test('directory claims, backslashes, absolute paths, and case differences normalize correctly', async (t) => {
	const { broker, root } = makeHarness(t)
	const a = await claim(broker, 'A', ['Assets/Art'])
	assert.equal(a.status, 'GRANTED')
	assert.match(
		broker.guardCheck({ ownerSessionId: 'B', toolName: 'edit', args: { file_path: 'assets/ART/hero.png' } }),
		/CLAIM_CONFLICT/,
	)
	assert.equal(
		broker.guardCheck({ ownerSessionId: 'B', toolName: 'write', args: { file_path: 'Assets/Other.cs' } }),
		undefined,
	)
	const absoluteChild = path.join(root, 'Assets', 'Art', 'hero.png')
	assert.equal((await claim(broker, 'B', [absoluteChild])).status, 'CONFLICT')
	assert.equal((await claim(broker, 'B', ['Assets\\Art\\portrait.png'])).status, 'CONFLICT')
	assert.equal((await claim(broker, 'B', ['Assets'])).status, 'CONFLICT')
	assert.equal((await claim(broker, 'A', [absoluteChild])).status, 'GRANTED')
	await assert.rejects(
		() => claim(broker, 'B', ['../outside.txt']),
		err => err instanceof ClaimError && err.code === 'CLAIM_OUTSIDE_WORKSPACE',
	)
})

test('a session has one claim; free extension works but holding a claim cannot queue', async (t) => {
	const { broker } = makeHarness(t)
	const a = await claim(broker, 'A', ['Assets/a.cs'])
	assert.equal(a.status, 'GRANTED')
	const b = await claim(broker, 'B', ['Assets/b.cs'])
	assert.equal(b.status, 'GRANTED')

	const extended = await claim(broker, 'A', ['Assets/a.cs', 'Assets/c.cs'])
	assert.equal(extended.status, 'GRANTED')
	assert.equal(extended.extended, true)
	assert.equal(extended.claim.claimId, a.claim.claimId)
	assert.deepEqual(extended.claim.files, ['Assets/a.cs', 'Assets/c.cs'])

	const blocked = await broker.acquire({
		ownerSessionId: 'A',
		files: ['Assets/a.cs', 'Assets/b.cs'],
		wait: { mode: 'block', timeoutSeconds: 30 },
	})
	assert.equal(blocked.status, 'HOLDING_CLAIM')
	assert.ok(blocked.blockers.some(blocker => blocker.claimId === b.claim.claimId))
	const after = broker.list({ ownerSessionId: 'A' }).claims.find(claim => claim.claimId === a.claim.claimId)
	assert.deepEqual(after.files, ['Assets/a.cs', 'Assets/c.cs'])

	await broker.release({ ownerSessionId: 'A' })
	const pending = broker.acquire({
		ownerSessionId: 'A',
		task: 'A needs both',
		files: ['Assets/a.cs', 'Assets/b.cs'],
		wait: { mode: 'block', timeoutSeconds: 30 },
	})
	await settle()
	assert.equal(broker.list({ ownerSessionId: 'A' }).waiters[0].state, 'WAITING')
	await broker.release({ ownerSessionId: 'B' })
	const granted = await pending
	assert.equal(granted.status, 'GRANTED')
	assert.deepEqual(granted.claim.files, ['Assets/a.cs', 'Assets/b.cs'])
})

test('block waits queue FIFO, and earlier waiters keep their place', async (t) => {
	const { broker } = makeHarness(t)
	const target = 'Assets/Shared.cs'
	const a = await claim(broker, 'A', [target])
	const waitingB = broker.acquire({
		ownerSessionId: 'B',
		task: 'B waits',
		files: [target],
		wait: { mode: 'block', timeoutSeconds: 60 },
	})
	const noWaitC = await claim(broker, 'C', [target])
	assert.equal(noWaitC.status, 'CONFLICT')
	assert.ok(noWaitC.blockers.some(blocker => blocker.kind === 'waiter' && blocker.ownerSessionId === 'B'))
	const waitingC = broker.acquire({
		ownerSessionId: 'C',
		task: 'C waits',
		files: [target],
		wait: { mode: 'block', timeoutSeconds: 60 },
	})
	await settle()
	assert.deepEqual(
		broker.list().waiters.map(waiter => waiter.ownerSessionId),
		['B', 'C'],
	)

	await broker.release({ ownerSessionId: 'A' })
	const resultB = await waitingB
	assert.equal(resultB.status, 'GRANTED')
	assert.equal(resultB.claim.ownerSessionId, 'B')
	assert.equal(broker.list({ ownerSessionId: 'C' }).waiters[0].state, 'WAITING')
	assert.equal(broker.list().claims.length, 1)
	assert.equal(broker.list().claims[0].ownerSessionId, 'B')

	await broker.release({ ownerSessionId: 'B' })
	const resultC = await waitingC
	assert.equal(resultC.status, 'GRANTED')
	assert.equal(resultC.claim.ownerSessionId, 'C')
	assert.equal(broker.list().waiters.length, 0)
	assert.equal(a.claim.ownerSessionId, 'A')
})

test('block wait timeout, cancel, and abort all remove the queue entry', async (t) => {
	const { broker, clock } = makeHarness(t)
	const target = 'Assets/Wait.cs'
	await claim(broker, 'A', [target])

	const waitingB = broker.acquire({
		ownerSessionId: 'B',
		task: 'B timeout',
		files: [target],
		wait: { mode: 'block', timeoutSeconds: 5 },
	})
	await settle()
	clock.tick(4999)
	assert.equal(broker.list().waiters.length, 1)
	clock.tick(1)
	assert.equal((await waitingB).status, 'WAIT_TIMEOUT')
	assert.equal(broker.list().waiters.length, 0)

	const waitingB2 = broker.acquire({
		ownerSessionId: 'B',
		task: 'B cancel',
		files: [target],
		wait: { mode: 'block', timeoutSeconds: 30 },
	})
	await settle()
	const canceled = broker.waitCancel({ ownerSessionId: 'B' })
	assert.equal(canceled.status, 'WAIT_CANCELED')
	assert.equal((await waitingB2).status, 'WAIT_CANCELED')
	assert.equal(broker.list().waiters.length, 0)

	const controller = new AbortController()
	const waitingC = broker.acquire({
		ownerSessionId: 'C',
		task: 'C abort',
		files: [target],
		wait: { mode: 'block', timeoutSeconds: 30 },
		signal: controller.signal,
	})
	await settle()
	controller.abort()
	assert.equal((await waitingC).status, 'WAIT_CANCELED')
	assert.equal(broker.list().waiters.length, 0)

	const alreadyAborted = new AbortController()
	alreadyAborted.abort()
	const immediate = await broker.acquire({
		ownerSessionId: 'D',
		task: 'D pre-aborted',
		files: [target],
		wait: { mode: 'block', timeoutSeconds: 30 },
		signal: alreadyAborted.signal,
	})
	assert.equal(immediate.status, 'WAIT_CANCELED')
	assert.equal(broker.list().waiters.length, 0)
	await broker.release({ ownerSessionId: 'A' })
	assert.equal(broker.list().claims.length, 0)
})

test('park returns immediately, offers on release, wakes once, and requires accept', async (t) => {
	const { broker, wakes } = makeHarness(t)
	const target = 'Assets/Park.cs'
	const a = await claim(broker, 'A', [target])
	assert.equal(a.status, 'GRANTED')
	const queued = await broker.acquire({
		ownerSessionId: 'B',
		task: 'B parks',
		files: [target],
		wait: { mode: 'park', expiresInSeconds: 300 },
	})
	assert.equal(queued.status, 'QUEUED')
	assert.equal(queued.waiter.state, 'WAITING')
	assert.equal(wakes.length, 0)

	await broker.release({ ownerSessionId: 'A' })
	await settle()
	assert.equal(wakes.length, 1)
	assert.equal(wakes[0].sessionId, 'B')
	assert.equal(wakes[0].waiterId, queued.waiter.waiterId)
	assert.equal(wakes[0].reason, 'offer')
	assert.match(wakes[0].text, /claim_accept/)
	assert.match(wakes[0].text, /OFFERED/)
	assert.equal(broker.list({ ownerSessionId: 'B' }).waiters[0].state, 'OFFERED')
	assert.equal(broker.list().claims.length, 0)

	const c = await claim(broker, 'C', [target])
	assert.equal(c.status, 'CONFLICT')
	assert.ok(c.blockers.some(blocker => blocker.kind === 'waiter' && blocker.state === 'OFFERED'))
	assert.match(
		broker.guardCheck({ ownerSessionId: 'C', toolName: 'write', args: { file_path: target } }),
		/CLAIM_CONFLICT/,
	)
	assert.equal(
		broker.guardCheck({ ownerSessionId: 'B', toolName: 'write', args: { file_path: target } }),
		undefined,
	)

	const accepted = broker.accept({ ownerSessionId: 'B' })
	assert.equal(accepted.status, 'GRANTED')
	assert.equal(accepted.accepted, true)
	assert.equal(accepted.claim.ownerSessionId, 'B')
	assert.match(accepted.claim.claimId, /^claim-/)
	assert.equal(broker.list().waiters.length, 0)
	assert.equal(broker.list().claims[0].ownerSessionId, 'B')
	assert.match(
		broker.guardCheck({ ownerSessionId: 'C', toolName: 'write', args: { file_path: target } }),
		/CLAIM_CONFLICT/,
	)
	await broker.release({ ownerSessionId: 'B' })
	assert.equal((await claim(broker, 'C', [target])).status, 'GRANTED')
})

test('offer expiry and failed wake hand the resources to the next owner', async (t) => {
	const root = fs.mkdtempSync(path.join(os.tmpdir(), 'dsh-claim-broker-'))
	const registryDir = path.join(root, '.agent_registry')
	fs.mkdirSync(registryDir, { recursive: true })
	const clock = new FakeClock()
	const wakes = []
	const broker = new ClaimBroker({
		root,
		persist: false,
		lock: false,
		now: clock.now,
		setTimer: clock.setTimer,
		clearTimer: clock.clearTimer,
		wake: async info => {
			wakes.push(info)
			return info.sessionId === 'B' ? { ok: false, error: 'unknown agent' } : { ok: true }
		},
	})
	t.after(() => {
		broker.dispose()
		fs.rmSync(root, { recursive: true, force: true })
	})
	const target = 'Assets/Fallback.cs'
	await claim(broker, 'A', [target])
	const queuedB = await broker.acquire({
		ownerSessionId: 'B',
		task: 'B parks first',
		files: [target],
		wait: { mode: 'park', expiresInSeconds: 600 },
	})
	const queuedC = await broker.acquire({
		ownerSessionId: 'C',
		task: 'C parks second',
		files: [target],
		wait: { mode: 'park', expiresInSeconds: 600 },
	})
	assert.equal(queuedB.status, 'QUEUED')
	assert.equal(queuedC.status, 'QUEUED')
	await broker.release({ ownerSessionId: 'A' })
	await settle()
	await settle()
	assert.equal(wakes.length, 2)
	assert.equal(wakes[0].sessionId, 'B')
	assert.equal(wakes[1].sessionId, 'C')
	assert.equal(wakes[1].reason, 'offer')
	assert.ok(!broker.list().waiters.some(waiter => waiter.waiterId === queuedB.waiter.waiterId))
	const offeredC = broker.list().waiters.find(waiter => waiter.waiterId === queuedC.waiter.waiterId)
	assert.equal(offeredC.state, 'OFFERED')
	const accepted = broker.accept({ ownerSessionId: 'C' })
	assert.equal(accepted.status, 'GRANTED')
	assert.equal(accepted.claim.ownerSessionId, 'C')
})

test('an accepted offer expires, notifies, and frees the queue', async (t) => {
	const { broker, clock, wakes } = makeHarness(t)
	const target = 'Assets/OfferExpiry.cs'
	await claim(broker, 'A', [target])
	const queued = await broker.acquire({
		ownerSessionId: 'B',
		task: 'B lets the offer lapse',
		files: [target],
		wait: { mode: 'park', expiresInSeconds: 600 },
	})
	await broker.release({ ownerSessionId: 'A' })
	await settle()
	assert.equal(wakes.length, 1)
	assert.equal(wakes[0].reason, 'offer')
	assert.equal(broker.list().waiters[0].state, 'OFFERED')
	clock.tick(120_000)
	await settle()
	assert.equal(wakes.length, 2)
	assert.equal(wakes[1].reason, 'expired')
	assert.equal(wakes[1].waiterId, queued.waiter.waiterId)
	assert.equal(broker.list().waiters.length, 0)
	assert.equal(broker.list().claims.length, 0)
	assert.equal((await claim(broker, 'C', [target])).status, 'GRANTED')
})

test('a parked waiter that times out is removed and does not grant later', async (t) => {
	const { broker, clock, wakes } = makeHarness(t)
	const target = 'Assets/ParkTimeout.cs'
	await claim(broker, 'A', [target])
	const queued = await broker.acquire({
		ownerSessionId: 'B',
		task: 'B park expires while blocked',
		files: [target],
		wait: { mode: 'park', expiresInSeconds: 60 },
	})
	assert.equal(queued.status, 'QUEUED')
	clock.tick(59_999)
	assert.equal(broker.list().waiters.length, 1)
	clock.tick(1)
	await settle()
	assert.equal(wakes.length, 1)
	assert.equal(wakes[0].reason, 'expired')
	assert.equal(broker.list().waiters.length, 0)
	await broker.release({ ownerSessionId: 'A' })
	assert.equal(broker.list().claims.length, 0)
})

test('subagents cannot park, but they can use block waits', async (t) => {
	const { broker } = makeHarness(t)
	const target = 'Assets/Subagent.cs'
	await claim(broker, 'A', [target])
	await assert.rejects(
		() => broker.acquire({
			ownerSessionId: 'child',
			isSubagent: true,
			task: 'child park',
			files: [target],
			wait: { mode: 'park', expiresInSeconds: 120 },
		}),
		err => err instanceof ClaimError && err.code === 'CLAIM_UNSUPPORTED_PARK',
	)
	const pending = broker.acquire({
		ownerSessionId: 'child',
		isSubagent: true,
		task: 'child block',
		files: [target],
		wait: { mode: 'block', timeoutSeconds: 30 },
	})
	await settle()
	assert.equal(broker.list().waiters[0].ownerSessionId, 'child')
	broker.waitCancel({ ownerSessionId: 'child' })
	assert.equal((await pending).status, 'WAIT_CANCELED')
})

test('dropOwner releases claims and advances the waiting session; dispose cancels waiters', async (t) => {
	const { broker } = makeHarness(t)
	const target = 'Assets/Drop.cs'
	await claim(broker, 'A', [target])
	const pending = broker.acquire({
		ownerSessionId: 'B',
		task: 'B waits for A',
		files: [target],
		wait: { mode: 'block', timeoutSeconds: 30 },
	})
	await settle()
	broker.dropOwner('A')
	const granted = await pending
	assert.equal(granted.status, 'GRANTED')
	assert.equal(granted.claim.ownerSessionId, 'B')
	assert.equal(broker.list().claims[0].ownerSessionId, 'B')

	const target2 = 'Assets/Dispose.cs'
	await claim(broker, 'B', [target2])
	const pendingC = broker.acquire({
		ownerSessionId: 'C',
		task: 'C waits for dispose',
		files: [target2, target],
		wait: { mode: 'block', timeoutSeconds: 60 },
	})
	await settle()
	broker.dispose()
	assert.equal((await pendingC).status, 'WAIT_CANCELED')
	await assert.rejects(
		() => broker.acquire({ ownerSessionId: 'D', task: 'after dispose', files: ['Assets/X.cs'] }),
		err => err instanceof ClaimError && err.code === 'BROKER_DISPOSED',
	)
})

test('guard applies only to supported tools and honors audit, strict, and off modes', async (t) => {
	const auditHarness = makeHarness(t, { broker: { guardMode: 'audit', persist: true } })
	const aAudit = await claim(auditHarness.broker, 'A', ['Assets/Audit.cs'])
	assert.equal(aAudit.status, 'GRANTED')
	assert.equal(
		auditHarness.broker.guardCheck({ ownerSessionId: 'B', toolName: 'write', args: { file_path: 'Assets/Audit.cs' } }),
		undefined,
	)
	const auditText = fs.readFileSync(auditHarness.broker.auditPath, 'utf8')
	assert.match(auditText, /"type":"guard_would_deny"/)
	assert.doesNotMatch(auditText, /"type":"guard_denied"/)

	const strictHarness = makeHarness(t, { broker: { guardMode: 'strict' } })
	const strictBroker = strictHarness.broker
	assert.match(
		strictBroker.guardCheck({ ownerSessionId: 'B', toolName: 'write', args: { file_path: 'Assets/Strict.cs' } }),
		/CLAIM_REQUIRED/,
	)
	await claim(strictBroker, 'B', ['Assets/Strict.cs'])
	assert.equal(
		strictBroker.guardCheck({ ownerSessionId: 'B', toolName: 'write', args: { file_path: 'Assets/Strict.cs' } }),
		undefined,
	)
	assert.match(
		strictBroker.guardCheck({ ownerSessionId: 'B', toolName: 'edit', args: { file_path: 'Assets/Unclaimed.cs' } }),
		/CLAIM_REQUIRED/,
	)
	assert.equal(
		strictBroker.guardCheck({ ownerSessionId: 'B', toolName: 'pwsh', args: { command: 'Set-Content' } }),
		undefined,
	)

	const offHarness = makeHarness(t, { broker: { guardMode: 'off' } })
	await claim(offHarness.broker, 'A', ['Assets/Off.cs'])
	assert.equal(
		offHarness.broker.guardCheck({ ownerSessionId: 'B', toolName: 'write', args: { file_path: 'Assets/Off.cs' } }),
		undefined,
	)
})

test('apply_patch paths, configured editor tool names, and legacy markdown are handled', async (t) => {
	const { broker, registryDir, root } = makeHarness(t, { broker: { editorTools: ['my_editor'] } })
	assert.equal(DEFAULT_EDITOR_TOOLS.includes('execute_code'), true)
	await claim(broker, 'A', ['Assets/PatchA.cs'], { editor: ['my_editor'] })
	const patch = [
		'*** Begin Patch',
		'*** Update File: Assets/PatchA.cs',
		'@@',
		'- old',
		'+ new',
		'*** Add File: Assets/PatchB.cs',
		'+hello',
		'*** Delete File: Assets/PatchC.cs',
		'*** End Patch',
	].join('\n')
	assert.match(
		broker.guardCheck({ ownerSessionId: 'B', toolName: 'apply_patch', args: { input: patch } }),
		/CLAIM_CONFLICT/,
	)
	assert.equal(
		broker.guardCheck({ ownerSessionId: 'B', toolName: 'apply_patch', args: { input: '*** Begin Patch\n*** Add File: Assets/Free.cs\n+ok\n*** End Patch' } }),
		undefined,
	)
	assert.match(broker.guardCheck({ ownerSessionId: 'B', toolName: 'my_editor', args: {} }), /CLAIM_CONFLICT/)
	assert.equal(broker.guardCheck({ ownerSessionId: 'B', toolName: 'execute_code', args: {} }), undefined)

	const legacy = [
		'# Claim',
		'',
		'- time: 2026-12-19 01:00:00 +08:00',
		'- task: Legacy writer',
		'- files:',
		'\t- Assets/Legacy.cs',
		'- editor: no',
		'',
	].join('\r\n')
	fs.writeFileSync(path.join(registryDir, '20261219-010000-legacy.md'), legacy)
	const listed = broker.list({ ownerSessionId: 'B' })
	assert.ok(listed.legacyClaims.some(entry => entry.file === '20261219-010000-legacy.md' && entry.files.includes('Assets/Legacy.cs')))
	assert.equal(broker.guardCheck({ ownerSessionId: 'B', toolName: 'write', args: { file_path: 'Assets/Legacy.cs' } }), undefined)
	assert.deepEqual(readLegacyClaims(registryDir).map(entry => entry.file), ['20261219-010000-legacy.md'])
	assert.equal(findWorkspaceRoot(path.join(root, 'Assets', 'nested')), root)
})

test('state snapshots, audit, the host lock, and a fresh epoch behave as diagnostics', async (t) => {
	const root = fs.mkdtempSync(path.join(os.tmpdir(), 'dsh-claim-broker-persist-'))
	const registryDir = path.join(root, '.agent_registry')
	fs.mkdirSync(registryDir, { recursive: true })
	const clock = new FakeClock()
	const wake = async () => ({ ok: true })
	const a = new ClaimBroker({
		root,
		now: clock.now,
		setTimer: clock.setTimer,
		clearTimer: clock.clearTimer,
		wake,
		pid: process.pid,
	})
	let b
	let fresh
	t.after(() => {
		try { a.dispose() } catch {}
		try { b?.dispose() } catch {}
		try { fresh?.dispose() } catch {}
		fs.rmSync(root, { recursive: true, force: true })
	})
	assert.equal(a.active, true)
	assert.equal(fs.existsSync(a.lockPath), true)
	const granted = await claim(a, 'A', ['Assets/Persist.cs'])
	assert.equal(granted.status, 'GRANTED')
	const snapshot = JSON.parse(fs.readFileSync(a.statePath, 'utf8'))
	assert.equal(snapshot.version, 1)
	assert.equal(snapshot.epoch, a.epoch)
	assert.equal(snapshot.claims.length, 1)
	assert.deepEqual(snapshot.claims[0].files, ['Assets/Persist.cs'])
	const audit = fs.readFileSync(a.auditPath, 'utf8').trim().split('\n').map(line => JSON.parse(line))
	assert.equal(audit[0].type, 'broker_started')
	assert.ok(audit.some(entry => entry.type === 'claim_granted' && entry.ownerSessionId === 'A'))

	const otherPid = process.ppid
	b = new ClaimBroker({
		root,
		now: clock.now,
		setTimer: clock.setTimer,
		clearTimer: clock.clearTimer,
		wake,
		pid: otherPid,
	})
	assert.equal(b.active, false)
	assert.match(b.inactiveReason, /Another DSH host/)
	const inactive = await claim(b, 'B', ['Assets/Persist.cs'])
	assert.equal(inactive.status, 'BROKER_INACTIVE')

	a.dispose()
	assert.equal(fs.existsSync(a.lockPath), false)
	fresh = new ClaimBroker({
		root,
		now: clock.now,
		setTimer: clock.setTimer,
		clearTimer: clock.clearTimer,
		wake,
		pid: process.pid,
	})
	assert.equal(fresh.active, true)
	assert.notEqual(fresh.epoch, a.epoch)
	assert.equal(fresh.list({ ownerSessionId: 'C' }).claims.length, 0)
	assert.equal((await claim(fresh, 'C', ['Assets/Persist.cs'])).status, 'GRANTED')
})

function writePlayState(root, data) {
	const libraryDir = path.join(root, 'Library')
	fs.mkdirSync(libraryDir, { recursive: true })
	const filePath = path.join(libraryDir, 'onedeck-play-state.json')
	if (typeof data === 'string') {
		fs.writeFileSync(filePath, data, 'utf8')
	} else {
		fs.writeFileSync(filePath, JSON.stringify(data), 'utf8')
	}
	return filePath
}

function liveBeacon(root, clock, overrides = {}) {
	return writePlayState(root, {
		isPlaying: true,
		pid: process.pid,
		heartbeatAtMs: clock.time,
		updatedAtMs: clock.time,
		reason: 'test',
		...overrides,
	})
}

function findDeadPid() {
	for (let pid = 999999; pid > 900000; pid -= 137) {
		try {
			process.kill(pid, 0)
		} catch (err) {
			if (err && err.code === 'ESRCH') return pid
		}
	}
	throw new Error('Could not find an unused dead PID for test')
}

function readAuditEntries(root) {
	const auditPath = path.join(root, '.agent_registry', 'broker', 'audit.jsonl')
	if (!fs.existsSync(auditPath)) return []
	return fs.readFileSync(auditPath, 'utf8')
		.split(/\r?\n/)
		.filter(Boolean)
		.map(line => JSON.parse(line))
}

test('mcp__unity__ prefixed editor tools map to the global editor slot and claim conflicts', async t => {
	const { broker } = makeHarness(t, { broker: { guardMode: 'conflict' } })
	const granted = await claim(broker, 'A', [], { editor: ['execute_code'] })
	assert.equal(granted.status, 'GRANTED')

	for (const toolName of ['mcp__unity__manage_editor', 'mcp__unity__run_tests', 'mcp__unity__refresh_unity', 'mcp__unity__execute_code']) {
		const reason = broker.guardCheck({ ownerSessionId: 'B', toolName, args: { action: 'stop' } })
		assert.equal(typeof reason, 'string', `${toolName} should be blocked by editor claim`)
		assert.match(reason, /CLAIM_CONFLICT/)
	}
	// Different labels for the same global editor slot still conflict across the prefix boundary.
	const prefixedClaim = await claim(broker, 'C', [], { editor: ['manage_editor'] })
	assert.equal(prefixedClaim.status, 'CONFLICT')
	// Read-only Unity MCP tools stay outside the editor slot so inspection is never blocked by claims.
	for (const toolName of ['mcp__unity__read_console', 'mcp__unity__manage_camera', 'mcp__unity__unity_reflect', 'mcp__unity__unity_docs']) {
		assert.equal(broker.guardCheck({ ownerSessionId: 'B', toolName, args: { action: 'screenshot' } }), undefined)
	}
	// Script creation/editing MCP tools now count as editor tools too.
	for (const toolName of ['mcp__unity__create_script', 'mcp__unity__delete_script', 'mcp__unity__script_apply_edits', 'mcp__unity__apply_text_edits']) {
		assert.match(broker.guardCheck({ ownerSessionId: 'B', toolName, args: {} }), /CLAIM_CONFLICT/)
	}
})

test('manual Play lock blocks disruptive non-owner calls while allowing read-only inspection and non-script writes', t => {
	const { root, clock, broker } = makeHarness(t, { broker: { guardMode: 'conflict', persist: true } })
	liveBeacon(root, clock, { reason: 'EnteredPlayMode' })

	const deniedB = [
		['mcp__unity__manage_editor', { action: 'stop' }],
		['mcp__unity__manage_editor', { action: 'play' }],
		['mcp__unity__manage_editor', { action: 'pause' }],
		['mcp__unity__manage_editor', { action: 'deploy_package' }],
		['mcp__unity__manage_editor', { action: 'restore_package' }],
		['manage_editor', { action: 'stop' }],
		['mcp__unity__run_tests', { mode: 'EditMode' }],
		['run_tests', {}],
		['mcp__unity__refresh_unity', { compile: 'request' }],
		['refresh_unity', {}],
		['mcp__unity__execute_code', { code: 'EditorApplication.isPlaying = false;' }],
		['execute_code', { code: 'UnityEditor.EditorApplication.ExitPlaymode();' }],
		['execute_code', { code: 'EditorApplication.EnterPlaymode();' }],
		['execute_code', { code: 'AssetDatabase.Refresh();' }],
		['execute_code', { code: 'EditorSceneManager.OpenScene("Assets/Scenes/GameScene.unity");' }],
		['mcp__unity__create_script', { path: 'Assets/A.cs' }],
		['mcp__unity__delete_script', { uri: 'Assets/A.cs' }],
		['mcp__unity__script_apply_edits', { path: 'Assets' }],
		['mcp__unity__apply_text_edits', { uri: 'Assets/A.cs' }],
		['mcp__unity__manage_script', { action: 'create' }],
		['mcp__unity__manage_script', { action: 'delete' }],
		['write', { file_path: 'Assets/Scripts/Foo.cs' }],
		['edit', { file_path: 'Assets/Scripts/Foo.CS' }],
		['apply_patch', { input: '*** Begin Patch\n*** Update File: Assets/Rules.asmdef\n*** End Patch' }],
		['write', { file_path: 'Assets/Rules.ASMREF' }],
	]
	for (const [toolName, args] of deniedB) {
		const reason = broker.guardCheck({ ownerSessionId: 'B', toolName, args })
		assert.equal(typeof reason, 'string', `${toolName} ${JSON.stringify(args)} must be denied`)
		assert.match(reason, /PLAY_LOCK_ACTIVE/)
		assert.match(reason, /manual\/unowned Play Mode/)
		assert.match(reason, /unity_play_lock\(\{action:"release"\}\)/)
	}

	const status = broker.getPlayLockStatus()
	assert.equal(status.active, true)
	assert.equal(status.isPlaying, true)
	assert.equal(status.isHumanPlay, true)
	assert.equal(status.ownerSessionId, null)
	assert.equal(status.pidAlive, true)
	assert.equal(status.releasedForCurrentRun, false)
	assert.equal(status.filePresent, true)

	const allowedB = [
		['mcp__unity__read_console', { action: 'get' }],
		['mcp__unity__manage_camera', { action: 'screenshot' }],
		['mcp__unity__unity_reflect', { action: 'get_type' }],
		['mcp__unity__unity_docs', { action: 'lookup' }],
		['mcp__unity__manage_editor', { action: 'telemetry_status' }],
		['mcp__unity__execute_code', { code: 'return UnityEditor.EditorApplication.isPlaying;' }],
		['execute_code', { code: 'return System.Diagnostics.Process.GetCurrentProcess().Id;' }],
		['mcp__unity__manage_script', { action: 'read' }],
		['write', { file_path: 'docs/foo.md' }],
		['edit', { file_path: 'Assets/Prefabs/Card.prefab' }],
		['apply_patch', { input: '*** Begin Patch\n*** Update File: docs/foo.md\n*** End Patch' }],
	]
	for (const [toolName, args] of allowedB) {
		assert.equal(broker.guardCheck({ ownerSessionId: 'B', toolName, args }), undefined, `${toolName} must stay allowed`)
	}

	const deniedAudits = readAuditEntries(root).filter(entry => entry.type === 'guard_denied' && entry.reason === 'PLAY_LOCK_ACTIVE')
	assert.ok(deniedAudits.length >= deniedB.length)
})

test('Play lock blocks .cs edits for agent owner too but lets owner stop its own Play', t => {
	const { root, clock, broker } = makeHarness(t, { broker: { guardMode: 'conflict' } })
	const intent = broker.guardCheck({ ownerSessionId: 'A', toolName: 'mcp__unity__manage_editor', args: { action: 'play' } })
	assert.equal(intent, undefined)
	clock.tick(500)
	liveBeacon(root, clock)

	const status = broker.getPlayLockStatus()
	assert.equal(status.active, true)
	assert.equal(status.isHumanPlay, false)
	assert.equal(status.ownerSessionId, 'A')

	assert.equal(broker.guardCheck({ ownerSessionId: 'A', toolName: 'mcp__unity__manage_editor', args: { action: 'stop' } }), undefined)
	assert.equal(broker.guardCheck({ ownerSessionId: 'A', toolName: 'mcp__unity__run_tests', args: {} }), undefined)
	// Owner still cannot edit scripts because Auto Refresh would domain-reload its own Play session.
	const ownerWrite = broker.guardCheck({ ownerSessionId: 'A', toolName: 'write', args: { file_path: 'Assets/Scripts/Owned.cs' } })
	assert.match(ownerWrite, /PLAY_LOCK_ACTIVE/)

	const otherStop = broker.guardCheck({ ownerSessionId: 'B', toolName: 'mcp__unity__manage_editor', args: { action: 'stop' } })
	assert.match(otherStop, /PLAY_LOCK_ACTIVE/)
	assert.match(otherStop, /agent Play Mode started by session A/)

	// Dropping the owner session leaves the live Play protected (unowned) rather than open to B.
	broker.dropOwner('A')
	assert.equal(broker.getPlayLockStatus().ownerSessionId, null)
	assert.match(broker.guardCheck({ ownerSessionId: 'B', toolName: 'mcp__unity__manage_editor', args: { action: 'stop' } }), /PLAY_LOCK_ACTIVE/)
	assert.match(broker.guardCheck({ ownerSessionId: 'A', toolName: 'mcp__unity__manage_editor', args: { action: 'stop' } }), /PLAY_LOCK_ACTIVE/)
})

test('agent Play intent older than the 60s window before isPlaying becomes true is treated as manual Play', t => {
	const { root, clock, broker } = makeHarness(t, { broker: { guardMode: 'conflict' } })
	broker.guardCheck({ ownerSessionId: 'A', toolName: 'execute_code', args: { code: 'EditorApplication.isPlaying = true;' } })
	clock.tick(61_000)
	liveBeacon(root, clock)
	const status = broker.getPlayLockStatus()
	assert.equal(status.active, true)
	assert.equal(status.ownerSessionId, null)
	assert.match(broker.guardCheck({ ownerSessionId: 'A', toolName: 'manage_editor', args: { action: 'stop' } }), /PLAY_LOCK_ACTIVE/)
})

test('agent Play intent survives Edit-mode status polls and other guard checks before isPlaying becomes true', t => {
	const { root, clock, broker } = makeHarness(t, { broker: { guardMode: 'conflict' } })
	writePlayState(root, { isPlaying: false, pid: process.pid, heartbeatAtMs: clock.time, updatedAtMs: clock.time, reason: 'EnteredEditMode' })
	assert.equal(broker.getPlayLockStatus().isPlaying, false)

	const intent = broker.guardCheck({ ownerSessionId: 'A', toolName: 'mcp__unity__manage_editor', args: { action: 'play' } })
	assert.equal(intent, undefined)
	// While Unity compiles and reloads domains, beacon still reports isPlaying: false.
	clock.tick(2_000)
	const pendingStatus = broker.getPlayLockStatus()
	assert.equal(pendingStatus.isPlaying, false)
	assert.equal(pendingStatus.ownerSessionId, null)
	clock.tick(2_000)
	assert.equal(broker.guardCheck({ ownerSessionId: 'A', toolName: 'mcp__unity__read_console', args: { action: 'get' } }), undefined)
	assert.equal(broker.guardCheck({ ownerSessionId: 'B', toolName: 'read', args: { file_path: 'docs/ClaimBroker.md' } }), undefined)
	assert.equal(broker.guardCheck({ ownerSessionId: 'B', toolName: 'mcp__unity__read_console', args: { action: 'get' } }), undefined)

	clock.tick(8_000)
	liveBeacon(root, clock, { reason: 'EnteredPlayMode' })
	const status = broker.getPlayLockStatus()
	assert.equal(status.active, true)
	assert.equal(status.isHumanPlay, false)
	assert.equal(status.ownerSessionId, 'A')
	assert.equal(broker.guardCheck({ ownerSessionId: 'A', toolName: 'mcp__unity__manage_editor', args: { action: 'stop' } }), undefined)
	assert.match(broker.guardCheck({ ownerSessionId: 'B', toolName: 'mcp__unity__manage_editor', args: { action: 'stop' } }), /agent Play Mode started by session A/)

	// Consumed intent does not leak into a later human-started Play run.
	writePlayState(root, { isPlaying: false, pid: process.pid, heartbeatAtMs: clock.time, updatedAtMs: clock.time, reason: 'ExitingPlayMode' })
	assert.equal(broker.getPlayLockStatus().isPlaying, false)
	clock.tick(1_000)
	liveBeacon(root, clock, { reason: 'EnteredPlayMode' })
	assert.equal(broker.getPlayLockStatus().isHumanPlay, true)
})

test('PlayMode run_tests records Play intent; EditMode run_tests and denied play do not; dropOwner clears pending intent', async t => {
	const { root, clock, broker } = makeHarness(t, { broker: { guardMode: 'conflict' } })
	assert.equal(broker.guardCheck({ ownerSessionId: 'A', toolName: 'mcp__unity__run_tests', args: { mode: 'EditMode' } }), undefined)
	liveBeacon(root, clock)
	assert.equal(broker.getPlayLockStatus().isHumanPlay, true)

	writePlayState(root, { isPlaying: false, pid: process.pid, heartbeatAtMs: clock.time, updatedAtMs: clock.time, reason: 'ExitingPlayMode' })
	assert.equal(broker.getPlayLockStatus().isPlaying, false)
	clock.tick(1_000)
	assert.equal(broker.guardCheck({ ownerSessionId: 'A', toolName: 'mcp__unity__run_tests', args: { mode: 'PlayMode' } }), undefined)
	liveBeacon(root, clock)
	assert.equal(broker.getPlayLockStatus().ownerSessionId, 'A')
	assert.equal(broker.getPlayLockStatus().isHumanPlay, false)

	// Dropping a session before Play starts clears its pending intent too.
	writePlayState(root, { isPlaying: false, pid: process.pid, heartbeatAtMs: clock.time, updatedAtMs: clock.time, reason: 'ExitingPlayMode' })
	assert.equal(broker.getPlayLockStatus().isPlaying, false)
	clock.tick(1_000)
	broker.guardCheck({ ownerSessionId: 'B', toolName: 'mcp__unity__manage_editor', args: { action: 'play' } })
	broker.dropOwner('B')
	liveBeacon(root, clock)
	assert.equal(broker.getPlayLockStatus().ownerSessionId, null)

	// A guard-denied play call must not claim ownership of a later human Play.
	const deniedHarness = makeHarness(t, { broker: { guardMode: 'conflict' } })
	const granted = await claim(deniedHarness.broker, 'C', [], { editor: ['play'] })
	assert.equal(granted.status, 'GRANTED')
	const denied = deniedHarness.broker.guardCheck({ ownerSessionId: 'B', toolName: 'mcp__unity__manage_editor', args: { action: 'play' } })
	assert.match(denied, /CLAIM_CONFLICT/)
	liveBeacon(deniedHarness.root, deniedHarness.clock)
	assert.equal(deniedHarness.broker.getPlayLockStatus().isHumanPlay, true)
})

test('Play lock auto-releases on isPlaying false and re-arms on next Play run', t => {
	const { root, clock, broker } = makeHarness(t, { broker: { guardMode: 'conflict' } })
	liveBeacon(root, clock)
	assert.match(broker.guardCheck({ ownerSessionId: 'B', toolName: 'manage_editor', args: { action: 'stop' } }), /PLAY_LOCK_ACTIVE/)

	writePlayState(root, { isPlaying: false, pid: process.pid, heartbeatAtMs: clock.time, updatedAtMs: clock.time, reason: 'ExitingPlayMode' })
	assert.equal(broker.getPlayLockStatus().active, false)
	assert.equal(broker.guardCheck({ ownerSessionId: 'B', toolName: 'mcp__unity__manage_editor', args: { action: 'stop' } }), undefined)
	assert.equal(broker.guardCheck({ ownerSessionId: 'B', toolName: 'write', args: { file_path: 'Assets/Scripts/Foo.cs' } }), undefined)

	clock.tick(1000)
	liveBeacon(root, clock)
	assert.equal(broker.getPlayLockStatus().active, true)
	assert.match(broker.guardCheck({ ownerSessionId: 'B', toolName: 'mcp__unity__manage_editor', args: { action: 'stop' } }), /PLAY_LOCK_ACTIVE/)
})

test('Play lock fails open on dead PID, expired heartbeat, malformed JSON, or missing file', t => {
	const { root, clock, broker } = makeHarness(t, { broker: { guardMode: 'conflict' } })
	const deadPid = findDeadPid()

	liveBeacon(root, clock, { pid: deadPid })
	assert.equal(broker.getPlayLockStatus().active, false)
	assert.equal(broker.getPlayLockStatus().pidAlive, false)
	assert.equal(broker.guardCheck({ ownerSessionId: 'B', toolName: 'manage_editor', args: { action: 'stop' } }), undefined)

	liveBeacon(root, clock, { heartbeatAtMs: clock.time - 60_001 })
	assert.equal(broker.getPlayLockStatus().active, false)
	assert.ok(broker.getPlayLockStatus().heartbeatAgeMs > 60_000)
	assert.equal(broker.guardCheck({ ownerSessionId: 'B', toolName: 'run_tests', args: {} }), undefined)

	writePlayState(root, '{not valid json')
	assert.equal(broker.getPlayLockStatus().active, false)
	assert.equal(broker.getPlayLockStatus().filePresent, true)
	assert.equal(broker.guardCheck({ ownerSessionId: 'B', toolName: 'manage_editor', args: { action: 'stop' } }), undefined)

	fs.rmSync(path.join(root, 'Library', 'onedeck-play-state.json'))
	assert.equal(broker.getPlayLockStatus().filePresent, false)
	assert.equal(broker.getPlayLockStatus().isPlaying, false)
	assert.equal(broker.guardCheck({ ownerSessionId: 'B', toolName: 'manage_editor', args: { action: 'stop' } }), undefined)
})

test('unity_play_lock release overrides only current Play run and next Play re-arms', t => {
	const { root, clock, broker } = makeHarness(t, { broker: { guardMode: 'conflict', persist: true } })
	liveBeacon(root, clock)
	assert.equal(broker.getPlayLockStatus().active, true)

	const released = broker.releasePlayLock('user-request')
	assert.equal(released.releasedForCurrentRun, true)
	assert.equal(released.active, false)
	assert.equal(broker.guardCheck({ ownerSessionId: 'B', toolName: 'mcp__unity__manage_editor', args: { action: 'stop' } }), undefined)
	assert.equal(broker.guardCheck({ ownerSessionId: 'B', toolName: 'write', args: { file_path: 'Assets/Scripts/Foo.cs' } }), undefined)

	// Repeated reads during the same Play run keep the override active.
	clock.tick(3000)
	liveBeacon(root, clock)
	assert.equal(broker.getPlayLockStatus().releasedForCurrentRun, true)

	writePlayState(root, { isPlaying: false, pid: process.pid, heartbeatAtMs: clock.time, updatedAtMs: clock.time })
	assert.equal(broker.getPlayLockStatus().releasedForCurrentRun, false)
	clock.tick(500)
	liveBeacon(root, clock)
	assert.equal(broker.getPlayLockStatus().active, true)
	assert.match(broker.guardCheck({ ownerSessionId: 'B', toolName: 'mcp__unity__manage_editor', args: { action: 'stop' } }), /PLAY_LOCK_ACTIVE/)
	assert.ok(readAuditEntries(root).some(entry => entry.type === 'play_lock_force_released'))
})

test('Play lock respects audit and off guard modes', t => {
	const auditHarness = makeHarness(t, { broker: { guardMode: 'audit', persist: true } })
	liveBeacon(auditHarness.root, auditHarness.clock)
	assert.equal(auditHarness.broker.guardCheck({ ownerSessionId: 'B', toolName: 'mcp__unity__manage_editor', args: { action: 'stop' } }), undefined)
	assert.equal(auditHarness.broker.guardCheck({ ownerSessionId: 'B', toolName: 'write', args: { file_path: 'Assets/X.cs' } }), undefined)
	const wouldDeny = readAuditEntries(auditHarness.root).filter(entry => entry.type === 'guard_would_deny' && entry.reason === 'PLAY_LOCK_ACTIVE')
	assert.equal(wouldDeny.length, 2)
	assert.equal(readAuditEntries(auditHarness.root).filter(entry => entry.type === 'guard_denied' && entry.reason === 'PLAY_LOCK_ACTIVE').length, 0)

	const offHarness = makeHarness(t, { broker: { guardMode: 'off', persist: true } })
	liveBeacon(offHarness.root, offHarness.clock)
	assert.equal(offHarness.broker.guardCheck({ ownerSessionId: 'B', toolName: 'mcp__unity__manage_editor', args: { action: 'stop' } }), undefined)
	const offEvents = readAuditEntries(offHarness.root).filter(entry => entry.reason === 'PLAY_LOCK_ACTIVE')
	assert.equal(offEvents.length, 0)
})
