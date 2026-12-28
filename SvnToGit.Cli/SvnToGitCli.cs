// Copyright (c) 2023-2026 ktsu-dev contributors

namespace ktsu.SvnToGit.Cli;

using System.Collections.ObjectModel;
using ktsu.Extensions;
using ktsu.SvnToGit.Core;
using Spectre.Console;

/// <summary>
/// TUI-based SVN to Git migration application
/// </summary>
public static class SvnToGitCli
{
	/// <summary>
	/// Main entry point
	/// </summary>
	public static async Task Main()
	{
		// Display welcome banner
		AnsiConsole.Write(
			new FigletText("SVN to Git")
				.Centered()
				.Color(Color.Blue));

		AnsiConsole.Write(
			new Panel(new Text("Welcome to the SVN to Git Migration Tool\nThis tool helps you migrate SVN repositories to Git while preserving history.", style: Style.Parse("dim")))
				.Border(BoxBorder.Rounded)
				.BorderColor(Color.Yellow)
				.Header("[yellow]Migration Tool[/]"));

		AnsiConsole.WriteLine();

		try
		{
			while (true)
			{
				string choice = ShowMainMenu();

				switch (choice)
				{
					case "migrate":
						await PerformMigration().ConfigureAwait(false);
						break;
					case "validate":
						ValidateConfiguration(AnsiConsole.Console);
						break;
					case "help":
						ShowHelp();
						break;
					case "exit":
						AnsiConsole.MarkupLine("[green]Thanks for using SVN to Git Migration Tool![/]");
						return;
					default:
						break;
				}

				AnsiConsole.WriteLine();
				AnsiConsole.MarkupLine("[grey]Press any key to continue...[/]");
				Console.ReadKey();
				AnsiConsole.Clear();
			}
		}
		catch (OperationCanceledException)
		{
			AnsiConsole.MarkupLine("[yellow]Operation was cancelled.[/]");
		}
		catch (InvalidOperationException ex)
		{
			AnsiConsole.WriteException(ex);
		}
		catch (IOException ex)
		{
			AnsiConsole.WriteException(ex);
		}
	}

	private static string ShowMainMenu()
	{
		AnsiConsole.Write(new Rule("[blue]Main Menu[/]").RuleStyle("grey").LeftJustified());

		return AnsiConsole.Prompt(
			new SelectionPrompt<string>()
				.Title("What would you like to do?")
				.PageSize(10)
				.AddChoices([
					"migrate", "validate", "help", "exit"
				])
				.UseConverter(choice => choice switch
				{
					"migrate" => "🔄 Start Migration",
					"validate" => "✅ Validate Configuration",
					"help" => "❓ Help & Information",
					"exit" => "🚪 Exit",
					_ => choice
				}));
	}

	private static async Task PerformMigration()
	{
		AnsiConsole.Write(new Rule("[green]SVN to Git Migration[/]").RuleStyle("green").LeftJustified());

		// Collect migration configuration
		SvnMigrationConfig? config = CollectMigrationConfiguration(AnsiConsole.Console);

		if (config == null)
		{
			AnsiConsole.MarkupLine("[red]Migration cancelled.[/]");
			return;
		}

		// Validate configuration
		SvnToGitMigrator migrator = new(config);
		IReadOnlyList<string> validationErrors = migrator.ValidateConfiguration();

		if (validationErrors.Count > 0)
		{
			AnsiConsole.MarkupLine("[red]Configuration validation failed:[/]");
			WriteErrors(AnsiConsole.Console, validationErrors);
			return;
		}

		// Confirm migration
		if (!await AnsiConsole.ConfirmAsync(ConfirmMigrationPrompt(config)).ConfigureAwait(false))
		{
			AnsiConsole.MarkupLine("[yellow]Migration cancelled.[/]");
			return;
		}

		// Perform migration with progress tracking
		await RunMigrationAsync(AnsiConsole.Console, migrator).ConfigureAwait(false);
	}

