using NUnit.Framework;
using UnityEditor;
using UnityEngine;

/// <summary>
/// EditMode tests for the selection key-card logical seam (2026-11-26 B2, plan
/// plan-opponent-select-page-2026-10-06 §4.3): preview faces must carry combat's
/// ownership injection (enemy status) while the prefab asset stays untouched, instances
/// stay inactive under the given root (the page builds under an inactive root, so card
/// prefab OnEnable side effects must never run), missing dependencies fall back to the
/// asset without throwing, and display reads match the asset.
/// </summary>
public class OpponentSelectPageKeyCardTests : HeadlessCombatTestFixture
{
	private const string RealCardPrefabPath = "Assets/Prefabs/Cards/4.0/0_Common/AVENGER_4.0.prefab";

	private CardScript LoadRealCardAsset()
	{
		var go = AssetDatabase.LoadAssetAtPath<GameObject>(RealCardPrefabPath);
		Assert.IsNotNull(go, "real card prefab missing: " + RealCardPrefabPath);
		return go.GetComponent<CardScript>();
	}

	private GameObject CreateInactiveRoot()
	{
		var root = CreateGameObject("page-root-standin");
		root.SetActive(false);
		return root;
	}

	[Test]
	public void CreateKeyCardLogical_InjectsEnemyOwnership_StaysInactive_AssetUntouched()
	{
		CardScript asset = LoadRealCardAsset();
		var root = CreateInactiveRoot();

		CardScript result = OpponentSelectPage.CreateKeyCardLogical(asset, root.transform);

		Assert.IsNotNull(result);
		Assert.AreNotSame(asset, result);
		Assert.AreEqual(EnemyStatus, result.myStatusRef);
		Assert.AreEqual(OwnerStatus, result.theirStatusRef);
		Assert.IsFalse(result.gameObject.activeSelf, "preview instances must never be active (OnEnable side effects)");
		Assert.IsFalse(result.gameObject.activeInHierarchy);
		Assert.AreEqual(root.transform, result.transform.parent);
		Assert.IsNull(asset.myStatusRef, "prefab asset must stay untouched");
		Assert.IsNull(asset.theirStatusRef, "prefab asset must stay untouched");
		Assert.AreEqual(asset.cardTypeID, result.cardTypeID);
	}

	[Test]
	public void CreateKeyCardLogical_FactoryOrCombatMissing_FallsBackToAsset()
	{
		CardScript asset = LoadRealCardAsset();
		var root = CreateInactiveRoot();

		var factoryKeeper = CardFactory.me;
		CardFactory.me = null;
		try
		{
			Assert.AreSame(asset, OpponentSelectPage.CreateKeyCardLogical(asset, root.transform));
		}
		finally
		{
			CardFactory.me = factoryKeeper;
		}

		var combatKeeper = CombatManager.Me;
		CombatManager.Me = null;
		try
		{
			Assert.AreSame(asset, OpponentSelectPage.CreateKeyCardLogical(asset, root.transform));
		}
		finally
		{
			CombatManager.Me = combatKeeper;
		}
	}

	[Test]
	public void CreateKeyCardLogical_DisplayReads_MatchAsset()
	{
		CardScript asset = LoadRealCardAsset();
		var root = CreateInactiveRoot();
		CardScript instance = OpponentSelectPage.CreateKeyCardLogical(asset, root.transform);
		Assert.AreNotSame(asset, instance);

		Assert.AreEqual(asset.GetDisplayName(), instance.GetDisplayName());
		Assert.AreEqual(asset.GetCardDescForDisplay(), instance.GetCardDescForDisplay());
		Assert.AreEqual(asset.GetAttackForDisplay(), instance.GetAttackForDisplay());
		Assert.AreEqual(asset.GetAttackTimesForDisplay(), instance.GetAttackTimesForDisplay());
	}

	[Test]
	public void CreateKeyCardLogical_NullCard_ReturnsNull()
	{
		Assert.IsNull(OpponentSelectPage.CreateKeyCardLogical(null, CreateInactiveRoot().transform));
	}
}
