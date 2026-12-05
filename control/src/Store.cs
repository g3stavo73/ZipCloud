using System.Data;
using System.Globalization;
using System.Text.Json;
using Microsoft.Data.Sqlite;

namespace ZipCloud.Control;

public sealed class Store
{
    private readonly string _connectionString;

    public Store(string databasePath)
    {
        var directory = Path.GetDirectoryName(Path.GetFullPath(databasePath));
        if (!string.IsNullOrWhiteSpace(directory))
        {
            Directory.CreateDirectory(directory);
        }

        _connectionString = new SqliteConnectionStringBuilder
        {
            DataSource = databasePath,
        }.ToString();
    }

    public void Initialize()
    {
        using var connection = Open();
        using var command = connection.CreateCommand();
        command.CommandText = """
            PRAGMA journal_mode = WAL;

            CREATE TABLE IF NOT EXISTS allocations (
                id TEXT PRIMARY KEY,
                tenant_id TEXT NOT NULL,
                profile_id TEXT NOT NULL,
                name TEXT NOT NULL,
                status TEXT NOT NULL,
                provider TEXT NOT NULL,
                provider_instance_id TEXT NULL,
                region TEXT NOT NULL,
                gpu TEXT NOT NULL,
                vram_gb INTEGER NOT NULL,
                cpu TEXT NOT NULL,
                ram_gb INTEGER NOT NULL,
                storage_gb INTEGER NOT NULL,
                hourly_rate REAL NOT NULL,
                created_at TEXT NOT NULL,
                started_at TEXT NULL,
                stopped_at TEXT NULL,
                last_error TEXT NULL
            );

            CREATE INDEX IF NOT EXISTS ix_allocations_tenant_status
                ON allocations (tenant_id, status, created_at);

            CREATE TABLE IF NOT EXISTS jobs (
                id TEXT PRIMARY KEY,
                tenant_id TEXT NOT NULL,
                name TEXT NOT NULL,
                kind TEXT NOT NULL,
                profile_id TEXT NOT NULL,
                allocation_id TEXT NULL,
                status TEXT NOT NULL,
                progress REAL NOT NULL,
                queued_at TEXT NOT NULL,
                started_at TEXT NULL,
                finished_at TEXT NULL,
                cost REAL NOT NULL,
                last_error TEXT NULL
            );

            CREATE INDEX IF NOT EXISTS ix_jobs_tenant_queued
                ON jobs (tenant_id, queued_at);

            CREATE TABLE IF NOT EXISTS compute_plans (
                id TEXT PRIMARY KEY,
                tenant_id TEXT NOT NULL,
                name TEXT NOT NULL,
                workload TEXT NOT NULL,
                framework TEXT NOT NULL,
                cpu_cores INTEGER NOT NULL,
                memory_mb INTEGER NOT NULL,
                accelerator_units INTEGER NOT NULL,
                gpu_count INTEGER NOT NULL,
                vram_mb INTEGER NOT NULL,
                status TEXT NOT NULL,
                plan_json TEXT NOT NULL,
                reasons_json TEXT NOT NULL,
                created_at TEXT NOT NULL
            );

            CREATE INDEX IF NOT EXISTS ix_compute_plans_tenant_created
                ON compute_plans (tenant_id, created_at);

            CREATE TABLE IF NOT EXISTS ai_environments (
                id TEXT PRIMARY KEY,
                tenant_id TEXT NOT NULL,
                name TEXT NOT NULL,
                workload TEXT NOT NULL,
                framework TEXT NOT NULL,
                cpu_cores INTEGER NOT NULL,
                memory_mb INTEGER NOT NULL,
                accelerator_units INTEGER NOT NULL,
                gpu_count INTEGER NOT NULL,
                vram_mb INTEGER NOT NULL,
                matrix_size INTEGER NOT NULL,
                threads INTEGER NOT NULL,
                status TEXT NOT NULL,
                plan_id TEXT NOT NULL,
                plan_json TEXT NOT NULL,
                reasons_json TEXT NOT NULL,
                created_at TEXT NOT NULL,
                updated_at TEXT NOT NULL,
                validated_at TEXT NULL
            );

            CREATE UNIQUE INDEX IF NOT EXISTS ux_ai_environments_tenant_name
                ON ai_environments (tenant_id, name);

            CREATE INDEX IF NOT EXISTS ix_ai_environments_tenant_created
                ON ai_environments (tenant_id, created_at);

            CREATE TABLE IF NOT EXISTS users (
                id TEXT PRIMARY KEY,
                tenant_id TEXT NOT NULL,
                provider TEXT NOT NULL,
                subject TEXT NOT NULL,
                email TEXT NOT NULL,
                name TEXT NOT NULL,
                created_at TEXT NOT NULL,
                last_login_at TEXT NOT NULL
            );

            CREATE UNIQUE INDEX IF NOT EXISTS ux_users_tenant_provider_subject
                ON users (tenant_id, provider, subject);

            CREATE TABLE IF NOT EXISTS refresh_tokens (
                id TEXT PRIMARY KEY,
                user_id TEXT NOT NULL,
                token_hash TEXT NOT NULL UNIQUE,
                created_at TEXT NOT NULL,
                expires_at TEXT NOT NULL,
                revoked_at TEXT NULL
            );

            CREATE INDEX IF NOT EXISTS ix_refresh_tokens_user
                ON refresh_tokens (user_id, expires_at);
            """;
        command.ExecuteNonQuery();
        EnsureColumn(connection, "jobs", "result_json", "TEXT NULL");
        EnsureColumn(connection, "jobs", "environment_id", "TEXT NULL");
    }

