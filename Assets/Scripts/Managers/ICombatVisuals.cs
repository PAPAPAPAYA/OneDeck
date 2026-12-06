using System;
using System.Collections.Generic;
using DefaultNamespace;
using UnityEngine;

/// <summary>
/// Abstraction layer between combat logic and combat visuals.
/// All logic scripts (Effects, CombatManager, CombatFuncs) should reference
/// this interface instead of calling CombatUXManager directly.
/// </summary>
public interface ICombatVisuals
{
	#region Card Movement in Deck

	void MoveCardToTop(GameObject logicalCard, float duration = 0.5f, bool useArc = true, Action onComplete = null);

	void MoveCardToBottom(GameObject logicalCard, float duration = 0.5f, bool useArc = true, Action onComplete = null);

	void MoveCardToIndex(GameObject logicalCard, int index, float duration = 0.5f, bool useArc = true, Action onComplete = null, float apexZOffset = 0f, float startDelay = 0f);

	#endregion

	#region Card Destruction

	void DestroyCardWithAnimation(GameObject logicalCard, Action onComplete = null);

	#endregion

	#region Attack Animation

	void PlayAttackAnimation(GameObject attackerCard, bool isAttackingEnemy, Action onHit = null, Action onComplete = null);

	void PopUpCard(GameObject logicalCard, Action onComplete = null);

	void SlotInCard(GameObject logicalCard, Action onComplete = null);

	void MoveCardToPopUpPosition(GameObject logicalCard, int deckIndex, Action onComplete = null);

	/// <summary>
	/// Batch animation: arc via showPos to pop-up peak, then slot in to deck top.
	/// Phase 1: all cards arc in parallel to their pop-up peaks.
	/// Phase 2: all cards slot in in parallel to their final deck top positions.
	/// </summary>
	/// <remarks>
	/// targetIndices here are the FINAL deck indices (computed by RecorderAnimationPlayer
	/// after ApplyAnimationResult). The implementation cannot resolve indices itself because
	/// Phase 1 needs every card's final position up-front to calculate pop-up peaks.
	/// </remarks>
	void MoveCardToTopPopUpBatch(List<GameObject> logicalCards, List<int> targetIndices,
	    float duration, Action onComplete = null);

	#endregion

	#region Animation Control

	void StopAllAnimations();

	bool IsPlayingAttackAnimation();

	bool HasPendingAnimations();

	#endregion

	#region Status Effect Visuals

	/// <summary>
	/// Play projectile VFX from giver card to each target card, invoking callbacks.
	/// </summary>
	/// <param name="projectileCount">Number of projectiles to spawn per target when projectileCountsPerTarget is null.</param>
	/// <param name="projectileStartRandomOffsetRange">Random XY offset range for each projectile start position.</param>
	/// <param name="projectileStartTimeStaggerRange">Random delay range (x=min, y=max) for staggering launches.</param>
	/// <param name="reverseDirection">If true, projectiles fly from each target back to the giver card (absorb).</param>
	/// <param name="customEndPosition">Optional override for the projectile end position. When reverseDirection is true,
	/// projectiles fly from each target to this position instead of to the giver card.</param>
	/// <param name="projectileCountsPerTarget">Optional per-target projectile counts. When null, projectileCount is used for every target.</param>
	void PlayMultiStatusEffectProjectile(
		GameObject giverCard,
		List<CardScript> targetCards,
		Action<CardScript> onEachComplete,
		Action onAllComplete = null,
		float? customStaggerDelay = null,
		int projectileCount = 1,
		Vector2? projectileStartRandomOffsetRange = null,
		Vector2? projectileStartTimeStaggerRange = null,
		bool reverseDirection = false,
		Vector3? customEndPosition = null,
		List<int> projectileCountsPerTarget = null);

	void PlayStatusEffectProjectileToPosition(
		GameObject giverCard,
		Vector3 endPosition,
		Action onComplete = null,
		int projectileCount = 1,
		Vector2? projectileStartRandomOffsetRange = null,
		Vector2? projectileStartTimeStaggerRange = null);

	void ApplyStatusTint(CardScript targetCard, EnumStorage.StatusEffect effect);

	void PlayStatusEffectParticle(CardScript targetCard, ParticleSystem particlePrefab, float particleYOffset, int amount);

	void RefreshCardAttackDisplay(CardScript targetCard);

	#endregion

	#region Deck Synchronization

	void UpdateAllPhysicalCardTargets();

	/// <summary>
	/// Apply the result of a played animation request to the physical deck ordering.
	/// Called by RecorderAnimationPlayer after each request completes so that
	/// subsequent animations see the correct deck state.
	/// </summary>
	void ApplyAnimationResult(AnimationRequest request);

	#endregion

	#region Physical Card Lookup

	GameObject GetPhysicalCard(GameObject logicalCard);

	#endregion

	#region Reveal Zone

	void MoveCardToRevealZone(GameObject logicalCard, Action onComplete = null);

	void MoveRevealedCardToBottom(GameObject logicalCard, Action onComplete = null);

	/// <summary>
	/// R2: Move the card currently in reveal zone to a specific deck index
	/// (used for the life-system bounce to the queue tail).
	/// </summary>
	void MoveRevealedCardToIndex(GameObject logicalCard, int index, Action onComplete = null);

	#endregion

	#region Lifecycle

	void InstantiateAllPhysicalCards();

	void ClearAllPhysicalCards();

	void ReviveAllPhysicalCards();

	#endregion

	#region Shuffle

	void PlayShuffleAnimation(GameObject startCard, List<GameObject> shuffledCards, Action onComplete);

	#endregion

	#region Mid-Combat Add

	void AddCardToDeckVisual(GameObject logicalCard);

	#endregion

	#region Input Block

	/// <summary>
	/// Request to block player input. Reference counted; multiple concurrent animations are safe.
	/// </summary>
	void BlockInput(object requester);

	/// <summary>
	/// Request to unblock player input. Must match a previous BlockInput call from the same requester.
	/// </summary>
	void UnblockInput(object requester);

	#endregion
}
