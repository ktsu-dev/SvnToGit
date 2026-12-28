// Copyright (c) 2023-2026 ktsu-dev contributors

namespace ktsu.SvnToGit.Test;

using ktsu.SvnToGit.Core;

/// <summary>
/// Tests that <see cref="SvnToGitMigrator.MigrateAsync"/> reports the outcome of the git commands it runs,
/// using a stubbed command runner so no real git or SVN repository is needed.
/// </summary>
[TestClass]
public class SvnToGitMigratorTests
{
	private static readonly string[] ExpectedLocalBranches = ["master", "feature", "trunk-fixes", "fix-git-svn-import"];

	private static readonly string[] ExpectedTags = ["1.0", "2.0"];

	private static readonly string[] ExpectedSanitizedNameWarnings =
	[
		"Cleanup: SVN branch my feature was migrated as my-feature, because Git does not allow that name",
		"Cleanup: SVN tag release 2 was migrated as tag release-2, because Git does not allow that name",
	];

	public TestContext TestContext { get; set; } = null!;

	[TestMethod]
	public async Task MigrateAsync_CloneFails_ReturnsFailureWithTheCloneError()
	{
		string directory = CreateTempDirectory();

		try
		{
			SvnToGitMigrator migrator = new(CreateConfig(directory), StubRunner(failWhen: IsGitSvnClone));

			MigrationResult result = await migrator.MigrateAsync(cancellationToken: TestContext.CancellationToken).ConfigureAwait(false);

			Assert.IsFalse(result.Success);
			Assert.IsNull(result.GitRepositoryPath);
			Assert.HasCount(1, result.Errors);
			Assert.Contains("Cloning", result.Errors[0]);
			Assert.Contains("authentication failed", result.Errors[0]);
		}
		finally
		{
			Directory.Delete(directory, recursive: true);
		}
	}

	private const string GitSvnCloneFailureStderr =
		"hint: Using 'master' as the name for the initial branch. This default branch name\n" +
		"hint: is subject to change. To configure the initial branch name to use in all\n" +
		"hint:\n" +
		"hint: \tgit config --global init.defaultBranch <name>\n" +
		"Found possible branch point: file:///srv/svn/trunk => file:///srv/svn/branches/feature, 2\n" +
		"Found branch parent: (refs/remotes/origin/feature) 36a447e0c2b1\n" +
		"Following parent with do_switch\n" +
		"Successfully followed parent\n" +
		"r3 = 1b2c3d4e5f (refs/remotes/origin/feature)\n" +
		"error: Untracked working tree file 'a.txt' would be overwritten by merge.\n" +
		"read-tree -m -u -v HEAD HEAD: command returned error: 128\n";

	[TestMethod]
	public async Task MigrateAsync_CloneFailsWithGitSvnChatter_ReportsOnlyTheErrorLines()
	{
		string directory = CreateTempDirectory();

		try
		{
			List<MigrationProgress> reports = [];
			SvnToGitMigrator migrator = new(CreateConfig(directory), (_, arguments, _) =>
			{
				string[] args = [.. arguments];
				return Task.FromResult(IsGitSvnClone(args)
					? new ProcessResult(1, string.Empty, GitSvnCloneFailureStderr)
					: new ProcessResult(0, string.Empty, string.Empty));
			});

			MigrationResult result = await migrator.MigrateAsync(new SynchronousProgress(reports.Add), TestContext.CancellationToken).ConfigureAwait(false);

			Assert.IsFalse(result.Success);
			Assert.HasCount(1, result.Errors);
			Assert.Contains("Cloning failed", result.Errors[0]);
			Assert.Contains("error: Untracked working tree file 'a.txt' would be overwritten by merge.", result.Errors[0]);
			Assert.Contains("read-tree -m -u -v HEAD HEAD: command returned error: 128", result.Errors[0]);
			Assert.DoesNotContain("hint:", result.Errors[0]);
			Assert.DoesNotContain("Successfully followed parent", result.Errors[0]);
			Assert.DoesNotContain("Found possible branch point", result.Errors[0]);

			MigrationProgress error = reports.Single(r => r.Phase == "Error");
			Assert.DoesNotContain("\n", error.CurrentStep);
			Assert.Contains("error: Untracked working tree file 'a.txt'", error.CurrentStep);
			Assert.AreEqual(GitSvnCloneFailureStderr, error.Errors[0], "The progress report keeps the full stderr for diagnostics");
		}
		finally
		{
			Directory.Delete(directory, recursive: true);
		}
	}

	[TestMethod]
	public void SummarizeGitError_WithoutAnErrorLine_KeepsTheLastLinesWithoutChatter()
	{
		string stderr = "hint: one\nline 1\nline 2\nSuccessfully followed parent\nline 3\nline 4\nline 5\nline 6\n";

		string summary = SvnToGitMigrator.SummarizeGitError(stderr);

		Assert.AreEqual("line 2\nline 3\nline 4\nline 5\nline 6", summary);
	}

	[TestMethod]
	public void SummarizeGitError_FatalLine_StartsTheSummary()
	{
		string summary = SvnToGitMigrator.SummarizeGitError("Initialized empty Git repository in /x/.git/\r\nfatal: unable to access 'https://svn/': Could not resolve host\r\n");

		Assert.AreEqual("fatal: unable to access 'https://svn/': Could not resolve host", summary);
	}

	[TestMethod]
	public void SummarizeGitError_OnlyChatter_ReturnsTheWholeStderr()
	{
		Assert.AreEqual("hint: nothing else", SvnToGitMigrator.SummarizeGitError("hint: nothing else\n"));
	}

	[TestMethod]
	public async Task MigrateAsync_CloneFails_DoesNotRunLaterPhasesOrReportCompletion()
	{
		string directory = CreateTempDirectory();

		try
		{
			List<string> commands = [];
			List<MigrationProgress> reports = [];
			SvnToGitMigrator migrator = new(CreateConfig(directory), StubRunner(failWhen: IsGitSvnClone, commands));

			await migrator.MigrateAsync(new SynchronousProgress(reports.Add), TestContext.CancellationToken).ConfigureAwait(false);

			Assert.IsFalse(commands.Any(c => c.Contains(" gc ", StringComparison.Ordinal)), string.Join(Environment.NewLine, commands));
			Assert.IsFalse(reports.Any(r => r.Phase == "Complete"));
		}
		finally
		{
			Directory.Delete(directory, recursive: true);
		}
	}

	[TestMethod]
	public async Task MigrateAsync_CloneImportsNoCommits_ReturnsCloningFailureWithoutRunningLaterPhases()
	{
		string directory = CreateTempDirectory();

		try
		{
			List<string> commands = [];
			List<MigrationProgress> reports = [];
			SvnToGitMigrator migrator = new(CreateConfig(directory), StubRunner(failWhen: args => args.Contains("rev-parse") && args.Contains("HEAD"), commands));

			MigrationResult result = await migrator.MigrateAsync(new SynchronousProgress(reports.Add), TestContext.CancellationToken).ConfigureAwait(false);

			Assert.IsFalse(result.Success);
			Assert.IsNull(result.GitRepositoryPath);
			Assert.HasCount(1, result.Errors);
			Assert.AreEqual($"Cloning failed: {SvnToGitMigrator.NoCommitsImportedError}", result.Errors[0]);
			Assert.IsFalse(commands.Any(c => c.Contains(" refs/remotes/origin/ ", StringComparison.Ordinal) || c.Contains(" gc ", StringComparison.Ordinal)), string.Join(Environment.NewLine, commands));
			Assert.IsFalse(reports.Any(r => r.Phase == "Complete"));
		}
		finally
		{
			Directory.Delete(directory, recursive: true);
		}
	}

	[TestMethod]
	public async Task MigrateAsync_BranchCreationFails_ReturnsFailureNamingTheBranch()
	{
		string directory = CreateTempDirectory();

		try
		{
			SvnToGitMigrator migrator = new(CreateConfig(directory), StubRunner(failWhen: args => args.Contains("branch") && !args.Contains("-r")));

			MigrationResult result = await migrator.MigrateAsync(cancellationToken: TestContext.CancellationToken).ConfigureAwait(false);

			Assert.IsFalse(result.Success);
			Assert.HasCount(1, result.Errors);
			Assert.Contains("Cleanup", result.Errors[0]);
			Assert.Contains("feature", result.Errors[0]);
		}
		finally
		{
			Directory.Delete(directory, recursive: true);
		}
	}

