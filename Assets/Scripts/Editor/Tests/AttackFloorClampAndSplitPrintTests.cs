using System.Collections.Generic;
using DefaultNamespace;
using NUnit.Framework;
using TMPro;
using UnityEngine;

/// <summary>
/// EditMode tests for the 2026-12-06 attack floor clamp and the card-face x±y attack
/// print split. Clamp ruling: negative attack is an illegal state; the read port
/// (GetAttack / GetAttackForDisplay) floors at 0 while the ledgers keep raw values
/// ("debt semantics" — a later buff must repay the debt before the effective total
/// rises). Print ruling: x = printedAttack, y = effective post-base delta; y == 0
/// prints plain; masked cards (resolver / snapshot hold / curse override) print the
/// plain total; xN wraps only a split value in halfwidth parentheses.
/// </summary>
public class AttackFloorClampAndSplitPrintTests : HeadlessCombatTestFixture
{
	[Test]
	public void GetAttack_PlainBranchFloorsAtZero_KeepsLedgerDebt()
	{
		var cs = CreateCard(true, "Card").GetComponent<CardScript>();
		cs.printedAttack = 3;
		cs.ModifyAttack(-4);

		Assert.AreEqual(0, cs.GetAttack(), "Raw total -1 floors to 0");
		Assert.AreEqual(-4, cs.attackGrowth, "Ledger keeps the raw debt (write ports untouched)");
	}

	[Test]
	public void GetAttack_DebtSemantics_BuffRepaysLedgerBeforeRising()
	{
		var cs = CreateCard(true, "Card").GetComponent<CardScript>();
		cs.printedAttack = 3;
		cs.ModifyAttack(-5);

		Assert.AreEqual(0, cs.GetAttack(), "Deepened below the floor");
		cs.ModifyAttack(2);
		Assert.AreEqual(0, cs.GetAttack(), "First buff points repay the debt");
		cs.ModifyAttack(1);
		Assert.AreEqual(1, cs.GetAttack(), "Only debt-free points raise the total");
	}

	[Test]
	public void GetAttack_ThisRoundModFloors_AndRoundResetClearsIt()
	{
		var cs = CreateCard(true, "Card").GetComponent<CardScript>();
		cs.printedAttack = 1;
		cs.ModifyAttackThisRound(-4);

		Assert.AreEqual(0, cs.GetAttack(), "WEAKENING_FIELD-style this-round debuff floors at 0");

		cs.ResetRoundAttackModifiers();
		Assert.AreEqual(1, cs.GetAttack(), "Round reset clears the this-round ledger");
	}

	[Test]
	public void GetAttack_SnapshotHoldOfZero_StaysZeroAndReleasesCleanly()
	{
		var cs = CreateCard(true, "Card").GetComponent<CardScript>();
		cs.printedAttack = 3;
		cs.attackSnapshotValue = 0;

		Assert.AreEqual(0, cs.GetAttack(), "A held snapshot of 0 floors cleanly (the sentinel is -1, not 0)");

		cs.attackSnapshotValue = -1;
		Assert.AreEqual(3, cs.GetAttack(), "Releasing the hold restores the plain sum");
	}

	[Test]
	public void GetAttack_NegativeResolver_FloorsAtZero()
	{
		var cs = CreateCard(true, "Card").GetComponent<CardScript>();
		cs.SetAttackResolver(() => -2);

		Assert.AreEqual(0, cs.GetAttack(), "Dynamic resolver results floor at 0 too");
	}

	[Test]
	public void GetAttack_CurseOverrideZeroCount_ThenSentinelReleaseRestoresPlainSum()
	{
		// RELIC_GRAVE_CURSE override armed with an EMPTY owner grave population: the
		// override value itself is 0 (floor no-op). Disarming must fall through to the
		// plain sum — the -1 inactive sentinel must never reach the 0 floor as "attack 0".
		GameEventStorage.curseCardTypeID.value = "TEST_CURSE";
		ValueTrackerManager.curseAttackOverrideOwnerThisRoundRef.value = 1;

		CombatManager.combinedDeckZone.Add(CreateStartCard());

		var curse = CreateCard(false, "Curse", "TEST_CURSE");
		var cs = curse.GetComponent<CardScript>();
		cs.printedAttack = 3;

		Assert.AreEqual(0, cs.GetAttack(), "Armed override with an empty grave resolves to 0");

		ValueTrackerManager.curseAttackOverrideOwnerThisRoundRef.value = 0;
		Assert.AreEqual(3, cs.GetAttack(), "Disarmed sentinel falls through to the plain sum");
	}

	[Test]
	public void GetAttackForDisplay_FloorsNegativeBackDerivedBaseline()
	{
		var cs = CreateCard(true, "Card").GetComponent<CardScript>();
		cs.printedAttack = 3;
		cs.ModifyAttack(-4);

		cs.SetDisplayBaseline(new List<EnumStorage.StatusEffect>(), -1);

		Assert.AreEqual(0, cs.GetAttackForDisplay(), "Playback baseline floored at the read");
		Assert.AreEqual(-4, cs.attackGrowth, "Ledger untouched by the display floor");

		cs.CommitAttackDisplayDelta(1);
		Assert.AreEqual(0, cs.GetAttackForDisplay(), "Still floored while debt remains");

		cs.CommitDisplayState();
		Assert.AreEqual(0, cs.GetAttackForDisplay(), "Live view after commit");
	}