	/// <summary>
	/// Asks for the migration settings, then validates them and shows the result
	/// </summary>
	/// <param name="console">The console to prompt and write on</param>
	internal static void ValidateConfiguration(IAnsiConsole console)
	{
		console.Write(new Rule("[yellow]Configuration Validation[/]").RuleStyle("yellow").LeftJustified());

		SvnMigrationConfig? config = CollectMigrationConfiguration(console);

		if (config == null)
		{
			console.MarkupLine("[red]Validation cancelled.[/]");
			return;
		}

		ValidateAndReport(console, new SvnToGitMigrator(config));
	}

	/// <summary>
	/// Validates the configuration once, behind a spinner, and shows the result in a panel
	/// </summary>
	/// <param name="console">The console to write to</param>
	/// <param name="migrator">The migrator whose configuration is validated</param>
	/// <returns>The validation errors, empty if the configuration is valid</returns>
	internal static IReadOnlyList<string> ValidateAndReport(IAnsiConsole console, SvnToGitMigrator migrator)
	{
		IReadOnlyList<string> validationErrors = console.Status()
			.Spinner(Spinner.Known.Star)
			.SpinnerStyle(Style.Parse("green"))
			.Start("Validating configuration...", _ => migrator.ValidateConfiguration());

		if (validationErrors.Count == 0)
		{
			console.Write(
				new Panel("[green]✅ Configuration is valid and ready for migration![/]")
					.Border(BoxBorder.Rounded)
					.BorderColor(Color.Green));
		}
		else
		{
			Panel errorPanel = new Panel(
				string.Join("\n", validationErrors.Select(ErrorLine)))
				.Border(BoxBorder.Rounded)
				.BorderColor(Color.Red)
				.Header("[red]❌ Configuration Errors[/]");

			console.Write(errorPanel);
		}

		return validationErrors;
	}

	// Paths, URLs and git output are escaped wherever they reach markup, because Spectre.Console reads any
	// [...] in them as a style tag and throws on an IPv6 URL, a bracketed directory name or git-svn's stderr

	/// <summary>
	/// Builds the markup for one bulleted error line
	/// </summary>
	/// <param name="error">The error text, shown verbatim</param>
	/// <returns>The markup</returns>
	internal static string ErrorLine(string error) => $"[red]• {Markup.Escape(error)}[/]";

	/// <summary>
	/// Builds the markup for the prompt that confirms a migration
	/// </summary>
	/// <param name="config">The migration configuration, whose paths are shown verbatim</param>
	/// <returns>The markup</returns>
	internal static string ConfirmMigrationPrompt(SvnMigrationConfig config) =>
		$"Are you ready to migrate [yellow]{Markup.Escape(config.SvnRepositoryPath)}[/] to [yellow]{Markup.Escape(config.GitRepositoryPath)}[/]?";

	/// <summary>
	/// Builds the markup for the progress task's description, in red once the report carries errors
	/// </summary>
	/// <param name="progress">The progress report, whose phase and step are shown verbatim</param>
	/// <returns>The markup</returns>
	internal static string ProgressDescription(MigrationProgress progress) =>
		$"[{(progress.Errors.Count > 0 ? "red" : "green")}]{Markup.Escape(progress.Phase)}[/]: {Markup.Escape(progress.CurrentStep)}";

	/// <summary>
	/// Builds the markup for the line reporting a successful migration
	/// </summary>
	/// <param name="gitRepositoryPath">The migrated repository's path, shown verbatim</param>
	/// <returns>The markup</returns>
	internal static string SuccessLine(string? gitRepositoryPath) =>
		$"[green]✅ Repository successfully migrated to: {Markup.Escape(gitRepositoryPath ?? string.Empty)}[/]";

