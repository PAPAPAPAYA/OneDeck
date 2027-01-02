// Status: active
// Evidence: tools/dsh-preflight-guard/tests/preflight.test.js
// Note: Preflight rule engine for compress, pwsh, Unity, MCP hygiene, path hints and Unity API preflight.

import fs from 'node:fs'
import path from 'node:path'
import {
	maskPowerShell,
	findStatementForeachPipe,
	findBackslashQuoteInNativeDoubleQuoted,
	findCommaFilterArg,
} from './powershell.js'
import { PathHintIndex, findBrokerStatePath, findWorkspaceRoot, livePathStatus } from './paths.js'

export const DEFAULT_CONFIG = Object.freeze({
	enabled: true,
	rules: Object.freeze({
		compress: true,
		pwshSyntax: true,
		unityKill: true,
		unityBatch: true,
		handRolledMcp: true,
		scratchHygiene: true,
		pathHints: true,
		unityApiPreflight: true,
		claimArgs: true,
		sourceRewrite: true,
		searchHygiene: true,
		unityTestGuards: true,
	}),
	compressMaxSummaryChars: 20000,
	compressMinSummaryChars: 50,
	pwshMaxCommandChars: 30000,
	pathHintMaxResults: 5,
	pathHintBudgetMs: 80,
	pathHintCacheTtlMs: 15000,
	workspaceRoot: null,
})

export function resolveConfig(raw = {}) {
	const src = raw && typeof raw === 'object' ? raw : {}
	const out = { ...DEFAULT_CONFIG, ...src, rules: { ...DEFAULT_CONFIG.rules } }
	if (src.rules && typeof src.rules === 'object') {
		for (const key of Object.keys(DEFAULT_CONFIG.rules)) {
			if (typeof src.rules[key] === 'boolean') out.rules[key] = src.rules[key]
		}
	}
	if (typeof out.compressMaxSummaryChars !== 'number' || !(out.compressMaxSummaryChars > 0)) {
		out.compressMaxSummaryChars = DEFAULT_CONFIG.compressMaxSummaryChars
	}
	// 0 is legal and disables the floor; non-numeric, NaN or negative values fall back to the bili-aligned 50.
	if (
		typeof out.compressMinSummaryChars !== 'number'
		|| Number.isNaN(out.compressMinSummaryChars)
		|| out.compressMinSummaryChars < 0
	) {
		out.compressMinSummaryChars = DEFAULT_CONFIG.compressMinSummaryChars
	}
	if (typeof out.pwshMaxCommandChars !== 'number' || !(out.pwshMaxCommandChars > 0)) {
		out.pwshMaxCommandChars = DEFAULT_CONFIG.pwshMaxCommandChars
	}
	return out
}

