// Status: active
// Evidence: tools/dsh-preflight-guard/lib/rules.js; docs/EvidenceFirst.md
// Note: Preflight guard unit tests: node --test tools/dsh-preflight-guard/tests/preflight.test.js

import test from 'node:test'
import assert from 'node:assert/strict'
import fs from 'node:fs'
import os from 'node:os'
import path from 'node:path'
import { createEvaluator } from '../lib/rules.js'
import { apply, inject, name } from '../index.js'

function makeWorkspace() {
	const root = fs.mkdtempSync(path.join(os.tmpdir(), 'preflight-ws-'))
	fs.writeFileSync(path.join(root, 'AGENTS.md'), '# test\n', 'utf8')
	fs.mkdirSync(path.join(root, 'Assets', 'Scripts', 'Effects', 'StatusEffect'), { recursive: true })
	fs.mkdirSync(path.join(root, 'docs'), { recursive: true })
	fs.mkdirSync(path.join(root, 'tools', 'outputs'), { recursive: true })
	fs.mkdirSync(path.join(root, 'Library'), { recursive: true })
	fs.writeFileSync(path.join(root, 'Assets', 'Scripts', 'Effects', 'StatusEffect', 'StatusEffectGiverEffect.cs'), 'class X {}\n')
	fs.writeFileSync(path.join(root, 'Assets', 'Scripts', 'Effects', 'HPAlterEffect.cs'), 'class Y {}\n')
	fs.writeFileSync(path.join(root, 'docs', 'EvidenceFirst.md'), '# Evidence\n')
	fs.writeFileSync(path.join(root, 'tools', 'outputs', 'post_loop_reports.js'), '// ok\n')
	return root
}

function makeEvaluator(overrides = {}) {
	const root = makeWorkspace()
	const config = { workspaceRoot: root, ...(overrides.config || {}) }
	return { root, evaluate: createEvaluator({ config, readBrokerState: overrides.readBrokerState }) }
}

function runPwsh(command, extra = {}) {
	const { root, evaluate } = makeEvaluator()
	return evaluate({
		toolName: 'pwsh',
		args: { command },
		cwd: root,
		sessionId: 'session-self',
		...extra,
	})
}

test('plugin metadata and lifecycle register and dispose guard cleanly', () => {
	assert.equal(name, 'onedeck-preflight-guard')
	assert.deepEqual(inject, ['tools'])
	let guardHandler = null
	let disposed = false
	let effectCleanup = null
	const ctx = {
		effect(fn) {
			effectCleanup = fn()
		},
		tools: {
			guard(fn) {
				guardHandler = fn
				return () => { disposed = true }
			},
		},
	}
	apply(ctx, {})
	assert.equal(typeof guardHandler, 'function')
	const reason = guardHandler({ name: 'pwsh', arguments: { command: "python - <<'PY'\nprint(1)\nPY" } })
	assert.equal(typeof reason, 'string')
	assert.match(reason, /preflight-guard/i)
	effectCleanup()
	assert.equal(disposed, true)
	assert.equal(guardHandler({ name: 'pwsh', arguments: { command: "python - <<'PY'\nPY" } }), undefined)
})

test('plugin guard fails open on evaluator exceptions', () => {
	let guardHandler = null
	const ctx = {
		effect(fn) { fn() },
		tools: { guard(fn) { guardHandler = fn; return () => {} } },
	}
	apply(ctx, {})
	// Circular Proxy throwing on property access triggers catch inside guard
	const evilArgs = new Proxy({}, { get() { throw new Error('boom') } })
	// Guard catches even if argument getters throw? arguments read happens inside evaluate try block in index.js
	assert.equal(guardHandler({ name: 'compress', arguments: evilArgs, agent: { id: 's1', session: { header: { cwd: 'D:\\Unity Projects\\OneDeck' } } } }), undefined)
})

test('pwsh bash heredocs blocked, valid here-strings and comments allowed', () => {
	assert.equal(runPwsh("python - <<'PY'\nprint(1)\nPY")?.ruleId, 'pwsh.bash-heredoc')
	assert.equal(runPwsh('node - <<JS\nconsole.log(1)\nJS')?.ruleId, 'pwsh.bash-heredoc')

	// Legitimate PowerShell here-string piped into python containing bash-like text inside payload
	const okHereString = "@'\nimport sys\nprint('<<not heredoc>>')\n# Stop-Process Unity\ns = \"python - <<'PY'\"\n'@ | python -X utf8 -"
	assert.equal(runPwsh(okHereString), null)
	assert.equal(runPwsh('# note: do not use << heredocs here\nGet-ChildItem -Path Assets'), null)
	assert.equal(runPwsh('Write-Host "a << b"'), null)
})

