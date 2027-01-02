using System.Collections.Generic;
using System.Reflection;
using DG.Tweening;
using NUnit.Framework;
using UnityEngine;

/// <summary>
/// Settle meta tiles fly with the cards (RC-20270101-settle-meta-tile-fly-away): every SpawnMetaTile
/// root parked in _tiles must get the same 0.3s InCubic DOMove+DOScale exit flight onto the
/// ResolveFlyAwayTarget point as the CardPhysObjScript cards, instead of shrinking in place.
/// </summary>
public class SettleTileFlyAwayTests
{
	[Test]
	public void FlySpreadAway_TilesTweenToFlyTargetAndZeroScale_In03s()
	{
		var root = new GameObject("SettleTileFlyAway_Mode");
		var stage = new GameObject("SettleTileFlyAway_Stage").transform;
		var tileA = new GameObject("SettleUnlock_Test");
		var tileB = new GameObject("SettleTile_Test");
		try
		{
			tileA.transform.position = new Vector3(-3f, -2f, 1f);
			tileB.transform.position = new Vector3(2f, 1f, 1f);
			ShopSettleMode mode = root.AddComponent<ShopSettleMode>();
			SetInstanceField(mode, "_stage", stage);
			var tiles = GetInstanceField(mode, "_tiles") as List<GameObject>;
			Assert.IsNotNull(tiles, "ShopSettleMode._tiles field missing");
			tiles.Add(tileA);
			tiles.Add(tileB);

			InvokeInstance(mode, "FlySpreadAway");

			// The same landing point the card flight resolves in this environment (no page, maybe no camera).
			Vector3 target = ShopSettleMode.ResolveFlyAwayTarget(
				ShopChrome.FindOptionsButton(), Camera.main, stage.position.z);

			foreach (GameObject tile in new[] { tileA, tileB })
			{
				List<Tween> tweens = DOTween.TweensByTarget(tile.transform, true);
				Assert.IsNotNull(tweens, "no flight tweens on " + tile.name);
				Assert.AreEqual(2, tweens.Count, tile.name + " needs exactly one move + one scale tween");
				foreach (Tween tween in tweens)
					Assert.AreEqual(0.3f, tween.Duration(), 0.0001f, "flight duration must match the card flight");

				DOTween.Complete(tile.transform);
				// DOTween's eased evaluate can land 1 ULP off the exact end value; compare per axis.
				Assert.AreEqual(target.x, tile.transform.position.x, 0.001f, tile.name + " X must reach the fly target");
				Assert.AreEqual(target.y, tile.transform.position.y, 0.001f, tile.name + " Y must reach the fly target");
				Assert.AreEqual(target.z, tile.transform.position.z, 0.001f, tile.name + " Z must reach the fly target");
				Assert.AreEqual(0f, tile.transform.localScale.x, 0.001f, tile.name + " scale must reach zero");
				Assert.AreEqual(0f, tile.transform.localScale.y, 0.001f, tile.name + " scale must reach zero");
				Assert.AreEqual(0f, tile.transform.localScale.z, 0.001f, tile.name + " scale must reach zero");
			}

			// ClearSpreadDelayed detaches the spread immediately so a second forward press cannot re-fly it.
			Assert.AreEqual(0, tiles.Count, "_tiles must be cleared right after FlySpreadAway");
		}
		finally
		{
			Object.DestroyImmediate(tileA);
			Object.DestroyImmediate(tileB);
			Object.DestroyImmediate(stage.gameObject);
			Object.DestroyImmediate(root);
		}
	}

	[Test]
	public void FlySpreadAway_NoTiles_DoesNotThrow()
	{
		var root = new GameObject("SettleTileFlyAway_EmptyMode");
		var stage = new GameObject("SettleTileFlyAway_EmptyStage").transform;
		try
		{
			ShopSettleMode mode = root.AddComponent<ShopSettleMode>();
			SetInstanceField(mode, "_stage", stage);
			Assert.DoesNotThrow(() => InvokeInstance(mode, "FlySpreadAway"));
		}
		finally
		{
			Object.DestroyImmediate(stage.gameObject);
			Object.DestroyImmediate(root);
		}
	}

	private static object GetInstanceField(object instance, string name)
	{
		return instance.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic).GetValue(instance);
	}

	private static void SetInstanceField(object instance, string name, object value)
	{
		instance.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic).SetValue(instance, value);
	}

	private static void InvokeInstance(object instance, string name)
	{
		instance.GetType().GetMethod(name, BindingFlags.Instance | BindingFlags.NonPublic).Invoke(instance, null);
	}
}