const COMPRESS_REF_PAIR_RE = /^([mb])(\d{1,7})\s*(?:[-\u2013\u2014\u2026~\u2212\uFF0D]|\.{2,3}|to)\s*([mb])(\d{1,7})\b/i
const COMPRESS_SINGLE_REF_RE = /^([mb]\d{1,7})\b/i
const LINE_FORM_STUB_RE = /^\[stale compress — summary archived(?: in block\(s\) b\d+(?:, b\d+)* ?)?(?:; restore with decompress\(\{ blockId: "b\d+" \}\))?\]$/
const STALE_RESULT_STUB_RE = /^\[Compressed — stale pair retired to a recall pointer\b/
const ALREADY_FOLDED_NOTE_RE = /\balready\s+(?:distilled|summarized|folded|compressed|archived)\s+(?:into|in)\s+(?:blocks?\s+)?b\d{1,7}\b/i

function stalePlaceholderReason(ruleKind) {
	return `compress content (${ruleKind}) contains a stale placeholder copied from folded transcript history — bili rejects it and increments its repeat/loop circuit breaker. NEVER copy '[stale compress ...]' or '[Compressed — stale pair retired ...]' into compress. Do NOT guess another ref right now: call acp_status FIRST on your next step, then send ONE compress call using ONLY refs listed in its CURRENT compressible ranges, in plain line-form:\nm00150–m00220 short topic\n<summary bullets>\nm00300–m00350 next topic\n<summary bullets>`
}

function stripFence(text) {
	const t = text.trim()
	const m = /^```[^\r\n]*\r?\n([\s\S]*?)\r?\n?```$/.exec(t)
	return m ? m[1].trim() : t
}

function stripLeadingQuoteResidue(line) {
	return line.trim().replace(/^(?:["']\s*,?\s*)+/, '')
}

function tryParseJsonArray(text) {
	const t = text.trim()
	if (!t.startsWith('[') && !t.startsWith('{')) return undefined
	try {
		return JSON.parse(t)
	} catch {
		return undefined
	}
}

function normalizeCompressEntries(content, args) {
	// Returns { entries: [{ label, summary (string|null), hasBounds (bool) }], hasAnyHeader }.
	const parsed = tryParseJsonArray(content)
	const rawEntries = []
	if (Array.isArray(parsed)) {
		for (const item of parsed) rawEntries.push(item)
	} else if (parsed && typeof parsed === 'object') {
		if (Array.isArray(parsed.content)) rawEntries.push(...parsed.content)
		else rawEntries.push(parsed)
	} else {
		const lines = content.split('\n')
		const lineEntries = []
		for (const line of lines) {
			const cleaned = stripLeadingQuoteResidue(line).replace(/["']\s*,?\s*$/, '')
			const nl = cleaned.indexOf('\n')
			const head = (nl === -1 ? cleaned : cleaned.slice(0, nl)).trim()
			if (COMPRESS_SINGLE_REF_RE.test(head)) {
				const pair = COMPRESS_REF_PAIR_RE.exec(head)
				const label = pair ? `${pair[1]}${pair[2]}–${pair[3]}${pair[4]}` : head.slice(0, 14)
				lineEntries.push({ header: cleaned, pair, body: [], label })
			} else if (lineEntries.length > 0) {
				lineEntries[lineEntries.length - 1].body.push(line)
			}
		}
		return {
			entries: lineEntries.map(e => ({
				label: e.label,
				pair: e.pair,
				summary: e.body.join('\n').trim(),
				hasBounds: true,
			})),
			hasAnyHeader: lineEntries.length > 0,
		}
	}

	const entries = []
	for (const item of rawEntries) {
		if (!item || typeof item !== 'object') {
			entries.push({ label: 'entry', summary: null, hasBounds: false })
			continue
		}
		const start = typeof item.startRef === 'string' ? item.startRef : typeof item.startId === 'string' ? item.startId : item.messageId
		const end = typeof item.endRef === 'string' ? item.endRef : typeof item.endId === 'string' ? item.endId : item.messageId
		entries.push({
			label: start && end ? `${start}–${end}` : String(start || 'entry'),
			summary: typeof item.summary === 'string' ? item.summary : null,
			hasBounds: typeof start === 'string' && typeof end === 'string',
		})
	}
	return { entries, hasAnyHeader: entries.some(e => e.hasBounds) }
}

function checkCompress(args, config) {
	// The exposed `compress` tool schema only declares `content`; bili hard-validates summaryMaxLength (default 20000)
	// and ignores/drops extra args, so never let an unverified top-level summaryMaxChars bypass this pre-check.
	const maxLen = config.compressMaxSummaryChars
	const content = args.content
	const hasTopBounds = typeof (args.startId ?? args.startRef ?? args.endId ?? args.endRef) === 'string'

	if (content === undefined || content === null) {
		if (hasTopBounds && typeof args.summary === 'string' && args.summary.length > 0) return null
		return {
			ruleId: 'compress.empty-content',
			reason: "compress needs ONE non-empty 'content' plain string: each block headed by 'mNNNNN–mNNNNN optional topic' followed by its summary markdown on the next lines. Call acp_status to get current compressible refs.",
		}
	}
	if (Array.isArray(content)) {
		if (content.length === 0 && !hasTopBounds) {
			return { ruleId: 'compress.empty-content', reason: "compress received an empty content array — nothing to fold. Continue the task or call acp_status." }
		}
		for (const item of content) {
			if (item && typeof item === 'object' && typeof item.summary === 'string' && item.summary.length > maxLen) {
				return summaryTooLongBlock(item.startId ?? item.startRef ?? 'range', item.summary.length, maxLen, args)
			}
		}
		return null
	}
	if (typeof content !== 'string') {
		return {
			ruleId: 'compress.content-type',
			reason: "compress 'content' must be ONE plain line-form string (mNNNNN–mNNNNN topic on a header line, summary markdown below it) — not a number/object. Call acp_status for live refs.",
		}
	}

	const trimmed = stripFence(content)
	if (trimmed.length === 0) {
		if (hasTopBounds && typeof args.summary === 'string' && args.summary.length > 0) return null
		return { ruleId: 'compress.empty-content', reason: 'compress content is empty/whitespace. Do not send empty compress calls.' }
	}
	if (LINE_FORM_STUB_RE.test(trimmed) || trimmed.startsWith('[stale compress')) {
		return { ruleId: 'compress.stale-placeholder', reason: stalePlaceholderReason('content') }
	}
	if (STALE_RESULT_STUB_RE.test(trimmed)) {
		return { ruleId: 'compress.stale-placeholder', reason: stalePlaceholderReason('stale tool-result stub') }
	}
	// Literal backslash-n single-line payloads are salvaged once by bili's decodeDoubleEscapedContent; leave them alone.
	if (!trimmed.includes('\n') && trimmed.includes('\\n')) return null

	const lines = trimmed.split('\n')
	for (let i = 0; i < lines.length; i++) {
		const candidate = lines[i].trim().replace(/^["']+|["']$/g, '')
		if (LINE_FORM_STUB_RE.test(candidate)) {
			return { ruleId: 'compress.stale-line-in-batch', reason: stalePlaceholderReason(`line ${i + 1}`) }
		}
		if (STALE_RESULT_STUB_RE.test(candidate)) {
			return { ruleId: 'compress.stale-line-in-batch', reason: stalePlaceholderReason(`line ${i + 1} (stale result stub)`) }
		}
	}

	const { entries, hasAnyHeader } = normalizeCompressEntries(trimmed, args)
	if (!hasAnyHeader && !hasTopBounds) {
		return {
			ruleId: 'compress.no-range-headers',
			reason: "No block header starting with mNNNNN (or bN) refs was found in content — bili rejects this as content-not-array / no-valid-ranges. Format content as ONE plain string with NO JSON wrapping:\nm00150–m00220 short topic\n<summary markdown bullets>\nUse refs from the latest acp_status / nudge receipt (never stale or folded refs).",
		}
	}
	for (const entry of entries) {
		if (entry.summary !== null && entry.summary.length > maxLen) {
			return summaryTooLongBlock(entry.label, entry.summary.length, maxLen, args)
		}
	}
	for (const entry of entries) {
		if (entry.pair) {
			const [, p1, n1, p2, n2] = entry.pair
			if (p1.toLowerCase() === p2.toLowerCase() && Number(n1) > Number(n2)) {
				return {
					ruleId: 'compress.reversed-range',
					reason: `Reversed range bounds in header '${entry.label}': start ref (${n1}) is greater than end ref (${n2}). Bili swaps them silently and often ends up folding a tiny span (<5000 chars minimum) or wrong span. Rewrite header with lower ref first (use the exact ascending ref order listed in acp_status).`,
				}
			}
		}
		if (ALREADY_FOLDED_NOTE_RE.test(entry.summary || '') || ALREADY_FOLDED_NOTE_RE.test(entry.label || '')) {
			return {
				ruleId: 'compress.already-folded-refs',
				reason: `Block ${entry.label} states its content was already folded/archived into an existing bN block — bili has already retired those message refs (compress arguments become stubs) and will reject them with 'Requested range(s) cannot be anchored'. Do NOT re-compress already-folded refs. Call acp_status on your next step and pick ONLY ranges listed under 'Compressible ranges' (uncompressed); only pass bN–bM block refs when you intentionally distill whole active blocks.`,
			}
		}
	}
	if (entries.length > 0 && entries.every(e => !e.hasBounds || e.summary === null || e.summary.trim().length === 0) && !hasTopBounds) {
		return {
			ruleId: 'compress.no-valid-entries',
			reason: "Every block in content is missing a ref header or a non-empty summary below the header line — bili drops all entries and records a failure toward its loop guard. Write 'mNNNNN–mNNNNN topic' on line 1 and the summary bullets on following lines.",
		}
	}
	// Bili minSummaryLength (default 50): a single-entry batch needs one summary at/above the floor; a multi-entry
	// batch may keep individual blocks short but must reach the floor in total. Entries without a non-empty summary
	// do not participate here — all-empty batches were already rejected by compress.no-valid-entries above.
	if (config.compressMinSummaryChars > 0) {
		const withSummary = entries.filter(e => typeof e.summary === 'string' && e.summary.trim().length > 0)
		if (withSummary.length === 1) {
			const len = withSummary[0].summary.trim().length
			if (len < config.compressMinSummaryChars) {
				return summaryTooShortBlock(`block ${withSummary[0].label} summary is ${len} chars`, config.compressMinSummaryChars)
			}
		} else if (withSummary.length > 1) {
			const total = withSummary.reduce((sum, e) => sum + e.summary.trim().length, 0)
			if (total < config.compressMinSummaryChars) {
				return summaryTooShortBlock(`${withSummary.length} blocks' summaries total ${total} chars`, config.compressMinSummaryChars)
			}
		}
	}
	return null
}

function summaryTooLongBlock(label, length, maxLen, args) {
	return {
		ruleId: 'compress.summary-too-long',
		reason: `Block ${label} summary is ${length} chars, exceeding bili's hard maxSummaryLength=${maxLen} (note: the exposed compress schema only accepts 'content' — passing 'summaryMaxChars' as an arg does NOT raise bili's limit). Bili rejects the WHOLE batch and counts a failure toward its circuit breaker. Fix in ONE new call (never resend unchanged): shorten each block summary to ~800–3000 dense chars (keep paths with line numbers, exact signatures/errors, numbers and decisions; drop logs and narration), and split oversized spans into several smaller mXXXXX–mXXXXX blocks inside the same single 'content' string. Confirm refs via acp_status if unsure.`,
	}
}

function summaryTooShortBlock(detail, minLen) {
	return {
		ruleId: 'compress.summary-too-short',
		reason: `Compress summary below bili's minSummaryLength=${minLen} (${detail}) — bili rejects the call. A summary must EXPAND the folded content to at least ${minLen} chars (never shrink it): keep full file paths with line numbers, exact signatures and error text, exact values, decisions with their rationale, and open objectives. On the ref header line write ONLY the refs plus a short topic — the summary itself must start on the NEXT line. Multi-block batches may keep individual blocks short but all their summaries must total at least ${minLen} chars combined. Correct line-form example (ONE plain string, no JSON wrapping):\nm00150–m00220 Auth refactor\n- Refactored lib/auth.ts:347 token refresh: rotated refresh tokens now reuse the kv cache; expired access tokens re-derive from the stored secret.\n- Decision: kept the static KV store over KVNet because the measured 1.76x PPL gap came from static-cache misses, not capacity.\nOpen objectives: ship the runner refactor (m00746). Call acp_status first for current compressible refs.`,
	}
}

function isUnityInvocation(text) {
	return /Unity\.exe/i.test(text) || /-batchmode/i.test(text) || /\b\$unity(?:Exe)?\b/i.test(text)
}

function isUnityKillCommand(text) {
	if (/\btaskkill\b[^\r\n]*\/IM\s+["']?Unity/i.test(text)) return true
	if (/\b(?:Stop-Process|kill)\b[^\r\n;|]*?-Name\s+["']?\*?Unity\b/i.test(text)) return true
	if (/\bGet-Process\b[^\r\n|]*\bUnity(?:\.exe)?\b[^\r\n|]*(?:\|\s*(?:\r?\n\s*)?|`\r?\n\s*)\s*(?:Stop-Process|kill)\b/i.test(text)) return true
	if (/\btaskkill\b[^\r\n]*\/PID\b/i.test(text) && /\bGet-Process\b[^\r\n]*\bUnity\b/i.test(text)) return true
	return false
}

function touchesWorkspaceCode(file) {
	if (typeof file !== 'string') return false
	const norm = file.replace(/\\/g, '/').replace(/^\.?\//, '').replace(/\/+$/, '')
	if (norm === '' || norm === '.') return true
	const top = norm.split('/')[0].toLowerCase()
	return top === 'assets' || top === 'packages' || top === 'projectsettings'
}

function checkUnityKill(command, sessionId, workspaceRoot, deps) {
	const noComments = maskPowerShell(command, { blankCommentsOnly: true })
	if (!isUnityKillCommand(noComments)) return null

	const state = deps.readBrokerState(workspaceRoot)
	if (!state || !Array.isArray(state.claims)) return null
	const activeClaims = state.claims.filter(c => c && typeof c === 'object')
	const own = activeClaims.filter(c => sessionId && c.ownerSessionId === sessionId)
	const foreign = activeClaims.filter(c => !sessionId || c.ownerSessionId !== sessionId)

	const foreignEditor = foreign.filter(c => Array.isArray(c.editor) && c.editor.length > 0)
	const foreignCode = foreign.filter(c => Array.isArray(c.files) && c.files.some(touchesWorkspaceCode))
	if (foreignEditor.length > 0 || foreignCode.length > 0) {
		const list = [...foreignEditor, ...foreignCode.filter(c => !foreignEditor.includes(c))]
			.slice(0, 5)
			.map(c => `  - ${c.claimId} owner=${String(c.ownerSessionId).slice(0, 22)}… task="${String(c.task || '').slice(0, 70)}"${Array.isArray(c.editor) && c.editor.length ? ` editor=${JSON.stringify(c.editor)}` : ''}`)
			.join('\n')
		return {
			ruleId: 'unity.kill-foreign-claims',
			reason: `Refusing to kill Unity: another live session holds an editor claim or a workspace code claim (Assets/Packages/ProjectSettings/root) that a force-kill would endanger:\n${list}\nNever bypass the claim broker with Stop-Process/taskkill. Use claim_acquire with wait.mode="block" (or "park" for root sessions) to wait for the Unity/code claim, or message the owner via send_message. If Unity is genuinely hung, report it to the user with PID and Responding status.`,
		}
	}

	const ownHasEditor = own.some(c => Array.isArray(c.editor) && c.editor.length > 0)
	if (!ownHasEditor) {
		return {
			ruleId: 'unity.kill-without-editor-claim',
			reason: 'Refusing to kill Unity from pwsh without an active editor claim owned by THIS session (power-killing bypasses the claim broker and previously caused Safe Mode cascades). First: claim_acquire({ task: "...", editor: ["unity-restart"], wait: { mode: "block", timeoutSeconds: 120 } }); before any planned restart save open scenes via EditorSceneManager.SaveOpenScenes() and check compile state; prefer fixing the in-editor hang (cancel job / stop Play mode via mcp__unity__manage_editor) over force-killing.',
		}
	}
	return null
}

function checkUnityBatch(command) {
	const keep = maskPowerShell(command, { keepStrings: true })
	if (!isUnityInvocation(keep)) return null

	const logRe = /-logFile\s+(?:"([^"]*)"|'([^']*)'|([^;\r\n|]+?)(?=\s+-[A-Za-z]|$))/gi
	let lm
	while ((lm = logRe.exec(keep)) !== null) {
		const value = (lm[1] !== undefined ? lm[1] : lm[2] !== undefined ? lm[2] : lm[3] || '').trim()
		if (/\$env:TEMP|%TEMP%|[\\/]Temp[\\/]|[\\/]Temp$/i.test(value)) {
			return {
				ruleId: 'unity.logfile-in-temp',
				reason: `Unity batch -logFile "${value}" is inside Temp/ (%TEMP%). Unity recreates Temp/ on startup and DELETES the log file while keeping a deleted handle open, so no readable log ever appears. Write -logFile to "<project>\\Logs\\unity-batch.log" (create Logs dir first) or omit -logFile so Unity writes Editor.log.`,
			}
		}
	}

	if (/\bStart-Process\b/i.test(keep)) {
		const argRe = /-ArgumentList\s+@\(([^)]*)\)/g
		let am
		while ((am = argRe.exec(keep)) !== null) {
			const inner = am[1]
			const literalRe = /'([^']*)'|"([^"]*)"/g
			let lit
			while ((lit = literalRe.exec(inner)) !== null) {
				const val = lit[1] !== undefined ? lit[1] : lit[2]
				if (/\s/.test(val)) {
					return {
						ruleId: 'unity.arglist-array-loses-quotes',
						reason: `Start-Process -ArgumentList @(...) contains an element with spaces ("${val.slice(0, 80)}"). PowerShell joins string[] elements with plain spaces and STRIPS the quotes, so "D:\\Unity Projects\\OneDeck" breaks into separate tokens (Unity exits in ~0.3s or opens Hub). Build ONE pre-quoted string instead:\n$argStr = '-batchmode -nographics -quit -projectPath "D:\\Unity Projects\\OneDeck" -executeMethod ... -logFile "D:\\Unity Projects\\OneDeck\\Logs\\batch.log"'\n$p = Start-Process -FilePath $unity -ArgumentList $argStr -Wait -PassThru; $p.ExitCode`,
					}
				}
			}
			const bareSpacePath = /[A-Za-z]:[\\/][^\s,'")]*\s+\S/.test(inner.replace(/'[^']*'|"[^"]*"/g, ''))
			if (bareSpacePath) {
				return {
					ruleId: 'unity.arglist-array-loses-quotes',
					reason: 'Start-Process -ArgumentList @(...) has an unquoted path with spaces — PowerShell strips quotes and joins array items with spaces. Pass ONE pre-quoted $argStr string to -ArgumentList with every path wrapped in literal double quotes.',
				}
			}
		}
	} else if (/-batchmode/i.test(keep) && /&\s*["']?[^\r\n|;&]*Unity/i.test(keep)) {
		return {
			ruleId: 'unity.batch-direct-ampersand',
			reason: 'Direct call-operator (& Unity.exe ... -batchmode) invocation in pwsh risks non-wait/detach behavior and PowerShell argument-quote mangling. Use Start-Process with -Wait -PassThru and one pre-quoted $argStr string:\n$argStr = \'-batchmode -nographics -quit -projectPath "D:\\Unity Projects\\OneDeck" -executeMethod ... -logFile "D:\\Unity Projects\\OneDeck\\Logs\\batch.log"\'\n$p = Start-Process -FilePath $unity -ArgumentList $argStr -Wait -PassThru; $p.ExitCode',
		}
	}
	return null
}

function isHandRolledMcpText(text) {
	if (/(?:127\.0\.0\.1|localhost):8080\/mcp/i.test(text)) return true
	if (/mcp-session-id/i.test(text) && /\/mcp\b/i.test(text) && /https?:\/\//i.test(text)) return true
	return false
}

function checkHandRolledMcpForPwsh(command) {
	const noComments = maskPowerShell(command, { blankCommentsOnly: true })
	if (isHandRolledMcpText(noComments) && /requests\.|Invoke-WebRequest|Invoke-RestMethod|HttpClient|urllib|fetch\s*\(|curl/i.test(noComments)) {
		return {
			ruleId: 'mcp.hand-rolled-http',
			reason: 'Do NOT call the Unity MCP HTTP endpoint (127.0.0.1:8080/mcp) from pwsh scripts: session-id collisions and client timeouts leave C# still running synchronously on Unity\'s main thread (this caused the 21:05 editor freeze and forced kill). Use native mcp__unity__* tools only: mcp__unity__execute_code (wrap in try/catch and return ex.ToString()), mcp__unity__run_tests + mcp__unity__get_test_job for tests, mcp__unity__read_console for logs. For long infinity scans use the non-blocking InfinityBatchScan.StartJob + GetJobStatusJson polling API via mcp__unity__execute_code.',
		}
	}
	if (/\b(?:import|from)\s+(?:unity_mcp|dsh_unity_mcp|unity_ops)\b/.test(noComments)
		|| /\bpython(?:3(?:\.\d+)?)?\s+[^\r\n|;&]*(?:unity_mcp|dsh_unity_mcp|unity_ops|mcp_call)\.py\b/i.test(noComments)) {
		return {
			ruleId: 'mcp.helper-script-exec',
			reason: 'Executing/importing legacy hand-rolled MCP HTTP helper scripts (unity_mcp.py, dsh_unity_mcp.py, unity_ops.py, mcp_call.py) is forbidden — they share session-id files, hang, and timeout client-side while Unity keeps executing. Call native mcp__unity__* tools directly instead.',
		}
	}
	return null
}

function checkHandRolledMcpForWrite(toolName, args, cwd) {
	let text = ''
	if (toolName === 'write') text = typeof args.content === 'string' ? args.content : ''
	else if (toolName === 'edit') text = typeof args.new_string === 'string' ? args.new_string : ''
	else if (toolName === 'apply_patch') text = typeof args.input === 'string' ? args.input : ''
	else if (toolName === 'create_script') text = typeof args.contents === 'string' ? args.contents : ''
	const p = typeof args.file_path === 'string' ? args.file_path : typeof args.path === 'string' ? args.path : ''
	const isPyOrPs1 = /\.(py|ps1)$/i.test(p)
	if (isPyOrPs1 && text && (isHandRolledMcpText(text) || /\b(?:import|from)\s+(?:unity_mcp|dsh_unity_mcp|unity_ops)\b/.test(text))) {
		return {
			ruleId: 'mcp.hand-rolled-script-file',
			reason: 'Refusing to write a Python/PowerShell script that implements a hand-rolled client to the Unity MCP HTTP bridge (8080/mcp) or imports legacy unity_mcp/unity_ops helpers. Use native mcp__unity__* tool calls instead — MCP clients inside scripts bypass session coordination and caused yesterday\'s editor freeze.',
		}
	}
	const normP = p.replace(/\\/g, '/')
	if (/(?:^|\/)Assets\/.*Temp(?:McpBootstrap|OneDeckMcpHttpStart)\.cs$/i.test(normP)
		|| /(?:^|\/)TempMcpBootstrap\.cs$/i.test(normP)
		|| /(?:^|\/)TempOneDeckMcpHttpStart\.cs$/i.test(normP)) {
		return {
			ruleId: 'mcp.temp-bootstrap-file',
			reason: 'Do NOT drop temporary MCP bootstrap scripts (TempMcpBootstrap.cs / TempOneDeckMcpHttpStart.cs) into Assets/: scripts under Assets/Scripts/Editor compile into Assembly-CSharp-Editor.dll which is NOT loaded during Safe Mode (-executeMethod cannot find them — yesterday\'s Safe Mode cascade root cause). MCPForUnity AutoStartOnLoad is enabled and healthy; call native mcp__unity__* tools directly. To inspect editor state without MCP, check Logs/ or Editor.log.',
		}
	}
	void cwd
	return null
}

const SCRATCH_EXTENSIONS = new Set(['.py', '.ps1', '.sh', '.bat', '.cmd', '.mjs', '.cjs'])

function checkScratchHygiene(args, cwd, workspaceRoot) {
	const p = typeof args.file_path === 'string' ? args.file_path : ''
	if (!p) return null
	const abs = path.isAbsolute(p) ? path.resolve(p) : path.resolve(cwd, p)
	const ext = path.extname(abs).toLowerCase()
	const rel = path.relative(workspaceRoot, abs).replace(/\\/g, '/')
	if (rel.startsWith('..') || path.isAbsolute(rel)) return null
	if (SCRATCH_EXTENSIONS.has(ext) && (rel === 'Library' || rel.startsWith('Library/'))) {
		return {
			ruleId: 'fs.scratch-in-library',
			reason: `Never write scratch/probe scripts into Library/ (${rel}): yesterday's leftover .py helpers in Library/ survived across sessions and drove uncoordinated MCP loops. Write scratch scripts to .agent_workspace/scratch/<task>/ (or %TEMP%) and delete them at task closeout.`,
		}
	}
	if (ext === '.py' && !rel.includes('/')) {
		return {
			ruleId: 'fs.scratch-at-repo-root',
			reason: `Refusing to write scratch .py file "${rel}" at the repository root. Use .agent_workspace/scratch/<name>.py and clean it up when done (AGENTS.md: one-off scratch goes in .agent_workspace/ or %TEMP%, not repo root or tools/).`,
		}
	}
	return null
}

function checkPathHints(toolName, args, cwd, workspaceRoot, deps, config) {
	let p
	if (toolName === 'read' || toolName === 'edit') p = args.file_path
	else if (toolName === 'grep') p = args.path
	if (typeof p !== 'string' || p.trim().length === 0) return null
	if (/^[a-z][a-z0-9+.-]*:\/\//i.test(p)) return null

	const abs = path.isAbsolute(p) ? path.resolve(p) : path.resolve(cwd, p)
	if (livePathStatus(abs) !== 'missing') return null

	const hints = deps.pathIndex.suggest(workspaceRoot, abs, config.pathHintMaxResults)
	const hintBlock = hints.length > 0
		? `Existing files with matching names/stems:\n${hints.map(h => `  - ${h}`).join('\n')}\n`
		: 'No similarly named files found in Assets/, docs/, plans/, tools/, Packages/, server/, .agents/.\n'
	return {
		ruleId: 'path.not-found',
		reason: `Path does not exist (verified live on disk): ${abs}\n${hintBlock}Do NOT guess another path from memory — run glob first (e.g. glob({ pattern: "Assets/**/<Keyword>*.cs" }) or glob({ pattern: "**/<Name>.md" })) and retry with a path from its actual results.`,
	}
}

function isUnityExecuteCode(toolName) {
	return toolName === 'execute_code' || toolName === 'mcp__unity__execute_code' || /(?:^|__)execute_code$/.test(toolName)
}

function checkUnityExecuteCode(args) {
	const code = typeof args.code === 'string' ? args.code : ''
	if (!code) return null

	if (/(?:\b|\.)EditorApplication\.Exit\s*\(/.test(code)) {
		return {
			ruleId: 'unity.execute-code-exit',
			reason: 'Refusing execute_code that calls EditorApplication.Exit(...): it terminates the user\'s interactive Unity Editor and destroys MCP sessions and unsaved work. Only batchmode processes started via Start-Process in pwsh may call -quit / batch exits.',
		}
	}

	const badApis = [
		{
			re: /\bUnityEditor\.InternalEditorUtility\b/,
			label: 'UnityEditor.InternalEditorUtility',
			fix: 'The namespace is UnityEditorInternal, not UnityEditor: use UnityEditorInternal.InternalEditorUtility (verified via unity_reflect; has static bool isApplicationActive).',
		},
		{
			re: /\bAssetDatabase\.isAssetImportWorkerProcess\b/,
			label: 'AssetDatabase.isAssetImportWorkerProcess',
			fix: 'The member is the static METHOD AssetDatabase.IsAssetImportWorkerProcess() (verified via unity_reflect), not a lowercase property.',
		},
		{
			re: /\bAssetDatabase\.isUpdating\b/,
			label: 'AssetDatabase.isUpdating',
			fix: 'AssetDatabase has no isUpdating property — use EditorApplication.isUpdating (verified static bool property).',
		},
		{
			re: /\bAssetDatabase\.isCompilingAssetImport\b/,
			label: 'AssetDatabase.isCompilingAssetImport',
			fix: 'AssetDatabase has no isCompilingAssetImport — use EditorApplication.isCompiling (script compile) and/or EditorApplication.isUpdating (asset import update), both verified via unity_reflect.',
		},
		{
			re: /\bEditorSceneManager\.GetSceneManager\s*\(/,
			label: 'EditorSceneManager.GetSceneManager',
			fix: 'EditorSceneManager has no GetSceneManager method. Verify scene APIs first with unity_reflect get_type on UnityEditor.SceneManagement.EditorSceneManager or UnityEngine.SceneManagement.SceneManager before calling them.',
		},
		{
			re: /\bSystem\.Reflection\.Static\b/,
			label: 'System.Reflection.Static',
			fix: 'System.Reflection.Static is not a type — use System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static with Type.GetMethods(flags).',
		},
	]
	for (const item of badApis) {
		if (item.re.test(code)) {
			return {
				ruleId: 'unity.api-preflight',
				reason: `execute_code uses nonexistent member ${item.label} — it will fail compilation after a full domain roundtrip. ${item.fix} Verify any other unfamiliar Unity APIs with unity_reflect before calling execute_code.`,
			}
		}
	}

	if (/\bGameEventListener\b/.test(code) && !/DefaultNamespace/.test(code)) {
		return {
			ruleId: 'unity.game-event-listener-namespace',
			reason: "GameEventListener is namespaced: use DefaultNamespace.GameEventListener (e.g. typeof(DefaultNamespace.GameEventListener) or add `using DefaultNamespace;`). Bare GameEventListener fails CS0246 (AGENTS.md).",
		}
	}

	if (args.safety_checks !== false && /(\bAssetDatabase\.DeleteAsset\s*\(|\bFile\.Delete\s*\(|\bProcess\.Start\s*\()/.test(code)) {
		return {
			ruleId: 'unity.safety-checks-block',
			reason: "execute_code runs with safety_checks=true by default, which rejects AssetDatabase.DeleteAsset / File.Delete / Process.Start BEFORE compiling. Use non-destructive APIs instead: AssetDatabase.MoveAssetToTrash(path) (verified) for project assets, Object.DestroyImmediate(obj) for scene objects. Only pass safety_checks:false if the user explicitly authorized file/process operations.",
		}
	}
	return null
}

function checkClaimArgs(args) {
	if (args.task !== undefined) {
		if (typeof args.task !== 'string') {
			return { ruleId: 'claim.invalid-task', reason: 'claim_acquire task must be a string of 1..120 characters on one line.' }
		}
		const norm = args.task.trim().replace(/\s+/g, ' ')
		if (norm.length < 1 || norm.length > 120) {
			return {
				ruleId: 'claim.invalid-task',
				reason: `claim_acquire task must be 1..120 characters on one line after whitespace normalization (got ${norm.length} chars). Shorten the summary title and put detail in file scope or tool arguments.`,
			}
		}
	}
	if (Array.isArray(args.files) && args.files.length > 64) {
		return {
			ruleId: 'claim.too-many-files',
			reason: `claim_acquire files has ${args.files.length} entries (max 64). Claim a parent directory (e.g. "Assets/Scripts/Effects") instead.`,
		}
	}
	if (Array.isArray(args.editor) && args.editor.some(e => typeof e !== 'string' || e.trim().length === 0)) {
		return { ruleId: 'claim.invalid-editor-label', reason: 'claim_acquire editor entries must be non-empty strings.' }
	}
	return null
}

const PYTHON_CS_OPEN_WRITE_RE = /open\s*\([^)\r\n]{0,240}\.cs[^)\r\n]{0,80},\s*['"][wa]b?['"]/

function hasPythonCsWrite(text) {
	if (!text || !PYTHON_CS_OPEN_WRITE_RE.test(text) && !text.includes('.write_text(')) return false
	if (PYTHON_CS_OPEN_WRITE_RE.test(text)) return true
	const wt = /\.write_(?:text|bytes)\s*\(/g
	let m
	while ((m = wt.exec(text)) !== null) {
		const before = text.slice(Math.max(0, m.index - 200), m.index)
		const after = text.slice(m.index + m[0].length, m.index + m[0].length + 120)
		if (/\.cs\b/i.test(before) || /\.cs\b/i.test(after)) return true
	}
	return false
}

function checkScriptCsRewriteForPwsh(command) {
	const noComments = maskPowerShell(command, { blankCommentsOnly: true })
	const vars = new Map()
	const assignRe = /\$(?:\{([A-Za-z_][A-Za-z0-9_]*)\}|([A-Za-z_][A-Za-z0-9_]*))\s*=\s*(?:"([^"]*)"|'([^']*)'|([^\s;|&()\[\],]+))/g
	let am
	while ((am = assignRe.exec(noComments)) !== null) {
		const name = am[1] || am[2]
		const value = am[3] !== undefined ? am[3] : (am[4] !== undefined ? am[4] : am[5])
		vars.set(name, value)
	}
	const expanded = vars.size === 0 ? noComments : noComments.replace(
		/\$(?:\{([A-Za-z_][A-Za-z0-9_]*)\}|([A-Za-z_][A-Za-z0-9_]*))/g,
		(full, braced, bare) => {
			const key = braced || bare
			if (!vars.has(key)) return full
			return `'${String(vars.get(key)).replace(/'/g, "''")}'`
		},
	)
	const sinkRe1 = /\b(?:Set-Content|Out-File|Add-Content)\b[^\r\n;|]{0,300}?\.cs(?:["'`\s;|)\]]|$)/i
	const sinkRe2 = /\[[\w.]*IO\.File\]::(?:WriteAllText|AppendAllText)\s*\([^)]{0,200}\.cs/i
	if (sinkRe1.test(noComments) || sinkRe1.test(expanded) || sinkRe2.test(noComments) || sinkRe2.test(expanded)) {
		return {
			ruleId: 'fs.script-cs-rewrite',
			reason: 'Refusing to write a .cs C# source file via PowerShell Set-Content/Out-File/Add-Content or [IO.File]::WriteAllText: whole-file writes convert line endings (LF vs CRLF), drop Tab indentation conventions, and bypass DSH edit diffing + the claim guard. Use edit or apply_patch for C# changes. If this is a formatting-only normalization commit, explain and run a dedicated scoped formatter instead.',
		}
	}
	const invokesPython = /\b(?:python3?|py)(?:\.\d+)?(?:\.exe)?\b/i.test(noComments)
	if (invokesPython && hasPythonCsWrite(noComments)) {
		return {
			ruleId: 'fs.script-cs-rewrite',
			reason: 'Refusing inline Python that rewrites .cs source files (open(...".cs...", "w") or Path(...".cs").write_text): Python whole-file rewrites silently turn CRLF into LF and cause whole-file diff churn and claim-guard bypasses. Use DSH edit or apply_patch on the exact .cs blocks instead (see AGENTS.md Document Format).',
		}
	}
	return null
}

function checkSearchHygieneForPwsh(command) {
	const masked = maskPowerShell(command, { keepStrings: false })
	if (/\b(?:Select-String|sls)\b[^\r\n;|]*\s-Recurse\b/i.test(masked)) {
		return {
			ruleId: 'pwsh.select-string-recurse',
			reason: "Select-String has no -Recurse parameter in PowerShell — every such call fails with ParameterBindingException ('A parameter cannot be found that matches parameter name Recurse') or silently binds to -Encoding/etc. Use the DSH grep tool instead, e.g. grep({ pattern: 'MySymbol', path: 'Assets/Scripts', include: '*.cs' }), or glob({ pattern: 'Assets/**/*.cs' }) for file discovery.",
		}
	}
	return null
}

function patchTouchesCs(input) {
	if (typeof input !== 'string') return false
	return /^\*\*\* (?:Update|Add|Delete) File: .*\.cs[ \t]*$/m.test(input)
		|| /^\*\*\* Move to: .*\.cs[ \t]*$/m.test(input)
}

function isAssetsCsPath(p) {
	if (typeof p !== 'string') return false
	const norm = p.replace(/\\/g, '/').replace(/^mcpforunity:\/\/path\//i, '')
	return /(?:^|\/)Assets\/.*\.cs$/i.test(norm)
}

function createSessionStateTracker() {
	const MAX_SESSIONS = 256
	const map = new Map()
	return {
		peek(sessionId) {
			return sessionId && map.get(sessionId) ? map.get(sessionId) : undefined
		},
		get(sessionId) {
			if (!sessionId) return null
			let st = map.get(sessionId)
			if (!st) {
				st = { savedScenes: false, dirtyCs: false }
				map.set(sessionId, st)
				if (map.size > MAX_SESSIONS) map.delete(map.keys().next().value)
			}
			return st
		},
		applySuccess(toolName, args, sessionId) {
			const st = this.get(sessionId)
			if (!st) return
			if (toolName === 'mcp__unity__manage_scene' && args.action === 'save') st.savedScenes = true
			if (toolName === 'mcp__unity__execute_code' && typeof args.code === 'string') {
				if (/\bSaveScene\s*\(/.test(args.code)) st.savedScenes = true
				if (/AssetDatabase\.Refresh\s*\(/.test(args.code)) st.dirtyCs = false
			}
			if (toolName === 'mcp__unity__refresh_unity' && args.scope !== 'assets') st.dirtyCs = false
			if (toolName === 'mcp__unity__run_tests' && !(args && args.clear_stuck === true)) {
				// Tests commonly create/modify scene objects; require a fresh save before the next run.
				st.savedScenes = false
			}
			if ((toolName === 'edit' || toolName === 'write') && isAssetsCsPath(args.file_path)) st.dirtyCs = true
			if (toolName === 'apply_patch' && patchTouchesCs(args.input)) st.dirtyCs = true
			if (['mcp__unity__create_script', 'mcp__unity__apply_text_edits', 'mcp__unity__script_apply_edits', 'mcp__unity__delete_script'].includes(toolName)) st.dirtyCs = true
			if (toolName === 'mcp__unity__manage_script' && (args.action === 'create' || args.action === 'delete')) st.dirtyCs = true
		},
	}
}

function checkUnityTestPreconditions(args, st, sessionId) {
	if (!sessionId) return null
	if (args && args.clear_stuck === true) return null
	const state = st || { savedScenes: false, dirtyCs: false }
	const modalRecovery = ' If a modal dialog is ALREADY open, Unity main thread is blocked so neither saving nor clear_stuck can run until you close the dialog: click Cancel via human (or Ignore on "The open scene(s) have been modified externally"; NEVER choose Reload or discard) or run `python -X utf8 tools/scripts/close_unity_save_modal.py` (default titles cover both Save-As and external-scene-change modals and click only Cancel/Ignore; use `--dry-run` first to inspect), then `run_tests({ clear_stuck: true })` (exempt and state-neutral) to clear orphaned job state, then save named scenes and call run_tests again.'
	const saveStep = '  0) mcp__unity__execute_code saving ONLY dirty named scenes (never call EditorSceneManager.SaveOpenScenes() — it pops a Save-As modal on untitled scenes): code "for (int i = 0; i < UnityEngine.SceneManagement.SceneManager.sceneCount; i++) { var s = UnityEngine.SceneManagement.SceneManager.GetSceneAt(i); if (s.isDirty && !string.IsNullOrEmpty(s.path)) UnityEditor.SceneManagement.EditorSceneManager.SaveScene(s); } return \\"saved\\";"\n'
	const saveHint = state.savedScenes
		? ''
		: ' Also save named open scenes (Step 0 below) because this session has no scene save on record since the last run_tests.'
	if (state.dirtyCs) {
		return {
			ruleId: 'unity.refresh-before-tests',
			reason: `run_tests on a dirty/stale C# assembly is forbidden (AGENTS.md stale-assembly trap: Test Runner can execute old DLL code).${saveHint} Fix before calling run_tests:\n` +
				(state.savedScenes ? '' : saveStep) +
				'  1) mcp__unity__refresh_unity({ compile: "request", mode: "force", scope: "all" })\n' +
				'Then verify EditorApplication.isCompiling == false and Assembly-CSharp.dll mtime > source mtime (if unfocused, use execute_code with AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport)). Only then call run_tests with non-zero test count filters.' +
				modalRecovery,
		}
	}
	if (!state.savedScenes) {
		return {
			ruleId: 'unity.save-scenes-before-tests',
			reason: 'Save named open scenes before run_tests (AGENTS.md): a dirty-scene or untitled Save-As modal blocks Unity main thread (clear_stuck and EditorSceneManager calls also run on main thread, so they cannot close a modal). Never call EditorSceneManager.SaveOpenScenes() (untitled scenes trigger a Save-As modal; CloseScene(s, true) removes confirmed untitled scenes after opening Assets/Scenes/GameScene.unity additively if needed). Pre-approved named-scene save — call either:\n' +
				saveStep +
				'  - or save an already named scene directly via EditorSceneManager.SaveScene(SceneManager.GetActiveScene()) when its scene.path is non-empty\n' +
				'immediately before this run_tests call (and again before each subsequent run_tests, since tests can dirty scenes).' + modalRecovery,
		}
	}
	return null
}

function defaultReadBrokerState() {
	let cached = null
	return function readBrokerState(workspaceRoot) {
		const p = findBrokerStatePath(workspaceRoot)
		try {
			const st = fs.statSync(p)
			if (cached && cached.path === p && cached.mtimeMs === st.mtimeMs && cached.size === st.size) return cached.value
			const parsed = JSON.parse(fs.readFileSync(p, 'utf8'))
			cached = { path: p, mtimeMs: st.mtimeMs, size: st.size, value: parsed }
			return parsed
		} catch {
			return null
		}
	}
}

export function createEvaluator(options = {}) {
	const config = resolveConfig(options.config)
	const readBrokerState = options.readBrokerState ?? defaultReadBrokerState()
	const pathIndex = options.pathIndex ?? new PathHintIndex({
		ttlMs: config.pathHintCacheTtlMs,
		budgetMs: config.pathHintBudgetMs,
	})
	const deps = { readBrokerState, pathIndex }
	const sessionStates = createSessionStateTracker()

	function evaluateCall(input) {
		const hit = evaluateInner(input)
		if (!hit && input && typeof input === 'object') {
			const toolName = typeof input.toolName === 'string' ? input.toolName : ''
			const args = input.args && typeof input.args === 'object' ? input.args : {}
			if (config.rules.unityTestGuards) {
				sessionStates.applySuccess(toolName, args, typeof input.sessionId === 'string' ? input.sessionId : undefined)
			}
		}
		return hit
	}

	function evaluateInner(input) {
		if (!config.enabled || !input || typeof input !== 'object') return null
		const toolName = typeof input.toolName === 'string' ? input.toolName : ''
		const args = input.args && typeof input.args === 'object' ? input.args : {}
		const cwd = typeof input.cwd === 'string' && input.cwd.length > 0 ? input.cwd : (config.workspaceRoot || process.cwd())
		const workspaceRoot = findWorkspaceRoot(cwd, config.workspaceRoot)
		const sessionId = typeof input.sessionId === 'string' ? input.sessionId : undefined
		const rules = config.rules

		if (rules.handRolledMcp && (toolName === 'write' || toolName === 'edit' || toolName === 'apply_patch' || toolName === 'create_script')) {
			const hit = checkHandRolledMcpForWrite(toolName, args, cwd)
			if (hit) return hit
		}
		if (rules.scratchHygiene && (toolName === 'write' || toolName === 'edit')) {
			const hit = checkScratchHygiene(args, cwd, workspaceRoot)
			if (hit) return hit
		}
		if (rules.compress && toolName === 'compress') return checkCompress(args, config)
		if (toolName === 'pwsh') {
			const command = typeof args.command === 'string' ? args.command : ''
			if (!command) return null
			if (rules.searchHygiene) {
				const hit = checkSearchHygieneForPwsh(command)
				if (hit) return hit
			}
			if (rules.sourceRewrite) {
				const hit = checkScriptCsRewriteForPwsh(command)
				if (hit) return hit
			}
			if (rules.handRolledMcp) {
				const hit = checkHandRolledMcpForPwsh(command)
				if (hit) return hit
			}
			if (rules.pwshSyntax) {
				if (command.length > config.pwshMaxCommandChars) {
					return {
						ruleId: 'pwsh.command-too-long',
						reason: `PowerShell command is ${command.length} chars (limit ${config.pwshMaxCommandChars}) — near Windows CreateProcess 32,767-char command line limit, which throws spawn ENAMETOOLONG or gets truncated. Use the write tool to save the script to .agent_workspace/scratch/<task>.py (or .ps1) and run it with: python -X utf8 .agent_workspace/scratch/<task>.py`,
					}
				}
				const masked = maskPowerShell(command, { keepStrings: false })
				if (masked.includes('<<')) {
					return {
						ruleId: 'pwsh.bash-heredoc',
						reason: `PowerShell does not support bash heredocs (<< ...): '<<' is a syntax error in pwsh (ParserError). Never run python - <<'PY'. Use a single-quoted here-string piped to python instead:\n@'\nimport sys\nprint("ok")\n'@ | python -X utf8 -\nor write the script with the write tool to .agent_workspace/scratch/<name>.py and run python -X utf8 <path>.`,
					}
				}
				const foreachHit = findStatementForeachPipe(command)
				if (foreachHit) {
					return {
						ruleId: 'pwsh.foreach-pipe',
						reason: `Statement-level foreach (...) { ... } piped directly into '|' is a PowerShell ParserError ("Expressions are only allowed as the first element of a pipeline" / "An empty pipe element is not allowed"): ${foreachHit.snippet.slice(0, 80)}. Either assign first: $out = foreach ($x in $items) { ... }; $out | Format-Table — or wrap in a subexpression $(foreach (...) { ... }) | ... — or use $items | ForEach-Object { ... } | ....`,
					}
				}
				const bqHit = findBackslashQuoteInNativeDoubleQuoted(command)
				if (bqHit) {
					return {
						ruleId: 'pwsh.backslash-quote-in-double-quotes',
						reason: `Unescaped \\" inside a PowerShell double-quoted string for native command (verified live: PowerShell passes argv ['-c', 'print(\\', 'hello\\)'] and python fails SyntaxError: '(' was never closed, exit 1, even though PowerShell parser reports PARSE_OK). Escape with a BACKTICK (\`") or single quotes ('...'), never \\". Safest fix: single-quoted here-string piped to python -X utf8 - (@' ... '@), or write a script file, or \`" inside "...". Snippet: ${bqHit.snippet.slice(0, 100)}`,
					}
				}
				const filterHit = findCommaFilterArg(command)
				if (filterHit) {
					return {
						ruleId: 'pwsh.filter-comma-array',
						reason: `Get-ChildItem -Filter takes ONE pattern string, not an array ("${filterHit.value}" with ',' binds as multiple values or matches nothing literally with commas). Use -Include with -Recurse or wildcard path: Get-ChildItem -Path . -Include *.ps1,*.py -Recurse -File, or pipe Where-Object: Get-ChildItem -Path . -File | Where-Object { $_.Extension -in '.ps1','.py' }.`,
					}
				}
			}
			if (rules.unityKill) {
				const hit = checkUnityKill(command, sessionId, workspaceRoot, deps)
				if (hit) return hit
			}
			if (rules.unityBatch) {
				const hit = checkUnityBatch(command)
				if (hit) return hit
			}
			return null
		}
		if (rules.pathHints && (toolName === 'read' || toolName === 'edit' || toolName === 'grep')) {
			return checkPathHints(toolName, args, cwd, workspaceRoot, deps, config)
		}
		if (rules.unityApiPreflight && isUnityExecuteCode(toolName)) {
			return checkUnityExecuteCode(args)
		}
		if (rules.claimArgs && toolName === 'claim_acquire') {
			return checkClaimArgs(args)
		}
		if (rules.unityTestGuards && toolName === 'mcp__unity__run_tests') {
			return checkUnityTestPreconditions(args, sessionStates.peek(sessionId), sessionId)
		}
		return null
	}

	return evaluateCall
}