test('pwsh foreach pipe blocked while assignment, subexpression and ForEach-Object allowed', () => {
	const bad = runPwsh('foreach ($f in Get-ChildItem .) {\n  $f.Name\n} | Sort-Object')?.ruleId
	assert.equal(bad, 'pwsh.foreach-pipe')
	assert.equal(runPwsh('foreach ($f in Get-ChildItem .) { Write-Output $f } | ForEach-Object { $_ }')?.ruleId, 'pwsh.foreach-pipe')

	assert.equal(runPwsh('$out = foreach ($f in Get-ChildItem .) { $f.Name }; $out | Sort-Object'), null)
	assert.equal(runPwsh('$(foreach ($f in Get-ChildItem .) { $f.Name }) | Sort-Object'), null)
	assert.equal(runPwsh('Get-ChildItem . | ForEach-Object { $_.Name } | Sort-Object'), null)
	assert.equal(runPwsh('foreach ($f in Get-ChildItem .) { Write-Host $f }'), null)
})

test('pwsh backslash-quote inside python -c double quotes blocked, valid escaping allowed', () => {
	assert.equal(runPwsh('python -c "print(\\"hello\\")"')?.ruleId, 'pwsh.backslash-quote-in-double-quotes')
	assert.equal(runPwsh('node -e "const o = {\\"a\\":1}; console.log(o)"')?.ruleId, 'pwsh.backslash-quote-in-double-quotes')

	// Single-quoted PowerShell string containing JSON is valid
	assert.equal(runPwsh("python -c 'import json; print(json.dumps({\"a\": 1}))'"), null)
	// Backtick escape inside PowerShell double quotes is valid
	assert.equal(runPwsh('python -c "print(`"hi`")"'), null)
	// Trailing Windows directory backslash alone at end of quoted path is NOT flagged as python quoting error
	assert.equal(runPwsh('Get-ChildItem "D:\\Unity Projects\\OneDeck\\"'), null)
})

test('pwsh -Filter comma list and command-too-long blocked', () => {
	assert.equal(runPwsh('Get-ChildItem -Path . -Filter "*.ps1,*.py" -Recurse')?.ruleId, 'pwsh.filter-comma-array')
	assert.equal(runPwsh('Get-ChildItem -Path . -Include *.ps1,*.py -Recurse -File'), null)
	assert.equal(runPwsh('Get-ChildItem -Path . -Filter *.ps1 | Where-Object { $_.Extension -in ".ps1",".py" }'), null)

	const huge = 'Write-Output "' + 'x'.repeat(30500) + '"'
	assert.equal(runPwsh(huge)?.ruleId, 'pwsh.command-too-long')
})

test('Unity process kill rules respect broker claims and fail open without broker state', () => {
	const stateNoOwnEditor = {
		claims: [
			{ claimId: 'c1', ownerSessionId: 'session-other-1', task: 'editing', files: ['Assets/Scripts/Managers/CombatManager.cs'], editor: [] },
		],
	}
	const { root, evaluate } = makeEvaluator({ readBrokerState: () => stateNoOwnEditor })
	const opts = { cwd: root, sessionId: 'session-self' }

	// Foreign Assets claim present + no own editor claim -> blocked
	const r1 = evaluate({ toolName: 'pwsh', args: { command: 'Stop-Process -Name Unity -Force' }, ...opts })
	assert.equal(r1?.ruleId, 'unity.kill-foreign-claims')
	const r2 = evaluate({ toolName: 'pwsh', args: { command: 'taskkill /F /IM Unity.exe' }, ...opts })
	assert.equal(r2?.ruleId, 'unity.kill-foreign-claims')

	// Only unrelated foreign doc claim, no editor claim of own -> kill-without-editor-claim
	const stateDocsOnly = { claims: [{ claimId: 'c2', ownerSessionId: 'session-other-2', task: 'docs', files: ['docs/foo.md'], editor: [] }] }
	const { evaluate: ev2 } = makeEvaluator({ readBrokerState: () => stateDocsOnly })
	assert.equal(ev2({ toolName: 'pwsh', args: { command: 'Get-Process Unity | Stop-Process -Force' }, ...opts })?.ruleId, 'unity.kill-without-editor-claim')

	// Own editor claim + foreign Assets claim -> still blocked
	const stateMixed = {
		claims: [
			{ claimId: 'mine', ownerSessionId: 'session-self', task: 'restart', files: [], editor: ['restart'] },
			{ claimId: 'other', ownerSessionId: 'session-other-3', task: 'code', files: ['Assets/Scripts/Effects'], editor: [] },
		],
	}
	const { evaluate: ev3 } = makeEvaluator({ readBrokerState: () => stateMixed })
	assert.equal(ev3({ toolName: 'pwsh', args: { command: 'Stop-Process -Name Unity -Force' }, ...opts })?.ruleId, 'unity.kill-foreign-claims')

	// Own editor claim and no foreign claims -> allowed
	const stateOwnOnly = {
		claims: [{ claimId: 'mine', ownerSessionId: 'session-self', task: 'restart', files: ['Assets'], editor: ['restart'] }],
	}
	const { evaluate: ev4 } = makeEvaluator({ readBrokerState: () => stateOwnOnly })
	assert.equal(ev4({ toolName: 'pwsh', args: { command: 'Stop-Process -Name Unity -Force' }, ...opts }), null)

	// Broker state absent -> fail open
	const { evaluate: ev5 } = makeEvaluator({ readBrokerState: () => null })
	assert.equal(ev5({ toolName: 'pwsh', args: { command: 'Stop-Process -Name Unity -Force' }, ...opts }), null)

	// Read-only Get-Process is never blocked
	assert.equal(ev5({ toolName: 'pwsh', args: { command: 'Get-Process Unity -ErrorAction SilentlyContinue | Select-Object Id,Responding' }, ...opts }), null)
})

