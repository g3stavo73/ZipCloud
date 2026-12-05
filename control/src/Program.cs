using System.Collections.Concurrent;

// ZipCloud control plane API (.NET 8, minimal API).
// Contract matches dashboard/src/app/core/zipcloud-api.service.ts :
//   GET  /health                         -> { service, status, version }
//   GET  /profiles                       -> MachineProfile[]
//   GET  /machines                       -> ControlMachine[] { id, gpu, ramGb, status }
//   POST /machines/start?profile=<id>    -> starts that profile's machine
//   POST /machines/stop?id=<id>          -> stops that machine (id may also be
//                                            passed as ?profile= or ?machineId=)
//   POST /machines/{id}/stop             -> stops that machine
//   GET  /jobs, POST /jobs, POST /jobs/{id}/cancel, POST /jobs/{id}/retry
//   GET  /usage                          -> DailyUsage[] (last 14 days)
//
// Machine ids ARE profile ids (gpu-rtx4090, gpu-rtx3090, gpu-a100-80,
// cpu-build). The dashboard maps a machine to its profile by machine.id,
// so returning any other id breaks the profile lookup in fromControl().

var builder = WebApplication.CreateBuilder(args);
builder.Services.AddCors(options =>
    options.AddDefaultPolicy(policy =>
        policy.AllowAnyOrigin().AllowAnyMethod().AllowAnyHeader()));
var app = builder.Build();
app.UseCors();

// ---------------------------------------------------------------- profiles
var profiles = new[]
{
    new Profile("gpu-rtx4090", "RTX 4090", "RTX 4090", 24, "16 vCPU", 64, 1024, 0.69m, "eu-west-1"),
    new Profile("gpu-rtx3090", "RTX 3090", "RTX 3090", 24, "12 vCPU", 48, 750, 0.44m, "eu-west-1"),
    new Profile("gpu-a100-80", "A100 80 GB", "A100 SXM", 80, "32 vCPU", 128, 2048, 1.89m, "eu-central-1"),
    new Profile("cpu-build", "Build node", "No GPU", 0, "32 vCPU", 128, 2048, 0.19m, "eu-west-1"),
};

// ------------------------------------------------------- in-memory state
// TODO: replace with a real provider call (RunPod / Vast.ai) and a database.
// For now the state lives in memory and resets when the API restarts.
var machines = new ConcurrentDictionary<string, MachineState>(
    profiles.ToDictionary(
        p => p.Id,
        p => new MachineState(p.Id, p.Gpu, p.RamGb, "idle", null)));
var jobs = new ConcurrentDictionary<string, JobState>();
var jobsLock = new object();
long jobSequence = 0;

MachineDto ToDto(MachineState m) => new(m.Id, m.Gpu, m.RamGb, m.Status);

// ------------------------------------------------------------------ health
app.MapGet("/health", () => Results.Ok(new
{
    service = "zipcloud-control",
    status = "ok",
    version = "0.2.0",
}));

// ---------------------------------------------------------------- profiles
app.MapGet("/profiles", () => Results.Ok(profiles.Select(p => new
{
    id = p.Id,
    name = p.Name,
    gpu = p.Gpu,
    vramGb = p.VramGb,
    cpu = p.Cpu,
    ramGb = p.RamGb,
    storageGb = p.StorageGb,
    hourlyRate = p.HourlyRate,
    region = p.Region,
    available = true,
})));

// ---------------------------------------------------------------- machines
app.MapGet("/machines", () => Results.Ok(
    machines.Values.OrderBy(m => m.Id).Select(ToDto)));

app.MapGet("/machines/{id}", (string id) =>
    machines.TryGetValue(id, out var m)
        ? Results.Ok(ToDto(m))
        : Results.NotFound(new { error = $"unknown machine: {id}" }));

app.MapPost("/machines/start", (HttpRequest req) =>
{
    var profileId = req.Query["profile"].ToString();
    if (string.IsNullOrWhiteSpace(profileId))
        return Results.BadRequest(new { error = "query param ?profile=<id> is required" });
    if (!machines.TryGetValue(profileId, out var machine))
        return Results.NotFound(new { error = $"unknown profile: {profileId}" });
    lock (jobsLock)
    {
        if (machine.Status is "running" or "starting")
            return Results.Conflict(new { error = $"machine {profileId} is already {machine.Status}" });
        // TODO: rent the GPU machine from the provider here.
        machines[profileId] = machine with { Status = "running", StartedAt = DateTimeOffset.UtcNow };
    }
    return Results.Ok(ToDto(machines[profileId]));
});

IResult StopMachine(string? id)
{
    // No id: stop the single running machine if there is exactly one,
    // otherwise stop all running machines. The dashboard now passes ?id=.
    var targets = new List<string>();
    if (!string.IsNullOrWhiteSpace(id))
    {
        if (!machines.ContainsKey(id))
            return Results.NotFound(new { error = $"unknown machine: {id}" });
        targets.Add(id);
    }
    else
    {
        targets.AddRange(machines.Values
            .Where(m => m.Status is "running" or "starting")
            .Select(m => m.Id));
    }
    lock (jobsLock)
    {
        foreach (var target in targets)
        {
            // TODO: release the GPU machine from the provider here.
            machines[target] = machines[target] with { Status = "idle", StartedAt = null };
        }
    }
    return Results.Ok(new
    {
        status = "stopping",
        stopped = targets.ToArray(),
    });
}