	[TestMethod]
	public async Task MigrateAsync_GarbageCollectionFails_SucceedsWithAWarning()
	{
		string directory = CreateTempDirectory();

		try
		{
			SvnToGitMigrator migrator = new(CreateConfig(directory), StubRunner(failWhen: args => args.Contains("gc")));

			MigrationResult result = await migrator.MigrateAsync(cancellationToken: TestContext.CancellationToken).ConfigureAwait(false);

			Assert.IsTrue(result.Success);
			Assert.IsEmpty(result.Errors);
			Assert.HasCount(1, result.Warnings);
			Assert.Contains("git gc", result.Warnings[0]);
		}
		finally
		{
			Directory.Delete(directory, recursive: true);
		}
	}

	[TestMethod]
	public void ValidateConfiguration_CalledTwice_StartsGitSvnOnce()
	{
		string directory = CreateTempDirectory();

		try
		{
			List<string> commands = [];
			SvnToGitMigrator migrator = new(CreateConfig(directory), StubRunner(failWhen: _ => false, commands));

			Assert.IsEmpty(migrator.ValidateConfiguration());
			Assert.IsEmpty(migrator.ValidateConfiguration());

			Assert.ContainsSingle(IsGitSvnVersion, commands, string.Join(Environment.NewLine, commands));
		}
		finally
		{
			Directory.Delete(directory, recursive: true);
		}
	}

	[TestMethod]
	public void ValidateConfiguration_GitSvnMissing_IsReportedOnEveryCallFromOneCheck()
	{
		string directory = CreateTempDirectory();

		try
		{
			List<string> commands = [];
			SvnToGitMigrator migrator = new(CreateConfig(directory), StubRunner(failWhen: args => args is ["svn", "--version"], commands));

			Assert.Contains("git-svn is not available. Please install Git with SVN support", migrator.ValidateConfiguration());
			Assert.Contains("git-svn is not available. Please install Git with SVN support", migrator.ValidateConfiguration());

			Assert.ContainsSingle(IsGitSvnVersion, commands, string.Join(Environment.NewLine, commands));
		}
		finally
		{
			Directory.Delete(directory, recursive: true);
		}
	}

	[TestMethod]
	public async Task MigrateAsync_AfterValidateConfiguration_StartsGitSvnOnce()
	{
		string directory = CreateTempDirectory();

		try
		{
			List<string> commands = [];
			SvnToGitMigrator migrator = new(CreateConfig(directory), StubRunner(failWhen: _ => false, commands));

			Assert.IsEmpty(migrator.ValidateConfiguration());
			MigrationResult result = await migrator.MigrateAsync(cancellationToken: TestContext.CancellationToken).ConfigureAwait(false);

			Assert.IsTrue(result.Success, string.Join(Environment.NewLine, result.Errors));
			Assert.ContainsSingle(IsGitSvnVersion, commands, string.Join(Environment.NewLine, commands));
		}
		finally
		{
			Directory.Delete(directory, recursive: true);
		}
	}

	[TestMethod]
	public void ValidateConfiguration_GitPathIsAnExistingFile_ReportsAnError()
	{
		string directory = CreateTempDirectory();

		try
		{
			string file = Path.Combine(directory, "existing.txt");
			File.WriteAllText(file, string.Empty);
			SvnToGitMigrator migrator = new(CreateConfig(directory) with { GitRepositoryPath = file }, StubRunner(failWhen: _ => false));

			IReadOnlyList<string> errors = migrator.ValidateConfiguration();

			Assert.HasCount(1, errors);
			Assert.Contains("existing file", errors[0]);
		}
		finally
		{
			Directory.Delete(directory, recursive: true);
		}
	}

	[TestMethod]
	[DataRow("notes.txt", DisplayName = "a folder holding a file")]
	[DataRow(".git", DisplayName = "a folder holding only .git")]
	public async Task MigrateAsync_GitPathIsANonEmptyDirectory_ReportsAnErrorWithoutRunningGit(string entry)
	{
		string directory = CreateTempDirectory();

		try
		{
			string gitPath = Path.Combine(directory, "existing");
			Directory.CreateDirectory(gitPath);
			if (entry == ".git")
			{
				Directory.CreateDirectory(Path.Combine(gitPath, entry));
			}
			else
			{
				await File.WriteAllTextAsync(Path.Combine(gitPath, entry), "precious", TestContext.CancellationToken).ConfigureAwait(false);
			}

			List<string> commands = [];
			SvnToGitMigrator migrator = new(CreateConfig(directory) with { GitRepositoryPath = gitPath }, StubRunner(failWhen: _ => false, commands));

			MigrationResult result = await migrator.MigrateAsync(cancellationToken: TestContext.CancellationToken).ConfigureAwait(false);

			Assert.IsFalse(result.Success);
			Assert.HasCount(1, result.Errors);
			Assert.AreEqual($"Git repository path must not exist or must be an empty directory: {gitPath}", result.Errors[0]);
			Assert.IsFalse(commands.Any(command => !command.StartsWith("git svn --version", StringComparison.Ordinal)), string.Join(Environment.NewLine, commands));
			CollectionAssert.AreEquivalent(new[] { Path.Combine(gitPath, entry) }, Directory.GetFileSystemEntries(gitPath));
		}
		finally
		{
			Directory.Delete(directory, recursive: true);
		}
	}

	[TestMethod]
	[DataRow("~", DisplayName = "~")]
	[DataRow("~/code/repo-git", DisplayName = "~/")]
	[DataRow("~\\code\\repo-git", DisplayName = "~\\")]
	public void ValidateConfiguration_GitPathStartsWithTilde_ReportsAnError(string gitPath)
	{
		string directory = CreateTempDirectory();

		try
		{
			SvnToGitMigrator migrator = new(CreateConfig(directory) with { GitRepositoryPath = gitPath }, StubRunner(failWhen: _ => false));

			IReadOnlyList<string> errors = migrator.ValidateConfiguration();

			Assert.HasCount(1, errors);
			Assert.AreEqual($"Git repository path starts with ~, which is not expanded to the home directory: {gitPath}", errors[0]);
		}
		finally
		{
			Directory.Delete(directory, recursive: true);
		}
	}

	[TestMethod]
	public void ValidateConfiguration_GitPathNamedLikeATilde_IsAccepted()
	{
		string directory = CreateTempDirectory();

		try
		{
			SvnToGitMigrator migrator = new(CreateConfig(directory) with { GitRepositoryPath = Path.Combine(directory, "~backup") }, StubRunner(failWhen: _ => false));

			Assert.IsEmpty(migrator.ValidateConfiguration());
		}
		finally
		{
			Directory.Delete(directory, recursive: true);
		}
	}

	[TestMethod]
	public void ValidateConfiguration_GitPathIsAnEmptyDirectory_IsAccepted()
	{
		string directory = CreateTempDirectory();

		try
		{
			string gitPath = Path.Combine(directory, "empty");
			Directory.CreateDirectory(gitPath);
			SvnToGitMigrator migrator = new(CreateConfig(directory) with { GitRepositoryPath = gitPath }, StubRunner(failWhen: _ => false));

			Assert.IsEmpty(migrator.ValidateConfiguration());
		}
		finally
		{
			Directory.Delete(directory, recursive: true);
		}
	}

	[TestMethod]
	public void ValidateConfiguration_GitPathDoesNotExist_IsAccepted()
	{
		string directory = CreateTempDirectory();

		try
		{
			SvnToGitMigrator migrator = new(CreateConfig(directory) with { GitRepositoryPath = Path.Combine(directory, "missing", "git") }, StubRunner(failWhen: _ => false));

			Assert.IsEmpty(migrator.ValidateConfiguration());
		}
		finally
		{
			Directory.Delete(directory, recursive: true);
		}
	}

	[TestMethod]
	public async Task MigrateAsync_GitPathCannotBeCreated_ReturnsInitializationFailureWithoutCloning()
	{
		string directory = CreateTempDirectory();

		try
		{
			// A file part-way up the path passes validation but makes the directory impossible to create
			string file = Path.Combine(directory, "existing.txt");
			await File.WriteAllTextAsync(file, string.Empty, TestContext.CancellationToken).ConfigureAwait(false);
			List<string> commands = [];
			SvnToGitMigrator migrator = new(CreateConfig(directory) with { GitRepositoryPath = Path.Combine(file, "git") }, StubRunner(failWhen: _ => false, commands));

			MigrationResult result = await migrator.MigrateAsync(cancellationToken: TestContext.CancellationToken).ConfigureAwait(false);

			Assert.IsFalse(result.Success);
			Assert.HasCount(1, result.Errors);
			Assert.StartsWith("Initialization failed", result.Errors[0]);
			Assert.IsFalse(commands.Any(command => command.Contains("svn clone", StringComparison.Ordinal)));
		}
		finally
		{
			Directory.Delete(directory, recursive: true);
		}
	}

