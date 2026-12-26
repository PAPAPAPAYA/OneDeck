using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using DefaultNamespace.Managers;
using NUnit.Framework;
using UnityEngine;

public class SfxTuningTests
{
	private const BindingFlags PrivateInstance = BindingFlags.Instance | BindingFlags.NonPublic;
	private const BindingFlags PrivateStatic = BindingFlags.Static | BindingFlags.NonPublic;

	private GameObject _serviceObject;
	private AudioClip _choverClip;
	private AudioClip _bhoverClip;
	private AudioClip _confirmClip;

	[SetUp]
	public void SetUp()
	{
		Sfx.ResetForTests();
		SfxService service = SfxService.EnsureCreated();
		_serviceObject = service.gameObject;
		if (service.VoiceCount == 0) InvokePrivate(service, "Awake");
		service = SfxService.Me;
		Assert.IsNotNull(service);
		_choverClip = AudioClip.Create("SfxTuning_CHover", 256, 1, 44100, false);
		_bhoverClip = AudioClip.Create("SfxTuning_BHover", 256, 1, 44100, false);
		_confirmClip = AudioClip.Create("SfxTuning_BConfirm", 256, 1, 44100, false);
		service.RegisterClip(SfxCue.CHover, _choverClip);
		service.RegisterClip(SfxCue.BHover, _bhoverClip);
		service.RegisterClip(SfxCue.BConfirm, _confirmClip);
	}

	[TearDown]
	public void TearDown()
	{
		Sfx.ResetForTests();
		DestroyClip(ref _choverClip);
		DestroyClip(ref _bhoverClip);
		DestroyClip(ref _confirmClip);
	}

	[Test]
	public void PitchJitter_NextCents_IsBoundedDeterministicCenteredAndKeepsItsMinimumOffset()
	{
		var first = new SfxPitchJitter(20261221);
		var second = new SfxPitchJitter(20261221);
		float previous = float.NaN;
		float min = float.MaxValue;
		float max = float.MinValue;
		double sum = 0d;
		bool varied = false;
		const int sampleCount = 2000;
		for (int i = 0; i < sampleCount; i++)
		{
			float value = first.NextCents(24f);
			float replay = second.NextCents(24f);
			Assert.AreEqual(value, replay, 0f, "The same seed must replay the same pitch sequence.");
			Assert.GreaterOrEqual(value, -24f);
			Assert.LessOrEqual(value, 24f);
			Assert.GreaterOrEqual(Mathf.Abs(value), 24f * (float)SfxPitchJitter.MinimumMagnitudeFraction - 0.0001f,
				"A played cue must not accidentally land back near the old fixed pitch.");
			if (i > 0 && !Mathf.Approximately(value, previous)) varied = true;
			previous = value;
			sum += value;
			if (value < min) min = value;
			if (value > max) max = value;
		}
		Assert.IsTrue(varied, "Random pitch variation must actually change consecutive plays.");
		Assert.Greater(max, 23f);
		Assert.Less(min, -23f);
		Assert.Less(Mathf.Abs((float)(sum / sampleCount)), 1f);
		Assert.AreEqual(0f, first.NextCents(0f), 0f, "Zero remains the explicit API opt-out.");
	}

