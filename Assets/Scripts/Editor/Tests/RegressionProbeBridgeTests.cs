using System.IO;
using NUnit.Framework;
using OneDeckPlayTools;

/// <summary>Pure parsing and JSONL emission checks for RegressionProbeBridge (no Play Mode needed).</summary>
public class RegressionProbeBridgeTests
{
	[Test]
	public void BuildJsonlLine_EscapesSpecialCharactersAndMatchesCollectorSchema()
	{
		string line = RegressionProbeBridge.BuildJsonlLine(
			"RC-20261227-abc123", "probe-01", "auto", "T1", "pass", "ratio=1.2 \"ok\"\nnext\\path", "2026-12-27");
		Assert.AreEqual(
			"{\"rc\":\"RC-20261227-abc123\",\"session\":\"probe-01\",\"kind\":\"auto\",\"tier\":\"T1\",\"result\":\"pass\",\"detail\":\"ratio=1.2 \\\"ok\\\" next\\\\path\",\"date\":\"2026-12-27\"}",
			line);
	}

	[Test]
	public void ExtractTier_HandlesDecoratedAndMissingTiers()
	{
		Assert.AreEqual("T1", RegressionProbeBridge.ExtractTier("foo tier=T1 bar", "T2"));
		Assert.AreEqual("T3", RegressionProbeBridge.ExtractTier("tier=T3(seed)+T2(driver/snapshot)", "T1"));
		Assert.AreEqual("T1", RegressionProbeBridge.ExtractTier("tier=T1(bypass)", "T3"));
		Assert.AreEqual("T2", RegressionProbeBridge.ExtractTier("no tier mentioned", "T2"));
	}

	[Test]
	public void TryParseProbeConsoleLine_ParsesPassFailSkipAndIgnoresDone()
	{
		string verdict, idToken, tier, detail;
		Assert.IsTrue(RegressionProbeBridge.TryParseProbeConsoleLine(
			"[PROBE PASS] RC-20261227-abc123 | peak=1.20 tier=T2", out verdict, out idToken, out tier, out detail));
		Assert.AreEqual("pass", verdict);
		Assert.AreEqual("RC-20261227-abc123", idToken);
		Assert.AreEqual("T2", tier);

		Assert.IsTrue(RegressionProbeBridge.TryParseProbeConsoleLine(
			"[PROBE FAIL] SHOP-X tier=T1(bypass) reason=timeout", out verdict, out idToken, out tier, out detail));
		Assert.AreEqual("fail", verdict);
		Assert.AreEqual("SHOP-X", idToken);
		Assert.AreEqual("T1", tier);

		Assert.IsTrue(RegressionProbeBridge.TryParseProbeConsoleLine(
			"[PROBE SKIP] RC-20261227-abc123 reason=not-in-shop", out verdict, out idToken, out tier, out detail));
		Assert.AreEqual("skip", verdict);

		Assert.IsFalse(RegressionProbeBridge.TryParseProbeConsoleLine(
			"[PROBE DONE] pass=3 fail=0 skip=1", out verdict, out idToken, out tier, out detail));
	}

	[Test]
	public void FindRcIds_DedupesAndPreservesOrder()
	{
		var ids = RegressionProbeBridge.FindRcIds(
			"RC-20261227-a1 and RC-20261227-b2 mention RC-20261227-a1 again");
		Assert.AreEqual(new[] { "RC-20261227-a1", "RC-20261227-b2" }, ids);
	}

	[Test]
	public void SanitizeSession_RemovesSpacesAndPipes()
	{
		Assert.AreEqual("my-session-1", RegressionProbeBridge.SanitizeSession("  my session|1  "));
		Assert.AreEqual("session", RegressionProbeBridge.SanitizeSession("   "));
	}

	[Test]
	public void Run_WritesValidRecordsAndSkipsWriteNothing()
	{
		string tempFile = Path.Combine(Path.GetTempPath(), "rc-bridge-test-" + System.Guid.NewGuid().ToString("N") + ".jsonl");
		try
		{
			using (var run = new RegressionEvidenceRun("probe test|1", tempFile, false))
			{
				run.Record("RC-20261227-abc123", "auto", "T1", "pass", "detail one");
				run.Skip("RC-20261227-abc123", "not in shop phase");
				run.Record("RC-20261227-def456", "manual", "T2", "pending", "needs eye check");
				Assert.AreEqual(2, run.RecordCount);
			}
			string[] lines = File.ReadAllLines(tempFile);
			Assert.AreEqual(2, lines.Length);
			StringAssert.Contains("\"session\":\"probe-test-1\"", lines[0]);
			StringAssert.Contains("\"kind\":\"manual\"", lines[1]);
			StringAssert.Contains("\"result\":\"pending\"", lines[1]);
		}
		finally
		{
			if (File.Exists(tempFile)) File.Delete(tempFile);
		}
	}
}
