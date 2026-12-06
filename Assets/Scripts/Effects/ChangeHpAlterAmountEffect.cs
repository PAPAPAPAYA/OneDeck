using System.Collections.Generic;
using UnityEngine;

namespace DefaultNamespace.Effects
{
	public class ChangeHpAlterAmountEffect : EffectScript
	{
		public void ChangeHpAmountAlter(int changeAmount)
		{
			var parent = transform.parent;
			if (parent == null) return;
			var allHpAlterEffects = parent.GetComponentsInChildren<HPAlterEffect>();
			foreach (var hpAlterEffect in allHpAlterEffects)
			{
				hpAlterEffect.dmgAmountAlter += changeAmount;
			}
		}
	}
}
