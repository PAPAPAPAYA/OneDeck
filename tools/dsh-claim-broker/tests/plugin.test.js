// Status: reference
// Evidence: docs/ClaimBroker.md
// Note: Plugin guard integration test suite: node --test tools/dsh-claim-broker/tests/plugin.test.js

import test from 'node:test'
import assert from 'node:assert/strict'
import fs from 'node:fs'
import os from 'node:os'
import path from 'node:path'
import * as plugin from '../index.js'

const TOOL_NAMES = [
	'claim_accept',
	'claim_acquire',
	'claim_list',
	'claim_release',
	'claim_wait_cancel',
	'unity_play_lock',
]

async function settle() {
	await Promise.resolve()
	await new Promise(resolve => setImmediate(resolve))
	await Promise.resolve()
	await new Promise(resolve => setImmediate(resolve))
}

function makeAgent(id, root, origin = 'root') {
	return {
		id,
		status: 'idle',
		session: { id, header: { cwd: root, origin } },
		followups: [],
		followup(message) {
			this.followups.push(message)
			this.status = 'running'
		},
	}
}

function makeExec(agent, name, args) {
	return { agent, name, arguments: args, signal: new AbortController().signal }
}

function makeFakeContext(root) {
	const tools = new Map()
	const guards = []
	const effects = []
	const listeners = new Map()
	const agents = new Map()
	const flushCalls = []
	let resolveAgent = async () => ({ error: { message: 'not resolved in this test' } })
	const ctx = {
		tools: {
			register(definition) {
				tools.set(definition.name, definition)
				return () => {
					if (tools.get(definition.name) === definition) tools.delete(definition.name)
				}
			},
			guard(fn) {
				guards.push(fn)
				return () => {
					const index = guards.indexOf(fn)
					if (index >= 0) guards.splice(index, 1)
				}
			},
		},
		effect(fn) {
			const cleanup = fn()
			effects.push(cleanup)
			return cleanup
		},
		on(event, handler) {
			const handlers = listeners.get(event) ?? []
			handlers.push(handler)
			listeners.set(event, handlers)
			return () => {}
		},
		agents: {
			get(id) {
				return agents.get(id)
			},
		},
		sessions: {
			async flush(session) {
				flushCalls.push(session)
				return true
			},
		},
		workingDirectory: {
			async ensure() {
				return root
			},
		},
		sessionController: {
			async resolveAgent(id) {
				return resolveAgent(id)
			},
		},
	}
	return {
		ctx,
		tools,
		guards,
		effects,
		listeners,
		agents,
		flushCalls,
		setResolveAgent(fn) {
			resolveAgent = fn
		},
		dispose() {
			for (const cleanup of effects.splice(0)) cleanup()
		},
	}
}

function makeRoot(t) {
	const root = fs.mkdtempSync(path.join(os.tmpdir(), 'dsh-claim-broker-plugin-'))
	fs.mkdirSync(path.join(root, '.agent_registry'), { recursive: true })
	t.after(() => fs.rmSync(root, { recursive: true, force: true }))
	return root
}