test('Unity batch rules: Temp logFile, array quote loss, direct ampersand blocked', () => {
	assert.equal(runPwsh('& "C:\\Program Files\\Unity\\Editor\\Unity.exe" -batchmode -nographics -quit -projectPath "D:\\Unity Projects\\OneDeck"')?.ruleId, 'unity.batch-direct-ampersand')
	assert.equal(runPwsh('Start-Process -FilePath $unity -ArgumentList @("-batchmode", "-projectPath", "D:\\Unity Projects\\OneDeck") -Wait')?.ruleId, 'unity.arglist-array-loses-quotes')
	assert.equal(runPwsh('Start-Process -FilePath $unity -ArgumentList @("-batchmode", "-projectPath", \'D:\\Unity Projects\\OneDeck\')')?.ruleId, 'unity.arglist-array-loses-quotes')
	assert.equal(runPwsh('Start-Process -FilePath "C:\\Program Files\\Unity\\Unity.exe" -ArgumentList "-batchmode -logFile D:\\Unity Projects\\OneDeck\\Temp\\scan.log"')?.ruleId, 'unity.logfile-in-temp')

	const goodBatch = '$argStr = \'-batchmode -nographics -quit -projectPath "D:\\Unity Projects\\OneDeck" -logFile "D:\\Unity Projects\\OneDeck\\Logs\\batch.log"\'; $p = Start-Process -FilePath $unity -ArgumentList $argStr -Wait -PassThru; $p.ExitCode'
	assert.equal(runPwsh(goodBatch), null)
	// Reading Temp logs is not blocked
	assert.equal(runPwsh('Get-Content -Path "$env:TEMP\\Unity\\Editor\\Editor.log" -Tail 50'), null)
})

test('hand-rolled MCP HTTP helpers blocked in pwsh and file writes, deletion allowed', () => {
	// Executing a known legacy helper name is blocked by name; arbitrary scripts that post to :8080/mcp are blocked by content
	const { root, evaluate } = makeEvaluator()
	const rHttp = evaluate({
		toolName: 'pwsh',
		args: { command: 'python -c "import requests; requests.post(\'http://127.0.0.1:8080/mcp\', json={})"' },
		cwd: root,
	})
	assert.equal(rHttp?.ruleId, 'mcp.hand-rolled-http')

	assert.equal(evaluate({ toolName: 'pwsh', args: { command: 'python Library/mcp_call.py --run' }, cwd: root })?.ruleId, 'mcp.helper-script-exec')
	assert.equal(evaluate({ toolName: 'pwsh', args: { command: 'python -c "import unity_ops; unity_ops.call()"' }, cwd: root })?.ruleId, 'mcp.helper-script-exec')

	// Cleanup deleting those files must be ALLOWED (we ourselves deleted them!)
	assert.equal(runPwsh('Remove-Item -LiteralPath "Library/mcp_call.py","Library/unity_ops.py","Library/dsh_unity_mcp.py" -Force'), null)

	const writeHttp = evaluate({
		toolName: 'write',
		args: { file_path: '.agent_workspace/run_scan.py', content: 'import requests\nrequests.post("http://127.0.0.1:8080/mcp", json={})\n' },
		cwd: root,
	})
	assert.equal(writeHttp?.ruleId, 'mcp.hand-rolled-script-file')

	const writeBoot = evaluate({
		toolName: 'write',
		args: { file_path: 'Assets/TempOneDeckMcpHttpStart.cs', content: 'class X {}' },
		cwd: root,
	})
	assert.equal(writeBoot?.ruleId, 'mcp.temp-bootstrap-file')
	assert.equal(evaluate({ toolName: 'write', args: { file_path: 'Assets/Scripts/Editor/BootProbe.cs', content: 'class Y {}' }, cwd: root }), null)
})