	[Test]
	public void CatalogMix_AllFinite_AndCardHoverIsQuieterThanBefore()
	{
		foreach (SfxCueInfo info in SfxCatalog.All)
		{
			SfxCueMix mix = SfxCatalog.GetMix(info.Cue);
			Assert.IsFalse(float.IsNaN(mix.GainDb) || float.IsInfinity(mix.GainDb), info.Id + " gain must be finite.");
			Assert.IsFalse(float.IsNaN(mix.PitchSemitones) || float.IsInfinity(mix.PitchSemitones), info.Id + " pitch shift must be finite.");
			Assert.IsFalse(float.IsNaN(mix.PitchJitterCents) || float.IsInfinity(mix.PitchJitterCents), info.Id + " jitter range must be finite.");
			Assert.GreaterOrEqual(mix.GainDb, -40f, info.Id);
			Assert.LessOrEqual(mix.GainDb, 6f, info.Id);
			Assert.GreaterOrEqual(mix.PitchJitterCents, 0f, info.Id);
			Assert.LessOrEqual(mix.PitchJitterCents, 70f, info.Id);
			Assert.Greater(mix.PitchJitterCents, 0f, info.Id + " must not fall back to a fixed pitch.");
		}

		SfxCueMix hover = SfxCatalog.GetMix(SfxCue.CHover);
		SfxCueMix button = SfxCatalog.GetMix(SfxCue.BConfirm);
		Assert.AreEqual(-5f, hover.GainDb, 1e-4f);
		Assert.AreEqual(-8f, hover.PitchSemitones, 1e-4f);
		Assert.AreEqual(70f, hover.PitchJitterCents, 1e-4f);
		Assert.Less(hover.GainDb, button.GainDb);
		Assert.Less(hover.PitchSemitones, -1f);
		Assert.AreEqual(0f, button.GainDb, 1e-4f, "B-Confirm stays the volume reference.");
		Assert.AreEqual(0f, button.PitchSemitones, 1e-4f);
		Assert.AreEqual(0f, SfxCatalog.GetMix(SfxCue.BHover).GainDb, 1e-4f);
		Assert.Greater(SfxCatalog.GetMix(SfxCue.BPress).PitchJitterCents, 0f,
			"Cues that rely on the default must still move.");
	}

	[Test]
	public void Facade_CHover_AppliesQuietGain_AndBothHoverCuesReceiveDeterministicPitchJitter()
	{
		const int seed = 424242;
		Sfx.SetPitchVariationSeedForTests(seed);
		var expectedSequence = new SfxPitchJitter(seed);
		float choverJitter = expectedSequence.NextCents(70f);
		float bhoverJitter = expectedSequence.NextCents(50f);

		Assert.IsTrue(Sfx.Play(SfxCue.CHover, 0.8f, 1.1f, "HoverProbe", @"C:\Repo\Assets\Scripts\Ui.cs"));
		AudioSource choverVoice = _serviceObject.GetComponentsInChildren<AudioSource>(true).Single(source => source.clip == _choverClip);
		float expectedVolume = 0.8f * Mathf.Pow(10f, -5f / 20f);
		float expectedBasePitch = 1.1f * Mathf.Pow(2f, -8f / 12f);
		float expectedPitch = Mathf.Clamp(expectedBasePitch * Mathf.Pow(2f, choverJitter / 1200f), SfxService.MinPitch, SfxService.MaxPitch);
		Assert.AreEqual(expectedVolume, choverVoice.volume, 1e-4f);
		Assert.Less(choverVoice.volume, 0.8f * 0.6f);
		Assert.AreEqual(expectedPitch, choverVoice.pitch, 1e-4f);
		Assert.Less(choverVoice.pitch, 1.1f * 0.72f, "C-Hover must stay below its old -4 st centre.");

		Assert.IsTrue(Sfx.Play(SfxCue.BHover, 1f, 1f, "HoverProbe", @"C:\Repo\Assets\Scripts\Ui.cs"));
		AudioSource bhoverVoice = _serviceObject.GetComponentsInChildren<AudioSource>(true).Single(source => source.clip == _bhoverClip);
		float expectedButtonPitch = Mathf.Pow(2f, bhoverJitter / 1200f);
		Assert.AreEqual(1f, bhoverVoice.volume, 1e-4f);
		Assert.AreEqual(expectedButtonPitch, bhoverVoice.pitch, 1e-4f);
		float maxButtonPitch = Mathf.Pow(2f, 50f / 1200f);
		Assert.LessOrEqual(bhoverVoice.pitch, maxButtonPitch);
		Assert.GreaterOrEqual(bhoverVoice.pitch, 1f / maxButtonPitch);
	}

