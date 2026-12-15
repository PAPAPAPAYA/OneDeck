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

	public bool Flipped { get { return _flipped; } }

	public void Bind(CardPhysObjScript phys, System.Action onFlipped)
	{
		_phys = phys;
		_onFlipped = onFlipped;
	}

	public void BindTile(GameObject back, GameObject face, float delay, System.Action onFlipped)
	{
		_tileBack = back;
		_tileFace = face;
		_onFlipped = onFlipped;
		_armed = false;
		transform.localScale = Vector3.zero;
		transform.DOScale(Vector3.one, 0.42f).SetEase(Ease.OutBack).SetDelay(delay)
			.OnComplete(() =>
			{
				_armed = true;
				if (_pendingFlip) StartFlip();
			});
	}

	private void OnMouseDown()
	{
		if (_flipped) return;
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
		if (_flipped) return;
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
			t.DOScaleX(1f, 0.15f).SetEase(Ease.OutQuad).OnComplete(Notify);
		});
	}

	private void Notify()
	{
		if (_onFlipped != null) _onFlipped();
	}
}