test('scratch scripts in Library or repo root blocked, .agent_workspace allowed', () => {
	const { root, evaluate } = makeEvaluator()
	assert.equal(evaluate({ toolName: 'write', args: { file_path: 'Library/probe_run.py', content: 'print(1)' }, cwd: root })?.ruleId, 'fs.scratch-in-library')
	assert.equal(evaluate({ toolName: 'write', args: { file_path: path.join(root, 'Library', 'x.ps1'), content: 'echo 1' }, cwd: root })?.ruleId, 'fs.scratch-in-library')
	assert.equal(evaluate({ toolName: 'write', args: { file_path: 'temp_script.py', content: 'print(1)' }, cwd: root })?.ruleId, 'fs.scratch-at-repo-root')
	assert.equal(evaluate({ toolName: 'write', args: { file_path: '.agent_workspace/probe_run.py', content: 'print(1)' }, cwd: root }), null)
	assert.equal(evaluate({ toolName: 'write', args: { file_path: 'Library/FtueImplContracts.md', content: '# ok' }, cwd: root }), null)
})

test('compress rules catch stale placeholders, headerless text, and summary too long', () => {
	const { root, evaluate } = makeEvaluator()
	const cw = (content, extra = {}) => evaluate({ toolName: 'compress', args: { content, ...extra }, cwd: root })

	assert.equal(cw('[stale compress — summary archived in block(s) b15; restore with decompress({ blockId: "b15" })]')?.ruleId, 'compress.stale-placeholder')
	assert.equal(cw('Here is my summary of what happened without any range refs at all. '.repeat(10))?.ruleId, 'compress.no-range-headers')
	assert.equal(cw('m00150–m00220 topic\nm00151–m00221 note\n[stale compress — summary archived in block(s) b15; restore with decompress({ blockId: "b15" })]')?.ruleId, 'compress.stale-line-in-batch')

	const longSummary = 'x'.repeat(20050)
	assert.equal(cw(`m00150–m00220 topic\n${longSummary}`)?.ruleId, 'compress.summary-too-long')
	// bili's compress schema only exposes `content`; an unverified extra arg must never bypass the hard 20000-char cap
	const tooLongWithArg = cw(`m00150–m00220 topic\n${longSummary}`, { summaryMaxChars: 30000 })
	assert.equal(tooLongWithArg?.ruleId, 'compress.summary-too-long')
	assert.doesNotMatch(tooLongWithArg.reason, /pass top-level numeric/)
	assert.doesNotMatch(tooLongWithArg.reason, /"summaryMaxChars":/)

	// Reversed range bounds and self-declared already-folded ranges must be caught before bili
	assert.equal(cw('m00190–m00185 reversed\n- short summary bullet')?.ruleId, 'compress.reversed-range')
	assert.equal(cw('m00028–m00157 Recon read\n- Recon read results (already distilled into b1–b4 summaries and important notes)')?.ruleId, 'compress.already-folded-refs')
	assert.equal(cw('[Compressed — stale pair retired to a recall pointer; summary archived in block(s) b3]')?.ruleId, 'compress.stale-placeholder')

	// Normal valid line-form, literal double-escaped newline, and top-level bounds flat form pass
	// (line-form summaries must stay >= compressMinSummaryChars=50, so this positive payload carries enough detail)
	assert.equal(cw('m00150–m00220 topic\n- bullet one with enough detail\n- bullet two with the decision rationale recorded'), null)
	assert.equal(cw('m00150\\u2013m00220 topic\\n- summary with literal backslash-n'), null)
	assert.equal(cw('', { startId: 'm00150', endId: 'm00220', summary: 'short single summary' }), null)
	assert.equal(cw([{ startId: 'm00150', endId: 'm00220', summary: 'ok summary' }]), null)
})

test('compress.summary-too-short enforces bili minSummaryLength for single and multi-block batches', () => {
	const { root, evaluate } = makeEvaluator()
	const cw = (content) => evaluate({ toolName: 'compress', args: { content }, cwd: root })

	// Single block below the 50-char floor -> blocked
	const singleShort = cw('m00100–m00110 Auth fix\n- fixed token refresh bug')
	assert.equal(singleShort?.ruleId, 'compress.summary-too-short')
	assert.match(singleShort.reason, /at least 50 chars/)

	// Multi-block batch whose summaries total below the floor -> blocked even though each block parsed fine
	const batchShort = cw('m00100–m00110 topic one\n- bullet a\nm00120–m00130 topic two\n- bullet b')
	assert.equal(batchShort?.ruleId, 'compress.summary-too-short')
	assert.match(batchShort.reason, /combined/)

	// Exactly at the floor passes (bili rejects only summary.length < minSummaryLength)
	assert.equal(cw(`m00100–m00110 topic\n${'y'.repeat(50)}`), null)

	// Every block individually short but combined >= floor passes
	assert.equal(cw(`m00100–m00110 topic one\n${'a'.repeat(30)}\nm00120–m00130 topic two\n${'b'.repeat(30)}`), null)
})

