using NUnit.Framework;
using OneDeckPlayTools;

/// <summary>Pure helpers of the editor-only outer-loop Play tooling (no Play Mode needed).</summary>
public class OuterLoopPlayToolTests
{
	[Test]
	public void PresetTable_CoversTheRuledRowWidthsAndCapacityShapes()
	{
		OuterLoopPresetInfo g8 = OuterLoopPlayFixtures.Info(OuterLoopPreset.G8_WideRow);
		OuterLoopPresetInfo g10 = OuterLoopPlayFixtures.Info(OuterLoopPreset.G10_FixedXp5);
		OuterLoopPresetInfo graduated = OuterLoopPlayFixtures.Info(OuterLoopPreset.Graduated_WithPicks);
		OuterLoopPresetInfo maxSlots = OuterLoopPlayFixtures.Info(OuterLoopPreset.G21_MaxSlots);

		Assert.AreEqual(8, g8.games, "G8 is the first 4-slot row");
		Assert.IsTrue(g8.granted >= 1);
		Assert.AreEqual(10, g10.games, "run-10 carries the fixed XP offer as the 5th slot");
		Assert.IsTrue(g10.granted >= 1);
		Assert.IsTrue(graduated.allOwned, "the graduated preset owns every pool TypeID");
		Assert.IsTrue(graduated.granted >= 1, "graduated still has granted picks to consume");
		Assert.AreEqual(21, maxSlots.games, "the settle visit steps back to G20 for the 14 ceiling");
		Assert.AreEqual(0, maxSlots.granted);
		Assert.AreEqual(10, maxSlots.purchases);
		Assert.AreEqual(OuterLoopPlayFixtures.Presets.Length, 8);
	}

	[Test]
	public void Rect_OverlapsAndContains_UseWorldEdges()
	{
		var a = new OuterLoopRect { xMin = 0f, xMax = 2f, yMin = 0f, yMax = 2f, valid = true };
		var inside = new OuterLoopRect { xMin = 0.5f, xMax = 1.5f, yMin = 0.5f, yMax = 1.5f, valid = true };
		var seam = new OuterLoopRect { xMin = 2f, xMax = 3f, yMin = 0.5f, yMax = 1.5f, valid = true };
		var over = new OuterLoopRect { xMin = 1.5f, xMax = 2.5f, yMin = 1.5f, yMax = 2.5f, valid = true };

		Assert.IsTrue(a.Contains(inside));
		Assert.IsFalse(a.Overlaps(seam), "touching edges are not an overlap");
		Assert.IsTrue(a.Overlaps(over));
		Assert.IsFalse(a.Overlaps(OuterLoopRect.Invalid()));
	}
}