	/// <summary>
	/// Runs a migration behind a progress bar, then reports its outcome
	/// </summary>
	/// <param name="console">The console to show progress and the outcome on</param>
	/// <param name="migrator">The migrator to run</param>
	/// <returns>A task that completes when the migration and its report have finished</returns>
	internal static async Task RunMigrationAsync(IAnsiConsole console, SvnToGitMigrator migrator)
	{
		await console.Progress()
			.Columns(
			[
				new TaskDescriptionColumn(),
				new ProgressBarColumn(),
				new PercentageColumn(),
				new RemainingTimeColumn(),
				new SpinnerColumn(),
			])
			.StartAsync(async ctx =>
			{
				ProgressTask task = ctx.AddTask("[green]Migrating repository[/]");
				task.MaxValue = 100;

				MigrationResult result = await migrator.MigrateAsync(TaskProgress(task)).ConfigureAwait(false);
				ReportResult(console, task, result);
			}).ConfigureAwait(false);
	}

	/// <summary>
	/// Returns a progress handler that updates <paramref name="task"/> on the reporting thread, before
	/// <see cref="IProgress{T}.Report"/> returns
	/// </summary>
	/// <remarks>
	/// <see cref="Progress{T}"/> would post each report to the thread pool, as a console app has no
	/// synchronization context, so reports could run out of order, and after <see cref="ReportResult"/>
	/// had written the outcome. The bar never moves back: the library reports an error at 0%, and the
	/// bar should stay where the migration failed.
	/// </remarks>
	/// <param name="task">The migration's progress task</param>
	/// <returns>The progress handler</returns>
	internal static IProgress<MigrationProgress> TaskProgress(ProgressTask task) =>
		new InlineProgress<MigrationProgress>(p =>
		{
			task.Value = Math.Max(task.Value, p.ProgressPercentage);
			task.Description = ProgressDescription(p);
		});

	/// <summary>
	/// Shows the outcome of a migration on the console and in the progress task's description
	/// </summary>
	/// <param name="console">The console to write to</param>
	/// <param name="task">The migration's progress task</param>
	/// <param name="result">The migration result</param>
	internal static void ReportResult(IAnsiConsole console, ProgressTask task, MigrationResult result)
	{
		if (result.Success)
		{
			task.Value = task.MaxValue;
			task.Description = "[green]Migration completed successfully![/]";
			console.MarkupLine(SuccessLine(result.GitRepositoryPath));
		}
		else
		{
			task.Description = "[red]Migration failed[/]";
			console.MarkupLine("[red]❌ Migration failed with the following errors:[/]");
			WriteErrors(console, result.Errors);
		}

		task.StopTask();

		// A warning is something the library chose not to fail the migration over, such as a git gc that left
		// the repository unoptimized, so it is shown whichever way the migration went
		WriteWarnings(console, result.Warnings);
	}

	/// <summary>
	/// Builds the markup for one warning line
	/// </summary>
	/// <param name="warning">The warning text, shown verbatim</param>
	/// <returns>The markup</returns>
	internal static string WarningLine(string warning) => $"[yellow]⚠ {Markup.Escape(warning)}[/]";

	/// <summary>
	/// Writes each warning on its own line
	/// </summary>
	/// <param name="console">The console to write to</param>
	/// <param name="warnings">The warnings, shown verbatim</param>
	internal static void WriteWarnings(IAnsiConsole console, IEnumerable<string> warnings)
	{
		foreach (string warning in warnings)
		{
			console.MarkupLine(WarningLine(warning));
		}
	}

	/// <summary>
	/// Writes each error as a bulleted line
	/// </summary>
	/// <param name="console">The console to write to</param>
	/// <param name="errors">The errors, shown verbatim</param>
	internal static void WriteErrors(IAnsiConsole console, IEnumerable<string> errors)
	{
		foreach (string error in errors)
		{
			console.MarkupLine(ErrorLine(error));
		}
	}

