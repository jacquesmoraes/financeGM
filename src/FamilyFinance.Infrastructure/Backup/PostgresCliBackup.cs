using System.Diagnostics;
using FamilyFinance.Application.Abstractions;
using FamilyFinance.Application.Common;
using FamilyFinance.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Options;
using Npgsql;

namespace FamilyFinance.Infrastructure.Backup;

public sealed class PostgresCliBackup : IDatabaseBackup
{
    private static readonly TimeSpan Timeout = TimeSpan.FromMinutes(5);
    private readonly BackupOptions _options;
    private readonly string _connectionString;

    public PostgresCliBackup(IOptions<BackupOptions> options, IConfiguration configuration)
    {
        _options = options.Value;
        _connectionString = configuration.GetConnectionString("Default")
            ?? throw new InvalidOperationException("ConnectionStrings:Default não configurada.");
    }

    public async Task DumpAsync(string destinationPath, CancellationToken cancellationToken)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(destinationPath)!);
        var target = await ResolveTargetAsync(cancellationToken);
        if (target.UseDocker)
        {
            await RunDockerToFileAsync(
                target.Container!,
                ["pg_dump", "-U", target.Username, "-d", target.Database, "-Fc", "--no-owner", "--no-acl"],
                destinationPath,
                target.Password,
                cancellationToken);
        }
        else
        {
            await RunLocalAsync(
                target.PgDumpPath!,
                [
                    "-h", target.Host,
                    "-p", target.Port.ToString(),
                    "-U", target.Username,
                    "-d", target.Database,
                    "-Fc",
                    "--no-owner",
                    "--no-acl",
                    "-f", destinationPath
                ],
                target.Password,
                cancellationToken);
        }

        if (!File.Exists(destinationPath) || new FileInfo(destinationPath).Length == 0)
        {
            throw new ValidationAppException(new Dictionary<string, string[]>
            {
                ["backup"] = ["Não foi possível gerar o backup do banco."]
            });
        }
    }

    public async Task RestoreAsync(string dumpPath, CancellationToken cancellationToken)
    {
        if (!File.Exists(dumpPath))
        {
            throw new ValidationAppException(new Dictionary<string, string[]>
            {
                ["file"] = ["O arquivo de backup está incompleto."]
            });
        }

        var target = await ResolveTargetAsync(cancellationToken);
        await TerminateConnectionsAsync(target, cancellationToken);

        if (target.UseDocker)
        {
            await RunDockerFromFileAsync(
                target.Container!,
                [
                    "pg_restore",
                    "-U", target.Username,
                    "-d", target.Database,
                    "--clean",
                    "--if-exists",
                    "--no-owner",
                    "--no-acl",
                    "--exit-on-error"
                ],
                dumpPath,
                target.Password,
                cancellationToken);
        }
        else
        {
            await RunLocalAsync(
                target.PgRestorePath!,
                [
                    "-h", target.Host,
                    "-p", target.Port.ToString(),
                    "-U", target.Username,
                    "-d", target.Database,
                    "--clean",
                    "--if-exists",
                    "--no-owner",
                    "--no-acl",
                    "--exit-on-error",
                    dumpPath
                ],
                target.Password,
                cancellationToken);
        }

        NpgsqlConnection.ClearAllPools();
    }

    public async Task VerifyDumpAsync(string dumpPath, CancellationToken cancellationToken)
    {
        if (!File.Exists(dumpPath) || new FileInfo(dumpPath).Length == 0)
        {
            throw IncompleteDump();
        }

        var target = await ResolveTargetAsync(cancellationToken);
        if (target.UseDocker)
        {
            await RunDockerFromFileAsync(
                target.Container!,
                ["pg_restore", "--list"],
                dumpPath,
                target.Password,
                cancellationToken);
        }
        else
        {
            await RunLocalAsync(
                target.PgRestorePath!,
                ["--list", dumpPath],
                target.Password,
                cancellationToken);
        }
    }

    public async Task<string> CreateScratchDatabaseAsync(CancellationToken cancellationToken)
    {
        var name = "ffscratch_" + Guid.NewGuid().ToString("N");
        await using var connection = await OpenMaintenanceAsync(cancellationToken);
        await using var command = new NpgsqlCommand($"CREATE DATABASE \"{name}\"", connection);
        await command.ExecuteNonQueryAsync(cancellationToken);
        return name;
    }

    public async Task RestoreToDatabaseAsync(string dumpPath, string databaseName, CancellationToken cancellationToken)
    {
        EnsureScratchName(databaseName);
        if (!File.Exists(dumpPath))
        {
            throw IncompleteDump();
        }

        var target = await ResolveTargetAsync(cancellationToken);
        if (target.UseDocker)
        {
            await RunDockerFromFileAsync(
                target.Container!,
                [
                    "pg_restore",
                    "-U", target.Username,
                    "-d", databaseName,
                    "--no-owner",
                    "--no-acl",
                    "--exit-on-error"
                ],
                dumpPath,
                target.Password,
                cancellationToken);
        }
        else
        {
            await RunLocalAsync(
                target.PgRestorePath!,
                [
                    "-h", target.Host,
                    "-p", target.Port.ToString(),
                    "-U", target.Username,
                    "-d", databaseName,
                    "--no-owner",
                    "--no-acl",
                    "--exit-on-error",
                    dumpPath
                ],
                target.Password,
                cancellationToken);
        }

        NpgsqlConnection.ClearAllPools();
        await EnsureDatabaseIntegrityAsync(databaseName, cancellationToken);
    }

    public async Task ApplyCurrentSchemaAsync(string databaseName, CancellationToken cancellationToken)
    {
        EnsureScratchName(databaseName);
        var builder = new NpgsqlConnectionStringBuilder(_connectionString) { Database = databaseName };
        var options = new DbContextOptionsBuilder<FamilyFinanceDbContext>()
            .UseNpgsql(builder.ConnectionString)
            .Options;
        await using var db = new FamilyFinanceDbContext(options, new WorkspaceContext());
        try
        {
            await db.Database.MigrateAsync(cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            throw IncompleteDump();
        }

        await EnsureDatabaseIntegrityAsync(databaseName, cancellationToken);
        await using var connection = new NpgsqlConnection(builder.ConnectionString);
        await connection.OpenAsync(cancellationToken);
        await using var history = new NpgsqlCommand(
            """SELECT COUNT(*) FROM information_schema.tables WHERE table_schema = 'public' AND table_name = '__EFMigrationsHistory'""",
            connection);
        if (Convert.ToInt32(await history.ExecuteScalarAsync(cancellationToken)) != 1)
        {
            throw IncompleteDump();
        }

        await using var pending = new NpgsqlCommand(
            """SELECT COUNT(*) FROM "__EFMigrationsHistory" """,
            connection);
        if (Convert.ToInt32(await pending.ExecuteScalarAsync(cancellationToken)) == 0)
        {
            throw IncompleteDump();
        }

        var remaining = await db.Database.GetPendingMigrationsAsync(cancellationToken);
        if (remaining.Any())
        {
            throw IncompleteDump();
        }
    }

    public async Task ApplyCurrentSchemaToCurrentDatabaseAsync(CancellationToken cancellationToken)
    {
        var options = new DbContextOptionsBuilder<FamilyFinanceDbContext>()
            .UseNpgsql(_connectionString)
            .Options;
        await using var db = new FamilyFinanceDbContext(options, new WorkspaceContext());
        try
        {
            await db.Database.MigrateAsync(cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            throw IncompleteDump();
        }

        var remaining = await db.Database.GetPendingMigrationsAsync(cancellationToken);
        if (remaining.Any())
        {
            throw IncompleteDump();
        }

        NpgsqlConnection.ClearAllPools();
    }

    public async Task<IReadOnlyList<RestoredDocumentRef>> ReadImportedDocumentsAsync(
        string databaseName,
        CancellationToken cancellationToken)
    {
        EnsureScratchName(databaseName);
        var builder = new NpgsqlConnectionStringBuilder(_connectionString) { Database = databaseName };
        await using var connection = new NpgsqlConnection(builder.ConnectionString);
        await connection.OpenAsync(cancellationToken);
        await using var command = new NpgsqlCommand(
            """SELECT "StoragePath", "Sha256" FROM imported_documents""",
            connection);
        var documents = new List<RestoredDocumentRef>();
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            documents.Add(new RestoredDocumentRef(reader.GetString(0), reader.GetString(1)));
        }

        return documents;
    }

    public async Task DropDatabaseAsync(string databaseName, CancellationToken cancellationToken)
    {
        EnsureScratchName(databaseName);
        NpgsqlConnection.ClearAllPools();
        await using var connection = await OpenMaintenanceAsync(cancellationToken);
        await using (var terminate = new NpgsqlCommand(
            "SELECT pg_terminate_backend(pid) FROM pg_stat_activity WHERE datname = @name AND pid <> pg_backend_pid();",
            connection))
        {
            terminate.Parameters.AddWithValue("name", databaseName);
            await terminate.ExecuteNonQueryAsync(cancellationToken);
        }

        await using var drop = new NpgsqlCommand($"DROP DATABASE IF EXISTS \"{databaseName}\"", connection);
        await drop.ExecuteNonQueryAsync(cancellationToken);
        NpgsqlConnection.ClearAllPools();
    }

    private async Task EnsureDatabaseIntegrityAsync(string databaseName, CancellationToken cancellationToken)
    {
        var builder = new NpgsqlConnectionStringBuilder(_connectionString) { Database = databaseName };
        await using var connection = new NpgsqlConnection(builder.ConnectionString);
        await connection.OpenAsync(cancellationToken);
        await using var ping = new NpgsqlCommand("SELECT 1", connection);
        await ping.ExecuteScalarAsync(cancellationToken);
        await using var tables = new NpgsqlCommand(
            "SELECT COUNT(*) FROM information_schema.tables WHERE table_schema = 'public' AND table_name = 'imported_documents'",
            connection);
        var count = Convert.ToInt32(await tables.ExecuteScalarAsync(cancellationToken));
        if (count != 1)
        {
            throw IncompleteDump();
        }
    }

    private async Task<NpgsqlConnection> OpenMaintenanceAsync(CancellationToken cancellationToken)
    {
        var builder = new NpgsqlConnectionStringBuilder(_connectionString) { Database = "postgres" };
        var connection = new NpgsqlConnection(builder.ConnectionString);
        await connection.OpenAsync(cancellationToken);
        return connection;
    }

    private static void EnsureScratchName(string databaseName)
    {
        if (databaseName.Length != 42 || !databaseName.StartsWith("ffscratch_", StringComparison.Ordinal)
            || databaseName["ffscratch_".Length..].Any(ch => ch is not (>= '0' and <= '9') and not (>= 'a' and <= 'f')))
        {
            throw BackupFailed();
        }
    }

    private static ValidationAppException IncompleteDump()
        => new(new Dictionary<string, string[]>
        {
            ["file"] = ["O arquivo de backup está incompleto ou incompatível."]
        });

    private async Task TerminateConnectionsAsync(PostgresTarget target, CancellationToken cancellationToken)
    {
        const string sql =
            "SELECT pg_terminate_backend(pid) FROM pg_stat_activity WHERE datname = current_database() AND pid <> pg_backend_pid();";

        if (target.UseDocker)
        {
            await RunDockerAsync(
                target.Container!,
                ["psql", "-U", target.Username, "-d", target.Database, "-v", "ON_ERROR_STOP=1", "-c", sql],
                target.Password,
                cancellationToken);
            return;
        }

        await using var connection = new NpgsqlConnection(_connectionString);
        await connection.OpenAsync(cancellationToken);
        await using var command = new NpgsqlCommand(sql, connection);
        await command.ExecuteNonQueryAsync(cancellationToken);
        await connection.CloseAsync();
        NpgsqlConnection.ClearAllPools();
    }

    private async Task<PostgresTarget> ResolveTargetAsync(CancellationToken cancellationToken)
    {
        var builder = new NpgsqlConnectionStringBuilder(_connectionString);
        var host = string.IsNullOrWhiteSpace(builder.Host) ? "localhost" : builder.Host;
        var port = builder.Port == 0 ? 5432 : builder.Port;
        var database = builder.Database ?? "familyfinance";
        var username = builder.Username ?? "familyfinance";
        var password = builder.Password ?? string.Empty;

        var dumpPath = FirstExisting(_options.PgDumpPath, FindOnPath("pg_dump"));
        var restorePath = FirstExisting(_options.PgRestorePath, FindOnPath("pg_restore"));
        if (dumpPath is not null && restorePath is not null)
        {
            return new PostgresTarget(false, host, port, database, username, password, dumpPath, restorePath, null);
        }

        var container = await FindDockerContainerAsync(port, cancellationToken);
        if (container is not null)
        {
            return new PostgresTarget(true, host, port, database, username, password, null, null, container);
        }

        throw new ValidationAppException(new Dictionary<string, string[]>
        {
            ["backup"] = ["Não foi possível localizar o pg_dump/pg_restore nem o container do PostgreSQL."]
        });
    }

    private async Task<string?> FindDockerContainerAsync(int port, CancellationToken cancellationToken)
    {
        var docker = FindDockerExecutable();
        if (docker is null)
        {
            return null;
        }

        if (!string.IsNullOrWhiteSpace(_options.DockerContainer))
        {
            var configured = await RunProcessAsync(
                docker,
                ["inspect", "-f", "{{.State.Running}}", _options.DockerContainer],
                password: null,
                stdoutPath: null,
                stdinPath: null,
                cancellationToken,
                throwOnError: false);
            if (configured.ExitCode == 0 && configured.Stdout.Trim().Equals("true", StringComparison.OrdinalIgnoreCase))
            {
                return _options.DockerContainer;
            }
        }

        var published = await RunProcessAsync(
            docker,
            ["ps", "--format", "{{.ID}} {{.Ports}}"],
            password: null,
            stdoutPath: null,
            stdinPath: null,
            cancellationToken,
            throwOnError: false);
        foreach (var line in published.Stdout.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries))
        {
            var parts = line.Split(' ', 2, StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length == 2 && parts[1].Contains($":{port}->", StringComparison.Ordinal))
            {
                return parts[0].Trim();
            }
        }

        return null;
    }

    private static async Task RunLocalAsync(
        string fileName,
        IReadOnlyList<string> arguments,
        string password,
        CancellationToken cancellationToken)
    {
        var result = await RunProcessAsync(fileName, arguments, password, stdoutPath: null, stdinPath: null, cancellationToken);
        if (result.ExitCode != 0)
        {
            throw BackupFailed();
        }
    }

    private static async Task RunDockerAsync(
        string container,
        IReadOnlyList<string> command,
        string password,
        CancellationToken cancellationToken)
    {
        var arguments = new List<string> { "exec", "-e", "PGPASSWORD=" + password, container };
        arguments.AddRange(command);
        var result = await RunProcessAsync(FindDockerExecutable() ?? "docker", arguments, password: null, stdoutPath: null, stdinPath: null, cancellationToken);
        if (result.ExitCode != 0)
        {
            throw BackupFailed();
        }
    }

    private static async Task RunDockerToFileAsync(
        string container,
        IReadOnlyList<string> command,
        string destinationPath,
        string password,
        CancellationToken cancellationToken)
    {
        var arguments = new List<string> { "exec", "-e", "PGPASSWORD=" + password, container };
        arguments.AddRange(command);
        var result = await RunProcessAsync(FindDockerExecutable() ?? "docker", arguments, password: null, stdoutPath: destinationPath, stdinPath: null, cancellationToken);
        if (result.ExitCode != 0)
        {
            throw BackupFailed();
        }
    }

    private static async Task RunDockerFromFileAsync(
        string container,
        IReadOnlyList<string> command,
        string sourcePath,
        string password,
        CancellationToken cancellationToken)
    {
        var arguments = new List<string> { "exec", "-i", "-e", "PGPASSWORD=" + password, container };
        arguments.AddRange(command);
        var result = await RunProcessAsync(FindDockerExecutable() ?? "docker", arguments, password: null, stdoutPath: null, stdinPath: sourcePath, cancellationToken);
        if (result.ExitCode != 0)
        {
            throw BackupFailed();
        }
    }

    private static async Task<ProcessResult> RunProcessAsync(
        string fileName,
        IReadOnlyList<string> arguments,
        string? password,
        string? stdoutPath,
        string? stdinPath,
        CancellationToken cancellationToken,
        bool throwOnError = true)
    {
        var startInfo = new ProcessStartInfo
        {
            FileName = fileName,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            RedirectStandardInput = stdinPath is not null,
            UseShellExecute = false,
            CreateNoWindow = true
        };
        foreach (var argument in arguments)
        {
            startInfo.ArgumentList.Add(argument);
        }

        if (!string.IsNullOrEmpty(password))
        {
            startInfo.Environment["PGPASSWORD"] = password;
        }

        using var process = new Process { StartInfo = startInfo };
        try
        {
            if (!process.Start())
            {
                throw BackupFailed();
            }
        }
        catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            if (!throwOnError)
            {
                return new ProcessResult(-1, string.Empty);
            }

            throw BackupFailed();
        }

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(Timeout);

        var stderrTask = process.StandardError.ReadToEndAsync(timeout.Token);
        Task stdoutTask;
        FileStream? stdoutFile = null;
        if (stdoutPath is not null)
        {
            stdoutFile = File.Create(stdoutPath);
            stdoutTask = process.StandardOutput.BaseStream.CopyToAsync(stdoutFile, timeout.Token);
        }
        else
        {
            stdoutTask = process.StandardOutput.ReadToEndAsync(timeout.Token);
        }

        if (stdinPath is not null)
        {
            await using (var input = File.OpenRead(stdinPath))
            {
                await input.CopyToAsync(process.StandardInput.BaseStream, timeout.Token);
            }

            process.StandardInput.Close();
        }

        try
        {
            await process.WaitForExitAsync(timeout.Token);
            await stdoutTask;
            await stderrTask;
        }
        catch (OperationCanceledException)
        {
            TryKill(process);
            throw BackupFailed();
        }
        finally
        {
            if (stdoutFile is not null)
            {
                await stdoutFile.DisposeAsync();
            }
        }

        var stdout = stdoutTask is Task<string> textTask ? textTask.Result : string.Empty;
        if (throwOnError && process.ExitCode != 0)
        {
            throw BackupFailed();
        }

        return new ProcessResult(process.ExitCode, stdout);
    }

    private static string? FindDockerExecutable()
    {
        var fromPath = FindOnPath("docker");
        if (fromPath is not null)
        {
            return fromPath;
        }

        if (!OperatingSystem.IsWindows())
        {
            return File.Exists("/usr/bin/docker") ? "/usr/bin/docker" : null;
        }

        var dockerExe = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
            "Docker",
            "Docker",
            "resources",
            "bin",
            "docker.exe");
        return File.Exists(dockerExe) ? dockerExe : null;
    }

    private static string? FindOnPath(string fileName)
    {
        var extensions = OperatingSystem.IsWindows()
            ? (Environment.GetEnvironmentVariable("PATHEXT") ?? ".EXE").Split(';', StringSplitOptions.RemoveEmptyEntries)
            : [string.Empty];
        var paths = (Environment.GetEnvironmentVariable("PATH") ?? string.Empty)
            .Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries);

        foreach (var directory in paths)
        {
            foreach (var extension in extensions)
            {
                var candidate = Path.Combine(directory.Trim(), fileName + (OperatingSystem.IsWindows() && !fileName.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? extension : string.Empty));
                if (File.Exists(candidate))
                {
                    return candidate;
                }
            }

            if (!OperatingSystem.IsWindows())
            {
                var bare = Path.Combine(directory.Trim(), fileName);
                if (File.Exists(bare))
                {
                    return bare;
                }
            }
        }

        return null;
    }

    private static string? FirstExisting(params string?[] paths)
        => paths.FirstOrDefault(path => !string.IsNullOrWhiteSpace(path) && File.Exists(path));

    private static void TryKill(Process process)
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
        }
    }

    private static ValidationAppException BackupFailed()
        => new(new Dictionary<string, string[]>
        {
            ["backup"] = ["Não foi possível concluir a operação de backup do banco."]
        });

    private sealed record PostgresTarget(
        bool UseDocker,
        string Host,
        int Port,
        string Database,
        string Username,
        string Password,
        string? PgDumpPath,
        string? PgRestorePath,
        string? Container);

    private sealed record ProcessResult(int ExitCode, string Stdout);
}
