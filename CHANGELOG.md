## v2.4.3-pre.3 (prerelease)

Changes since v2.4.3-pre.2:

- Bump the ktsu group with 1 update (dependabot[bot])

## v2.4.3-pre.2 (prerelease)

Changes since v2.4.3-pre.1:

- Bump Spectre.Console.Ansi from 0.57.2 to 0.58.0 (dependabot[bot])

## v2.4.3-pre.1 (prerelease)

Changes since v2.4.2:

- Bump Polyfill from 12.1.0 to 12.2.0 (dependabot[bot])
- Bump the ktsu group with 9 updates (dependabot[bot])

## v2.4.2 (patch)

Changes since v2.4.1:

- Merge remote-tracking branch 'refs/remotes/origin/main' into fix/181-preserve-empty-dirs-default ([@matt-edmondson](https://github.com/matt-edmondson))
- Find the clone in the preserve-empty-dirs tests the way main now runs it (Claude)
- Merge remote-tracking branch 'origin/main' into r191 (Claude)
- Merge remote-tracking branch 'origin/main' into r196 (Claude)
- Test the error report and failed result when running git throws (Claude)
- Name the Cloning and Error progress phases once (Claude)
- Find the clone past git's -C and -c options in #193's progress test (Claude)
- Merge remote-tracking branch 'origin/main' into fix/149-head-branch-name (Claude)
- Find the svn clone in the clone-output tests wherever it starts (Claude)
- Merge remote-tracking branch 'origin/main' into fix/150-validate-once (Claude)
- Merge main into fix/149-head-branch-name (Claude)
- Return the validation result from the spinner, and test the Validate menu (Claude)
- Validate once, without artificial delay, in Validate and Migrate [patch] (Claude)
- Say in the README's prompt table that Preserve empty directories defaults to no [patch] (Claude)
- Turn Preserve empty directories off by default, and name it when git-svn's bug trips [patch] (Claude)
- Migrate an SVN branch named HEAD as _HEAD instead of failing Cleanup (Claude)

## v2.4.1 (patch)

Changes since v2.4.0:

- [patch] Skip git-svn's name@revision refs instead of migrating them (Claude)
- Reserve every SVN branch name before renaming any [patch] (Claude)

## v2.4.1-pre.1 (prerelease)

Changes since v2.4.0:

- Bump the ktsu group with 10 updates (dependabot[bot])

## v2.4.0 (minor)

Changes since v2.3.0:

- Match git svn clone after git's -C and -c options in two migrator tests [patch] (Claude)
- Expand ~ and drop quotes from paths typed at the CLI's prompts [patch] (Claude)
- Report each revision git-svn fetches while cloning [minor] (Claude)
- Refuse an authors file git-svn would partly ignore, before the clone starts [patch] (Claude)
- Report only the lines that explain a failed git command (Claude)
- Test that a relative authors file reaches the clone as a full path (Claude)
- Keep the user's git config from changing what git svn clone imports (Claude)
- Keep the warnings collected before a Cleanup failure (Claude)
- End the CLI's progress bar on the migration's outcome [patch] (Claude)
- Tag a re-created SVN tag on the revision it was copied from [patch] (Claude)
- Keep a trailing Unicode space in SVN branch and tag names [patch] (Claude)
- Move the disallowed-name warning out of the ref cleanup loop (Claude)
- Give SVN branches and tags with spaces Git names without %XX escapes [patch] (Claude)
- Escape a literal % in a local SVN repository path [patch] (Claude)
- Refuse a Git repository path that already has something in it [patch] (Claude)
- Rename an SVN tag that differs from another only by case [patch] (#167) (matt-edmondson)
- Refuse an SVN working copy or other non-repository folder as the local SVN repository [patch] (#163) (matt-edmondson)
- Rename an SVN tag that shares its name with a branch instead of leaving an ambiguous ref [patch] (#164) (matt-edmondson)
- Rename an SVN branch whose name differs from a local branch only by case [patch] (#166) (matt-edmondson)
- Create SVN tags as lightweight tags whatever tag.gpgSign says [patch] (#160) (matt-edmondson)
- Migrate an SVN branch named git-svn instead of silently leaving it out [patch] (#157) (matt-edmondson)
- List git-svn remote refs with for-each-ref so color.ui and column.ui cannot drop them [patch] (#156) (matt-edmondson)
- Escape the proposed Git path in the prompt default instead of cancelling the migration [patch] (#155) (matt-edmondson)
- Regenerate CompatibilitySuppressions.xml for the TFMs the SDK now builds [patch] (#153) (matt-edmondson)
- Propose a Git path beside "." or ".." instead of inside it [patch] (Claude)

## v2.3.4-pre.2 (prerelease)

Changes since v2.3.4-pre.1:

- Bump Polyfill from 12.0.0 to 12.1.0 (dependabot[bot])

## v2.3.4-pre.1 (prerelease)

Changes since v2.3.3:

- Bump the ktsu group with 1 update (dependabot[bot])

## v2.3.3 (patch)

Changes since v2.3.2:

- Move the disallowed-name warning out of the ref cleanup loop (Claude)
- Give SVN branches and tags with spaces Git names without %XX escapes [patch] (Claude)
- Escape a literal % in a local SVN repository path [patch] (Claude)
- Refuse a Git repository path that already has something in it [patch] (Claude)

## v2.3.3-pre.4 (prerelease)

Changes since v2.3.3-pre.3:

- Bump the ktsu group with 9 updates (dependabot[bot])

## v2.3.3-pre.3 (prerelease)

Changes since v2.3.3-pre.2:

- Bump the ktsu group with 1 update (dependabot[bot])

## v2.3.3-pre.2 (prerelease)

Changes since v2.3.3-pre.1:

- Bump Polyfill from 11.4.5 to 12.0.0 (dependabot[bot])

## v2.3.3-pre.1 (prerelease)

Changes since v2.3.2:

- Bump the ktsu group with 11 updates (dependabot[bot])

## v2.3.2 (patch)

Changes since v2.3.1:

- Rename an SVN tag that differs from another only by case [patch] (#167) (matt-edmondson)

## v2.3.2-pre.1 (prerelease)

Changes since v2.3.1:

- Bump MSTest.Sdk from 4.5.2 to 4.5.3 (dependabot[bot])
- Bump the ktsu group with 9 updates (dependabot[bot])

## v2.3.1 (patch)

Changes since v2.3.0:

- Refuse an SVN working copy or other non-repository folder as the local SVN repository [patch] (#163) (matt-edmondson)
- Rename an SVN tag that shares its name with a branch instead of leaving an ambiguous ref [patch] (#164) (matt-edmondson)
- Rename an SVN branch whose name differs from a local branch only by case [patch] (#166) (matt-edmondson)
- Create SVN tags as lightweight tags whatever tag.gpgSign says [patch] (#160) (matt-edmondson)
- Migrate an SVN branch named git-svn instead of silently leaving it out [patch] (#157) (matt-edmondson)
- List git-svn remote refs with for-each-ref so color.ui and column.ui cannot drop them [patch] (#156) (matt-edmondson)
- Escape the proposed Git path in the prompt default instead of cancelling the migration [patch] (#155) (matt-edmondson)
- Regenerate CompatibilitySuppressions.xml for the TFMs the SDK now builds [patch] (#153) (matt-edmondson)
- Propose a Git path beside "." or ".." instead of inside it [patch] (Claude)

## v2.3.0 (minor)

Changes since v2.2.0:

- Fail the migration when git svn clone imports no commits [patch] (Claude)
- Migrate a real local SVN repository given as a plain path in an integration test (Claude)
- refactor: write the free branch-name search as a while loop [patch] (Claude)
- fix: migrate an SVN branch that collides with a local branch under another name [patch] (Claude)
- fix: return a failed result when the Git output path can't be created [patch] (Claude)
- Leave .gitignore as it was; the SDK build rewrote it (Claude)
- Show migration warnings, such as a failed git gc, in the CLI [patch] (Claude)
- Move CI onto the shared ci-shared.yml pipeline (Claude)
- Migrate SVN tags as Git tags and keep branches whose names contain "trunk" [patch] (Claude)
- Run the migration's progress and report through a testable helper (Claude)
- Move migration result and error reporting into testable helpers (Claude)
- Show bracketed paths and git output verbatim instead of crashing [patch] (Claude)
- Keep the migrated repository checked out on trunk [patch] (Claude)

## v2.2.7-pre.1 (prerelease)

Changes since v2.2.6:

- Bump the ktsu group with 1 update (dependabot[bot])

## v2.2.6 (patch)

Changes since v2.2.5:

- Fail the migration when git svn clone imports no commits [patch] (Claude)

## v2.2.6-pre.1 (prerelease)

Changes since v2.2.5:

- Bump MSTest.Sdk from 4.4.1 to 4.5.1 (dependabot[bot])

## v2.2.5 (patch)

Changes since v2.2.4:

- refactor: write the free branch-name search as a while loop [patch] (Claude)
- fix: migrate an SVN branch that collides with a local branch under another name [patch] (Claude)
- fix: return a failed result when the Git output path can't be created [patch] (Claude)

## v2.2.5-pre.2 (prerelease)

Changes since v2.2.5-pre.1:

- Bump Polyfill from 11.4.1 to 11.4.3 (dependabot[bot])
- Bump the ktsu group with 2 updates (dependabot[bot])

## v2.2.5-pre.1 (prerelease)

Changes since v2.2.4:

- Bump the ktsu group with 1 update (dependabot[bot])

## v2.2.4 (patch)

Changes since v2.2.3:

- Leave .gitignore as it was; the SDK build rewrote it (Claude)
- Show migration warnings, such as a failed git gc, in the CLI [patch] (Claude)

## v2.2.3 (patch)

Changes since v2.2.2:

- Move CI onto the shared ci-shared.yml pipeline (Claude)

## v2.2.2 (patch)

Changes since v2.2.1:

- Migrate SVN tags as Git tags and keep branches whose names contain "trunk" [patch] (Claude)
- Run the migration's progress and report through a testable helper (Claude)
- Move migration result and error reporting into testable helpers (Claude)
- Show bracketed paths and git output verbatim instead of crashing [patch] (Claude)

## v2.2.1 (patch)

Changes since v2.2.0:

- Keep the migrated repository checked out on trunk [patch] (Claude)

## v2.2.1-pre.1 (prerelease)

Changes since v2.2.0:

- Bump Polyfill from 11.4.0 to 11.4.1 (dependabot[bot])
- Bump the ktsu group with 2 updates (dependabot[bot])

## v2.2.0 (minor)

Changes since v2.1.0:

- Honor ExcludeTags and ExcludeBranches during migration (matt-edmondson)

## v2.1.0 (minor)

Changes since v2.0.0:

- Accept SVN URLs, not only local directories, as the repository to migrate (Claude)
- Report a failed migration phase instead of claiming success (Claude)

## v2.0.4 (patch)

Changes since v2.0.3:

- Bump the ktsu group with 1 update (dependabot[bot])

## v2.0.3 (patch)

Changes since v2.0.2:

- Bump the ktsu group with 2 updates (dependabot[bot])

## v2.0.2 (patch)

Changes since v2.0.1:

- Bump the ktsu group with 11 updates (dependabot[bot])

## v2.0.1 (patch)

Changes since v2.0.0:

- Bump the ktsu group with 11 updates (dependabot[bot])

## v2.0.0 (major)

Changes since v1.0.0:

- [major] Retire .Core from the published package ID, and rename ConsoleApp to Cli (Claude)
- Address the MSTest analyzer findings in the new tests (Claude)
- Pass the executable and arguments separately to RunCommand (Claude)
- Gate Dependabot auto-merge on CI actually being green (Claude)
- ci: adopt the consolidated .NET workflow [patch] (Claude)
- ci: make the SonarQube quality gate opt in [patch] (matt-edmondson)
- ci: adopt the unified dotnet workflow [patch] (matt-edmondson)
- chore: store icon.png in LFS as .gitattributes declares (matt-edmondson)
- docs: scope build badge to the default branch (matt-edmondson)
- docs: correct README, DESCRIPTION and TAGS metadata (matt-edmondson)
- Fix build errors from ktsu.Sdk analyzer updates (CA2016, KTSU0001, KTSU0002) [patch] (matt-edmondson)
- Sync .github\workflows\dotnet.yml (KtsuTools)
- Sync .editorconfig (KtsuTools)
- Sync global.json (KtsuTools)
- Sync .github\workflows\dotnet.yml (KtsuTools)
- chore: update ktsu.Sdk to 2.21.1 [patch] (matt-edmondson)
- chore: remove merge conflict markers from package versions (matt-edmondson)
- chore: remove SourceLink package versions from central props (matt-edmondson)
- fix: resolve package reference merge conflicts (matt-edmondson)
- Regenerate TAGS.md with NuGet package tags (matt-edmondson)
- docs: replace placeholder README with usage and configuration reference (matt-edmondson)
- Sync .github\workflows\dotnet.yml (KtsuTools)
- Remove legacy build scripts (matt-edmondson)
- compitibility suppressions (matt-edmondson)
- Enhance project structure and code clarity by updating project files, adding parallelization support, and refining variable declarations for improved readability. (matt-edmondson)
- migrate to dotnet 10 (matt-edmondson)
- Refactor migration progress and result records to use primary constructors (matt-edmondson)
- Remove .github\workflows\project.yml (matt-edmondson)
- Update .editorconfig, .gitignore, and .runsettings for improved configuration; adjust package versions in Directory.Packages.props; enhance PSBuild.psm1 for better test coverage and release workflow; update global.json for SDK versioning. (matt-edmondson)

## v1.0.28 (patch)

Changes since v1.0.27:

- Bump Polyfill from 11.3.0 to 11.4.0 (dependabot[bot])
- Bump the ktsu group with 11 updates (dependabot[bot])

## v1.0.27 (patch)

Changes since v1.0.26:

- Bump the ktsu group with 11 updates (dependabot[bot])

## v1.0.26 (patch)

Changes since v1.0.25:

- Bump MSTest.Sdk from 4.4.0 to 4.4.1 (dependabot[bot])
- Bump ktsu.Extensions and 10 others (dependabot[bot])

## v1.0.25 (patch)

Changes since v1.0.24:

- Address the MSTest analyzer findings in the new tests (Claude)
- Pass the executable and arguments separately to RunCommand (Claude)
- Gate Dependabot auto-merge on CI actually being green (Claude)
- ci: adopt the consolidated .NET workflow [patch] (Claude)
- ci: make the SonarQube quality gate opt in [patch] (matt-edmondson)
- ci: adopt the unified dotnet workflow [patch] (matt-edmondson)

## v1.0.24 (patch)

Changes since v1.0.23:

- Bump the ktsu group with 10 updates (dependabot[bot])

## v1.0.23 (patch)

No significant changes detected since v1.0.22.

## v1.0.22 (patch)

Changes since v1.0.21:

- Bump the ktsu group with 11 updates (dependabot[bot])

## v1.0.21 (patch)

Changes since v1.0.20:

- Bump the ktsu group with 11 updates (dependabot[bot])

## v1.0.20 (patch)

Changes since v1.0.19:

- Bump the ktsu group with 11 updates (dependabot[bot])

## v1.0.19 (patch)

Changes since v1.0.18:

- chore: store icon.png in LFS as .gitattributes declares (matt-edmondson)
- docs: scope build badge to the default branch (matt-edmondson)
- docs: correct README, DESCRIPTION and TAGS metadata (matt-edmondson)

## v1.0.18 (patch)

Changes since v1.0.17:

- Bump the ktsu group with 2 updates (dependabot[bot])

## v1.0.17 (patch)

Changes since v1.0.16:

- Bump the ktsu group with 1 update (dependabot[bot])

## v1.0.16 (patch)

Changes since v1.0.15:

- Fix build errors from ktsu.Sdk analyzer updates (CA2016, KTSU0001, KTSU0002) [patch] (matt-edmondson)
- Sync .github\workflows\dotnet.yml (KtsuTools)
- Sync .editorconfig (KtsuTools)
- Sync global.json (KtsuTools)
- Sync .github\workflows\dotnet.yml (KtsuTools)

## v1.0.15 (patch)

Changes since v1.0.14:

- chore: update ktsu.Sdk to 2.21.1 [patch] (matt-edmondson)

## v1.0.14 (patch)

Changes since v1.0.13:

- Bump Spectre.Console and Spectre.Console.Ansi (dependabot[bot])

## v1.0.13 (patch)

Changes since v1.0.12:

- Bump the ktsu group with 2 updates (dependabot[bot])

## v1.0.12 (patch)

Changes since v1.0.11:

- Bump the ktsu group with 10 updates (dependabot[bot])

## v1.0.11 (patch)

Changes since v1.0.10:

- Bump Polyfill from 10.11.1 to 10.11.2 (dependabot[bot])
- Bump the ktsu group with 2 updates (dependabot[bot])

## v1.0.10 (patch)

Changes since v1.0.9:

- Bump Polyfill from 10.11.0 to 10.11.1 (dependabot[bot])
- Bump the ktsu group with 10 updates (dependabot[bot])

## v1.0.9 (patch)

Changes since v1.0.8:

- Merge remote-tracking branch 'refs/remotes/origin/main' (ktsu[bot])
- Sync .github\workflows\dotnet.yml (ktsu[bot])
- Sync global.json (ktsu[bot])

## v1.0.8 (patch)

Changes since v1.0.7:

- chore: remove merge conflict markers from package versions (matt-edmondson)
- chore: remove SourceLink package versions from central props (matt-edmondson)
- fix: resolve package reference merge conflicts (matt-edmondson)

## v1.0.7 (patch)

Changes since v1.0.6:

- Bump the ktsu group with 2 updates (dependabot[bot])

## v1.0.6 (patch)

Changes since v1.0.5:

- Regenerate TAGS.md with NuGet package tags (matt-edmondson)
- docs: replace placeholder README with usage and configuration reference (matt-edmondson)
- Sync .github\workflows\dotnet.yml (KtsuTools)

## v1.0.6-pre.1 (prerelease)

Changes since v1.0.5:

- Sync .github\workflows\dotnet.yml (KtsuTools)

## v1.0.5 (patch)

Changes since v1.0.4:

- Merge remote-tracking branch 'refs/remotes/origin/main' (ktsu[bot])
- Sync .github\workflows\dotnet.yml (ktsu[bot])
- Sync .github\workflows\dotnet.yml (ktsu[bot])
- Sync .github\workflows\dotnet.yml (ktsu[bot])
- Sync .github\workflows\dotnet.yml (ktsu[bot])

## v1.0.5-pre.1 (prerelease)

Changes since v1.0.4:

- Sync .github\workflows\dotnet.yml (ktsu[bot])
- Sync .github\workflows\dotnet.yml (ktsu[bot])
- Sync .github\workflows\dotnet.yml (ktsu[bot])

## v1.0.4 (patch)

Changes since v1.0.3:

- Remove legacy build scripts (matt-edmondson)

## v1.0.3 (patch)

Changes since v1.0.2:

- Sync .github\workflows\dotnet.yml (ktsu[bot])
- Sync global.json (ktsu[bot])
- Merge remote-tracking branch 'refs/remotes/origin/main' (ktsu[bot])
- Sync scripts\update-winget-manifests.ps1 (ktsu[bot])
- Sync scripts\update-winget-manifests.ps1 (ktsu[bot])
- Sync scripts\PSBuild.psm1 (ktsu[bot])
- Sync global.json (ktsu[bot])
- Merge remote-tracking branch 'refs/remotes/origin/main' (ktsu[bot])
- Sync scripts\PSBuild.psm1 (ktsu[bot])
- Sync scripts\PSBuild.psm1 (ktsu[bot])
- Sync global.json (ktsu[bot])

## v1.0.3-pre.3 (prerelease)

Changes since v1.0.3-pre.2:

- Merge remote-tracking branch 'refs/remotes/origin/main' (ktsu[bot])
- Sync scripts\update-winget-manifests.ps1 (ktsu[bot])

## v1.0.3-pre.2 (prerelease)

Changes since v1.0.3-pre.1:

- Sync scripts\update-winget-manifests.ps1 (ktsu[bot])
- Sync scripts\PSBuild.psm1 (ktsu[bot])
- Sync global.json (ktsu[bot])

## v1.0.3-pre.1 (prerelease)

Changes since v1.0.2:

- Merge remote-tracking branch 'refs/remotes/origin/main' (ktsu[bot])
- Sync scripts\PSBuild.psm1 (ktsu[bot])
- Sync scripts\PSBuild.psm1 (ktsu[bot])
- Sync global.json (ktsu[bot])

## v1.0.2 (patch)

Changes since v1.0.1:

- compitibility suppressions (matt-edmondson)

## v1.0.1 (patch)

Changes since v1.0.0:

- Enhance project structure and code clarity by updating project files, adding parallelization support, and refining variable declarations for improved readability. (matt-edmondson)
- migrate to dotnet 10 (matt-edmondson)
- Refactor migration progress and result records to use primary constructors (matt-edmondson)
- Remove .github\workflows\project.yml (matt-edmondson)
- Update .editorconfig, .gitignore, and .runsettings for improved configuration; adjust package versions in Directory.Packages.props; enhance PSBuild.psm1 for better test coverage and release workflow; update global.json for SDK versioning. (matt-edmondson)

## v1.0.1-pre.6 (prerelease)

Changes since v1.0.1-pre.5:

- Sync scripts\update-winget-manifests.ps1 (ktsu[bot])

## v1.0.1-pre.5 (prerelease)

Changes since v1.0.1-pre.4:

- Sync .github\workflows\dotnet.yml (ktsu[bot])

## v1.0.1-pre.4 (prerelease)

Changes since v1.0.1-pre.3:

- Sync scripts\PSBuild.psm1 (ktsu[bot])
- Sync .github\workflows\dotnet.yml (ktsu[bot])

## v1.0.1-pre.3 (prerelease)

Changes since v1.0.1-pre.2:

- Sync scripts\PSBuild.psm1 (ktsu[bot])
- Sync scripts\update-winget-manifests.ps1 (ktsu[bot])
- Sync .github\workflows\dotnet.yml (ktsu[bot])
- Sync .specstory\.gitignore (ktsu[bot])
- Sync .gitattributes (ktsu[bot])
- Sync .runsettings (ktsu[bot])

## v1.0.1-pre.2 (prerelease)

Changes since v1.0.1-pre.1:

- Update .editorconfig, .gitignore, and .runsettings for improved configuration; adjust package versions in Directory.Packages.props; enhance PSBuild.psm1 for better test coverage and release workflow; update global.json for SDK versioning. (matt-edmondson)

## v1.0.1-pre.1 (prerelease)

Changes since v1.0.0:

- Bump the ktsu group with 1 update (dependabot[bot])

## v1.0.0 (major)

- Add .cursorignore and Directory.Packages.props for centralized package management; create global.json for SDK versioning; implement SvnToGit migration logic in new ConsoleApp; remove obsolete projects and files. (matt-edmondson)
- Add .cursorindexingignore and .gitignore files; remove obsolete SvnToGit.App and SvnToGit.CLI projects; add new SampleApp in SvnToGit.ConsoleApp (matt-edmondson)
- Initial commit for SvnToGit (matt-edmondson)

