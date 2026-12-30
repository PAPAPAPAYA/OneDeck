using System.Reflection;
using DG.Tweening;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Regression tests for RC-20261230-shop-enlarge-tween-duration (VISUAL-FIX 2026-12-30):
/// shop click enlarge and restore must share CompendiumPage.FocusTweenDuration (0.2s) with
/// the same OutCubic easing, and must not gate re-enlarge behind a post-dismiss cooldown.
/// </summary>
public class ShopCardViewEnlargeTests
{
	private const string CardPrefabPath = "Assets/Prefabs/UXPrototype/PhysicalCardParent.prefab";
	private const BindingFlags InstanceFlags = BindingFlags.Instance | BindingFlags.NonPublic;

	private GameObject _cardGo;

	[TearDown]
	public void CleanUp()
	{
		if (_cardGo != null)
		{
			ShopCardView view = _cardGo.GetComponent<ShopCardView>();
			if (view != null && view.IsEnlarged) view.RestoreCard();
			Object.DestroyImmediate(_cardGo);
			_cardGo = null;
		}
		DOTween.KillAll();
		CardTagTooltip.UnpinFor(null);
		for (int i = 0; i < 32; i++) ShopInputGate.Unblock();
	}

	[Test]
	public void EnlargeAndRestore_UseCompendiumDurationAndOutCubicEase()
	{
		ShopCardView view = CreateShopCard();
		CardPhysObjScript phys = _cardGo.GetComponent<CardPhysObjScript>();
		InvokeEnlarge(view);
		Assert.IsTrue(view.IsEnlarged);

		AssertPositionAndScaleTweens(phys, "enlarge");

		view.RestoreCard();
		Assert.IsFalse(view.IsEnlarged);

		AssertPositionAndScaleTweens(phys, "restore");
	}

	[Test]
	public void ImmediateReEnlargeAfterRestore_IsNotBlockedByCooldown()
	{
		ShopCardView view = CreateShopCard();

		InvokeEnlarge(view);
		view.RestoreCard();
		Assert.IsFalse(view.IsEnlarged);

		InvokeEnlarge(view);
		Assert.IsTrue(view.IsEnlarged, "Clicking again immediately after restore must re-enlarge without a cooldown gate.");
	}

	private static void AssertPositionAndScaleTweens(CardPhysObjScript phys, string label)
	{
		FieldInfo posField = typeof(CardPhysObjScript).GetField("_positionTween", InstanceFlags);
		FieldInfo scaleField = typeof(CardPhysObjScript).GetField("_scaleTween", InstanceFlags);
		Assert.IsNotNull(posField, "CardPhysObjScript._positionTween field must exist.");
		Assert.IsNotNull(scaleField, "CardPhysObjScript._scaleTween field must exist.");

		var posTween = posField.GetValue(phys) as Tween;
		var scaleTween = scaleField.GetValue(phys) as Tween;
		Assert.IsNotNull(posTween, label + ": position tween must be created.");
		Assert.IsNotNull(scaleTween, label + ": scale tween must be created.");

		Assert.AreEqual(CompendiumPage.FocusTweenDuration, posTween.Duration(), 0.0001f, label + " position duration must match CompendiumPage.FocusTweenDuration.");
		Assert.AreEqual(CompendiumPage.FocusTweenDuration, scaleTween.Duration(), 0.0001f, label + " scale duration must match CompendiumPage.FocusTweenDuration.");
		Assert.AreEqual(Ease.OutCubic, GetEase(posTween), label + " position ease must be OutCubic, not OutQuad.");
		Assert.AreEqual(Ease.OutCubic, GetEase(scaleTween), label + " scale ease must be OutCubic, not OutQuad.");

		posTween.Complete();
		scaleTween.Complete();
	}

	private ShopCardView CreateShopCard()
	{
		GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(CardPrefabPath);
		Assert.IsNotNull(prefab, CardPrefabPath);
		_cardGo = Object.Instantiate(prefab);
		_cardGo.transform.position = new Vector3(2.5f, -3.5f, 0f);
		_cardGo.transform.localScale = Vector3.one;
		ShopCardView view = _cardGo.GetComponent<ShopCardView>();
		if (view == null) view = _cardGo.AddComponent<ShopCardView>();
		// EditMode does not run OnEnable on non-ExecuteAlways behaviours at Instantiate time.
		typeof(ShopCardView).GetField("_cardPhysObj", InstanceFlags).SetValue(view, _cardGo.GetComponent<CardPhysObjScript>());
		return view;
	}

	private static Ease GetEase(Tween tween)
	{
		FieldInfo easeField = typeof(Tween).GetField("easeType", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
		Assert.IsNotNull(easeField, "DOTween Tween.easeType field must exist.");
		return (Ease)easeField.GetValue(tween);
	}

	private static void InvokeEnlarge(ShopCardView view)
	{
		MethodInfo method = typeof(ShopCardView).GetMethod("EnlargeCard", InstanceFlags);
		Assert.IsNotNull(method, "ShopCardView.EnlargeCard must exist.");
		method.Invoke(view, null);
	}
}
