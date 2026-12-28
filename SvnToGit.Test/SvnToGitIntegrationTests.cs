// Copyright (c) 2023-2026 ktsu-dev contributors

namespace ktsu.SvnToGit.Test;

using System.ComponentModel;
using ktsu.SvnToGit.Core;

/// <summary>
/// Runs <see cref="SvnToGitMigrator.MigrateAsync"/> end to end against a real SVN repository, using the
/// installed <c>svnadmin</c>, <c>svn</c> and <c>git svn</c>. Each test is inconclusive where they are missing.
/// </summary>
[TestClass]
public class SvnToGitIntegrationTests
{
	private static readonly string[] ExpectedBranchesWithGitSvn = ["master", "feature", "git-svn"];

	private static readonly string[] ExpectedBranchesWithReservedNames = ["master", "feature", "_HEAD", "_dash", "ok"];

	private static readonly string[] ExpectedTagsWithReservedNames = ["_v1"];

	public TestContext TestContext { get; set; } = null!;

	[TestMethod]
	public async Task MigrateAsync_LocalRepositoryPathContainsPercentEscape_MigratesFromThatPath()
	{
		await AssertSvnToolsAvailableAsync().ConfigureAwait(false);

		string directory = CreateTempDirectory();

		try
		{
			// git-svn decodes %41 to A, so an unescaped URL would point at .../pcAt/svn instead
			string svnRepository = Path.Combine(directory, "pc%41t", "svn");
			Directory.CreateDirectory(Path.GetDirectoryName(svnRepository)!);
			await CreateSvnRepositoryAsync(directory, svnRepository).ConfigureAwait(false);

			string gitRepository = Path.Combine(directory, "git");
			SvnToGitMigrator migrator = new(new SvnMigrationConfig
			{
				SvnRepositoryPath = svnRepository,
				GitRepositoryPath = gitRepository,
			});

			MigrationResult result = await migrator.MigrateAsync(cancellationToken: TestContext.CancellationToken).ConfigureAwait(false);

			Assert.IsTrue(result.Success, string.Join(Environment.NewLine, result.Errors));
			Assert.AreEqual("hello", (await File.ReadAllTextAsync(Path.Combine(gitRepository, "readme.txt"), TestContext.CancellationToken).ConfigureAwait(false)).Trim());
		}
		finally
		{
			DeleteDirectory(directory);
		}
	}

	[TestMethod]
	public async Task MigrateAsync_LocalRepositoryGivenAsAPlainPath_MigratesTheTrunkHistory()
	{
		await AssertSvnToolsAvailableAsync().ConfigureAwait(false);

		string directory = CreateTempDirectory();

		try
		{
			string svnRepository = Path.Combine(directory, "svn");
			await CreateSvnRepositoryAsync(directory, svnRepository).ConfigureAwait(false);

			string gitRepository = Path.Combine(directory, "git");
			SvnToGitMigrator migrator = new(new SvnMigrationConfig
			{
				SvnRepositoryPath = svnRepository,
				GitRepositoryPath = gitRepository,
			});

			MigrationResult result = await migrator.MigrateAsync(cancellationToken: TestContext.CancellationToken).ConfigureAwait(false);

			Assert.IsTrue(result.Success, string.Join(Environment.NewLine, result.Errors));
			Assert.AreEqual("hello", (await File.ReadAllTextAsync(Path.Combine(gitRepository, "readme.txt"), TestContext.CancellationToken).ConfigureAwait(false)).Trim());

			string log = await RunAsync("git", "-C", gitRepository, "log", "--format=%s", "master").ConfigureAwait(false);
			Assert.Contains("Add readme", log);
			Assert.Contains("Create the standard layout", log);

			string branches = await RunAsync("git", "-C", gitRepository, "branch", "--list", "feature").ConfigureAwait(false);
			Assert.Contains("feature", branches);
		}
		finally
		{
			DeleteDirectory(directory);
		}
	}