	[TestMethod]
	public async Task MigrateAsync_AllCommandsSucceed_ReturnsSuccess()
	{
		string directory = CreateTempDirectory();

		try
		{
			SvnToGitMigrator migrator = new(CreateConfig(directory), StubRunner(failWhen: _ => false));

			MigrationResult result = await migrator.MigrateAsync(cancellationToken: TestContext.CancellationToken).ConfigureAwait(false);

			Assert.IsTrue(result.Success);
			Assert.IsEmpty(result.Errors);
			Assert.IsEmpty(result.Warnings);
		}
		finally
		{
			Directory.Delete(directory, recursive: true);
		}
	}

	[TestMethod]
	public async Task MigrateAsync_WithExclusions_PassesIgnoreRefsToTheClone()
	{
		string directory = CreateTempDirectory();

		try
		{
			List<string> commands = [];
			SvnMigrationConfig config = CreateConfig(directory) with
			{
				ExcludeBranches = ["experimental"],
				ExcludeTags = ["v1.0"],
			};
			SvnToGitMigrator migrator = new(config, StubRunner(failWhen: _ => false, commands));

			await migrator.MigrateAsync(cancellationToken: TestContext.CancellationToken).ConfigureAwait(false);

			string clone = commands.Single(c => c.Contains(" svn clone ", StringComparison.Ordinal));
			Assert.Contains(@"--ignore-refs=^refs/remotes/origin/(?:experimental|tags/v1\.0)$", clone);
		}
		finally
		{
			Directory.Delete(directory, recursive: true);
		}
	}

	[TestMethod]
	public async Task MigrateAsync_RunsTheCloneInTheNewRepositoryWithTheSvnOptionsItDependsOnSet()
	{
		string directory = CreateTempDirectory();

		try
		{
			List<string> commands = [];
			SvnMigrationConfig config = CreateConfig(directory);
			SvnToGitMigrator migrator = new(config, StubRunner(failWhen: _ => false, commands));

			await migrator.MigrateAsync(cancellationToken: TestContext.CancellationToken).ConfigureAwait(false);

			// Config in the caller's directory, or global svn.prefix, svn.noCheckout or svn.authorsfile, must not apply
			string clone = commands.Single(c => c.Contains(" svn clone ", StringComparison.Ordinal));
			string gitRepositoryPath = Path.GetFullPath(config.GitRepositoryPath);
			Assert.StartsWith($"git -C {gitRepositoryPath} -c svn.noCheckout=false -c svn.authorsFile= -c svn.authorsProg= svn clone ", clone);
			Assert.Contains(" --prefix=origin/ ", clone);
		}
		finally
		{
			Directory.Delete(directory, recursive: true);
		}
	}

	[TestMethod]
	public async Task MigrateAsync_RelativeAuthorsFile_PassesItsFullPathToTheClone()
	{
		string directory = CreateTempDirectory();

		try
		{
			// The clone runs from the new repository's directory, so a path relative to the caller's must be resolved first
			string authorsFile = Path.Combine(directory, "authors.txt");
			await File.WriteAllTextAsync(authorsFile, "user = User <user@example.com>", TestContext.CancellationToken).ConfigureAwait(false);
			List<string> commands = [];
			SvnToGitMigrator migrator = new(CreateConfig(directory) with { AuthorsFile = Path.GetRelativePath(Environment.CurrentDirectory, authorsFile) }, StubRunner(failWhen: _ => false, commands));

			await migrator.MigrateAsync(cancellationToken: TestContext.CancellationToken).ConfigureAwait(false);

			string clone = commands.Single(c => c.Contains(" svn clone ", StringComparison.Ordinal));
			Assert.Contains($" --authors-file={Path.GetFullPath(authorsFile)} ", clone);
		}
		finally
		{
			Directory.Delete(directory, recursive: true);
		}
	}

	[TestMethod]
	[DataRow(typeof(InvalidOperationException), "Failed to execute git command: git went away")]
	[DataRow(typeof(System.ComponentModel.Win32Exception), "Git executable not found: git went away")]
	[DataRow(typeof(FileNotFoundException), "Git executable not found: git went away")]
	public async Task MigrateAsync_CloneThrows_ReportsAnErrorAndFailsTheCloningPhase(Type exceptionType, string expectedStep)
	{
		string directory = CreateTempDirectory();

		try
		{
			List<MigrationProgress> reports = [];
			Func<string, IEnumerable<string>, CancellationToken, Task<ProcessResult>> succeed = StubRunner(failWhen: _ => false);
			SvnToGitMigrator migrator = new(CreateConfig(directory), (fileName, arguments, cancellationToken) =>
			{
				string[] args = [.. arguments];
				return IsGitSvnClone(args)
					? throw (Exception)Activator.CreateInstance(exceptionType, "git went away")!
					: succeed(fileName, args, cancellationToken);
			});

			MigrationResult result = await migrator.MigrateAsync(new SynchronousProgress(reports.Add), TestContext.CancellationToken).ConfigureAwait(false);

			Assert.IsFalse(result.Success);
			Assert.HasCount(1, result.Errors);
			Assert.StartsWith("Cloning failed", result.Errors[0]);
			Assert.Contains("git went away", result.Errors[0]);
			MigrationProgress error = reports.Single(report => report.Phase == "Error");
			Assert.AreEqual(expectedStep, error.CurrentStep);
		}
		finally
		{
			Directory.Delete(directory, recursive: true);
		}
	}

	[TestMethod]
	public async Task MigrateAsync_WithoutExclusions_DoesNotPassIgnoreRefs()
	{
		string directory = CreateTempDirectory();

		try
		{
			List<string> commands = [];
			SvnToGitMigrator migrator = new(CreateConfig(directory), StubRunner(failWhen: _ => false, commands));

			await migrator.MigrateAsync(cancellationToken: TestContext.CancellationToken).ConfigureAwait(false);

			Assert.IsFalse(commands.Any(c => c.Contains("--ignore-refs", StringComparison.Ordinal)), string.Join(Environment.NewLine, commands));
		}
		finally
		{
			Directory.Delete(directory, recursive: true);
		}
	}

	[TestMethod]
	public async Task MigrateAsync_WithExclusions_DoesNotCreateBranchesForExcludedRefs()
	{
		string directory = CreateTempDirectory();

		try
		{
			List<string> commands = [];
			SvnMigrationConfig config = CreateConfig(directory) with
			{
				ExcludeBranches = ["experimental"],
				ExcludeTags = ["v1.0"],
			};
			string remotes = "origin/trunk\norigin/feature\norigin/experimental\norigin/tags/v1.0\norigin/tags/v2.0\n";
			SvnToGitMigrator migrator = new(config, StubRunner(failWhen: _ => false, commands, remotes));

			MigrationResult result = await migrator.MigrateAsync(cancellationToken: TestContext.CancellationToken).ConfigureAwait(false);

			Assert.IsTrue(result.Success);
			string[] created = [.. commands.Where(c => c.Contains(" branch ", StringComparison.Ordinal) || c.Contains(" tag ", StringComparison.Ordinal))];
			string log = string.Join(Environment.NewLine, commands);
			Assert.HasCount(2, created, log);
			Assert.IsTrue(created.Any(c => c.Contains(" branch feature origin/feature ", StringComparison.Ordinal)), log);
			Assert.IsTrue(created.Any(c => c.Contains(" tag v2.0 origin/tags/v2.0 ", StringComparison.Ordinal)), log);
		}
		finally
		{
			Directory.Delete(directory, recursive: true);
		}
	}

	[TestMethod]
	[DataRow("color.ui")]
	[DataRow("column.ui")]
	public async Task MigrateAsync_UserForcesBranchListingFormatting_StillCreatesEveryBranchAndTag(string setting)
	{
		string directory = CreateTempDirectory();

		try
		{
			SvnMigrationConfig config = CreateConfig(directory);
			await CreateGitSvnCloneAsync(config.GitRepositoryPath).ConfigureAwait(false);
			await GitAsync(config.GitRepositoryPath, "config", setting, "always").ConfigureAwait(false);
			SvnToGitMigrator migrator = new(config, RealGitRunnerWithStubbedSvn(StageClone(config.GitRepositoryPath)));

			MigrationResult result = await migrator.MigrateAsync(cancellationToken: TestContext.CancellationToken).ConfigureAwait(false);

			Assert.IsTrue(result.Success, string.Join(Environment.NewLine, result.Errors));
			string localBranches = await GitAsync(config.GitRepositoryPath, "for-each-ref", "--format=%(refname:short)", "refs/heads").ConfigureAwait(false);
			CollectionAssert.AreEquivalent(ExpectedLocalBranches, localBranches.Split('\n'));
			string tags = await GitAsync(config.GitRepositoryPath, "for-each-ref", "--format=%(refname:short)", "refs/tags").ConfigureAwait(false);
			CollectionAssert.AreEquivalent(ExpectedTags, tags.Split('\n'));
		}
		finally
		{
			DeleteDirectory(directory);
		}
	}

