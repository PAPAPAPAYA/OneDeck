using System.Reflection;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Settle fly-away target (plan-settle-fly-options-button-2026-12-16): pure branch math plus
/// the authored ShopHudPage wiring that makes the pinned ❚❚ button the live target.
/// </summary>
public class SettleFlyTargetTests
{
	private const string ShopHudPagePath = "Assets/Prefabs/ShopHud/ShopHudPage.prefab";

	[Test]
	public void ResolveFlyAwayTarget_OptionsPresent_UsesItsXyAndRepinsZ()
	{
		var optionsGo = new GameObject("OptionsTargetDummy");
		var camGo = new GameObject("OptionsTargetDummyCamera");
		try
		{
			optionsGo.transform.position = new Vector3(4.25f, 3.5f, 6.9f);
			Camera cam = camGo.AddComponent<Camera>();
			cam.orthographic = true;
			cam.orthographicSize = 6.06f;
			cam.aspect = 16f / 9f;
			camGo.transform.position = new Vector3(1f, -2f, -10f);

			Vector3 target = ShopSettleMode.ResolveFlyAwayTarget(optionsGo.transform, cam, 1.5f);

			Assert.AreEqual(4.25f, target.x, 0.0001f);
			Assert.AreEqual(3.5f, target.y, 0.0001f);
			Assert.AreEqual(1.1f, target.z, 0.0001f, "z must land on the spread plane, not the page plane");
		}
		finally
		{
			Object.DestroyImmediate(optionsGo);
			Object.DestroyImmediate(camGo);
		}
	}

	[Test]
	public void ResolveFlyAwayTarget_NoOptions_UsesLegacyViewportCornerAndRepinsZ()
	{
		var camGo = new GameObject("FallbackTargetDummyCamera");
		var rt = new RenderTexture(1600, 900, 24);
		try
		{
			Camera cam = camGo.AddComponent<Camera>();
			cam.orthographic = true;
			cam.orthographicSize = 6.06f;
			cam.aspect = 16f / 9f;
			// A fixed-size target keeps pixelRect integral: the editor Game View can report a
			// fractional pixelRect width, which ViewportToWorldPoint normalizes against.
			cam.targetTexture = rt;
			camGo.transform.position = new Vector3(1f, -2f, -10f);

			Vector3 target = ShopSettleMode.ResolveFlyAwayTarget(null, cam, 0.75f);
			float halfWidth = cam.orthographicSize * cam.aspect;

			Assert.AreEqual(1f + 0.88f * halfWidth, target.x, 0.0001f);
			Assert.AreEqual(-2f + 0.8f * cam.orthographicSize, target.y, 0.0001f);
			Assert.AreEqual(0.35f, target.z, 0.0001f);
		}
		finally
		{
			Camera cam = camGo.GetComponent<Camera>();
			if (cam != null) cam.targetTexture = null;
			Object.DestroyImmediate(camGo);
			rt.Release();
			Object.DestroyImmediate(rt);
		}
	}

	[Test]
	public void ResolveFlyAwayTarget_NoOptionsNoCamera_UsesHeadlessConstantAndRepinsZ()
	{
		Vector3 target = ShopSettleMode.ResolveFlyAwayTarget(null, null, -0.5f);

		Assert.AreEqual(9.2f, target.x, 0.0001f);
		Assert.AreEqual(4.6f, target.y, 0.0001f);
		Assert.AreEqual(-0.9f, target.z, 0.0001f);
	}

	[Test]
	public void LiveShopHudPage_HasOnePinnedOptionsButton_AndFinderResolvesIt()
	{
		var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(ShopHudPagePath);
		Assert.IsNotNull(prefab, "missing prefab: " + ShopHudPagePath);
		GameObject instance = Object.Instantiate(prefab);
		FieldInfo pageField = typeof(ShopChrome).GetField("_page", BindingFlags.Static | BindingFlags.NonPublic);
		object previousPage = pageField != null ? pageField.GetValue(null) : null;
		try
		{
			Assert.IsNotNull(pageField, "ShopChrome._page field missing");
			ShopHudPage page = instance.GetComponent<ShopHudPage>();
			Assert.IsNotNull(page, "the live ShopHudPage prefab lacks its page component");

			HudActionBinding option = null;
			int optionCount = 0;
			foreach (HudActionBinding binding in instance.GetComponentsInChildren<HudActionBinding>(true))
			{
				if (binding == null || binding.key != HudActionBinding.ActionKey.Options) continue;
				optionCount++;
				option = binding;
			}
			Assert.AreEqual(1, optionCount, "the live ShopHudPage must have exactly one Options binding");
			Assert.IsNotNull(option.button, "the Options binding has no PhysButton");
			Assert.IsNotNull(option.button.GetComponent<HudViewportPin>(),
				"the Options button must carry the viewport pin that makes its position live");

			pageField.SetValue(null, page);
			Assert.AreSame(option.button.transform, ShopChrome.FindOptionsButton(),
				"ShopChrome.FindOptionsButton must resolve the authored Options button");
		}
		finally
		{
			if (pageField != null) pageField.SetValue(null, previousPage);
			Object.DestroyImmediate(instance);
		}
	}

	[Test]
	public void FindOptionsButton_NoPage_ReturnsNull()
	{
		FieldInfo pageField = typeof(ShopChrome).GetField("_page", BindingFlags.Static | BindingFlags.NonPublic);
		Assert.IsNotNull(pageField, "ShopChrome._page field missing");
		object previousPage = pageField.GetValue(null);
		try
		{
			pageField.SetValue(null, null);
			Assert.IsNull(ShopChrome.FindOptionsButton());
		}
		finally
		{
			pageField.SetValue(null, previousPage);
		}
	}
}
