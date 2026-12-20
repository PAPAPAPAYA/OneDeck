using DG.Tweening;
using UnityEngine;

/// <summary>
/// Plan E2b: click-to-flip for one item of the settle spread. Card items ride the shared
/// CardPhysObjScript squash flip (the same one combat/shop use); roster (升级) tiles are runtime
/// panels with no CardPhysObjScript, so they swap back/face under a matching scaleX squash.
/// A tile is not clickable while its spawn tween runs, but a click in that window is QUEUED, not
/// dropped: dropping it left the pick unflipped, so the mode's forward control (the in-panel
/// [确认] of the time; the borrowed top-left button since 2026-12-14) never lit until the player
/// clicked the same tile again
/// (2026-12-13 Play probe: 升级 pack spawn 0.42 s, click at 2 frames -> dead).
/// </summary>
public class ShopSettleFlipCard : MonoBehaviour
{
	private CardPhysObjScript _phys;
	private GameObject _tileBack;
	private GameObject _tileFace;
	private System.Action _onFlipped;
	private bool _flipped;
	private bool _armed = true;
	private bool _pendingFlip;
	private float _tileRestScale = 1f;

	public bool Flipped { get { return _flipped; } }

	public void Bind(CardPhysObjScript phys, System.Action onFlipped)
	{
		_phys = phys;
		_onFlipped = onFlipped;
	}

	// VISUAL-FIX(2026-12-17): the 升级 tile stayed at the small pack scale while the reveal now
	//   uses the normal enlarge size.
	//   Cause:    BindTile always scaled the root to one and the flip restored the same one.
	//   Affects:  ShopSettleFlipCard.BindTile / StartFlip (tile rest scale only)
	//   Regress:  Play: pick a 升级 pack — the tile reveals at the same world size as an enlarged
	//             card (3.3 x 4.7 at physCardEnlargeSize) and its flip returns to that size.
	//   Related:  ShopSettleMode.RevealClaimed / SpawnTile
	public void BindTile(GameObject back, GameObject face, float delay, System.Action onFlipped, float restScale = 1f)
	{
		_tileBack = back;
		_tileFace = face;
		_onFlipped = onFlipped;
		_tileRestScale = Mathf.Max(0.0001f, restScale);
		Vector3 doneScale = Vector3.one * _tileRestScale;
		_armed = false;
		transform.localScale = Vector3.zero;
		transform.DOScale(doneScale, 0.42f).SetEase(Ease.OutBack).SetDelay(delay)
			.OnComplete(() =>
			{
				_armed = true;
				if (_pendingFlip && !GamePause.GameplayBlocked) StartFlip();
			});
	}

	private void Update()
	{
		if (_armed && _pendingFlip && !_flipped && !GamePause.GameplayBlocked) StartFlip();
	}

	private void OnMouseDown()
	{
		RequestReveal();
	}

	/// <summary>Same reveal path for pointer input and the settle auto-driver.</summary>
	public void RequestReveal()
	{
		if (_flipped || GamePause.GameplayBlocked) return;
		// The spawn tween owns localScale; a flip started now would fight it. Remember the click
		// instead and let the spawn's OnComplete start the flip.
		if (!_armed)
		{
			_pendingFlip = true;
			return;
		}
		StartFlip();
	}

	private void StartFlip()
	{
		if (_flipped || GamePause.GameplayBlocked) return;
		_flipped = true;
		_pendingFlip = false;
		if (_phys != null)
		{
			_phys.SetFaceUp(true, true, false, Notify);
			return;
		}
		Transform t = transform;
		t.DOScaleX(0f, 0.15f).SetEase(Ease.InQuad).OnComplete(() =>
		{
			if (_tileBack != null) _tileBack.SetActive(false);
			if (_tileFace != null) _tileFace.SetActive(true);
			t.DOScaleX(_tileRestScale, 0.15f).SetEase(Ease.OutQuad).OnComplete(Notify);
		});
	}

	private void Notify()
	{
		if (_onFlipped != null) _onFlipped();
	}
}
