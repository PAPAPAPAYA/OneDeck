using DefaultNamespace;
using NUnit.Framework;
using UnityEngine;

/// <summary>
/// EditMode tests for CardGridLayout: the shared world card grid math behind the six-column
/// compendium catalog and the legacy three-column shop deck grid.
/// </summary>
public class CardGridLayoutTests
{
	private const float ShopX = 2.9f;
	private const float ShopY = 4.5f;
	private const float SixX = 3f;
	private const float SixY = 4f;
	private const float Eps = 1e-5f;

	// Verbatim copy of the offset in ShopUXManager.GetPlayerDeckSlotPosition (origin excluded):
	// row = index / 3, col = index % 3, x = (col - 1) * xOffset, y = -row * yOffset.
	private static Vector2 ShopDeckOffset(int index)
	{
		int row = index / 3;
		int col = index % 3;
		return new Vector2((col - 1) * ShopX, -row * ShopY);
	}

	private static void AssertPosition(float expectedX, float expectedY, Vector2 actual, string context)
	{
		Assert.AreEqual(expectedX, actual.x, Eps, context + " x");
		Assert.AreEqual(expectedY, actual.y, Eps, context + " y");
	}

	[Test]
	public void Position_ThreeColumnsCompleteRows_MatchesLegacyDeckFormula()
	{
		int[] counts = { 3, 6, 9, 12, 15, 21 };
		foreach (int count in counts)
		{
			for (int index = 0; index < count; index++)
			{
				Vector2 actual = CardGridLayout.Position(index, count, CardGridLayout.LegacyDeckColumns, ShopX, ShopY);
				Vector2 expected = ShopDeckOffset(index);
				Assert.AreEqual(expected.x, actual.x, "x at index " + index + " of " + count);
				Assert.AreEqual(expected.y, actual.y, "y at index " + index + " of " + count);

				Vector2 legacy = CardGridLayout.LegacyDeckPosition(index, ShopX, ShopY);
				Assert.AreEqual(expected.x, legacy.x, "legacy x at index " + index + " of " + count);
				Assert.AreEqual(expected.y, legacy.y, "legacy y at index " + index + " of " + count);
			}
		}
	}

	[Test]
	public void LegacyDeckPosition_SpreadOfIndicesAndCounts_MatchesShopDeckFormula()
	{
		int[] counts = { 1, 2, 3, 4, 5, 7, 8, 10, 11, 13, 20 };
		foreach (int count in counts)
		{
			for (int index = 0; index < count; index++)
			{
				Vector2 actual = CardGridLayout.LegacyDeckPosition(index, ShopX, ShopY);
				Vector2 expected = ShopDeckOffset(index);
				Assert.AreEqual(expected.x, actual.x, "x at index " + index + " of " + count);
				Assert.AreEqual(expected.y, actual.y, "y at index " + index + " of " + count);
			}
		}
	}

	[Test]
	public void LegacyDeckPosition_PartialLastRow_KeepsFixedColumnSlots()
	{
		// Five cards leave two slots on row 1: the legacy grid keeps cols 0 and 1 (x = -X and 0)
		// instead of centering them on the midpoint.
		Assert.AreEqual(new Vector2(-ShopX, 0f), CardGridLayout.LegacyDeckPosition(0, ShopX, ShopY));
		Assert.AreEqual(new Vector2(0f, 0f), CardGridLayout.LegacyDeckPosition(1, ShopX, ShopY));
		Assert.AreEqual(new Vector2(ShopX, 0f), CardGridLayout.LegacyDeckPosition(2, ShopX, ShopY));
		Assert.AreEqual(new Vector2(-ShopX, -ShopY), CardGridLayout.LegacyDeckPosition(3, ShopX, ShopY));
		Assert.AreEqual(new Vector2(0f, -ShopY), CardGridLayout.LegacyDeckPosition(4, ShopX, ShopY));

		// Seven cards leave a single slot on row 2, still anchored to the left column.
		Assert.AreEqual(new Vector2(-ShopX, -2f * ShopY), CardGridLayout.LegacyDeckPosition(6, ShopX, ShopY));
		// Ten cards fill row 3 from the left column again; index 11 is its right-column slot.
		Assert.AreEqual(new Vector2(-ShopX, -3f * ShopY), CardGridLayout.LegacyDeckPosition(9, ShopX, ShopY));
		Assert.AreEqual(new Vector2(ShopX, -3f * ShopY), CardGridLayout.LegacyDeckPosition(11, ShopX, ShopY));
	}

