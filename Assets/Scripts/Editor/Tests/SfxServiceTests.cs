using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;

public class SfxServiceTests
{
	private GameObject _root;
	private SfxService _service;
	private AudioClip _clip;

	[SetUp]
	public void SetUp()
	{
		_root = new GameObject("SfxServiceTests");
		_service = _root.AddComponent<SfxService>();
		// EditMode does not invoke MonoBehaviour lifecycle callbacks, so exercise the same awake path explicitly.
		typeof(SfxService).GetMethod("Awake", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(_service, null);
		_clip = AudioClip.Create("SfxServiceTestsClip", 256, 1, 44100, false);
	}

	[TearDown]
	public void TearDown()
	{
		if (_root != null) Object.DestroyImmediate(_root);
		if (_clip != null) Object.DestroyImmediate(_clip);
		_root = null;
		_service = null;
		_clip = null;
	}

	[Test]
	public void Service_BuildsANamedPoolUnderOneRoot()
	{
		Assert.AreSame(_root.transform, _service.transform);
		Assert.AreEqual(SfxService.DefaultVoiceCount, _service.VoiceCount);
		Assert.AreEqual(SfxService.DefaultVoiceCount, _root.GetComponentsInChildren<AudioSource>(true).Length);
		foreach (AudioSource source in _root.GetComponentsInChildren<AudioSource>(true))
		{
			Assert.IsFalse(source.playOnAwake);
			Assert.IsFalse(source.loop);
			Assert.AreEqual(0f, source.spatialBlend);
		}
	}

	[Test]
	public void RegisterClip_EnablesPlay_AndCooldownBlocksTheImmediateDuplicate()
	{
		Assert.IsTrue(_service.RegisterClip(SfxCue.BHover, _clip));
		Assert.IsTrue(_service.IsAvailable(SfxCue.BHover));
		Assert.AreSame(_clip, _service.GetClip(SfxCue.BHover));

		Assert.IsTrue(_service.Play(SfxCue.BHover));
		Assert.IsFalse(_service.Play(SfxCue.BHover), "The interface-level hover guard collapses a same-frame duplicate");
		AudioSource firstVoice = _root.GetComponentInChildren<AudioSource>();
		Assert.AreEqual(_clip, firstVoice.clip);
		Assert.AreEqual(1f, firstVoice.pitch);
		Assert.AreEqual(1f, firstVoice.volume);
	}

	[Test]
	public void Play_WithoutAClipIsASafeNoOp()
	{
		_service.RegisterClip(SfxCue.CA04, null);
		Assert.IsFalse(_service.IsAvailable(SfxCue.CA04));
		Assert.IsFalse(_service.Play(SfxCue.CA04));
		Assert.IsNull(_service.GetClip(SfxCue.CA04));
	}

	[Test]
	public void Play_ClampsPitchAndRejectsInvalidInputWithoutRouting()
	{
		_service.RegisterClip(SfxCue.CA04, _clip);
		Assert.IsTrue(_service.Play(SfxCue.CA04, 2f, 0.001f));
		AudioSource firstVoice = _root.GetComponentInChildren<AudioSource>();
		Assert.AreEqual(SfxService.MinPitch, firstVoice.pitch);
		Assert.AreEqual(1f, firstVoice.volume);

		Assert.IsFalse(_service.Play(SfxCue.CA04, 1f, 0f));
		Assert.IsFalse(_service.Play(SfxCue.CA04, -1f, 1f));
		Assert.IsFalse(_service.Play(SfxCue.CA04, float.NaN, 1f));
		Assert.IsFalse(_service.Play(SfxCue.CA04, 1f, float.NaN));
		Assert.IsFalse(_service.Play((SfxCue)(-1), 1f, 1f));
	}

	[Test]
	public void RegisterClip_RejectsUnknownCuesAndNullClears()
	{
		Assert.IsFalse(_service.RegisterClip((SfxCue)999, _clip));
		Assert.IsNull(_service.GetClip((SfxCue)999));
		Assert.IsTrue(_service.RegisterClip(SfxCue.NT02, _clip));
		Assert.IsTrue(_service.IsAvailable(SfxCue.NT02));
		Assert.IsTrue(_service.RegisterClip(SfxCue.NT02, null));
		Assert.IsFalse(_service.IsAvailable(SfxCue.NT02));
		Assert.IsFalse(_service.Play(SfxCue.NT02));
	}
}

public class SfxFacadeTests
{
	[TearDown]
	public void TearDown()
	{
		Sfx.ResetForTests();
	}