	[Test]
	public void TryGetAttackSplitForDisplay_PlainCardSplitsBaseAndEffectiveModifier()
	{
		var cs = CreateCard(true, "Card").GetComponent<CardScript>();
		cs.printedAttack = 3;

		int baseAttack, modifier;
		Assert.IsTrue(cs.TryGetAttackSplitForDisplay(cs.GetAttackForDisplay(), out baseAttack, out modifier), "Unmasked cards split");
		Assert.AreEqual(3, baseAttack);
		Assert.AreEqual(0, modifier, "No buff -> zero modifier");

		cs.ModifyAttack(1);
		Assert.IsTrue(cs.TryGetAttackSplitForDisplay(cs.GetAttackForDisplay(), out baseAttack, out modifier));
		Assert.AreEqual(3, baseAttack);
		Assert.AreEqual(1, modifier);

		cs.ModifyAttack(-4);
		Assert.IsTrue(cs.TryGetAttackSplitForDisplay(cs.GetAttackForDisplay(), out baseAttack, out modifier));
		Assert.AreEqual(3, baseAttack);
		Assert.AreEqual(-3, modifier, "y is the clamped effective value, not the raw ledger");
	}

	[Test]
	public void TryGetAttackSplitForDisplay_MaskedCardNormalizesToPlainTotal()
	{
		var cs = CreateCard(true, "Card").GetComponent<CardScript>();
		cs.printedAttack = 9;
		cs.SetAttackResolver(() => 5);

		int baseAttack, modifier;
		Assert.IsFalse(cs.TryGetAttackSplitForDisplay(cs.GetAttackForDisplay(), out baseAttack, out modifier), "Masked cards do not split");
		Assert.AreEqual(5, baseAttack, "Normalized to base=total so cache keys stay distinct from an equal unmasked total");
		Assert.AreEqual(0, modifier);
	}

	[Test]
	public void FormatAttackPrint_RendersAllRuledShapes()
	{
		Assert.AreEqual("3", CardPhysObjScript.FormatAttackPrint(3, 0, 1, true), "y=0 -> plain x");
		Assert.AreEqual("3+1", CardPhysObjScript.FormatAttackPrint(3, 1, 1, true), "positive y");
		Assert.AreEqual("3-3", CardPhysObjScript.FormatAttackPrint(3, -3, 1, true), "negative y, halfwidth hyphen");
		Assert.AreEqual("0+3", CardPhysObjScript.FormatAttackPrint(0, 3, 1, true), "JU_ON ruling: all-buff token keeps the 0+3 shape");
		Assert.AreEqual("<size=70%>(3+1)×2</size>", CardPhysObjScript.FormatAttackPrint(3, 1, 2, true), "xN wraps the split value in halfwidth parens and shrinks to fit the print box");
		Assert.AreEqual("<size=70%>(3-3)×2</size>", CardPhysObjScript.FormatAttackPrint(3, -3, 2, true), "xN negative split, same shrink");
		Assert.AreEqual("5", CardPhysObjScript.FormatAttackPrint(5, 0, 1, false), "masked plain total");
		Assert.AreEqual("5×2", CardPhysObjScript.FormatAttackPrint(5, 0, 2, false), "masked xN keeps the old shape");
	}

	[Test]
	public void RefreshAttackDisplay_WritesSplitText_AndRepaintsOnEqualTotalDifferentSplit()
	{
		var cardObj = CreateCard(true, "Card");
		var cs = cardObj.GetComponent<CardScript>();
		cs.printedAttack = 3;
		cs.ModifyAttack(2);

		var phys = cardObj.AddComponent<CardPhysObjScript>();
		var attackPrint = cardObj.AddComponent<TextMeshPro>();
		phys.cardAttackPrint = attackPrint;
		phys.cardImRepresenting = cs;

		phys.RefreshAttackDisplay();
		Assert.AreEqual("3+2", attackPrint.text, "Face renders the split form");

		cs.printedAttack = 5; // rebind: total still 5 (growth zeroed below), split collapses to y=0
		cs.attackGrowth = 0;
		phys.RefreshAttackDisplay();
		Assert.AreEqual("5", attackPrint.text, "Equal total, different split must repaint (field compare, not a packed hash)");
	}

	[Test]
	public void RefreshAttackDisplay_HidesPrintWhenNoAttackDisplay()
	{
		var cardObj = CreateCard(true, "Card");
		var cs = cardObj.GetComponent<CardScript>();
		cs.printedAttack = 0;
		cs.alwaysShowAttack = false;

		var phys = cardObj.AddComponent<CardPhysObjScript>();
		var attackPrint = cardObj.AddComponent<TextMeshPro>();
		phys.cardAttackPrint = attackPrint;
		phys.cardImRepresenting = cs;

		phys.RefreshAttackDisplay();
		Assert.IsFalse(attackPrint.gameObject.activeSelf, "No attack attribute -> print hidden");
	}
}
