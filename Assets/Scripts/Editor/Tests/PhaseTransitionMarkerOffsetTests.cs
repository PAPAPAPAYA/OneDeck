using System;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Runtime.ExceptionServices;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Guards against PhaseTransitionDriver baking runtime page-shifted marker positions into
/// GameScene.unity or leaving them offset on teardown:
/// 1) runtime driver GameObject is HideFlags.DontSave;
/// 2) ApplyWorldOffset(false) / OnDisable / OnDestroy restore exact captured base localPositions
///    even after CombatUXManager.me has already been cleared during teardown;
/// 3) sceneSaving temporarily restores unshifted localPositions so SaveScene serializes the base
///    scene layout, then re-applies the live runtime offset afterwards.
/// </summary>
public class PhaseTransitionMarkerOffsetTests
{
	private const string GameScenePath = "Assets/Scenes/GameScene.unity";

	private System.Collections.Generic.List<string> _previouslyLoadedScenePaths;
	private Scene _sandboxScene;
	private bool _sandboxSaved;
	private string _sandboxAssetPath;
	private CombatUXManager _prevCombatUx;
	private AttackAnimationManager _prevAttackMe;
	private PhaseTransitionDriver _prevDriverMe;

	[SetUp]
	public void SetUp()
	{
		_prevCombatUx = CombatUXManager.me;
		_prevAttackMe = AttackAnimationManager.me;
		_prevDriverMe = PhaseTransitionDriver.Me;

		_previouslyLoadedScenePaths = new System.Collections.Generic.List<string>();
		for (int i = 0; i < SceneManager.sceneCount; i++)
		{
			var s = SceneManager.GetSceneAt(i);
			if (s.IsValid() && s.isLoaded && !string.IsNullOrEmpty(s.path))
				_previouslyLoadedScenePaths.Add(s.path);
		}

		// Single replaces UTF's unsaved untitled scene (NewScene(Additive) throws when one exists)
		// and leaves no other scene open to be dirtied by marker edits.
		_sandboxScene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
		SceneManager.SetActiveScene(_sandboxScene);
		_sandboxSaved = false;
		_sandboxAssetPath = null;
	}

	[TearDown]
	public void TearDown()
	{
		CombatUXManager.me = _prevCombatUx;
		AttackAnimationManager.me = _prevAttackMe;
		SetMe(_prevDriverMe);

		// Unity cannot CloseScene the only open scene; switching Single to GameScene closes the
		// sandbox scene cleanly (discarding unsaved test objects without a Save-As modal).
		if (_previouslyLoadedScenePaths.Count > 0)
			EditorSceneManager.OpenScene(_previouslyLoadedScenePaths[0], OpenSceneMode.Single);
		else
			EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

		if (_sandboxSaved && !string.IsNullOrEmpty(_sandboxAssetPath))
		{
			AssetDatabase.DeleteAsset(_sandboxAssetPath);
			_sandboxSaved = false;
		}

		for (int i = 1; i < _previouslyLoadedScenePaths.Count; i++)
			EditorSceneManager.OpenScene(_previouslyLoadedScenePaths[i], OpenSceneMode.Additive);

		for (int i = 0; i < SceneManager.sceneCount; i++)
		{
			var s = SceneManager.GetSceneAt(i);
			if (s.IsValid() && s.isLoaded && !string.IsNullOrEmpty(s.path))
				Assert.IsFalse(s.isDirty, "Test must not leave named scene dirty: " + s.path);
		}
	}

	[Test]
	public void EnsureCreated_RuntimeDriverObjectIsNotSavable()
	{
		SetMe(null);
		PhaseTransitionDriver.EnsureCreated();
		var created = FindSandboxDrivers();
		Assert.AreEqual(1, created.Length, "EnsureCreated must create one PhaseTransitionDriver");
		var driver = created[0];
		Assert.AreNotEqual(0, (int)(driver.gameObject.hideFlags & HideFlags.DontSave),
			"Runtime-created driver must carry HideFlags.DontSave so SaveScene cannot persist it into GameScene");

		// EditMode does not call Awake on plain MonoBehaviours; invoke once to set Me like Play mode.
		InvokePrivate(driver, "Awake");
		PhaseTransitionDriver.EnsureCreated();
		Assert.AreEqual(1, FindSandboxDrivers().Length, "EnsureCreated must stay idempotent once Awake ran");
	}