test('compress.summary-too-short honors compressMinSummaryChars config', () => {
	// 0 disables the floor entirely
	const evZero = makeEvaluator({ config: { compressMinSummaryChars: 0 } })
	assert.equal(evZero.evaluate({ toolName: 'compress', args: { content: 'm00100–m00110 topic\n- tiny' }, cwd: evZero.root }), null)

	// Custom threshold applies
	const evTen = makeEvaluator({ config: { compressMinSummaryChars: 10 } })
	assert.equal(evTen.evaluate({ toolName: 'compress', args: { content: 'm00100–m00110 topic\n- tiny' }, cwd: evTen.root })?.ruleId, 'compress.summary-too-short')
	assert.equal(evTen.evaluate({ toolName: 'compress', args: { content: `m00100–m00110 topic\n${'z'.repeat(10)}` }, cwd: evTen.root }), null)

	// Invalid config values fall back to the default 50
	const evBad = makeEvaluator({ config: { compressMinSummaryChars: 'nonsense' } })
	assert.equal(evBad.evaluate({ toolName: 'compress', args: { content: 'm00100–m00110 topic\n- tiny' }, cwd: evBad.root })?.ruleId, 'compress.summary-too-short')
})

test('OPEN-1 regression: same-line-only summary payloads stay blocked by compress.no-valid-entries', () => {
	const { root, evaluate } = makeEvaluator()
	const cw = (content) => evaluate({ toolName: 'compress', args: { content }, cwd: root })

	// bili 0.1.219 parseLineEntry reads a block summary ONLY from lines after the first newline; text after the
	// refs on the header line is topic only, so these payloads have no summary at all and bili rejects them too.
	assert.equal(cw('m00010–m00030 Topic: summary on the same line')?.ruleId, 'compress.no-valid-entries')
	assert.equal(cw('m00010–m00030 Topic')?.ruleId, 'compress.no-valid-entries')
	assert.equal(cw('b3 inline text only')?.ruleId, 'compress.no-valid-entries')

	// Next-line summaries keep passing.
	assert.equal(cw('m00010–m00030 Topic\n- real summary bullets that carry the folded detail forward'), null)
})

test('path hints block only ENOENT and offer real matching paths', () => {
	const { root, evaluate } = makeEvaluator()
	const missing = evaluate({ toolName: 'read', args: { file_path: 'Assets/Scripts/Effects/StatusEffectGiver.cs' }, cwd: root })
	assert.equal(missing?.ruleId, 'path.not-found')
	assert.match(missing.reason, /StatusEffectGiverEffect\.cs/)

	// Real existing path (relative and absolute) passes
	assert.equal(evaluate({ toolName: 'read', args: { file_path: 'docs/EvidenceFirst.md' }, cwd: root }), null)
	assert.equal(evaluate({ toolName: 'read', args: { file_path: path.join(root, 'docs', 'EvidenceFirst.md') }, cwd: root }), null)
	// grep without path or with existing dir passes; missing dir blocked
	assert.equal(evaluate({ toolName: 'grep', args: { pattern: 'x' }, cwd: root }), null)
	assert.equal(evaluate({ toolName: 'grep', args: { pattern: 'x', path: 'Assets/Scripts/Effects' }, cwd: root }), null)
	assert.equal(evaluate({ toolName: 'grep', args: { pattern: 'x', path: 'Assets/NonExistentFolder' }, cwd: root })?.ruleId, 'path.not-found')
	// glob pattern nonexistent path is NOT read/edit/grep — untouched
	assert.equal(evaluate({ toolName: 'glob', args: { pattern: 'Assets/**/NonExistent.cs' }, cwd: root }), null)
})

test('execute_code API preflight blocks verified hallucinations and dangerous calls', () => {
	const { root, evaluate } = makeEvaluator()
	const ec = (code, extra = {}) => evaluate({ toolName: 'mcp__unity__execute_code', args: { code, ...extra }, cwd: root })

	assert.equal(ec('return UnityEditor.InternalEditorUtility.isApplicationActive;')?.ruleId, 'unity.api-preflight')
	assert.equal(ec('return UnityEditorInternal.InternalEditorUtility.isApplicationActive;'), null)
	assert.equal(ec('return UnityEngine.AssetDatabase.isUpdating;')?.ruleId, 'unity.api-preflight')
	assert.equal(ec('return EditorApplication.isUpdating || AssetDatabase.IsAssetImportWorkerProcess();'), null)
	assert.equal(ec('return AssetDatabase.isAssetImportWorkerProcess;')?.ruleId, 'unity.api-preflight')
	assert.equal(ec('var t = typeof(GameEventListener); return t.Name;')?.ruleId, 'unity.game-event-listener-namespace')
	assert.equal(ec('var t = typeof(DefaultNamespace.GameEventListener); return t.Name;'), null)
	assert.equal(ec('using DefaultNamespace;\nvar t = typeof(GameEventListener); return t.Name;'), null)
	assert.equal(ec('EditorApplication.Exit(0);')?.ruleId, 'unity.execute-code-exit')
	assert.equal(ec('AssetDatabase.DeleteAsset("Assets/Temp.prefab");')?.ruleId, 'unity.safety-checks-block')
	assert.equal(ec('AssetDatabase.DeleteAsset("Assets/Temp.prefab"); return "ok";', { safety_checks: false }), null)
	assert.equal(ec('AssetDatabase.MoveAssetToTrash("Assets/Temp.prefab"); return "ok";'), null)
})