	[Test]
	public void MutedOrSilentFacade_DoesNotCreateService()
	{
		Sfx.ResetForTests();
		Assert.IsNull(SfxService.Me);
		Sfx.Muted = true;
		Assert.IsFalse(Sfx.Play(SfxCue.BHover));
		Assert.IsNull(SfxService.Me);

		Sfx.Muted = false;
		Sfx.MasterVolume = 0f;
		Assert.IsFalse(Sfx.Play(SfxCue.BHover));
		Assert.IsNull(SfxService.Me);
	}

	[Test]
	public void Settings_ClampVolumeRejectNaN_AndResetRestoresDefaults()
	{
		Sfx.MasterVolume = 2f;
		Assert.AreEqual(1f, Sfx.MasterVolume);
		Sfx.MasterVolume = -3f;
		Assert.AreEqual(0f, Sfx.MasterVolume);
		Sfx.MasterVolume = float.NaN;
		Assert.AreEqual(0f, Sfx.MasterVolume);
		Sfx.Muted = true;
		Sfx.ResetForTests();
		Assert.AreEqual(1f, Sfx.MasterVolume);
		Assert.IsFalse(Sfx.Muted);
	}

	[Test]
	public void InvalidCue_DoesNotCreateService()
	{
		Sfx.ResetForTests();
		Assert.IsFalse(Sfx.Play((SfxCue)999));
		Assert.IsFalse(Sfx.IsAvailable((SfxCue)999));
		Assert.IsNull(SfxService.Me);
	}
}

public class SfxEnsureCreatedEditModeTests
{
	private SfxService _created;

	[TearDown]
	public void TearDown()
	{
		// ResetForTests only destroys the Awaken Me instance; drop any transient root this
		// fixture created without going through Awake.
		if (_created != null) Object.DestroyImmediate(_created.gameObject);
		_created = null;
		Sfx.ResetForTests();
	}

	[Test]
	public void EnsureCreated_InEditMode_YieldsATransientRootWithDontSaveFlags()
	{
		Sfx.ResetForTests();
		Assert.IsNull(SfxService.Me);
		_created = SfxService.EnsureCreated();
		Assert.IsNotNull(_created);
		Assert.AreEqual(SfxService.RootName, _created.gameObject.name);
		// HideFlags.DontSave is the contract SceneSave honors, so an editor-mode service root
		// can never be serialized into the open GameScene again.
		Assert.AreEqual(HideFlags.DontSave, _created.gameObject.hideFlags & HideFlags.DontSave);
	}

	[Test]
	public void EnsureCreated_InEditMode_ReusesTheTransientRoot_AndCleansUpWithoutSceneResidue()
	{
		Sfx.ResetForTests();
		_created = SfxService.EnsureCreated();
		SfxService second = SfxService.EnsureCreated();
		Assert.AreSame(_created, second);
		Assert.AreEqual(1, CountTransientServiceRoots());

		Object.DestroyImmediate(_created.gameObject);
		Assert.IsNull(SfxService.Me);
		Assert.AreEqual(0, CountTransientServiceRoots());
		foreach (GameObject sceneRoot in GetOpenSceneRoots())
		{
			Assert.AreNotEqual(SfxService.RootName, sceneRoot.name,
				"The editor-mode service root must not linger in any open scene after cleanup.");
		}
	}

	private static int CountTransientServiceRoots()
	{
		int count = 0;
		foreach (SfxService candidate in Resources.FindObjectsOfTypeAll<SfxService>())
		{
			if (candidate != null && (candidate.gameObject.hideFlags & HideFlags.DontSave) == HideFlags.DontSave) count++;
		}
		return count;
	}

	private static List<GameObject> GetOpenSceneRoots()
	{
		var roots = new List<GameObject>();
		for (int i = 0; i < SceneManager.sceneCount; i++) roots.AddRange(SceneManager.GetSceneAt(i).GetRootGameObjects());
		return roots;
	}
}