	[TestMethod]
	[DoNotParallelize] // Points GIT_CONFIG_GLOBAL, which every git child process inherits, at a temp file
	public async Task MigrateAsync_TagGpgSignInGlobalConfig_CreatesLightweightTags()
	{
		await AssertSvnToolsAvailableAsync().ConfigureAwait(false);

		string directory = CreateTempDirectory();
		string? originalGlobalConfig = Environment.GetEnvironmentVariable("GIT_CONFIG_GLOBAL");

		try
		{
			string svnRepository = Path.Combine(directory, "svn");
			await CreateSvnRepositoryAsync(directory, svnRepository).ConfigureAwait(false);
			string url = SvnToGitMigrator.LocalPathToFileUrl(Path.GetFullPath(svnRepository));
			await RunAsync("svn", "copy", "--quiet", "-m", "Tag v1", $"{url}/trunk", $"{url}/tags/v1").ConfigureAwait(false);

			// tag.gpgSign makes a plain `git tag` annotated and signed. A non-interactive editor makes git
			// fail with "no tag message?" instead of waiting on a terminal, as it does for the CLI's users.
			string globalConfig = Path.Combine(directory, "gitconfig");
			await File.WriteAllTextAsync(globalConfig, "[user]\n\tname = Test\n\temail = test@example.com\n[tag]\n\tgpgSign = true\n[core]\n\teditor = true\n", TestContext.CancellationToken).ConfigureAwait(false);
			Environment.SetEnvironmentVariable("GIT_CONFIG_GLOBAL", globalConfig);

			string gitRepository = Path.Combine(directory, "git");
			SvnToGitMigrator migrator = new(new SvnMigrationConfig
			{
				SvnRepositoryPath = svnRepository,
				GitRepositoryPath = gitRepository,
			});

			MigrationResult result = await migrator.MigrateAsync(cancellationToken: TestContext.CancellationToken).ConfigureAwait(false);

			Assert.IsTrue(result.Success, string.Join(Environment.NewLine, result.Errors));
			string tagType = await RunAsync("git", "-C", gitRepository, "cat-file", "-t", "v1").ConfigureAwait(false);
			Assert.AreEqual("commit", tagType.Trim(), "v1 should be a lightweight tag naming a commit, not a tag object");
		}
		finally
		{
			Environment.SetEnvironmentVariable("GIT_CONFIG_GLOBAL", originalGlobalConfig);
			DeleteDirectory(directory);
		}
	}

	[TestMethod]
	[DoNotParallelize] // Points GIT_CONFIG_GLOBAL, which every git child process inherits, at a temp file
	public async Task MigrateAsync_SvnOptionsInGlobalConfig_MigrateAsWithACleanConfig()
	{
		await AssertSvnToolsAvailableAsync().ConfigureAwait(false);

		string directory = CreateTempDirectory();
		string? originalGlobalConfig = Environment.GetEnvironmentVariable("GIT_CONFIG_GLOBAL");

		try
		{
			string svnRepository = Path.Combine(directory, "svn");
			await CreateSvnRepositoryAsync(directory, svnRepository).ConfigureAwait(false);
			string url = SvnToGitMigrator.LocalPathToFileUrl(Path.GetFullPath(svnRepository));
			await RunAsync("svn", "copy", "--quiet", "-m", "Tag v1", $"{url}/trunk", $"{url}/tags/v1").ConfigureAwait(false);
			string authorsFile = await WriteAuthorsFileAsync(directory).ConfigureAwait(false);

			// git svn clone reads svn.<option> from git config for every option it is not given on the command line
			string globalConfig = Path.Combine(directory, "gitconfig");
			await File.WriteAllTextAsync(globalConfig, $"[svn]\n\tprefix = svn/\n\tnoCheckout = true\n\tauthorsfile = {authorsFile}\n", TestContext.CancellationToken).ConfigureAwait(false);
			Environment.SetEnvironmentVariable("GIT_CONFIG_GLOBAL", globalConfig);

			string gitRepository = Path.Combine(directory, "git");
			SvnToGitMigrator migrator = new(new SvnMigrationConfig
			{
				SvnRepositoryPath = svnRepository,
				GitRepositoryPath = gitRepository,
			});

			MigrationResult result = await migrator.MigrateAsync(cancellationToken: TestContext.CancellationToken).ConfigureAwait(false);

			Assert.IsTrue(result.Success, string.Join(Environment.NewLine, result.Errors));
			await AssertMigratedAsWithACleanConfigAsync(gitRepository).ConfigureAwait(false);
		}
		finally
		{
			Environment.SetEnvironmentVariable("GIT_CONFIG_GLOBAL", originalGlobalConfig);
			DeleteDirectory(directory);
		}
	}

