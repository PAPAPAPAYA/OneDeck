using UnityEngine;

namespace DefaultNamespace.Effects
{
	public class ShieldAlterEffect : EffectScript
	{
		[HideInInspector]
		public int shieldUpAmountAlter;

		[Header("Based on IntSO")]
		[Tooltip("IntSO used when this card belongs to the owner/player")]
		public IntSO ownerIntSO;
		[Tooltip("IntSO used when this card belongs to the enemy")]
		public IntSO enemyIntSO;

		public void UpMyShield(int amount)
		{
			myCardScript.myStatusRef.shield += amount + shieldUpAmountAlter;
			CheckShieldUpTarget_UppingSelfShield(amount);
		}

		public virtual void UpMyShield_BasedOnIntSO()
		{
			IntSO intSO = GetIntSOForOwner(ownerIntSO, enemyIntSO);
			if (intSO == null) return;
			if (intSO.value <= 0) return;

			UpMyShield(intSO.value);
		}
		private void CheckShieldUpTarget_UppingSelfShield(int shieldAmount)
		{
			if (myCardScript.myStatusRef == combatManager.ownerPlayerStatusRef)
			{
				GameEventStorage.me.onMyPlayerShieldUpped?.RaiseOwner();
				GameEventStorage.me.onTheirPlayerShieldUpped?.RaiseOpponent();
			}
			else
			{
				GameEventStorage.me.onTheirPlayerShieldUpped?.RaiseOwner();
				GameEventStorage.me.onMyPlayerShieldUpped?.RaiseOpponent();
			}
		}
	}
}
