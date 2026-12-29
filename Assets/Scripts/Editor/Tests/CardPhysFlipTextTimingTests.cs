using System.Collections.Generic;
using System.Reflection;
using DG.Tweening;
using NUnit.Framework;
using TMPro;
using UnityEngine;

/// <summary>
/// Regression tests for RC-20261229-flip-text-after-land (VISUAL-FIX 2026-12-29):
/// an animated face-up flip must not show TMP text prints while the card back is
/// squashing or while the face is opening. Non-text face elements (cardFace, cardDivider)
/// swap with CardBack at the scaleX=0 midpoint and are already painted with the final art
/// sprite and plate color before they become active (never snapping at landing); text pops
/// in on the final completion callback already refreshed to final strings/visibility.
/// </summary>
public class CardPhysFlipTextTimingTests : HeadlessCombatTestFixture
{
	private const BindingFlags InstanceFlags = BindingFlags.Instance | BindingFlags.NonPublic;

	private sealed class TestCardRig
	{
		public GameObject Root;
		public CardScript Logic;
		public CardPhysObjScript Phys;
		public SpriteRenderer CardFace;
		public SpriteRenderer CardImg;
		public SpriteRenderer CardDivider;
		public TextMeshPro NamePrint;
		public TextMeshPro DescPrint;
		public TextMeshPro CostPrint;
		public TextMeshPro RarityPrint;
		public TextMeshPro TagPrint;
		public TextMeshPro AttackPrint;
		public GameObject CardBack;
		public Sprite ExpectedOwnerArt;

		public GameObject[] AllTextObjects => new[]
		{
			NamePrint.gameObject,
			DescPrint.gameObject,
			CostPrint.gameObject,
			RarityPrint.gameObject,
			TagPrint.gameObject,
			AttackPrint.gameObject
		};

		public Transform FlipRoot => Phys.transform.Find("FlipRoot");

		public Tween FlipTween
		{
			get
			{
				var field = typeof(CardPhysObjScript).GetField("_flipTween", InstanceFlags);
				return field.GetValue(Phys) as Tween;
			}
		}
	}

	private bool _wasSfxMuted;
	private readonly List<Object> _createdAssets = new List<Object>();

	[SetUp]
	public void MuteSfxDuringFlipTests()
	{
		// Sfx.Play would otherwise EnsureCreated() a [Sfx] GameObject in GameScene when animated
		// flips start, dirtying the open scene under EditMode SaveOpenScenes. SetMuted(..., false)
		// is memory-only (never writes PlayerPrefs) and returns before EnsureCreated.
		_wasSfxMuted = Sfx.Muted;
		Sfx.SetMuted(true, false);
	}

	[TearDown]
	public void KillCardFlipTweens()
	{
		// Tweens hold references to preview-scene transforms; never leave them for the next test.
		DOTween.KillAll();
		foreach (Object asset in _createdAssets)
		{
			if (asset != null) Object.DestroyImmediate(asset);
		}
		_createdAssets.Clear();
		Sfx.SetMuted(_wasSfxMuted, false);
	}

