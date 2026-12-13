using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;

/// <summary>
/// EditMode tests for the Upgrades-panel recessed frames (plan-utility-panel-parity-2026-12-06):
/// frame count = min(upgradeCap, utilityPanelMaxSlots), frames sit on the 3-column utility grid,
/// frame scale = physCardSize * utilityPanelCardScale, and top-ups are delta-only.
/// </summary>
public class UpgradePanelSlotFramesTests : HeadlessCombatTestFixture
{
	private ShopUXManager _ux;
	private IntSO _upgradeCap;

	[SetUp]
	public void FrameSetup()
	{
		GameObject framePrefab = CreateGameObject("UpgradeFramePrefab");
		framePrefab.AddComponent<CardPhysObjScript>();

		GameObject shopGo = CreateGameObject("ShopManagerStub");
		ShopManager shopManager = shopGo.AddComponent<ShopManager>();
		ShopManager.me = shopManager;
		_upgradeCap = CreateScriptableObject<IntSO>();
		_upgradeCap.value = 3;
		shopManager.upgradeCap = _upgradeCap;

		GameObject uxGo = CreateGameObject("ShopUXManagerStub");
		_ux = uxGo.AddComponent<ShopUXManager>();
		_ux.emptyCardSpacePrefab = framePrefab;
		_ux.spawnParent = CreateGameObject("SpawnParent").transform;
		_ux.physCardSize = new Vector3(0.8f, 0.8f, 0.8f);
		_ux.utilityPanelPos = new Vector3(2.9f, -0.2f, 0f);
		_ux.utilityPanelColumns = 3;
		_ux.utilityPanelXOffset = 2.9f;
		_ux.utilityPanelYOffset = 4.5f;
		_ux.utilityPanelCardScale = 1f;
		_ux.utilityPanelMaxSlots = 9;
		_ux.emptySlotZOffset = 0.1f;
		_ux.emptySlotSpawnDuration = 0.35f;
		_ux.emptySlotSpawnStagger = 0.04f;
	}

	[TearDown]
	public void FrameTeardown()
	{
		ShopManager.me = null;
	}

	[Test]
	public void FrameCount_FollowsCapClampedByMaxSlots()
	{
		_ux.SpawnAdditionalUtilitySlots();
		Assert.AreEqual(3, _ux.SpawnedUtilitySlots.Count, "cap 3 spawns one full row");

		_upgradeCap.value = 5;
		_ux.SpawnAdditionalUtilitySlots();
		Assert.AreEqual(5, _ux.SpawnedUtilitySlots.Count, "cap increase tops up the delta only");

		_upgradeCap.value = 12;
		_ux.SpawnAdditionalUtilitySlots();
		Assert.AreEqual(9, _ux.SpawnedUtilitySlots.Count, "frames cap at utilityPanelMaxSlots");

		_ux.SpawnAdditionalUtilitySlots();
		Assert.AreEqual(9, _ux.SpawnedUtilitySlots.Count, "repeated calls are idempotent");
	}

	[Test]
	public void FramesSitOnTheUtilityGridAtPanelCardScale()
	{
		_upgradeCap.value = 5;
		_ux.SpawnAdditionalUtilitySlots();
		Assert.AreEqual(5, _ux.SpawnedUtilitySlots.Count,
			"the loop below must have frames to assert; a silent spawn failure would otherwise pass vacuously");

		Vector3 expectedScale = new Vector3(0.8f, 0.8f, 0.8f);
		for (int i = 0; i < _ux.SpawnedUtilitySlots.Count; i++)
		{
			CardPhysObjScript phys = _ux.SpawnedUtilitySlots[i].GetComponent<CardPhysObjScript>();
			Assert.IsNotNull(phys, "frame " + i + " keeps CardPhysObjScript");
			Vector3 expected = ShopUXManager.ComputeUtilityPanelSlotPosition(
				_ux.utilityPanelPos, _ux.utilityPanelColumns, _ux.utilityPanelXOffset, _ux.utilityPanelYOffset, i)
				+ new Vector3(0f, 0f, _ux.emptySlotZOffset);
			Assert.AreEqual(expected, phys.TargetPosition, "frame " + i + " position");
			Assert.AreEqual(expectedScale, phys.TargetScale, "frame " + i + " scale");
		}
	}

	[Test]
	public void LiveRelayoutMovesFramesWithThePanelOrigin()
	{
		_ux.SpawnAdditionalUtilitySlots();
		Assert.AreEqual(3, _ux.SpawnedUtilitySlots.Count,
			"the loop below must have frames to assert; a silent spawn failure would otherwise pass vacuously");
		_ux.utilityPanelPos = new Vector3(2.4f, -0.2f, 0f);
		_ux.RelayoutAll();

		for (int i = 0; i < _ux.SpawnedUtilitySlots.Count; i++)
		{
			CardPhysObjScript phys = _ux.SpawnedUtilitySlots[i].GetComponent<CardPhysObjScript>();
			Vector3 expected = ShopUXManager.ComputeUtilityPanelSlotPosition(
				_ux.utilityPanelPos, _ux.utilityPanelColumns, _ux.utilityPanelXOffset, _ux.utilityPanelYOffset, i)
				+ new Vector3(0f, 0f, _ux.emptySlotZOffset);
			Assert.AreEqual(expected, phys.TargetPosition, "frame " + i + " follows live tuning");
		}
	}

	[Test]
	public void FramesAloneKeepTheUpgradesPanelContentNonEmpty()
	{
		_ux.SpawnAdditionalUtilitySlots();

		var centers = new List<Vector3>();
		foreach (GameObject frame in _ux.SpawnedUtilitySlots)
		{
			centers.Add(frame.GetComponent<CardPhysObjScript>().TargetPosition);
		}

		Bounds bounds = ShopSectionPanels.ComputeContentBounds(
			centers,
			ShopSectionPanels.FaceHalfWidthFactor * _ux.physCardSize.x,
			ShopSectionPanels.FaceAboveHalfHeightFactor * _ux.physCardSize.x,
			ShopSectionPanels.FaceBelowHalfHeightFactor * _ux.physCardSize.x);
		Assert.Greater(bounds.size.sqrMagnitude, 0.0001f, "frames alone must keep the panel visible");
	}
}