	[TestMethod]
	public async Task MigrateAsync_CreatesLocalBranchesWithoutMovingHeadOffTrunk()
	{
		string directory = CreateTempDirectory();

		try
		{
			SvnMigrationConfig config = CreateConfig(directory);
			await CreateGitSvnCloneAsync(config.GitRepositoryPath).ConfigureAwait(false);
			SvnToGitMigrator migrator = new(config, RealGitRunnerWithStubbedSvn(StageClone(config.GitRepositoryPath)));

			MigrationResult result = await migrator.MigrateAsync(cancellationToken: TestContext.CancellationToken).ConfigureAwait(false);

			Assert.IsTrue(result.Success, string.Join(Environment.NewLine, result.Errors));
			Assert.AreEqual("refs/heads/master", await GitAsync(config.GitRepositoryPath, "symbolic-ref", "HEAD").ConfigureAwait(false));
			string localBranches = await GitAsync(config.GitRepositoryPath, "branch", "--format=%(refname:short)").ConfigureAwait(false);
			CollectionAssert.AreEquivalent(ExpectedLocalBranches, localBranches.Split('\n'));
		}
		finally
		{
			DeleteDirectory(directory);
		}
	}

	[TestMethod]
	public async Task MigrateAsync_TurnsSvnTagsIntoGitTagsRatherThanBranches()
	{
		string directory = CreateTempDirectory();

		try
		{
			SvnMigrationConfig config = CreateConfig(directory);
			await CreateGitSvnCloneAsync(config.GitRepositoryPath).ConfigureAwait(false);
			SvnToGitMigrator migrator = new(config, RealGitRunnerWithStubbedSvn(StageClone(config.GitRepositoryPath)));

			MigrationResult result = await migrator.MigrateAsync(cancellationToken: TestContext.CancellationToken).ConfigureAwait(false);

			Assert.IsTrue(result.Success, string.Join(Environment.NewLine, result.Errors));
			string tags = await GitAsync(config.GitRepositoryPath, "tag", "--list").ConfigureAwait(false);
			CollectionAssert.AreEquivalent(ExpectedTags, tags.Split('\n'));

			// 1.0 was a plain copy, so its tag commit changes nothing and the tag names the copied trunk revision
			Assert.AreEqual(
				await GitAsync(config.GitRepositoryPath, "rev-parse", "master").ConfigureAwait(false),
				await GitAsync(config.GitRepositoryPath, "rev-parse", "1.0^{commit}").ConfigureAwait(false));

			// 2.0 changed a file in the tag, so the tag keeps that commit
			Assert.AreEqual(
				await GitAsync(config.GitRepositoryPath, "rev-parse", "refs/remotes/origin/tags/2.0").ConfigureAwait(false),
				await GitAsync(config.GitRepositoryPath, "rev-parse", "2.0^{commit}").ConfigureAwait(false));
		}
		finally
		{
			DeleteDirectory(directory);
		}
	}

	[TestMethod]
	public async Task MigrateAsync_SvnTagDeletedAndRecreated_TagsTheRevisionItWasCopiedFrom()
	{
		string directory = CreateTempDirectory();

		try
		{
			SvnMigrationConfig config = CreateConfig(directory);
			await CreateGitSvnCloneAsync(config.GitRepositoryPath).ConfigureAwait(false);

			// git-svn records a tag that was deleted and copied again as a merge: its first parent is the
			// deleted tag's commit, and its second the revision it was copied from, whose tree it shares
			string trunk = await GitAsync(config.GitRepositoryPath, "rev-parse", "HEAD").ConfigureAwait(false);
			string deletedTag = await CommitTreeAsync(config.GitRepositoryPath, trunk, "Create tag 3.0").ConfigureAwait(false);
			string copySource = await GitAsync(config.GitRepositoryPath, "-c", "user.name=test", "-c", "user.email=test@example.com", "commit-tree", "refs/remotes/origin/tags/2.0^{tree}", "-p", trunk, "-m", "Change trunk").ConfigureAwait(false);
			string recreatedTag = await GitAsync(config.GitRepositoryPath, "-c", "user.name=test", "-c", "user.email=test@example.com", "commit-tree", $"{copySource}^{{tree}}", "-p", deletedTag, "-p", copySource, "-m", "Create tag 3.0 again").ConfigureAwait(false);
			await GitAsync(config.GitRepositoryPath, "update-ref", "refs/remotes/origin/tags/3.0", recreatedTag).ConfigureAwait(false);

			SvnToGitMigrator migrator = new(config, RealGitRunnerWithStubbedSvn(StageClone(config.GitRepositoryPath)));

			MigrationResult result = await migrator.MigrateAsync(cancellationToken: TestContext.CancellationToken).ConfigureAwait(false);

			Assert.IsTrue(result.Success, string.Join(Environment.NewLine, result.Errors));
			Assert.AreEqual(copySource, await GitAsync(config.GitRepositoryPath, "rev-parse", "3.0^{commit}").ConfigureAwait(false));

			// The plain copy and the copy with a change of its own are tagged as before
			Assert.AreEqual(trunk, await GitAsync(config.GitRepositoryPath, "rev-parse", "1.0^{commit}").ConfigureAwait(false));
			Assert.AreEqual(
				await GitAsync(config.GitRepositoryPath, "rev-parse", "refs/remotes/origin/tags/2.0").ConfigureAwait(false),
				await GitAsync(config.GitRepositoryPath, "rev-parse", "2.0^{commit}").ConfigureAwait(false));
		}
		finally
		{
			DeleteDirectory(directory);
		}
	}

	[TestMethod]
	public async Task MigrateAsync_SvnTagNamedLikeABranch_MigratesTheTagUnderAnotherNameWithAWarning()
	{
		string directory = CreateTempDirectory();

		try
		{
			SvnMigrationConfig config = CreateConfig(directory);
			await CreateGitSvnCloneAsync(config.GitRepositoryPath).ConfigureAwait(false);

			// tags/feature shares its name with an SVN branch, and tags/master with the trunk branch git-svn made.
			// tags/svn-feature already takes the first free name, so the renamed tag has to skip it.
			string trunk = await GitAsync(config.GitRepositoryPath, "rev-parse", "HEAD").ConfigureAwait(false);
			foreach (string tag in new[] { "feature", "master", "svn-feature" })
			{
				string commit = await CommitTreeAsync(config.GitRepositoryPath, trunk, $"Create tag {tag}").ConfigureAwait(false);
				await GitAsync(config.GitRepositoryPath, "update-ref", $"refs/remotes/origin/tags/{tag}", commit).ConfigureAwait(false);
			}

			SvnToGitMigrator migrator = new(config, RealGitRunnerWithStubbedSvn(StageClone(config.GitRepositoryPath)));

			MigrationResult result = await migrator.MigrateAsync(cancellationToken: TestContext.CancellationToken).ConfigureAwait(false);

			Assert.IsTrue(result.Success, string.Join(Environment.NewLine, result.Errors));
			string tags = await GitAsync(config.GitRepositoryPath, "tag", "--list").ConfigureAwait(false);
			CollectionAssert.AreEquivalent(ExpectedTagsWithRenames, tags.Split('\n'));
			string branches = await GitAsync(config.GitRepositoryPath, "for-each-ref", "--format=%(refname:short)", "refs/heads").ConfigureAwait(false);
			CollectionAssert.IsSubsetOf(BranchesSharingATagName, branches.Split('\n'));

			// svn-feature is the SVN tag of that name; the tag renamed from feature takes the next free name
			Assert.Contains("Cleanup: SVN tag feature was migrated as tag svn-feature-2, because a branch named feature already exists", result.Warnings);
			Assert.Contains("Cleanup: SVN tag master was migrated as tag svn-master, because a branch named master already exists", result.Warnings);
			Assert.HasCount(2, result.Warnings, string.Join(Environment.NewLine, result.Warnings));
		}
		finally
		{
			DeleteDirectory(directory);
		}
	}

