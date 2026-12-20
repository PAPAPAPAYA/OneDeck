using DefaultNamespace.Managers;
using UnityEditor;

/// <summary>
/// Closes the runtime trace before the editor tears down Play Mode. The runtime also
/// listens to Application.quitting; Shutdown is idempotent so both exits can race.
/// </summary>
[InitializeOnLoad]
internal static class PlayModeTraceEditorBridge
{
	static PlayModeTraceEditorBridge()
	{
		EditorApplication.playModeStateChanged -= OnPlayModeStateChanged;
		EditorApplication.playModeStateChanged += OnPlayModeStateChanged;
	}

	private static void OnPlayModeStateChanged(PlayModeStateChange state)
	{
		if (state == PlayModeStateChange.ExitingPlayMode) PlayModeTrace.Shutdown("editor-exiting-playmode");
	}
}