app.MapPost("/machines/stop", (HttpRequest req) =>
{
    var id = req.Query["id"].ToString();
    if (string.IsNullOrWhiteSpace(id)) id = req.Query["profile"].ToString();
    if (string.IsNullOrWhiteSpace(id)) id = req.Query["machineId"].ToString();
    return StopMachine(string.IsNullOrWhiteSpace(id) ? null : id);
});

app.MapPost("/machines/{id}/stop", (string id) => StopMachine(id));

// --------------------------------------------------------------------- jobs
// The dashboard currently keeps jobs in local demo mode. These endpoints
// exist so the dashboard can switch to live jobs without an API change.
app.MapGet("/jobs", () => Results.Ok(
    jobs.Values.OrderByDescending(j => j.QueuedAt)));

app.MapPost("/jobs", (NewJobRequest req) =>
{
    if (string.IsNullOrWhiteSpace(req.Name))
        return Results.BadRequest(new { error = "name is required" });
    if (req.Kind is not ("unreal" or "training" or "build" or "render"))
        return Results.BadRequest(new { error = $"unknown kind: {req.Kind}" });
    if (string.IsNullOrWhiteSpace(req.ProfileId))
        return Results.BadRequest(new { error = "profileId is required" });
    if (!machines.ContainsKey(req.ProfileId))
        return Results.NotFound(new { error = $"unknown profile: {req.ProfileId}" });
    var sequence = Interlocked.Increment(ref jobSequence);
    var job = new JobState(
        Id: $"job-{DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()}-{sequence}",
        Name: req.Name.Trim(),
        Kind: req.Kind,
        ProfileId: req.ProfileId,
        Status: "queued",
        Progress: 0,
        QueuedAt: DateTimeOffset.UtcNow,
        StartedAt: null,
        FinishedAt: null,
        Cost: 0);
    jobs[job.Id] = job;
    return Results.Created($"/jobs/{job.Id}", job);
});

app.MapPost("/jobs/{id}/cancel", (string id) =>
{
    if (!jobs.TryGetValue(id, out var job))
        return Results.NotFound(new { error = $"unknown job: {id}" });
    if (job.Status is not ("queued" or "running"))
        return Results.Conflict(new { error = $"job {id} is {job.Status}, cannot cancel" });
    jobs[id] = job with { Status = "cancelled", FinishedAt = DateTimeOffset.UtcNow };
    return Results.Ok(jobs[id]);
});

app.MapPost("/jobs/{id}/retry", (string id) =>
{
    if (!jobs.TryGetValue(id, out var job))
        return Results.NotFound(new { error = $"unknown job: {id}" });
    jobs[id] = job with
    {
        Status = "queued",
        Progress = 0,
        Cost = 0,
        StartedAt = null,
        FinishedAt = null,
        QueuedAt = DateTimeOffset.UtcNow,
    };
    return Results.Ok(jobs[id]);
});

// -------------------------------------------------------------------- usage
app.MapGet("/usage", () =>
{
    // Placeholder until jobs carry real cost history: 14 days, today from
    // the running machines. The dashboard computes spend from this + live.
    var today = DateOnly.FromDateTime(DateTime.UtcNow);
    var days = Enumerable.Range(0, 14).Select(offset =>
    {
        var date = today.AddDays(offset - 13);
        var isToday = offset == 13;
        var hours = isToday
            ? machines.Values
                .Where(m => m is { Status: "running", StartedAt: not null })
                .Sum(m => (DateTimeOffset.UtcNow - m.StartedAt!.Value).TotalHours)
            : 0;
        var cost = isToday
            ? machines.Values
                .Where(m => m is { Status: "running", StartedAt: not null })
                .Sum(m => (decimal)(DateTimeOffset.UtcNow - m.StartedAt!.Value).TotalHours
                    * profiles.First(p => p.Id == m.Id).HourlyRate)
            : 0;
        return new
        {
            date = date.ToString("yyyy-MM-dd"),
            label = date.ToString("MMM d"),
            hours = Math.Round(hours, 1),
            cost = Math.Round(cost, 2),
            jobs = jobs.Values.Count(j => j.QueuedAt.UtcDateTime.Date == date.ToDateTime(TimeOnly.MinValue).Date),
        };
    });
    return Results.Ok(days);
});

app.Run();

// -------------------------------------------------------------------- types
record Profile(
    string Id,
    string Name,
    string Gpu,
    int VramGb,
    string Cpu,
    int RamGb,
    int StorageGb,
    decimal HourlyRate,
    string Region);

record MachineState(string Id, string Gpu, int RamGb, string Status, DateTimeOffset? StartedAt);
record MachineDto(string Id, string Gpu, int RamGb, string Status);
record NewJobRequest(string Name, string Kind, string ProfileId);
record JobState(
    string Id,
    string Name,
    string Kind,
    string ProfileId,
    string Status,
    double Progress,
    DateTimeOffset QueuedAt,
    DateTimeOffset? StartedAt,
    DateTimeOffset? FinishedAt,
    decimal Cost);