    private static void EnsureColumn(
        SqliteConnection connection,
        string table,
        string column,
        string definition)
    {
        using var check = connection.CreateCommand();
        check.CommandText = $"PRAGMA table_info({table});";
        using (var reader = check.ExecuteReader())
        {
            while (reader.Read())
            {
                if (string.Equals(reader.GetString(1), column, StringComparison.OrdinalIgnoreCase))
                {
                    return;
                }
            }
        }

        using var alter = connection.CreateCommand();
        alter.CommandText = $"ALTER TABLE {table} ADD COLUMN {column} {definition};";
        alter.ExecuteNonQuery();
    }

    public List<Allocation> ListAllocations(string tenantId, bool includeInactive = false)
    {
        using var connection = Open();
        using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT id, tenant_id, profile_id, name, status, provider, provider_instance_id,
                   region, gpu, vram_gb, cpu, ram_gb, storage_gb, hourly_rate,
                   created_at, started_at, stopped_at, last_error
            FROM allocations
            WHERE tenant_id = $tenant
            ORDER BY created_at DESC;
            """;
        command.Parameters.AddWithValue("$tenant", tenantId);
        using var reader = command.ExecuteReader();
        var results = new List<Allocation>();
        while (reader.Read())
        {
            var allocation = ReadAllocation(reader);
            if (includeInactive || AllocationStatus.IsActive(allocation.Status))
            {
                results.Add(allocation);
            }
        }
        return results;
    }

    public Allocation? GetAllocation(string id, string tenantId)
    {
        using var connection = Open();
        using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT id, tenant_id, profile_id, name, status, provider, provider_instance_id,
                   region, gpu, vram_gb, cpu, ram_gb, storage_gb, hourly_rate,
                   created_at, started_at, stopped_at, last_error
            FROM allocations
            WHERE id = $id AND tenant_id = $tenant
            LIMIT 1;
            """;
        command.Parameters.AddWithValue("$id", id);
        command.Parameters.AddWithValue("$tenant", tenantId);
        using var reader = command.ExecuteReader();
        return reader.Read() ? ReadAllocation(reader) : null;
    }

    public void InsertAllocation(Allocation allocation)
    {
        using var connection = Open();
        using var command = connection.CreateCommand();
        command.CommandText = """
            INSERT INTO allocations (
                id, tenant_id, profile_id, name, status, provider, provider_instance_id,
                region, gpu, vram_gb, cpu, ram_gb, storage_gb, hourly_rate,
                created_at, started_at, stopped_at, last_error
            ) VALUES (
                $id, $tenant, $profile, $name, $status, $provider, $provider_instance,
                $region, $gpu, $vram, $cpu, $ram, $storage, $rate,
                $created, $started, $stopped, $error
            );
            """;
        AddAllocationParameters(command, allocation);
        command.ExecuteNonQuery();
    }

