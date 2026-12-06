using UnityEngine;

/// <summary>
/// Run-scoped rare-pity state for the shop (plans/plan-shop-rare-pity-2026-12-06.md).
/// Counts consecutive board generations without a rare offer and escalates the threshold after
/// every board that offered one, so a lucky run does not keep forcing rares. Pure state: no
/// UnityEngine.Random, no MonoBehaviour; ShopManager owns one instance.
/// </summary>
public class RarePityCounter
{
	private int _consecutiveBoardsWithoutRare;
	private int _rareOfferBoards;

	/// <summary>Consecutive board generations without a rare offer.</summary>
	public int ConsecutiveBoardsWithoutRare => _consecutiveBoardsWithoutRare;

	/// <summary>Board generations this run that offered at least one rare (max +1 per board).</summary>
	public int RareOfferBoards => _rareOfferBoards;

	public void Reset()
	{
		_consecutiveBoardsWithoutRare = 0;
		_rareOfferBoards = 0;
	}

	/// <summary>
	/// True when the next board must force a rare.
	/// effectiveN = baseThreshold + max(0, escalationPerOffer) * rareOfferBoards;
	/// baseThreshold &lt;= 0 disables the pity.
	/// </summary>
	public bool ShouldForce(int baseThreshold, int escalationPerOffer)
	{
		if (baseThreshold <= 0) return false;
		int escalation = Mathf.Max(0, escalationPerOffer);
		int effective = baseThreshold + escalation * _rareOfferBoards;
		return _consecutiveBoardsWithoutRare >= effective;
	}

	/// <summary>Records one board generation. hasRare includes generic and reserved offers.</summary>
	public void Observe(bool hasRare)
	{
		if (hasRare)
		{
			_consecutiveBoardsWithoutRare = 0;
			_rareOfferBoards++;
		}
		else
		{
			_consecutiveBoardsWithoutRare++;
		}
	}
}