	[Test]
	public void ApplyWorldOffset_ToggleAndTeardown_RestoreExactBaseLocalPositions()
	{
		var rig = new MarkerRig(_sandboxScene);
		GameObject driverGo;
		var driver = CreateConfiguredDriver(out driverGo, 10f);

		InvokePrivate(driver, "ApplyWorldOffset", true);
		float shiftY = GetPrivateFloat(driver, "_combatPageY") - GetPrivateFloat(driver, "_shopPageY");
		Assert.Greater(Mathf.Abs(shiftY), 0.01f, "Configured driver must shift markers by a non-zero page offset");
		rig.AssertWorldYShifted(shiftY);

		// Teardown order in real phase teardown is not guaranteed: CombatUXManager.me can already
		// be null when the driver disables. Offset removal must not depend on the UX singleton.
		CombatUXManager.me = null;
		InvokePrivate(driver, "ApplyWorldOffset", false);
		rig.AssertExactBaseLocalPositions("ApplyWorldOffset(false)");
		Assert.IsFalse(GetPrivateBool(driver, "_offsetApplied"), "_offsetApplied must clear after restore");

		// Disabling / destroying the driver while offset is applied must also restore exact bases.
		CombatUXManager.me = rig.Ux;
		InvokePrivate(driver, "ApplyWorldOffset", true);
		rig.AssertWorldYShifted(shiftY);
		InvokePrivate(driver, "OnDisable");
		rig.AssertExactBaseLocalPositions("OnDisable");
		Assert.IsFalse(GetPrivateBool(driver, "_offsetApplied"), "OnDisable must clear _offsetApplied");

		InvokePrivate(driver, "ApplyWorldOffset", true);
		rig.AssertWorldYShifted(shiftY);
		InvokePrivate(driver, "OnDestroy");
		rig.AssertExactBaseLocalPositions("OnDestroy");
	}

	[Test]
	public void SceneSave_WhileOffsetApplied_WritesBasePositionsAndKeepsRuntimeShifted()
	{
		_sandboxAssetPath = "Assets/Temp_PhaseTransitionMarkerOffset_" + Guid.NewGuid().ToString("N") + ".unity";
		Assert.IsTrue(EditorSceneManager.SaveScene(_sandboxScene, _sandboxAssetPath),
			"Initial sandbox scene save must succeed");
		_sandboxSaved = true;
		_sandboxScene = SceneManager.GetSceneByPath(_sandboxAssetPath);
		SceneManager.SetActiveScene(_sandboxScene);

		var rig = new MarkerRig(_sandboxScene);

		// Production creation path so hideFlags / naming match the real runtime object.
		SetMe(null);
		PhaseTransitionDriver.EnsureCreated();
		var created = FindSandboxDrivers();
		Assert.AreEqual(1, created.Length, "EnsureCreated must create one PhaseTransitionDriver");
		var driver = created[0];
		// Editor SaveScene hook registration goes through OnEnable when implemented.
		InvokeOptionalPrivate(driver, "OnEnable");
		SetPrivateFloat(driver, "_pageH", 10f);
		SetPrivateFloat(driver, "_shopPageY", 0f);
		SetPrivateFloat(driver, "_combatPageY", 20f);
		SetPrivateFloat(driver, "_selectionPageY", 10f);
		SetPrivate(driver, "_selectionPageMode", true);
		SetPrivate(driver, "_offsetApplied", false);

		InvokePrivate(driver, "ApplyWorldOffset", true);
		float shiftY = GetPrivateFloat(driver, "_combatPageY") - GetPrivateFloat(driver, "_shopPageY");
		rig.AssertWorldYShifted(shiftY);

		Assert.IsTrue(EditorSceneManager.SaveScene(_sandboxScene, _sandboxAssetPath),
			"SaveScene while offset applied must succeed");

		string fullPath = Path.GetFullPath(_sandboxAssetPath);
		string yaml = File.ReadAllText(fullPath);

		for (int i = 0; i < rig.Markers.Length; i++)
		{
			Vector3 b = rig.BaseLocal[i];
			string expectedLine = "m_LocalPosition: {x: " + Fmt(b.x) + ", y: " + Fmt(b.y) + ", z: " + Fmt(b.z) + "}";
			Assert.IsTrue(yaml.Contains(expectedLine),
				"Saved scene file must serialize unshifted localPosition for marker " + i + " (" + expectedLine + ")");

			float shiftedWorldY = rig.BaseWorld[i].y + shiftY;
			Assert.AreEqual(shiftedWorldY, rig.Markers[i].position.y, 0.001f,
				"Live marker " + i + " must stay shifted in Play after scene save completes");
		}

		Assert.IsFalse(yaml.Contains("m_Name: PhaseTransitionDriver"),
			"Saved scene file must not embed the runtime-created PhaseTransitionDriver GameObject");
	}

