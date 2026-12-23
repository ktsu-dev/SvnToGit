// Copyright (c) 2023-2026 ktsu-dev contributors

namespace ktsu.SvnToGit.Test;

using ktsu.SvnToGit.Cli;
using ktsu.SvnToGit.Core;
using Spectre.Console.Testing;

/// <summary>
/// Tests that the CLI treats a path typed at a prompt the way a shell would: surrounding quotes removed,
/// a leading <c>~</c> expanded to the home directory, and a relative path resolved to a full one.
/// </summary>
[TestClass]
public class SvnToGitCliPathTests
{
	private static readonly string Home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);

	[TestMethod]
	[DataRow("~/code/repo-git", DisplayName = "~/")]
	[DataRow("'~/code/repo-git'", DisplayName = "single-quoted ~/")]
	[DataRow("\"~/code/repo-git\"", DisplayName = "double-quoted ~/")]
	[DataRow("  ~/code/repo-git  ", DisplayName = "surrounded by spaces")]
	public void NormalizePathAnswer_LeadingTilde_ExpandsToTheHomeDirectory(string answer) =>
		Assert.AreEqual(Path.GetFullPath(Path.Join(Home, "code", "repo-git")), SvnToGitCli.NormalizePathAnswer(answer));

	[TestMethod]
	public void NormalizePathAnswer_TildeBackslash_ExpandsToTheHomeDirectoryOnWindows()
	{
		if (!OperatingSystem.IsWindows())
		{
			Assert.Inconclusive("A backslash separates directories only on Windows.");
		}

		Assert.AreEqual(Path.GetFullPath(Path.Join(Home, "code", "repo-git")), SvnToGitCli.NormalizePathAnswer("~\\code\\repo-git"));
	}

	[TestMethod]
	public void NormalizePathAnswer_TildeAlone_IsTheHomeDirectory() =>
		Assert.AreEqual(Path.GetFullPath(Home), SvnToGitCli.NormalizePathAnswer("~"));

	[TestMethod]
	[DataRow("\"/srv/My Repos/x\"", "/srv/My Repos/x", DisplayName = "double quotes")]
	[DataRow("'/srv/My Repos/x'", "/srv/My Repos/x", DisplayName = "single quotes")]
	[DataRow("\"C:\\a b\\x\"", "C:\\a b\\x", DisplayName = "Explorer's Copy as path")]
	public void NormalizePathAnswer_QuotedPath_DropsTheQuotes(string answer, string unquoted) =>
		Assert.AreEqual(Path.GetFullPath(unquoted), SvnToGitCli.NormalizePathAnswer(answer));

	[TestMethod]
	[DataRow("\"/srv/x'", DisplayName = "mismatched quotes")]
	[DataRow("/srv/x\"", DisplayName = "a trailing quote only")]
	public void NormalizePathAnswer_UnmatchedQuotes_AreKept(string answer) =>
		Assert.AreEqual(Path.GetFullPath(answer), SvnToGitCli.NormalizePathAnswer(answer));

	[TestMethod]
	public void NormalizePathAnswer_RelativePath_IsResolvedAgainstTheCurrentDirectory() =>
		Assert.AreEqual(Path.Combine(Environment.CurrentDirectory, "repo-git"), SvnToGitCli.NormalizePathAnswer("repo-git"));

	[TestMethod]
	public void NormalizePathAnswer_TildeInsideAName_IsNotExpanded() =>
		Assert.AreEqual(Path.GetFullPath("~backup"), SvnToGitCli.NormalizePathAnswer("~backup"));

	[TestMethod]
	[DataRow("https://svn.example.com/repo", "https://svn.example.com/repo", DisplayName = "URL")]
	[DataRow("\"https://svn.example.com/my repo\"", "https://svn.example.com/my repo", DisplayName = "quoted URL")]
	[DataRow("  file:///srv/svn/repo ", "file:///srv/svn/repo", DisplayName = "file URL with spaces")]
	public void NormalizePathAnswer_Url_IsOnlyTrimmedAndUnquoted(string answer, string expected) =>
		Assert.AreEqual(expected, SvnToGitCli.NormalizePathAnswer(answer));

	[TestMethod]
	[DataRow("", DisplayName = "empty")]
	[DataRow("\"\"", DisplayName = "empty quotes")]
	[DataRow("  ' '  ", DisplayName = "quoted spaces")]
	public void NormalizePathAnswer_NothingButQuotesAndSpaces_IsEmpty(string answer) =>
		Assert.AreEqual(string.Empty, SvnToGitCli.NormalizePathAnswer(answer));

	[TestMethod]
	public void CollectMigrationConfiguration_TildeAndQuotedPaths_AreNormalisedForEachPrompt()
	{
		using TestConsole console = new();
		console.Profile.Width = 500;
		console.Interactive();
		console.Input.PushTextWithEnter("\"~/svn/my repo\"");
		console.Input.PushTextWithEnter("'~/code/repo-git'");
		console.Input.PushTextWithEnter("y"); // use an authors file
		console.Input.PushTextWithEnter("\"~/authors.txt\"");
		console.Input.PushKey(ConsoleKey.Enter); // preserve empty directories
		console.Input.PushKey(ConsoleKey.Enter); // no advanced options

		SvnMigrationConfig? config = SvnToGitCli.CollectMigrationConfiguration(console);

		Assert.IsNotNull(config, console.Output);
		Assert.AreEqual(Path.GetFullPath(Path.Join(Home, "svn", "my repo")), config.SvnRepositoryPath);
		Assert.AreEqual(Path.GetFullPath(Path.Join(Home, "code", "repo-git")), config.GitRepositoryPath);
		Assert.AreEqual(Path.GetFullPath(Path.Join(Home, "authors.txt")), config.AuthorsFile);
	}

	[TestMethod]
	public void CollectMigrationConfiguration_QuotedSvnPath_ProposesAGitPathBesideTheUnquotedSource()
	{
		using TestConsole console = new();
		console.Profile.Width = 500;
		console.Interactive();
		console.Input.PushTextWithEnter("\"/srv/svn/my repo\"");
		console.Input.PushKey(ConsoleKey.Enter); // accept the proposed Git path
		console.Input.PushTextWithEnter("n"); // no authors file
		console.Input.PushKey(ConsoleKey.Enter); // preserve empty directories
		console.Input.PushKey(ConsoleKey.Enter); // no advanced options

		SvnMigrationConfig? config = SvnToGitCli.CollectMigrationConfiguration(console);

		Assert.IsNotNull(config, console.Output);
		Assert.AreEqual(Path.GetFullPath("/srv/svn/my repo-git"), config.GitRepositoryPath);
	}
}