	[Test]
	public void AnimatedFlipUp_ArtAndPlateColorPreloadedBeforeMidpoint_NeverSnapAtLanding()
	{
		TestCardRig rig = BuildRig(hasAttack: true, cardDesc: "Art pre-paint");
		rig.Phys.SetFaceUp(false, false);
		Assert.AreNotSame(rig.ExpectedOwnerArt, rig.CardImg.sprite, "Rig starts with a stale inner-art sprite");

		rig.Phys.SetFaceUp(true, true);
		MethodInfo updateMethod = typeof(CardPhysObjScript).GetMethod("Update", InstanceFlags);
		float half = rig.Phys.flipDuration * 0.5f;

		// Half 1: CardBack still owns the screen, but hidden face sprites are already pre-painted.
		rig.FlipTween.Goto(half * 0.5f, false);
		updateMethod.Invoke(rig.Phys, null);
		Assert.IsTrue(rig.CardBack.activeSelf, "CardBack still visible in opening half");
		Assert.IsFalse(rig.CardImg.gameObject.activeSelf, "Inner art hidden while back is up");
		Assert.IsFalse(rig.CardFace.gameObject.activeSelf, "Face plate hidden while back is up");
		Assert.AreSame(rig.ExpectedOwnerArt, rig.CardImg.sprite, "Art sprite preloaded during half 1");
		Assert.AreEqual(GameColorPalette.OwnerCardColor, rig.CardFace.color, "Plate color preloaded during half 1");
		AssertAllTextInactive(rig, "half 1 pre-paint");

		// Midpoint swap invoked directly (no Update call first) must still open on the final sprite/color.
		rig.FlipTween.Goto(half + half * 0.5f, false);
		InvokeMidpointFaceSwap(rig);
		Assert.IsTrue(rig.CardImg.gameObject.activeSelf, "Inner art visible in opening half");
		Assert.IsTrue(rig.CardFace.gameObject.activeSelf, "Face plate visible in opening half");
		Assert.IsFalse(rig.CardBack.activeSelf, "CardBack swapped out at midpoint");
		Assert.AreSame(rig.ExpectedOwnerArt, rig.CardImg.sprite, "Opening half shows this card's art, not stale art");
		Assert.AreEqual(GameColorPalette.OwnerCardColor, rig.CardFace.color, "Opening half shows final plate color");
		AssertAllTextInactive(rig, "opening half with preloaded art");

		rig.FlipTween.Goto(half * 1.8f, false);
		updateMethod.Invoke(rig.Phys, null);
		Assert.AreSame(rig.ExpectedOwnerArt, rig.CardImg.sprite, "Art stays stable during opening half");
		Assert.AreEqual(GameColorPalette.OwnerCardColor, rig.CardFace.color, "Plate color stays stable during opening half");
		AssertAllTextInactive(rig, "near landing");

		rig.FlipTween.Complete();
		Assert.AreSame(rig.ExpectedOwnerArt, rig.CardImg.sprite, "Landing must not swap the art sprite");
		Assert.AreEqual(GameColorPalette.OwnerCardColor, rig.CardFace.color, "Landing must not swap the plate color");
		Assert.IsTrue(rig.NamePrint.gameObject.activeSelf, "Text still reveals on completion as before");
	}

