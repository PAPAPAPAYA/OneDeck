using System;
using System.Collections.Generic;

namespace TestWriteRead
{
	/// <summary>
	/// Deck save entry - uses cardTypeID instead of GameObject instances
	/// Avoids issues caused by GameObject instance ID changes
	/// </summary>
	[System.Serializable]
	public class DeckSaveEntry
	{
		public List<string> cardTypeIDs = new();

		public int winAmount;

		public int heartLeft;

		public int sessionNum;

		public int hpMax;

		public string savedAt;

		public DeckSaveEntry()
		{
			savedAt = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss");
		}
	}
}
