using System;
using DG.Tweening;
using UnityEngine;

public enum CardMoveType
{
	ToTop,
	ToBottom,
	ToIndex,
	ToPosition,
	ToGrave,
}

[Serializable]
public class CardMoveConfig
{
	public CardMoveType moveType = CardMoveType.ToBottom;
	public int targetIndex;                    // Used when ToIndex
	public Vector3? customTarget;              // Used when ToPosition
	public bool useArc = true;                 // Whether to use arc trajectory
	public Transform arcMidpoint;
	public float duration = 0.5f;
	public Ease ease = Ease.InOutQuad;
	public bool destroyAfterMove = false;
	public Action onComplete;
	public Action onStart;                     // Animation start callback
	public Vector3? targetScaleOverride;
	public float apexZOffset = 0f;
	public float startDelay = 0f;
	
	public static CardMoveConfig ToTop(float duration = 0.5f, bool useArc = true, Action onComplete = null)
	{
		return new CardMoveConfig 
		{ 
			moveType = CardMoveType.ToTop, 
			duration = duration, 
			useArc = useArc,
			onComplete = onComplete 
		};
	}
	
	public static CardMoveConfig ToBottom(float duration = 0.5f, bool useArc = true, Action onComplete = null)
	{
		return new CardMoveConfig 
		{ 
			moveType = CardMoveType.ToBottom, 
			duration = duration, 
			useArc = useArc,
			onComplete = onComplete 
		};
	}
	
	public static CardMoveConfig ToIndex(int index, float duration = 0.5f, bool useArc = true, Action onComplete = null, float apexZOffset = 0f, float startDelay = 0f)
	{
		return new CardMoveConfig
		{
			moveType = CardMoveType.ToIndex,
			targetIndex = index,
			duration = duration,
			useArc = useArc,
			apexZOffset = apexZOffset,
			startDelay = startDelay,
			onComplete = onComplete
		};
	}
	
	public static CardMoveConfig ToPosition(Vector3 position, float duration = 0.5f, bool useArc = true, Action onComplete = null)
	{
		return new CardMoveConfig 
		{ 
			moveType = CardMoveType.ToPosition, 
			customTarget = position,
			duration = duration, 
			useArc = useArc,
			onComplete = onComplete 
		};
	}
	
	public static CardMoveConfig ToGrave(float duration = 0.3f, Action onComplete = null)
	{
		return new CardMoveConfig 
		{ 
			moveType = CardMoveType.ToGrave, 
			duration = duration, 
			useArc = false,
			destroyAfterMove = true,
			onComplete = onComplete 
		};
	}
}