	[TestMethod]
	[DoNotParallelize] // Changes the process's current directory
	public async Task MigrateAsync_RunFromAnotherGitSvnClone_IgnoresThatClonesSvnConfig()
	{
		await AssertSvnToolsAvailableAsync().ConfigureAwait(false);

		string directory = CreateTempDirectory();
		string originalDirectory = Environment.CurrentDirectory;

		try
		{
			string svnRepository = Path.Combine(directory, "svn");
			await CreateSvnRepositoryAsync(directory, svnRepository).ConfigureAwait(false);
			string url = SvnToGitMigrator.LocalPathToFileUrl(Path.GetFullPath(svnRepository));
			await RunAsync("svn", "copy", "--quiet", "-m", "Tag v1", $"{url}/trunk", $"{url}/tags/v1").ConfigureAwait(false);
			string authorsFile = await WriteAuthorsFileAsync(directory).ConfigureAwait(false);

			// git-svn reads the config of a .git in its current directory, as an earlier clone's would be
			string earlierClone = Path.Combine(directory, "earlier");
			Directory.CreateDirectory(earlierClone);
			await RunAsync("git", "-C", earlierClone, "init", "--quiet").ConfigureAwait(false);
			await RunAsync("git", "-C", earlierClone, "config", "svn.prefix", "svn/").ConfigureAwait(false);
			await RunAsync("git", "-C", earlierClone, "config", "svn.authorsfile", authorsFile).ConfigureAwait(false);
			Environment.CurrentDirectory = earlierClone;

			string gitRepository = Path.Combine(directory, "git");
			SvnToGitMigrator migrator = new(new SvnMigrationConfig
			{
				SvnRepositoryPath = svnRepository,
				GitRepositoryPath = gitRepository,
			});

			MigrationResult result = await migrator.MigrateAsync(cancellationToken: TestContext.CancellationToken).ConfigureAwait(false);

			Assert.IsTrue(result.Success, string.Join(Environment.NewLine, result.Errors));
			await AssertMigratedAsWithACleanConfigAsync(gitRepository).ConfigureAwait(false);
		}
		finally
		{
			Environment.CurrentDirectory = originalDirectory;
			DeleteDirectory(directory);
		}
	}

	[TestMethod]
	public async Task MigrateAsync_SvnRefsNamedHeadOrStartingWithADash_MigratesEveryRefUnderAnAllowedName()
	{
		await AssertSvnToolsAvailableAsync().ConfigureAwait(false);

		string directory = CreateTempDirectory();

		try
		{
			string svnRepository = Path.Combine(directory, "svn");
			await CreateSvnRepositoryAsync(directory, svnRepository).ConfigureAwait(false);
			string url = SvnToGitMigrator.LocalPathToFileUrl(Path.GetFullPath(svnRepository));
			await RunAsync("svn", "copy", "--quiet", "-m", "Branch HEAD", $"{url}/trunk", $"{url}/branches/HEAD").ConfigureAwait(false);
			await RunAsync("svn", "copy", "--quiet", "-m", "Branch -dash", $"{url}/trunk", $"{url}/branches/-dash").ConfigureAwait(false);
			await RunAsync("svn", "copy", "--quiet", "-m", "Branch ok", $"{url}/trunk", $"{url}/branches/ok").ConfigureAwait(false);
			await RunAsync("svn", "copy", "--quiet", "-m", "Tag -v1", $"{url}/trunk", $"{url}/tags/-v1").ConfigureAwait(false);

			string gitRepository = Path.Combine(directory, "git");
			SvnToGitMigrator migrator = new(new SvnMigrationConfig
			{
				SvnRepositoryPath = svnRepository,
				GitRepositoryPath = gitRepository,
			});

			MigrationResult result = await migrator.MigrateAsync(cancellationToken: TestContext.CancellationToken).ConfigureAwait(false);

			Assert.IsTrue(result.Success, string.Join(Environment.NewLine, result.Errors));
			string branches = await RunAsync("git", "-C", gitRepository, "for-each-ref", "--format=%(refname:short)", "refs/heads").ConfigureAwait(false);
			CollectionAssert.AreEquivalent(ExpectedBranchesWithReservedNames, branches.Split('\n', StringSplitOptions.RemoveEmptyEntries));
			string tags = await RunAsync("git", "-C", gitRepository, "for-each-ref", "--format=%(refname:short)", "refs/tags").ConfigureAwait(false);
			CollectionAssert.AreEquivalent(ExpectedTagsWithReservedNames, tags.Split('\n', StringSplitOptions.RemoveEmptyEntries));
			Assert.AreEqual("refs/heads/master", (await RunAsync("git", "-C", gitRepository, "symbolic-ref", "HEAD").ConfigureAwait(false)).Trim());
			Assert.Contains("Cleanup: SVN branch HEAD was migrated as _HEAD, because Git does not allow that name", result.Warnings);
			Assert.Contains("Cleanup: SVN tag -v1 was migrated as tag _v1, because Git does not allow that name", result.Warnings);
		}
		finally
		{
			DeleteDirectory(directory);
		}
	}

