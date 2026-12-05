using System.Collections.Generic;

/// <summary>
/// Represents the result of a cost check operation.
/// Used by CostNEffectContainer to communicate cost check outcomes
/// without directly writing to UI text.
/// </summary>
public struct CostCheckResult
{
	public bool success;

	/// <summary>
	/// List of failure messages collected during cost checking.
	/// Populated only when success is false.
	/// </summary>
	public List<string> failMessages;

	public CostCheckResult(bool success, List<string> failMessages = null)
	{
		this.success = success;
		this.failMessages = failMessages ?? new List<string>();
	}

	public static CostCheckResult Success()
	{
		return new CostCheckResult(true);
	}

	public static CostCheckResult Failed(List<string> messages)
	{
		return new CostCheckResult(false, messages);
	}
}