	[TestMethod]
	public async Task MigrateAsync_SvnTagsDifferingOnlyByCase_MigratesTheSecondUnderAnotherNameWithAWarning()
	{
		string directory = CreateTempDirectory();

		try
		{
			SvnMigrationConfig config = CreateConfig(directory);
			await CreateGitSvnCloneAsync(config.GitRepositoryPath).ConfigureAwait(false);

			// On NTFS and APFS refs/tags/V1.0 is the same file as refs/tags/v1.0, so both can't be created there.
			// tags/svn-v1.0 already takes the first free name, compared without case, so the renamed tag skips it.
			// Each remote ref is packed as soon as it is written, as git-svn's gc --auto does, so that v1.0 and
			// V1.0 can both be seeded on a case-insensitive filesystem rather than one loose file overwriting the other.
			string trunk = await GitAsync(config.GitRepositoryPath, "rev-parse", "HEAD").ConfigureAwait(false);
			foreach (string tag in new[] { "v1.0", "V1.0", "svn-v1.0" })
			{
				string commit = await CommitTreeAsync(config.GitRepositoryPath, trunk, $"Create tag {tag}").ConfigureAwait(false);
				await GitAsync(config.GitRepositoryPath, "update-ref", $"refs/remotes/origin/tags/{tag}", commit).ConfigureAwait(false);
				await GitAsync(config.GitRepositoryPath, "pack-refs", "--all").ConfigureAwait(false);
			}

			SvnToGitMigrator migrator = new(config, RealGitRunnerWithStubbedSvn(StageClone(config.GitRepositoryPath)));

			MigrationResult result = await migrator.MigrateAsync(cancellationToken: TestContext.CancellationToken).ConfigureAwait(false);

			Assert.IsTrue(result.Success, string.Join(Environment.NewLine, result.Errors));

			// for-each-ref lists V1.0 before v1.0, so V1.0 keeps its name and v1.0 is renamed. Checked with
			// for-each-ref rather than by creating the clash, so this holds on a case-sensitive filesystem too.
			string tags = await GitAsync(config.GitRepositoryPath, "for-each-ref", "--format=%(refname:short)", "refs/tags").ConfigureAwait(false);
			CollectionAssert.AreEquivalent(ExpectedTagsWithCaseRenames, tags.Split('\n'));
			Assert.Contains("Cleanup: SVN tag v1.0 was migrated as tag svn-v1.0-2, because a tag named V1.0 already exists", result.Warnings);
			Assert.HasCount(1, result.Warnings, string.Join(Environment.NewLine, result.Warnings));
		}
		finally
		{
			DeleteDirectory(directory);
		}
	}

	[TestMethod]
	public async Task MigrateAsync_SvnBranchNamedLikeAnExistingLocalBranch_MigratesItUnderAnotherNameWithAWarning()
	{
		string directory = CreateTempDirectory();

		try
		{
			SvnMigrationConfig config = CreateConfig(directory);
			await CreateGitSvnCloneAsync(config.GitRepositoryPath).ConfigureAwait(false);

			// git-svn keeps the ref of an SVN branches/master even after it is deleted, alongside the master it made from trunk
			string trunk = await GitAsync(config.GitRepositoryPath, "rev-parse", "master").ConfigureAwait(false);
			string svnMaster = await CommitTreeAsync(config.GitRepositoryPath, trunk, "Create branch master").ConfigureAwait(false);
			await GitAsync(config.GitRepositoryPath, "update-ref", "refs/remotes/origin/master", svnMaster).ConfigureAwait(false);
			SvnToGitMigrator migrator = new(config, RealGitRunnerWithStubbedSvn(StageClone(config.GitRepositoryPath)));

			MigrationResult result = await migrator.MigrateAsync(cancellationToken: TestContext.CancellationToken).ConfigureAwait(false);

			Assert.IsTrue(result.Success, string.Join(Environment.NewLine, result.Errors));
			Assert.AreEqual(trunk, await GitAsync(config.GitRepositoryPath, "rev-parse", "master").ConfigureAwait(false));
			Assert.AreEqual(svnMaster, await GitAsync(config.GitRepositoryPath, "rev-parse", "svn-master").ConfigureAwait(false));
			Assert.HasCount(1, result.Warnings);
			Assert.Contains("svn-master", result.Warnings[0]);
		}
		finally
		{
			DeleteDirectory(directory);
		}
	}

	[TestMethod]
	public async Task MigrateAsync_CleanupFailsAfterARename_KeepsTheRenameWarningOnTheFailedResult()
	{
		string directory = CreateTempDirectory();

		try
		{
			SvnMigrationConfig config = CreateConfig(directory);
			await CreateGitSvnCloneAsync(config.GitRepositoryPath).ConfigureAwait(false);

			// origin/master is renamed to svn-master before origin/trunk-fixes, which is listed after it, fails
			string trunk = await GitAsync(config.GitRepositoryPath, "rev-parse", "master").ConfigureAwait(false);
			string svnMaster = await CommitTreeAsync(config.GitRepositoryPath, trunk, "Create branch master").ConfigureAwait(false);
			await GitAsync(config.GitRepositoryPath, "update-ref", "refs/remotes/origin/master", svnMaster).ConfigureAwait(false);
			Func<string, IEnumerable<string>, CancellationToken, Task<ProcessResult>> realGit = RealGitRunnerWithStubbedSvn(StageClone(config.GitRepositoryPath));
			SvnToGitMigrator migrator = new(config, (fileName, arguments, cancellationToken) =>
			{
				string[] args = [.. arguments];
				return args.Contains("branch") && args.Contains("trunk-fixes")
					? Task.FromResult(new ProcessResult(128, string.Empty, "fatal: cannot lock ref"))
					: realGit(fileName, args, cancellationToken);
			});

			MigrationResult result = await migrator.MigrateAsync(cancellationToken: TestContext.CancellationToken).ConfigureAwait(false);

			Assert.IsFalse(result.Success);
			Assert.HasCount(1, result.Errors);
			Assert.Contains("Cleanup failed: could not create branch trunk-fixes", result.Errors[0]);
			Assert.AreEqual(svnMaster, await GitAsync(config.GitRepositoryPath, "rev-parse", "svn-master").ConfigureAwait(false));
			Assert.HasCount(1, result.Warnings, string.Join(Environment.NewLine, result.Warnings));
			Assert.Contains("SVN branch master was migrated as svn-master", result.Warnings[0]);
		}
		finally
		{
			DeleteDirectory(directory);
		}
	}

	[TestMethod]
	public async Task MigrateAsync_SvnBranchesNamedXAndSvnX_KeepsSvnXAndRenamesXPastIt()
	{
		string directory = CreateTempDirectory();

		try
		{
			SvnMigrationConfig config = CreateConfig(directory);
			await CreateGitSvnCloneAsync(config.GitRepositoryPath).ConfigureAwait(false);

			// SVN has branches master and svn-master, and git-svn made local master from trunk. origin/master
			// is listed first, and used to take svn-master from the SVN branch of that name (ktsu-dev/SvnToGit#139)
			string trunk = await GitAsync(config.GitRepositoryPath, "rev-parse", "master").ConfigureAwait(false);
			string svnMaster = await CommitTreeAsync(config.GitRepositoryPath, trunk, "Create branch master").ConfigureAwait(false);
			string svnSvnMaster = await CommitTreeAsync(config.GitRepositoryPath, trunk, "Create branch svn-master").ConfigureAwait(false);
			await GitAsync(config.GitRepositoryPath, "update-ref", "refs/remotes/origin/master", svnMaster).ConfigureAwait(false);
			await GitAsync(config.GitRepositoryPath, "update-ref", "refs/remotes/origin/svn-master", svnSvnMaster).ConfigureAwait(false);
			SvnToGitMigrator migrator = new(config, RealGitRunnerWithStubbedSvn(StageClone(config.GitRepositoryPath)));

			MigrationResult result = await migrator.MigrateAsync(cancellationToken: TestContext.CancellationToken).ConfigureAwait(false);

			Assert.IsTrue(result.Success, string.Join(Environment.NewLine, result.Errors));
			Assert.AreEqual(trunk, await GitAsync(config.GitRepositoryPath, "rev-parse", "refs/heads/master").ConfigureAwait(false));
			Assert.AreEqual(svnSvnMaster, await GitAsync(config.GitRepositoryPath, "rev-parse", "refs/heads/svn-master").ConfigureAwait(false));
			Assert.AreEqual(svnMaster, await GitAsync(config.GitRepositoryPath, "rev-parse", "refs/heads/svn-master-2").ConfigureAwait(false));
			Assert.HasCount(1, result.Warnings, string.Join(Environment.NewLine, result.Warnings));
			Assert.Contains("SVN branch master was migrated as svn-master-2", result.Warnings[0]);
		}
		finally
		{
			DeleteDirectory(directory);
		}
	}

	[TestMethod]
	public void AssignBranchNames_ReservesEverySvnNameBeforeRenaming()
	{
		Assert.AreEqual(
			"svn-master-2, svn-master, feature",
			string.Join(", ", SvnToGitMigrator.AssignBranchNames(["master", "svn-master", "feature"], ["master"])));
	}

	[TestMethod]
	public void AssignBranchNames_NamesThatDifferOnlyByCase_RenamesTheSecond()
	{
		Assert.AreEqual(
			"Feature, svn-feature",
			string.Join(", ", SvnToGitMigrator.AssignBranchNames(["Feature", "feature"], [])));
	}

