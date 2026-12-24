// Copyright (c) 2023-2026 ktsu-dev contributors

namespace ktsu.SvnToGit.Test;

using ktsu.SvnToGit.Cli;
using ktsu.SvnToGit.Core;

/// <summary>
/// Tests that an SVN repository can be given as a URL on a server, as git-svn expects, or as a local directory.
/// </summary>
[TestClass]
public class SvnRepositoryUrlTests
{
	[TestMethod]
	[DataRow("https://svn.example.com/repos/project")]
	[DataRow("http://svn.example.com/repos/project")]
	[DataRow("svn://svn.example.com/project")]
	[DataRow("svn+ssh://user@svn.example.com/project")]
	[DataRow("file:///srv/svn/project")]
	public void ValidateConfiguration_SvnUrl_ReportsNoRepositoryError(string repository)
	{
		SvnToGitMigrator migrator = new(new SvnMigrationConfig
		{
			SvnRepositoryPath = repository,
			GitRepositoryPath = Path.Combine(Path.GetTempPath(), "project-git"),
		});

		IReadOnlyList<string> errors = migrator.ValidateConfiguration();

		Assert.IsFalse(errors.Any(e => e.StartsWith("SVN repository", StringComparison.Ordinal)), string.Join(Environment.NewLine, errors));
	}

	[TestMethod]
	[DataRow("ftp://svn.example.com/project")]
	[DataRow("not-a-directory-that-exists")]
	public void ValidateConfiguration_NeitherUrlNorDirectory_ReportsRepositoryError(string path)
	{
		SvnToGitMigrator migrator = new(new SvnMigrationConfig
		{
			SvnRepositoryPath = path,
			GitRepositoryPath = Path.Combine(Path.GetTempPath(), "project-git"),
		});

		IReadOnlyList<string> errors = migrator.ValidateConfiguration();

		Assert.IsTrue(errors.Any(e => e.StartsWith("SVN repository", StringComparison.Ordinal) && e.Contains(path, StringComparison.Ordinal)));
	}

	[TestMethod]
	public void ResolveSvnUrl_SvnUrl_IsPassedThroughUnchanged()
	{
		Assert.AreEqual("svn://svn.example.com/project", SvnToGitMigrator.ResolveSvnUrl("svn://svn.example.com/project"));
	}

	[TestMethod]
	public void ResolveSvnUrl_ExistingLocalDirectory_BecomesFileUrl()
	{
		string directory = SvnRepositoryFixture.CreateRepositoryDirectory();

		try
		{
			string? url = SvnToGitMigrator.ResolveSvnUrl(directory);

			Assert.IsNotNull(url);
			Assert.StartsWith("file:///", url);
			Assert.AreEqual(Path.GetFullPath(directory), new Uri(url).LocalPath);
		}
		finally
		{
			Directory.Delete(directory, recursive: true);
		}
	}

	[TestMethod]
	public void ResolveSvnUrl_LocalDirectoryWithPercentEscapeInItsPath_EscapesThePercentSign()
	{
		string parent = SvnRepositoryFixture.CreateTempDirectory();

		try
		{
			string directory = Path.Combine(parent, "pc%41t", "repo");
			Directory.CreateDirectory(directory);
			File.WriteAllText(Path.Combine(directory, "format"), "5\n");
			Directory.CreateDirectory(Path.Combine(directory, "db"));

			string? url = SvnToGitMigrator.ResolveSvnUrl(directory);

			Assert.IsNotNull(url);
			Assert.Contains("/pc%2541t/repo", url);
			Assert.AreEqual(Path.GetFullPath(directory), new Uri(url).LocalPath);
		}
		finally
		{
			Directory.Delete(parent, recursive: true);
		}
	}

	[TestMethod]
	public void LocalPathToFileUrl_EscapesEachSegment()
	{
		string root = OperatingSystem.IsWindows() ? @"C:\" : "/";
		string path = Path.Combine(root, "svn", "my repo#1", "pc%41t");

		string url = SvnToGitMigrator.LocalPathToFileUrl(path);

		Assert.AreEqual(OperatingSystem.IsWindows() ? "file:///C:/svn/my%20repo%231/pc%2541t" : "file:///svn/my%20repo%231/pc%2541t", url);
	}