	/// <summary>
	/// Asks for the migration settings
	/// </summary>
	/// <param name="console">The console to prompt on</param>
	/// <returns>The settings, or <see langword="null"/> when input was cancelled or invalid</returns>
	internal static SvnMigrationConfig? CollectMigrationConfiguration(IAnsiConsole console)
	{
		try
		{
			string svnPath = NormalizePathAnswer(console.Ask<string>("[blue]Enter SVN repository URL or local path:[/]"));

			string defaultGitPath = DefaultGitPath(svnPath);

			string gitPath = NormalizePathAnswer(console.Prompt(GitPathPrompt(defaultGitPath)));

			bool useAuthorsFile = console.Confirm("Do you want to use an authors file for user mapping?");
			string? authorsFile = null;
			if (useAuthorsFile)
			{
				authorsFile = NormalizePathAnswer(console.Ask<string>("[blue]Enter authors file path:[/]"));
			}

			// Off by default: git-svn's --preserve-empty-dirs fails the clone once a directory has lost its last file
			bool preserveEmptyDirs = console.Confirm("Preserve empty directories? (git-svn can fail on directories emptied in SVN history)", false);

			// Advanced options
			bool showAdvanced = console.Confirm("Configure advanced options?", false);
			Collection<string> excludeTags = [];
			Collection<string> excludeBranches = [];

			if (showAdvanced)
			{
				string excludeTagsInput = console.Prompt(new TextPrompt<string>("[blue]Tags to exclude (comma-separated, or press Enter for none):[/]").DefaultValue(string.Empty));
				if (!string.IsNullOrWhiteSpace(excludeTagsInput))
				{
					excludeTags = excludeTagsInput.Split(',', StringSplitOptions.RemoveEmptyEntries)
						.Select(t => t.Trim()).ToCollection();
				}

				string excludeBranchesInput = console.Prompt(new TextPrompt<string>("[blue]Branches to exclude (comma-separated, or press Enter for none):[/]").DefaultValue(string.Empty));
				if (!string.IsNullOrWhiteSpace(excludeBranchesInput))
				{
					excludeBranches = excludeBranchesInput.Split(',', StringSplitOptions.RemoveEmptyEntries)
						.Select(b => b.Trim()).ToCollection();
				}
			}

			return new SvnMigrationConfig
			{
				SvnRepositoryPath = svnPath,
				GitRepositoryPath = gitPath,
				AuthorsFile = authorsFile,
				PreserveEmptyDirectories = preserveEmptyDirs,
				ExcludeTags = excludeTags,
				ExcludeBranches = excludeBranches
			};
		}
		catch (OperationCanceledException)
		{
			console.MarkupLine("[red]Configuration input cancelled.[/]");
			return null;
		}
		catch (InvalidOperationException)
		{
			console.MarkupLine("[red]Invalid operation during configuration input.[/]");
			return null;
		}
		catch (ArgumentException)
		{
			console.MarkupLine("[red]Invalid argument provided during configuration.[/]");
			return null;
		}
	}

	/// <summary>
	/// Turns a path typed at a prompt into the path a shell would have passed on. No shell reads the
	/// answer, so this trims whitespace and one pair of matching surrounding quotes (as Explorer's
	/// "Copy as path" adds), expands a leading <c>~</c> to the user's profile directory, and resolves a
	/// local path to a full one. A URL is only trimmed and unquoted.
	/// </summary>
	/// <param name="answer">The text the user typed</param>
	/// <returns>The normalised path, or an empty string when nothing but quotes and whitespace was typed</returns>
	internal static string NormalizePathAnswer(string answer)
	{
		string path = answer.Trim();

		if (path.Length >= 2 && (path[0] is '"' or '\'') && path[^1] == path[0])
		{
			path = path[1..^1].Trim();
		}

		if (path.Length == 0 || path.Contains("://", StringComparison.Ordinal))
		{
			return path;
		}

		if (path == "~" || path.StartsWith("~/", StringComparison.Ordinal) || path.StartsWith("~\\", StringComparison.Ordinal))
		{
			path = Path.Join(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), path[1..].TrimStart('/', '\\'));
		}