	[TestMethod]
	public async Task MigrateAsync_SvnBranchNamedGitSvn_BecomesALocalBranch()
	{
		await AssertSvnToolsAvailableAsync().ConfigureAwait(false);

		string directory = CreateTempDirectory();

		try
		{
			string svnRepository = Path.Combine(directory, "svn");
			await CreateSvnRepositoryAsync(directory, svnRepository).ConfigureAwait(false);
			string url = SvnToGitMigrator.LocalPathToFileUrl(Path.GetFullPath(svnRepository));
			await RunAsync("svn", "copy", "--quiet", "-m", "Create the git-svn branch", $"{url}/trunk", $"{url}/branches/git-svn").ConfigureAwait(false);

			string gitRepository = Path.Combine(directory, "git");
			SvnToGitMigrator migrator = new(new SvnMigrationConfig
			{
				SvnRepositoryPath = svnRepository,
				GitRepositoryPath = gitRepository,
			});

			MigrationResult result = await migrator.MigrateAsync(cancellationToken: TestContext.CancellationToken).ConfigureAwait(false);

			Assert.IsTrue(result.Success, string.Join(Environment.NewLine, result.Errors));
			Assert.IsEmpty(result.Warnings, string.Join(Environment.NewLine, result.Warnings));
			string branches = await RunAsync("git", "-C", gitRepository, "for-each-ref", "--format=%(refname:short)", "refs/heads").ConfigureAwait(false);
			CollectionAssert.AreEquivalent(ExpectedBranchesWithGitSvn, branches.Split('\n', StringSplitOptions.RemoveEmptyEntries));
		}
		finally
		{
			DeleteDirectory(directory);
		}
	}

	[TestMethod]
	public async Task MigrateAsync_SvnBranchAndTagWithSpaces_BecomeRefsWithoutPercentEscapes()
	{
		await AssertSvnToolsAvailableAsync().ConfigureAwait(false);

		string directory = CreateTempDirectory();

		try
		{
			string svnRepository = Path.Combine(directory, "svn");
			await CreateSvnRepositoryAsync(directory, svnRepository).ConfigureAwait(false);
			string url = new Uri(Path.GetFullPath(svnRepository)).AbsoluteUri;
			await RunAsync("svn", "copy", "--quiet", "-m", "Branch my feature", $"{url}/trunk", $"{url}/branches/my%20feature").ConfigureAwait(false);
			await RunAsync("svn", "copy", "--quiet", "-m", "Tag release 2", $"{url}/trunk", $"{url}/tags/release%202").ConfigureAwait(false);

			string gitRepository = Path.Combine(directory, "git");
			SvnToGitMigrator migrator = new(new SvnMigrationConfig
			{
				SvnRepositoryPath = svnRepository,
				GitRepositoryPath = gitRepository,
			});

			MigrationResult result = await migrator.MigrateAsync(cancellationToken: TestContext.CancellationToken).ConfigureAwait(false);

			Assert.IsTrue(result.Success, string.Join(Environment.NewLine, result.Errors));
			string branches = await RunAsync("git", "-C", gitRepository, "for-each-ref", "--format=%(refname:short)", "refs/heads").ConfigureAwait(false);
			CollectionAssert.AreEquivalent(ExpectedSanitizedBranches, branches.Split('\n', StringSplitOptions.RemoveEmptyEntries));
			string tags = await RunAsync("git", "-C", gitRepository, "for-each-ref", "--format=%(refname:short)", "refs/tags").ConfigureAwait(false);
			CollectionAssert.AreEquivalent(ExpectedSanitizedTags, tags.Split('\n', StringSplitOptions.RemoveEmptyEntries));
			Assert.Contains("Cleanup: SVN branch my feature was migrated as my-feature, because Git does not allow that name", result.Warnings);
			Assert.Contains("Cleanup: SVN tag release 2 was migrated as tag release-2, because Git does not allow that name", result.Warnings);
		}
		finally
		{
			DeleteDirectory(directory);
		}
	}

