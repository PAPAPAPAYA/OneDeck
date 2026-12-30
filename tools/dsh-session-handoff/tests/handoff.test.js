// Status: active
// Evidence: tools/dsh-session-handoff/index.js; tools/dsh-session-handoff/lib/handoff.js
// Note: Unit tests for start_work_session tool and work-session guard hooks.

import assert from 'node:assert/strict'
import test from 'node:test'
import { apply, inject, name } from '../index.js'

function makeCtx() {
	const tools = new Map()
	const hooks = new Map()
	const disposers = []
	const calls = { create: [], select: [], rename: [], prompt: [] }
	const agentModel = { provider: 'kimi', model: 'k3.2-flash', reasoningEffort: 'medium' }
	let throwOnSelectEffort = false
	const fakeAgent = {
		model: {
			current: () => ({ ...agentModel }),
			select: (sel) => {
				if (throwOnSelectEffort && sel.reasoningEffort) throw new Error('unsupported effort')
				calls.select.push(sel)
			},
		},
	}
	const ctx = {
		tools: {
			register(def) {
				tools.set(def.name, def)
				return () => tools.delete(def.name)
			},
		},
		sessionController: {
			create: async (req) => {
				calls.create.push(req)
				return { sessionId: 'sess-new-1' }
			},
			resolveAgent: async (id) => ({ agent: fakeAgent, sessionId: id }),
			rename: async (req) => {
				calls.rename.push(req)
				return { title: req.title, seq: 1 }
			},
			prompt: async (req, signal) => {
				calls.prompt.push({ req, signal })
				return { accepted: true }
			},
		},
		agents: { get: () => fakeAgent },
		on(event, handler) {
			hooks.set(event, handler)
			return () => hooks.delete(event)
		},
		effect(fn) {
			const cleanup = fn()
			disposers.push(cleanup)
			return cleanup
		},
	}
	return {
		ctx,
		calls,
		tools,
		hooks,
		disposers,
		setThrowOnSelectEffort(v) { throwOnSelectEffort = v },
	}
}

const VALID_BRIEF = [
	'Goal: Add the `start_work_session` smoke test doc.',
	'Scope: Edit only `docs/TestNote.md` (one new paragraph). Do not touch code files.',
	'Constraints: Keep CRLF and UTF-8; do not run Play Mode tests.',
	'Acceptance criteria: File contains the new paragraph and passes markdown review.',
	'Verification: Run `git diff --check` and confirm the diff touches only `docs/TestNote.md`.',
].join('\n')

function makeExec(origin = 'root', session) {
	return {
		agent: {
			id: 'sess-plan-1',
			session: session || { header: { cwd: 'D:/Unity Projects/OneDeck', origin } },
		},
		signal: new AbortController().signal,
	}
}

function makeSessionEvents(text) {
	return [
		{ type: 'session/header', seq: 0, data: { cwd: 'D:/Unity Projects/OneDeck' } },
		{
			type: 'user/message',
			seq: 1,
			data: {
				source: { kind: 'user', rpcId: 'r-1' },
				content: [{ type: 'text', text }],
			},
		},
		{ type: 'user/message', seq: 2, data: { source: { kind: 'instructions' }, content: [{ type: 'text', text: '# AGENTS.md' }] } },
	]
}

function makeWorkSession(promptText) {
	return {
		header: { id: 'sess-work-1', cwd: 'D:/Unity Projects/OneDeck' },
		snapshotEvents: () => makeSessionEvents(promptText),
	}
}

async function runGuard(hooks, toolName, args, session) {
	const handler = hooks.get('tools/pre-execute')
	let nextCalled = false
	const decision = await handler(
		{ name: toolName, arguments: args, agent: { id: session.header?.id || 's', session } },
		async () => { nextCalled = true; return { kind: 'allow' } },
	)
	return { decision, nextCalled }
}

test('exports plugin name and services', () => {
	assert.equal(name, 'work-session-handoff')
	assert.deepEqual(inject, ['tools', 'sessionController', 'agents'])
})

test('registers tool, guard hook, and disposes both cleanly', () => {
	const h = makeCtx()
	apply(h.ctx)
	assert.equal(h.tools.has('start_work_session'), true)
	assert.equal(h.hooks.has('tools/pre-execute'), true)
	for (const d of h.disposers) d()
	assert.equal(h.tools.has('start_work_session'), false)
	assert.equal(h.hooks.has('tools/pre-execute'), false)
})