    public void UpdateAllocation(Allocation allocation)
    {
        using var connection = Open();
        using var command = connection.CreateCommand();
        command.CommandText = """
            UPDATE allocations SET
                profile_id = $profile,
                name = $name,
                status = $status,
                provider = $provider,
                provider_instance_id = $provider_instance,
                region = $region,
                gpu = $gpu,
                vram_gb = $vram,
                cpu = $cpu,
                ram_gb = $ram,
                storage_gb = $storage,
                hourly_rate = $rate,
                started_at = $started,
                stopped_at = $stopped,
                last_error = $error
            WHERE id = $id AND tenant_id = $tenant;
            """;
        AddAllocationParameters(command, allocation);
        command.ExecuteNonQuery();
    }

    public List<Job> ListJobs(string tenantId)
    {
        using var connection = Open();
        using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT id, tenant_id, name, kind, profile_id, allocation_id, environment_id,
                   status, progress, queued_at, started_at, finished_at, cost, last_error,
                   result_json
            FROM jobs
            WHERE tenant_id = $tenant
            ORDER BY queued_at DESC;
            """;
        command.Parameters.AddWithValue("$tenant", tenantId);
        using var reader = command.ExecuteReader();
        var results = new List<Job>();
        while (reader.Read())
        {
            results.Add(ReadJob(reader));
        }
        return results;
    }

    public Job? GetJob(string id, string tenantId)
    {
        using var connection = Open();
        using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT id, tenant_id, name, kind, profile_id, allocation_id, environment_id,
                   status, progress, queued_at, started_at, finished_at, cost, last_error,
                   result_json
            FROM jobs
            WHERE id = $id AND tenant_id = $tenant
            LIMIT 1;
            """;
        command.Parameters.AddWithValue("$id", id);
        command.Parameters.AddWithValue("$tenant", tenantId);
        using var reader = command.ExecuteReader();
        return reader.Read() ? ReadJob(reader) : null;
    }

    public void InsertJob(Job job)
    {
        using var connection = Open();
        using var command = connection.CreateCommand();
        command.CommandText = """
            INSERT INTO jobs (
                id, tenant_id, name, kind, profile_id, allocation_id, environment_id,
                status, progress, queued_at, started_at, finished_at, cost, last_error,
                result_json
            ) VALUES (
                $id, $tenant, $name, $kind, $profile, $allocation, $environment,
                $status, $progress, $queued, $started, $finished, $cost, $error, $result
            );
            """;
        AddJobParameters(command, job);
        command.ExecuteNonQuery();
    }

    public void UpdateJob(Job job)
    {
        using var connection = Open();
        using var command = connection.CreateCommand();
        command.CommandText = """
            UPDATE jobs SET
                name = $name,
                kind = $kind,
                profile_id = $profile,
                allocation_id = $allocation,
                environment_id = $environment,
                status = $status,
                progress = $progress,
                queued_at = $queued,
                started_at = $started,
                finished_at = $finished,
                cost = $cost,
                last_error = $error,
                result_json = $result
            WHERE id = $id AND tenant_id = $tenant;
            """;
        AddJobParameters(command, job);
        command.ExecuteNonQuery();
    }

    public List<ComputePlan> ListComputePlans(string tenantId)
    {
        using var connection = Open();
        using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT id, tenant_id, name, workload, framework, cpu_cores, memory_mb,
                   accelerator_units, gpu_count, vram_mb, status, plan_json,
                   reasons_json, created_at
            FROM compute_plans
            WHERE tenant_id = $tenant
            ORDER BY created_at DESC;
            """;
        command.Parameters.AddWithValue("$tenant", tenantId);
        using var reader = command.ExecuteReader();
        var results = new List<ComputePlan>();
        while (reader.Read())
        {
            results.Add(ReadComputePlan(reader));
        }
        return results;
    }

    public ComputePlan? GetComputePlan(string id, string tenantId)
    {
        using var connection = Open();
        using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT id, tenant_id, name, workload, framework, cpu_cores, memory_mb,
                   accelerator_units, gpu_count, vram_mb, status, plan_json,
                   reasons_json, created_at
            FROM compute_plans
            WHERE id = $id AND tenant_id = $tenant
            LIMIT 1;
            """;
        command.Parameters.AddWithValue("$id", id);
        command.Parameters.AddWithValue("$tenant", tenantId);
        using var reader = command.ExecuteReader();
        return reader.Read() ? ReadComputePlan(reader) : null;
    }

