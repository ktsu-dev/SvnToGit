// Copyright (c) 2023-2026 ktsu-dev contributors

namespace ktsu.SvnToGit.Test;

using ktsu.SvnToGit.Cli;
using ktsu.SvnToGit.Core;
using Spectre.Console.Testing;

/// <summary>
/// Tests that the CLI's Validate menu validates once, without artificial delay, and reports the result of
/// that one validation.
/// </summary>
[TestClass]
public class SvnToGitCliValidateTests
{
	[TestMethod]
	public void ValidateAndReport_ValidConfiguration_StartsGitSvnOnceAndShowsTheValidPanel()
	{
		using TestConsole console = new();
		console.Profile.Width = 500;
		List<string> commands = [];

		IReadOnlyList<string> errors = SvnToGitCli.ValidateAndReport(console, new SvnToGitMigrator(ValidConfig(), Runner(commands, gitSvnInstalled: true)));

		Assert.IsEmpty(errors);
		Assert.AreEqual(1, commands.Count(c => c == "git svn --version"), string.Join(Environment.NewLine, commands));
		Assert.Contains("Configuration is valid and ready for migration!", console.Output);
		Assert.DoesNotContain("Configuration Errors", console.Output);
	}

	[TestMethod]
	public void ValidateAndReport_GitSvnMissing_StartsGitSvnOnceAndShowsTheErrorInThePanel()
	{
		using TestConsole console = new();
		console.Profile.Width = 500;
		List<string> commands = [];

		IReadOnlyList<string> errors = SvnToGitCli.ValidateAndReport(console, new SvnToGitMigrator(ValidConfig(), Runner(commands, gitSvnInstalled: false)));

		Assert.HasCount(1, errors);
		Assert.AreEqual(1, commands.Count(c => c == "git svn --version"), string.Join(Environment.NewLine, commands));
		Assert.Contains("Configuration Errors", console.Output);
		Assert.Contains("git-svn is not available", console.Output);
		Assert.DoesNotContain("ready for migration", console.Output);
	}

	private static SvnMigrationConfig ValidConfig() => new()
	{
		SvnRepositoryPath = "https://svn.example.com/repo",
		GitRepositoryPath = Path.Combine(Path.GetTempPath(), $"svntogit-validate-{Guid.NewGuid():N}"),
	};

	private static Func<string, IEnumerable<string>, CancellationToken, Task<ProcessResult>> Runner(List<string> commands, bool gitSvnInstalled) =>
		(fileName, arguments, _) =>
		{
			commands.Add($"{fileName} {string.Join(' ', arguments)}");
			return Task.FromResult(new ProcessResult(gitSvnInstalled ? 0 : 1, string.Empty, string.Empty));
		};
}
