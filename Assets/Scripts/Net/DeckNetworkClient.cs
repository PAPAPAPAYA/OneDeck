using System;
using System.Collections;
using System.Text;
using UnityEngine;
using UnityEngine.Networking;

/// <summary>
/// Thin UnityWebRequest wrapper for the OneDeck API (plan §2.2). Payloads are UTF-8 JSON
/// built with JsonUtility from NetDtos.cs. Retries twice (1s/3s backoff) on transport
/// errors / timeouts / 5xx only; 4xx answers are final because the server rejected the
/// request itself (409 username_taken must reach the caller without delay).
/// </summary>
public class DeckNetworkClient : MonoBehaviour
{
	private const float TimeoutSeconds = 10f;
	private const int MaxRetries = 2;
	private static readonly float[] RetryDelaysSeconds = { 1f, 3f };

	/// <summary>Error passed to onFail for HTTP 401 {"error":"unknown_player"}.</summary>
	public const string UnknownPlayerError = "unknown_player";

	[Serializable]
	private class ErrorResponse
	{
		public string error;
	}

	/// <summary>Test seam: when set, replaces the UnityWebRequest round-trip (path, payloadOrQuery, isPost, onOk, onFail).</summary>
	public static Action<string, string, bool, Action<string>, Action<string, long>> RequestOverrideForTests;

	private static DeckNetworkClient me;

	public static DeckNetworkClient Me
	{
		get
		{
			if (me == null)
			{
				GameObject host = new GameObject("DeckNetworkClient");
				me = host.AddComponent<DeckNetworkClient>();
			}
			return me;
		}
	}

	private void Awake()
	{
		if (me != null && me != this)
		{
			Destroy(gameObject);
			return;
		}
		me = this;
		DontDestroyOnLoad(gameObject);
	}

	private void OnDestroy()
	{
		if (me == this) me = null;
	}

	/// <summary>Game version used as the match key on every endpoint (plan §3.3).</summary>
	public static string GameVersion
	{
		get { return Application.version; }
	}

	/// <summary>True when the hidden host object already exists (no lazy creation).</summary>
	public static bool HasInstance
	{
		get { return me != null; }
	}

	public void PostJson(string path, string jsonPayload, Action<string> onOk, Action<string, long> onFail)
	{
		string url = ResolveUrl(path);
		if (url == null)
		{
			onFail?.Invoke("server_disabled", 0);
			return;
		}
		if (RequestOverrideForTests != null)
		{
			RequestOverrideForTests(path, jsonPayload, true, onOk, onFail);
			return;
		}
		string requestPlayerId = ExtractPlayerIdFromJson(jsonPayload);
		StartCoroutine(SendWithRetry(() =>
		{
			UnityWebRequest request = new UnityWebRequest(url, UnityWebRequest.kHttpVerbPOST);
			request.uploadHandler = new UploadHandlerRaw(Encoding.UTF8.GetBytes(jsonPayload ?? string.Empty));
			request.downloadHandler = new DownloadHandlerBuffer();
			request.SetRequestHeader("Content-Type", "application/json");
			return request;
		}, requestPlayerId, onOk, onFail));
	}

	/// <summary>GET path; query is the raw query string (encode values at the call site).</summary>
	public void GetJson(string path, string query, Action<string> onOk, Action<string, long> onFail)
	{
		string url = ResolveUrl(path);
		if (url == null)
		{
			onFail?.Invoke("server_disabled", 0);
			return;
		}
		if (!string.IsNullOrEmpty(query)) url += "?" + query;
		if (RequestOverrideForTests != null)
		{
			RequestOverrideForTests(path, query, false, onOk, onFail);
			return;
		}
		string requestPlayerId = ExtractPlayerIdFromQuery(query);
		StartCoroutine(SendWithRetry(() => UnityWebRequest.Get(url), requestPlayerId, onOk, onFail));
	}

	private static string ResolveUrl(string path)
	{
		ServerConfig config = ServerConfig.Active;
		if (config == null || !config.enabled) return null;
		return config.BaseUrl + path;
	}

