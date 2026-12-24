# ktsu.SvnToGit

A guided .NET 10 CLI that migrates a Subversion repository to Git, wrapping `git svn` with an interactive Spectre.Console front-end.

[![License](https://img.shields.io/github/license/ktsu-dev/SvnToGit.svg?label=License&logo=nuget)](LICENSE.md)
[![NuGet Version](https://img.shields.io/nuget/v/ktsu.SvnToGit?label=Stable&logo=nuget)](https://nuget.org/packages/ktsu.SvnToGit)
[![NuGet Version](https://img.shields.io/nuget/vpre/ktsu.SvnToGit?label=Latest&logo=nuget)](https://nuget.org/packages/ktsu.SvnToGit)
[![NuGet Downloads](https://img.shields.io/nuget/dt/ktsu.SvnToGit?label=Downloads&logo=nuget)](https://nuget.org/packages/ktsu.SvnToGit)
[![GitHub commit activity](https://img.shields.io/github/commit-activity/m/ktsu-dev/SvnToGit?label=Commits&logo=github)](https://github.com/ktsu-dev/SvnToGit/commits/main)
[![GitHub contributors](https://img.shields.io/github/contributors/ktsu-dev/SvnToGit?label=Contributors&logo=github)](https://github.com/ktsu-dev/SvnToGit/graphs/contributors)
[![GitHub Actions Workflow Status](https://img.shields.io/github/actions/workflow/status/ktsu-dev/SvnToGit/dotnet.yml?branch=main&label=Build&logo=github)](https://github.com/ktsu-dev/SvnToGit/actions)

## What it does

`SvnToGit.Cli` is a menu-driven TUI that walks a user through:

1. **Clone** — runs `git svn clone <svn-path> <git-path> --stdlayout`, with optional `--authors-file` and `--preserve-empty-dirs`. Preserving empty directories is off by default, because git-svn's `--preserve-empty-dirs` fails the clone with `Failed to strip path` once a directory in the SVN history has lost its last file; when that happens with the option on, the error says so.
2. **Cleanup refs** — converts the remote `git-svn` branches into local Git branches and SVN tags into Git tags. A name that is already taken gets an `svn-` prefix with a warning: a branch named like an existing branch, or a tag named like a branch (such as `branches/1.0` and `tags/1.0`), so no name is left ambiguous. A name Git does not allow, such as `branches/my feature` or `tags/release 2`, has each disallowed character replaced with `-` (`my-feature`, `release-2`), also with a warning.
3. **Finalize** — runs `git gc --aggressive`.
4. **Report** — exit status with the path of the new Git repository.

Built on top of `git svn`, so anything `git svn` can do, this tool can do — but with a guided front end, validation, and progress reporting via Spectre.Console.

## Prerequisites

- Git with `git-svn` support on the `PATH`.
- An SVN repository reachable as a URL, or as the local directory of the repository itself (not a working copy).
- Disk space for the cloned Git repo.
- .NET 10 SDK.

## Installation

This repository ships two projects:

- `SvnToGit.Cli` — the runnable TUI.
- `SvnToGit` — the migration library (`SvnToGitMigrator`) that the CLI consumes; reusable in other apps.

```bash
git clone <repo>
cd SvnToGit
dotnet build
```

## Usage

```bash
dotnet run --project SvnToGit.Cli
```

The TUI presents four options:

| Option | Effect |
|---|---|
| `migrate` | Run the full migration, prompting for paths. |
| `validate` | Validate the configured paths and exit without migrating. |
| `help` | Built-in help, including the authors-file format. |
| `exit` | Quit. |

### Configuration prompts (during `migrate`)

| Prompt | Required | Notes |
|---|---|---|
| SVN repository URL or local path | yes | An `http://`, `https://`, `svn://`, `svn+ssh://` or `file://` URL, or the directory of a local repository made by `svnadmin create`, which is passed to git-svn as a `file://` URL. A working copy from `svn checkout` is not a repository and is refused: give its repository URL instead (`svn info --show-item repos-root-url`). |
| Git repository path | no | Defaults to `<name>-git`, where `<name>` is the last segment of the URL or path. It must not exist yet, or be an empty folder: the migration refuses a folder with anything in it, including an existing Git repository. |
| Authors file | no | One mapping per line: `svnuser = Full Name <email@example.com>`. Add `(no author) = Full Name <email@example.com>` if any revision has no `svn:author`, as is common after cvs2svn or svnsync. Save it as UTF-8 without a byte order mark. Validation refuses a BOM and names every line that is not a mapping (blank lines and `#` lines are allowed), because git-svn would drop those lines and fail partway through the clone. |
| Preserve empty directories | no | Defaults to `no`. git-svn's `--preserve-empty-dirs` fails the clone with `Failed to strip path` once a directory in the SVN history has lost its last file. |
| Advanced options | no | Toggles exclude-tags / exclude-branches lists. |

> Excluded tags and branches are matched by exact name. They are passed to `git svn clone` as an `--ignore-refs` pattern so they are never fetched, and the cleanup phase does not create branches or tags for them. Every other SVN tag becomes a Git tag, on the copied revision when the tag commit git-svn records changes nothing.

## Related

KtsuTools exposes a non-interactive flag-driven version of the same migration as `ktsu svn-migrate`. This repo's TUI is the canonical interactive experience.

## License

MIT License. Copyright (c) ktsu.dev
