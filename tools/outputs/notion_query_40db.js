// Status: active
// Evidence: docs/ConsistencyTool.md; tools/check_consistency.py

// Query the 4.0 card database via the official Notion MCP (OAuth token from kimi cache).
// Usage: node notion_query_40db.js
const fs = require("fs");
const path = require("path");

const DB_ID = "3c7827b8-c3c1-8002-8b45-000bc02fa836"; // 4.0 card database
const OUT = path.join(__dirname, "notion_40db_rows.json");

const CRED = "C:/Users/damen/.kimi-code/credentials/mcp";
const TOK_FILE = path.join(CRED, "notion-c4e3b68fbe50d678f30d0e3b-tokens.json");
const CLIENT_FILE = path.join(CRED, "notion-c4e3b68fbe50d678f30d0e3b-client.json");
const TOKEN_URL = "https://mcp.notion.com/token";
const MCP_URL = "https://mcp.notion.com/mcp";

function readJson(p) {
	return JSON.parse(fs.readFileSync(p, "utf-8").replace(/^\uFEFF/, ""));
}

async function refreshToken() {
	const tok = readJson(TOK_FILE);
	const client = readJson(CLIENT_FILE);
	const body = new URLSearchParams({
		grant_type: "refresh_token",
		refresh_token: tok.refresh_token,
		client_id: client.client_id,
	});
	const resp = await fetch(TOKEN_URL, {
		method: "POST",
		headers: { "Content-Type": "application/x-www-form-urlencoded" },
		body,
	});
	if (!resp.ok) throw new Error("token refresh failed: HTTP " + resp.status);
	const fresh = await resp.json();
	tok.access_token = fresh.access_token;
	if (fresh.refresh_token) tok.refresh_token = fresh.refresh_token;
	tok.expires_in = fresh.expires_in;
	fs.writeFileSync(TOK_FILE, JSON.stringify(tok, null, 2), "utf-8");
	return fresh.access_token;
}

async function rpc(method, params, sessionId, access) {
	const headers = {
		"Content-Type": "application/json",
		"Accept": "application/json, text/event-stream",
		"Authorization": "Bearer " + access,
	};
	if (sessionId) headers["mcp-session-id"] = sessionId;
	const resp = await fetch(MCP_URL, {
		method: "POST",
		headers,
		body: JSON.stringify({ jsonrpc: "2.0", id: 1, method, params }),
	});
	const sid = resp.headers.get("mcp-session-id");
	const text = await resp.text();
	const ct = resp.headers.get("content-type") || "";
	// An expired token answers 401 with an empty body; JSON.parse("") used to
	// surface as a bare "Unexpected end of JSON input" that the auth-retry
	// regex in the caller could never match (hit 2026-11-29). Name HTTP auth
	// failures before any parsing so the refresh-and-retry path actually fires.
	if (resp.status === 401 || resp.status === 403) {
		throw new Error("auth error: HTTP " + resp.status + " " + (text || "(empty body)").slice(0, 200));
	}
	let payload;
	try {
		if (ct.includes("text/event-stream")) {
			const dataLines = text.split("\n").filter(l => l.startsWith("data: ")).map(l => l.slice(6));
			if (!dataLines.length || !dataLines[dataLines.length - 1]) {
				throw new Error("empty SSE payload (HTTP " + resp.status + ")");
			}
			payload = JSON.parse(dataLines[dataLines.length - 1]);
		} else {
			if (!text) throw new Error("empty body (HTTP " + resp.status + ")");
			payload = JSON.parse(text);
		}
	} catch (e) {
		if (/auth error/.test(e.message)) throw e;
		throw new Error("non-JSON response (HTTP " + resp.status + ", " + (ct || "no content-type") + "): " + (text || e.message).slice(0, 200));
	}
	return { sid, payload, status: resp.status };
}

