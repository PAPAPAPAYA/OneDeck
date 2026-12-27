// Status: active
// Evidence: tools/dsh-preflight-guard/tests/preflight.test.js
// Note: PowerShell-aware lexical masker shared by preflight guard rules.

// PowerShell-aware lexical helpers. Guards never guess inside quoted strings or comments:
// tokenizePowerShell produces contiguous segments covering [0, command.length), and
// maskPowerShell returns a string of IDENTICAL length and newline layout so regex indices
// map directly back into the original command.

export function tokenizePowerShell(command) {
	const segments = []
	const n = command.length
	let pos = 0
	let i = 0

	function pushCode(end) {
		if (end > pos) segments.push({ type: 'code', start: pos, end, text: command.slice(pos, end) })
	}

	while (i < n) {
		const c = command[i]
		if (c === '#' && (i === 0 || /[\s;|({,]/.test(command[i - 1]))) {
			pushCode(i)
			let j = i
			while (j < n && command[j] !== '\n') j++
			segments.push({ type: 'comment', start: i, end: j, text: command.slice(i, j) })
			i = j
			pos = i
			continue
		}
		if (c === '<' && command[i + 1] === '#' && (i === 0 || !/[A-Za-z0-9_]/.test(command[i - 1]))) {
			pushCode(i)
			const close = command.indexOf('#>', i + 2)
			const end = close === -1 ? n : close + 2
			segments.push({ type: 'comment', start: i, end, text: command.slice(i, end) })
			i = end
			pos = i
			continue
		}
		if (c === '@' && (command[i + 1] === "'" || command[i + 1] === '"')
			&& (command[i + 2] === '\n' || (command[i + 2] === '\r' && command[i + 3] === '\n'))) {
			const prevNl = command.lastIndexOf('\n', i - 1)
			const linePrefix = command.slice(prevNl + 1, i)
			if (/^[\s=|(,]*$/.test(linePrefix)) {
				const quote = command[i + 1]
				const closeRe = quote === "'" ? /\r?\n[ \t]*'@(?=\r?\n|$)/g : /\r?\n[ \t]*"@(?=\r?\n|$)/g
				closeRe.lastIndex = i + 2
				const m = closeRe.exec(command)
				const end = m ? m.index + m[0].length : n
				pushCode(i)
				segments.push({ type: 'hs', start: i, end, text: command.slice(i, end) })
				i = end
				pos = i
				continue
			}
		}
		if (c === "'") {
			pushCode(i)
			let j = i + 1
			while (j < n) {
				if (command[j] === "'") {
					if (command[j + 1] === "'") {
						j += 2
						continue
					}
					j++
					break
				}
				j++
			}
			segments.push({ type: 'sq', start: i, end: j, text: command.slice(i, j) })
			i = j
			pos = i
			continue
		}
		if (c === '"') {
			pushCode(i)
			let j = i + 1
			while (j < n) {
				if (command[j] === '`') {
					j += 2
					continue
				}
				if (command[j] === '"') {
					j++
					break
				}
				j++
			}
			segments.push({ type: 'dq', start: i, end: j, text: command.slice(i, j) })
			i = j
			pos = i
			continue
		}
		i++
	}
	pushCode(n)
	return segments
}

function blankKeepNewlines(text) {
	return text.replace(/[^\r\n]/g, ' ')
}

export function maskPowerShell(command, options = {}) {
	const keepStrings = options.keepStrings === true
	const blankCommentsOnly = options.blankCommentsOnly === true
	const parts = []
	for (const seg of tokenizePowerShell(command)) {
		if (seg.type === 'code') parts.push(seg.text)
		else if (seg.type === 'comment') parts.push(blankKeepNewlines(seg.text))
		else if (blankCommentsOnly) parts.push(seg.text)
		else if (seg.type === 'hs') parts.push("''" + blankKeepNewlines(seg.text).slice(2))
		else if (keepStrings) parts.push(seg.text)
		else parts.push(seg.text[0] + blankKeepNewlines(seg.text.slice(1, -1)) + (seg.text.length >= 2 ? seg.text[seg.text.length - 1] : ''))
	}
	return parts.join('')
}

function findMatchingParen(masked, openIndex) {
	let depth = 0
	for (let i = openIndex; i < masked.length; i++) {
		const c = masked[i]
		if (c === '(') depth++
		else if (c === ')') {
			depth--
			if (depth === 0) return i
		}
	}
	return -1
}

function isInsideSubexpression(masked, index) {
	let depth = 0
	const stack = []
	for (let i = 0; i < index; i++) {
		const c = masked[i]
		if (c === '(') {
			stack.push(masked[i - 1] === '$' || masked[i - 1] === '@')
			depth++
		} else if (c === ')' && depth > 0) {
			stack.pop()
			depth--
		}
	}
	return stack.length > 0 && stack.some(Boolean)
}

export function findStatementForeachPipe(command) {
	const masked = maskPowerShell(command, { keepStrings: false })
	const foreachRe = /\bforeach\s*\(/gi
	let m
	while ((m = foreachRe.exec(masked)) !== null) {
		const kwIdx = m.index
		let prevIdx = kwIdx - 1
		while (prevIdx >= 0 && /[ \t]/.test(masked[prevIdx])) prevIdx--
		const prevChar = prevIdx >= 0 ? masked[prevIdx] : ''
		if (prevChar === '=' || prevChar === '(' || prevChar === '$') continue
		if (prevChar === '.' || /[\w]/.test(prevChar)) continue
		if (isInsideSubexpression(masked, kwIdx)) continue

		const openParen = masked.indexOf('(', kwIdx)
		if (openParen < 0) continue
		const closeParen = findMatchingParen(masked, openParen)
		if (closeParen < 0) continue
		let j = closeParen + 1
		while (j < masked.length && /\s/.test(masked[j])) j++
		if (masked[j] !== '{') continue
		let depth = 0
		let closeBrace = -1
		for (let k = j; k < masked.length; k++) {
			if (masked[k] === '{') depth++
			else if (masked[k] === '}') {
				depth--
				if (depth === 0) {
					closeBrace = k
					break
				}
			}
		}
		if (closeBrace < 0) continue
		const after = masked.slice(closeBrace + 1)
		if (/^[ \t]*\|/.test(after) || /^[ \t]*\r?\n[ \t]*`?[ \t]*\|/.test(after)) {
			return { index: kwIdx, snippet: command.slice(kwIdx, Math.min(command.length, closeBrace + 30)) }
		}
	}
	return null
}

export function findBackslashQuoteInNativeDoubleQuoted(command) {
	const segments = tokenizePowerShell(command)
	for (let i = 0; i < segments.length; i++) {
		const seg = segments[i]
		if (seg.type !== 'code') continue
		if (!/(?:\bpython(?:3(?:\.\d+)?)?\b|\bpy\b|\bnode\b|\bssh\b)/i.test(seg.text)) continue
		if (!/(?:\s|^)(?:-[a-zA-Z]*c|-e|--command|-Command)\s*$/i.test(seg.text)) continue
		const dq = segments[i + 1]
		if (!dq || dq.type !== 'dq') continue

		// In PowerShell backslash never escapes a quote: a typed \" closes the string at that ".
		// If non-operator code immediately follows that close (e.g. hi from "print(\"hi\")"), or
		// another dq is concatenated right after it, the user meant inner quotes inside one string.
		const after = segments[i + 2]
		if (dq.text.slice(1, -1).includes('\\"')) {
			return { index: dq.start, snippet: command.slice(dq.start, Math.min(command.length, dq.start + 120)) }
		}
		if (dq.text.endsWith('\\"') && after && after.type === 'code' && /^[^\s;|)&]/.test(after.text)) {
			return { index: dq.start, snippet: command.slice(dq.start, Math.min(command.length, dq.start + 120)) }
		}
		if (dq.text.endsWith('\\"') && after && after.type === 'dq') {
			return { index: dq.start, snippet: command.slice(dq.start, Math.min(command.length, after.end + 30)) }
		}
	}
	return null
}

export function findCommaFilterArg(command) {
	const maskedKeep = maskPowerShell(command, { keepStrings: true })
	const re = /-Filter\s+("([^"]*)"|'([^']*)'|([^\s|;]+))/gi
	let m
	while ((m = re.exec(maskedKeep)) !== null) {
		const value = m[2] !== undefined ? m[2] : m[3] !== undefined ? m[3] : m[4]
		if (typeof value === 'string' && value.includes(',')) {
			return { index: m.index, value, snippet: m[0] }
		}
	}
	return null
}
