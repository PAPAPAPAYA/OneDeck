using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;

public class SfxCatalogTests
{
	private static readonly SfxCue[] ManifestOrder =
	{
		SfxCue.BHover, SfxCue.BPress, SfxCue.BConfirm, SfxCue.BDeny,
		SfxCue.MOpen, SfxCue.MClose, SfxCue.CHover, SfxCue.CTap,
		SfxCue.CFocus, SfxCue.CFlip, SfxCue.CMove, SfxCue.CPlace,
		SfxCue.CRemove, SfxCue.UI11, SfxCue.CShake, SfxCue.CA01_CA02,
		SfxCue.CA04, SfxCue.CA08, SfxCue.CA09, SfxCue.CA10,
		SfxCue.CA11, SfxCue.CA12, SfxCue.CA14, SfxCue.CA17,
		SfxCue.CA18, SfxCue.CA19_CA20, SfxCue.CA23, SfxCue.CA24,
		SfxCue.CA25, SfxCue.SH06, SfxCue.SH12, SfxCue.SH23,
		SfxCue.MS01, SfxCue.MS02, SfxCue.MS03, SfxCue.MS04,
		SfxCue.MS06, SfxCue.RS01, SfxCue.PA06, SfxCue.PA09,
		SfxCue.CP01, SfxCue.CP02, SfxCue.TR01, SfxCue.TR04,
		SfxCue.TR07, SfxCue.NT02
	};

	[Test]
	public void Enum_HasTheFortySixV6CuesInAppendOnlyOrder()
	{
		SfxCue[] actual = (SfxCue[])Enum.GetValues(typeof(SfxCue));
		Assert.AreEqual(46, actual.Length);
		CollectionAssert.AreEqual(ManifestOrder, actual);
		for (int i = 0; i < actual.Length; i++) Assert.AreEqual(i, (int)actual[i], actual[i] + " must keep its numeric value");
	}

	[Test]
	public void Catalog_IndexesEveryCueOnceWithTheManifestIds()
	{
		Assert.AreEqual(46, SfxCatalog.Count);
		Assert.AreEqual(46, SfxCatalog.All.Count);
		CollectionAssert.AllItemsAreUnique(SfxCatalog.All.Select(info => info.Cue));
		CollectionAssert.AllItemsAreUnique(SfxCatalog.All.Select(info => info.Id));
		for (int i = 0; i < SfxCatalog.All.Count; i++)
		{
			SfxCueInfo info = SfxCatalog.All[i];
			Assert.AreEqual(ManifestOrder[i], info.Cue);
			Assert.IsTrue(SfxCatalog.TryGet(info.Cue, out SfxCueInfo found));
			Assert.AreEqual(info.Id, found.Id);
		}
	}

	[Test]
	public void Catalog_PinsManifestGroupCounts()
	{
		var expected = new Dictionary<SfxCueGroup, int>
		{
			{ SfxCueGroup.Control, 5 },
			{ SfxCueGroup.Modal, 2 },
			{ SfxCueGroup.Card, 8 },
			{ SfxCueGroup.Combat, 14 },
			{ SfxCueGroup.Shop, 3 },
			{ SfxCueGroup.Settlement, 5 },
			{ SfxCueGroup.Result, 1 },
			{ SfxCueGroup.Pause, 2 },
			{ SfxCueGroup.Compendium, 2 },
			{ SfxCueGroup.Transition, 3 },
			{ SfxCueGroup.Registration, 1 }
		};
		foreach (KeyValuePair<SfxCueGroup, int> pair in expected)
			Assert.AreEqual(pair.Value, SfxCatalog.All.Count(info => info.Group == pair.Key), pair.Key.ToString());
		Assert.AreEqual(46, expected.Values.Sum());
		foreach (SfxCueInfo info in SfxCatalog.All) Assert.IsTrue(expected.ContainsKey(info.Group), info.Id);
	}

	[Test]
	public void Catalog_OnlyCShakeAndCa25AreOptional()
	{
		SfxCue[] optional = SfxCatalog.All.Where(info => info.Optional).Select(info => info.Cue).ToArray();
		CollectionAssert.AreEquivalent(new[] { SfxCue.CShake, SfxCue.CA25 }, optional);
	}

	[Test]
	public void Catalog_AllRateLimitsAreFiniteAndNonNegative()
	{
		foreach (SfxCueInfo info in SfxCatalog.All)
		{
			Assert.IsFalse(float.IsNaN(info.MinIntervalSeconds), info.Id);
			Assert.IsFalse(float.IsInfinity(info.MinIntervalSeconds), info.Id);
			Assert.GreaterOrEqual(info.MinIntervalSeconds, 0f, info.Id);
		}
		Assert.Greater(SfxCatalog.Get(SfxCue.BHover).MinIntervalSeconds, 0f);
		Assert.Greater(SfxCatalog.Get(SfxCue.MS01).MinIntervalSeconds, 0f);
	}

	[Test]
	public void Catalog_ClipNamesMatchCanonicalIdAndEnumSpelling()
	{
		foreach (SfxCueInfo info in SfxCatalog.All)
		{
			Assert.IsTrue(SfxCatalog.TryParseClipName(info.Id, out SfxCue byId), info.Id);
			Assert.AreEqual(info.Cue, byId, info.Id);
			Assert.IsTrue(SfxCatalog.TryParseClipName(info.Cue.ToString(), out SfxCue byEnum), info.Cue.ToString());
			Assert.AreEqual(info.Cue, byEnum, info.Id);
		}
	}

	[Test]
	public void Catalog_ClipNameLookupIgnoresCaseAndSeparators()
	{
		Assert.IsTrue(SfxCatalog.TryParseClipName(" b_hover ", out SfxCue hover));
		Assert.AreEqual(SfxCue.BHover, hover);
		Assert.IsTrue(SfxCatalog.TryParseClipName("ca-01 + ca-02", out SfxCue windup));
		Assert.AreEqual(SfxCue.CA01_CA02, windup);
		Assert.IsTrue(SfxCatalog.TryParseClipName("CA_19_CA_20", out SfxCue status));
		Assert.AreEqual(SfxCue.CA19_CA20, status);
		Assert.AreEqual("ui11", SfxCatalog.NormalizeClipName("UI-11"));
		Assert.IsFalse(SfxCatalog.TryParseClipName("", out _));
		Assert.IsFalse(SfxCatalog.TryParseClipName(null, out _));
		Assert.IsFalse(SfxCatalog.TryParseClipName("UI-13", out _));
		Assert.IsFalse(SfxCatalog.TryParseClipName("B-Hover-02", out _));
	}

	[Test]
	public void Catalog_UnknownCueFailsSafely()
	{
		Assert.IsFalse(SfxCatalog.TryGet((SfxCue)(-1), out _));
		Assert.IsFalse(SfxCatalog.TryGet((SfxCue)46, out _));
		Assert.Throws<ArgumentOutOfRangeException>(() => SfxCatalog.Get((SfxCue)999));
	}
}