async function run(access) {
	const init = await rpc("initialize", {
		protocolVersion: "2025-06-18",
		capabilities: {},
		clientInfo: { name: "zcode-40db-query", version: "1.0" },
	}, null, access);
	if (init.payload.error) throw new Error("initialize failed: " + JSON.stringify(init.payload.error));
	const sid = init.sid;
	await rpc("notifications/initialized", {}, sid, access);

	// The MCP answers in plain text rather than JSON when the workspace is rate
	// limited or the session is refused; surface what it actually said instead of
	// a bare "Unexpected token".
	function parseJsonResponse(text, label) {
		try {
			return JSON.parse(text);
		} catch (e) {
			const head = (text || "").replace(/\s+/g, " ").trim().slice(0, 200);
			throw new Error(label + " returned non-JSON (usually an MCP rate limit or a refused "
				+ "session): " + head);
		}
	}

	// View mode on the default table view instead of SQL mode: it draws no hourly
	// Query Data Source (SQL) quota, returns number columns (ATK, ExtraATKTimes)
	// intact without NULLing them, and paginates by cursor (unordered SQL
	// LIMIT/OFFSET dropped GRAVE_HEXER and duplicated UTILITY_OPTION_1 on 2026-12-27).
	const VIEW_URL = "view://3c7827b8-c3c1-80cf-b579-000ce0d4127d";
	const PAGE = 100;
	const MAX_PAGES = 50;
	const KEYS = ["CARD_TYPE_ID", "中文名", "rarity", "ATK", "card desc", "tag", "状态", "Unity 配置状态", "生物", "utility", "ExtraATKTimes"];
	function unesc(s) {
		if (typeof s !== "string") return s;
		return s.replace(/\\([^A-Za-z0-9\\])/g, "$1").replace(/<br\s*\/>/g, "\n");
	}
	let all = [];
	let startCursor;
	for (let pageNum = 1; pageNum <= MAX_PAGES; pageNum++) {
		const data = { view_url: VIEW_URL, mode: "view", page_size: PAGE };
		if (startCursor) data.start_cursor = startCursor;
		const call = await rpc("tools/call", {
			name: "notion-query-data-sources",
			arguments: { data },
		}, sid, access);
		if (call.payload.error) throw new Error("query failed: " + JSON.stringify(call.payload.error));
		if (call.payload.result && call.payload.result.isError) {
			throw new Error("query tool error: " + (call.payload.result.content || []).map(c => c.text || "").join("\n").slice(0, 300));
		}
		const text = (call.payload.result && call.payload.result.content || [])
			.map(c => c.text || "").join("\n");
		const page = parseJsonResponse(text, "Notion view query");
		const batch = page.results || [];
		console.log("page " + pageNum + " rows=" + batch.length + " has_more=" + page.has_more);
		for (const raw of batch) {
			const row = {};
			for (const k of KEYS) {
				let v = raw[k] === undefined ? null : raw[k];
				if (k === "tag" && v !== null) {
					const parsed = typeof v === "string" ? JSON.parse(unesc(v)) : v;
					v = JSON.stringify(parsed);
				} else if (k === "ATK" || k === "ExtraATKTimes") {
					v = (v === null || v === "") ? null : Number(v);
					if (v !== null && !Number.isInteger(v)) throw new Error("non-integer " + k + ": " + v);
				} else if (k === "utility") {
					v = (v === null || v === "") ? null : String(v);
				} else {
					v = unesc(v);
				}
				row[k] = v;
			}
			all.push(row);
		}
		if (!page.has_more) break;
		if (!page.next_cursor) throw new Error("page " + pageNum + " has_more=true but missing next_cursor");
		startCursor = page.next_cursor;
		if (pageNum === MAX_PAGES) throw new Error("view pagination exceeded MAX_PAGES=" + MAX_PAGES);
	}
	// Never overwrite a last-known-good snapshot with partial or duplicated rows.
	if (!all.length) throw new Error("view query returned 0 rows - refusing to overwrite snapshot");
	const seen = new Set();
	for (const r of all) {
		const cid = typeof r.CARD_TYPE_ID === "string" ? r.CARD_TYPE_ID.trim() : "";
		if (!cid) throw new Error("row with empty CARD_TYPE_ID (" + r["中文名"] + ") - refusing to write snapshot");
		if (seen.has(cid)) throw new Error("duplicate CARD_TYPE_ID " + cid + " - refusing to write snapshot");
		seen.add(cid);
	}
	all.sort((a, b) => (a.CARD_TYPE_ID < b.CARD_TYPE_ID ? -1 : a.CARD_TYPE_ID > b.CARD_TYPE_ID ? 1 : 0));
	const merged = JSON.stringify({ results: all, has_more: false, total: all.length });
	fs.writeFileSync(OUT, merged, "utf-8");
	console.log("RESULT rows:", all.length);
}

(async () => {
	try {
		let access = readJson(TOK_FILE).access_token;
		try {
			await run(access);
		} catch (e) {
			if (/auth|401|unauthorized|invalid_token/i.test(e.message)) {
				console.log("auth error, refreshing token and retrying...");
				access = await refreshToken();
				await run(access);
			} else {
				throw e;
			}
		}
	} catch (e) {
		console.log("FAILED:", e.message);
		process.exit(1);
	}
})();
