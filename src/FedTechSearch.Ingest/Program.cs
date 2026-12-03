using FedTechSearch.Data;
using FedTechSearch.Data.Alerts;
using FedTechSearch.Data.Ingest;
using FedTechSearch.Ingest;

// Usage:
//   dotnet run                       run on a schedule (Ingest:IntervalHours)
//   dotnet run -- --once             one pull from the USAJOBS API, then exit
//   dotnet run -- --fixture <file>   load a saved USAJOBS response (no API key needed), then exit
//   dotnet run -- --send-alerts      send every alert digest that is due right now, then exit
//   dotnet run -- --migrate          apply pending database migrations, then exit (deploys run this first)
var once = args.Contains("--once");
var migrateOnly = args.Contains("--migrate");
var sendAlerts = args.Contains("--send-alerts");
var fixtureIndex = Array.IndexOf(args, "--fixture");
var fixturePath = fixtureIndex >= 0 && fixtureIndex + 1 < args.Length ? args[fixtureIndex + 1] : null;

// Our own flags are parsed above, so they are not passed to the configuration command-line parser.
var builder = Host.CreateApplicationBuilder(new HostApplicationBuilderSettings
{
    // Find appsettings.json next to the binary even when run from the repo root.
    ContentRootPath = AppContext.BaseDirectory
});
builder.Services.AddFedTechIngest(builder.Configuration);
builder.Services.Configure<IngestWorkerOptions>(builder.Configuration.GetSection(IngestWorkerOptions.Section));

if (migrateOnly)
{
    using var host = builder.Build();
    using var scope = host.Services.CreateScope();
    var logger = scope.ServiceProvider.GetRequiredService<ILogger<Program>>();
    // An exception here ends the process with a non-zero exit code, which stops the deploy.
    await DbInitializer.MigrateAsync(scope.ServiceProvider.GetRequiredService<AppDbContext>(), logger);
    logger.LogInformation("Migrations applied");
    return;
}

if (sendAlerts)
{
    using var host = builder.Build();
    using var scope = host.Services.CreateScope();
    await DbInitializer.MigrateAsync(scope.ServiceProvider.GetRequiredService<AppDbContext>(), scope.ServiceProvider.GetRequiredService<ILogger<Program>>());
    var digests = await scope.ServiceProvider.GetRequiredService<AlertDigestService>().RunAsync(CancellationToken.None);
    Console.WriteLine($"Alerts: {digests.Due} due, {digests.Sent} sent, {digests.Empty} with no new jobs, {digests.Failed} failed.");
    return;
}

if (once || fixturePath is not null)
{
    using var host = builder.Build();
    using var scope = host.Services.CreateScope();
    var logger = scope.ServiceProvider.GetRequiredService<ILogger<Program>>();
    var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
    await DbInitializer.MigrateAsync(db, logger);

    var ingest = scope.ServiceProvider.GetRequiredService<IngestService>();
    var result = fixturePath is not null
        ? await ingest.RunFromFileAsync(fixturePath, CancellationToken.None)
        : await ingest.RunFromApiAsync(CancellationToken.None);
    Console.WriteLine($"Done. Seen {result.Seen}, new {result.New}, changed {result.Changed}, unchanged {result.Unchanged}, retired {result.Deactivated}.");
    return;
}

builder.Services.AddHostedService<IngestWorker>();
builder.Services.AddHostedService<AlertWorker>();
await builder.Build().RunAsync();