	[Test]
	public void AnimatedFlipUp_HidesTextInBothHalves_RevealsRefreshedTextBeforeOnComplete()
	{
		TestCardRig rig = BuildRig(hasAttack: true, cardDesc: "Deal 4 damage");
		rig.Phys.SetFaceUp(false, false);
		AssertAllTextInactive(rig, "after instant cover");

		bool completeCalled = false;
		bool textReadyInsideOnComplete = false;
		rig.Phys.SetFaceUp(true, true, onComplete: () =>
		{
			completeCalled = true;
			textReadyInsideOnComplete = !rig.Phys.isFlipTextDeferred
				&& rig.NamePrint.gameObject.activeSelf
				&& rig.DescPrint.gameObject.activeSelf
				&& rig.AttackPrint.gameObject.activeSelf;
		});

		Assert.IsTrue(rig.Phys.isFaceUp, "Logical face-up state still flips at tween start");
		Assert.IsTrue(rig.Phys.isFlipPlaying, "Flip tween is playing");
		Assert.IsTrue(rig.Phys.isFlipTextDeferred, "Text defer guard is armed at flip start");
		AssertAllTextInactive(rig, "t=0 of animated flip");

		// Drive private Update like a normal frame and simulate external attack writers.
		MethodInfo updateMethod = typeof(CardPhysObjScript).GetMethod("Update", InstanceFlags);
		float half = rig.Phys.flipDuration * 0.5f;
		float[] sampleTimes = { half * 0.25f, half * 0.9f, half + 0.01f, half + half * 0.5f, half * 2f - 0.02f };
		foreach (float t in sampleTimes)
		{
			rig.FlipTween.Goto(t, false);
			updateMethod.Invoke(rig.Phys, null);
			rig.Phys.RefreshAttackDisplay();

			AssertAllTextInactive(rig, $"t={t:F3}s (mid-flip)");
			Assert.IsTrue(rig.Phys.isFlipTextDeferred, $"Defer flag still set at t={t:F3}");
		}

		// Simulate crossing the scaleX=0 pinch callback (DOTween EditMode Goto skips AppendCallback).
		InvokeMidpointFaceSwap(rig);
		rig.FlipTween.Goto(half + half * 0.5f, false);
		Assert.IsTrue(rig.CardFace.gameObject.activeSelf, "Face sprite is visible in the opening half");
		Assert.IsFalse(rig.CardBack.activeSelf, "CardBack swapped out at midpoint");
		AssertAllTextInactive(rig, "after pinch swap in second half");

		rig.FlipTween.Complete();

		Assert.IsTrue(completeCalled, "onComplete ran at flip completion");
		Assert.IsTrue(textReadyInsideOnComplete, "Text is already revealed and refreshed before onComplete runs");
		Assert.IsFalse(rig.Phys.isFlipPlaying, "Flip tween finished");
		Assert.IsFalse(rig.Phys.isFlipTextDeferred, "Defer guard cleared");
		Assert.AreEqual(1f, rig.FlipRoot.localScale.x, 0.0001f, "FlipRoot scaleX restored to 1");
		Assert.IsTrue(rig.CardFace.gameObject.activeSelf);
		Assert.IsFalse(rig.CardBack.activeSelf);
		Assert.IsTrue(rig.NamePrint.gameObject.activeSelf);
		Assert.AreEqual("<b>" + rig.Logic.GetDisplayName() + "</b>", rig.NamePrint.text);
		Assert.IsTrue(rig.DescPrint.gameObject.activeSelf);
		Assert.AreEqual("> Deal 4 damage", rig.DescPrint.text);
		Assert.IsTrue(rig.RarityPrint.gameObject.activeSelf);
		Assert.IsFalse(rig.CostPrint.gameObject.activeSelf, "Cost row stays hidden per template v1.1");
		Assert.IsFalse(rig.TagPrint.gameObject.activeSelf, "Tag row stays hidden per template v1.1");
		Assert.IsTrue(rig.AttackPrint.gameObject.activeSelf);
	}

	[Test]
	public void AnimatedFlipUp_AttackNumberNeverAppearsOnBackEvenWhenExternallyRefreshed()
	{
		TestCardRig rig = BuildRig(hasAttack: true, cardDesc: "Attack test");
		rig.Phys.SetFaceUp(false, false);

		rig.Phys.SetFaceUp(true, true);
		float half = rig.Phys.flipDuration * 0.5f;
		rig.FlipTween.Goto(half * 0.5f, false); // card back still visible and squashing

		rig.AttackPrint.text = "99"; // pretend an external writer touched the print
		rig.Phys.RefreshAttackDisplay();
		Assert.IsFalse(rig.AttackPrint.gameObject.activeSelf,
			"RefreshAttackDisplay must not re-activate attack text while defer guard is set");
	}

	[Test]
	public void AnimatedFlipUp_NoAttackCard_NeverResurrectsBakedSampleOnCompletion()
	{
		TestCardRig rig = BuildRig(hasAttack: false, cardDesc: "Pure effect text");
		rig.AttackPrint.text = "4"; // prefab's baked sample
		rig.Phys.SetFaceUp(false, false);

		rig.Phys.SetFaceUp(true, true);
		float half = rig.Phys.flipDuration * 0.5f;
		rig.FlipTween.Goto(half + 0.01f, false);
		InvokeMidpointFaceSwap(rig);
		Assert.IsTrue(rig.CardFace.gameObject.activeSelf);
		Assert.IsFalse(rig.AttackPrint.gameObject.activeSelf, "Attack print still hidden in opening half");

		rig.FlipTween.Complete();
		Assert.IsFalse(rig.AttackPrint.gameObject.activeSelf,
			"Non-attack card must stay without an attack print after deferred reveal (no baked '4')");
		Assert.IsTrue(rig.NamePrint.gameObject.activeSelf);
		Assert.IsTrue(rig.DescPrint.gameObject.activeSelf);
	}

