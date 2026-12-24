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
		Assert.ContainsSingle(c => c == "git svn --version", commands, string.Join(Environment.NewLine, commands));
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
		Assert.ContainsSingle(c => c == "git svn --version", commands, string.Join(Environment.NewLine, commands));
		Assert.Contains("Configuration Errors", console.Output);
		Assert.Contains("git-svn is not available", console.Output);
		Assert.DoesNotContain("ready for migration", console.Output);
	}

	[TestMethod]
	public void ValidateConfiguration_InputEndsEarly_ReportsThatValidationWasCancelled()
	{
		using TestConsole console = new();
		console.Interactive();
		console.Input.PushTextWithEnter("https://svn.example.com/repo");

		SvnToGitCli.ValidateConfiguration(console);

		Assert.Contains("Validation cancelled.", console.Output);
		Assert.DoesNotContain("Configuration is valid", console.Output);
	}

	[TestMethod]
	public void ValidateConfiguration_CompleteInput_ValidatesAndShowsTheResult()
	{
		using TestConsole console = new();
		console.Profile.Width = 500;
		console.Interactive();
		console.Input.PushTextWithEnter("https://svn.example.com/repo");
		console.Input.PushTextWithEnter(Path.Combine(Path.GetTempPath(), $"svntogit-validate-{Guid.NewGuid():N}"));
		console.Input.PushTextWithEnter("y"); // use an authors file
		console.Input.PushTextWithEnter(Path.Combine(Path.GetTempPath(), $"missing-authors-{Guid.NewGuid():N}.txt"));
		console.Input.PushKey(ConsoleKey.Enter); // preserve empty directories
		console.Input.PushKey(ConsoleKey.Enter); // no advanced options

		SvnToGitCli.ValidateConfiguration(console);

		Assert.Contains("Configuration Errors", console.Output);
		Assert.Contains("Authors file does not exist", console.Output);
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
