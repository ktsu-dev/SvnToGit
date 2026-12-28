// Copyright (c) 2023-2026 ktsu-dev contributors

namespace ktsu.SvnToGit.Core;

using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

/// <summary>
/// Main class for migrating SVN repositories to Git
/// </summary>
public class SvnToGitMigrator
{
	private readonly SvnMigrationConfig _config;
	private readonly Func<string, IEnumerable<string>, CancellationToken, Task<ProcessResult>> _runCommand;
	private readonly Func<string, IEnumerable<string>, Action<string>, CancellationToken, Task<ProcessResult>> _runStreamingCommand;

	// Starting git-svn loads Perl, which is slow on Windows, and validation runs again at the start of
	// MigrateAsync, so each migrator asks git-svn whether it is installed only once
	private bool? _gitSvnAvailable;

	/// <summary>
	/// Initializes a new instance of the <see cref="SvnToGitMigrator"/> class
	/// </summary>
	/// <param name="config">Migration configuration</param>
	public SvnToGitMigrator(SvnMigrationConfig config)
		: this(config, (fileName, arguments, onLine, cancellationToken) => ProcessRunner.RunCommandAsync(fileName, arguments, onLine, cancellationToken))
	{
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="SvnToGitMigrator"/> class with the command runner it
	/// uses to invoke git, so tests can substitute one that reports a failure
	/// </summary>
	/// <param name="config">Migration configuration</param>
	/// <param name="runCommand">Runs an executable with the given arguments</param>
	internal SvnToGitMigrator(SvnMigrationConfig config, Func<string, IEnumerable<string>, CancellationToken, Task<ProcessResult>> runCommand)
		: this(config, (fileName, arguments, _, cancellationToken) => runCommand(fileName, arguments, cancellationToken))
	{
	}

	/// <summary>
	/// Initializes a new instance of the <see cref="SvnToGitMigrator"/> class with a command runner that
	/// hands each line of standard output to a callback as it arrives, which the clone uses to report
	/// the revisions git-svn has fetched
	/// </summary>
	/// <param name="config">Migration configuration</param>
	/// <param name="runCommand">Runs an executable with the given arguments, reporting each line of its standard output</param>
	internal SvnToGitMigrator(SvnMigrationConfig config, Func<string, IEnumerable<string>, Action<string>, CancellationToken, Task<ProcessResult>> runCommand)
	{
		_config = config;
		_runStreamingCommand = runCommand;
		_runCommand = (fileName, arguments, cancellationToken) => runCommand(fileName, arguments, static _ => { }, cancellationToken);
	}

	/// <summary>
	/// Validates the migration configuration
	/// </summary>
	/// <returns>List of validation errors, empty if valid</returns>
	/// <remarks>Whether git-svn is installed is checked on the first call only, and remembered for this migrator.</remarks>
	public IReadOnlyList<string> ValidateConfiguration()
	{
		List<string> errors = [];

		if (string.IsNullOrWhiteSpace(_config.SvnRepositoryPath))
		{
			errors.Add("SVN repository path is required");
		}
		else if (LocalSvnRepositoryProblem(_config.SvnRepositoryPath) is string problem)
		{
			errors.Add(problem);
		}
		else if (ResolveSvnUrl(_config.SvnRepositoryPath) is null)
		{
			errors.Add($"SVN repository must be an http://, https://, svn://, svn+ssh:// or file:// URL, or the directory of a local SVN repository: {_config.SvnRepositoryPath}");
		}

		if (string.IsNullOrWhiteSpace(_config.GitRepositoryPath))
		{
			errors.Add("Git repository path is required");
		}
		else if (StartsWithLiteralTilde(_config.GitRepositoryPath))
		{
			// Nothing expands ~ here: the directory would be created as a folder named "~" under the working directory
			errors.Add($"Git repository path starts with ~, which is not expanded to the home directory: {_config.GitRepositoryPath}");
		}
		else if (File.Exists(_config.GitRepositoryPath))
		{
			errors.Add($"Git repository path is an existing file, not a directory: {_config.GitRepositoryPath}");
		}
		else if (Directory.Exists(_config.GitRepositoryPath) && Directory.EnumerateFileSystemEntries(_config.GitRepositoryPath).Any())
		{
			// git svn clone does not refuse an existing target: it adds its remote to a Git repository there,
			// imports into it and switches its working tree, or leaves a half-made .git in a plain folder
			errors.Add($"Git repository path must not exist or must be an empty directory: {_config.GitRepositoryPath}");
		}

		if (_config.AuthorsFile is { } authorsFile && !string.IsNullOrWhiteSpace(authorsFile))
		{
			if (!File.Exists(authorsFile))
			{
				errors.Add($"Authors file does not exist: {authorsFile}");
			}
			else
			{
				errors.AddRange(AuthorsFileProblems(authorsFile));
			}
		}

		// Check if git-svn is available
		if (!(_gitSvnAvailable ??= IsGitSvnAvailable()))
		{
			errors.Add("git-svn is not available. Please install Git with SVN support");
		}

		return errors.AsReadOnly();
	}

	private static bool StartsWithLiteralTilde(string path) =>
		path == "~" || path.StartsWith("~/", StringComparison.Ordinal) || path.StartsWith("~\\", StringComparison.Ordinal);

	/// <summary>
	/// Reads an authors file the way git-svn will, and reports what it would silently ignore: a UTF-8 byte
	/// order mark, which becomes part of the first user name, and any line that isn't <c>svnuser = Full Name &lt;email&gt;</c>
	/// </summary>
	/// <param name="authorsFile">The authors file, which exists</param>
	/// <returns>One error for each problem, naming the line it is on</returns>
	internal static IEnumerable<string> AuthorsFileProblems(string authorsFile)
	{
		byte[] content;
		try
		{
			content = File.ReadAllBytes(authorsFile);
		}
		catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
		{
			return [$"Authors file could not be read: {authorsFile}: {ex.Message}"];
		}

		List<string> problems = [];
		const int utf8BomLength = 3;
		bool hasBom = content.Length >= utf8BomLength && content[0] == 0xEF && content[1] == 0xBB && content[2] == 0xBF;
		if (hasBom)
		{
			problems.Add($"Authors file starts with a UTF-8 byte order mark, which git-svn reads as part of the first user name. Save it as UTF-8 without a BOM: {authorsFile}");
		}

		int start = hasBom ? utf8BomLength : 0;
		string[] lines = Encoding.UTF8.GetString(content, start, content.Length - start).Split('\n');
		for (int i = 0; i < lines.Length; i++)
		{
			string line = lines[i].TrimEnd('\r');
			string trimmed = line.Trim();
			if (trimmed.Length > 0 && trimmed[0] != '#' && !IsAuthorsFileMapping(trimmed))
			{
				problems.Add($"Authors file line {i + 1} is not in the form svnuser = Full Name <email>, so git-svn would ignore it: {line}");
			}
		}

		return problems;
	}

	/// <summary>
	/// Whether a line is in the form git-svn's <c>load_authors</c> accepts,
	/// <c>^\s*([^=]+?)\s*=\s*(.+?)\s*&lt;(.*)&gt;\s*$</c>. It drops every other line without a word, then
	/// aborts the clone at the first commit whose author it has no mapping for, which can be hours in
	/// </summary>
	/// <param name="line">The line, without surrounding whitespace</param>
	/// <returns>True if git-svn would read a mapping from the line</returns>
	internal static bool IsAuthorsFileMapping(string line)
	{
		int equals = line.IndexOf('=');
		if (equals <= 0 || line[..equals].Trim().Length == 0)
		{
			return false;
		}

		string identity = line[(equals + 1)..].Trim();
		int emailStart = identity.IndexOf('<');
		return identity.Length > 0 && identity[^1] == '>'
			&& emailStart > 0
			&& identity[..emailStart].Trim().Length > 0;
	}

	/// <summary>
	/// Performs the SVN to Git migration
	/// </summary>
	/// <param name="progress">Progress callback</param>
	/// <param name="cancellationToken">Cancellation token</param>
	/// <returns>Migration result</returns>
	public async Task<MigrationResult> MigrateAsync(
		IProgress<MigrationProgress>? progress = null,
		CancellationToken cancellationToken = default)
	{
		IReadOnlyList<string> errors = ValidateConfiguration();
		if (errors.Count > 0)
		{
			return new MigrationResult(false, null, null)
			{
				Errors = [.. errors]
			};
		}

		try
		{
			// Phase 1: Initialization
			progress?.Report(new MigrationProgress("Initialization", "Preparing migration environment", 10, default, default));

			// Create output directory if it doesn't exist. Validation cannot rule out every unusable path
			// (a file further up the path, a location the user can't write to), so report those as a failed phase.
			try
			{
				Directory.CreateDirectory(_config.GitRepositoryPath);
			}
			catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
			{
				return Failed("Initialization", $"could not create {_config.GitRepositoryPath}: {ex.Message}");
			}

			// Phase 2: Clone SVN repository using git-svn
			progress?.Report(new MigrationProgress(CloningPhase, "Cloning SVN repository with git-svn", 30, default, default));

			GitCommandResult cloneResult = await CloneSvnRepositoryAsync(progress, cancellationToken).ConfigureAwait(false);
			if (!cloneResult.Success)
			{
				return Failed(CloningPhase, ExplainCloneFailure(cloneResult.StandardError));
			}

			// git svn clone --stdlayout exits 0 having imported nothing when the URL has no top-level
			// trunk/branches/tags, such as a flat repository or the trunk URL itself, so check for history
			if (!await HasCommitsAsync(cancellationToken).ConfigureAwait(false))
			{
				return Failed(CloningPhase, NoCommitsImportedError);
			}

			// Phase 3: Clean up git-svn references
			progress?.Report(new MigrationProgress("Cleanup", "Converting git-svn references to regular Git", 70, default, default));

			List<string> warnings = [];
			GitCommandResult cleanupResult = await CleanupGitSvnReferencesAsync(warnings, progress, cancellationToken).ConfigureAwait(false);
			if (!cleanupResult.Success)
			{
				return Failed("Cleanup", cleanupResult.StandardError, warnings);
			}

			// Phase 4: Finalization
			progress?.Report(new MigrationProgress("Finalization", "Finalizing repository", 90, default, default));

			// A failed git gc leaves a complete but unoptimized repository, so it is a warning rather than a failure
			GitCommandResult finalizeResult = await FinalizeRepositoryAsync(progress, cancellationToken).ConfigureAwait(false);
			if (!finalizeResult.Success)
			{
				warnings.Add($"Finalization: git gc failed: {finalizeResult.StandardError}");
			}

			progress?.Report(new MigrationProgress("Complete", "Migration completed successfully", 100, default, true));

			return new MigrationResult(true, _config.GitRepositoryPath, "SVN repository successfully migrated to Git with preserved history.")
			{
				Warnings = warnings.AsReadOnly()
			};
		}
		catch (OperationCanceledException)
		{
			return new MigrationResult(false, null, null)
			{
				Errors = ["Migration was cancelled"]
			};
		}
	}

	internal const string NoCommitsImportedError =
		"No commits were imported. The repository may not use the standard trunk/branches/tags layout, or the URL points inside it (e.g. at trunk).";

	/// <summary>
	/// What git-svn writes when its <c>--preserve-empty-dirs</c> support trips over a directory that lost
	/// its last file: it feeds a Git path back through its SVN-path stripping, so the trunk prefix is missing
	/// </summary>
	private const string PreserveEmptyDirsFailure = "Failed to strip path";

	/// <summary>
	/// Names <see cref="SvnMigrationConfig.PreserveEmptyDirectories"/> as the cause when the clone failed with
	/// git-svn's own <c>--preserve-empty-dirs</c> bug, since its error points at nothing the user can change
	/// </summary>
	/// <param name="standardError">The clone's error output</param>
	/// <returns>The error to report</returns>
	private string ExplainCloneFailure(string standardError) =>
		_config.PreserveEmptyDirectories && standardError.Contains(PreserveEmptyDirsFailure, StringComparison.Ordinal)
			? $"{standardError.TrimEnd()}\nThis is a git-svn bug in --preserve-empty-dirs, which fails once a directory has lost its last file. Migrate again with PreserveEmptyDirectories turned off (answer no to \"Preserve empty directories?\")."
			: standardError;

	/// <summary>
	/// The result of a migration that failed in <paramref name="phase"/>
	/// </summary>
	/// <param name="phase">The phase that failed</param>
	/// <param name="error">Why it failed</param>
	/// <param name="warnings">
	/// The warnings collected before the failure, such as a branch renamed during Cleanup, which explain what
	/// the half-converted repository left on disk holds
	/// </param>
	private static MigrationResult Failed(string phase, string error, IEnumerable<string>? warnings = null) =>
		new(false, null, null)
		{
			Errors = [$"{phase} failed: {error}"],
			Warnings = [.. warnings ?? []]
		};

	private bool IsGitSvnAvailable()
	{
		try
		{
			Task<ProcessResult> task = _runCommand("git", ["svn", "--version"], CancellationToken.None);
			task.Wait();
			return task.Result.ExitCode == 0;
		}
		catch (InvalidOperationException)
		{
			// Process failed to start
			return false;
		}
		catch (System.ComponentModel.Win32Exception)
		{
			// Git executable not found
			return false;
		}
		catch (FileNotFoundException)
		{
			// Git executable not found
			return false;
		}
		catch (AggregateException)
		{
			// Task.Wait() throws AggregateException
			return false;
		}
	}

	private async Task<GitCommandResult> CloneSvnRepositoryAsync(IProgress<MigrationProgress>? progress, CancellationToken cancellationToken)
	{
		// git svn clone reads svn.<option> from git config for every option it isn't given on the command line:
		// from the global and system config, and from a .git in its current directory. So run it from the new
		// repository's own directory, which Initialization made and validation found empty, and settle every
		// option the migration depends on. --prefix sets where the refs Cleanup converts are written, and -c,
		// which outranks every config file, keeps trunk checked out and uses only the authors file chosen here.
		// An empty value is what git-svn reads as unset.
		string gitRepositoryPath = Path.GetFullPath(_config.GitRepositoryPath);
		List<string> gitSvnArgs =
		[
			"-C",
			gitRepositoryPath,
			"-c",
			"svn.noCheckout=false",
			"-c",
			"svn.authorsFile=",
			"-c",
			"svn.authorsProg=",
			"svn",
			"clone",
			ResolveSvnUrl(_config.SvnRepositoryPath) ?? _config.SvnRepositoryPath,
			gitRepositoryPath,
			"--stdlayout",
			$"--prefix={GitSvnRemotePrefix}"
		];

		if (!string.IsNullOrWhiteSpace(_config.AuthorsFile))
		{
			// Resolved here, because git-svn runs from the new repository's directory, not the caller's
			gitSvnArgs.Add($"--authors-file={Path.GetFullPath(_config.AuthorsFile)}");
		}

		if (_config.PreserveEmptyDirectories)
		{
			gitSvnArgs.Add("--preserve-empty-dirs");
		}

		string? ignoreRefs = BuildIgnoreRefsRegex(_config.ExcludeBranches, _config.ExcludeTags);
		if (ignoreRefs is not null)
		{
			gitSvnArgs.Add($"--ignore-refs={ignoreRefs}");
		}

		// git-svn writes a line per revision it fetches. The clone is nearly the whole migration and can
		// take hours, so report each one; otherwise a slow clone and a hung one look the same
		int fetched = 0;
		void OnCloneOutput(string line)
		{
			if (progress is not null && ParseFetchedRevision(line) is (long revision, string gitRef))
			{
				fetched++;
				progress.Report(new MigrationProgress(CloningPhase, $"Fetched r{revision} ({gitRef})", 30, fetched, default));
			}
		}

		return await RunGitCommandAsync(gitSvnArgs, progress, cancellationToken, OnCloneOutput).ConfigureAwait(false);
	}

	/// <summary>
	/// Reads the revision and ref from a line git-svn writes as it fetches, such as
	/// <c>r3 = 7c470ea... (refs/remotes/origin/trunk)</c>
	/// </summary>
	/// <param name="line">A line of <c>git svn clone</c>'s standard output</param>
	/// <returns>The revision and ref, or <see langword="null"/> when the line reports no fetched revision</returns>
	internal static (long Revision, string GitRef)? ParseFetchedRevision(string line)
	{
		Ensure.NotNull(line);

		// r<digits> = <hex sha> (<ref>)
		int equals = line.IndexOf(" = ", StringComparison.Ordinal);
		int open = equals < 0 ? -1 : line.IndexOf(" (", equals + 3, StringComparison.Ordinal);
		if (line.Length == 0 || line[0] != 'r' || equals < 2 || open < 0 || line[^1] != ')')
		{
			return null;
		}

		string number = line[1..equals];
		string sha = line[(equals + 3)..open];
		string gitRef = line[(open + 2)..^1];

		return number.All(IsAsciiDigit)
			&& sha.Length > 0 && sha.All(IsLowerHexDigit)
			&& gitRef.Length > 0
			&& long.TryParse(number, NumberStyles.None, CultureInfo.InvariantCulture, out long revision)
			? (revision, gitRef)
			: null;
	}

	private static bool IsAsciiDigit(char c) => c is >= '0' and <= '9';

	private static bool IsLowerHexDigit(char c) => IsAsciiDigit(c) || c is >= 'a' and <= 'f';

	private async Task<GitCommandResult> CleanupGitSvnReferencesAsync(List<string> warnings, IProgress<MigrationProgress>? progress, CancellationToken cancellationToken)
	{
		// git-svn has already made a local branch from trunk, and a rerun or an SVN branch named after it
		// would collide, so know which names are taken before creating any
		List<string> localBranchesArgs = ["-C", _config.GitRepositoryPath, "for-each-ref", "--format=%(refname:short)", "refs/heads"];
		GitCommandResult localBranchesResult = await RunGitCommandAsync(localBranchesArgs, progress, cancellationToken).ConfigureAwait(false);
		if (!localBranchesResult.Success)
		{
			return localBranchesResult;
		}

		// Compared without case, because on NTFS and APFS refs/heads/Master is the same file as
		// refs/heads/master, and a clone of the result there could not hold both
		HashSet<string> takenBranchNames = new(
			RefLines(localBranchesResult.StandardOutput),
			StringComparer.OrdinalIgnoreCase);

		// Convert remote branches to local branches. List them with plumbing, because git branch -r follows
		// the user's color.ui and column.ui settings even when its output is not a terminal.
		List<string> branchesArgs = ["-C", _config.GitRepositoryPath, "for-each-ref", "--format=%(refname:lstrip=2)", RemoteRefsNamespace];
		GitCommandResult result = await RunGitCommandAsync(branchesArgs, progress, cancellationToken).ConfigureAwait(false);

		if (!result.Success)
		{
			return result;
		}

		// Parse remote refs. Trunk is already the checked-out branch, and is matched exactly, so a branch
		// whose name merely contains "trunk" is still migrated. The clone is always --stdlayout, so an
		// origin/git-svn ref here is a real SVN branch named git-svn, and is migrated like any other.
		List<string> gitSvnRefs = [.. RefLines(result.StandardOutput)
			.Where(line => line.StartsWith(GitSvnRemotePrefix, StringComparison.Ordinal))
			.Where(line => line is not TrunkRemoteRef)];

		// git-svn keeps history it could not attach to a branch or tag, such as the excluded branch another
		// was copied from, or a path outside the layout, under <name>@<revision>. Those are its plumbing,
		// not SVN branches or tags, and migrating one would bring back history the user excluded.
		foreach (string revisionRef in gitSvnRefs.Where(IsGitSvnRevisionRef))
		{
			warnings.Add($"Cleanup: git-svn's ref {SvnName(revisionRef[GitSvnRemotePrefix.Length..])} was not migrated, because it holds history git-svn could not attach to an SVN branch or tag");
		}

		List<string> remoteRefs = [.. gitSvnRefs
			.Where(line => !IsGitSvnRevisionRef(line))
			.Where(line => !IsExcludedRemoteRef(line))];

		List<string> branchRefs = [.. remoteRefs.Where(remoteRef => !IsTagRef(remoteRef))];
		List<string> tagRefs = [.. remoteRefs.Where(IsTagRef)];

		// Create every branch before any tag, so a tag is checked against the full set of branch names
		// whatever order the refs are listed in (origin/tags/* sorts before most branch names)
		List<(string RemoteRef, string SvnName, string Name)> branches = [.. branchRefs.Select(remoteRef =>
		{
			string svnName = SvnName(remoteRef[GitSvnRemotePrefix.Length..]);
			return (remoteRef, svnName, AllowedGitName(svnName, "branch", warnings));
		})];

		// Every branch's name is chosen before any is created, so a rename never takes the name of an SVN
		// branch listed after it, such as master's rename taking svn-master's (ktsu-dev/SvnToGit#139)
		List<string> branchNames = AssignBranchNames([.. branches.Select(branch => branch.Name)], takenBranchNames);

		for (int i = 0; i < branches.Count; i++)
		{
			(string remoteRef, string svnName, string name) = branches[i];
			string branchName = branchNames[i];
			if (branchName != name)
			{
				warnings.Add($"Cleanup: SVN branch {svnName} was migrated as {branchName}, because a branch named {name} already exists");
			}

			GitCommandResult refResult = await CreateBranchAsync(branchName, remoteRef, progress, cancellationToken).ConfigureAwait(false);
			if (!refResult.Success)
			{
				return refResult;
			}

			takenBranchNames.Add(branchName);
		}

		// A tag named like a branch would leave refs/heads/<name> and refs/tags/<name> side by side, which
		// git reports as ambiguous and refuses to push by name, so rename the tag. Its new name must not be
		// another branch's, nor another SVN tag's. Tags are compared without case like branches, because on
		// NTFS and APFS refs/tags/V1.0 is the same file as refs/tags/v1.0, so the second of two SVN tags that
		// differ only by case is renamed too.
		IEnumerable<string> tagNames = tagRefs.Select(remoteRef => GitRefName(SvnName(remoteRef[(GitSvnRemotePrefix.Length + TagsPrefix.Length)..])));
		HashSet<string> takenNames = new([.. takenBranchNames, .. tagNames], StringComparer.OrdinalIgnoreCase);
		HashSet<string> createdTagNames = new(StringComparer.OrdinalIgnoreCase);
		foreach (string remoteRef in tagRefs)
		{
			string svnName = SvnName(remoteRef[(GitSvnRemotePrefix.Length + TagsPrefix.Length)..]);
			string name = AllowedGitName(svnName, "tag", warnings);
			string tagName = name;
			if (takenBranchNames.Contains(name))
			{
				tagName = UnusedBranchName(name, takenNames);
				takenNames.Add(tagName);
				warnings.Add($"Cleanup: SVN tag {svnName} was migrated as tag {tagName}, because a branch named {name} already exists");
			}
			else if (createdTagNames.Contains(name))
			{
				string existing = createdTagNames.First(created => string.Equals(created, name, StringComparison.OrdinalIgnoreCase));
				tagName = UnusedBranchName(name, takenNames);
				takenNames.Add(tagName);
				warnings.Add($"Cleanup: SVN tag {svnName} was migrated as tag {tagName}, because a tag named {existing} already exists");
			}

			createdTagNames.Add(tagName);

			GitCommandResult refResult = await CreateTagAsync(tagName, remoteRef, progress, cancellationToken).ConfigureAwait(false);
			if (!refResult.Success)
			{
				return refResult;
			}
		}

		return result;
	}

	/// <summary>
	/// Whether <paramref name="remoteRef"/> is one of git-svn's <c>&lt;name&gt;@&lt;revision&gt;</c> refs, which hold
	/// history it could not attach to the branch or tag it tracks
	/// </summary>
	/// <param name="remoteRef">The remote ref, such as <c>origin/feature2@7</c> or <c>origin/tags/weird@3</c></param>
	internal static bool IsGitSvnRevisionRef(string remoteRef)
	{
		int at = remoteRef.LastIndexOf('@');
		return at > remoteRef.LastIndexOf('/') + 1
			&& at < remoteRef.Length - 1
			&& remoteRef[(at + 1)..].All(IsAsciiDigit);
	}

	/// <summary>
	/// Undoes git-svn's escaping of an SVN branch or tag name in its remote ref
	/// </summary>
	/// <remarks>
	/// git-svn percent-escapes every character that is illegal or special in a Git ref name, and <c>%</c> itself,
	/// so <c>branches/my feature</c> arrives as <c>origin/my%20feature</c>.
	/// </remarks>
	internal static string SvnName(string escapedName) => Uri.UnescapeDataString(escapedName);

	/// <summary>
	/// Returns <see cref="GitRefName"/> of <paramref name="svnName"/>, adding a warning when that differs from it
	/// </summary>
	/// <param name="svnName">The SVN branch or tag name</param>
	/// <param name="kind"><c>branch</c> or <c>tag</c></param>
	/// <param name="warnings">The migration's warnings</param>
	private static string AllowedGitName(string svnName, string kind, List<string> warnings)
	{
		string name = GitRefName(svnName);
		if (name != svnName)
		{
			string migratedAs = kind == "tag" ? $"tag {name}" : name;
			warnings.Add($"Cleanup: SVN {kind} {svnName} was migrated as {migratedAs}, because Git does not allow that name");
		}

		return name;
	}

	/// <summary>
	/// Turns an SVN branch or tag name into one Git accepts as a branch or tag, by replacing what
	/// <c>git check-ref-format --branch</c> rejects with <c>-</c>, or with <c>_</c> at the start of a name or component
	/// </summary>
	/// <returns><paramref name="svnName"/> itself when Git already allows it</returns>
	internal static string GitRefName(string svnName)
	{
		// Control characters, space, and ~ ^ : ? * [ \ are never allowed
		StringBuilder builder = new(svnName.Length);
		foreach (char c in svnName)
		{
			builder.Append(c < ' ' || c == '\x7f' || " ~^:?*[\\".Contains(c, StringComparison.Ordinal) ? '-' : c);
		}

		// Nor @{, or two dots in a row. StringBuilder.Replace is ordinal, and is there on every target framework.
		builder.Replace("@{", "-{");
		while (builder.ToString().Contains("..", StringComparison.Ordinal))
		{
			builder.Replace("..", "-.");
		}

		string name = builder.ToString();

		// Nor an empty component, one starting with a dot, or one ending in .lock
		IEnumerable<string> components = name.Split('/', StringSplitOptions.RemoveEmptyEntries)
			.Select(component => component.StartsWith('.') ? $"_{component[1..]}" : component)
			.Select(component => component.EndsWith(".lock", StringComparison.Ordinal) ? $"{component[..^".lock".Length]}-lock" : component);
		name = string.Join("/", components);

		// Nor a name ending in a dot, or the name @
		if (name.EndsWith('.'))
		{
			name = $"{name[..^1]}-";
		}

		if (name is "" or "@")
		{
			return "_";
		}

		// Nor the name HEAD: git branch rejects it, and a tag named HEAD is shadowed by the repository's HEAD
		if (name == "HEAD")
		{
			return "_HEAD";
		}

		// git branch and git tag would read a name starting with - as an option
		return name.StartsWith('-') ? $"_{name[1..]}" : name;
	}

	/// <summary>
	/// Chooses the Git name of each SVN branch. A branch keeps its own name unless a local branch or an
	/// earlier SVN branch has it (compared without case); the rest are renamed with
	/// <see cref="UnusedBranchName"/>, avoiding the local branches and every SVN branch's name, so a rename
	/// never takes the name of an SVN branch that comes later in the list.
	/// </summary>
	/// <param name="names">The branches' Git names, in the order they are listed.</param>
	/// <param name="localBranchNames">The names of the branches that already exist.</param>
	/// <returns>The name to create each branch under, in the same order as <paramref name="names"/>.</returns>
	internal static List<string> AssignBranchNames(IReadOnlyList<string> names, IEnumerable<string> localBranchNames)
	{
		HashSet<string> taken = new(localBranchNames, StringComparer.OrdinalIgnoreCase);
		string?[] assigned = new string?[names.Count];

		// First every branch whose own name is free takes it. After this every SVN name is in taken,
		// either because its branch took it or because something already had it.
		for (int i = 0; i < names.Count; i++)
		{
			if (taken.Add(names[i]))
			{
				assigned[i] = names[i];
			}
		}

		for (int i = 0; i < names.Count; i++)
		{
			if (assigned[i] is null)
			{
				string renamed = UnusedBranchName(names[i], taken);
				taken.Add(renamed);
				assigned[i] = renamed;
			}
		}

		return [.. assigned.Select(name => name!)];
	}

	/// <summary>
	/// Returns <paramref name="name"/>, or when that is taken the first free <c>svn-</c>-prefixed variant of it
	/// </summary>
	internal static string UnusedBranchName(string name, ICollection<string> takenNames)
	{
		if (!takenNames.Contains(name))
		{
			return name;
		}

		string candidate = $"svn-{name}";
		int suffix = 2;
		while (takenNames.Contains(candidate))
		{
			candidate = $"svn-{name}-{suffix}";
			suffix++;
		}

		return candidate;
	}

	private async Task<GitCommandResult> CreateBranchAsync(string branchName, string remoteRef, IProgress<MigrationProgress>? progress, CancellationToken cancellationToken)
	{
		// git branch creates the ref without checking it out, so HEAD stays on the trunk branch git-svn set up
		List<string> createBranchArgs = ["-C", _config.GitRepositoryPath, "branch", branchName, remoteRef];
		GitCommandResult branchResult = await RunGitCommandAsync(createBranchArgs, progress, cancellationToken).ConfigureAwait(false);
		return branchResult.Success
			? branchResult
			: branchResult with { StandardError = $"could not create branch {branchName}: {branchResult.StandardError}" };
	}

	private async Task<GitCommandResult> CreateTagAsync(string tagName, string remoteRef, IProgress<MigrationProgress>? progress, CancellationToken cancellationToken)
	{
		// An SVN tag is a copy, which git-svn records as a commit on top of the copied revision. When
		// that commit changes nothing, tag the revision it copied, as the usual git-svn idiom does.
		string target = await EmptyCopySourceAsync(remoteRef, cancellationToken).ConfigureAwait(false) ?? remoteRef;

		// Override tag.gpgSign, which turns a plain `git tag` into a signed annotated tag that needs a message
		List<string> createTagArgs = ["-c", "tag.gpgSign=false", "-C", _config.GitRepositoryPath, "tag", tagName, target];
		GitCommandResult tagResult = await RunGitCommandAsync(createTagArgs, progress, cancellationToken).ConfigureAwait(false);
		return tagResult.Success
			? tagResult
			: tagResult with { StandardError = $"could not create tag {tagName}: {tagResult.StandardError}" };
	}

	/// <summary>
	/// The parent of <paramref name="commitRef"/> with the same tree, meaning the commit only records the
	/// SVN copy of that parent and adds no change of its own, or <see langword="null"/> when there is none
	/// </summary>
	/// <remarks>
	/// A tag that was deleted and copied again is recorded as a merge whose first parent is the deleted
	/// tag's commit and whose later parent is the revision it was copied from, so a later parent is
	/// preferred: the first parent would pull the deleted tag's history into the tag.
	/// </remarks>
	private async Task<string?> EmptyCopySourceAsync(string commitRef, CancellationToken cancellationToken)
	{
		// Asked directly rather than through RunGitCommandAsync: a failure here is an answer, not an error to report
		ProcessResult commit = await _runCommand(
			"git",
			["-C", _config.GitRepositoryPath, "log", "-1", "--format=%T%n%P", commitRef],
			cancellationToken).ConfigureAwait(false);

		string[] lines = [.. commit.StandardOutput.Split(LineBreaks, StringSplitOptions.RemoveEmptyEntries)];
		if (commit.ExitCode != 0 || lines.Length != 2)
		{
			return null;
		}

		string tree = lines[0];
		string[] parents = lines[1].Split(' ', StringSplitOptions.RemoveEmptyEntries);
		ProcessResult parentTrees = await _runCommand(
			"git",
			["-C", _config.GitRepositoryPath, "log", "--no-walk=unsorted", "--format=%H %T", .. parents],
			cancellationToken).ConfigureAwait(false);

		if (parentTrees.ExitCode != 0)
		{
			return null;
		}

		string[] matching = [.. parentTrees.StandardOutput.Split(LineBreaks, StringSplitOptions.RemoveEmptyEntries)
			.Select(line => line.Split(' '))
			.Where(fields => fields.Length == 2 && fields[1] == tree)
			.Select(fields => fields[0])];

		return matching.Length == 0
			? null
			: matching.FirstOrDefault(parent => parent != parents[0]) ?? matching[0];
	}

	/// <summary>
	/// Whether the cloned repository's HEAD resolves to a commit
	/// </summary>
	private async Task<bool> HasCommitsAsync(CancellationToken cancellationToken)
	{
		// Asked directly rather than through RunGitCommandAsync: an unborn HEAD makes this fail, which is
		// an answer, not an error to report
		ProcessResult head = await _runCommand(
			"git",
			["-C", _config.GitRepositoryPath, "rev-parse", "--verify", "-q", "HEAD"],
			cancellationToken).ConfigureAwait(false);

		return head.ExitCode == 0;
	}

	private async Task<GitCommandResult> FinalizeRepositoryAsync(IProgress<MigrationProgress>? progress, CancellationToken cancellationToken)
	{
		// Run git gc to clean up the repository
		List<string> gcArgs = ["-C", _config.GitRepositoryPath, "gc", "--aggressive"];
		return await RunGitCommandAsync(gcArgs, progress, cancellationToken).ConfigureAwait(false);
	}

	private async Task<GitCommandResult> RunGitCommandAsync(
		IEnumerable<string> arguments,
		IProgress<MigrationProgress>? progress,
		CancellationToken cancellationToken,
		Action<string>? onOutputLine = null)
	{
		try
		{
			ProcessResult result = onOutputLine is null
				? await _runCommand("git", arguments, cancellationToken).ConfigureAwait(false)
				: await _runStreamingCommand("git", arguments, onOutputLine, cancellationToken).ConfigureAwait(false);

			if (result.ExitCode != 0)
			{
				// git svn writes its routine chatter to stderr too, so report only the part that explains the failure.
				// The progress report keeps the full stderr for diagnostics.
				string error = SummarizeGitError(result.StandardError);
				progress?.Report(new MigrationProgress(ErrorPhase, $"Git command failed: {FirstLine(error)}", 0, default, default)
				{
					Errors = [result.StandardError]
				});

				return new GitCommandResult
				{
					Success = false,
					StandardOutput = result.StandardOutput,
					StandardError = error
				};
			}

			return new GitCommandResult
			{
				Success = true,
				StandardOutput = result.StandardOutput,
				StandardError = result.StandardError
			};
		}
		catch (InvalidOperationException ex)
		{
			progress?.Report(new MigrationProgress(ErrorPhase, $"Failed to execute git command: {ex.Message}", 0, default, default)
			{
				Errors = [ex.Message]
			});

			return new GitCommandResult
			{
				Success = false,
				StandardOutput = string.Empty,
				StandardError = ex.Message
			};
		}
		catch (System.ComponentModel.Win32Exception ex)
		{
			progress?.Report(new MigrationProgress(ErrorPhase, $"Git executable not found: {ex.Message}", 0, default, default)
			{
				Errors = [ex.Message]
			});

			return new GitCommandResult
			{
				Success = false,
				StandardOutput = string.Empty,
				StandardError = ex.Message
			};
		}
		catch (FileNotFoundException ex)
		{
			progress?.Report(new MigrationProgress(ErrorPhase, $"Git executable not found: {ex.Message}", 0, default, default)
			{
				Errors = [ex.Message]
			});

			return new GitCommandResult
			{
				Success = false,
				StandardOutput = string.Empty,
				StandardError = ex.Message
			};
		}
	}

	/// <summary>
	/// The number of trailing stderr lines reported when a failed git command printed no
	/// <c>error:</c>, <c>fatal:</c> or <c>ERROR</c> line
	/// </summary>
	internal const int FallbackErrorLineCount = 5;

	/// <summary>
	/// Reduces a failed git command's stderr to the lines that explain the failure: those from the first
	/// <c>error:</c>, <c>fatal:</c> or <c>ERROR</c> line onward, or the last few lines when there is none.
	/// <c>hint:</c> lines and git-svn's branch-following progress are left out either way.
	/// </summary>
	/// <param name="standardError">Everything the command wrote to stderr</param>
	/// <returns>The lines to report, joined with newlines</returns>
	internal static string SummarizeGitError(string standardError)
	{
		string[] lines = [.. standardError
			.Split('\n')
			.Select(line => line.TrimEnd('\r'))
			.Where(line => line.Trim().Length > 0 && !IsGitChatter(line))];

		int first = Array.FindIndex(lines, IsGitErrorLine);
		IEnumerable<string> reported = first >= 0
			? lines.Skip(first)
			: lines.Skip(Math.Max(0, lines.Length - FallbackErrorLineCount));

		string summary = string.Join("\n", reported);
		return summary.Length > 0 ? summary : standardError.Trim();
	}

	private static bool IsGitErrorLine(string line)
	{
		string trimmed = line.TrimStart();
		return trimmed.StartsWith("error:", StringComparison.OrdinalIgnoreCase)
			|| trimmed.StartsWith("fatal:", StringComparison.OrdinalIgnoreCase)
			|| trimmed.StartsWith("ERROR", StringComparison.Ordinal);
	}

	private static bool IsGitChatter(string line)
	{
		string trimmed = line.TrimStart();
		return trimmed.StartsWith("hint:", StringComparison.Ordinal)
			|| trimmed.StartsWith("Found possible branch point:", StringComparison.Ordinal)
			|| trimmed.StartsWith("Found branch parent:", StringComparison.Ordinal)
			|| trimmed.StartsWith("Following parent with do_switch", StringComparison.Ordinal)
			|| trimmed.StartsWith("Successfully followed parent", StringComparison.Ordinal);
	}

	private static string FirstLine(string text)
	{
		int newline = text.IndexOf('\n', StringComparison.Ordinal);
		return newline < 0 ? text : text[..newline];
	}

	/// <summary>
	/// Builds the Perl regular expression that <c>git svn clone --ignore-refs</c> matches against the
	/// remote refs it would create, so excluded branches and tags are never fetched
	/// </summary>
	/// <param name="excludeBranches">Names of SVN branches to leave out</param>
	/// <param name="excludeTags">Names of SVN tags to leave out</param>
	/// <returns>The regular expression, or <see langword="null"/> when nothing is excluded</returns>
	internal static string? BuildIgnoreRefsRegex(IEnumerable<string> excludeBranches, IEnumerable<string> excludeTags)
	{
		List<string> alternatives = [
			.. ExclusionNames(excludeBranches).Select(Regex.Escape),
			.. ExclusionNames(excludeTags).Select(tag => $"tags/{Regex.Escape(tag)}"),
		];

		return alternatives.Count == 0
			? null
			: $"^refs/remotes/{GitSvnRemotePrefix}(?:{string.Join("|", alternatives)})$";
	}

	/// <summary>
	/// Whether a remote ref listed under <c>refs/remotes/origin/</c>, such as <c>origin/experimental</c> or
	/// <c>origin/tags/v1.0</c>, names a branch or tag the configuration excludes
	/// </summary>
	private bool IsExcludedRemoteRef(string remoteRef)
	{
		string name = SvnName(remoteRef[GitSvnRemotePrefix.Length..]);
		return name.StartsWith(TagsPrefix, StringComparison.Ordinal)
			? ExclusionNames(_config.ExcludeTags).Contains(name[TagsPrefix.Length..], StringComparer.Ordinal)
			: ExclusionNames(_config.ExcludeBranches).Contains(name, StringComparer.Ordinal);
	}

	/// <summary>
	/// Splits <c>git for-each-ref --format</c> output into its ref names, one per line
	/// </summary>
	/// <remarks>
	/// Only the line terminator is removed. <see cref="string.Trim()"/> would also strip a no-break or
	/// ideographic space that ends an SVN name, which git-svn leaves unescaped in the ref name, and the
	/// trimmed name would then name a ref that does not exist.
	/// </remarks>
	/// <param name="output">The command's standard output</param>
	internal static IEnumerable<string> RefLines(string output) =>
		output.Split('\n')
			.Select(line => line.TrimEnd('\r'))
			.Where(line => line.Length > 0);

	private static bool IsTagRef(string remoteRef) =>
		remoteRef[GitSvnRemotePrefix.Length..].StartsWith(TagsPrefix, StringComparison.Ordinal);

	private static IEnumerable<string> ExclusionNames(IEnumerable<string> names) =>
		names.Select(name => name.Trim()).Where(name => name.Length > 0);

	/// <summary>
	/// The prefix git-svn gives its remote refs by default since Git 2.0
	/// </summary>
	private const string GitSvnRemotePrefix = "origin/";

	private const string RemoteRefsNamespace = "refs/remotes/" + GitSvnRemotePrefix;

	private static readonly char[] LineBreaks = ['\r', '\n'];

	/// <summary>
	/// The phase reported while git svn clone fetches the SVN history
	/// </summary>
	private const string CloningPhase = "Cloning";

	/// <summary>
	/// The phase of the progress report sent when a git command fails
	/// </summary>
	private const string ErrorPhase = "Error";

	private const string TagsPrefix = "tags/";

	private const string TrunkRemoteRef = GitSvnRemotePrefix + "trunk";

	/// <summary>
	/// Resolves the configured SVN repository to the URL that git-svn expects
	/// </summary>
	/// <param name="svnRepositoryPath">An SVN URL, or the path of a local SVN repository</param>
	/// <returns>
	/// The URL unchanged when it has a scheme git-svn can reach, a <c>file://</c> URL for the directory of a local
	/// SVN repository, or <see langword="null"/> when it is neither
	/// </returns>
	internal static string? ResolveSvnUrl(string svnRepositoryPath)
	{
		if (IsUrl(svnRepositoryPath, out Uri? uri))
		{
			return SupportedSvnSchemes.Contains(uri.Scheme) ? svnRepositoryPath : null;
		}

		return Directory.Exists(svnRepositoryPath) && IsSvnRepositoryDirectory(svnRepositoryPath)
			? LocalPathToFileUrl(Path.GetFullPath(svnRepositoryPath))
			: null;
	}

	/// <summary>
	/// Builds the <c>file://</c> URL of an absolute local path, escaping every character of each segment
	/// </summary>
	/// <remarks>
	/// <see cref="Uri"/> treats a <c>%XX</c> already in a path as escaped and keeps it, so git-svn would decode
	/// <c>pc%41t</c> to <c>pcAt</c> and open a different directory. Escaping each segment turns <c>%</c> into <c>%25</c>.
	/// A Windows drive (<c>C:</c>) is kept as it is, and a UNC path's server becomes the URL's host.
	/// </remarks>
	/// <param name="fullPath">An absolute path, as <see cref="Path.GetFullPath(string)"/> returns</param>
	internal static string LocalPathToFileUrl(string fullPath)
	{
		// Only the platform's own separators: on Linux and macOS a backslash is an ordinary character in a name
		string path = fullPath.Replace(Path.DirectorySeparatorChar, '/').Replace(Path.AltDirectorySeparatorChar, '/');
		string host = string.Empty;
		if (path.StartsWith("//", StringComparison.Ordinal))
		{
			int hostEnd = path.IndexOf('/', 2);
			host = hostEnd < 0 ? path[2..] : path[2..hostEnd];
			path = hostEnd < 0 ? string.Empty : path[hostEnd..];
		}

		IEnumerable<string> segments = path.TrimStart('/').Split('/')
			.Select((segment, index) => index == 0 && IsWindowsDrive(segment) ? segment : Uri.EscapeDataString(segment));

		return $"file://{Uri.EscapeDataString(host)}/{string.Join("/", segments)}";
	}

	private static bool IsWindowsDrive(string segment) =>
		segment.Length == 2 && segment[1] == ':' && ((segment[0] is >= 'A' and <= 'Z') || (segment[0] is >= 'a' and <= 'z'));

	/// <summary>
	/// Explains why an existing local directory given as the SVN repository can't be opened by git-svn
	/// </summary>
	/// <remarks>
	/// git-svn opens a <c>file://</c> URL through Subversion's <c>ra_local</c> layer, which reads only a repository
	/// made by <c>svnadmin create</c>: a directory holding a <c>format</c> file and a <c>db</c> directory. A working copy
	/// from <c>svn checkout</c> holds a <c>.svn</c> directory instead.
	/// </remarks>
	/// <param name="svnRepositoryPath">The configured SVN repository</param>
	/// <returns>
	/// The validation error for a working copy or a directory that isn't an SVN repository, or <see langword="null"/>
	/// when the path is a URL, doesn't exist, or is the directory of an SVN repository
	/// </returns>
	internal static string? LocalSvnRepositoryProblem(string svnRepositoryPath)
	{
		if (IsUrl(svnRepositoryPath, out _) || !Directory.Exists(svnRepositoryPath) || IsSvnRepositoryDirectory(svnRepositoryPath))
		{
			return null;
		}

		return Directory.Exists(Path.Combine(svnRepositoryPath, ".svn"))
			? $"SVN repository is a working copy, not a repository: {svnRepositoryPath}. Give its repository URL instead, which `svn info --show-item repos-root-url` prints"
			: $"SVN repository directory is not an SVN repository (it has no format file and db directory): {svnRepositoryPath}";
	}

	private static bool IsSvnRepositoryDirectory(string directory) =>
		File.Exists(Path.Combine(directory, "format")) && Directory.Exists(Path.Combine(directory, "db"));

	// Require an explicit scheme, because a bare Unix path such as /srv/svn parses as an absolute file URI
	private static bool IsUrl(string svnRepositoryPath, [NotNullWhen(true)] out Uri? uri)
	{
		uri = null;
		return svnRepositoryPath.Contains("://", StringComparison.Ordinal)
			&& Uri.TryCreate(svnRepositoryPath, UriKind.Absolute, out uri);
	}

	private static readonly HashSet<string> SupportedSvnSchemes = new(StringComparer.OrdinalIgnoreCase)
	{
		"http", "https", "svn", "svn+ssh", "file",
	};

	private sealed record GitCommandResult
	{
		public required bool Success { get; init; }
		public required string StandardOutput { get; init; }
		public required string StandardError { get; init; }
	}
}
