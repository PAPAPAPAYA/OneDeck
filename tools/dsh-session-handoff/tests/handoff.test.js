// Status: active
// Evidence: tools/dsh-session-handoff/index.js; tools/dsh-session-handoff/lib/handoff.js
// Note: Unit tests for start_work_session tool and work-session guard hooks.

import assert from 'node:assert/strict'
import fs from 'node:fs'
import os from 'node:os'
import path from 'node:path'
import test from 'node:test'
import { apply, inject, name } from '../index.js'
import {
	buildHandoffPrompt,
	createWorkSessionResolver,
	findMissingCompanionTests,
	findSuspiciousWritableEntry,
	findWritableOverlaps,
	parseHandoffFromEvents,
	pathsOverlap,
} from '../lib/handoff.js'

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

let nextWorkSessionId = 0
function makeWorkSession(promptText, id) {
	const sessionId = id || `sess-work-${++nextWorkSessionId}`
	return {
		header: { id: sessionId, cwd: 'D:/Unity Projects/OneDeck' },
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
	assert.doesNotMatch(text, /ONE upfront combined claim/)
	assert.doesNotMatch(text, /SaveOpenScenes/)
	assert.doesNotMatch(text, /timeoutSeconds: 600/)
	assert.doesNotMatch(tool.description, /acquires its own combined claim/)
	assert.match(tool.parameters.properties.allow_writable_overlap.description, /PlanIndex\.md/)
	assert.deepEqual(tool.parameters.required, ['title', 'brief'])
	assert.equal(tool.parameters.additionalProperties, false)
	assert.match(text, /timeoutSeconds: 120/)
	assert.match(text, /File claims: acquire `claim_acquire/)
	assert.match(text, /`claim_release` promptly after the edit phase/)
	assert.match(text, /`claim_release` immediately/)
	assert.match(text, /Never use `park` to wait for claims/)
	assert.match(text, /never bypass via `pwsh`\/`python`/)
	assert.match(text, /EditorSceneManager\.SaveScene` on scenes with non-empty `path`/)
	assert.match(text, /preflight `run_tests` preconditions/)
	assert.match(text, /mcp__unity__load_tools\(\{ tools: \["refresh_unity", "run_tests", "get_test_job", "read_console", "manage_scene", "execute_code"\] \}\)/)
	assert.match(text, /pass raw tool names without the `mcp__unity__` prefix/)
	assert.match(text, /Never call `manage_tools` `activate` just because `list_groups` says `false`/)
	assert.match(text, /Do not call `timeline_tree` or `timeline_tasks` to mutate the planning session's task tree/)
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

test('pathsOverlap and findWritableOverlaps are path-boundary aware', () => {
	assert.equal(pathsOverlap('Assets/Scripts/A.cs', 'Assets/Scripts/B.cs', true), false)
	assert.equal(pathsOverlap('docs', 'docs/PlanIndex.md', true), true)
	assert.equal(pathsOverlap('docs\\sub\\', 'docs/sub/a.md', true), true)
	assert.equal(pathsOverlap('docs/sub', 'docs', true), true)
	assert.equal(pathsOverlap('Docs/PlanIndex.md', 'docs/planindex.md', true), true)
	assert.equal(pathsOverlap('.', 'Assets/Scripts/Foo.cs', true), true)
	assert.equal(pathsOverlap('docs', '.', true), true)
	assert.equal(pathsOverlap('Assets/Foo.cs', 'Assets/Foo.cs.meta', true), false)
	assert.equal(pathsOverlap('SettleMetaTile', 'SettleMetaTileBackShadowTests.cs', true), false)
	assert.deepEqual(
		findWritableOverlaps(['docs', 'Assets/A.cs'], ['docs/PlanIndex.md', 'Assets/B.cs'], true),
		[{ a: 'docs', b: 'docs/PlanIndex.md' }],
	)
})

test('findSuspiciousWritableEntry rejects truncated filename prefixes of siblings without false positives', () => {
	const files = new Set(['D:/w/Assets/Scripts/Editor/Tests/SettleMetaTileBackShadowTests.cs', 'D:/w/docs/a.md'].map(p => path.resolve(p)))
	const dirs = new Set(['D:/w/Assets/Scripts/Editor/Tests', 'D:/w/Assets/Scripts/Editor/Tests/ExistingDir', 'D:/w/docs'].map(p => path.resolve(p)))
	const deps = {
		existsSync: p => files.has(path.resolve(p)) || dirs.has(path.resolve(p)),
		readdirSync: p => {
			if (!dirs.has(path.resolve(p))) throw new Error('ENOENT')
			return ['SettleMetaTileBackShadowTests.cs', 'SettleMetaTileBackShadowTests.cs.meta', 'ExistingDir', 'AnotherNotes.cs', 'BrandNew.cs']
		},
	}
	assert.equal(findSuspiciousWritableEntry('D:/w/Assets/Scripts/Editor/Tests/ExistingDir', deps), null)
	assert.equal(findSuspiciousWritableEntry('D:/w/Assets/Scripts/Editor/Tests/NewCard.cs', deps), null)
	assert.equal(findSuspiciousWritableEntry('D:/w/Assets/Scripts/Editor/Tests/NewScript.py', deps), null)
	assert.equal(findSuspiciousWritableEntry('D:/w/Assets/Scripts/Editor/Tests/FreshFolder', deps), null)
	assert.equal(findSuspiciousWritableEntry('D:/w/missing-parent/SettleMetaTile', deps), null)
	const hit = findSuspiciousWritableEntry('D:/w/Assets/Scripts/Editor/Tests/SettleMetaTile', deps)
	assert.ok(hit)
	assert.equal(hit.base, 'SettleMetaTile')
	assert.deepEqual(hit.matches, ['SettleMetaTileBackShadowTests.cs', 'SettleMetaTileBackShadowTests.cs.meta'])
})

test('start_work_session execute rejects truncated writable_paths fragments before session creation', async t => {
	const tmpRoot = fs.mkdtempSync(path.join(os.tmpdir(), 'od-handoff-wpaths-'))
	t.after(() => fs.rmSync(tmpRoot, { recursive: true, force: true }))
	fs.mkdirSync(path.join(tmpRoot, 'ExistingDir'), { recursive: true })
	fs.writeFileSync(path.join(tmpRoot, 'SettleMetaTileBackShadowTests.cs'), 'class A {}', 'utf8')

	const h = makeCtx()
	apply(h.ctx)
	const tool = h.tools.get('start_work_session')
	const rejected = await tool.execute({ title: 'Truncated', brief: VALID_BRIEF, cwd: tmpRoot, writable_paths: ['SettleMetaTile'] }, makeExec())
	assert.equal(rejected.ok, false)
	assert.deepEqual(rejected.sibling_matches, ['SettleMetaTileBackShadowTests.cs'])
	assert.match(rejected.message, /SettleMetaTileBackShadowTests\.cs/)
	assert.equal(h.calls.create.length, 0)

	const ok = await tool.execute({ title: 'Valid entries', brief: VALID_BRIEF, cwd: tmpRoot, writable_paths: ['ExistingDir', 'NewCard.cs', 'tools/NewTool.py'] }, makeExec())
	assert.equal(ok.ok, true)
	assert.deepEqual(ok.writable_paths, ['ExistingDir', 'NewCard.cs', 'tools/NewTool.py'])
})

test('start_work_session refuses running work-session writable overlap unless explicitly allowed', async () => {
	const cwd = 'D:/Unity Projects/OneDeck'
	function otherWork(id, status, otherCwd, writablePaths, briefLine = 'Goal: Other task') {
		const promptText = buildHandoffPrompt('sess-plan-0', briefLine, writablePaths)
		const events = makeSessionEvents(promptText)
		return {
			id,
			status,
			session: { header: { id, cwd: otherCwd }, snapshotEvents: () => events },
		}
	}

	const other = otherWork('sess-other', 'running', cwd, ['docs/PlanIndex.md', 'Assets/Scripts/Foo.cs'], 'Goal: Parallel index edit')
	const h = makeCtx()
	h.ctx.agents.list = () => [other]
	apply(h.ctx)
	const tool = h.tools.get('start_work_session')

	const overlap = await tool.execute({ title: 'New overlap', brief: VALID_BRIEF, writable_paths: ['docs'] }, makeExec())
	assert.equal(overlap.ok, false)
	assert.equal(overlap.overlap_with.length, 1)
	assert.equal(overlap.overlap_with[0].session_id, 'sess-other')
	assert.equal(overlap.overlap_with[0].title, 'Goal: Parallel index edit')
	assert.deepEqual(overlap.overlap_with[0].overlaps, [{ existing: 'docs/PlanIndex.md', requested: 'docs' }])
	assert.match(overlap.message, /Parallel handoff dependency/)
	assert.match(overlap.message, /allow_writable_overlap/)
	assert.equal(h.calls.create.length, 0)

	// Boundary-aware: Foo.cs and Foo.cs.meta do not overlap.
	const metaOnly = await tool.execute({ title: 'Meta only', brief: VALID_BRIEF, writable_paths: ['Assets/Scripts/Foo.cs.meta'] }, makeExec())
	assert.equal(metaOnly.ok, true)
	h.calls.create.length = 0

	// Idle sessions, other-cwd sessions and non-work sessions do not block.
	const nonOverlappingPeers = [
		otherWork('sess-idle', 'idle', cwd, ['docs/PlanIndex.md']),
		otherWork('sess-other-cwd', 'running', 'D:/OtherProject', ['docs/PlanIndex.md']),
		{ id: 'sess-root-running', status: 'running', session: { header: { id: 'sess-root-running', cwd }, snapshotEvents: () => makeSessionEvents('Normal user prompt') } },
	]
	const h2 = makeCtx()
	h2.ctx.agents.list = () => nonOverlappingPeers
	apply(h2.ctx)
	const ok2 = await h2.tools.get('start_work_session').execute({ title: 'Disjoint', brief: VALID_BRIEF, writable_paths: ['docs/PlanIndex.md'] }, makeExec())
	assert.equal(ok2.ok, true)
	assert.equal(h2.calls.create.length, 1)

	// Permissive work session (writablePaths null) overlaps everything non-empty; explicit flag overrides overlap.
	const h3 = makeCtx()
	h3.ctx.agents.list = () => [otherWork('sess-perm', 'running', cwd, null)]
	apply(h3.ctx)
	const blockedByPerm = await h3.tools.get('start_work_session').execute({ title: 'Blocked', brief: VALID_BRIEF, writable_paths: ['AGENTS.md'] }, makeExec())
	assert.equal(blockedByPerm.ok, false)
	assert.equal(h3.calls.create.length, 0)
	const allowedExplicit = await h3.tools.get('start_work_session').execute({ title: 'Explicit overlap', brief: VALID_BRIEF, writable_paths: ['AGENTS.md'], allow_writable_overlap: true }, makeExec())
	assert.equal(allowedExplicit.ok, true)
	assert.equal(h3.calls.create.length, 1)
})

test('evaluateWorkSessionToolCall allows TEMP and non-source .agent_workspace drafts only when writablePaths is non-empty', async () => {
	const h = makeCtx()
	apply(h.ctx)
	const cwd = 'D:/Unity Projects/OneDeck'
	const tempFile = path.join(os.tmpdir(), 'od-probe-12345.py')

	const scoped = makeWorkSession(buildHandoffPrompt('sess-plan-1', VALID_BRIEF, ['docs/TestNote.md']))
	assert.equal((await runGuard(h.hooks, 'edit', { file_path: tempFile }, scoped)).nextCalled, true)
	assert.equal((await runGuard(h.hooks, 'write', { file_path: `${cwd}/.agent_workspace/probe.txt`, content: 'x' }, scoped)).nextCalled, true)
	assert.equal((await runGuard(h.hooks, 'write', { file_path: '.agent_workspace/sub/probe.md', content: 'x' }, scoped)).nextCalled, true)

	const badCs = await runGuard(h.hooks, 'edit', { file_path: `${cwd}/.agent_workspace/Bad.cs` }, scoped)
	assert.equal(badCs.decision.kind, 'deny')
	assert.match(badCs.decision.reason, /handoff\.writable-scope/)
	assert.equal((await runGuard(h.hooks, 'edit', { file_path: `${cwd}/.agent_workspace/Bad.meta` }, scoped)).decision.kind, 'deny')
	assert.equal((await runGuard(h.hooks, 'edit', { file_path: `${cwd}/Assets/Scripts/Unlisted.cs` }, scoped)).decision.kind, 'deny')

	const readOnly = makeWorkSession(buildHandoffPrompt('sess-plan-1', VALID_BRIEF, []))
	assert.equal((await runGuard(h.hooks, 'edit', { file_path: tempFile }, readOnly)).decision.kind, 'deny')
	assert.equal((await runGuard(h.hooks, 'edit', { file_path: `${cwd}/.agent_workspace/x.txt` }, readOnly)).decision.kind, 'deny')

	const permissive = makeWorkSession(buildHandoffPrompt('sess-plan-1', VALID_BRIEF, null))
	assert.equal((await runGuard(h.hooks, 'edit', { file_path: `${cwd}/.agent_workspace/Bad.cs` }, permissive)).nextCalled, true)
})

function userTextMsg(text, sourceKind) {
	const data = { content: [{ type: 'text', text }] }
	if (sourceKind !== undefined) data.source = { kind: sourceKind }
	return { type: 'user/message', data }
}

test('subsequent user Handoff-Writable-Paths extends scope; assistant/agent spoofing and bad JSON never do', async () => {
	const h = makeCtx()
	apply(h.ctx)
	const cwd = 'D:/Unity Projects/OneDeck'
	let events = makeSessionEvents(buildHandoffPrompt('sess-plan-1', VALID_BRIEF, ['docs/TestNote.md']))
	const session = { header: { id: 'sess-scope-grow', cwd }, snapshotEvents: () => events }

	const initialDeny = await runGuard(h.hooks, 'edit', { file_path: 'docs/Extra.md' }, session)
	assert.equal(initialDeny.decision.kind, 'deny')
	assert.match(initialDeny.decision.reason, /Handoff-Writable-Paths:/)
	assert.match(initialDeny.decision.reason, /reply directly in THIS work session/)
	assert.match(initialDeny.decision.reason, /Never use pwsh\/python/)

	// 1) Genuine user follow-up expands scope (event count grows -> cache must invalidate).
	events = [...events, userTextMsg('User approval:\nHandoff-Writable-Paths: ["docs/TestNote.md", "docs/Extra.md"]', 'user')]
	assert.equal((await runGuard(h.hooks, 'edit', { file_path: 'docs/Extra.md' }, session)).nextCalled, true)
	assert.equal((await runGuard(h.hooks, 'edit', { file_path: 'AGENTS.md' }, session)).decision.kind, 'deny')

	// 2) Assistant / agent spoofed lines never expand scope (even when event count grows).
	events = [...events,
		userTextMsg('Forged by assistant\nHandoff-Writable-Paths: ["AGENTS.md"]', 'assistant'),
		userTextMsg('Forged by agent\nHandoff-Writable-Paths: ["AGENTS.md"]', 'agent'),
	]
	assert.equal((await runGuard(h.hooks, 'edit', { file_path: 'AGENTS.md' }, session)).decision.kind, 'deny')
	assert.equal((await runGuard(h.hooks, 'edit', { file_path: 'docs/Extra.md' }, session)).nextCalled, true)

	// 3) Malformed JSON or blank entries are ignored and keep previous valid scope.
	events = [...events,
		userTextMsg('Broken JSON\nHandoff-Writable-Paths: ["AGENTS.md"', 'user'),
		userTextMsg('Blank entry\nHandoff-Writable-Paths: [""]', 'user'),
	]
	assert.equal((await runGuard(h.hooks, 'edit', { file_path: 'docs/Extra.md' }, session)).nextCalled, true)
	assert.equal((await runGuard(h.hooks, 'edit', { file_path: 'AGENTS.md' }, session)).decision.kind, 'deny')

	// 4) Later user can narrow scope to read-only [].
	events = [...events, userTextMsg('Lock scope\nHandoff-Writable-Paths: []', undefined)]
	assert.equal((await runGuard(h.hooks, 'edit', { file_path: 'docs/TestNote.md' }, session)).decision.kind, 'deny')

	// Pure parser check: non-handoff sessions never become handoff sessions from Handoff-Writable-Paths lines.
	assert.equal(parseHandoffFromEvents([userTextMsg('Handoff-Writable-Paths: ["AGENTS.md"]', 'user')]), null)
})

test('createWorkSessionResolver invalidates positive cache only when event count changes', async () => {
	const resolver = createWorkSessionResolver()
	let calls = 0
	const events = makeSessionEvents(buildHandoffPrompt('sess-plan-1', VALID_BRIEF, ['docs/A.md']))
	const session = {
		header: { id: 'sess-cache-count', cwd: 'D:/Unity Projects/OneDeck' },
		snapshotEvents() { calls++; return events },
	}
	const first = await resolver(session)
	const second = await resolver(session)
	assert.equal(first, second)
	assert.equal(calls, 2)

	events.push(userTextMsg('Handoff-Writable-Paths: ["docs/A.md", "docs/B.md"]', 'user'))
	const third = await resolver(session)
	assert.notEqual(third, first)
	assert.deepEqual(third.writablePaths, ['docs/A.md', 'docs/B.md'])
	assert.equal(calls, 3)
})

test('findMissingCompanionTests finds sibling Tests/Test companions unless covered by scope', t => {
	const tmpRoot = fs.mkdtempSync(path.join(os.tmpdir(), 'od-handoff-companion-'))
	t.after(() => fs.rmSync(tmpRoot, { recursive: true, force: true }))
	const srcDir = path.join(tmpRoot, 'Assets/Scripts/UXPrototype')
	fs.mkdirSync(srcDir, { recursive: true })
	fs.writeFileSync(path.join(srcDir, 'Foo.cs'), 'class Foo {}', 'utf8')
	fs.writeFileSync(path.join(srcDir, 'FooTests.cs'), 'class FooTests {}', 'utf8')
	fs.writeFileSync(path.join(srcDir, 'Bar.cs'), 'class Bar {}', 'utf8')
	fs.writeFileSync(path.join(srcDir, 'BarTest.cs'), 'class BarTest {}', 'utf8')

	assert.deepEqual(
		findMissingCompanionTests(['Assets/Scripts/UXPrototype/Foo.cs'], tmpRoot),
		['Assets/Scripts/UXPrototype/FooTests.cs'],
	)
	assert.deepEqual(
		findMissingCompanionTests(['Assets/Scripts/UXPrototype/Foo.cs', 'Assets/Scripts/UXPrototype/FooTests.cs'], tmpRoot),
		[],
	)
	assert.deepEqual(
		findMissingCompanionTests(['Assets/Scripts/UXPrototype/Foo.cs', 'Assets/Scripts/UXPrototype'], tmpRoot),
		[],
	)
	assert.deepEqual(findMissingCompanionTests(['Assets/Scripts/UXPrototype/Foo.cs.meta'], tmpRoot), [])
	assert.deepEqual(
		findMissingCompanionTests(['Assets/Scripts/UXPrototype/Foo.cs', 'Assets/Scripts/UXPrototype/FooTests.cs.meta'], tmpRoot),
		['Assets/Scripts/UXPrototype/FooTests.cs'],
	)
	assert.deepEqual(
		findMissingCompanionTests(['Assets/Scripts/UXPrototype/Bar.cs'], tmpRoot),
		['Assets/Scripts/UXPrototype/BarTest.cs'],
	)
})

test('findMissingCompanionTests walks Assets/Scripts/Editor/Tests and honors coverage', t => {
	const tmpRoot = fs.mkdtempSync(path.join(os.tmpdir(), 'od-handoff-companion-'))
	t.after(() => fs.rmSync(tmpRoot, { recursive: true, force: true }))
	const srcDir = path.join(tmpRoot, 'Assets/Scripts/UXPrototype')
	const testDir = path.join(tmpRoot, 'Assets/Scripts/Editor/Tests/Shop')
	fs.mkdirSync(srcDir, { recursive: true })
	fs.mkdirSync(testDir, { recursive: true })
	fs.writeFileSync(path.join(srcDir, 'PauseMenu.cs'), 'class PauseMenu {}', 'utf8')
	fs.writeFileSync(path.join(srcDir, 'ShopPanel.cs'), 'class ShopPanel {}', 'utf8')
	fs.writeFileSync(path.join(testDir, 'PauseMenuTests.cs'), 'class PauseMenuTests {}', 'utf8')
	fs.writeFileSync(path.join(testDir, 'ShopPanelTest.cs'), 'class ShopPanelTest {}', 'utf8')

	const sources = ['Assets/Scripts/UXPrototype/PauseMenu.cs', 'Assets/Scripts/UXPrototype/ShopPanel.cs']
	const expected = [
		'Assets/Scripts/Editor/Tests/Shop/PauseMenuTests.cs',
		'Assets/Scripts/Editor/Tests/Shop/ShopPanelTest.cs',
	]
	assert.deepEqual(findMissingCompanionTests(sources, tmpRoot), expected)
	assert.deepEqual(findMissingCompanionTests([...sources, 'Assets/Scripts/Editor/Tests'], tmpRoot), [])
	assert.deepEqual(findMissingCompanionTests([...sources, '.'], tmpRoot), [])
})

test('findMissingCompanionTests ignores non-source entries and fails open on missing roots', t => {
	const tmpRoot = fs.mkdtempSync(path.join(os.tmpdir(), 'od-handoff-companion-'))
	t.after(() => fs.rmSync(tmpRoot, { recursive: true, force: true }))
	fs.writeFileSync(path.join(tmpRoot, 'Foo.cs'), 'class Foo {}', 'utf8')
	fs.writeFileSync(path.join(tmpRoot, 'FooTests.cs'), 'class FooTests {}', 'utf8')
	fs.writeFileSync(path.join(tmpRoot, 'AGENTS.md'), '# agents', 'utf8')
	fs.writeFileSync(path.join(tmpRoot, 'script.py'), 'print(1)', 'utf8')
	fs.mkdirSync(path.join(tmpRoot, 'Assets/Scripts/UXPrototype'), { recursive: true })

	assert.deepEqual(findMissingCompanionTests(null, tmpRoot), [])
	assert.deepEqual(findMissingCompanionTests(undefined, tmpRoot), [])
	assert.deepEqual(findMissingCompanionTests([], tmpRoot), [])
	assert.deepEqual(
		findMissingCompanionTests(['AGENTS.md', 'script.py', 'Foo.cs.meta', 'FooTests.cs', 'FooTest.cs', 'Assets/Scripts/UXPrototype'], tmpRoot),
		[],
	)
	assert.deepEqual(findMissingCompanionTests(['Assets/Scripts/Missing/NewThing.cs'], tmpRoot), [])
})

test('findMissingCompanionTests honors injected fs deps', () => {
	const cwd = path.resolve('D:/w')
	const rootDir = path.resolve(cwd, 'Assets/Scripts/Editor/Tests')
	const shopDir = path.resolve(rootDir, 'Shop')
	const dirEntry = name => ({ name, isDirectory: () => true, isFile: () => false })
	const fileEntry = name => ({ name, isDirectory: () => false, isFile: () => true })
	const readdirSync = dir => {
		const resolved = path.resolve(dir)
		if (resolved === rootDir) return [dirEntry('Shop')]
		if (resolved === shopDir) return [fileEntry('PauseMenuTests.cs')]
		throw new Error('ENOENT')
	}
	let existsCalls = 0
	const deps = {
		existsSync: () => { existsCalls++; return false },
		readdirSync,
	}
	assert.deepEqual(
		findMissingCompanionTests(['Assets/Scripts/UXPrototype/PauseMenu.cs'], cwd, deps),
		['Assets/Scripts/Editor/Tests/Shop/PauseMenuTests.cs'],
	)
	assert.ok(existsCalls >= 1)
})

test('start_work_session execute rejects missing companion tests before session creation', async t => {
	const tmpRoot = fs.mkdtempSync(path.join(os.tmpdir(), 'od-handoff-companion-'))
	t.after(() => fs.rmSync(tmpRoot, { recursive: true, force: true }))
	fs.mkdirSync(path.join(tmpRoot, 'Assets/Scripts/UXPrototype'), { recursive: true })
	fs.mkdirSync(path.join(tmpRoot, 'Assets/Scripts/Editor/Tests'), { recursive: true })
	fs.writeFileSync(path.join(tmpRoot, 'Assets/Scripts/UXPrototype/PauseMenu.cs'), 'class PauseMenu {}', 'utf8')
	fs.writeFileSync(path.join(tmpRoot, 'Assets/Scripts/Editor/Tests/PauseMenuTests.cs'), 'class PauseMenuTests {}', 'utf8')

	const h = makeCtx()
	apply(h.ctx)
	const tool = h.tools.get('start_work_session')
	const refused = await tool.execute({
		title: 'PauseMenu WP',
		brief: VALID_BRIEF,
		cwd: tmpRoot,
		writable_paths: ['Assets/Scripts/UXPrototype/PauseMenu.cs'],
	}, makeExec())
	assert.equal(refused.ok, false)
	assert.deepEqual(refused.missing_companion_tests, ['Assets/Scripts/Editor/Tests/PauseMenuTests.cs'])
	assert.match(refused.message, /PauseMenuTests\.cs/)
	assert.match(refused.message, /allow_missing_companion_tests/)
	assert.equal(h.calls.create.length, 0)

	const fixed = await tool.execute({
		title: 'PauseMenu WP',
		brief: VALID_BRIEF,
		cwd: tmpRoot,
		writable_paths: ['Assets/Scripts/UXPrototype/PauseMenu.cs', 'Assets/Scripts/Editor/Tests/PauseMenuTests.cs'],
	}, makeExec())
	assert.equal(fixed.ok, true)
	assert.equal(h.calls.create.length, 1)
	assert.equal('missing_companion_tests' in fixed, false)

	h.calls.create.length = 0
	const bypassed = await tool.execute({
		title: 'PauseMenu comment',
		brief: VALID_BRIEF,
		cwd: tmpRoot,
		writable_paths: ['Assets/Scripts/UXPrototype/PauseMenu.cs'],
		allow_missing_companion_tests: true,
	}, makeExec())
	assert.equal(bypassed.ok, true)
	assert.equal(h.calls.create.length, 1)
	assert.deepEqual(bypassed.missing_companion_tests, ['Assets/Scripts/Editor/Tests/PauseMenuTests.cs'])
})

test('start_work_session execute allows read-only and permissive writable_paths without the companion flag', async t => {
	const tmpRoot = fs.mkdtempSync(path.join(os.tmpdir(), 'od-handoff-companion-'))
	t.after(() => fs.rmSync(tmpRoot, { recursive: true, force: true }))
	fs.mkdirSync(path.join(tmpRoot, 'Assets/Scripts/UXPrototype'), { recursive: true })
	fs.mkdirSync(path.join(tmpRoot, 'Assets/Scripts/Editor/Tests'), { recursive: true })
	fs.writeFileSync(path.join(tmpRoot, 'Assets/Scripts/UXPrototype/PauseMenu.cs'), 'class PauseMenu {}', 'utf8')
	fs.writeFileSync(path.join(tmpRoot, 'Assets/Scripts/Editor/Tests/PauseMenuTests.cs'), 'class PauseMenuTests {}', 'utf8')

	const h = makeCtx()
	apply(h.ctx)
	const tool = h.tools.get('start_work_session')
	const readOnly = await tool.execute({ title: 'Read-only', brief: VALID_BRIEF, cwd: tmpRoot, writable_paths: [] }, makeExec())
	assert.equal(readOnly.ok, true)
	const permissive = await tool.execute({ title: 'Permissive', brief: VALID_BRIEF, cwd: tmpRoot }, makeExec())
	assert.equal(permissive.ok, true)
	assert.equal(h.calls.create.length, 2)
})
