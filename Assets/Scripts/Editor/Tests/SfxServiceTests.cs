using System.Reflection;
using NUnit.Framework;
using UnityEngine;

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
