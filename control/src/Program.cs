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
builder.Services.AddSingleton(serviceProvider =>
    new ProviderReconciler(
        serviceProvider.GetRequiredService<Store>(),
        serviceProvider.GetRequiredService<ProviderRegistry>(),
        serviceProvider.GetRequiredService<AuthOptions>().TenantId,
        serviceProvider.GetRequiredService<ILogger<ProviderReconciler>>()));
builder.Services.AddHostedService<ProviderHealthMonitor>();
builder.Services.AddSingleton<IAvanTComputeProbe, AvanTComputeProbe>();
builder.Services.AddSingleton<ComputePlanner>();
builder.Services.AddSingleton<EnvironmentService>();
if (builder.Configuration.GetValue<bool>("ZIPCLOUD_JOB_EXECUTION"))
{
    builder.Services.AddSingleton<IAvanTRunner, AvanTRunner>();
    builder.Services.AddHostedService<JobExecutor>();
}

var app = builder.Build();
var store = app.Services.GetRequiredService<Store>();
var providerRegistry = app.Services.GetRequiredService<ProviderRegistry>();
var authOptions = app.Services.GetRequiredService<AuthOptions>();
var tenantId = authOptions.TenantId;

var profiles = Catalog.Profiles;
Profile? FindProfile(string id) => Catalog.FindProfile(id);

ComputePlanDto ToComputePlanDto(ComputePlan plan) =>
    new(
        plan.Id,
        plan.Name,
        plan.Workload,
        plan.Framework,
        plan.CpuCores,
        plan.MemoryMb,
        plan.AcceleratorUnits,
        plan.GpuCount,
        plan.VramMb,
        plan.Status,
        plan.Reasons,
        plan.PlanJson,
        plan.CreatedAt);

ComputeCapacityDto ToComputeCapacityDto(AvanTFabric fabric) =>
    new(
        "zipcloud.compute.capacity/v1",
        fabric.GeneratedAt,
        "avant",
        fabric.Schema,
        fabric.LogicalCores,
        fabric.HostMemoryTotalBytes,
        fabric.HostMemoryAvailableBytes,
        fabric.ComputePools,
        fabric.MemoryPools,
        fabric.FrameworkAdapters,
        fabric.Workloads,
        fabric.DistributedExecution,
        fabric.Reservations,
        fabric.Cancellation,
        fabric.Telemetry,
        fabric.Limitations);

EnvironmentDto ToEnvironmentDto(AiEnvironment environment) =>
    new(
        environment.Id,
        environment.Name,
        environment.Workload,
        environment.Framework,
        environment.CpuCores,
        environment.MemoryMb,
        environment.AcceleratorUnits,
        environment.GpuCount,
        environment.VramMb,
        environment.MatrixSize,
        environment.Threads,
        environment.Status,
        environment.PlanId,
        environment.Reasons,
        environment.PlanJson,
        environment.CreatedAt,
        environment.UpdatedAt,
        environment.ValidatedAt);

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
    version = "0.5.0",
    providers = providerRegistry.Statuses,
    authRequired = true,
    jobExecution = builder.Configuration.GetValue<bool>("ZIPCLOUD_JOB_EXECUTION"),
}));

var secured = app.MapGroup(string.Empty).RequireAuthorization();

secured.MapGet("/providers", () => Results.Ok(providerRegistry.Statuses));

secured.MapGet("/compute/contracts", () => Results.Ok(new
{
    schema = "zipcloud.compute.contracts/v1",
    avantContracts = ComputeCatalog.AvanTContracts,
    workloads = new[]
    {
        new
        {
            id = ComputeCatalog.CpuMatmulWorkload,
            status = "implemented",
            detail = "Deterministic CPU matrix multiplication with a measured checksum.",
        },
    },
    frameworks = new[]
    {
        new
        {
            id = ComputeCatalog.NativeCliFramework,
            status = "implemented",
            detail = "Versioned AvanT CLI JSON contracts over a process boundary.",
        },
        new
        {
            id = "pytorch",
            status = "proposed",
            detail = "No torch.cuda shim or PyTorch backend is implemented.",
        },
    },
    artificialAccelerators = new
    {
        status = "unavailable",
        detail = "No accelerator backend is compiled in; requests are rejected rather than mapped to CPU.",
    },
    environments = new
    {
        status = "implemented",
        schema = ComputeCatalog.EnvironmentSchema,
        detail = "Durable AI environment configuration validated through avant.plan/v1 and executable through avant.execution/v1.",
    },
    distributed = new
    {
        status = "unavailable",
        detail = "No multi-node transport, collectives or distributed scheduler is implemented.",
    },
}));

secured.MapGet("/compute/capacity", async (
    IAvanTComputeProbe probe,
    CancellationToken cancellationToken) =>
{
    try
    {
        var fabric = await probe.GetFabricAsync(cancellationToken);
        return Results.Ok(ToComputeCapacityDto(fabric));
    }
    catch (AvanTProbeException error)
    {
        return Results.Json(
            new { error = error.Message, code = "avant.unavailable" },
            statusCode: StatusCodes.Status503ServiceUnavailable);
    }
});

secured.MapGet("/compute/plans", () =>
    Results.Ok(store.ListComputePlans(tenantId).Select(ToComputePlanDto)));

secured.MapGet("/compute/plans/{id}", (string id) =>
{
    var plan = store.GetComputePlan(id, tenantId);
    return plan is null
        ? Results.NotFound(new { error = $"unknown compute plan: {id}" })
        : Results.Ok(ToComputePlanDto(plan));
});