test('happy path without writable_paths preserves permissive prompt and normal work behavior', async () => {
	const h = makeCtx()
	apply(h.ctx)
	const tool = h.tools.get('start_work_session')
	const out = await tool.execute({ title: 'Doc smoke test', brief: VALID_BRIEF, reasoning_effort: 'high' }, makeExec())
	assert.equal(out.ok, true)
	assert.equal(out.writable_paths, null)
	const text = h.calls.prompt[0].req.content[0].text
	assert.match(text, /\[Work session handoff — spawned by planning session sess-plan-1\]/)
	assert.doesNotMatch(text, /Handoff-Writable-Paths:/)
	assert.match(text, /ONE claim_acquire \(task <= 120 chars, wait: \{mode: "block", timeoutSeconds: 600\}\)/)
	assert.match(text, /plus every Unity `editor` label you will need/)
	assert.match(text, /claim_release once/)
	assert.match(text, /Git rules in this brief take precedence/)
	assert.match(text, /obey that strictly and leave changes uncommitted/)
	assert.match(text, /unknown tool` right after compilation/)
	assert.match(text, /retry the exact same tool call on the next step instead of switching to `pwsh`/)
	assert.deepEqual(h.calls.select, [{ provider: 'kimi', model: 'k3.2-flash', reasoningEffort: 'high' }])
})

test('rejects short briefs, subagent callers, overlong titles and bad writable_paths without creating sessions', async () => {
	const h = makeCtx()
	apply(h.ctx)
	const tool = h.tools.get('start_work_session')
	assert.equal((await tool.execute({ title: 'Lazy', brief: 'continue above' }, makeExec())).ok, false)
	assert.equal((await tool.execute({ title: 'Sub', brief: VALID_BRIEF }, makeExec('subagent'))).ok, false)
	assert.equal((await tool.execute({ title: 'x'.repeat(121), brief: VALID_BRIEF }, makeExec())).ok, false)
	const badScope = await tool.execute({ title: 'Scope escape', brief: VALID_BRIEF, writable_paths: ['../../outside'] }, makeExec())
	assert.equal(badScope.ok, false)
	assert.match(badScope.message, /outside/)
	const nonArray = await tool.execute({ title: 'Bad type', brief: VALID_BRIEF, writable_paths: 'docs' }, makeExec())
	assert.equal(nonArray.ok, false)
	assert.equal(h.calls.create.length, 0)
})

test('falls back cleanly when reasoning effort is unsupported by model', async () => {
	const h = makeCtx()
	h.setThrowOnSelectEffort(true)
	apply(h.ctx)
	const tool = h.tools.get('start_work_session')
	const out = await tool.execute({ title: 'Effort fallback', brief: VALID_BRIEF, reasoning_effort: 'ultra' }, makeExec())
	assert.equal(out.ok, true)
	assert.deepEqual(out.model, { provider: 'kimi', model: 'k3.2-flash' })
	assert.match(out.message, /using model default effort/)
})

test('guard denies delegation tools in work sessions but allows them in normal root sessions', async () => {
	const h = makeCtx()
	apply(h.ctx)
	const workSession = makeWorkSession(`[Work session handoff — spawned by planning session sess-plan-1]\n\n${VALID_BRIEF}`)

	const nested = await runGuard(h.hooks, 'start_work_session', { title: 'Nested', brief: VALID_BRIEF }, workSession)
	assert.equal(nested.nextCalled, false)
	assert.equal(nested.decision.kind, 'deny')
	assert.match(nested.decision.reason, /handoff\.no-delegation/)

	for (const subTool of ['subagent', 'subagent_fork', 'glm_executor']) {
		const r = await runGuard(h.hooks, subTool, { prompt: 'do stuff' }, workSession)
		assert.equal(r.decision.kind, 'deny', `${subTool} must be denied in work sessions`)
	}

	const allowedEdit = await runGuard(h.hooks, 'edit', { file_path: 'docs/Other.md' }, workSession)
	assert.equal(allowedEdit.nextCalled, true)
	assert.equal(allowedEdit.decision.kind, 'allow')

	const rootSession = { header: { id: 'sess-root', cwd: 'D:/Unity Projects/OneDeck' }, snapshotEvents: () => makeSessionEvents('User normal prompt') }
	const rootSub = await runGuard(h.hooks, 'subagent', { prompt: 'explore' }, rootSession)
	assert.equal(rootSub.nextCalled, true)

	// Belt-and-suspenders: start_work_session execute also refuses a work-session caller.
	const directNested = await h.tools.get('start_work_session').execute({ title: 'Nested', brief: VALID_BRIEF }, makeExec('root', workSession))
	assert.equal(directNested.ok, false)
})

test('writable_paths restricts write/edit/apply_patch/create_script targets to allowed prefixes', async () => {
	const h = makeCtx()
	apply(h.ctx)
	const tool = h.tools.get('start_work_session')
	const out = await tool.execute({
		title: 'Scoped doc edit',
		brief: VALID_BRIEF,
		writable_paths: ['docs/TestNote.md', 'docs/subdir/'],
	}, makeExec())
	assert.equal(out.ok, true)
	assert.deepEqual(out.writable_paths, ['docs/TestNote.md', 'docs/subdir'])
	const promptText = h.calls.prompt[0].req.content[0].text
	assert.match(promptText, /Handoff-Writable-Paths: \["docs\/TestNote\.md","docs\/subdir"\]/)

	const workSession = makeWorkSession(promptText)
	assert.equal((await runGuard(h.hooks, 'edit', { file_path: 'docs/TestNote.md' }, workSession)).nextCalled, true)
	assert.equal((await runGuard(h.hooks, 'write', { file_path: 'docs/subdir/new.md', content: 'x' }, workSession)).nextCalled, true)

	const badEdit = await runGuard(h.hooks, 'edit', { file_path: 'AGENTS.md' }, workSession)
	assert.equal(badEdit.nextCalled, false)
	assert.equal(badEdit.decision.kind, 'deny')
	assert.match(badEdit.decision.reason, /handoff\.writable-scope/)
	assert.match(badEdit.decision.reason, /AGENTS\.md/)

	const badPatch = await runGuard(h.hooks, 'apply_patch', {
		input: '*** Begin Patch\n*** Update File: docs/TestNote.md\n@@\n-a\n+b\n*** Add File: tools/evil.py\n+x\n*** End Patch\n',
	}, workSession)
	assert.equal(badPatch.decision.kind, 'deny')
	assert.match(badPatch.decision.reason, /tools\/evil\.py/)

	const goodPatch = await runGuard(h.hooks, 'apply_patch', {
		input: '*** Begin Patch\n*** Update File: docs/TestNote.md\n@@\n-a\n+b\n*** End Patch\n',
	}, workSession)
	assert.equal(goodPatch.nextCalled, true)

	// pwsh and read tools are not write-target checked (cooperative boundary).
	assert.equal((await runGuard(h.hooks, 'pwsh', { command: 'git status' }, workSession)).nextCalled, true)
	assert.equal((await runGuard(h.hooks, 'read', { file_path: 'AGENTS.md' }, workSession)).nextCalled, true)
})

test('writable_paths [] enforces read-only work sessions and resolver survives restarted session objects', async () => {
	const h = makeCtx()
	apply(h.ctx)
	const tool = h.tools.get('start_work_session')
	const out = await tool.execute({ title: 'Read-only audit', brief: VALID_BRIEF, writable_paths: [] }, makeExec())
	assert.equal(out.ok, true)
	const promptText = h.calls.prompt[0].req.content[0].text
	const freshSession = {
		header: { id: 'sess-restarted', cwd: 'D:/Unity Projects/OneDeck' },
		readEvents: async () => makeSessionEvents(promptText),
	}
	const writeTry = await runGuard(h.hooks, 'write', { file_path: 'docs/TestNote.md', content: 'hi' }, freshSession)
	assert.equal(writeTry.decision.kind, 'deny')
	assert.match(writeTry.decision.reason, /read-only/)
	assert.equal((await runGuard(h.hooks, 'grep', { pattern: 'handoff' }, freshSession)).nextCalled, true)
})

test('pre-execute guard fails open on resolver exceptions', async () => {
	const h = makeCtx()
	apply(h.ctx)
	const brokenSession = {
		header: { id: 'sess-broken', cwd: 'D:/Unity Projects/OneDeck' },
		snapshotEvents() { throw new Error('boom') },
		readEvents: async () => { throw new Error('boom') },
	}
	const r = await runGuard(h.hooks, 'subagent', { prompt: 'x' }, brokenSession)
	assert.equal(r.nextCalled, true)
})