	[TestMethod]
	public async Task MigrateAsync_SvnBranchAndTagWithTheSameName_LeavesNoAmbiguousRef()
	{
		await AssertSvnToolsAvailableAsync().ConfigureAwait(false);

		string directory = CreateTempDirectory();

		try
		{
			string svnRepository = Path.Combine(directory, "svn");
			await CreateSvnRepositoryAsync(directory, svnRepository).ConfigureAwait(false);
			string url = SvnToGitMigrator.LocalPathToFileUrl(Path.GetFullPath(svnRepository));
			await RunAsync("svn", "copy", "--quiet", "-m", "Tag feature", $"{url}/branches/feature", $"{url}/tags/feature").ConfigureAwait(false);

			string gitRepository = Path.Combine(directory, "git");
			SvnToGitMigrator migrator = new(new SvnMigrationConfig
			{
				SvnRepositoryPath = svnRepository,
				GitRepositoryPath = gitRepository,
			});

			MigrationResult result = await migrator.MigrateAsync(cancellationToken: TestContext.CancellationToken).ConfigureAwait(false);

			Assert.IsTrue(result.Success, string.Join(Environment.NewLine, result.Errors));
			Assert.Contains("Cleanup: SVN tag feature was migrated as tag svn-feature, because a branch named feature already exists", result.Warnings);
			string tags = await RunAsync("git", "-C", gitRepository, "for-each-ref", "--format=%(refname:short)", "refs/tags").ConfigureAwait(false);
			CollectionAssert.AreEquivalent(ExpectedRenamedTag, tags.Split('\n', StringSplitOptions.RemoveEmptyEntries));

			// With refs/heads/feature alone, the name resolves without git warning that it is ambiguous
			ProcessResult revParse = await ProcessRunner.RunCommandAsync("git", ["-C", gitRepository, "rev-parse", "feature"], TestContext.CancellationToken).ConfigureAwait(false);
			Assert.AreEqual(0, revParse.ExitCode, revParse.StandardError);
			Assert.DoesNotContain("ambiguous", revParse.StandardError);
		}
		finally
		{
			DeleteDirectory(directory);
		}
	}

	[TestMethod]
	public async Task MigrateAsync_BranchCopiedFromAnExcludedBranch_LeavesNoGitSvnRevisionRef()
	{
		await AssertSvnToolsAvailableAsync().ConfigureAwait(false);

		string directory = CreateTempDirectory();

		try
		{
			string svnRepository = Path.Combine(directory, "svn");
			await CreateSvnRepositoryAsync(directory, svnRepository).ConfigureAwait(false);
			string url = SvnToGitMigrator.LocalPathToFileUrl(Path.GetFullPath(svnRepository));
			await RunAsync("svn", "copy", "--quiet", "-m", "Branch feature2 from feature", $"{url}/branches/feature", $"{url}/branches/feature2").ConfigureAwait(false);
			await RunAsync("svn", "copy", "--quiet", "-m", "Create the keep branch", $"{url}/trunk", $"{url}/branches/keep").ConfigureAwait(false);

			string gitRepository = Path.Combine(directory, "git");
			SvnToGitMigrator migrator = new(new SvnMigrationConfig
			{
				SvnRepositoryPath = svnRepository,
				GitRepositoryPath = gitRepository,
				ExcludeBranches = ["feature"],
			});

			MigrationResult result = await migrator.MigrateAsync(cancellationToken: TestContext.CancellationToken).ConfigureAwait(false);

			Assert.IsTrue(result.Success, string.Join(Environment.NewLine, result.Errors));
			string branches = await RunAsync("git", "-C", gitRepository, "for-each-ref", "--format=%(refname:short)", "refs/heads").ConfigureAwait(false);
			CollectionAssert.AreEquivalent(ExpectedBranchesWithoutExcluded, branches.Split('\n', StringSplitOptions.RemoveEmptyEntries));
		}
		finally
		{
			DeleteDirectory(directory);
		}
	}