    public void InsertComputePlan(ComputePlan plan)
    {
        using var connection = Open();
        using var command = connection.CreateCommand();
        command.CommandText = """
            INSERT INTO compute_plans (
                id, tenant_id, name, workload, framework, cpu_cores, memory_mb,
                accelerator_units, gpu_count, vram_mb, status, plan_json,
                reasons_json, created_at
            ) VALUES (
                $id, $tenant, $name, $workload, $framework, $cores, $memory,
                $accelerators, $gpus, $vram, $status, $plan,
                $reasons, $created
            );
            """;
        command.Parameters.AddWithValue("$id", plan.Id);
        command.Parameters.AddWithValue("$tenant", plan.TenantId);
        command.Parameters.AddWithValue("$name", plan.Name);
        command.Parameters.AddWithValue("$workload", plan.Workload);
        command.Parameters.AddWithValue("$framework", plan.Framework);
        command.Parameters.AddWithValue("$cores", plan.CpuCores);
        command.Parameters.AddWithValue("$memory", plan.MemoryMb);
        command.Parameters.AddWithValue("$accelerators", plan.AcceleratorUnits);
        command.Parameters.AddWithValue("$gpus", plan.GpuCount);
        command.Parameters.AddWithValue("$vram", plan.VramMb);
        command.Parameters.AddWithValue("$status", plan.Status);
        command.Parameters.AddWithValue("$plan", plan.PlanJson);
        command.Parameters.AddWithValue("$reasons", JsonSerializer.Serialize(plan.Reasons));
        command.Parameters.AddWithValue("$created", plan.CreatedAt.ToString("O", CultureInfo.InvariantCulture));
        command.ExecuteNonQuery();
    }

    public List<AiEnvironment> ListEnvironments(string tenantId)
    {
        using var connection = Open();
        using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT id, tenant_id, name, workload, framework, cpu_cores, memory_mb,
                   accelerator_units, gpu_count, vram_mb, matrix_size, threads, status,
                   plan_id, plan_json, reasons_json, created_at, updated_at, validated_at
            FROM ai_environments
            WHERE tenant_id = $tenant
            ORDER BY created_at DESC;
            """;
        command.Parameters.AddWithValue("$tenant", tenantId);
        using var reader = command.ExecuteReader();
        var results = new List<AiEnvironment>();
        while (reader.Read())
        {
            results.Add(ReadEnvironment(reader));
        }
        return results;
    }

    public AiEnvironment? GetEnvironment(string id, string tenantId)
    {
        using var connection = Open();
        using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT id, tenant_id, name, workload, framework, cpu_cores, memory_mb,
                   accelerator_units, gpu_count, vram_mb, matrix_size, threads, status,
                   plan_id, plan_json, reasons_json, created_at, updated_at, validated_at
            FROM ai_environments
            WHERE id = $id AND tenant_id = $tenant
            LIMIT 1;
            """;
        command.Parameters.AddWithValue("$id", id);
        command.Parameters.AddWithValue("$tenant", tenantId);
        using var reader = command.ExecuteReader();
        return reader.Read() ? ReadEnvironment(reader) : null;
    }

