// Copyright (c) 2023-2026 ktsu-dev contributors

namespace ktsu.SvnToGit.Test;

using ktsu.SvnToGit.Cli;
using ktsu.SvnToGit.Core;
using Spectre.Console;

/// <summary>
/// Tests that the CLI's progress bar ends on the outcome <see cref="SvnToGitCli.ReportResult"/> writes, rather
/// than on a progress report that arrives after it.
/// </summary>
[TestClass]
public class SvnToGitCliProgressTests
{
	[TestMethod]
	public void TaskProgress_ReportUnderAContextThatDefersPosts_UpdatesTheTaskBeforeReportReturns()
	{
		SynchronizationContext? previous = SynchronizationContext.Current;
		SynchronizationContext.SetSynchronizationContext(new NeverRunningContext());

		try
		{
			ProgressTask task = new(0, "Migrating", 100);
			IProgress<MigrationProgress> progress = SvnToGitCli.TaskProgress(task);

			progress.Report(new MigrationProgress("Cloning", "Cloning SVN repository with git-svn", 30, default, default));

			Assert.AreEqual(30, task.Value);
			Assert.AreEqual(SvnToGitCli.ProgressDescription(new MigrationProgress("Cloning", "Cloning SVN repository with git-svn", 30, default, default)), task.Description);
		}
		finally
		{
			SynchronizationContext.SetSynchronizationContext(previous);
		}
	}

	[TestMethod]
	public void TaskProgress_ErrorReportAfterProgress_KeepsTheBarWhereItWas()
	{
		ProgressTask task = new(0, "Migrating", 100);
		IProgress<MigrationProgress> progress = SvnToGitCli.TaskProgress(task);

		progress.Report(new MigrationProgress("Cloning", "Cloning SVN repository with git-svn", 30, default, default));
		progress.Report(new MigrationProgress("Error", "Git command failed: boom", 0, default, default));

		Assert.AreEqual(30, task.Value);
		Assert.Contains("boom", task.Description);
	}

	[TestMethod]
	public void ReportResult_Success_FillsAndStopsTheTask()
	{
		(IAnsiConsole console, _) = CreateConsole();
		ProgressTask task = new(0, "Migrating", 100) { Value = 90 };

		SvnToGitCli.ReportResult(console, task, new MigrationResult(true, "/git", "done"));

		Assert.AreEqual(100, task.Value);
		Assert.IsTrue(task.IsFinished);
		Assert.AreEqual("[green]Migration completed successfully![/]", task.Description);
	}

	[TestMethod]
	public void ReportResult_Failure_StopsTheTaskWhereTheMigrationFailed()
	{
		(IAnsiConsole console, _) = CreateConsole();
		ProgressTask task = new(0, "Migrating", 100) { Value = 30 };

		SvnToGitCli.ReportResult(console, task, new MigrationResult(false, null, null) { Errors = ["Cloning failed: boom"] });

		Assert.AreEqual(30, task.Value);
		Assert.IsTrue(task.IsFinished);
		Assert.AreEqual("[red]Migration failed[/]", task.Description);
	}

	private static (IAnsiConsole Console, StringWriter Writer) CreateConsole()
	{
		StringWriter writer = new();
		IAnsiConsole console = AnsiConsole.Create(new AnsiConsoleSettings
		{
			Ansi = AnsiSupport.No,
			ColorSystem = ColorSystemSupport.NoColors,
			Out = new AnsiConsoleOutput(writer),
		});
		console.Profile.Width = 500;
		return (console, writer);
	}

	/// <summary>
	/// Queues posted callbacks and never runs them, so a handler that only posts its work is seen not to have done it
	/// </summary>
	private sealed class NeverRunningContext : SynchronizationContext
	{
		public override void Post(SendOrPostCallback d, object? state)
		{
		}
	}
}