test('apply registers six raw tools and a guard, then park wake end-to-end through followup', async (t) => {
	const root = makeRoot(t)
	const fake = makeFakeContext(root)
	t.after(() => fake.dispose())
	plugin.apply(fake.ctx, {})

	assert.deepEqual([...fake.tools.keys()].sort(), TOOL_NAMES)
	assert.equal(fake.guards.length, 1)
	assert.equal(plugin.name, 'onedeck-claim-broker')
	assert.ok(plugin.inject.includes('tools'))
	assert.ok(plugin.inject.includes('agents'))
	assert.ok(plugin.inject.includes('sessions'))
	for (const definition of fake.tools.values()) {
		assert.equal(definition.host, 'independent')
		assert.equal(definition.parameters.type, 'object')
		assert.equal(definition.parameters.additionalProperties, false)
		assert.equal('execute' in definition.parameters, false)
		assert.equal(typeof definition.execute, 'function')
		assert.equal(typeof definition.output.render, 'function')
		assert.deepEqual(definition.output.schema, { type: 'object', additionalProperties: true })
		const rendered = definition.output.render({}, { status: 'OK', message: 'hi' })
		assert.equal(rendered[0].type, 'text')
		assert.match(rendered[0].text, /hi/)
		assert.doesNotThrow(() => JSON.stringify(definition.parameters))
	}
	const acquire = fake.tools.get('claim_acquire')
	const release = fake.tools.get('claim_release')
	const accept = fake.tools.get('claim_accept')
	const list = fake.tools.get('claim_list')
	assert.ok(acquire.parameters.properties.wait.properties.mode.enum.includes('park'))

	const a = makeAgent('A', root)
	const b = makeAgent('B', root)
	fake.agents.set('A', a)
	fake.agents.set('B', b)

	const aArgs = { task: 'A edits x', files: ['Assets/x.cs'], editor: ['execute_code'] }
	const grantedA = await acquire.execute(aArgs, makeExec(a, 'claim_acquire', aArgs))
	assert.equal(grantedA.status, 'GRANTED')

	const writeB = makeExec(b, 'write', { file_path: 'Assets/x.cs' })
	assert.match(fake.guards[0](writeB), /CLAIM_CONFLICT/)
	assert.equal(fake.guards[0](makeExec(b, 'write', { file_path: 'Assets/other.cs' })), undefined)
	const listed = await list.execute({}, makeExec(b, 'claim_list', {}))
	assert.equal(listed.status, 'OK')
	assert.equal(listed.claims.length, 1)
	assert.equal(listed.claims[0].isMine, false)

	const bArgs = { task: 'B parks', files: ['Assets/x.cs'], wait: { mode: 'park', expiresInSeconds: 300 } }
	const queued = await acquire.execute(bArgs, makeExec(b, 'claim_acquire', bArgs))
	assert.equal(queued.status, 'QUEUED')
	assert.equal(b.followups.length, 0)
	assert.equal((await release.execute({}, makeExec(a, 'claim_release', {}))).status, 'RELEASED')
	await settle()
	assert.equal(b.followups.length, 1)
	const message = b.followups[0]
	assert.equal(message.role, 'user')
	assert.equal(message.source.kind, 'claim-broker')
	assert.equal(message.source.reason, 'offer')
	assert.match(message.content[0].text, /claim_accept/)
	assert.match(message.content[0].text, /OFFERED/)
	assert.equal(typeof message.id, 'string')
	assert.ok(fake.flushCalls.includes(b.session))

	const accepted = await accept.execute({}, makeExec(b, 'claim_accept', {}))
	assert.equal(accepted.status, 'GRANTED')
	assert.equal(accepted.claim.ownerSessionId, 'B')
	const mine = await list.execute({ mineOnly: true }, makeExec(b, 'claim_list', {}))
	assert.equal(mine.claims.length, 1)
	assert.equal(mine.claims[0].isMine, true)

	const child = makeAgent('child', root, 'subagent')
	fake.agents.set('child', child)
	const childArgs = { task: 'child parks', files: ['Assets/x.cs'], wait: { mode: 'park', expiresInSeconds: 120 } }
	await assert.rejects(
		() => acquire.execute(childArgs, makeExec(child, 'claim_acquire', childArgs)),
		err => err.code === 'CLAIM_UNSUPPORTED_PARK',
	)
	assert.equal((await release.execute({}, makeExec(b, 'claim_release', {}))).status, 'RELEASED')

	fake.dispose()
	assert.equal(fake.tools.size, 0)
	assert.equal(fake.guards.length, 0)
})

test('wake fallback resolves a cold root session from sessionController', async (t) => {
	const root = makeRoot(t)
	const fake = makeFakeContext(root)
	t.after(() => fake.dispose())
	plugin.apply(fake.ctx, {})
	const acquire = fake.tools.get('claim_acquire')
	const release = fake.tools.get('claim_release')
	const accept = fake.tools.get('claim_accept')
	const a = makeAgent('A', root)
	const cold = makeAgent('cold', root)
	fake.agents.set('A', a)
	// cold is not in agents map: only sessionController.resolveAgent can supply it.
	fake.setResolveAgent(async id => (id === 'cold' ? { agent: cold } : { error: { message: 'not found' } }))
	await acquire.execute({ task: 'A owns x', files: ['Assets/cold.cs'] }, makeExec(a, 'claim_acquire', {}))
	const queued = await acquire.execute(
		{ task: 'cold parks', files: ['Assets/cold.cs'], wait: { mode: 'park', expiresInSeconds: 300 } },
		makeExec(cold, 'claim_acquire', {}),
	)
	assert.equal(queued.status, 'QUEUED')
	await release.execute({}, makeExec(a, 'claim_release', {}))
	await settle()
	assert.equal(cold.followups.length, 1)
	assert.equal(cold.followups[0].source.kind, 'claim-broker')
	assert.ok(fake.flushCalls.includes(cold.session))
	const accepted = await accept.execute({}, makeExec(cold, 'claim_accept', {}))
	assert.equal(accepted.status, 'GRANTED')
	assert.equal(accepted.claim.ownerSessionId, 'cold')
})