	[TestMethod]
	[DataRow("Master")]
	[DataRow("MASTER")]
	public async Task MigrateAsync_SvnBranchNamedLikeAnExistingLocalBranchButForCase_MigratesItUnderAnotherNameWithAWarning(string svnBranch)
	{
		string directory = CreateTempDirectory();

		try
		{
			SvnMigrationConfig config = CreateConfig(directory);
			await CreateGitSvnCloneAsync(config.GitRepositoryPath).ConfigureAwait(false);

			// On NTFS and APFS refs/heads/Master is the same file as refs/heads/master, so creating it fails
			// there; listing the refs keeps this check meaningful on a case-sensitive filesystem too
			string trunk = await GitAsync(config.GitRepositoryPath, "rev-parse", "master").ConfigureAwait(false);
			string svnCommit = await CommitTreeAsync(config.GitRepositoryPath, trunk, $"Create branch {svnBranch}").ConfigureAwait(false);
			await GitAsync(config.GitRepositoryPath, "update-ref", $"refs/remotes/origin/{svnBranch}", svnCommit).ConfigureAwait(false);
			SvnToGitMigrator migrator = new(config, RealGitRunnerWithStubbedSvn(StageClone(config.GitRepositoryPath)));

			MigrationResult result = await migrator.MigrateAsync(cancellationToken: TestContext.CancellationToken).ConfigureAwait(false);

			Assert.IsTrue(result.Success, string.Join(Environment.NewLine, result.Errors));
			string branches = await GitAsync(config.GitRepositoryPath, "for-each-ref", "--format=%(refname:short)", "refs/heads").ConfigureAwait(false);
			string[] branchNames = branches.Split('\n');
			CollectionAssert.Contains(branchNames, $"svn-{svnBranch}");
			CollectionAssert.DoesNotContain(branchNames, svnBranch);
			Assert.AreEqual(trunk, await GitAsync(config.GitRepositoryPath, "rev-parse", "refs/heads/master").ConfigureAwait(false));
			Assert.AreEqual(svnCommit, await GitAsync(config.GitRepositoryPath, "rev-parse", $"refs/heads/svn-{svnBranch}").ConfigureAwait(false));
			Assert.HasCount(1, result.Warnings);
			Assert.Contains($"svn-{svnBranch}", result.Warnings[0]);
		}
		finally
		{
			DeleteDirectory(directory);
		}
	}

	[TestMethod]
	public async Task MigrateAsync_SvnNamesGitSvnEscaped_CreatesDecodedSafeRefsWithWarnings()
	{
		string directory = CreateTempDirectory();

		try
		{
			List<string> commands = [];
			string remotes = "origin/trunk\norigin/my%20feature\norigin/100%25\norigin/tags/release%202\n";
			SvnToGitMigrator migrator = new(CreateConfig(directory), StubRunner(failWhen: _ => false, commands, remotes));

			MigrationResult result = await migrator.MigrateAsync(cancellationToken: TestContext.CancellationToken).ConfigureAwait(false);

			Assert.IsTrue(result.Success, string.Join(Environment.NewLine, result.Errors));
			string[] created = [.. commands.Where(c => c.Contains(" branch ", StringComparison.Ordinal) || c.Contains(" tag ", StringComparison.Ordinal))];
			string log = string.Join(Environment.NewLine, commands);
			Assert.HasCount(3, created, log);
			Assert.IsTrue(created.Any(c => c.Contains(" branch my-feature origin/my%20feature ", StringComparison.Ordinal)), log);
			Assert.IsTrue(created.Any(c => c.Contains(" branch 100% origin/100%25 ", StringComparison.Ordinal)), log);
			Assert.IsTrue(created.Any(c => c.Contains(" tag release-2 origin/tags/release%202 ", StringComparison.Ordinal)), log);
			CollectionAssert.AreEquivalent(ExpectedSanitizedNameWarnings, result.Warnings.ToArray());
		}
		finally
		{
			Directory.Delete(directory, recursive: true);
		}
	}

	[TestMethod]
	public async Task MigrateAsync_SvnNamesEndingInUnicodeSpace_KeepsTheSpaceInRefNames()
	{
		string directory = CreateTempDirectory();

		try
		{
			// git-svn escapes only ASCII space and tab, so a no-break or ideographic space reaches the ref name as is
			List<string> commands = [];
			string remotes = "origin/trunk\norigin/release\u00A0\r\norigin/tags/v1\u3000\n";
			SvnToGitMigrator migrator = new(CreateConfig(directory), StubRunner(failWhen: _ => false, commands, remotes));

			MigrationResult result = await migrator.MigrateAsync(cancellationToken: TestContext.CancellationToken).ConfigureAwait(false);

			Assert.IsTrue(result.Success, string.Join(Environment.NewLine, result.Errors));
			string log = string.Join(Environment.NewLine, commands);
			Assert.IsTrue(commands.Any(c => c.Contains(" branch release\u00A0 origin/release\u00A0 ", StringComparison.Ordinal)), log);
			Assert.IsTrue(commands.Any(c => c.Contains(" tag v1\u3000 origin/tags/v1\u3000 ", StringComparison.Ordinal)), log);
			Assert.IsEmpty(result.Warnings, string.Join(Environment.NewLine, result.Warnings));
		}
		finally
		{
			Directory.Delete(directory, recursive: true);
		}
	}

	[TestMethod]
	public async Task MigrateAsync_TwoSvnBranchesBecomeTheSameGitName_RenamesTheSecondWithAWarning()
	{
		string directory = CreateTempDirectory();

		try
		{
			List<string> commands = [];
			string remotes = "origin/trunk\norigin/my%20feature\norigin/my%3Afeature\n";
			SvnToGitMigrator migrator = new(CreateConfig(directory), StubRunner(failWhen: _ => false, commands, remotes));

			MigrationResult result = await migrator.MigrateAsync(cancellationToken: TestContext.CancellationToken).ConfigureAwait(false);

			Assert.IsTrue(result.Success, string.Join(Environment.NewLine, result.Errors));
			string log = string.Join(Environment.NewLine, commands);
			Assert.IsTrue(commands.Any(c => c.Contains(" branch my-feature origin/my%20feature ", StringComparison.Ordinal)), log);
			Assert.IsTrue(commands.Any(c => c.Contains(" branch svn-my-feature origin/my%3Afeature ", StringComparison.Ordinal)), log);
			Assert.Contains("Cleanup: SVN branch my:feature was migrated as svn-my-feature, because a branch named my-feature already exists", result.Warnings);
		}
		finally
		{
			Directory.Delete(directory, recursive: true);
		}
	}

	[TestMethod]
	public async Task MigrateAsync_ExclusionNamesAnEscapedSvnBranch_MatchesTheSvnName()
	{
		string directory = CreateTempDirectory();

		try
		{
			List<string> commands = [];
			SvnMigrationConfig config = CreateConfig(directory) with { ExcludeBranches = ["my feature"], ExcludeTags = ["release 2"] };
			string remotes = "origin/trunk\norigin/my%20feature\norigin/tags/release%202\n";
			SvnToGitMigrator migrator = new(config, StubRunner(failWhen: _ => false, commands, remotes));

			MigrationResult result = await migrator.MigrateAsync(cancellationToken: TestContext.CancellationToken).ConfigureAwait(false);

			Assert.IsTrue(result.Success, string.Join(Environment.NewLine, result.Errors));
			string log = string.Join(Environment.NewLine, commands);
			Assert.IsFalse(commands.Any(c => c.Contains(" branch ", StringComparison.Ordinal) || c.Contains(" tag ", StringComparison.Ordinal)), log);
		}
		finally
		{
			Directory.Delete(directory, recursive: true);
		}
	}

	[TestMethod]
	[DataRow("feature", "feature")]
	[DataRow("100%", "100%")]
	[DataRow("my feature", "my-feature")]
	[DataRow("a~b^c:d?e*f[g\\h", "a-b-c-d-e-f-g-h")]
	[DataRow("tab\there", "tab-here")]
	[DataRow("a..b", "a-.b")]
	[DataRow("a...b", "a--.b")]
	[DataRow("x@{y", "x-{y")]
	[DataRow(".hidden", "_hidden")]
	[DataRow("a/.b", "a/_b")]
	[DataRow("-x", "_x")]
	[DataRow("release.lock", "release-lock")]
	[DataRow("ends.", "ends-")]
	[DataRow("@", "_")]
	[DataRow("HEAD", "_HEAD")]
	[DataRow("release/HEAD", "release/HEAD")]
	public void GitRefName_ReplacesWhatGitRejects(string svnName, string expected) =>
		Assert.AreEqual(expected, SvnToGitMigrator.GitRefName(svnName));