	[TestMethod]
	public void LocalPathToFileUrl_UncPath_UsesTheServerAsHost()
	{
		if (!OperatingSystem.IsWindows())
		{
			Assert.Inconclusive("UNC paths exist only on Windows.");
		}

		Assert.AreEqual("file://server/share/pc%2541t", SvnToGitMigrator.LocalPathToFileUrl(@"\\server\share\pc%41t"));
	}

	[TestMethod]
	public void ValidateConfiguration_SvnRepositoryDirectory_ReportsNoRepositoryError()
	{
		string directory = SvnRepositoryFixture.CreateRepositoryDirectory();

		try
		{
			IReadOnlyList<string> errors = ValidateWithSvnPath(directory);

			Assert.IsFalse(errors.Any(e => e.StartsWith("SVN repository", StringComparison.Ordinal)), string.Join(Environment.NewLine, errors));
		}
		finally
		{
			Directory.Delete(directory, recursive: true);
		}
	}

	[TestMethod]
	public void ValidateConfiguration_SvnWorkingCopy_ReportsWorkingCopyError()
	{
		string directory = SvnRepositoryFixture.CreateTempDirectory();
		Directory.CreateDirectory(Path.Combine(directory, ".svn"));

		try
		{
			IReadOnlyList<string> errors = ValidateWithSvnPath(directory);

			Assert.IsTrue(
				errors.Any(e => e.Contains("working copy", StringComparison.Ordinal) && e.Contains(directory, StringComparison.Ordinal)),
				string.Join(Environment.NewLine, errors));
			Assert.IsNull(SvnToGitMigrator.ResolveSvnUrl(directory));
		}
		finally
		{
			Directory.Delete(directory, recursive: true);
		}
	}

	[TestMethod]
	public void ValidateConfiguration_DirectoryWithoutRepositoryMarkers_ReportsNotARepository()
	{
		string directory = SvnRepositoryFixture.CreateTempDirectory();

		try
		{
			IReadOnlyList<string> errors = ValidateWithSvnPath(directory);

			Assert.IsTrue(
				errors.Any(e => e.Contains("not an SVN repository", StringComparison.Ordinal) && e.Contains(directory, StringComparison.Ordinal)),
				string.Join(Environment.NewLine, errors));
			Assert.IsNull(SvnToGitMigrator.ResolveSvnUrl(directory));
		}
		finally
		{
			Directory.Delete(directory, recursive: true);
		}
	}

	[TestMethod]
	public async Task MigrateAsync_SvnWorkingCopy_FailsBeforeCreatingTheGitFolder()
	{
		string directory = SvnRepositoryFixture.CreateTempDirectory();
		Directory.CreateDirectory(Path.Combine(directory, ".svn"));
		string gitPath = Path.Combine(Path.GetTempPath(), $"svn-wc-git-{Guid.NewGuid():N}");

		try
		{
			SvnToGitMigrator migrator = new(new SvnMigrationConfig
			{
				SvnRepositoryPath = directory,
				GitRepositoryPath = gitPath,
			});

			MigrationResult result = await migrator.MigrateAsync(cancellationToken: TestContext.CancellationToken).ConfigureAwait(false);

			Assert.IsFalse(result.Success);
			Assert.IsFalse(Directory.Exists(gitPath));
		}
		finally
		{
			Directory.Delete(directory, recursive: true);
		}
	}

	public TestContext TestContext { get; set; } = null!;

	private static IReadOnlyList<string> ValidateWithSvnPath(string svnPath) =>
		new SvnToGitMigrator(new SvnMigrationConfig
		{
			SvnRepositoryPath = svnPath,
			GitRepositoryPath = Path.Combine(Path.GetTempPath(), "project-git"),
		}).ValidateConfiguration();

	[TestMethod]
	public void DefaultGitPath_ServerUrl_IsNamedAfterTheLastSegment()
	{
		Assert.AreEqual(Path.Combine(".", "some-project-git"), SvnToGitCli.DefaultGitPath("https://svn.apache.org/repos/asf/some-project/"));
	}

