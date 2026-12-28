// Copyright (c) 2023-2026 ktsu-dev contributors

namespace ktsu.SvnToGit.Core;

using System.Collections.ObjectModel;

/// <summary>
/// Configuration for SVN repository migration
/// </summary>
public record SvnMigrationConfig
{
	/// <summary>
	/// Path to the SVN repository
	/// </summary>
	public required string SvnRepositoryPath { get; init; }

	/// <summary>
	/// Path where the Git repository will be created. It must not exist, or must be an empty directory
	/// </summary>
	public required string GitRepositoryPath { get; init; }

	/// <summary>
	/// Authors file path for mapping SVN users to Git users
	/// </summary>
	public string? AuthorsFile { get; init; }

	/// <summary>
	/// Whether to preserve empty directories, by passing <c>--preserve-empty-dirs</c> to <c>git svn clone</c>.
	/// Off by default: git-svn's support for it fails the clone with <c>Failed to strip path</c> once a
	/// directory has lost its last file and trunk has a later commit
	/// </summary>
	public bool PreserveEmptyDirectories { get; init; }

	/// <summary>
	/// Tags to exclude from migration
	/// </summary>
	public Collection<string> ExcludeTags { get; init; } = [];

	/// <summary>
	/// Branches to exclude from migration
	/// </summary>
	public Collection<string> ExcludeBranches { get; init; } = [];
}