test('a failed wake rolls the offer back and advances to the next waiter', async (t) => {
	const root = makeRoot(t)
	const fake = makeFakeContext(root)
	t.after(() => fake.dispose())
	plugin.apply(fake.ctx, {})
	const acquire = fake.tools.get('claim_acquire')
	const release = fake.tools.get('claim_release')
	const list = fake.tools.get('claim_list')
	const h = makeAgent('H', root)
	const missing = makeAgent('E', root)
	const f = makeAgent('F', root)
	fake.agents.set('H', h)
	fake.agents.set('F', f)
	await acquire.execute({ task: 'H owns z', files: ['Assets/wake-fail.cs'] }, makeExec(h, 'claim_acquire', {}))
	const missingWait = await acquire.execute(
		{ task: 'E parks first', files: ['Assets/wake-fail.cs'], wait: { mode: 'park', expiresInSeconds: 300 } },
		makeExec(missing, 'claim_acquire', {}),
	)
	assert.equal(missingWait.status, 'QUEUED')
	const eWait = await acquire.execute(
		{ task: 'F parks second', files: ['Assets/wake-fail.cs'], wait: { mode: 'park', expiresInSeconds: 300 } },
		makeExec(f, 'claim_acquire', {}),
	)
	assert.equal(eWait.status, 'QUEUED')
	await release.execute({}, makeExec(h, 'claim_release', {}))
	await settle()
	await settle()
	// E is not registered in agents and resolveAgent returns an error, so its
	// OFFERED reservation must be dropped; F is the next waiter and gets the offer.
	assert.equal(missing.followups.length, 0)
	assert.equal(f.followups.length, 1)
	assert.equal(f.followups[0].source.kind, 'claim-broker')
	assert.equal(f.followups[0].source.reason, 'offer')
	const states = await list.execute({}, makeExec(f, 'claim_list', {}))
	assert.equal(states.waiters.length, 1)
	assert.equal(states.waiters[0].ownerSessionId, 'F')
	assert.equal(states.waiters[0].waiterId, eWait.waiter.waiterId)
	assert.equal(states.waiters[0].state, 'OFFERED')
})

test('unity_play_lock exposes status and human-gated release through tool schema and guard', async (t) => {
	const root = makeRoot(t)
	const fake = makeFakeContext(root)
	t.after(() => fake.dispose())
	plugin.apply(fake.ctx, {})

	const playLockTool = fake.tools.get('unity_play_lock')
	assert.ok(playLockTool)
	assert.equal(playLockTool.parameters.type, 'object')
	assert.equal(playLockTool.parameters.additionalProperties, false)
	assert.deepEqual(playLockTool.parameters.required, ['action'])
	assert.deepEqual(playLockTool.parameters.properties.action.enum, ['status', 'release'])
	assert.match(playLockTool.description, /Only call release when the human user explicitly asks/)

	const a = makeAgent('A', root)
	const b = makeAgent('B', root)
	fake.agents.set('A', a)
	fake.agents.set('B', b)

	const initial = await playLockTool.execute({ action: 'status' }, makeExec(a, 'unity_play_lock', { action: 'status' }))
	assert.equal(initial.active, false)
	assert.equal(initial.filePresent, false)

	// Write a live manual Play beacon using the real wall clock because plugin brokers use Date.now.
	fs.mkdirSync(path.join(root, 'Library'), { recursive: true })
	fs.writeFileSync(path.join(root, 'Library', 'onedeck-play-state.json'), JSON.stringify({
		isPlaying: true,
		pid: process.pid,
		heartbeatAtMs: Date.now(),
		updatedAtMs: Date.now(),
		reason: 'EnteredPlayMode',
	}), 'utf8')

	const active = await playLockTool.execute({ action: 'status' }, makeExec(b, 'unity_play_lock', { action: 'status' }))
	assert.equal(active.active, true)
	assert.equal(active.isHumanPlay, true)
	assert.match(fake.guards[0](makeExec(b, 'mcp__unity__manage_editor', { action: 'stop' })), /PLAY_LOCK_ACTIVE/)
	// unity_play_lock itself is never intercepted by the claim guard.
	assert.equal(fake.guards[0](makeExec(b, 'unity_play_lock', { action: 'release' })), undefined)

	const released = await playLockTool.execute({ action: 'release' }, makeExec(b, 'unity_play_lock', { action: 'release' }))
	assert.equal(released.releasedForCurrentRun, true)
	assert.equal(released.active, false)
	assert.equal(fake.guards[0](makeExec(b, 'mcp__unity__manage_editor', { action: 'stop' })), undefined)

	const auditText = fs.readFileSync(path.join(root, '.agent_registry', 'broker', 'audit.jsonl'), 'utf8')
	assert.match(auditText, /play_lock_force_released/)
})
