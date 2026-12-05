using ZipCloud.Control;

var builder = WebApplication.CreateBuilder(args);

var corsOrigins = (builder.Configuration["ZIPCLOUD_CORS_ORIGINS"]
        ?? "http://localhost:4200,http://127.0.0.1:4200")
    .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
if (corsOrigins.Length == 0)
{
    corsOrigins = ["http://localhost:4200"];
}

builder.Services.AddCors(options =>
    options.AddDefaultPolicy(policy =>
        policy.WithOrigins(corsOrigins)
            .AllowAnyMethod()
            .AllowAnyHeader()
            .AllowCredentials()));

builder.AddZipCloudAuth();

var databasePath = builder.Configuration["ZIPCLOUD_DB"];
if (string.IsNullOrWhiteSpace(databasePath))
{
    databasePath = Path.Combine(Directory.GetCurrentDirectory(), "zipcloud.db");
}

builder.Services.AddSingleton(_ =>
{
    var store = new Store(databasePath);
    store.Initialize();
    return store;
});
builder.Services.AddSingleton(serviceProvider =>
    new ProviderRegistry(
        ProviderFactory.Create(builder.Configuration),
        serviceProvider.GetRequiredService<ILogger<ProviderRegistry>>()));
builder.Services.AddHostedService<ProviderHealthMonitor>();

var app = builder.Build();
var store = app.Services.GetRequiredService<Store>();
var providerRegistry = app.Services.GetRequiredService<ProviderRegistry>();
var authOptions = app.Services.GetRequiredService<AuthOptions>();
var tenantId = authOptions.TenantId;

var profiles = new[]
{
    new Profile("gpu-rtx4090", "RTX 4090", "RTX 4090", 24, "16 vCPU", 64, 1024, 0.69m, "eu-west-1"),
    new Profile("gpu-rtx3090", "RTX 3090", "RTX 3090", 24, "12 vCPU", 48, 750, 0.44m, "eu-west-1"),
    new Profile("gpu-a100-80", "A100 80 GB", "A100 SXM", 80, "32 vCPU", 128, 2048, 1.89m, "eu-central-1"),
    new Profile("cpu-build", "Build node", "No GPU", 0, "32 vCPU", 128, 2048, 0.19m, "eu-west-1"),
};

Profile? FindProfile(string id) => profiles.FirstOrDefault(p => p.Id == id);

AllocationDto ToDto(Allocation allocation) =>
    new(
        allocation.Id,
        allocation.ProfileId,
        allocation.Name,
        allocation.Status,
        allocation.Provider,
        allocation.ProviderInstanceId,
        allocation.Region,
        allocation.Gpu,
        allocation.VramGb,
        allocation.Cpu,
        allocation.RamGb,
        allocation.StorageGb,
        allocation.HourlyRate,
        allocation.CreatedAt,
        allocation.StartedAt,
        allocation.StoppedAt,
        allocation.LastError);

app.UseCors();
app.UseAuthentication();
app.UseAuthorization();

app.MapZipCloudAuth();

app.MapGet("/health", () => Results.Ok(new
{
    service = "zipcloud-control",
    status = "ok",
    version = "0.4.0",
    providers = providerRegistry.Statuses,
    authRequired = true,
}));

var secured = app.MapGroup(string.Empty).RequireAuthorization();

secured.MapGet("/providers", () => Results.Ok(providerRegistry.Statuses));

secured.MapGet("/profiles", () => Results.Ok(profiles.Select(profile => new
{
    id = profile.Id,
    name = profile.Name,
    gpu = profile.Gpu,
    vramGb = profile.VramGb,
    cpu = profile.Cpu,
    ramGb = profile.RamGb,
    storageGb = profile.StorageGb,
    hourlyRate = profile.HourlyRate,
    region = profile.Region,
    available = true,
})));

secured.MapGet("/machines", (HttpRequest request) =>
{
    var includeInactive = bool.TryParse(request.Query["all"], out var all) && all;
    return Results.Ok(store.ListAllocations(tenantId, includeInactive).Select(ToDto));
});

secured.MapGet("/machines/{id}", (string id) =>
{
    var allocation = store.GetAllocation(id, tenantId);
    return allocation is null
        ? Results.NotFound(new { error = $"unknown allocation: {id}" })
        : Results.Ok(ToDto(allocation));
});