    public AiEnvironment? GetEnvironmentByName(string name, string tenantId)
    {
        using var connection = Open();
        using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT id, tenant_id, name, workload, framework, cpu_cores, memory_mb,
                   accelerator_units, gpu_count, vram_mb, matrix_size, threads, status,
                   plan_id, plan_json, reasons_json, created_at, updated_at, validated_at
            FROM ai_environments
            WHERE name = $name AND tenant_id = $tenant
            LIMIT 1;
            """;
        command.Parameters.AddWithValue("$name", name);
        command.Parameters.AddWithValue("$tenant", tenantId);
        using var reader = command.ExecuteReader();
        return reader.Read() ? ReadEnvironment(reader) : null;
    }

    public void InsertEnvironment(AiEnvironment environment)
    {
        using var connection = Open();
        using var command = connection.CreateCommand();
        command.CommandText = """
            INSERT INTO ai_environments (
                id, tenant_id, name, workload, framework, cpu_cores, memory_mb,
                accelerator_units, gpu_count, vram_mb, matrix_size, threads, status,
                plan_id, plan_json, reasons_json, created_at, updated_at, validated_at
            ) VALUES (
                $id, $tenant, $name, $workload, $framework, $cores, $memory,
                $accelerators, $gpus, $vram, $matrix, $threads, $status,
                $plan_id, $plan_json, $reasons, $created, $updated, $validated
            );
            """;
        AddEnvironmentParameters(command, environment);
        command.ExecuteNonQuery();
    }

    public void UpdateEnvironment(AiEnvironment environment)
    {
        using var connection = Open();
        using var command = connection.CreateCommand();
        command.CommandText = """
            UPDATE ai_environments SET
                name = $name,
                workload = $workload,
                framework = $framework,
                cpu_cores = $cores,
                memory_mb = $memory,
                accelerator_units = $accelerators,
                gpu_count = $gpus,
                vram_mb = $vram,
                matrix_size = $matrix,
                threads = $threads,
                status = $status,
                plan_id = $plan_id,
                plan_json = $plan_json,
                reasons_json = $reasons,
                updated_at = $updated,
                validated_at = $validated
            WHERE id = $id AND tenant_id = $tenant;
            """;
        AddEnvironmentParameters(command, environment);
        command.ExecuteNonQuery();
    }

    public bool DeleteEnvironment(string id, string tenantId)
    {
        using var connection = Open();
        using var command = connection.CreateCommand();
        command.CommandText = "DELETE FROM ai_environments WHERE id = $id AND tenant_id = $tenant;";
        command.Parameters.AddWithValue("$id", id);
        command.Parameters.AddWithValue("$tenant", tenantId);
        return command.ExecuteNonQuery() > 0;
    }

    public int CountJobsForEnvironment(string tenantId, string environmentId, bool activeOnly)
    {
        using var connection = Open();
        using var command = connection.CreateCommand();
        command.CommandText = activeOnly
            ? """
              SELECT COUNT(*) FROM jobs
              WHERE tenant_id = $tenant AND environment_id = $environment
                AND status IN ('queued', 'running');
              """
            : """
              SELECT COUNT(*) FROM jobs
              WHERE tenant_id = $tenant AND environment_id = $environment;
              """;
        command.Parameters.AddWithValue("$tenant", tenantId);
        command.Parameters.AddWithValue("$environment", environmentId);
        return Convert.ToInt32(command.ExecuteScalar(), CultureInfo.InvariantCulture);
    }

    public User UpsertUser(
        string tenantId,
        string provider,
        string subject,
        string email,
        string name)
    {
        var now = DateTimeOffset.UtcNow;
        using var connection = Open();
        using var command = connection.CreateCommand();
        command.CommandText = """
            INSERT INTO users (
                id, tenant_id, provider, subject, email, name, created_at, last_login_at
            ) VALUES (
                $id, $tenant, $provider, $subject, $email, $name, $created, $login
            )
            ON CONFLICT (tenant_id, provider, subject) DO UPDATE SET
                email = excluded.email,
                name = excluded.name,
                last_login_at = excluded.last_login_at;
            """;
        command.Parameters.AddWithValue("$id", $"user-{Guid.NewGuid():N}");
        command.Parameters.AddWithValue("$tenant", tenantId);
        command.Parameters.AddWithValue("$provider", provider);
        command.Parameters.AddWithValue("$subject", subject);
        command.Parameters.AddWithValue("$email", email);
        command.Parameters.AddWithValue("$name", name);
        command.Parameters.AddWithValue("$created", now.ToString("O", CultureInfo.InvariantCulture));
        command.Parameters.AddWithValue("$login", now.ToString("O", CultureInfo.InvariantCulture));
        command.ExecuteNonQuery();

        return GetUserByProviderSubject(tenantId, provider, subject)
            ?? throw new InvalidOperationException("User upsert did not return a record.");
    }

    public User? GetUserById(string id, string tenantId)
    {
        using var connection = Open();
        using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT id, tenant_id, provider, subject, email, name, created_at, last_login_at
            FROM users
            WHERE id = $id AND tenant_id = $tenant
            LIMIT 1;
            """;
        command.Parameters.AddWithValue("$id", id);
        command.Parameters.AddWithValue("$tenant", tenantId);
        using var reader = command.ExecuteReader();
        return reader.Read() ? ReadUser(reader) : null;
    }