	[Test]
	public void AnimatedFlipUp_EmptyDescription_KeepsEmptyRowHiddenAtReveal()
	{
		TestCardRig rig = BuildRig(hasAttack: true, cardDesc: "");
		rig.Phys.SetFaceUp(false, false);

		rig.Phys.SetFaceUp(true, true);
		rig.FlipTween.Complete();

		Assert.IsFalse(rig.DescPrint.gameObject.activeSelf, "Empty desc row must not show a dangling '>'");
		Assert.IsTrue(rig.NamePrint.gameObject.activeSelf);
	}

	[Test]
	public void InterruptingAnimatedFlip_ClearsDeferAndLeavesNoStuckHiddenOrLeakedText()
	{
		// Case 1: interrupt face-up flip mid-way with a forced cover.
		TestCardRig coverRig = BuildRig(hasAttack: true, cardDesc: "Interrupt cover");
		coverRig.Phys.SetFaceUp(false, false);
		coverRig.Phys.SetFaceUp(true, true);
		coverRig.FlipTween.Goto(coverRig.Phys.flipDuration * 0.75f, false);
		Assert.IsTrue(coverRig.Phys.isFlipTextDeferred);

		coverRig.Phys.SetFaceUp(false, false, force: true);
		Assert.IsFalse(coverRig.Phys.isFlipPlaying, "Interrupting cover killed the flip tween");
		Assert.IsFalse(coverRig.Phys.isFlipTextDeferred, "KillFlipTween reset the defer guard");
		Assert.IsFalse(coverRig.Phys.isFaceUp);
		AssertAllTextInactive(coverRig, "after mid-flip forced cover");
		Assert.IsTrue(coverRig.CardBack.activeSelf);

		// Case 2: interrupt again, then reveal instantly — must show immediately with no defer.
		coverRig.Phys.SetFaceUp(true, true);
		Assert.IsTrue(coverRig.Phys.isFlipTextDeferred);
		coverRig.Phys.SetFaceUp(false, false, force: true);
		coverRig.Phys.SetFaceUp(true, false);

		Assert.IsFalse(coverRig.Phys.isFlipPlaying);
		Assert.IsFalse(coverRig.Phys.isFlipTextDeferred, "Instant reveal never enters deferred state");
		Assert.IsTrue(coverRig.NamePrint.gameObject.activeSelf, "Instant reveal shows name immediately");
		Assert.IsTrue(coverRig.DescPrint.gameObject.activeSelf, "Instant reveal shows desc immediately");
		Assert.IsTrue(coverRig.AttackPrint.gameObject.activeSelf, "Instant reveal shows attack immediately");
	}

	[Test]
	public void NonAnimatedFlip_RevealsImmediatelyWithoutDeferringText()
	{
		TestCardRig rig = BuildRig(hasAttack: true, cardDesc: "Instant flip text");
		rig.Phys.SetFaceUp(false, false);

		rig.Phys.SetFaceUp(true, false);

		Assert.IsFalse(rig.Phys.isFlipTextDeferred);
		Assert.IsFalse(rig.Phys.isFlipPlaying);
		Assert.IsTrue(rig.NamePrint.gameObject.activeSelf);
		Assert.IsTrue(rig.DescPrint.gameObject.activeSelf);
		Assert.IsTrue(rig.AttackPrint.gameObject.activeSelf);
	}

