using System.ComponentModel;
using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Security.AccessControl;
using System.Security.Cryptography;
using System.Security.Principal;
using System.Text;
using Microsoft.Win32.SafeHandles;

// Only the portable companion owns this cluster. Never discover or stop a system service.
internal sealed class StandaloneDatabase(string binariesRoot, string stateRoot) : IAsyncDisposable
{
    const string Role = "mirthwood_echoes";
    readonly string bin = PostgresPath(Path.GetFullPath(Path.Combine(binariesRoot, "bin")));
    readonly string store = Path.GetFullPath(Path.Combine(stateRoot, "postgres"));
    readonly SafeFileHandle job = DatabaseJob.Create();
    FileStream? lease;
    string? running;
    int port;

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    static extern uint GetShortPathName(string path, StringBuilder shortPath, uint capacity);

    // The Windows PostgreSQL tools still use the system code page for their working paths.
    // Prefer the short alias for non-ASCII profiles on volumes that provide one.
    static string PostgresPath(string path)
    {
        if (path.All(char.IsAscii) && path.Length < 200) return path;
        var alias = new StringBuilder(1024);
        uint length = GetShortPathName(path, alias, (uint)alias.Capacity);
        return length > 0 && length < alias.Capacity ? alias.ToString() : path;
    }

    public async Task<string> StartAsync(CancellationToken ct)
    {
        ObjectDisposedException.ThrowIf(job.IsClosed, this);
        if (lease != null) throw new InvalidOperationException("Database session already started.");
        Directory.CreateDirectory(stateRoot);
        lease = new FileStream(Path.Combine(stateRoot, "postgres.lock"), FileMode.OpenOrCreate,
            FileAccess.ReadWrite, FileShare.None);
        try
        {
            if (!Directory.Exists(store)) await InitializeAsync(ct);
            string password = File.ReadAllText(Path.Combine(store, "client.key"));
            if (password.Length != 64 || !password.All(char.IsAsciiHexDigit))
                throw new InvalidDataException("The Echoes database key is invalid. Restore the original database folder.");
            await StartClusterAsync(store, ct);
            await SqlAsync(store, Role, password, "SELECT 1;", ct);
            return $"Host=127.0.0.1;Port={port};Database={Role};Username={Role};Password={password};" +
                   "Maximum Pool Size=12;SSL Mode=Disable;Timeout=5";
        }
        catch
        {
            await DisposeAsync();
            throw;
        }
    }

    async Task InitializeAsync(CancellationToken ct)
    {
        // A cancelled first run cannot turn an unfinished cluster into the player's database.
        string staging = store + ".setup-" + Guid.NewGuid().ToString("N");
        var permissions = new DirectorySecurity();
        permissions.SetAccessRuleProtection(true, false);
        using var current = WindowsIdentity.GetCurrent();
        permissions.AddAccessRule(new FileSystemAccessRule(current.User!, FileSystemRights.FullControl,
            InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit, PropagationFlags.None,
            AccessControlType.Allow));
        new DirectoryInfo(staging).Create(permissions);
        try
        {
            var admin = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
            var client = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
            string seed = Path.Combine(staging, "bootstrap.key");
            File.WriteAllText(seed, admin);
            try
            {
                await RunAsync(staging, "initdb", [
                    "-D", "data", "--username=postgres", "--pwfile=bootstrap.key", "--auth=scram-sha-256",
                    "--locale=C", "--locale-provider=builtin", "--builtin-locale=C.UTF-8", "--encoding=UTF8",
                    "--no-instructions", "--set=max_connections=32", "--set=shared_buffers=32MB"
                ], ct);
            }
            finally { File.Delete(seed); }

            File.AppendAllText(Path.Combine(staging, "data", "postgresql.conf"),
                "\nlisten_addresses='127.0.0.1'\nlog_min_error_statement=panic\njit=off\n");
            await StartClusterAsync(staging, ct);
            await SqlAsync(staging, "postgres", admin, $"""
                CREATE ROLE {Role} LOGIN NOSUPERUSER NOCREATEDB NOCREATEROLE PASSWORD '{client}';
                CREATE DATABASE {Role} OWNER {Role};
                ALTER ROLE postgres NOLOGIN PASSWORD NULL;
                """, ct);
            await StopClusterAsync();
            File.WriteAllText(Path.Combine(staging, "client.key"), client);
            Directory.Move(staging, store);
        }
        catch
        {
            await DisposeAsync();
            try { Directory.Delete(staging, recursive: true); }
            catch (IOException) { /* A killed worker may still have a handle open. */ }
            throw;
        }
    }

    async Task StartClusterAsync(string root, CancellationToken ct)
    {
        // Let Windows choose an unused port. pg_ctl only reports success for this data directory.
        using var endpoint = new TcpListener(IPAddress.Loopback, 0);
        endpoint.Start();
        port = ((IPEndPoint)endpoint.LocalEndpoint).Port;
        endpoint.Stop();
        await RunAsync(root, "pg_ctl", ["-D", "data", "-l", "postgres.log",
            "-o", $"-p {port}", "-w", "-t", "30", "start"], ct);
        running = root;
    }