    public User? GetUserByProviderSubject(string tenantId, string provider, string subject)
    {
        using var connection = Open();
        using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT id, tenant_id, provider, subject, email, name, created_at, last_login_at
            FROM users
            WHERE tenant_id = $tenant AND provider = $provider AND subject = $subject
            LIMIT 1;
            """;
        command.Parameters.AddWithValue("$tenant", tenantId);
        command.Parameters.AddWithValue("$provider", provider);
        command.Parameters.AddWithValue("$subject", subject);
        using var reader = command.ExecuteReader();
        return reader.Read() ? ReadUser(reader) : null;
    }

    public void InsertRefreshToken(RefreshTokenRecord token)
    {
        using var connection = Open();
        using var command = connection.CreateCommand();
        command.CommandText = """
            INSERT INTO refresh_tokens (id, user_id, token_hash, created_at, expires_at, revoked_at)
            VALUES ($id, $user, $hash, $created, $expires, $revoked);
            """;
        command.Parameters.AddWithValue("$id", token.Id);
        command.Parameters.AddWithValue("$user", token.UserId);
        command.Parameters.AddWithValue("$hash", token.TokenHash);
        command.Parameters.AddWithValue("$created", token.CreatedAt.ToString("O", CultureInfo.InvariantCulture));
        command.Parameters.AddWithValue("$expires", token.ExpiresAt.ToString("O", CultureInfo.InvariantCulture));
        command.Parameters.AddWithValue(
            "$revoked",
            (object?)token.RevokedAt?.ToString("O", CultureInfo.InvariantCulture) ?? DBNull.Value);
        command.ExecuteNonQuery();
    }

    public RefreshTokenRecord? GetRefreshToken(string tokenHash)
    {
        using var connection = Open();
        using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT id, user_id, token_hash, created_at, expires_at, revoked_at
            FROM refresh_tokens
            WHERE token_hash = $hash
            LIMIT 1;
            """;
        command.Parameters.AddWithValue("$hash", tokenHash);
        using var reader = command.ExecuteReader();
        return reader.Read() ? ReadRefreshToken(reader) : null;
    }

    public RefreshTokenRecord? ConsumeRefreshToken(string tokenHash, DateTimeOffset now)
    {
        using var connection = Open();
        using var transaction = connection.BeginTransaction(IsolationLevel.Serializable);
        using var select = connection.CreateCommand();
        select.Transaction = transaction;
        select.CommandText = """
            SELECT id, user_id, token_hash, created_at, expires_at, revoked_at
            FROM refresh_tokens
            WHERE token_hash = $hash
              AND revoked_at IS NULL
              AND expires_at > $now
            LIMIT 1;
            """;
        select.Parameters.AddWithValue("$hash", tokenHash);
        select.Parameters.AddWithValue("$now", now.ToString("O", CultureInfo.InvariantCulture));

        RefreshTokenRecord? record;
        using (var reader = select.ExecuteReader())
        {
            record = reader.Read() ? ReadRefreshToken(reader) : null;
        }
        if (record is null)
        {
            transaction.Rollback();
            return null;
        }

        using var update = connection.CreateCommand();
        update.Transaction = transaction;
        update.CommandText = """
            UPDATE refresh_tokens
            SET revoked_at = $now
            WHERE id = $id AND revoked_at IS NULL;
            """;
        update.Parameters.AddWithValue("$now", now.ToString("O", CultureInfo.InvariantCulture));
        update.Parameters.AddWithValue("$id", record.Id);
        if (update.ExecuteNonQuery() != 1)
        {
            transaction.Rollback();
            return null;
        }

        transaction.Commit();
        return record;
    }

    public void RevokeRefreshToken(string tokenHash)
    {
        using var connection = Open();
        using var command = connection.CreateCommand();
        command.CommandText = """
            UPDATE refresh_tokens
            SET revoked_at = $revoked
            WHERE token_hash = $hash AND revoked_at IS NULL;
            """;
        command.Parameters.AddWithValue("$revoked", DateTimeOffset.UtcNow.ToString("O", CultureInfo.InvariantCulture));
        command.Parameters.AddWithValue("$hash", tokenHash);
        command.ExecuteNonQuery();
    }

    private SqliteConnection Open()
    {
        var connection = new SqliteConnection(_connectionString);
        connection.Open();
        return connection;
    }