secured.MapPost("/machines/start", async (HttpRequest request, CancellationToken cancellationToken) =>
{
    var profileId = request.Query["profile"].ToString();
    if (string.IsNullOrWhiteSpace(profileId))
    {
        return Results.BadRequest(new { error = "query param ?profile=<id> is required" });
    }

    var profile = FindProfile(profileId);
    if (profile is null)
    {
        return Results.NotFound(new { error = $"unknown profile: {profileId}" });
    }

    var requestedName = request.Query["name"].ToString().Trim();
    var allocationId = $"alloc-{Guid.NewGuid():N}";
    var name = string.IsNullOrWhiteSpace(requestedName)
        ? $"{profile.Name}-{allocationId[^6..]}"
        : requestedName[..Math.Min(requestedName.Length, 80)];
    var allocation = new Allocation(
        allocationId,
        tenantId,
        profile.Id,
        name,
        AllocationStatus.Starting,
        "pending",
        null,
        profile.Region,
        profile.Gpu,
        profile.VramGb,
        profile.Cpu,
        profile.RamGb,
        profile.StorageGb,
        profile.HourlyRate,
        DateTimeOffset.UtcNow,
        null,
        null,
        null);

    store.InsertAllocation(allocation);
    try
    {
        var provisioned = await providerRegistry.ProvisionAsync(
            profile,
            allocation,
            cancellationToken);
        allocation = allocation with
        {
            Provider = provisioned.Provider,
            Status = provisioned.Result.Status,
            ProviderInstanceId = provisioned.Result.InstanceId,
            StartedAt = provisioned.Result.Status == AllocationStatus.Running
                ? DateTimeOffset.UtcNow
                : null,
        };
        store.UpdateAllocation(allocation);
        return Results.Created($"/machines/{allocation.Id}", ToDto(allocation));
    }
    catch (ProviderUnavailableException error)
    {
        app.Logger.LogError(error, "No provider could provision allocation {AllocationId}", allocation.Id);
        allocation = allocation with
        {
            Status = AllocationStatus.Failed,
            LastError = error.Message,
        };
        store.UpdateAllocation(allocation);
        return Results.Json(
            new
            {
                error = "no provider could provision this machine",
                allocationId = allocation.Id,
                attempted = error.Attempted,
            },
            statusCode: StatusCodes.Status503ServiceUnavailable);
    }
    catch (Exception error)
    {
        app.Logger.LogError(error, "Provider failed to provision allocation {AllocationId}", allocation.Id);
        allocation = allocation with
        {
            Status = AllocationStatus.Failed,
            LastError = "provider provisioning failed",
        };
        store.UpdateAllocation(allocation);
        return Results.Json(
            new { error = "provider provisioning failed", allocationId = allocation.Id },
            statusCode: StatusCodes.Status502BadGateway);
    }
});

async Task<IResult> StopAllocationAsync(string id, CancellationToken cancellationToken)
{
    var allocation = store.GetAllocation(id, tenantId);
    if (allocation is null)
    {
        return Results.NotFound(new { error = $"unknown allocation: {id}" });
    }

    if (allocation.Status is AllocationStatus.Stopped or AllocationStatus.Failed)
    {
        return Results.Ok(ToDto(allocation));
    }

    allocation = allocation with { Status = AllocationStatus.Stopping };
    store.UpdateAllocation(allocation);
    try
    {
        await providerRegistry.StopAsync(allocation, cancellationToken);
        allocation = allocation with
        {
            Status = AllocationStatus.Stopped,
            StoppedAt = DateTimeOffset.UtcNow,
        };
        store.UpdateAllocation(allocation);
        return Results.Ok(ToDto(allocation));
    }
    catch (Exception error)
    {
        app.Logger.LogError(error, "Provider failed to stop allocation {AllocationId}", allocation.Id);
        allocation = allocation with
        {
            Status = AllocationStatus.Failed,
            LastError = "provider stop failed",
        };
        store.UpdateAllocation(allocation);
        return Results.Json(
            new { error = "provider stop failed", allocationId = allocation.Id },
            statusCode: StatusCodes.Status502BadGateway);
    }
}

secured.MapPost("/machines/stop", async (HttpRequest request, CancellationToken cancellationToken) =>
{
    var id = request.Query["id"].ToString();
    if (string.IsNullOrWhiteSpace(id))
    {
        id = request.Query["profile"].ToString();
    }
    if (string.IsNullOrWhiteSpace(id))
    {
        id = request.Query["machineId"].ToString();
    }

    var stopAll = bool.TryParse(request.Query["all"], out var all) && all;
    if (string.IsNullOrWhiteSpace(id) && !stopAll)
    {
        return Results.BadRequest(new
        {
            error = "query param ?id=<allocation> is required; use ?all=true only for an explicit fleet stop",
        });
    }

    if (!string.IsNullOrWhiteSpace(id))
    {
        return await StopAllocationAsync(id, cancellationToken);
    }

    var targets = store.ListAllocations(tenantId)
        .Where(allocation => AllocationStatus.IsActive(allocation.Status))
        .Select(allocation => allocation.Id)
        .ToArray();

    foreach (var target in targets)
    {
        var result = await StopAllocationAsync(target, cancellationToken);
        if (result is IStatusCodeHttpResult { StatusCode: >= 400 })
        {
            return result;
        }
    }

    return Results.Ok(new { status = "stopped", stopped = targets });
});