    Task SqlAsync(string root, string user, string password, string sql, CancellationToken ct) =>
        RunAsync(root, "psql", ["-X", "-w", "-q", "-v", "ON_ERROR_STOP=1", "-h", "127.0.0.1",
            "-p", port.ToString(), "-U", user, "-d", user], ct, password, sql);

    async Task RunAsync(string root, string program, string[] args, CancellationToken ct,
        string? password = null, string? sql = null)
    {
        ct.ThrowIfCancellationRequested();
        var start = new ProcessStartInfo(Path.Combine(bin, program + ".exe"))
        {
            WorkingDirectory = PostgresPath(root), UseShellExecute = false, CreateNoWindow = true,
            RedirectStandardInput = sql != null,
            // pg_ctl's detached postmaster can inherit both empty pipes until shutdown.
            RedirectStandardOutput = program != "pg_ctl", RedirectStandardError = program != "pg_ctl"
        };
        foreach (string arg in args) start.ArgumentList.Add(arg);
        foreach (string key in start.Environment.Keys.Where(key =>
                     key.StartsWith("PG", StringComparison.OrdinalIgnoreCase)).ToArray())
            start.Environment.Remove(key);
        if (password != null)
        {
            start.Environment["PGPASSWORD"] = password;
            start.Environment["PGREQUIREAUTH"] = "scram-sha-256";
            start.Environment["PGSSLMODE"] = "disable";
        }
        using var child = Process.Start(start) ?? throw new IOException($"Could not start {program}.");
        try
        {
            DatabaseJob.Attach(job, child);
            // Drain both pipes, but never forward SQL, credentials or inherited process output.
            if (start.RedirectStandardOutput) child.BeginOutputReadLine();
            if (start.RedirectStandardError) child.BeginErrorReadLine();
            if (sql != null)
            {
                await child.StandardInput.WriteLineAsync(sql.AsMemory(), ct);
                child.StandardInput.Close();
            }
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeout.CancelAfter(TimeSpan.FromSeconds(program == "initdb" ? 90 : 40));
            await child.WaitForExitAsync(timeout.Token);
            if (child.ExitCode != 0)
            {
                string hint = !bin.All(char.IsAscii) || !start.WorkingDirectory.All(char.IsAscii)
                    ? "Check that the installation and Windows profile paths use characters supported by the Windows system locale."
                    : "Check the database folder and free disk space.";
                throw new IOException($"Echoes could not run {program} (exit {child.ExitCode}). {hint}");
            }
        }
        catch
        {
            if (!child.HasExited) child.Kill(entireProcessTree: true);
            throw;
        }
    }

    async Task StopClusterAsync()
    {
        if (running == null) return;
        string root = running;
        running = null;
        await RunAsync(root, "pg_ctl", ["-D", "data", "-w", "-t", "10", "-m", "fast", "stop"],
            CancellationToken.None);
    }

    public async ValueTask DisposeAsync()
    {
        if (job.IsClosed) return;
        try { await StopClusterAsync(); }
        finally
        {
            job.Dispose();
            lease?.Dispose();
        }
    }

    // The OS closes this unnamed job on companion loss, including pg_ctl's detached server.
    static class DatabaseJob
    {
        const uint KillOnClose = 0x2000;
        const int ExtendedLimitInformation = 9;

        [StructLayout(LayoutKind.Sequential)]
        struct JobLimits
        {
            public long ProcessTime, JobTime;
            public uint Flags;
            public nuint MinWorkingSet, MaxWorkingSet;
            public uint ActiveProcessLimit;
            public nuint Affinity;
            public uint PriorityClass, SchedulingClass;
            public ulong ReadOperations, WriteOperations, OtherOperations, ReadBytes, WriteBytes, OtherBytes;
            public nuint ProcessMemoryLimit, JobMemoryLimit, PeakProcessMemory, PeakJobMemory;
        }

        [DllImport("kernel32.dll", SetLastError = true)]
        static extern SafeFileHandle CreateJobObjectW(IntPtr attributes, IntPtr name);
        [DllImport("kernel32.dll", SetLastError = true)]
        static extern bool SetInformationJobObject(SafeFileHandle job, int info, ref JobLimits limits, int length);
        [DllImport("kernel32.dll", SetLastError = true)]
        static extern bool AssignProcessToJobObject(SafeFileHandle job, SafeProcessHandle process);

        public static SafeFileHandle Create()
        {
            var handle = CreateJobObjectW(IntPtr.Zero, IntPtr.Zero);
            var limits = new JobLimits { Flags = KillOnClose };
            if (!handle.IsInvalid && SetInformationJobObject(handle, ExtendedLimitInformation, ref limits, Marshal.SizeOf<JobLimits>()))
                return handle;
            var failure = new Win32Exception();
            handle.Dispose();
            throw failure;
        }

        public static void Attach(SafeFileHandle handle, Process child)
        {
            if (!AssignProcessToJobObject(handle, child.SafeHandle) && !child.HasExited)
                throw new Win32Exception();
        }
    }
}