    private static Allocation ReadAllocation(SqliteDataReader reader) =>
        new(
            reader.GetString(0),
            reader.GetString(1),
            reader.GetString(2),
            reader.GetString(3),
            reader.GetString(4),
            reader.GetString(5),
            reader.IsDBNull(6) ? null : reader.GetString(6),
            reader.GetString(7),
            reader.GetString(8),
            reader.GetInt32(9),
            reader.GetString(10),
            reader.GetInt32(11),
            reader.GetInt32(12),
            (decimal)reader.GetDouble(13),
            DateTimeOffset.Parse(reader.GetString(14), CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind),
            reader.IsDBNull(15) ? null : DateTimeOffset.Parse(reader.GetString(15), CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind),
            reader.IsDBNull(16) ? null : DateTimeOffset.Parse(reader.GetString(16), CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind),
            reader.IsDBNull(17) ? null : reader.GetString(17));

    private static Job ReadJob(SqliteDataReader reader) =>
        new(
            reader.GetString(0),
            reader.GetString(1),
            reader.GetString(2),
            reader.GetString(3),
            reader.GetString(4),
            reader.IsDBNull(5) ? null : reader.GetString(5),
            reader.GetString(7),
            reader.GetDouble(8),
            DateTimeOffset.Parse(reader.GetString(9), CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind),
            reader.IsDBNull(10) ? null : DateTimeOffset.Parse(reader.GetString(10), CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind),
            reader.IsDBNull(11) ? null : DateTimeOffset.Parse(reader.GetString(11), CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind),
            (decimal)reader.GetDouble(12),
            reader.IsDBNull(13) ? null : reader.GetString(13),
            reader.IsDBNull(14) ? null : reader.GetString(14),
            reader.IsDBNull(6) ? null : reader.GetString(6));

    private static ComputePlan ReadComputePlan(SqliteDataReader reader) =>
        new(
            reader.GetString(0),
            reader.GetString(1),
            reader.GetString(2),
            reader.GetString(3),
            reader.GetString(4),
            reader.GetInt32(5),
            reader.GetInt64(6),
            reader.GetInt32(7),
            reader.GetInt32(8),
            reader.GetInt32(9),
            reader.GetString(10),
            JsonSerializer.Deserialize<string[]>(reader.GetString(12)) ?? [],
            reader.GetString(11),
            DateTimeOffset.Parse(reader.GetString(13), CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind));

    private static User ReadUser(SqliteDataReader reader) =>
        new(
            reader.GetString(0),
            reader.GetString(1),
            reader.GetString(2),
            reader.GetString(3),
            reader.GetString(4),
            reader.GetString(5),
            DateTimeOffset.Parse(reader.GetString(6), CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind),
            DateTimeOffset.Parse(reader.GetString(7), CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind));

    private static RefreshTokenRecord ReadRefreshToken(SqliteDataReader reader) =>
        new(
            reader.GetString(0),
            reader.GetString(1),
            reader.GetString(2),
            DateTimeOffset.Parse(reader.GetString(3), CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind),
            DateTimeOffset.Parse(reader.GetString(4), CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind),
            reader.IsDBNull(5)
                ? null
                : DateTimeOffset.Parse(reader.GetString(5), CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind));

    private static void AddAllocationParameters(SqliteCommand command, Allocation allocation)
    {
        command.Parameters.AddWithValue("$id", allocation.Id);
        command.Parameters.AddWithValue("$tenant", allocation.TenantId);
        command.Parameters.AddWithValue("$profile", allocation.ProfileId);
        command.Parameters.AddWithValue("$name", allocation.Name);
        command.Parameters.AddWithValue("$status", allocation.Status);
        command.Parameters.AddWithValue("$provider", allocation.Provider);
        command.Parameters.AddWithValue("$provider_instance", (object?)allocation.ProviderInstanceId ?? DBNull.Value);
        command.Parameters.AddWithValue("$region", allocation.Region);
        command.Parameters.AddWithValue("$gpu", allocation.Gpu);
        command.Parameters.AddWithValue("$vram", allocation.VramGb);
        command.Parameters.AddWithValue("$cpu", allocation.Cpu);
        command.Parameters.AddWithValue("$ram", allocation.RamGb);
        command.Parameters.AddWithValue("$storage", allocation.StorageGb);
        command.Parameters.AddWithValue("$rate", (double)allocation.HourlyRate);
        command.Parameters.AddWithValue("$created", allocation.CreatedAt.ToString("O", CultureInfo.InvariantCulture));
        command.Parameters.AddWithValue("$started", (object?)allocation.StartedAt?.ToString("O", CultureInfo.InvariantCulture) ?? DBNull.Value);
        command.Parameters.AddWithValue("$stopped", (object?)allocation.StoppedAt?.ToString("O", CultureInfo.InvariantCulture) ?? DBNull.Value);
        command.Parameters.AddWithValue("$error", (object?)allocation.LastError ?? DBNull.Value);
    }