	[Test]
	public void ShopHudBinder_OptionsSuppressesGenericButtonCues_OtherWorldActionsKeepThem()
	{
		GameObject phaseObject = null;
		GameObject root = null;
		try
		{
			phaseObject = new GameObject("SfxBindingTestPhase");
			phaseObject.AddComponent<PhaseManager>();
			root = new GameObject("SfxBindingTestRoot");
			ShopHudBinder binder = root.AddComponent<ShopHudBinder>();
			PhysButton options = AddBinding(root.transform, HudActionBinding.ActionKey.Options, "Options");
			PhysButton leave = AddBinding(root.transform, HudActionBinding.ActionKey.LeaveShop, "Leave");

			binder.Collect();

			Assert.IsFalse(ReadGenericPressSetting(options), "Options opens the pause modal with M-Open, so it must not also play B-Press or B-Confirm.");
			Assert.IsTrue(ReadGenericPressSetting(leave), "Ordinary world actions keep the generic press and confirmation cues.");
		}
		finally
		{
			if (root != null) UnityEngine.Object.DestroyImmediate(root);
			if (phaseObject != null) UnityEngine.Object.DestroyImmediate(phaseObject);
		}
	}

	private static PhysButton AddBinding(Transform parent, HudActionBinding.ActionKey key, string name)
	{
		var go = new GameObject(name);
		go.transform.SetParent(parent, false);
		HudActionBinding binding = go.AddComponent<HudActionBinding>();
		binding.key = key;
		PhysButton button = go.AddComponent<PhysButton>();
		binding.button = button;
		return button;
	}

	private static bool ReadGenericPressSetting(PhysButton button)
	{
		FieldInfo field = typeof(PhysButton).GetField("_playGenericPressSfx", PrivateInstance);
		Assert.IsNotNull(field);
		return (bool)field.GetValue(button);
	}

	private static void InvokePrivate(object target, string methodName)
	{
		MethodInfo method = target.GetType().GetMethod(methodName, PrivateInstance);
		Assert.IsNotNull(method, "Missing private method " + methodName);
		method.Invoke(target, null);
	}

	private static void DestroyClip(ref AudioClip clip)
	{
		if (clip == null) return;
		UnityEngine.Object.DestroyImmediate(clip);
		clip = null;
	}
}

public class SfxTraceTests
{
	private const BindingFlags PrivateStatic = BindingFlags.Static | BindingFlags.NonPublic;

	private GameObject _serviceObject;
	private AudioClip _hoverClip;
	private AudioClip _buttonClip;
	private string _sessionDirectory;

	[SetUp]
	public void SetUp()
	{
		Sfx.ResetForTests();
		ResetStatic(typeof(SfxTrace));
		ResetStatic(typeof(PlayModeTrace));
		SfxService service = SfxService.EnsureCreated();
		_serviceObject = service.gameObject;
		if (service.VoiceCount == 0) InvokePrivate(service, "Awake");
		service = SfxService.Me;
		Assert.IsNotNull(service);
		_hoverClip = AudioClip.Create("SfxTrace_CHover", 256, 1, 44100, false);
		_buttonClip = AudioClip.Create("SfxTrace_BHover", 256, 1, 44100, false);
		service.RegisterClip(SfxCue.CHover, _hoverClip);
		service.RegisterClip(SfxCue.BHover, _buttonClip);

		_sessionDirectory = Path.Combine(Path.GetTempPath(), "OneDeck_SfxTraceTests_" + Guid.NewGuid().ToString("N"));
		Directory.CreateDirectory(_sessionDirectory);
		var writer = new PlayModeTraceWriter(_sessionDirectory, "# sfx trace test");
		SetStaticField(typeof(PlayModeTrace), "_writer", writer);
		SetStaticField(typeof(PlayModeTrace), "_stopwatch", Stopwatch.StartNew());
		SetStaticField(typeof(PlayModeTrace), "_sessionDirectory", _sessionDirectory);
		SetStaticField(typeof(PlayModeTrace), "_currentPhase", "Shop");
		SetStaticField(typeof(PlayModeTrace), "_currentCombat", 7);
		Assert.IsTrue(SfxTrace.IsActive);
		service.RegisterClip(SfxCue.BPress, _buttonClip);
		service.RegisterClip(SfxCue.BConfirm, _buttonClip);
		service.RegisterClip(SfxCue.BDeny, _buttonClip);
	}

