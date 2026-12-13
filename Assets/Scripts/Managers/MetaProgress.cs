using System.Collections.Generic;

namespace DefaultNamespace.Managers
{
	/// <summary>
	/// The player's outer-loop state (economy doc 12). In-memory for now: persistence, server
	/// reconciliation and the legacy full-unlock migration belong to plan step C. `owned` holds the
	/// PULL-POOL typeIDs (the 81 non-Commons) - the 32 default-open Commons never appear here.
	/// </summary>
	public class MetaProgress
	{
		public float careerXp;
		public int picksGranted;
		public readonly Dictionary<string, int> metaTiers = new Dictionary<string, int>();
		public readonly HashSet<string> owned = new HashSet<string>();

		public int MetaTier(string id)
		{
			int v;
			return metaTiers.TryGetValue(id, out v) ? v : 0;
		}

		public void AddMetaTier(string id)
		{
			metaTiers[id] = MetaTier(id) + 1;
		}
	}

	/// <summary>Process-wide holder. ResetForTests clears it; step C replaces this with the real store.</summary>
	public static class MetaProgressStore
	{
		public static MetaProgress Current { get; private set; } = new MetaProgress();

		/// <summary>The run-end settlement waiting for S1's settle mode (null = nothing pending).</summary>
		public static MetaSettleSession PendingSettlement { get; set; }

		public static void ResetForTests()
		{
			Current = new MetaProgress();
			PendingSettlement = null;
		}

		public static void Replace(MetaProgress progress)
		{
			Current = progress ?? new MetaProgress();
		}
	}
}