	[TestMethod]
	public async Task MigrateAsync_CopiesFromOutsideTheLayout_LeaveNoGitSvnRevisionRefs()
	{
		await AssertSvnToolsAvailableAsync().ConfigureAwait(false);

		string directory = CreateTempDirectory();

		try
		{
			string svnRepository = Path.Combine(directory, "svn");
			await RunAsync("svnadmin", "create", svnRepository).ConfigureAwait(false);
			string url = SvnToGitMigrator.LocalPathToFileUrl(Path.GetFullPath(svnRepository));
			await RunAsync("svn", "mkdir", "--quiet", "-m", "Create the layout", $"{url}/trunk", $"{url}/trunk/sub", $"{url}/branches", $"{url}/tags", $"{url}/other").ConfigureAwait(false);
			await RunAsync("svn", "copy", "--quiet", "-m", "Branch a trunk subdirectory", $"{url}/trunk/sub", $"{url}/branches/subbranch").ConfigureAwait(false);
			await RunAsync("svn", "copy", "--quiet", "-m", "Tag a path outside the layout", $"{url}/other", $"{url}/tags/weird").ConfigureAwait(false);

			string gitRepository = Path.Combine(directory, "git");
			SvnToGitMigrator migrator = new(new SvnMigrationConfig
			{
				SvnRepositoryPath = svnRepository,
				GitRepositoryPath = gitRepository,
			});

			MigrationResult result = await migrator.MigrateAsync(cancellationToken: TestContext.CancellationToken).ConfigureAwait(false);

			Assert.IsTrue(result.Success, string.Join(Environment.NewLine, result.Errors));
			string branches = await RunAsync("git", "-C", gitRepository, "for-each-ref", "--format=%(refname:short)", "refs/heads").ConfigureAwait(false);
			CollectionAssert.AreEquivalent(ExpectedBranchesFromOutsideTheLayout, branches.Split('\n', StringSplitOptions.RemoveEmptyEntries));
			string tags = await RunAsync("git", "-C", gitRepository, "for-each-ref", "--format=%(refname:short)", "refs/tags").ConfigureAwait(false);
			CollectionAssert.AreEquivalent(ExpectedTagsFromOutsideTheLayout, tags.Split('\n', StringSplitOptions.RemoveEmptyEntries));
			Assert.IsTrue(
				result.Warnings.Any(warning => warning.Contains("subbranch@", StringComparison.Ordinal)),
				$"skipping git-svn's revision refs should be reported: {string.Join(Environment.NewLine, result.Warnings)}");
		}
		finally
		{
			DeleteDirectory(directory);
		}
	}

	private static readonly string[] ExpectedBranchesWithoutExcluded = ["master", "feature2", "keep"];

	private static readonly string[] ExpectedBranchesFromOutsideTheLayout = ["master", "subbranch"];

	private static readonly string[] ExpectedTagsFromOutsideTheLayout = ["weird"];

	private static readonly string[] ExpectedRenamedTag = ["svn-feature"];

	private static readonly string[] ExpectedSanitizedBranches = ["master", "feature", "my-feature"];

	private static readonly string[] ExpectedSanitizedTags = ["release-2"];

	/// <summary>
	/// Creates an SVN repository at <paramref name="svnRepository"/> with the standard layout, a
	/// <c>readme.txt</c> committed to trunk, and a <c>feature</c> branch copied from trunk.
	/// </summary>
	private static async Task CreateSvnRepositoryAsync(string directory, string svnRepository)
	{
		await RunAsync("svnadmin", "create", svnRepository).ConfigureAwait(false);
		string url = SvnToGitMigrator.LocalPathToFileUrl(Path.GetFullPath(svnRepository));

		await RunAsync("svn", "mkdir", "--quiet", "-m", "Create the standard layout", $"{url}/trunk", $"{url}/branches", $"{url}/tags").ConfigureAwait(false);

		string source = Path.Combine(directory, "source");
		Directory.CreateDirectory(source);
		await File.WriteAllTextAsync(Path.Combine(source, "readme.txt"), "hello").ConfigureAwait(false);
		await RunAsync("svn", "import", "--quiet", "-m", "Add readme", source, $"{url}/trunk").ConfigureAwait(false);

		await RunAsync("svn", "copy", "--quiet", "-m", "Create the feature branch", $"{url}/trunk", $"{url}/branches/feature").ConfigureAwait(false);
	}