	[TearDown]
	public void TearDown()
	{
		Sfx.ResetForTests();
		ResetStatic(typeof(SfxTrace));
		ResetStatic(typeof(PlayModeTrace));
		if (_hoverClip != null) UnityEngine.Object.DestroyImmediate(_hoverClip);
		if (_buttonClip != null) UnityEngine.Object.DestroyImmediate(_buttonClip);
		if (!string.IsNullOrEmpty(_sessionDirectory) && Directory.Exists(_sessionDirectory)) Directory.Delete(_sessionDirectory, true);
	}

	[Test]
	public void Facade_LogsPlayedAndRejectedAttempts_WithContextOriginMixAndActivity()
	{
		Sfx.SetPitchVariationSeedForTests(777);
		Assert.IsTrue(Sfx.Play(SfxCue.CHover, 0.5f, 1f, "ClickHandler", @"C:\Repo\Assets\Scripts\Ui.cs"));
		Sfx.Muted = true;
		Assert.IsFalse(Sfx.Play(SfxCue.BHover, 1f, 1f, "TraceReject", @"C:\Repo\Assets\Scripts\Ui.cs"));

		string[] lines = ReadSharedTrace(Path.Combine(_sessionDirectory, SfxTrace.FileName));
		Assert.AreEqual(2, lines.Length);
		string played = lines[0];
		string rejected = lines[1];

		StringAssert.Contains("\"seq\":1", played);
		StringAssert.Contains("\"type\":\"sfx\"", played);
		StringAssert.Contains("\"cue\":\"C-Hover\"", played);
		StringAssert.Contains("\"origin\":\"Ui.ClickHandler\"", played);
		StringAssert.Contains("\"result\":\"played\"", played);
		StringAssert.Contains("\"reason\":\"ok\"", played);
		StringAssert.Contains("\"voice\":0", played);
		StringAssert.Contains("\"phase\":\"Shop\"", played);
		StringAssert.Contains("\"combat\":7", played);
		StringAssert.Contains("\"clip\":\"SfxTrace_CHover\"", played);
		StringAssert.Contains("\"gainDb\":-5.00", played);
		StringAssert.Contains("\"pitchSemitones\":-8.00", played);
		StringAssert.Contains("\"jitterRangeCents\":70.00", played);
		StringAssert.Contains("\"requestedVolume\":0.500", played);
		StringAssert.Contains("\"appliedVolume\":0.2812", played);
		StringAssert.Contains("\"pitchSeed\":777", played);
		StringAssert.Contains("\"activeBefore\":[]", played);
		// EditMode may report the source as not playing immediately after Play(); accept both engine outcomes here.
		StringAssert.IsMatch("\"activeAfter\":\\[(?:\"C-Hover\")?\\]", played);
		StringAssert.Contains("\"activeCountBefore\":0", played);
		StringAssert.Contains("\"sameCueActiveBefore\":0", played);
		StringAssert.IsMatch("\"endTMs\":[0-9]", played);

		StringAssert.Contains("\"seq\":2", rejected);
		StringAssert.Contains("\"cue\":\"B-Hover\"", rejected);
		StringAssert.Contains("\"origin\":\"Ui.TraceReject\"", rejected);
		StringAssert.Contains("\"result\":\"rejected\"", rejected);
		StringAssert.Contains("\"reason\":\"muted\"", rejected);
		StringAssert.Contains("\"voice\":-1", rejected);
		StringAssert.Contains("\"clip\":\"\"", rejected);
		StringAssert.Contains("\"activeBefore\":[]", rejected);
		StringAssert.Contains("\"activeAfter\":[]", rejected);
		StringAssert.Contains("\"endTMs\":null", rejected);
	}