	[Test]
	public void Position_SixColumnsFullRows_CenteredOnGridMidpoint()
	{
		int count = 12;
		float[] expectedRowX = { -2.5f * SixX, -1.5f * SixX, -0.5f * SixX, 0.5f * SixX, 1.5f * SixX, 2.5f * SixX };
		float[] rowSums = new float[2];
		for (int index = 0; index < count; index++)
		{
			int row = index / 6;
			int column = index % 6;
			Vector2 pos = CardGridLayout.Position(index, count, 6, SixX, SixY);
			AssertPosition(expectedRowX[column], -row * SixY, pos, "index " + index);
			rowSums[row] += pos.x;
		}
		// Complete rows straddle the grid midpoint: outer slots at -7.5 / +7.5 and a zero row sum.
		Assert.AreEqual(-7.5f, CardGridLayout.Position(0, count, 6, SixX, SixY).x, Eps, "leftmost slot");
		Assert.AreEqual(7.5f, CardGridLayout.Position(5, count, 6, SixX, SixY).x, Eps, "rightmost slot");
		Assert.AreEqual(0f, rowSums[0], Eps, "row 0 midpoint");
		Assert.AreEqual(0f, rowSums[1], Eps, "row 1 midpoint");
		Assert.AreEqual(0f, CardGridLayout.Position(0, count, 6, SixX, SixY).y, Eps, "row 0 sits at the anchor");
		Assert.AreEqual(-SixY, CardGridLayout.Position(6, count, 6, SixX, SixY).y, Eps, "row 1 descends by spacingY");
	}

	[Test]
	public void Position_SixColumnsPartialLastRow_LeftAlignsWithFullRowColumns()
	{
		// Eight cards: row 0 is complete and row 1 holds two items in columns 0 and 1.
		AssertPosition(-2.5f * SixX, -SixY, CardGridLayout.Position(6, 8, 6, SixX, SixY), "index 6 of 8");
		AssertPosition(-1.5f * SixX, -SixY, CardGridLayout.Position(7, 8, 6, SixX, SixY), "index 7 of 8");

		// Ten cards: row 1 holds four items in columns 0..3, directly under the full row above.
		float[] fourItemRow = { -2.5f * SixX, -1.5f * SixX, -0.5f * SixX, 0.5f * SixX };
		for (int column = 0; column < fourItemRow.Length; column++)
		{
			AssertPosition(fourItemRow[column], -SixY, CardGridLayout.Position(6 + column, 10, 6, SixX, SixY), "index " + (6 + column) + " of 10");
		}

		// Seven cards: the lone last-row item occupies the leftmost column, not the midpoint.
		AssertPosition(-2.5f * SixX, -SixY, CardGridLayout.Position(6, 7, 6, SixX, SixY), "index 6 of 7");

		// Thirteen cards: row 2 holds one item in column 0; the complete row 1 is unchanged.
		AssertPosition(-2.5f * SixX, -2f * SixY, CardGridLayout.Position(12, 13, 6, SixX, SixY), "index 12 of 13");
		AssertPosition(-2.5f * SixX, -SixY, CardGridLayout.Position(6, 13, 6, SixX, SixY), "index 6 of 13");
		AssertPosition(2.5f * SixX, -SixY, CardGridLayout.Position(11, 13, 6, SixX, SixY), "index 11 of 13");
	}

	[Test]
	public void Position_FewerItemsThanColumns_LeftAlignsTheSingleRow()
	{
		// A grid that never fills its first row is a partial last row too; unoccupied slots stay
		// on the right so the first card always sits in column 0.
		int[] counts = { 5, 4, 2, 1 };
		foreach (int count in counts)
		{
			for (int index = 0; index < count; index++)
			{
				Vector2 pos = CardGridLayout.Position(index, count, 6, SixX, SixY);
				AssertPosition((index - 2.5f) * SixX, 0f, pos, "index " + index + " of " + count);
			}
		}
	}

	[Test]
	public void Position_Compendium113Cards_PartialLastRowFollowsFullRowColumns()
	{
		int count = 113;
		int lastRow = 18;
		Assert.AreEqual(19, CardGridLayout.RowCount(count, 6));
		for (int column = 0; column < 5; column++)
		{
			Vector2 pos = CardGridLayout.Position(lastRow * 6 + column, count, 6, SixX, SixY);
			AssertPosition((column - 2.5f) * SixX, -lastRow * SixY, pos, "last-row column " + column);
			Assert.AreEqual(CardGridLayout.Position(column, count, 6, SixX, SixY).x, pos.x, Eps, "aligned above column " + column);
		}
		// The last complete row still ends on the rightmost column.
		AssertPosition(2.5f * SixX, -17f * SixY, CardGridLayout.Position(107, count, 6, SixX, SixY), "rightmost slot of row 17");
	}

