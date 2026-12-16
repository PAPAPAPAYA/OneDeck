using UnityEngine;

/// <summary>
/// RELIC_RIFT_OVERRIDE engine (4.0 step-5): "passive: friendly [believer] effects become: revive 1 enemy [curse]; exile itself".
/// The believer token's reveal effect (original: ExileSelf + ReviveMyCards(1)) is intercepted
/// here on the REVIVE half only: while the side's rift-override flag is armed (set by the
/// passive card each shuffle) and the token belongs to that side, the token instead revives
/// 1 ENEMY curse (JU_ON by the combats curse type). Enemy-side believers always keep the
/// default behavior. The ExileSelf half of the token effect stays untouched.
/// </summary>
public class RiftOverrideAwareReviveEffect : ReviveEffect
{
	public void FriendRiftRevealOrOverride()
	{
		if (!IsSideOverrideActive())
		{
			ReviveMyCards(1);
			return;
		}
		var storage = GameEventStorage.me;
		var curseTypeID = storage != null && storage.curseCardTypeID != null ? storage.curseCardTypeID.value : null;
		if (string.IsNullOrEmpty(curseTypeID))
		{
			ReviveTheirCards(1);
			return;
		}
		if (useTargetSelector)
		{
			var previousOverride = SelectorTypeIDOverride;
			SelectorTypeIDOverride = curseTypeID;
			try { ReviveTheirCards(1); }
			finally { SelectorTypeIDOverride = previousOverride; }
			return;
		}
		var previousTypeIDFilter = typeIDFilter;
		typeIDFilter = curseTypeID;
		try { ReviveTheirCards(1); }
		finally { typeIDFilter = previousTypeIDFilter; }
	}

	private bool IsSideOverrideActive()
	{
		var tracker = ValueTrackerManager.me;
		if (tracker == null || myCardScript == null || myCardScript.myStatusRef == null || combatManager == null) return false;
		var flag = myCardScript.myStatusRef == combatManager.ownerPlayerStatusRef
			? tracker.riftOverrideOwnerThisRoundRef
			: tracker.riftOverrideEnemyThisRoundRef;
		return flag != null && flag.value > 0;
	}
}