	[TestMethod]
	[DataRow("origin/feature2@7", true)]
	[DataRow("origin/tags/weird@3", true)]
	[DataRow("origin/subbranch@12345", true)]
	[DataRow("origin/feature", false)]
	[DataRow("origin/user@example", false)]
	[DataRow("origin/v1@", false)]
	[DataRow("origin/@7", false)]
	[DataRow("origin/tags/@7", false)]
	[DataRow("origin/a@7/b", false)]
	public void IsGitSvnRevisionRef_MatchesOnlyNameAtRevision(string remoteRef, bool expected) =>
		Assert.AreEqual(expected, SvnToGitMigrator.IsGitSvnRevisionRef(remoteRef));

	[TestMethod]
	public async Task GitRefName_EveryResult_PassesGitCheckRefFormat()
	{
		string[] names = ["my feature", "a~b^c:d?e*f[g\\h", "tab\there", "a...b", "x@{y", ".hidden", "release.lock", "ends.", "@", "-x", "HEAD", "café"];
		foreach (string name in names)
		{
			string gitName = SvnToGitMigrator.GitRefName(name);
			ProcessResult check = await ProcessRunner.RunCommandAsync("git", ["check-ref-format", "--branch", gitName], TestContext.CancellationToken).ConfigureAwait(false);
			Assert.AreEqual(0, check.ExitCode, $"{name} -> {gitName}: {check.StandardError}");
		}
	}

	[TestMethod]
	public void UnusedBranchName_NameTakenButForCase_IsTakenInACaseInsensitiveSet()
	{
		HashSet<string> taken = new(StringComparer.OrdinalIgnoreCase) { "master", "svn-master" };

		Assert.AreEqual("svn-Master-2", SvnToGitMigrator.UnusedBranchName("Master", taken));
	}

	[TestMethod]
	public void UnusedBranchName_NameAndPrefixedNameTaken_AddsASuffix()
	{
		Assert.AreEqual("feature", SvnToGitMigrator.UnusedBranchName("feature", ["master"]));
		Assert.AreEqual("svn-master", SvnToGitMigrator.UnusedBranchName("master", ["master"]));
		Assert.AreEqual("svn-master-2", SvnToGitMigrator.UnusedBranchName("master", ["master", "svn-master"]));
	}

	[TestMethod]
	public void BuildIgnoreRefsRegex_EscapesRegexCharactersAndSkipsBlankNames()
	{
		string? regex = SvnToGitMigrator.BuildIgnoreRefsRegex(["release+1", " ", ""], ["1.0 (old)"]);

		Assert.AreEqual(@"^refs/remotes/origin/(?:release\+1|tags/1\.0\ \(old\))$", regex);
	}

	[TestMethod]
	public void BuildIgnoreRefsRegex_NothingExcluded_ReturnsNull() =>
		Assert.IsNull(SvnToGitMigrator.BuildIgnoreRefsRegex([" "], []));

	[TestMethod]
	public async Task MigrateAsync_DefaultConfig_ClonesWithoutPreserveEmptyDirs()
	{
		string directory = CreateTempDirectory();

		try
		{
			List<string> commands = [];
			SvnToGitMigrator migrator = new(CreateConfig(directory), StubRunner(failWhen: IsGitSvnClone, commands));

			await migrator.MigrateAsync(cancellationToken: TestContext.CancellationToken).ConfigureAwait(false);

			string clone = commands.Single(command => command.Contains(" svn clone ", StringComparison.Ordinal));
			Assert.DoesNotContain("--preserve-empty-dirs", clone);
		}
		finally
		{
			Directory.Delete(directory, recursive: true);
		}
	}

	[TestMethod]
	public async Task MigrateAsync_PreserveEmptyDirsStripPathFailure_NamesTheOption()
	{
		string directory = CreateTempDirectory();

		try
		{
			SvnMigrationConfig config = CreateConfig(directory) with { PreserveEmptyDirectories = true };
			SvnToGitMigrator migrator = new(config, CloneFailsWith(StripPathError));

			MigrationResult result = await migrator.MigrateAsync(cancellationToken: TestContext.CancellationToken).ConfigureAwait(false);

			Assert.IsFalse(result.Success);
			Assert.HasCount(1, result.Errors);
			Assert.Contains(StripPathError, result.Errors[0]);
			Assert.Contains("PreserveEmptyDirectories", result.Errors[0]);
		}
		finally
		{
			Directory.Delete(directory, recursive: true);
		}
	}

	[TestMethod]
	public async Task MigrateAsync_StripPathFailureWithoutPreserveEmptyDirs_ReportsTheErrorAsIs()
	{
		string directory = CreateTempDirectory();

		try
		{
			SvnToGitMigrator migrator = new(CreateConfig(directory), CloneFailsWith(StripPathError));

			MigrationResult result = await migrator.MigrateAsync(cancellationToken: TestContext.CancellationToken).ConfigureAwait(false);

			Assert.HasCount(1, result.Errors);
			Assert.AreEqual($"Cloning failed: {StripPathError}", result.Errors[0]);
		}
		finally
		{
			Directory.Delete(directory, recursive: true);
		}
	}

	private const string StripPathError = "Failed to strip path 'd/.gitignore' ((?^:^trunk(/|$)))";

	/// <summary>
	/// Returns a runner that fails <c>git svn clone</c> with <paramref name="standardError"/> and succeeds otherwise.
	/// </summary>
	private static Func<string, IEnumerable<string>, CancellationToken, Task<ProcessResult>> CloneFailsWith(string standardError) =>
		(_, arguments, _) =>
		{
			string[] args = [.. arguments];
			return Task.FromResult(IsGitSvnClone(args)
				? new ProcessResult(128, string.Empty, standardError)
				: new ProcessResult(0, string.Empty, string.Empty));
		};

	private static readonly string[] ExpectedTagsWithRenames = ["1.0", "2.0", "svn-feature", "svn-feature-2", "svn-master"];

	private static readonly string[] ExpectedTagsWithCaseRenames = ["1.0", "2.0", "V1.0", "svn-v1.0", "svn-v1.0-2"];

	private static readonly string[] BranchesSharingATagName = ["master", "feature"];

	[TestMethod]
	public async Task MigrateAsync_Cloning_ReportsEachRevisionGitSvnFetches()
	{
		string directory = CreateTempDirectory();

		try
		{
			List<MigrationProgress> reports = [];
			SvnToGitMigrator migrator = new(CreateConfig(directory), (fileName, arguments, onLine, _) =>
			{
				string[] args = [.. arguments];
				if (IsGitSvnClone(args))
				{
					onLine("Initialized empty Git repository in /tmp/git/.git/");
					onLine("\tA\ttrunk/readme.txt");
					onLine("r1 = c281d48aa1f6e0b1e4d1b0f1c2d3e4f5a6b7c8d9 (refs/remotes/origin/trunk)");
					onLine("W: +empty_dir: trunk/empty");
					onLine("r2 = 36a447e0 (refs/remotes/origin/trunk)");
					onLine("r3 = 7c470ea1 (refs/remotes/origin/feature)");
				}

				string output = args.Contains("for-each-ref") && args.Contains("refs/remotes/origin/") ? "  origin/trunk\n" : string.Empty;
				return Task.FromResult(new ProcessResult(0, output, string.Empty));
			});

			MigrationResult result = await migrator.MigrateAsync(new SynchronousProgress(reports.Add), TestContext.CancellationToken).ConfigureAwait(false);

			Assert.IsTrue(result.Success, string.Join("\n", result.Errors));
			string[] fetched = [.. reports.Where(r => r.CurrentStep.StartsWith("Fetched", StringComparison.Ordinal)).Select(r => $"{r.Phase}|{r.CurrentStep}|{r.CommitsProcessed}|{r.ProgressPercentage}")];
			Assert.AreEqual(
				string.Join(
					"\n",
					"Cloning|Fetched r1 (refs/remotes/origin/trunk)|1|30",
					"Cloning|Fetched r2 (refs/remotes/origin/trunk)|2|30",
					"Cloning|Fetched r3 (refs/remotes/origin/feature)|3|30"),
				string.Join("\n", fetched));
			int firstFetch = reports.FindIndex(r => r.CurrentStep.StartsWith("Fetched", StringComparison.Ordinal));
			int cleanup = reports.FindIndex(r => r.Phase == "Cleanup");
			Assert.IsTrue(firstFetch < cleanup, "Fetched revisions are reported while cloning, before Cleanup starts.");
		}
		finally
		{
			Directory.Delete(directory, recursive: true);
		}
	}

