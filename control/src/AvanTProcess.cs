using System.ComponentModel;
using System.Diagnostics;

namespace ZipCloud.Control;

public sealed record AvanTProcessOutput(int ExitCode, string Stdout, string Stderr);

public sealed class AvanTProcessException : Exception
{
    public AvanTProcessException(string message, Exception? inner = null)
        : base(message, inner)
    {
    }
}

/// <summary>
/// Runs the AvanT CLI without a shell, with a bounded timeout and no
/// inheritance of provider credentials beyond the process environment.
/// </summary>
public static class AvanTProcess
{
    public static async Task<AvanTProcessOutput> RunAsync(
        string binary,
        IReadOnlyList<string> arguments,
        TimeSpan timeout,
        CancellationToken cancellationToken)
    {
        var startInfo = new ProcessStartInfo
        {
            FileName = binary,
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true,
        };
        foreach (var argument in arguments)
        {
            startInfo.ArgumentList.Add(argument);
        }

        using var process = new Process { StartInfo = startInfo };
        try
        {
            if (!process.Start())
            {
                throw new AvanTProcessException("AvanT process did not start");
            }
        }
        catch (Win32Exception error)
        {
            throw new AvanTProcessException(
                $"AvanT binary '{binary}' could not be started. Set AVANT_BIN.",
                error);
        }
        catch (InvalidOperationException error)
        {
            throw new AvanTProcessException(
                "AvanT process configuration is invalid",
                error);
        }

        var stdoutTask = process.StandardOutput.ReadToEndAsync();
        var stderrTask = process.StandardError.ReadToEndAsync();
        using var timeoutSource = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeoutSource.CancelAfter(timeout);
        try
        {
            await process.WaitForExitAsync(timeoutSource.Token);
        }
        catch (OperationCanceledException)
        {
            try
            {
                if (!process.HasExited)
                {
                    process.Kill(entireProcessTree: true);
                }
            }
            catch (InvalidOperationException)
            {
                // The process exited between the check and the kill.
            }

            await process.WaitForExitAsync(CancellationToken.None);
            if (cancellationToken.IsCancellationRequested)
            {
                throw;
            }

            throw new AvanTProcessException(
                $"AvanT execution timed out after {timeout.TotalSeconds:F0}s");
        }

        return new AvanTProcessOutput(
            process.ExitCode,
            await stdoutTask,
            await stderrTask);
    }
}
