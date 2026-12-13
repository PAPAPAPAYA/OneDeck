using DG.Tweening;
using UnityEngine;

/// <summary>
/// Plan E2b: click-to-flip for one item of the settle spread. Card items ride the shared
/// CardPhysObjScript squash flip (the same one combat/shop use); roster (升级) tiles are runtime
/// panels with no CardPhysObjScript, so they swap back/face under a matching scaleX squash.
/// </summary>
public class ShopSettleFlipCard : MonoBehaviour
{
	private CardPhysObjScript _phys;
	private GameObject _tileBack;
	private GameObject _tileFace;
	private System.Action _onFlipped;
	private bool _flipped;
	private bool _armed = true;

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
			.OnComplete(() => _armed = true);
	}

	private void OnMouseDown()
	{
		if (_flipped || !_armed) return;
		_flipped = true;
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