    private static AiEnvironment ReadEnvironment(SqliteDataReader reader) =>
        new(
            reader.GetString(0),
            reader.GetString(1),
            reader.GetString(2),
            reader.GetString(3),
            reader.GetString(4),
            reader.GetInt32(5),
            reader.GetInt64(6),
            reader.GetInt32(7),
            reader.GetInt32(8),
            reader.GetInt32(9),
            reader.GetInt32(10),
            reader.GetInt32(11),
            reader.GetString(12),
            reader.GetString(13),
            JsonSerializer.Deserialize<string[]>(reader.GetString(15)) ?? [],
            reader.GetString(14),
            DateTimeOffset.Parse(reader.GetString(16), CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind),
            DateTimeOffset.Parse(reader.GetString(17), CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind),
            reader.IsDBNull(18) ? null : DateTimeOffset.Parse(reader.GetString(18), CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind));

    private static void AddEnvironmentParameters(SqliteCommand command, AiEnvironment environment)
    {
        command.Parameters.AddWithValue("$id", environment.Id);
        command.Parameters.AddWithValue("$tenant", environment.TenantId);
        command.Parameters.AddWithValue("$name", environment.Name);
        command.Parameters.AddWithValue("$workload", environment.Workload);
        command.Parameters.AddWithValue("$framework", environment.Framework);
        command.Parameters.AddWithValue("$cores", environment.CpuCores);
        command.Parameters.AddWithValue("$memory", environment.MemoryMb);
        command.Parameters.AddWithValue("$accelerators", environment.AcceleratorUnits);
        command.Parameters.AddWithValue("$gpus", environment.GpuCount);
        command.Parameters.AddWithValue("$vram", environment.VramMb);
        command.Parameters.AddWithValue("$matrix", environment.MatrixSize);
        command.Parameters.AddWithValue("$threads", environment.Threads);
        command.Parameters.AddWithValue("$status", environment.Status);
        command.Parameters.AddWithValue("$plan_id", environment.PlanId);
        command.Parameters.AddWithValue("$plan_json", environment.PlanJson);
        command.Parameters.AddWithValue("$reasons", JsonSerializer.Serialize(environment.Reasons));
        command.Parameters.AddWithValue("$created", environment.CreatedAt.ToString("O", CultureInfo.InvariantCulture));
        command.Parameters.AddWithValue("$updated", environment.UpdatedAt.ToString("O", CultureInfo.InvariantCulture));
        command.Parameters.AddWithValue("$validated", (object?)environment.ValidatedAt?.ToString("O", CultureInfo.InvariantCulture) ?? DBNull.Value);
    }

    private static void AddJobParameters(SqliteCommand command, Job job)
    {
        command.Parameters.AddWithValue("$id", job.Id);
        command.Parameters.AddWithValue("$tenant", job.TenantId);
        command.Parameters.AddWithValue("$name", job.Name);
        command.Parameters.AddWithValue("$kind", job.Kind);
        command.Parameters.AddWithValue("$profile", job.ProfileId);
        command.Parameters.AddWithValue("$allocation", (object?)job.AllocationId ?? DBNull.Value);
        command.Parameters.AddWithValue("$environment", (object?)job.EnvironmentId ?? DBNull.Value);
        command.Parameters.AddWithValue("$status", job.Status);
        command.Parameters.AddWithValue("$progress", job.Progress);
        command.Parameters.AddWithValue("$queued", job.QueuedAt.ToString("O", CultureInfo.InvariantCulture));
        command.Parameters.AddWithValue("$started", (object?)job.StartedAt?.ToString("O", CultureInfo.InvariantCulture) ?? DBNull.Value);
        command.Parameters.AddWithValue("$finished", (object?)job.FinishedAt?.ToString("O", CultureInfo.InvariantCulture) ?? DBNull.Value);
        command.Parameters.AddWithValue("$cost", (double)job.Cost);
        command.Parameters.AddWithValue("$error", (object?)job.LastError ?? DBNull.Value);
        command.Parameters.AddWithValue("$result", (object?)job.ResultJson ?? DBNull.Value);
    }
}