	private IEnumerator SendWithRetry(Func<UnityWebRequest> createRequest, string requestPlayerId,
		Action<string> onOk, Action<string, long> onFail)
	{
		long lastStatusCode = 0;
		string lastError = "unknown_error";
		string lastBody = null;
		for (int attempt = 0; attempt <= MaxRetries; attempt++)
		{
			if (attempt > 0) yield return new WaitForSecondsRealtime(RetryDelaysSeconds[attempt - 1]);
			using (UnityWebRequest request = createRequest())
			{
				request.timeout = (int)(TimeoutSeconds * 1000);
				yield return request.SendWebRequest();

				if (request.result == UnityWebRequest.Result.Success)
				{
					onOk?.Invoke(request.downloadHandler != null ? request.downloadHandler.text : string.Empty);
					yield break;
				}
				lastStatusCode = request.responseCode;
				lastError = request.error;
				lastBody = request.downloadHandler != null ? request.downloadHandler.text : null;
				bool retryable = request.result == UnityWebRequest.Result.ConnectionError
					|| (request.result == UnityWebRequest.Result.ProtocolError && request.responseCode >= 500);
				if (!retryable) break;
			}
		}
		onFail?.Invoke(ResolveFailureError(lastStatusCode, lastBody, lastError, requestPlayerId), lastStatusCode);
	}

	/// <summary>
	/// Classifies a failed response. A 401 carrying {"error":"unknown_player"} becomes the
	/// "unknown_player" error (statusCode stays 401) and invalidates the current identity when
	/// this request carried that same playerId.
	/// </summary>
	public static string ResolveFailureError(long statusCode, string responseBody, string transportError, string requestPlayerId)
	{
		if (statusCode == 401 && IsUnknownPlayerResponse(responseBody))
		{
			Debug.LogWarning("[DeckNetworkClient] HTTP 401 unknown_player (request playerId="
				+ (string.IsNullOrEmpty(requestPlayerId) ? "<none>" : requestPlayerId)
				+ ", current playerId=" + (PlayerIdentity.PlayerId ?? "<none>") + ")");
			HandleUnknownPlayer(requestPlayerId);
			return UnknownPlayerError;
		}
		return transportError;
	}

	/// <summary>True when the body is the server's {"error":"unknown_player"} shape.</summary>
	public static bool IsUnknownPlayerResponse(string responseBody)
	{
		if (string.IsNullOrEmpty(responseBody)) return false;
		try
		{
			ErrorResponse parsed = JsonUtility.FromJson<ErrorResponse>(responseBody);
			return parsed != null && parsed.error == UnknownPlayerError;
		}
		catch (Exception)
		{
			return false;
		}
	}

	/// <summary>
	/// Invalidates the active identity only when this request carried the same playerId; stale
	/// failures from an old identity never wipe a newly registered account.
	/// </summary>
	public static void HandleUnknownPlayer(string requestPlayerId)
	{
		if (string.IsNullOrEmpty(requestPlayerId)) return;
		string currentPlayerId = PlayerIdentity.PlayerId;
		if (string.IsNullOrEmpty(currentPlayerId) || currentPlayerId != requestPlayerId) return;
		PlayerIdentity.InvalidateCurrentEnvironment();
		PlayerIdentity.RaiseRegistrationInputNeededIfNeeded();
	}

	/// <summary>Reads the top-level playerId of a JSON payload (null when absent or unparseable).</summary>
	public static string ExtractPlayerIdFromJson(string json)
	{
		int valueStart;
		int valueLength;
		string value;
		return TryFindTopLevelPlayerId(json, out valueStart, out valueLength, out value)
			? value
			: null;
	}

	/// <summary>Reads the playerId query parameter (null when absent).</summary>
	public static string ExtractPlayerIdFromQuery(string query)
	{
		if (string.IsNullOrEmpty(query)) return null;
		string[] parts = query.Split('&');
		for (int i = 0; i < parts.Length; i++)
		{
			string part = parts[i];
			int equals = part.IndexOf('=');
			string key = equals >= 0 ? part.Substring(0, equals) : part;
			if (key != "playerId") continue;
			string value = equals >= 0 ? part.Substring(equals + 1) : string.Empty;
			return UnityWebRequest.UnEscapeURL(value);
		}
		return null;
	}

