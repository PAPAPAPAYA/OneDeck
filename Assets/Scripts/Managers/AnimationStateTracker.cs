using System;
using System.Collections.Generic;
using UnityEngine;
using DefaultNamespace.Managers;

/// <summary>
/// Global animation coordinator. When animations are playing, all GameEvent raises
/// are delayed until the current animation batch completes.
/// </summary>
public class AnimationStateTracker : MonoBehaviour
{
	#region SINGLETON
	public static AnimationStateTracker me;
	void Awake() { me = this; }
	#endregion

	[Header("SAFETY")]
	[Tooltip("Maximum seconds an animation batch can hold before forced release")]
	public float timeoutSeconds = 5f;

	private int _pendingAnimations;
	private Queue<Action> _delayedEvents = new Queue<Action>();
	private bool _isFlushing;
	private float _batchStartTime;
	private bool _hasActiveBatch;

	public int PendingAnimations => _pendingAnimations;
	public bool HasActiveBatch => _pendingAnimations > 0;

	/// <summary>
	/// Call when any animation starts.
	/// </summary>
	public void RegisterAnimation()
	{
		if (_pendingAnimations == 0)
		{
			_batchStartTime = Time.time;
			_hasActiveBatch = true;
		}
		_pendingAnimations++;
		TestManager.Log("[AnimationStateTracker] RegisterAnimation pending=" + _pendingAnimations);
	}

	/// <summary>
	/// Call when any animation completes.
	/// </summary>
	public void CompleteAnimation()
	{
		_pendingAnimations--;
		TestManager.Log("[AnimationStateTracker] CompleteAnimation pending=" + _pendingAnimations);
		if (_pendingAnimations <= 0)
		{
			_pendingAnimations = 0;
			_hasActiveBatch = false;
			if (!_isFlushing && !GamePause.GameplayBlocked)
			{
				FlushDelayedEvents();
			}
		}
	}

	/// <summary>
	/// Attempts to execute an action immediately. If animations are playing,
	/// the action is queued for later execution.
	/// Called by GameEvent.Raise methods.
	/// </summary>
	public void TryExecute(Action action)
	{
		if (_pendingAnimations > 0 || GamePause.GameplayBlocked)
		{
			_delayedEvents.Enqueue(action);

			return;
		}
		action();
	}

	private void FlushDelayedEvents()
	{
		if (GamePause.GameplayBlocked || _pendingAnimations > 0) return;
		_isFlushing = true;
		int processed = 0;
		int initialCount = _delayedEvents.Count;
		int openedChains = global::EffectChainManager.Me != null ? global::EffectChainManager.Me.openedEffectRecorders.Count : -1;
		int chainDepth = global::EffectChainManager.Me != null ? global::EffectChainManager.Me.chainDepth : -1;
		string parentChain = global::EffectChainManager.Me != null && global::EffectChainManager.Me.currentEffectRecorderParent != null ? global::EffectChainManager.Me.currentEffectRecorderParent.GetComponent<global::DefaultNamespace.EffectRecorder>().chainID.ToString() : "null";

		while (_delayedEvents.Count > 0)
		{
			if (GamePause.GameplayBlocked)
			{
				break;
			}
			var evt = _delayedEvents.Dequeue();
			openedChains = global::EffectChainManager.Me != null ? global::EffectChainManager.Me.openedEffectRecorders.Count : -1;
			chainDepth = global::EffectChainManager.Me != null ? global::EffectChainManager.Me.chainDepth : -1;
			parentChain = global::EffectChainManager.Me != null && global::EffectChainManager.Me.currentEffectRecorderParent != null ? global::EffectChainManager.Me.currentEffectRecorderParent.GetComponent<global::DefaultNamespace.EffectRecorder>().chainID.ToString() : "null";
			string openedDetail = "";
			if (global::EffectChainManager.Me != null)
			{
				foreach (var rec in global::EffectChainManager.Me.openedEffectRecorders)
				{
					var r = rec.GetComponent<global::DefaultNamespace.EffectRecorder>();
					openedDetail += "chain#" + r.chainID + "[" + r.cardObject.name + "/" + r.effectObject.name + "/proc=" + (r.processedEffectID ?? "null") + "];";
				}
			}
			evt();
			processed++;

			// If the executed event started new animations, stop flushing.
			// Those animations will trigger another flush when they complete.
			if (_pendingAnimations > 0)
			{
	
				break;
			}
		}
		openedChains = global::EffectChainManager.Me != null ? global::EffectChainManager.Me.openedEffectRecorders.Count : -1;
		chainDepth = global::EffectChainManager.Me != null ? global::EffectChainManager.Me.chainDepth : -1;
		parentChain = global::EffectChainManager.Me != null && global::EffectChainManager.Me.currentEffectRecorderParent != null ? global::EffectChainManager.Me.currentEffectRecorderParent.GetComponent<global::DefaultNamespace.EffectRecorder>().chainID.ToString() : "null";

		_isFlushing = false;
	}

	private void Update()
	{
		if (GamePause.GameplayBlocked)
		{
			// Paused time must not count toward the safety timeout: an already-running
			// animation may finish during pause, and queued events wait for resume.
			if (_hasActiveBatch) _batchStartTime += Time.deltaTime;
			return;
		}

		// Queued raises that arrived during pause (or after a batch completed while
		// paused) resume from the same ordered queue rather than replaying mid-pause.
		if (!_isFlushing && _pendingAnimations == 0 && _delayedEvents.Count > 0)
		{
			FlushDelayedEvents();
			return;
		}

		// Safety: force release if batch exceeds timeout
		if (_hasActiveBatch && Time.time - _batchStartTime > timeoutSeconds)
		{
			/* Debug.LogWarning(
				"[FLUSH] TIMEOUT after " + timeoutSeconds +
				"s | pending=" + _pendingAnimations + " | frame=" + Time.frameCount); */
			_pendingAnimations = 0;
			_hasActiveBatch = false;
			FlushDelayedEvents();
		}
	}
}