	[TestMethod]
	public void DefaultGitPath_LocalPath_IsBesideTheRepository()
	{
		string repository = Path.Combine(Path.GetTempPath(), "repos", "project");

		Assert.AreEqual(Path.Combine(Path.GetTempPath(), "repos", "project-git"), SvnToGitCli.DefaultGitPath(repository));
	}

	[TestMethod]
	[DataRow(".", DisplayName = "Current directory")]
	[DataRow("./", DisplayName = "Current directory with a trailing separator")]
	public void DefaultGitPath_CurrentDirectory_IsBesideTheCurrentDirectory(string svnPath)
	{
		string current = Path.TrimEndingDirectorySeparator(Directory.GetCurrentDirectory());
		string expected = Path.Combine(Path.GetDirectoryName(current)!, Path.GetFileName(current) + "-git");

		Assert.AreEqual(expected, SvnToGitCli.DefaultGitPath(svnPath));
	}

	[TestMethod]
	public void DefaultGitPath_ParentDirectory_IsBesideTheParentDirectory()
	{
		string parent = Path.TrimEndingDirectorySeparator(Path.GetFullPath(".."));
		string expected = Path.Combine(Path.GetDirectoryName(parent)!, Path.GetFileName(parent) + "-git");

		Assert.AreEqual(expected, SvnToGitCli.DefaultGitPath(".."));
	}

	[TestMethod]
	public void ValidateConfiguration_AuthorsFileWithByteOrderMark_ReportsIt()
	{
		string authorsFile = WriteAuthorsFile([0xEF, 0xBB, 0xBF, .. "root = Root User <root@example.com>\n"u8]);

		try
		{
			IReadOnlyList<string> errors = ValidateWithAuthorsFile(authorsFile);

			string error = errors.Single(e => e.StartsWith("Authors file", StringComparison.Ordinal));
			Assert.Contains("byte order mark", error);
			Assert.Contains(authorsFile, error);
		}
		finally
		{
			File.Delete(authorsFile);
		}
	}

	[TestMethod]
	public void ValidateConfiguration_AuthorsFileWithMalformedLine_ReportsItsLineNumber()
	{
		string authorsFile = WriteAuthorsFile("# mappings\n\nalice = Alice A <alice@example.com>\r\nroot = Root User root@example.com\n(no author) = Nobody <nobody@example.com>\n"u8.ToArray());

		try
		{
			IReadOnlyList<string> errors = ValidateWithAuthorsFile(authorsFile);

			string[] authorsErrors = [.. errors.Where(e => e.StartsWith("Authors file", StringComparison.Ordinal))];
			Assert.HasCount(1, authorsErrors, string.Join(Environment.NewLine, errors));
			Assert.Contains("line 4", authorsErrors[0]);
			Assert.Contains("root = Root User root@example.com", authorsErrors[0]);
		}
		finally
		{
			File.Delete(authorsFile);
		}
	}

	[TestMethod]
	public void ValidateConfiguration_WellFormedAuthorsFile_ReportsNoAuthorsError()
	{
		string authorsFile = WriteAuthorsFile("alice = Alice A <alice@example.com>\n(no author) = Nobody <nobody@example.com>\n"u8.ToArray());

		try
		{
			IReadOnlyList<string> errors = ValidateWithAuthorsFile(authorsFile);

			Assert.IsFalse(errors.Any(e => e.StartsWith("Authors file", StringComparison.Ordinal)), string.Join(Environment.NewLine, errors));
		}
		finally
		{
			File.Delete(authorsFile);
		}
	}

	private static string WriteAuthorsFile(byte[] content)
	{
		string path = Path.Combine(Path.GetTempPath(), $"authors-{Guid.NewGuid():N}.txt");
		File.WriteAllBytes(path, content);
		return path;
	}

	private static IReadOnlyList<string> ValidateWithAuthorsFile(string authorsFile) =>
		new SvnToGitMigrator(new SvnMigrationConfig
		{
			SvnRepositoryPath = "https://svn.example.com/repos/project",
			GitRepositoryPath = Path.Combine(Path.GetTempPath(), "project-git"),
			AuthorsFile = authorsFile,
		}).ValidateConfiguration();
}