secured.MapPost("/compute/plans", async (
    ComputePlanRequest request,
    ComputePlanner planner,
    CancellationToken cancellationToken) =>
{
    try
    {
        var plan = await planner.PlanAsync(tenantId, request, cancellationToken);
        return Results.Created($"/compute/plans/{plan.Id}", ToComputePlanDto(plan));
    }
    catch (ComputeRequestException error)
    {
        return Results.BadRequest(new { error = error.Message });
    }
    catch (AvanTProbeException error)
    {
        return Results.Json(
            new { error = error.Message, code = "avant.unavailable" },
            statusCode: StatusCodes.Status503ServiceUnavailable);
    }
});

secured.MapGet("/environments", () =>
    Results.Ok(store.ListEnvironments(tenantId).Select(ToEnvironmentDto)));

secured.MapGet("/environments/{id}", (string id) =>
{
    var environment = store.GetEnvironment(id, tenantId);
    return environment is null
        ? Results.NotFound(new { error = $"unknown environment: {id}" })
        : Results.Ok(ToEnvironmentDto(environment));
});

secured.MapPost("/environments", async (
    EnvironmentRequest request,
    EnvironmentService service,
    CancellationToken cancellationToken) =>
{
    try
    {
        var environment = await service.CreateAsync(tenantId, request, cancellationToken);
        return Results.Created($"/environments/{environment.Id}", ToEnvironmentDto(environment));
    }
    catch (EnvironmentRequestException error)
    {
        return Results.BadRequest(new { error = error.Message });
    }
    catch (ComputeRequestException error)
    {
        return Results.BadRequest(new { error = error.Message });
    }
    catch (EnvironmentConflictException error)
    {
        return Results.Conflict(new { error = error.Message });
    }
    catch (AvanTProbeException error)
    {
        return Results.Json(
            new { error = error.Message, code = "avant.unavailable" },
            statusCode: StatusCodes.Status503ServiceUnavailable);
    }
});

secured.MapPost("/environments/{id}/validate", async (
    string id,
    EnvironmentService service,
    CancellationToken cancellationToken) =>
{
    try
    {
        var environment = await service.ValidateAsync(tenantId, id, cancellationToken);
        return Results.Ok(ToEnvironmentDto(environment));
    }
    catch (EnvironmentNotFoundException error)
    {
        return Results.NotFound(new { error = error.Message });
    }
    catch (EnvironmentConflictException error)
    {
        return Results.Conflict(new { error = error.Message });
    }
    catch (AvanTProbeException error)
    {
        return Results.Json(
            new { error = error.Message, code = "avant.unavailable" },
            statusCode: StatusCodes.Status503ServiceUnavailable);
    }
});

secured.MapDelete("/environments/{id}", (string id, EnvironmentService service) =>
{
    try
    {
        service.Delete(tenantId, id);
        return Results.NoContent();
    }
    catch (EnvironmentNotFoundException error)
    {
        return Results.NotFound(new { error = error.Message });
    }
    catch (EnvironmentConflictException error)
    {
        return Results.Conflict(new { error = error.Message });
    }
});

secured.MapPost("/environments/{id}/jobs", (
    string id,
    EnvironmentRunRequest request,
    EnvironmentService service) =>
{
    try
    {
        var job = service.QueueJob(tenantId, id, request);
        return Results.Created($"/jobs/{job.Id}", job);
    }
    catch (EnvironmentNotFoundException error)
    {
        return Results.NotFound(new { error = error.Message });
    }
    catch (EnvironmentRequestException error)
    {
        return Results.BadRequest(new { error = error.Message });
    }
    catch (EnvironmentConflictException error)
    {
        return Results.Conflict(new { error = error.Message });
    }
});

secured.MapGet("/profiles", () =>
{
    var statuses = providerRegistry.Statuses;
    var requestable = statuses.Any(status => status.Configured);
    var healthy = statuses.Any(status => status.Configured && status.Available);
    return Results.Ok(profiles.Select(profile => new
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
        available = healthy,
        requestable,
        availabilitySource = "provider-health",
    }));
});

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

secured.MapGet("/jobs/{id}", (string id) =>
{
    var job = store.GetJob(id, tenantId);
    return job is null
        ? Results.NotFound(new { error = $"unknown job: {id}" })
        : Results.Ok(job);
});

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

    if (!string.IsNullOrWhiteSpace(request.EnvironmentId))
    {
        if (!string.IsNullOrWhiteSpace(request.ProfileId)
            || !string.IsNullOrWhiteSpace(request.AllocationId))
        {
            return Results.BadRequest(
                new { error = "environmentId cannot be combined with profileId or allocationId" });
        }
        if (!string.Equals(request.Kind, "training", StringComparison.Ordinal))
        {
            return Results.BadRequest(
                new { error = "environment jobs must use kind 'training'" });
        }
        var environment = store.GetEnvironment(request.EnvironmentId, tenantId);
        if (environment is null)
        {
            return Results.NotFound(new { error = $"unknown environment: {request.EnvironmentId}" });
        }
        if (environment.Status != EnvironmentStatus.Configured)
        {
            return Results.Conflict(
                new { error = $"environment {environment.Id} is {environment.Status}" });
        }

        var environmentJob = new Job(
            $"job-{Guid.NewGuid():N}",
            tenantId,
            request.Name.Trim(),
            request.Kind,
            string.Empty,
            null,
            JobStatus.Queued,
            0,
            DateTimeOffset.UtcNow,
            null,
            null,
            0,
            null,
            null,
            environment.Id);
        store.InsertJob(environmentJob);
        return Results.Created($"/jobs/{environmentJob.Id}", environmentJob);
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
    var allocations = store.ListAllocations(tenantId, includeInactive: true);
    var jobs = store.ListJobs(tenantId);
    return Results.Ok(UsageCalculator.Build(allocations, jobs, DateTimeOffset.UtcNow));
});

app.Run();

public partial class Program;
