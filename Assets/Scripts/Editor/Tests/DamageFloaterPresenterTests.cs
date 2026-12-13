using System.Reflection;
using NUnit.Framework;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// EditMode tests for DamageFloaterPresenter's floater-layer reactivation
/// (VISUAL-FIX(2026-12-13)): a scene-disabled FloaterLayer must not silence floaters.
/// Scratch objects live in a preview scene so GameScene stays clean.
/// </summary>
public class DamageFloaterPresenterTests
{
	private const BindingFlags InstanceFlags = BindingFlags.Instance | BindingFlags.NonPublic;

	private Scene _previewScene;
	private DamageFloaterPresenter _presenter;
	private GameObject _layerGo;

	[SetUp]
	public void CreatePresenterInPreviewScene()
	{
		_previewScene = EditorSceneManager.NewPreviewScene();
		GameObject presenterGo = new GameObject("DamageFloaterPresenter");
		SceneManager.MoveGameObjectToScene(presenterGo, _previewScene);
		_layerGo = new GameObject("FloaterLayer", typeof(RectTransform));
		SceneManager.MoveGameObjectToScene(_layerGo, _previewScene);
		_layerGo.transform.SetParent(presenterGo.transform, false);
		_presenter = presenterGo.AddComponent<DamageFloaterPresenter>();
		_presenter.floaterLayer = (RectTransform)_layerGo.transform;
	}

	[TearDown]
	public void ClosePreviewScene()
	{
		_presenter = null;
		_layerGo = null;
		if (_previewScene.IsValid()) EditorSceneManager.ClosePreviewScene(_previewScene);
	}

	// The 2026-10-10 regression: GameScene shipped with FloaterLayer unticked and every
	// floater was parented under it without ever rendering.
	[Test]
	public void EnterCombat_ReenablesSceneDisabledFloaterLayer()
	{
		_layerGo.SetActive(false);
		Assert.IsFalse(_layerGo.activeSelf, "precondition: layer disabled as in the broken scene");

		InvokeEnterCombat();

		Assert.IsTrue(_layerGo.activeSelf, "combat entry must re-enable a scene-disabled layer");
	}

	// Control: the self-heal must not toggle a correctly authored scene.
	[Test]
	public void EnterCombat_LeavesEnabledFloaterLayerEnabled()
	{
		Assert.IsTrue(_layerGo.activeSelf, "precondition: layer enabled");

		InvokeEnterCombat();

		Assert.IsTrue(_layerGo.activeSelf);
		Assert.IsTrue(_layerGo.activeInHierarchy);
	}

	// A disabled ancestor is outside the self-heal's remit (only the scene author can fix
	// it), and re-enabling the layer must not touch that ancestor.
	[Test]
	public void EnterCombat_ReenablesLayerWithoutTouchingDisabledAncestor()
	{
		_layerGo.transform.parent.gameObject.SetActive(false);
		_layerGo.SetActive(false);

		InvokeEnterCombat();

		Assert.IsTrue(_layerGo.activeSelf, "the layer itself is re-enabled");
		Assert.IsFalse(_layerGo.transform.parent.gameObject.activeSelf, "the ancestor is left as authored");
		Assert.IsFalse(_layerGo.activeInHierarchy, "and still hides the layer");
	}

	private void InvokeEnterCombat()
	{
		MethodInfo enterCombat = typeof(DamageFloaterPresenter).GetMethod("EnterCombat", InstanceFlags);
		Assert.IsNotNull(enterCombat, "EnterCombat must exist (VISUAL-FIX(2026-12-13) hook)");
		enterCombat.Invoke(_presenter, null);
	}
}
