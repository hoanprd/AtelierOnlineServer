using System.Diagnostics;
using System.Text;

namespace AOOfflineServer.Launcher.Services;

/// <summary>
/// Wraps a long-running child process (Private Server or Frida Hook) with UTF-8 log streaming and clean tree termination.
/// </summary>
public sealed class ManagedProcess : IDisposable
{
    private readonly Process _process;
    private readonly object _stateLock = new();
    private bool _disposed;
    private int _exitNotified;

    public string Name { get; }

    public bool IsRunning
    {
        get
        {
            lock (_stateLock)
            {
                if (_disposed) return false;
                try { return !_process.HasExited; }
                catch { return false; }
            }
        }
    }

    public int? ProcessId
    {
        get
        {
            lock (_stateLock)
            {
                if (_disposed) return null;
                try { return _process.HasExited ? null : _process.Id; }
                catch { return null; }
            }
        }
    }

    public event Action<string, bool>? OutputReceived;
    public event Action<int>? Exited;

    private ManagedProcess(string name, Process process)
    {
        Name = name;
        _process = process;
    }

    public static ManagedProcess Start(
        string name,
        string fileName,
        string arguments,
        string workingDirectory,
        IDictionary<string, string>? extraEnvironment,
        Action<string, bool> onOutput,
        Action<int> onExited)
    {
        var psi = new ProcessStartInfo
        {
            FileName = fileName,
            Arguments = arguments,
            WorkingDirectory = workingDirectory,
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8
        };

        if (extraEnvironment is not null)
        {
            foreach (var (k, v) in extraEnvironment)
            {
                psi.Environment[k] = v;
            }
        }

        var proc = new Process
        {
            StartInfo = psi,
            EnableRaisingEvents = true
        };

        var wrapper = new ManagedProcess(name, proc);
        wrapper.OutputReceived += onOutput;
        wrapper.Exited += onExited;

        proc.OutputDataReceived += (_, e) =>
        {
            if (e.Data is not null)
            {
                wrapper.OutputReceived?.Invoke(e.Data, false);
            }
        };
        proc.ErrorDataReceived += (_, e) =>
        {
            if (e.Data is not null)
            {
                wrapper.OutputReceived?.Invoke(e.Data, true);
            }
        };
        proc.Exited += (_, _) => wrapper.NotifyExited();

        if (!proc.Start())
        {
            proc.Dispose();
            throw new InvalidOperationException($"Failed to start process '{name}' ({fileName}).");
        }

        ChildProcessGuard.Attach(proc);
        proc.BeginOutputReadLine();
        proc.BeginErrorReadLine();
        return wrapper;
    }

    private void NotifyExited()
    {
        if (Interlocked.Exchange(ref _exitNotified, 1) != 0)
        {
            return;
        }

        int code = -1;
        try { code = _process.ExitCode; }
        catch (Exception ex) { System.Diagnostics.Debug.WriteLine("[ManagedProcess] " + ex.Message); }

        Exited?.Invoke(code);
    }

    public async Task<bool> WaitForExitAsync(int timeoutMs)
    {
        if (!IsRunning) return true;
        try
        {
            using var cts = new CancellationTokenSource(timeoutMs);
            await _process.WaitForExitAsync(cts.Token).ConfigureAwait(false);
            return !IsRunning;
        }
        catch (OperationCanceledException)
        {
            return !IsRunning;
        }
        catch (ObjectDisposedException)
        {
            return true;
        }
        catch
        {
            return !IsRunning;
        }
    }

    public async Task StopAsync(int waitTimeoutMs = 5000)
    {
        try
        {
            if (IsRunning)
            {
                _process.Kill(entireProcessTree: true);
                using var cts = new CancellationTokenSource(waitTimeoutMs);
                try
                {
                    await _process.WaitForExitAsync(cts.Token).ConfigureAwait(false);
                }
                catch
                {
                    // Ignore timeout or cancellation during shutdown.
                }
            }
        }
        catch
        {
            // Ignore race if process exited concurrently.
        }
        finally
        {
            NotifyExited();
            Dispose();
        }
    }

    public void Dispose()
    {
        lock (_stateLock)
        {
            if (_disposed) return;
            _disposed = true;
            try { _process.Dispose(); }
            catch (Exception ex) { System.Diagnostics.Debug.WriteLine("[ManagedProcess] " + ex.Message); }
        }
    }

    public static async Task<(int ExitCode, string StdOut, string StdErr)> RunOneShotAsync(
        string fileName,
        string arguments,
        string? workingDirectory = null,
        int timeoutMs = 30000,
        CancellationToken ct = default,
        bool attachToJob = false)
    {
        var psi = new ProcessStartInfo
        {
            FileName = fileName,
            Arguments = arguments,
            WorkingDirectory = workingDirectory ?? Environment.CurrentDirectory,
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8
        };

        using var proc = new Process { StartInfo = psi };
        var stdout = new StringBuilder();
        var stderr = new StringBuilder();
        var outLock = new object();

        proc.OutputDataReceived += (_, e) =>
        {
            if (e.Data is not null)
            {
                lock (outLock) stdout.AppendLine(e.Data);
            }
        };
        proc.ErrorDataReceived += (_, e) =>
        {
            if (e.Data is not null)
            {
                lock (outLock) stderr.AppendLine(e.Data);
            }
        };

        if (!proc.Start())
        {
            return (-1, string.Empty, $"Failed to start {fileName}");
        }

        if (attachToJob)
        {
            ChildProcessGuard.Attach(proc);
        }

        proc.BeginOutputReadLine();
        proc.BeginErrorReadLine();

        using var linkedCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        linkedCts.CancelAfter(timeoutMs);

        try
        {
            await proc.WaitForExitAsync(linkedCts.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            try { proc.Kill(entireProcessTree: true); } catch (Exception ex) { System.Diagnostics.Debug.WriteLine("[ManagedProcess] " + ex.Message); }
            return (-1, stdout.ToString().Trim(), $"{stderr}\n[Timeout/Cancelled after {timeoutMs}ms]".Trim());
        }

        // Wait briefly so async output handlers finish draining buffered lines.
        proc.WaitForExit();
        lock (outLock)
        {
            return (proc.ExitCode, stdout.ToString().Trim(), stderr.ToString().Trim());
        }
    }
}
