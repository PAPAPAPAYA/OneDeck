using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Threading.Tasks;
using DefaultNamespace.Managers;
using NUnit.Framework;
using UnityEngine;

/// <summary>
/// EditMode coverage for the always-on Play Mode trace file layer. Runtime lifecycle and
/// Unity log capture are intentionally not PlayMode-tested here; these tests pin the
/// synchronous file writer that the runtime hook delegates to.
/// </summary>
public class PlayModeTraceTests
{
	private string tempRoot;
	private string sessionDir;

	private static string ReadShared(string path)
	{
		using (var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
		using (var reader = new StreamReader(stream, new UTF8Encoding(false)))
		{
			return reader.ReadToEnd();
		}
	}

	private static string[] ReadSharedLines(string path)
	{
		return ReadShared(path).Split(new[] { "\r\n" }, StringSplitOptions.RemoveEmptyEntries);
	}

	[SetUp]
	public void SetUp()
	{
		tempRoot = Path.Combine(Path.GetTempPath(), "onedeck_playmode_trace_" + Guid.NewGuid().ToString("N"));
		sessionDir = Path.Combine(tempRoot, "Play_20261220_120000_000");
		Directory.CreateDirectory(tempRoot);
	}

	[TearDown]
	public void TearDown()
	{
		if (Directory.Exists(tempRoot)) Directory.Delete(tempRoot, true);
	}

	[Test]
	public void Writer_CreatesBothFiles_AndAppendsReadableEventsWhileOpen()
	{
		using (var writer = new PlayModeTraceWriter(sessionDir, "# header"))
		{
			writer.WriteEvent("t=+0.000s f=1 phase=Boot combat=- | ", "session-start", "seed=42");
			writer.WriteEvent("t=+0.001s f=2 phase=Combat combat=3 | ", "reveal", "id=\"wolf\"");

			Assert.IsTrue(writer.IsOpen);
			Assert.IsTrue(File.Exists(writer.TracePath));
			Assert.IsTrue(File.Exists(writer.ErrorsPath));
			Assert.AreEqual(0, writer.ErrorCount);

			string live = ReadShared(writer.TracePath);
			StringAssert.StartsWith("# header\r\n", live);
			StringAssert.Contains("session-start seed=42\r\n", live);
			StringAssert.Contains("reveal id=\"wolf\"\r\n", live);
		}
	}

	[Test]
	public void Writer_StoresFullErrorsSeparately_AndReturnsSequentialIndexes()
	{
		using (var writer = new PlayModeTraceWriter(sessionDir))
		{
			int first = writer.WriteError(new DateTimeOffset(2026, 12, 20, 12, 0, 0, TimeSpan.FromHours(8)),
				42, "Error", "boom\nsecond line", "at A.B()\r\nat C.D()");
			int second = writer.WriteError(DateTimeOffset.Now, 43, "Exception", "outer", "at E.F()");
			writer.WriteEvent("t=+0.010s f=42 phase=Combat combat=3 | ", "error", "type=Error index=1 details=\"errors.txt#1\"");

			Assert.AreEqual(1, first);
			Assert.AreEqual(2, second);
			Assert.AreEqual(2, writer.ErrorCount);
			string errors = ReadShared(writer.ErrorsPath);
			StringAssert.Contains("--- error #1 | 2026-12-20T12:00:00.0000000+08:00 | frame=42 | type=Error ---", errors);
			StringAssert.Contains("boom\nsecond line", errors);
			StringAssert.Contains("at A.B()\r\nat C.D()", errors);
			StringAssert.Contains("--- error #2 |", errors);
			StringAssert.Contains("type=Exception ---", errors);
			StringAssert.Contains("error type=Error index=1 details=\"errors.txt#1\"", ReadShared(writer.TracePath));
		}
	}

	[Test]
	public void Writer_DisposeIsIdempotent_AndLateWritesAreIgnored()
	{
		var writer = new PlayModeTraceWriter(sessionDir);
		writer.WriteEvent("p | ", "before");
		writer.Dispose();
		writer.Dispose();
		string afterDispose = ReadShared(writer.TracePath);

		writer.WriteEvent("p | ", "after");
		int errorIndex = writer.WriteError(DateTimeOffset.Now, 1, "Error", "late", "stack");

		Assert.IsFalse(writer.IsOpen);
		Assert.AreEqual(0, errorIndex);
		StringAssert.Contains("before", afterDispose);
		Assert.AreEqual(afterDispose, ReadShared(writer.TracePath));
		Assert.AreEqual(0, writer.ErrorCount);
	}

	[Test]
	public void Writer_ConcurrentEvents_ProduceWholeLines()
	{
		const int count = 200;
		using (var writer = new PlayModeTraceWriter(sessionDir))
		{
			Parallel.For(0, count, i => writer.WriteEvent("p | ", "event", "i=" + i));

			string[] lines = ReadSharedLines(writer.TracePath);
			Assert.AreEqual(count, lines.Length);
			foreach (string line in lines) StringAssert.StartsWith("p | event i=", line);
		}
	}

	[Test]
	public void PruneOldSessions_KeepsNewestTimestampedFolders_AndLeavesOtherFoldersAlone()
	{
		for (int i = 0; i < 22; i++)
		{
			string dir = Path.Combine(tempRoot, "Play_20261220_000000_" + i.ToString("000"));
			Directory.CreateDirectory(dir);
			File.WriteAllText(Path.Combine(dir, "trace.log"), "old");
		}
		string unrelated = Path.Combine(tempRoot, "keep-other");
		Directory.CreateDirectory(unrelated);

		int removed = PlayModeTraceWriter.PruneOldSessions(tempRoot, 20);

		Assert.AreEqual(2, removed);
		Assert.IsFalse(Directory.Exists(Path.Combine(tempRoot, "Play_20261220_000000_000")));
		Assert.IsFalse(Directory.Exists(Path.Combine(tempRoot, "Play_20261220_000000_001")));
		Assert.IsTrue(Directory.Exists(Path.Combine(tempRoot, "Play_20261220_000000_002")));
		Assert.IsTrue(Directory.Exists(Path.Combine(tempRoot, "Play_20261220_000000_021")));
		Assert.IsTrue(Directory.Exists(unrelated));
	}

	[Test]
	public void RuntimeBootstrap_IsAutoInstalled_AndInactiveInEditMode()
	{
		MethodInfo[] methods = typeof(PlayModeTrace).GetMethods(BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public);
		RuntimeInitializeOnLoadMethodAttribute[] bootstrap = methods
			.SelectMany(m => m.GetCustomAttributes(typeof(RuntimeInitializeOnLoadMethodAttribute), false).Cast<RuntimeInitializeOnLoadMethodAttribute>())
			.ToArray();

		Assert.AreEqual(2, bootstrap.Length, "PlayModeTrace must auto-start in Play Mode and reset statics before it");
		Assert.IsTrue(methods.Any(m => m.Name == "StartSession"));
		Assert.IsTrue(methods.Any(m => m.Name == "ResetStatics"));
		Assert.IsFalse(PlayModeTrace.IsActive, "EditMode must not open a Play Mode trace session");
	}
}