	[Test]
	public void GameScene_WiresAllNinePhaseTransitionMarkers()
	{
		// Production scene wiring proof (Testing_Realism_Guide rule 1/2): all 9 marker references
		// that ShiftWorldMarkers moves must exist and be wired in GameScene.unity.
		var gameScene = SceneManager.GetSceneByPath(GameScenePath);
		bool openedHere = false;
		if (!gameScene.IsValid() || !gameScene.isLoaded)
		{
			gameScene = EditorSceneManager.OpenScene(GameScenePath, OpenSceneMode.Additive);
			openedHere = true;
		}

		try
		{
			CombatUXManager sceneUx = null;
			AttackAnimationManager sceneAtk = null;
			foreach (var ux in UnityEngine.Object.FindObjectsByType<CombatUXManager>(FindObjectsSortMode.None))
			{
				if (ux.gameObject.scene == gameScene) { sceneUx = ux; break; }
			}
			foreach (var atk in UnityEngine.Object.FindObjectsByType<AttackAnimationManager>(FindObjectsSortMode.None))
			{
				if (atk.gameObject.scene == gameScene) { sceneAtk = atk; break; }
			}

			Assert.IsNotNull(sceneUx, "GameScene must contain a CombatUXManager");
			Assert.IsNotNull(sceneAtk, "GameScene must contain an AttackAnimationManager");
			Assert.IsNotNull(sceneUx.physicalCardDeckPos);
			Assert.IsNotNull(sceneUx.physicalCardRevealPos);
			Assert.IsNotNull(sceneUx.showPos);
			Assert.IsNotNull(sceneUx.gravePosition);
			Assert.IsNotNull(sceneUx.physicalCardNewTempCardPos);
			Assert.IsNotNull(sceneUx.statusEffectConsumePos);
			Assert.IsNotNull(sceneUx.deckFocusTargetPos);
			Assert.IsNotNull(sceneAtk.enemyTargetPos);
			Assert.IsNotNull(sceneAtk.playerTargetPos);
			Assert.IsFalse(gameScene.isDirty, "Wiring-only inspection must not dirty GameScene");
		}
		finally
		{
			if (openedHere && gameScene.IsValid() && gameScene.isLoaded)
				EditorSceneManager.CloseScene(gameScene, true);
		}
	}

	private static string Fmt(float v)
	{
		return v.ToString("0.###", CultureInfo.InvariantCulture);
	}

	private PhaseTransitionDriver CreateConfiguredDriver(out GameObject go, float pageH)
	{
		go = new GameObject("PhaseTransitionMarkerOffsetTests_Driver");
		SceneManager.MoveGameObjectToScene(go, _sandboxScene);
		go.SetActive(false);
		var driver = go.AddComponent<PhaseTransitionDriver>();
		// Keep inactive in EditMode; tests invoke private entry points explicitly.
		go.hideFlags = HideFlags.HideInHierarchy;
		SetPrivateFloat(driver, "_pageH", pageH);
		SetPrivateFloat(driver, "_shopPageY", 0f);
		SetPrivateFloat(driver, "_combatPageY", pageH * 2f);
		SetPrivateFloat(driver, "_selectionPageY", pageH);
		SetPrivate(driver, "_selectionPageMode", true);
		SetPrivate(driver, "_offsetApplied", false);
		SetMe(driver);
		return driver;
	}

	private sealed class MarkerRig
	{
		public readonly CombatUXManager Ux;
		public readonly AttackAnimationManager Atk;
		public readonly Transform[] Markers = new Transform[9];
		public readonly Vector3[] BaseLocal = new Vector3[9];
		public readonly Vector3[] BaseWorld = new Vector3[9];