	[Test]
	public void RowCount_CountsRowsForEmptyFullAndPartialGrids()
	{
		Assert.AreEqual(0, CardGridLayout.RowCount(0, 6));
		Assert.AreEqual(0, CardGridLayout.RowCount(-4, 6));
		Assert.AreEqual(1, CardGridLayout.RowCount(1, 6));
		Assert.AreEqual(1, CardGridLayout.RowCount(6, 6));
		Assert.AreEqual(2, CardGridLayout.RowCount(7, 6));
		Assert.AreEqual(2, CardGridLayout.RowCount(12, 6));
		Assert.AreEqual(3, CardGridLayout.RowCount(13, 6));
		Assert.AreEqual(3, CardGridLayout.RowCount(18, 6));
		Assert.AreEqual(4, CardGridLayout.RowCount(19, 6));

		Assert.AreEqual(1, CardGridLayout.RowCount(3, 3));
		Assert.AreEqual(2, CardGridLayout.RowCount(4, 3));
		Assert.AreEqual(3, CardGridLayout.RowCount(9, 3));
		Assert.AreEqual(4, CardGridLayout.RowCount(10, 3));

		// columns <= 0 collapses to a single column.
		Assert.AreEqual(5, CardGridLayout.RowCount(5, 0));
		Assert.AreEqual(5, CardGridLayout.RowCount(5, -3));
		Assert.AreEqual(0, CardGridLayout.RowCount(0, 0));
	}

	[Test]
	public void RowOfColumnOf_MapIndicesAndClampInvalidInput()
	{
		Assert.AreEqual(0, CardGridLayout.RowOf(0, 6));
		Assert.AreEqual(0, CardGridLayout.ColumnOf(0, 6));
		Assert.AreEqual(0, CardGridLayout.RowOf(5, 6));
		Assert.AreEqual(5, CardGridLayout.ColumnOf(5, 6));
		Assert.AreEqual(1, CardGridLayout.RowOf(6, 6));
		Assert.AreEqual(0, CardGridLayout.ColumnOf(6, 6));
		Assert.AreEqual(2, CardGridLayout.RowOf(13, 6));
		Assert.AreEqual(1, CardGridLayout.ColumnOf(13, 6));
		Assert.AreEqual(3, CardGridLayout.RowOf(20, 6));
		Assert.AreEqual(2, CardGridLayout.ColumnOf(20, 6));

		Assert.AreEqual(0, CardGridLayout.RowOf(2, 3));
		Assert.AreEqual(2, CardGridLayout.ColumnOf(2, 3));
		Assert.AreEqual(1, CardGridLayout.RowOf(3, 3));
		Assert.AreEqual(1, CardGridLayout.RowOf(4, 3));
		Assert.AreEqual(1, CardGridLayout.ColumnOf(4, 3));
		Assert.AreEqual(2, CardGridLayout.RowOf(8, 3));
		Assert.AreEqual(2, CardGridLayout.ColumnOf(8, 3));

		// Negative index clamps to slot 0.
		Assert.AreEqual(0, CardGridLayout.RowOf(-1, 6));
		Assert.AreEqual(0, CardGridLayout.ColumnOf(-1, 6));
		Assert.AreEqual(0, CardGridLayout.RowOf(-20, 6));
		Assert.AreEqual(0, CardGridLayout.ColumnOf(-20, 6));

		// Invalid columns clamp to 1: one column, rows equal indices.
		Assert.AreEqual(7, CardGridLayout.RowOf(7, 0));
		Assert.AreEqual(0, CardGridLayout.ColumnOf(7, 0));
		Assert.AreEqual(7, CardGridLayout.RowOf(7, -2));
		Assert.AreEqual(0, CardGridLayout.ColumnOf(7, -2));
	}

	[Test]
	public void Position_InvalidColumns_ClampsToOneColumn()
	{
		int count = 5;
		for (int index = 0; index < count; index++)
		{
			Vector2 oneColumn = CardGridLayout.Position(index, count, 1, SixX, SixY);
			AssertPosition(0f, -index * SixY, oneColumn, "single-column index " + index);
			Assert.AreEqual(oneColumn, CardGridLayout.Position(index, count, 0, SixX, SixY));
			Assert.AreEqual(oneColumn, CardGridLayout.Position(index, count, -3, SixX, SixY));
		}
		Assert.AreEqual(new Vector2(0f, 4f * SixY), CardGridLayout.Extent(5, 0, SixX, SixY));
	}

	[Test]
	public void Position_EmptyGrid_ReturnsAnchorWithoutRows()
	{
		Assert.AreEqual(Vector2.zero, CardGridLayout.Position(0, 0, 6, SixX, SixY));
		Assert.AreEqual(Vector2.zero, CardGridLayout.Position(5, 0, 6, SixX, SixY));
		Assert.AreEqual(Vector2.zero, CardGridLayout.Position(-5, 0, 6, SixX, SixY));
		Assert.AreEqual(Vector2.zero, CardGridLayout.Position(3, -2, 6, SixX, SixY));
		Assert.AreEqual(0, CardGridLayout.RowCount(0, 6));
		Assert.AreEqual(0, CardGridLayout.RowCount(-2, 6));
		Assert.AreEqual(Vector2.zero, CardGridLayout.Extent(0, 6, SixX, SixY));
		Assert.AreEqual(Vector2.zero, CardGridLayout.Extent(-2, 6, SixX, SixY));
	}

