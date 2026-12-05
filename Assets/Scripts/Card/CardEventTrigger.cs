using UnityEngine;
using UnityEngine.Events;

public class CardEventTrigger : MonoBehaviour
{
	public UnityEvent ownerDealtDmgToEnemyEvent;
	public UnityEvent afterShuffleEvent;
	public UnityEvent cardActivateEvent;
	public UnityEvent cardBoughtEvent;

	public void InvokeOwnerDealtDmgToEnemyEvent()
	{
		ownerDealtDmgToEnemyEvent?.Invoke();
	}
	public void InvokeAfterShuffleEvent()
	{
		afterShuffleEvent?.Invoke();
	}

	public void InvokeActivateEvent()
	{
		cardActivateEvent?.Invoke();
	}

	public void InvokeCardBoughtEvent()
	{
		cardBoughtEvent?.Invoke();
	}
}