test('claim_acquire local checks mirror broker bounds', () => {
	const { root, evaluate } = makeEvaluator()
	const acq = (args) => evaluate({ toolName: 'claim_acquire', args, cwd: root })
	assert.equal(acq({ task: 'x'.repeat(121), files: ['Assets'] })?.ruleId, 'claim.invalid-task')
	assert.equal(acq({ task: 'valid task', files: new Array(65).fill('Assets/a') })?.ruleId, 'claim.too-many-files')
	assert.equal(acq({ task: 'valid task', files: ['Assets'], editor: ['unity'] }), null)
	assert.equal(acq({ files: ['Assets'] }), null)
})

test('disabled rule families and master switch allow calls', () => {
	const { root } = makeWorkspace()
	const evOff = createEvaluator({ config: { workspaceRoot: root, enabled: false } })
	assert.equal(evOff({ toolName: 'compress', args: { content: '' }, cwd: root }), null)
	const evRuleOff = createEvaluator({ config: { workspaceRoot: root, rules: { compress: false } } })
	assert.equal(evRuleOff({ toolName: 'compress', args: { content: '' }, cwd: root }), null)
})

test('sourceRewrite blocks PowerShell and inline Python .cs rewrites but allows edit/apply_patch and non-cs targets', () => {
	const { root, evaluate } = makeEvaluator()
	const run = (command) => evaluate({ toolName: 'pwsh', args: { command }, cwd: root, sessionId: 's-rewrite' })
	assert.equal(run('Set-Content -Path Assets/Scripts/Foo.cs -Value $code')?.ruleId, 'fs.script-cs-rewrite')
	assert.equal(run("Out-File -FilePath 'Assets/Scripts/Foo.cs'")?.ruleId, 'fs.script-cs-rewrite')
	assert.equal(run("python -c \"from pathlib import Path; Path('Assets/Scripts/Foo.cs').write_text('class A {}')\"")?.ruleId, 'fs.script-cs-rewrite')
	const heredoc = "@'\nfrom pathlib import Path\nPath('Assets/Scripts/Foo.cs').write_text('class A {}')\n'@ | python -X utf8 -"
	assert.equal(run(heredoc)?.ruleId, 'fs.script-cs-rewrite')

	assert.equal(run('Get-Content Assets/Scripts/Foo.cs | Set-Content .agent_workspace/out.txt'), null)
	assert.equal(run('Get-Content Assets/Scripts/Foo.cs'), null)
	const csPath = path.join(root, 'Assets', 'Scripts', 'Effects', 'HPAlterEffect.cs')
	assert.equal(evaluate({ toolName: 'edit', args: { file_path: csPath, old_string: 'class Y', new_string: 'class Y2' }, cwd: root }), null)
})

test('sourceRewrite expands same-command $var .cs assignments into write sinks without prefix collisions', () => {
	const { root, evaluate } = makeEvaluator()
	const run = (command) => evaluate({ toolName: 'pwsh', args: { command }, cwd: root, sessionId: 's-rewrite-vars' })

	assert.equal(run(`$p = "Assets/Scripts/Card/Foo.cs"; (Get-Content $p -Raw) -replace 'a','b' | Set-Content -Path $p -NoNewline`)?.ruleId, 'fs.script-cs-rewrite')
	assert.equal(run(`$csPath = 'Assets/Scripts/Bar.cs'\n[System.IO.File]::WriteAllText($csPath, $content)`)?.ruleId, 'fs.script-cs-rewrite')
	assert.equal(run('${p} = "Assets/Scripts/Baz.cs"; $t | Out-File ${p}')?.ruleId, 'fs.script-cs-rewrite')
	assert.equal(run('$p = Assets/Scripts/Raw.cs; $v | Add-Content $p')?.ruleId, 'fs.script-cs-rewrite')
	assert.equal(run('$p = "Assets/Scripts/Old.cs"; $p = "Assets/Scripts/New.cs"; Set-Content $p $t')?.ruleId, 'fs.script-cs-rewrite')
	assert.equal(run('$p = "Assets/Scripts/Old.cs"; $p = "notes.txt"; Set-Content $p $t'), null)

	assert.equal(run('$p = "Assets/Scripts/Foo.cs"; $path = "notes.txt"; Set-Content $path $t'), null)
	assert.equal(run('$p = "Assets/Scripts/Foo.cs"; Get-Content $p | Set-Content "$env:TEMP\\out.txt"'), null)
	assert.equal(run('$p = "Assets/Scripts/Foo.cs"; Get-Content $p | Select-String Foo'), null)
	assert.equal(run('$p = "Assets/Scripts/Foo.cs"; git diff -- $p'), null)
})