	[Test]
	public void Position_OutOfRangeIndex_ClampsIntoOccupiedGrid()
	{
		Vector2 first = CardGridLayout.Position(0, 8, 6, SixX, SixY);
		Vector2 last = CardGridLayout.Position(7, 8, 6, SixX, SixY);
		AssertPosition(-2.5f * SixX, 0f, first, "first slot");
		AssertPosition(-1.5f * SixX, -SixY, last, "last slot");

		Assert.AreEqual(first, CardGridLayout.Position(-1, 8, 6, SixX, SixY));
		Assert.AreEqual(first, CardGridLayout.Position(-99, 8, 6, SixX, SixY));
		Assert.AreEqual(last, CardGridLayout.Position(8, 8, 6, SixX, SixY));
		Assert.AreEqual(last, CardGridLayout.Position(99, 8, 6, SixX, SixY));

		Assert.AreEqual(CardGridLayout.LegacyDeckPosition(0, ShopX, ShopY), CardGridLayout.LegacyDeckPosition(-1, ShopX, ShopY));
		Assert.AreEqual(CardGridLayout.LegacyDeckPosition(0, ShopX, ShopY), CardGridLayout.LegacyDeckPosition(-12, ShopX, ShopY));
	}

	[Test]
	public void Extent_SpansWidestRowAndAllOccupiedRows()
	{
		Assert.AreEqual(new Vector2(0f, 0f), CardGridLayout.Extent(1, 6, SixX, SixY));
		Assert.AreEqual(new Vector2(SixX, 0f), CardGridLayout.Extent(2, 6, SixX, SixY));
		Assert.AreEqual(new Vector2(3f * SixX, 0f), CardGridLayout.Extent(4, 6, SixX, SixY));
		Assert.AreEqual(new Vector2(5f * SixX, 0f), CardGridLayout.Extent(6, 6, SixX, SixY));
		Assert.AreEqual(new Vector2(5f * SixX, SixY), CardGridLayout.Extent(7, 6, SixX, SixY));
		Assert.AreEqual(new Vector2(5f * SixX, SixY), CardGridLayout.Extent(10, 6, SixX, SixY));
		Assert.AreEqual(new Vector2(5f * SixX, 2f * SixY), CardGridLayout.Extent(13, 6, SixX, SixY));
		Assert.AreEqual(new Vector2(5f * SixX, 2f * SixY), CardGridLayout.Extent(18, 6, SixX, SixY));
		Assert.AreEqual(new Vector2(5f * SixX, 3f * SixY), CardGridLayout.Extent(19, 6, SixX, SixY));

		// Three-column grid: width follows its column count; height follows its rows.
		Assert.AreEqual(new Vector2(2f * ShopX, 0f), CardGridLayout.Extent(3, 3, ShopX, ShopY));
		Assert.AreEqual(new Vector2(2f * ShopX, ShopY), CardGridLayout.Extent(4, 3, ShopX, ShopY));
		Assert.AreEqual(new Vector2(2f * ShopX, 3f * ShopY), CardGridLayout.Extent(10, 3, ShopX, ShopY));

		// Invalid columns -> one column: no width, one row pitch per additional item.
		Assert.AreEqual(new Vector2(0f, 3f * SixY), CardGridLayout.Extent(4, 0, SixX, SixY));
	}

	[Test]
	public void Extent_MatchesPositionBoundingBox()
	{
		int[] counts = { 1, 2, 3, 4, 5, 6, 7, 8, 11, 12, 13, 18, 19, 25 };
		int[] columnSets = { 1, 3, 6 };
		foreach (int columns in columnSets)
		{
			foreach (int count in counts)
			{
				Vector2 min = new Vector2(float.MaxValue, float.MaxValue);
				Vector2 max = new Vector2(float.MinValue, float.MinValue);
				for (int index = 0; index < count; index++)
				{
					Vector2 pos = CardGridLayout.Position(index, count, columns, SixX, SixY);
					min = Vector2.Min(min, pos);
					max = Vector2.Max(max, pos);
				}
				Vector2 extent = CardGridLayout.Extent(count, columns, SixX, SixY);
				Assert.AreEqual(max.x - min.x, extent.x, Eps, "width for " + count + " items in " + columns + " columns");
				Assert.AreEqual(max.y - min.y, extent.y, Eps, "height for " + count + " items in " + columns + " columns");
				Assert.AreEqual(0f, max.y, Eps, "row 0 stays at the anchor for " + count + " items");
			}
		}
	}
}
