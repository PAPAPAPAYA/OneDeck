/// <summary>
/// Represents the result of a cost check operation.
/// Used by CostNEffectContainer to communicate cost check outcomes
/// </summary>
public struct CostCheckResult
{
	public bool success;

	public CostCheckResult(bool success)
	{
		this.success = success;
	}

	public static CostCheckResult Success()
	{
		return new CostCheckResult(true);
	}
}
