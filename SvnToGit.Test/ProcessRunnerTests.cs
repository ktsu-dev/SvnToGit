// Copyright (c) 2023-2026 ktsu-dev contributors

namespace ktsu.SvnToGit.Test;

using System.Runtime.InteropServices;
using ktsu.SvnToGit.Core;

/// <summary>
/// Tests that <see cref="ProcessRunner"/> hands the executable and its arguments to the process
/// as separate values, so neither a path nor an argument is split on its spaces.
/// </summary>
[TestClass]
public class ProcessRunnerTests
{
	public TestContext TestContext { get; set; } = null!;

	[TestMethod]
	public async Task RunCommandAsync_ExecutablePathContainsSpaces_RunsTheExecutable()
	{
		// Arrange: git and svn are commonly installed under a path containing spaces,
		// such as C:\Program Files\Git\cmd\git.exe
		string directory = CreateTempDirectoryWithSpaces();

		try
		{
			string executable = WriteEchoScript(directory);

			// Act
			ProcessResult result = await ProcessRunner.RunCommandAsync(executable, ["hello"], TestContext.CancellationToken).ConfigureAwait(false);

			// Assert
			Assert.AreEqual(0, result.ExitCode, result.StandardError);
			Assert.Contains("hello", result.StandardOutput);
		}
		finally
		{
			Directory.Delete(directory, recursive: true);
		}
	}

	[TestMethod]
	public async Task RunCommandAsync_ArgumentContainsSpaces_PassesItAsOneArgument()
	{
		// Arrange
		string directory = CreateTempDirectoryWithSpaces();

		try
		{
			string executable = WriteEchoScript(directory);

			// Act
			ProcessResult result = await ProcessRunner.RunCommandAsync(executable, ["two words"], TestContext.CancellationToken).ConfigureAwait(false);

			// Assert
			Assert.AreEqual(0, result.ExitCode, result.StandardError);
			Assert.Contains("two words", result.StandardOutput);
		}
		finally
		{
			Directory.Delete(directory, recursive: true);
		}
	}

	private static string CreateTempDirectoryWithSpaces()
	{
		string directory = Path.Combine(Path.GetTempPath(), $"svn to git {Guid.NewGuid():N}");
		Directory.CreateDirectory(directory);
		return directory;
	}

	/// <summary>
	/// Writes a script that echoes its first argument, and returns its full path.
	/// </summary>
	[TestMethod]
	public async Task RunCommandAsync_WithALineCallback_ReportsEachLineAndKeepsTheOutput()
	{
		string directory = CreateTempDirectoryWithSpaces();

		try
		{
			string executable = WriteEchoScript(directory);
			List<string> lines = [];

			ProcessResult result = await ProcessRunner.RunCommandAsync(executable, ["hello"], lines.Add, TestContext.CancellationToken).ConfigureAwait(false);

			Assert.AreEqual(0, result.ExitCode, result.StandardError);
			Assert.AreEqual("hello", string.Join("|", lines));
			Assert.Contains("hello", result.StandardOutput);
		}
		finally
		{
			Directory.Delete(directory, recursive: true);
		}
	}

	[TestMethod]
	public void LineSplitter_JoinsLinesSplitAcrossChunks()
	{
		List<string> lines = [];
		LineSplitter splitter = new(lines.Add);

		splitter.Append("r1 = a (trunk)\r\nr2");
		splitter.Append(" = b (trunk)\n\n");
		splitter.Append("last line");
		Assert.AreEqual("r1 = a (trunk)|r2 = b (trunk)|", string.Join("|", lines));

		splitter.Flush();
		Assert.AreEqual("r1 = a (trunk)|r2 = b (trunk)||last line", string.Join("|", lines));

		splitter.Flush();
		Assert.HasCount(4, lines, "Flushing with nothing pending reports no extra line.");
	}

	private static string WriteEchoScript(string directory)
	{
		if (RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
		{
			string batch = Path.Combine(directory, "echo first.cmd");
			File.WriteAllText(batch, "@echo off\r\necho %~1\r\n");
			return batch;
		}

		string script = Path.Combine(directory, "echo first.sh");
		File.WriteAllText(script, "#!/bin/sh\nprintf '%s\\n' \"$1\"\n");
		File.SetUnixFileMode(
			script,
			UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute |
			UnixFileMode.GroupRead | UnixFileMode.GroupExecute |
			UnixFileMode.OtherRead | UnixFileMode.OtherExecute);
		return script;
	}
}