	[TestMethod]
	[DataRow("r1 = c281d48 (refs/remotes/origin/trunk)", 1L, "refs/remotes/origin/trunk")]
	[DataRow("r12345 = 0123456789abcdef (refs/remotes/origin/tags/1.0 (beta))", 12345L, "refs/remotes/origin/tags/1.0 (beta)")]
	public void ParseFetchedRevision_ReadsTheRevisionAndRef(string line, long revision, string gitRef)
	{
		Assert.AreEqual((revision, gitRef), SvnToGitMigrator.ParseFetchedRevision(line));
	}

	[TestMethod]
	[DataRow("")]
	[DataRow("r")]
	[DataRow("\tA\ttrunk/readme.txt")]
	[DataRow("W: +empty_dir: trunk/empty")]
	[DataRow("r1 = (refs/remotes/origin/trunk)")]
	[DataRow("r1 = XYZ (refs/remotes/origin/trunk)")]
	[DataRow("rx = c281d48 (refs/remotes/origin/trunk)")]
	[DataRow("r1 = c281d48 ()")]
	[DataRow("r1 = c281d48 (refs/remotes/origin/trunk")]
	[DataRow("Checked out HEAD:")]
	public void ParseFetchedRevision_IgnoresOtherLines(string line)
	{
		Assert.IsNull(SvnToGitMigrator.ParseFetchedRevision(line));
	}

	private static bool IsGitSvnVersion(string command) => command.StartsWith("git svn --version", StringComparison.Ordinal);

	private static SvnMigrationConfig CreateConfig(string directory) => new()
	{
		SvnRepositoryPath = directory,
		GitRepositoryPath = Path.Combine(directory, "git"),
	};

	/// <summary>
	/// Returns a runner that succeeds for every git command except those matching <paramref name="failWhen"/>,
	/// and lists <paramref name="remoteBranches"/> so the cleanup phase has branches to create.
	/// </summary>
	private static Func<string, IEnumerable<string>, CancellationToken, Task<ProcessResult>> StubRunner(
		Func<string[], bool> failWhen,
		List<string>? commands = null,
		string remoteBranches = "origin/trunk\norigin/feature\n") =>
		(fileName, arguments, _) =>
		{
			string[] args = [.. arguments];
			commands?.Add($"{fileName} {string.Join(' ', args)} ");

			if (failWhen(args))
			{
				return Task.FromResult(new ProcessResult(128, string.Empty, "authentication failed"));
			}

			string output = args.Contains("for-each-ref") && args.Contains("refs/remotes/origin/") ? remoteBranches : string.Empty;
			return Task.FromResult(new ProcessResult(0, output, string.Empty));
		};

	/// <summary>
	/// Returns a runner that answers the git-svn commands itself, so no SVN server or git-svn install is
	/// needed, and runs every other git command for real.
	/// </summary>
	/// <remarks>
	/// The migrator refuses a Git repository path that isn't empty, so a test prepares the repository
	/// <c>git svn clone</c> would leave behind elsewhere, and the stubbed clone moves it into place.
	/// </remarks>
	/// <param name="preparedClone">The directory to move to the clone's target, from <see cref="StageClone"/></param>
	private static Func<string, IEnumerable<string>, CancellationToken, Task<ProcessResult>> RealGitRunnerWithStubbedSvn(string preparedClone) =>
		(fileName, arguments, cancellationToken) =>
		{
			string[] args = [.. arguments];
			string[] subcommand = WithoutGitOptions(args);
			if (subcommand.Length > 0 && subcommand[0] == "svn")
			{
				if (subcommand.Length > 3 && subcommand[1] == "clone")
				{
					Directory.Delete(subcommand[3]);
					Directory.Move(preparedClone, subcommand[3]);
				}

				return Task.FromResult(new ProcessResult(0, string.Empty, string.Empty));
			}

			return ProcessRunner.RunCommandAsync(fileName, args, cancellationToken);
		};

	/// <summary>
	/// Whether <paramref name="args"/> run <c>git svn clone</c>, after any <c>-C</c> and <c>-c</c> options
	/// </summary>
	private static bool IsGitSvnClone(string[] args)
	{
		string[] subcommand = WithoutGitOptions(args);
		return subcommand.Length > 1 && subcommand[0] == "svn" && subcommand[1] == "clone";
	}

	/// <summary>
	/// Drops the leading <c>-C &lt;path&gt;</c> and <c>-c &lt;name=value&gt;</c> options from git's arguments,
	/// leaving the subcommand and its own arguments
	/// </summary>
	private static string[] WithoutGitOptions(string[] args)
	{
		int start = 0;
		while (start + 1 < args.Length && args[start] is "-C" or "-c")
		{
			start += 2;
		}

		return args[start..];
	}

	/// <summary>
	/// Moves a repository built at <paramref name="gitRepositoryPath"/> aside, so the path is free when the
	/// migration validates it, and returns where it went
	/// </summary>
	private static string StageClone(string gitRepositoryPath)
	{
		string staged = $"{gitRepositoryPath}-prepared";
		Directory.Move(gitRepositoryPath, staged);
		return staged;
	}

	/// <summary>
	/// Builds the repository <c>git svn clone --stdlayout</c> leaves behind for an SVN repository with trunk,
	/// branches <c>feature</c>, <c>trunk-fixes</c> and <c>fix-git-svn-import</c>, and tags <c>1.0</c> and
	/// <c>2.0</c>: <c>master</c> checked out on trunk, and one remote ref each. As git-svn records them, each
	/// tag is a commit on top of trunk: <c>1.0</c> an empty copy, and <c>2.0</c> a copy with a change of its own.
	/// </summary>
	private static async Task CreateGitSvnCloneAsync(string path)
	{
		Directory.CreateDirectory(path);
		await GitAsync(path, "init", "--initial-branch=master").ConfigureAwait(false);
		await CommitAsync(path, "trunk").ConfigureAwait(false);
		foreach (string remote in new[] { "trunk", "feature", "trunk-fixes", "fix-git-svn-import" })
		{
			await GitAsync(path, "update-ref", $"refs/remotes/origin/{remote}", "HEAD").ConfigureAwait(false);
		}

		string trunk = await GitAsync(path, "rev-parse", "HEAD").ConfigureAwait(false);
		await GitAsync(path, "update-ref", "refs/remotes/origin/tags/1.0", await CommitTreeAsync(path, trunk, "Create tag 1.0").ConfigureAwait(false)).ConfigureAwait(false);

		await GitAsync(path, "checkout", "--detach", "--quiet").ConfigureAwait(false);
		await File.WriteAllTextAsync(Path.Combine(path, "version.txt"), "2.0").ConfigureAwait(false);
		await GitAsync(path, "add", "version.txt").ConfigureAwait(false);
		await CommitAsync(path, "Create tag 2.0").ConfigureAwait(false);
		await GitAsync(path, "update-ref", "refs/remotes/origin/tags/2.0", "HEAD").ConfigureAwait(false);
		await GitAsync(path, "checkout", "--quiet", "master").ConfigureAwait(false);
	}

	private static Task<string> CommitAsync(string path, string message) =>
		GitAsync(path, "-c", "user.name=test", "-c", "user.email=test@example.com", "commit", "--allow-empty", "-m", message);

	/// <summary>
	/// Creates a commit on top of <paramref name="parent"/> with the same tree, without moving any branch
	/// </summary>
	private static Task<string> CommitTreeAsync(string path, string parent, string message) =>
		GitAsync(path, "-c", "user.name=test", "-c", "user.email=test@example.com", "commit-tree", $"{parent}^{{tree}}", "-p", parent, "-m", message);

	private static async Task<string> GitAsync(string path, params string[] arguments)
	{
		ProcessResult result = await ProcessRunner.RunCommandAsync("git", ["-C", path, .. arguments]).ConfigureAwait(false);
		Assert.AreEqual(0, result.ExitCode, result.StandardError);
		return result.StandardOutput.Trim();
	}

	/// <summary>
	/// Deletes a directory that may hold a git repository, whose object files git marks read-only.
	/// </summary>
	private static void DeleteDirectory(string directory)
	{
		foreach (string file in Directory.EnumerateFiles(directory, "*", SearchOption.AllDirectories))
		{
			File.SetAttributes(file, FileAttributes.Normal);
		}

		Directory.Delete(directory, recursive: true);
	}

	// Each test migrates from its own directory, so lay it out as a local SVN repository to pass validation
	private static string CreateTempDirectory() => SvnRepositoryFixture.CreateRepositoryDirectory();

	/// <summary>
	/// Reports progress on the calling thread, unlike <see cref="Progress{T}"/>, so the reports are
	/// all present when the migration returns.
	/// </summary>
	private sealed class SynchronousProgress(Action<MigrationProgress> report) : IProgress<MigrationProgress>
	{
		public void Report(MigrationProgress value) => report(value);
	}
}