secured.MapPost("/machines/{id}/stop", (string id, CancellationToken cancellationToken) =>
    StopAllocationAsync(id, cancellationToken));

secured.MapGet("/jobs", () => Results.Ok(store.ListJobs(tenantId)));

secured.MapPost("/jobs", (NewJobRequest request) =>
{
    if (string.IsNullOrWhiteSpace(request.Name))
    {
        return Results.BadRequest(new { error = "name is required" });
    }
    if (request.Kind is not ("unreal" or "training" or "build" or "render"))
    {
        return Results.BadRequest(new { error = $"unknown kind: {request.Kind}" });
    }

    var profileId = request.ProfileId;
    Allocation? allocation = null;
    if (!string.IsNullOrWhiteSpace(request.AllocationId))
    {
        allocation = store.GetAllocation(request.AllocationId, tenantId);
        if (allocation is null)
        {
            return Results.NotFound(new { error = $"unknown allocation: {request.AllocationId}" });
        }
        if (string.IsNullOrWhiteSpace(profileId))
        {
            profileId = allocation.ProfileId;
        }
        if (!string.Equals(profileId, allocation.ProfileId, StringComparison.Ordinal))
        {
            return Results.BadRequest(new { error = "profileId does not match allocation" });
        }
        if (!AllocationStatus.IsActive(allocation.Status))
        {
            return Results.Conflict(new { error = $"allocation {allocation.Id} is {allocation.Status}" });
        }
    }

    if (string.IsNullOrWhiteSpace(profileId) || FindProfile(profileId) is null)
    {
        return Results.BadRequest(new { error = "a known profileId is required" });
    }

    var job = new Job(
        $"job-{Guid.NewGuid():N}",
        tenantId,
        request.Name.Trim(),
        request.Kind,
        profileId,
        allocation?.Id,
        JobStatus.Queued,
        0,
        DateTimeOffset.UtcNow,
        null,
        null,
        0,
        null);
    store.InsertJob(job);
    return Results.Created($"/jobs/{job.Id}", job);
});

secured.MapPost("/jobs/{id}/cancel", (string id) =>
{
    var job = store.GetJob(id, tenantId);
    if (job is null)
    {
        return Results.NotFound(new { error = $"unknown job: {id}" });
    }
    if (job.Status is not (JobStatus.Queued or JobStatus.Running))
    {
        return Results.Conflict(new { error = $"job {id} is {job.Status}, cannot cancel" });
    }

    job = job with { Status = JobStatus.Cancelled, FinishedAt = DateTimeOffset.UtcNow };
    store.UpdateJob(job);
    return Results.Ok(job);
});

secured.MapPost("/jobs/{id}/retry", (string id) =>
{
    var job = store.GetJob(id, tenantId);
    if (job is null)
    {
        return Results.NotFound(new { error = $"unknown job: {id}" });
    }
    if (job.Status is JobStatus.Queued or JobStatus.Running)
    {
        return Results.Conflict(new { error = $"job {id} is {job.Status}, cannot retry" });
    }

    job = job with
    {
        Status = JobStatus.Queued,
        Progress = 0,
        Cost = 0,
        StartedAt = null,
        FinishedAt = null,
        QueuedAt = DateTimeOffset.UtcNow,
        LastError = null,
    };
    store.UpdateJob(job);
    return Results.Ok(job);
});

secured.MapGet("/usage", () =>
{
    var today = DateOnly.FromDateTime(DateTime.UtcNow);
    var allocations = store.ListAllocations(tenantId, includeInactive: true);
    var jobs = store.ListJobs(tenantId);

    return Results.Ok(Enumerable.Range(0, 14).Select(offset =>
    {
        var date = today.AddDays(offset - 13);
        var isToday = offset == 13;
        var running = allocations
            .Where(allocation => isToday &&
                allocation.Status == AllocationStatus.Running &&
                allocation.StartedAt is not null)
            .ToArray();
        var hours = running.Sum(allocation =>
            Math.Max(0, (DateTimeOffset.UtcNow - allocation.StartedAt!.Value).TotalHours));
        var cost = running.Sum(allocation =>
            (decimal)Math.Max(0, (DateTimeOffset.UtcNow - allocation.StartedAt!.Value).TotalHours) *
            allocation.HourlyRate);

        return new
        {
            date = date.ToString("yyyy-MM-dd"),
            label = date.ToString("MMM d"),
            hours = Math.Round(hours, 1),
            cost = Math.Round(cost, 2),
            jobs = jobs.Count(job => DateOnly.FromDateTime(job.QueuedAt.UtcDateTime) == date),
        };
    }));
});

app.Run();

public partial class Program;