	/// <summary>
	/// Rewrites the top-level playerId field of a JSON payload to <paramref name="playerId"/>,
	/// leaving every other field untouched. Returns the input unchanged when the payload has no
	/// playerId field or already carries that value.
	/// </summary>
	public static string RewritePlayerIdInJson(string json, string playerId)
	{
		if (string.IsNullOrEmpty(json) || string.IsNullOrEmpty(playerId)) return json;
		int valueStart;
		int valueLength;
		string existing;
		if (!TryFindTopLevelPlayerId(json, out valueStart, out valueLength, out existing)) return json;
		if (existing == playerId) return json;
		string escaped = EscapeJsonString(playerId);
		return json.Substring(0, valueStart) + escaped
			+ json.Substring(valueStart + valueLength);
	}

	/// <summary>Locates the top-level string playerId property so nested objects are never rewritten.</summary>
	private static bool TryFindTopLevelPlayerId(string json, out int valueStart, out int valueLength, out string value)
	{
		valueStart = -1;
		valueLength = 0;
		value = null;
		if (string.IsNullOrEmpty(json)) return false;
		int i = 0;
		int n = json.Length;
		while (i < n && char.IsWhiteSpace(json[i])) i++;
		if (i >= n || json[i] != '{') return false;
		i++;
		int depth = 1;
		while (i < n && depth > 0)
		{
			char c = json[i];
			if (c == '"')
			{
				int stringStart = i;
				int stringEnd = SkipJsonString(json, stringStart);
				if (stringEnd < 0) return false;
				int j = stringEnd + 1;
				while (j < n && char.IsWhiteSpace(json[j])) j++;
				if (depth == 1 && j < n && json[j] == ':')
				{
					string key = UnescapeJsonString(json, stringStart + 1, stringEnd - stringStart - 1);
					int v = j + 1;
					while (v < n && char.IsWhiteSpace(json[v])) v++;
					if (key == "playerId" && v < n && json[v] == '"')
					{
						int end = SkipJsonString(json, v);
						if (end < 0) return false;
						valueStart = v + 1;
						valueLength = end - valueStart;
						value = UnescapeJsonString(json, valueStart, valueLength);
						return true;
					}
				}
				i = stringEnd + 1;
				continue;
			}
			if (c == '{' || c == '[') depth++;
			else if (c == '}' || c == ']') depth--;
			i++;
		}
		return false;
	}

	/// <summary>Returns the index of the closing quote of the JSON string starting at <paramref name="quoteIndex"/>, or -1.</summary>
	private static int SkipJsonString(string json, int quoteIndex)
	{
		int i = quoteIndex + 1;
		int n = json.Length;
		while (i < n)
		{
			char c = json[i];
			if (c == '\\') { i += 2; continue; }
			if (c == '"') return i;
			i++;
		}
		return -1;
	}

	private static string UnescapeJsonString(string json, int start, int length)
	{
		StringBuilder sb = new StringBuilder(length);
		int end = start + length;
		for (int i = start; i < end; i++)
		{
			char c = json[i];
			if (c != '\\' || i + 1 >= end)
			{
				sb.Append(c);
				continue;
			}
			char escaped = json[++i];
			switch (escaped)
			{
				case '"': sb.Append('"'); break;
				case '\\': sb.Append('\\'); break;
				case '/': sb.Append('/'); break;
				case 'b': sb.Append('\b'); break;
				case 'f': sb.Append('\f'); break;
				case 'n': sb.Append('\n'); break;
				case 'r': sb.Append('\r'); break;
				case 't': sb.Append('\t'); break;
				case 'u':
					if (i + 4 < end)
					{
						int code;
						if (int.TryParse(json.Substring(i + 1, 4),
							System.Globalization.NumberStyles.HexNumber,
							System.Globalization.CultureInfo.InvariantCulture, out code))
						{
							sb.Append((char)code);
							i += 4;
						}
						else sb.Append('u');
					}
					else sb.Append('u');
					break;
				default: sb.Append(escaped); break;
			}
		}
		return sb.ToString();
	}

	private static string EscapeJsonString(string value)
	{
		StringBuilder sb = new StringBuilder(value.Length + 8);
		foreach (char c in value)
		{
			switch (c)
			{
				case '"': sb.Append("\\\""); break;
				case '\\': sb.Append("\\\\"); break;
				case '\n': sb.Append("\\n"); break;
				case '\r': sb.Append("\\r"); break;
				case '\t': sb.Append("\\t"); break;
				default: sb.Append(c); break;
			}
		}
		return sb.ToString();
	}
}
