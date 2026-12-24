// Copyright (c) 2023-2026 ktsu-dev contributors

namespace ktsu.SvnToGit.Core;

using System.Text;
using ktsu.RunCommand;

/// <summary>
/// Wrapper for running external processes using ktsu.RunCommand
/// </summary>
public static class ProcessRunner
{
	/// <summary>
	/// Runs a command asynchronously
	/// </summary>
	/// <param name="fileName">The executable to run</param>
	/// <param name="arguments">Command line arguments</param>
	/// <returns>Process result</returns>
	public static Task<ProcessResult> RunCommandAsync(string fileName, IEnumerable<string> arguments) =>
		RunCommandAsync(fileName, arguments, CancellationToken.None);

	/// <summary>
	/// Runs a command asynchronously
	/// </summary>
	/// <param name="fileName">The executable to run</param>
	/// <param name="arguments">Command line arguments</param>
	/// <param name="cancellationToken">Cancellation token</param>
	/// <returns>Process result</returns>
	public static Task<ProcessResult> RunCommandAsync(string fileName, IEnumerable<string> arguments, CancellationToken cancellationToken = default) =>
		RunCommandAsync(fileName, arguments, onStandardOutputLine: null, cancellationToken);

	/// <summary>
	/// Runs a command asynchronously, handing each line of its standard output to
	/// <paramref name="onStandardOutputLine"/> as it arrives, so a long-running command can report
	/// progress before it exits
	/// </summary>
	/// <param name="fileName">The executable to run</param>
	/// <param name="arguments">Command line arguments</param>
	/// <param name="onStandardOutputLine">Receives each complete line of standard output, without its line break</param>
	/// <param name="cancellationToken">Cancellation token</param>
	/// <returns>Process result, whose standard output still holds everything the command wrote</returns>
	public static async Task<ProcessResult> RunCommandAsync(string fileName, IEnumerable<string> arguments, Action<string>? onStandardOutputLine, CancellationToken cancellationToken = default)
	{
		Ensure.NotNull(arguments);

		StringBuilder stdoutBuilder = new();
		StringBuilder stderrBuilder = new();
		LineSplitter? stdoutLines = onStandardOutputLine is null ? null : new(onStandardOutputLine);

		// Create output handler to capture stdout and stderr
		OutputHandler outputHandler = new(
			onStandardOutput: data =>
			{
				stdoutBuilder.Append(data);
				stdoutLines?.Append(data);
			},
			onStandardError: data => stderrBuilder.Append(data));

		// Execute the command, passing the executable and its arguments separately so that a path
		// containing spaces is never split, and no manual quoting is required
		int exitCode = await RunCommand.ExecuteAsync(fileName, arguments, outputHandler, cancellationToken).ConfigureAwait(false);
		stdoutLines?.Flush();

		// Check for cancellation
		cancellationToken.ThrowIfCancellationRequested();

		return new ProcessResult(exitCode, stdoutBuilder.ToString(), stderrBuilder.ToString());
	}
}

/// <summary>
/// Turns output that arrives in arbitrary chunks into whole lines, holding back a partial line until
/// its line break, or the end of the output, arrives
/// </summary>
/// <param name="onLine">Receives each line, without its <c>\n</c> or <c>\r\n</c></param>
internal sealed class LineSplitter(Action<string> onLine)
{
	private readonly StringBuilder pending = new();

	/// <summary>
	/// Adds a chunk of output, reporting every line it completes
	/// </summary>
	/// <param name="data">The chunk</param>
	public void Append(string data)
	{
		foreach (char c in data)
		{
			if (c == '\n')
			{
				EmitPending();
			}
			else
			{
				pending.Append(c);
			}
		}
	}

	/// <summary>
	/// Reports the final line when the output did not end with a line break
	/// </summary>
	public void Flush()
	{
		if (pending.Length > 0)
		{
			EmitPending();
		}
	}

	private void EmitPending()
	{
		int length = pending.Length > 0 && pending[^1] == '\r' ? pending.Length - 1 : pending.Length;
		string line = pending.ToString(0, length);
		pending.Clear();
		onLine(line);
	}
}

/// <summary>
/// Result of running a process
/// </summary>
/// <param name="ExitCode">Exit code of the process</param>
/// <param name="StandardOutput">Standard output from the process</param>
/// <param name="StandardError">Standard error from the process</param>
public record ProcessResult(int ExitCode, string StandardOutput, string StandardError);