	private TestCardRig BuildRig(bool hasAttack, string cardDesc)
	{
		var container = CreateGameObject("FlipTextRigRoot");
		var cardObj = CreateGameObject("FlipTextCard");
		cardObj.transform.SetParent(container.transform, false);

		var logic = cardObj.AddComponent<CardScript>();
		logic.cardType = hasAttack ? EnumStorage.CardType.Creature : EnumStorage.CardType.None;
		logic.printedAttack = hasAttack ? 4 : 0;
		logic.alwaysShowAttack = false;
		logic.cardDesc = cardDesc;
		logic.rarity = EnumStorage.Rarity.Common;

		var faceObj = CreateChildWithComponent<SpriteRenderer>(cardObj.transform, "Face");
		var imgObj = CreateChildWithComponent<SpriteRenderer>(cardObj.transform, "Img");
		var dividerObj = CreateChildWithComponent<SpriteRenderer>(cardObj.transform, "Divider");

		var phys = cardObj.AddComponent<CardPhysObjScript>();
		phys.cardFace = faceObj.GetComponent<SpriteRenderer>();
		phys.cardImg = imgObj.GetComponent<SpriteRenderer>();
		phys.cardImg.sprite = CreateTestSprite("StaleArt", new Color(1f, 0f, 1f, 1f));
		phys.cardFace.color = Color.magenta;
		phys.cardDivider = dividerObj.GetComponent<SpriteRenderer>();
		phys.cardNamePrint = CreateTextPrint(cardObj.transform, "NamePrint");
		phys.cardDescPrint = CreateTextPrint(cardObj.transform, "DescPrint");
		phys.cardCostPrint = CreateTextPrint(cardObj.transform, "CostPrint");
		phys.cardRarityPrint = CreateTextPrint(cardObj.transform, "RarityPrint");
		phys.cardTagPrint = CreateTextPrint(cardObj.transform, "TagPrint");
		phys.cardAttackPrint = CreateTextPrint(cardObj.transform, "AttackPrint");
		phys.cardAttackPrint.text = "4";
		phys.cardImRepresenting = logic;
		Sprite ownerArt = CreateTestSprite("OwnerArt", new Color(0.2f, 0.8f, 0.3f, 1f));
		logic.ownerCardFaceSprite = ownerArt;
		phys.ownerCardFaceSprite = CreateTestSprite("TemplateOwnerArt", new Color(0.2f, 0.4f, 0.9f, 1f));

		typeof(CardPhysObjScript).GetMethod("BuildFlipRoot", InstanceFlags).Invoke(phys, null);
		Transform backTransform = phys.transform.Find("FlipRoot/CardBack");
		Assert.IsNotNull(backTransform, "BuildFlipRoot created the CardBack placeholder under FlipRoot");

		return new TestCardRig
		{
			Root = cardObj,
			Logic = logic,
			Phys = phys,
			CardFace = phys.cardFace,
			CardImg = phys.cardImg,
			CardDivider = phys.cardDivider,
			NamePrint = phys.cardNamePrint,
			DescPrint = phys.cardDescPrint,
			CostPrint = phys.cardCostPrint,
			RarityPrint = phys.cardRarityPrint,
			TagPrint = phys.cardTagPrint,
			AttackPrint = phys.cardAttackPrint,
			CardBack = backTransform.gameObject,
			ExpectedOwnerArt = ownerArt
		};
	}

	private Sprite CreateTestSprite(string name, Color color)
	{
		var tex = new Texture2D(2, 2, TextureFormat.RGBA32, false) { name = name + "Tex" };
		tex.SetPixels(new[] { color, color, color, color });
		tex.Apply();
		_createdAssets.Add(tex);
		Sprite sprite = Sprite.Create(tex, new Rect(0, 0, 2, 2), new Vector2(0.5f, 0.5f), 2f);
		sprite.name = name;
		_createdAssets.Add(sprite);
		return sprite;
	}

	private static GameObject CreateChildWithComponent<T>(Transform parent, string name) where T : Component
	{
		var go = new GameObject(name);
		go.transform.SetParent(parent, false);
		go.AddComponent<T>();
		return go;
	}

	private static TextMeshPro CreateTextPrint(Transform parent, string name)
	{
		GameObject go = CreateChildWithComponent<TextMeshPro>(parent, name);
		return go.GetComponent<TextMeshPro>();
	}

	private static void InvokeMidpointFaceSwap(TestCardRig rig)
	{
		typeof(CardPhysObjScript).GetMethod("ApplyFaceVisibility", InstanceFlags).Invoke(rig.Phys, null);
	}

	private static void AssertAllTextInactive(TestCardRig rig, string context)
	{
		foreach (GameObject textObj in rig.AllTextObjects)
		{
			Assert.IsFalse(textObj.activeSelf, $"{context}: expected {textObj.name} inactive, but it is active");
		}
	}
}
