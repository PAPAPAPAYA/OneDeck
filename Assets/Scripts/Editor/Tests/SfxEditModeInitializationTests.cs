using System;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;

/// <summary>
/// EditMode regression for the EnsureCreated service state: Awake never runs in edit mode, so the
/// transient root must still carry a catalog-sized clip map and a consistently sized voice pool,
/// and every entry point must degrade to a deterministic no-op instead of indexing short arrays.
/// </summary>
public class SfxEditModeInitializationTests
{
	private const BindingFlags PrivateInstance = BindingFlags.Instance | BindingFlags.NonPublic;

	private SfxService _service;

	[SetUp]
	public void SetUp()
	{
		// A leftover root from another fixture must never leak its state into these assertions.
		Sfx.ResetForTests();
		_service = SfxService.EnsureCreated();
	}

	[TearDown]
	public void TearDown()
	{
		if (_service != null) UnityEngine.Object.DestroyImmediate(_service.gameObject);
		_service = null;
		Sfx.ResetForTests();
	}

	[Test]
	public void EnsureCreated_InEditMode_BuildsACatalogSizedClipMapAndAConsistentEmptyVoicePool()
	{
		Assert.IsNotNull(_service);
		AudioClip[] clips = ReadField<AudioClip[]>("_clips");
		Assert.IsNotNull(clips);
		Assert.AreEqual(SfxCatalog.Count, clips.Length);
		Assert.AreEqual(_service.VoiceCount, ReadArrayLength("_voices"));
		Assert.AreEqual(_service.VoiceCount, ReadArrayLength("_voiceCues"));
		Assert.AreEqual(_service.VoiceCount, ReadArrayLength("_busy"));
	}

	[Test]
	public void TryPlay_EveryCatalogCue_NeverThrows_AndStaysADeterministicNoOp()
	{
		foreach (SfxCueInfo info in SfxCatalog.All)
		{
			SfxPlaybackResult result = _service.TryPlay(info.Cue);
			Assert.AreEqual(SfxPlayStatus.InvalidRequest, result.Status, info.Id);
			Assert.IsFalse(result.Played, info.Id);
		}
	}

	[Test]
	public void TryPlay_OutOfRangeCues_NeverThrows()
	{
		Assert.AreEqual(SfxPlayStatus.InvalidRequest, _service.TryPlay((SfxCue)(-1)).Status);
		Assert.AreEqual(SfxPlayStatus.InvalidRequest, _service.TryPlay((SfxCue)999).Status);
	}

	[Test]
	public void Facade_Play_EveryCatalogCue_NeverThrows_AndNeverPromotesTheEditModeRootToMe()
	{
		foreach (SfxCueInfo info in SfxCatalog.All)
			Assert.IsFalse(Sfx.Play(info.Cue), info.Id);
		Assert.IsNull(SfxService.Me, "The edit-mode facade path must keep the transient root out of the runtime Me slot.");
	}

	[Test]
	public void ClipSeams_StayBounded_OnTheEditModeService()
	{
		var clip = AudioClip.Create("SfxEditModeProbe", 256, 1, 44100, false);
		try
		{
			Assert.IsTrue(_service.RegisterClip(SfxCue.MOpen, clip));
			Assert.AreSame(clip, _service.GetClip(SfxCue.MOpen));
			Assert.IsTrue(_service.IsAvailable(SfxCue.MOpen));
			Assert.IsFalse(_service.RegisterClip((SfxCue)999, clip));
			Assert.IsNull(_service.GetClip((SfxCue)999));
			// A registered clip still must not reach a voice pool that does not exist in edit mode.
			Assert.AreEqual(SfxPlayStatus.InvalidRequest, _service.TryPlay(SfxCue.MOpen).Status);
			Assert.IsFalse(_service.IsCuePlaying(SfxCue.MOpen));
		}
		finally
		{
			UnityEngine.Object.DestroyImmediate(clip);
		}
	}

	[Test]
	public void ResetForTests_DropsTheCachedEditModeRootWithoutOnDestroy()
	{
		Assert.AreSame(_service, SfxService.EnsureCreated());
		Sfx.ResetForTests();
		int remaining = 0;
		foreach (SfxService candidate in Resources.FindObjectsOfTypeAll<SfxService>())
		{
			if (candidate != null && (candidate.gameObject.hideFlags & HideFlags.DontSave) == HideFlags.DontSave) remaining++;
		}
		Assert.AreEqual(0, remaining, "ResetForTests must clear the cached edit-mode root even though OnDestroy never ran.");
		Assert.IsNull(SfxService.Me);
		_service = null;
	}

	private T ReadField<T>(string fieldName)
	{
		FieldInfo field = typeof(SfxService).GetField(fieldName, PrivateInstance);
		Assert.IsNotNull(field, "Missing private field " + fieldName);
		return (T)field.GetValue(_service);
	}

	private int ReadArrayLength(string fieldName)
	{
		Array array = ReadField<Array>(fieldName);
		Assert.IsNotNull(array, fieldName + " must stay initialized in edit mode.");
		return array.Length;
	}
}