	[Test]
	public void PhysButton_SelfDisablingWorldAction_PlaysConfirmWithoutDeny()
	{
		GamePause.ResetForTests();
		GameObject go = new GameObject("SfxTraceSelfDisablingButton");
		try
		{
			Assert.IsFalse(ShopInputGate.Blocked, "Precondition: the trace test owns an open shop input gate.");
			PhysButton button = go.AddComponent<PhysButton>();
			bool fired = false;
			button.SetWorldAction(() =>
			{
				fired = true;
				button.SetDisabled(true);
			});

			InvokePrivate(button, "OnMouseEnter");
			InvokePrivate(button, "OnMouseDown");
			InvokePrivate(button, "FinishPress", true);

			Assert.IsTrue(fired, "The disabled edge must happen inside the activating action.");
			Assert.IsTrue(button.IsDisabled);
			string[] lines = ReadSharedTrace(Path.Combine(_sessionDirectory, SfxTrace.FileName));
			Assert.AreEqual(3, lines.Length,
				"Hover, press and confirm are expected; the self-disable must not add a refusal: " + string.Join("\n", lines));
			StringAssert.Contains("\"cue\":\"B-Hover\"", lines[0]);
			StringAssert.Contains("\"cue\":\"B-Press\"", lines[1]);
			StringAssert.Contains("\"cue\":\"B-Confirm\"", lines[2]);
			Assert.IsFalse(lines.Any(line => line.Contains("\"cue\":\"B-Deny\"")),
				"Finishing a self-disabling action must not replay the refusal cue.");
		}
		finally
		{
			UnityEngine.Object.DestroyImmediate(go);
			GamePause.ResetForTests();
		}
	}

	[Test]
	public void PhysButton_ExternalDisableWhileHovered_StillPlaysDenyOnce()
	{
		GamePause.ResetForTests();
		GameObject go = new GameObject("SfxTraceExternalDisabledButton");
		try
		{
			Assert.IsFalse(ShopInputGate.Blocked, "Precondition: the trace test owns an open shop input gate.");
			PhysButton button = go.AddComponent<PhysButton>();
			InvokePrivate(button, "OnMouseEnter");
			button.SetDisabled(true);
			button.SetDisabled(true);

			string[] lines = ReadSharedTrace(Path.Combine(_sessionDirectory, SfxTrace.FileName));
			Assert.AreEqual(2, lines.Length, "Hover and one refusal are expected: " + string.Join("\n", lines));
			StringAssert.Contains("\"cue\":\"B-Hover\"", lines[0]);
			StringAssert.Contains("\"cue\":\"B-Deny\"", lines[1]);
		}
		finally
		{
			UnityEngine.Object.DestroyImmediate(go);
			GamePause.ResetForTests();
		}
	}

	private static void ResetStatic(Type type)
	{
		MethodInfo method = type.GetMethod("ResetStatics", PrivateStatic);
		Assert.IsNotNull(method, "Missing ResetStatics on " + type.Name);
		method.Invoke(null, null);
	}

	private static void SetStaticField(Type type, string name, object value)
	{
		FieldInfo field = type.GetField(name, PrivateStatic);
		Assert.IsNotNull(field, "Missing field " + type.Name + "." + name);
		field.SetValue(null, value);
	}

	private static void InvokePrivate(object target, string methodName, params object[] arguments)
	{
		MethodInfo method = target.GetType().GetMethod(methodName, BindingFlags.Instance | BindingFlags.NonPublic);
		Assert.IsNotNull(method, "Missing private method " + methodName);
		method.Invoke(target, arguments);
	}

	private static string[] ReadSharedTrace(string path)
	{
		// The trace writer keeps its log open for append while the test reads it.
		using (var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
		using (var reader = new StreamReader(stream))
		{
			var lines = new List<string>();
			string line;
			while ((line = reader.ReadLine()) != null) lines.Add(line);
			return lines.ToArray();
		}
	}
}
