using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using NUnit.Framework;
using UnityEngine;

// Registry edits drift silently when a skill is added or a report moves; fail the EditMode suite instead.
public class SkillReviewRegistryTests
{
	[Test]
	public void Registry_ListsEverySkillAndEveryLinkedReportExists()
	{
		string root = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
		string skillsRoot = Path.Combine(root, ".agents", "skills");
		string registryPath = Path.Combine(root, "docs", "SkillReview_Registry.md");

		Assert.IsTrue(File.Exists(registryPath), "Missing registry: " + registryPath);
		string registry = File.ReadAllText(registryPath);
		MatchCollection rows = Regex.Matches(registry, @"^\|\s*`([^`]+)`\s*\|", RegexOptions.Multiline);
		var registered = new HashSet<string>(StringComparer.Ordinal);
		foreach (Match row in rows)
			Assert.IsTrue(registered.Add(row.Groups[1].Value), "Duplicate registry row: " + row.Groups[1].Value);

		var actual = new HashSet<string>(
			Directory.GetDirectories(skillsRoot)
				.Where(dir => File.Exists(Path.Combine(dir, "SKILL.md")))
				.Select(Path.GetFileName),
			StringComparer.Ordinal);
		CollectionAssert.AreEquivalent(actual.ToArray(), registered.ToArray(),
			"Registry must list every directory with a SKILL.md exactly once.");

		foreach (Match link in Regex.Matches(registry, @"\]\(([^)]+\.md)\)"))
		{
			string target = link.Groups[1].Value;
			if (Uri.TryCreate(target, UriKind.Absolute, out Uri uri) && (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps))
				continue;
			Assert.IsTrue(File.Exists(Path.Combine(root, "docs", target)),
				"Registry report link does not resolve under docs/: " + target);
		}
	}

	[Test]
	public void Registry_DatesMatchEachSkillReviewedMetadata()
	{
		string root = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
		string skillsRoot = Path.Combine(root, ".agents", "skills");
		string registry = File.ReadAllText(Path.Combine(root, "docs", "SkillReview_Registry.md"));
		var registryDates = new Dictionary<string, string>(StringComparer.Ordinal);
		foreach (Match row in Regex.Matches(registry, @"^\|\s*`([^`]+)`\s*\|\s*(\d{4}-\d{2}-\d{2})", RegexOptions.Multiline))
			registryDates[row.Groups[1].Value] = row.Groups[2].Value;

		foreach (string dir in Directory.GetDirectories(skillsRoot).Where(d => File.Exists(Path.Combine(d, "SKILL.md"))))
		{
			string skill = Path.GetFileName(dir);
			string text = File.ReadAllText(Path.Combine(dir, "SKILL.md"));
			Match frontmatter = Regex.Match(text, @"\A---\r?\n(.*?)\r?\n---", RegexOptions.Singleline);
			Assert.IsTrue(frontmatter.Success, skill + ": missing YAML frontmatter");
			Match name = Regex.Match(frontmatter.Groups[1].Value, @"(?m)^name:\s*(\S+)\s*$");
			Assert.IsTrue(name.Success && name.Groups[1].Value == skill, skill + ": frontmatter name must match its directory");
			Match description = Regex.Match(frontmatter.Groups[1].Value, @"(?m)^description:\s*\S");
			Assert.IsTrue(description.Success, skill + ": frontmatter description must be non-empty");
			Match reviewed = Regex.Match(frontmatter.Groups[1].Value, @"(?m)^last_reviewed:\s*(\d{4}-\d{2}-\d{2})\s*$");
			Assert.IsTrue(reviewed.Success, skill + ": last_reviewed must be YYYY-MM-DD");
			Assert.IsTrue(DateTime.TryParseExact(reviewed.Groups[1].Value, "yyyy-MM-dd", null,
				System.Globalization.DateTimeStyles.None, out DateTime reviewedDate), skill + ": invalid last_reviewed date");
			Assert.LessOrEqual(reviewedDate, DateTime.Today.AddDays(1), skill + ": last_reviewed is in the future");
			Assert.IsTrue(registryDates.TryGetValue(skill, out string registryDate), skill + ": registry has no dated row");
			Assert.AreEqual(reviewed.Groups[1].Value, registryDate, skill + ": registry date differs from SKILL.md last_reviewed");
		}
	}

	[Test]
	public void Skills_RelativeMarkdownLinksResolveAndNoArchiveDuplicates()
	{
		string root = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
		string skillsRoot = Path.Combine(root, ".agents", "skills");
		Assert.IsEmpty(Directory.GetFiles(skillsRoot, "*.skill", SearchOption.AllDirectories),
			"Stray .skill archive duplicates a live skill directory.");

		foreach (string markdown in Directory.GetFiles(skillsRoot, "*.md", SearchOption.AllDirectories))
		{
			string text = File.ReadAllText(markdown);
			foreach (Match link in Regex.Matches(text, @"!?\[[^\]]*\]\(([^)]+)\)"))
			{
				string target = link.Groups[1].Value.Trim();
				if (target.StartsWith("<", StringComparison.Ordinal) && target.EndsWith(">", StringComparison.Ordinal))
					target = target.Substring(1, target.Length - 2);
				if (target.StartsWith("#", StringComparison.Ordinal) ||
					Uri.TryCreate(target, UriKind.Absolute, out Uri uri) &&
					(uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps || uri.Scheme == Uri.UriSchemeMailto))
					continue;

				int hash = target.IndexOf('#');
				if (hash >= 0) target = target.Substring(0, hash);
				if (target.Length == 0) continue;
				string resolved = Path.GetFullPath(Path.Combine(Path.GetDirectoryName(markdown), target));
				Assert.IsTrue(File.Exists(resolved) || Directory.Exists(resolved),
					markdown + ": broken relative link " + link.Groups[1].Value);
			}
		}
	}
}