	/// <summary>
	/// Writes an authors file that maps every SVN author to <c>Mapped Author</c>, so a test can tell whether a
	/// migration used it
	/// </summary>
	private static async Task<string> WriteAuthorsFileAsync(string directory)
	{
		string svnAuthors = await RunAsync("svn", "log", "--quiet", "--xml", SvnToGitMigrator.LocalPathToFileUrl(Path.GetFullPath(Path.Combine(directory, "svn")))).ConfigureAwait(false);
		IEnumerable<string> authors = System.Xml.Linq.XDocument.Parse(svnAuthors).Descendants("author").Select(author => author.Value).Distinct();
		string authorsFile = Path.Combine(directory, "authors.txt");
		await File.WriteAllLinesAsync(authorsFile, authors.Select(author => $"{author} = Mapped Author <mapped@example.com>")).ConfigureAwait(false);
		return authorsFile;
	}

	/// <summary>
	/// Asserts that <paramref name="gitRepository"/> holds what a migration with no svn.* config and no authors
	/// file makes of <see cref="CreateSvnRepositoryAsync"/>'s repository with a tag <c>v1</c>
	/// </summary>
	private static async Task AssertMigratedAsWithACleanConfigAsync(string gitRepository)
	{
		Assert.AreEqual("hello", (await File.ReadAllTextAsync(Path.Combine(gitRepository, "readme.txt")).ConfigureAwait(false)).Trim(), "trunk should be checked out");

		string branches = await RunAsync("git", "-C", gitRepository, "for-each-ref", "--format=%(refname:short)", "refs/heads").ConfigureAwait(false);
		Assert.Contains("feature", branches);
		string tags = await RunAsync("git", "-C", gitRepository, "tag", "--list").ConfigureAwait(false);
		Assert.Contains("v1", tags);

		string authors = await RunAsync("git", "-C", gitRepository, "log", "--all", "--format=%an").ConfigureAwait(false);
		Assert.DoesNotContain("Mapped Author", authors, "no authors file was chosen, so none should be used");
		ProcessResult authorsConfig = await ProcessRunner.RunCommandAsync("git", ["-C", gitRepository, "config", "--local", "--get", "svn.authorsfile"]).ConfigureAwait(false);
		Assert.AreNotEqual(0, authorsConfig.ExitCode, $"svn.authorsfile should not be written to the new repository: {authorsConfig.StandardOutput}");
	}

	private static async Task AssertSvnToolsAvailableAsync()
	{
		await AssertToolAvailableAsync("svnadmin", "--version", "--quiet").ConfigureAwait(false);
		await AssertToolAvailableAsync("svn", "--version", "--quiet").ConfigureAwait(false);
		await AssertToolAvailableAsync("git", "svn", "--version").ConfigureAwait(false);
	}

	private static async Task AssertToolAvailableAsync(string fileName, params string[] arguments)
	{
		ProcessResult? result = null;
		try
		{
			result = await ProcessRunner.RunCommandAsync(fileName, arguments).ConfigureAwait(false);
		}
		catch (Win32Exception)
		{
			// The executable is not installed
		}

		if (result is not { ExitCode: 0 })
		{
			Assert.Inconclusive($"{fileName} {string.Join(' ', arguments)} is not available, so the SVN integration test cannot run.");
		}
	}

	private static async Task<string> RunAsync(string fileName, params string[] arguments)
	{
		ProcessResult result = await ProcessRunner.RunCommandAsync(fileName, arguments).ConfigureAwait(false);
		Assert.AreEqual(0, result.ExitCode, $"{fileName} {string.Join(' ', arguments)}: {result.StandardError}");
		return result.StandardOutput;
	}

	/// <summary>
	/// Deletes a directory that may hold git or SVN repositories, whose files are marked read-only.
	/// </summary>
	private static void DeleteDirectory(string directory)
	{
		foreach (string file in Directory.EnumerateFiles(directory, "*", SearchOption.AllDirectories))
		{
			File.SetAttributes(file, FileAttributes.Normal);
		}

		Directory.Delete(directory, recursive: true);
	}

	private static string CreateTempDirectory()
	{
		string directory = Path.Combine(Path.GetTempPath(), $"svntogit-{Guid.NewGuid():N}");
		Directory.CreateDirectory(directory);
		return directory;
	}
}