		public MarkerRig(Scene scene)
		{
			var rootGo = new GameObject("PhaseTransitionMarkerOffsetTests_Root");
			SceneManager.MoveGameObjectToScene(rootGo, scene);
			rootGo.transform.position = new Vector3(3f, -4f, 0.5f);

			var uxGo = new GameObject("PhaseTransitionMarkerOffsetTests_UX");
			SceneManager.MoveGameObjectToScene(uxGo, scene);
			Ux = uxGo.AddComponent<CombatUXManager>();

			var atkGo = new GameObject("PhaseTransitionMarkerOffsetTests_Attack");
			SceneManager.MoveGameObjectToScene(atkGo, scene);
			Atk = atkGo.AddComponent<AttackAnimationManager>();

			for (int i = 0; i < Markers.Length; i++)
			{
				var mGo = new GameObject("Marker" + i);
				mGo.transform.SetParent(rootGo.transform, false);
				mGo.transform.localPosition = new Vector3(11.25f + i, -2.5f - i * 0.75f, 5f + i * 0.5f);
				Markers[i] = mGo.transform;
				BaseLocal[i] = mGo.transform.localPosition;
				BaseWorld[i] = mGo.transform.position;
			}

			Ux.physicalCardDeckPos = Markers[0];
			Ux.physicalCardRevealPos = Markers[1];
			Ux.showPos = Markers[2];
			Ux.gravePosition = Markers[3];
			Ux.physicalCardNewTempCardPos = Markers[4];
			Ux.statusEffectConsumePos = Markers[5];
			Ux.deckFocusTargetPos = Markers[6];
			Atk.enemyTargetPos = Markers[7];
			Atk.playerTargetPos = Markers[8];

			CombatUXManager.me = Ux;
			AttackAnimationManager.me = Atk;
		}

		public void AssertWorldYShifted(float shiftY)
		{
			for (int i = 0; i < Markers.Length; i++)
			{
				Assert.AreEqual(BaseWorld[i].y + shiftY, Markers[i].position.y, 0.001f,
					"Marker " + i + " world Y must shift by the page offset");
				Assert.AreEqual(BaseLocal[i].x, Markers[i].localPosition.x, 0.0001f,
					"Marker " + i + " local X must not change");
			}
		}

		public void AssertExactBaseLocalPositions(string stage)
		{
			for (int i = 0; i < Markers.Length; i++)
			{
				Assert.AreEqual(BaseLocal[i], Markers[i].localPosition,
					stage + " must restore exact captured localPosition on marker " + i);
			}
		}
	}

	private PhaseTransitionDriver[] FindSandboxDrivers()
	{
		// FindObjectsByType skips HideFlags.DontSave objects; FindObjectsOfTypeAll includes them.
		var all = UnityEngine.Resources.FindObjectsOfTypeAll<PhaseTransitionDriver>();
		var list = new System.Collections.Generic.List<PhaseTransitionDriver>();
		foreach (var d in all)
			if (d != null && d.gameObject.scene == _sandboxScene)
				list.Add(d);
		return list.ToArray();
	}

	private static void SetMe(PhaseTransitionDriver value)
	{
		typeof(PhaseTransitionDriver).GetProperty("Me", BindingFlags.Static | BindingFlags.Public)
			.GetSetMethod(true).Invoke(null, new object[] { value });
	}

	private static void SetPrivate(object target, string fieldName, object value)
	{
		var f = target.GetType().GetField(fieldName, BindingFlags.Instance | BindingFlags.NonPublic);
		Assert.IsNotNull(f, "Missing private field: " + fieldName);
		f.SetValue(target, value);
	}

	private static void SetPrivateFloat(object target, string fieldName, float value)
	{
		SetPrivate(target, fieldName, value);
	}

	private static float GetPrivateFloat(object target, string fieldName)
	{
		var f = target.GetType().GetField(fieldName, BindingFlags.Instance | BindingFlags.NonPublic);
		Assert.IsNotNull(f, "Missing private field: " + fieldName);
		return (float)f.GetValue(target);
	}

	private static bool GetPrivateBool(object target, string fieldName)
	{
		var f = target.GetType().GetField(fieldName, BindingFlags.Instance | BindingFlags.NonPublic);
		Assert.IsNotNull(f, "Missing private field: " + fieldName);
		return (bool)f.GetValue(target);
	}

	private static void InvokeOptionalPrivate(object target, string methodName, params object[] args)
	{
		var m = target.GetType().GetMethod(methodName, BindingFlags.Instance | BindingFlags.NonPublic);
		if (m == null) return;
		try
		{
			m.Invoke(target, args);
		}
		catch (TargetInvocationException tie) when (tie.InnerException != null)
		{
			ExceptionDispatchInfo.Capture(tie.InnerException).Throw();
		}
	}

	private static void InvokePrivate(object target, string methodName, params object[] args)
	{
		var m = target.GetType().GetMethod(methodName, BindingFlags.Instance | BindingFlags.NonPublic);
		Assert.IsNotNull(m, "Missing private method on " + target.GetType().Name + ": " + methodName);
		try
		{
			m.Invoke(target, args);
		}
		catch (TargetInvocationException tie) when (tie.InnerException != null)
		{
			ExceptionDispatchInfo.Capture(tie.InnerException).Throw();
		}
	}
}
