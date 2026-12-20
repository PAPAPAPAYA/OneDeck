using UnityEngine;

namespace DefaultNamespace
{
	/// <summary>
	/// Pure world-space card grid math shared by the compendium catalog and the shop deck panel.
	/// Positions are offsets from a top-center anchor: row 0 sits at y = 0, rows descend by
	/// spacingY, and x = 0 is the horizontal midpoint of the full column grid. Spacing is the
	/// center-to-center pitch; a partial last row keeps the leftmost column slots. Callers add
	/// their own card extents when sizing chrome.
	/// </summary>
	public static class CardGridLayout
	{
		/// <summary>Column count that reproduces the legacy shop deck grid (three cards per row).</summary>
		public const int LegacyDeckColumns = 3;

		/// <summary>Zero-based row of a slot; negative indices clamp to the first slot.</summary>
		public static int RowOf(int index, int columns)
		{
			return Mathf.Max(0, index) / ClampColumns(columns);
		}

		/// <summary>Zero-based column of a slot; negative indices clamp to the first slot.</summary>
		public static int ColumnOf(int index, int columns)
		{
			return Mathf.Max(0, index) % ClampColumns(columns);
		}

		/// <summary>Rows needed for count items; an empty or negative count has no rows.</summary>
		public static int RowCount(int count, int columns)
		{
			if (count <= 0) return 0;
			int colCount = ClampColumns(columns);
			return (count + colCount - 1) / colCount;
		}

		/// <summary>
		/// Offset of one slot in a fixed-column grid: every row uses the same column slots, so a
		/// partial last row starts at the leftmost column instead of floating centered under the
		/// full rows. count bounds the occupied range; indices clamp and an empty grid returns the
		/// anchor.
		/// </summary>
		public static Vector2 Position(int index, int count, int columns, float spacingX, float spacingY)
		{
			if (count <= 0) return Vector2.zero;
			int colCount = ClampColumns(columns);
			int safeIndex = Mathf.Clamp(index, 0, count - 1);
			int row = safeIndex / colCount;
			int column = safeIndex % colCount;
			float x = (column - (colCount - 1) * 0.5f) * spacingX;
			return new Vector2(x, -row * spacingY);
		}

		/// <summary>
		/// Legacy shop deck grid: three columns whose rows always start at the left column, so a
		/// partial row keeps its fixed column slots (x = (col - 1) * spacingX). Mirrors
		/// ShopUXManager.GetPlayerDeckSlotPosition with CurrentDeckPos() as the anchor.
		/// </summary>
		public static Vector2 LegacyDeckPosition(int index, float spacingX, float spacingY)
		{
			int safeIndex = Mathf.Max(0, index);
			int row = safeIndex / LegacyDeckColumns;
			int column = safeIndex % LegacyDeckColumns;
			return new Vector2((column - 1) * spacingX, -row * spacingY);
		}

		/// <summary>
		/// Center-to-center bounding span of the occupied grid: width of the widest occupied row
		/// and height from the first row to the last. Zero for an empty grid or a single item;
		/// callers add their own card extents for an outer envelope.
		/// </summary>
		public static Vector2 Extent(int count, int columns, float spacingX, float spacingY)
		{
			if (count <= 0) return Vector2.zero;
			int colCount = ClampColumns(columns);
			int rows = RowCount(count, colCount);
			int widestRow = Mathf.Min(count, colCount);
			return new Vector2((widestRow - 1) * spacingX, (rows - 1) * spacingY);
		}

		private static int ClampColumns(int columns)
		{
			return Mathf.Max(1, columns);
		}
	}
}
