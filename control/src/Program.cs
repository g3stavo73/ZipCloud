var builder = WebApplication.CreateBuilder(args);
var app = builder.Build();

app.MapGet("/health", () => Results.Ok(new { service = "zipcloud-control", status = "ok", version = "0.1.0" }));

app.MapGet("/machines", () => Results.Ok(new[]
{
    new { id = "gpu-rtx4090", gpu = "RTX 4090 24GB", ramGb = 64, status = "idle" },
}));

app.MapPost("/machines/start", (string profile) =>
{
    // TODO: rent the GPU machine from the provider (RunPod / Vast.ai).
    return Results.Ok(new { profile, status = "starting" });
});

app.MapPost("/machines/stop", () =>
{
    // TODO: release the GPU machine.
    return Results.Ok(new { status = "stopping" });
});

app.Run();