test('searchHygiene blocks Select-String -Recurse (invalid parameter) and allows grep tool and piped searches', () => {
	const { root, evaluate } = makeEvaluator()
	const run = (command) => evaluate({ toolName: 'pwsh', args: { command }, cwd: root })
	assert.equal(run('Select-String -Path Assets -Pattern Foo -Recurse')?.ruleId, 'pwsh.select-string-recurse')
	assert.equal(run('Select-String -Recurse -Path Assets -Pattern Foo')?.ruleId, 'pwsh.select-string-recurse')
	assert.equal(run('Get-ChildItem -Path Assets -Recurse -Filter *.cs | Select-String -Pattern Foo'), null)
	assert.equal(run("Select-String -Path Assets/Scripts/Foo.cs -Pattern 'Recurse'"), null)
	assert.equal(evaluate({ toolName: 'grep', args: { pattern: 'Foo', path: root }, cwd: root }), null)
})

test('unityTestGuards requires scene save before run_tests and re-save after each run', () => {
	const { root, evaluate } = makeEvaluator()
	const sid = 's-tests-1'
	const call = (toolName, args = {}) => evaluate({ toolName, args, cwd: root, sessionId: sid })

	assert.equal(call('mcp__unity__run_tests', { mode: 'EditMode' })?.ruleId, 'unity.save-scenes-before-tests')
	assert.equal(call('mcp__unity__manage_scene', { action: 'save' }), null)
	assert.equal(call('mcp__unity__run_tests', { mode: 'EditMode' }), null)
	// Next run requires a fresh save because tests can dirty scenes.
	assert.equal(call('mcp__unity__run_tests', { mode: 'EditMode' })?.ruleId, 'unity.save-scenes-before-tests')

	// Anonymous calls fail open.
	assert.equal(evaluate({ toolName: 'mcp__unity__run_tests', args: {}, cwd: root }), null)
})

test('unityTestGuards exempts clear_stuck from preconditions and leaves state unchanged', () => {
	const { root, evaluate } = makeEvaluator()
	const sid = 's-tests-clear-stuck'
	const call = (toolName, args = {}) => evaluate({ toolName, args, cwd: root, sessionId: sid })
	const csPath = path.join(root, 'Assets', 'Scripts', 'Effects', 'HPAlterEffect.cs')

	assert.equal(call('mcp__unity__run_tests', { mode: 'EditMode' })?.ruleId, 'unity.save-scenes-before-tests')
	assert.equal(call('mcp__unity__run_tests', { mode: 'EditMode', clear_stuck: true }), null)
	assert.equal(call('mcp__unity__run_tests', { mode: 'EditMode' })?.ruleId, 'unity.save-scenes-before-tests')
	assert.equal(call('mcp__unity__run_tests', { mode: 'EditMode', clear_stuck: false })?.ruleId, 'unity.save-scenes-before-tests')

	call('mcp__unity__manage_scene', { action: 'save' })
	assert.equal(call('edit', { file_path: csPath, old_string: 'class Y', new_string: 'class Z' }), null)
	assert.equal(call('mcp__unity__run_tests', { mode: 'EditMode', clear_stuck: true }), null)
	assert.equal(call('mcp__unity__run_tests', { mode: 'EditMode' })?.ruleId, 'unity.refresh-before-tests')

	call('mcp__unity__refresh_unity', { compile: 'request', scope: 'all' })
	assert.equal(call('mcp__unity__run_tests', { mode: 'EditMode' }), null)
	assert.equal(call('mcp__unity__run_tests', { mode: 'EditMode', clear_stuck: true }), null)
	assert.equal(call('mcp__unity__run_tests', { mode: 'EditMode' })?.ruleId, 'unity.save-scenes-before-tests')

	const blocked = call('mcp__unity__run_tests', { mode: 'EditMode' })
	assert.ok(!blocked.reason.includes('unrecoverable except clear_stuck'))
	assert.ok(blocked.reason.includes('close_unity_save_modal.py'))
	assert.ok(blocked.reason.includes('SaveScene('))
	assert.ok(!blocked.reason.includes('SaveOpenScenes();'))
	assert.ok(!blocked.reason.includes('Call SaveOpenScenes'))
})