		return Path.GetFullPath(path);
	}

	/// <summary>
	/// Builds the prompt for the Git repository path, offering <paramref name="defaultGitPath"/> as the default
	/// </summary>
	/// <param name="defaultGitPath">The proposed path, shown verbatim and returned unescaped when the user presses Enter</param>
	/// <returns>The prompt</returns>
	internal static TextPrompt<string> GitPathPrompt(string defaultGitPath) =>
		// Spectre renders a default value as markup, and the proposed path comes from what the user typed
		new TextPrompt<string>("[blue]Enter Git repository path:[/]")
			.DefaultValue(defaultGitPath)
			.WithConverter(Markup.Escape);

	/// <summary>
	/// Proposes a Git repository path named after the last segment of the SVN URL or path, with a
	/// <c>-git</c> suffix: beside the source for a local path, and in the current directory for a URL
	/// </summary>
	/// <param name="svnPath">The SVN repository URL or local path</param>
	/// <returns>The default Git repository path</returns>
	internal static string DefaultGitPath(string svnPath)
	{
		string localPath = svnPath;

		if (svnPath.Contains("://", StringComparison.Ordinal) && Uri.TryCreate(svnPath, UriKind.Absolute, out Uri? uri))
		{
			if (!uri.IsFile)
			{
				string lastSegment = Uri.UnescapeDataString(uri.Segments[^1].Trim('/'));
				return Path.Combine(".", (string.IsNullOrEmpty(lastSegment) ? uri.Host : lastSegment) + "-git");
			}

			localPath = uri.LocalPath;
		}

		// Resolve first, so "." and ".." name the directory they refer to rather than becoming ".-git" and "..-git"
		localPath = Path.TrimEndingDirectorySeparator(Path.GetFullPath(localPath));
		return Path.Combine(Path.GetDirectoryName(localPath) ?? ".", Path.GetFileName(localPath) + "-git");
	}

	private static void ShowHelp()
	{
		AnsiConsole.Write(new Rule("[cyan]Help & Information[/]").RuleStyle("cyan").LeftJustified());

		Panel helpPanel = new Panel(
			new Markup("""
			[bold]SVN to Git Migration Tool[/]

			This tool migrates SVN repositories to Git repositories while preserving commit history,
			branches, and tags using git-svn.

			[bold yellow]Prerequisites:[/]
			• Git must be installed with SVN support (git-svn)
			• Access to the SVN repository you want to migrate
			• Sufficient disk space for the migration

			[bold yellow]Features:[/]
			• Preserves complete commit history
			• Migrates branches and tags
			• Supports user mapping via authors file
			• Real-time progress tracking
			• Configuration validation

			[bold yellow]Authors File Format:[/]
			If you want to map SVN usernames to Git author information, create a text file with one line per user:
			[grey]svnuser = Full Name <email@example.com>[/]
			Add a [grey](no author) = Full Name <email@example.com>[/] line if any revision has no author,
			as is common after cvs2svn or svnsync. Save the file as UTF-8 without a byte order mark.

			[bold yellow]Migration Process:[/]
			1. Validate configuration and prerequisites
			2. Clone SVN repository using git-svn
			3. Convert remote references to local branches
			4. Clean up and optimize the Git repository

			[bold red]Important Notes:[/]
			• Large repositories may take significant time to migrate
			• Ensure you have backups before starting migration
			• The tool requires git-svn to be available in your PATH
			"""))
			.Border(BoxBorder.Rounded)
			.BorderColor(Color.Cyan1)
			.Header("[cyan]📖 Documentation[/]");

		AnsiConsole.Write(helpPanel);
	}
}

/// <summary>
/// An <see cref="IProgress{T}"/> that runs its handler on the reporting thread
/// </summary>
/// <typeparam name="T">The type of progress value</typeparam>
/// <param name="report">The handler</param>
internal sealed class InlineProgress<T>(Action<T> report) : IProgress<T>
{
	public void Report(T value) => report(value);
}