test('unityTestGuards ignores SaveOpenScenes() in execute_code but accepts SaveScene on named scenes', () => {
	const { root, evaluate } = makeEvaluator()
	const sid = 's-tests-named-scene'
	const call = (toolName, args = {}) => evaluate({ toolName, args, cwd: root, sessionId: sid })

	call('mcp__unity__execute_code', { action: 'execute', code: 'UnityEditor.SceneManagement.EditorSceneManager.SaveOpenScenes(); return "ok";' })
	assert.equal(call('mcp__unity__run_tests', { mode: 'EditMode' })?.ruleId, 'unity.save-scenes-before-tests')

	const namedSaveCode = 'for (int i = 0; i < UnityEngine.SceneManagement.SceneManager.sceneCount; i++) { var s = UnityEngine.SceneManagement.SceneManager.GetSceneAt(i); if (s.isDirty && !string.IsNullOrEmpty(s.path)) UnityEditor.SceneManagement.EditorSceneManager.SaveScene(s); } return "saved";'
	call('mcp__unity__execute_code', { action: 'execute', code: namedSaveCode })
	assert.equal(call('mcp__unity__run_tests', { mode: 'EditMode' }), null)
	assert.equal(call('mcp__unity__run_tests', { mode: 'EditMode' })?.ruleId, 'unity.save-scenes-before-tests')

	call('mcp__unity__execute_code', { action: 'execute', code: 'UnityEditor.SceneManagement.EditorSceneManager.SaveScene(UnityEngine.SceneManagement.SceneManager.GetActiveScene());' })
	assert.equal(call('mcp__unity__run_tests', { mode: 'EditMode' }), null)
})

test('unityTestGuards blocks dirty C# assemblies until refresh, ignores non-assets scope and blocked edits', () => {
	const { root, evaluate } = makeEvaluator()
	const sid = 's-tests-2'
	const call = (toolName, args = {}) => evaluate({ toolName, args, cwd: root, sessionId: sid })
	const csPath = path.join(root, 'Assets', 'Scripts', 'Effects', 'HPAlterEffect.cs')
	const missingCs = path.join(root, 'Assets', 'Scripts', 'MissingNeverCreated12345.cs')

	call('mcp__unity__manage_scene', { action: 'save' })
	assert.equal(call('edit', { file_path: csPath, old_string: 'class Y', new_string: 'class Z' }), null)
	// Even after saving scenes, uncompiled .cs edit must trigger refresh-before-tests.
	call('mcp__unity__manage_scene', { action: 'save' })
	const dirtyHit = call('mcp__unity__run_tests', { mode: 'EditMode' })
	assert.equal(dirtyHit?.ruleId, 'unity.refresh-before-tests')
	assert.match(dirtyHit.reason, /mcp__unity__refresh_unity/)

	// scope: assets does not compile scripts, so dirtyCs stays set.
	call('mcp__unity__refresh_unity', { scope: 'assets' })
	assert.equal(call('mcp__unity__run_tests', { mode: 'EditMode' })?.ruleId, 'unity.refresh-before-tests')

	call('mcp__unity__refresh_unity', { compile: 'request', mode: 'force', scope: 'all' })
	assert.equal(call('mcp__unity__run_tests', { mode: 'EditMode' }), null)

	// Blocked edits (pathHints rejects nonexistent path) must not poison dirtyCs.
	call('mcp__unity__manage_scene', { action: 'save' })
	const rejectedEdit = call('edit', { file_path: missingCs, old_string: 'a', new_string: 'b' })
	assert.equal(rejectedEdit?.ruleId, 'path.not-found')
	assert.equal(call('mcp__unity__run_tests', { mode: 'EditMode' }), null)
})

test('unityTestGuards can be disabled per rule family and tracks via execute_code save/refresh', () => {
	const { root } = makeWorkspace()
	const evOff = createEvaluator({ config: { workspaceRoot: root, rules: { unityTestGuards: false } } })
	assert.equal(evOff({ toolName: 'mcp__unity__run_tests', args: {}, cwd: root, sessionId: 's-off' }), null)

	const ev = createEvaluator({ config: { workspaceRoot: root } })
	const call = (toolName, args = {}) => ev({ toolName, args, cwd: root, sessionId: 's-code' })
	call('mcp__unity__execute_code', { action: 'execute', code: 'UnityEditor.SceneManagement.EditorSceneManager.SaveScene(UnityEngine.SceneManagement.SceneManager.GetActiveScene()); return "ok";' })
	call('mcp__unity__script_apply_edits', { name: 'HPAlterEffect', path: 'Assets/Scripts/HPAlterEffect.cs', edits: [] })
	assert.equal(call('mcp__unity__run_tests')?.ruleId, 'unity.refresh-before-tests')
	call('mcp__unity__execute_code', { action: 'execute', code: 'AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);' })
	assert.equal(call('mcp__unity__run_tests'), null)
})

test('per-call guard latency stays small on typical payloads', () => {
	const { root, evaluate } = makeEvaluator()
	const cmd = "$files = Get-ChildItem -Path Assets/Scripts -Recurse -Filter *.cs; $out = foreach ($f in $files) { $f.Name }; $out | Select-Object -First 10"
	const start = performance.now()
	for (let i = 0; i < 200; i++) evaluate({ toolName: 'pwsh', args: { command: cmd }, cwd: root })
	const elapsed = performance.now() - start
	assert.ok(elapsed / 200 < 5, `avg guard latency ${(elapsed / 200).toFixed(3)}ms must be < 5ms`)
})
