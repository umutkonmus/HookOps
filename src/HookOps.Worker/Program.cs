using HookOps.Infrastructure;
using HookOps.Worker;
using Serilog;

Log.Logger = new LoggerConfiguration().WriteTo.Console().CreateBootstrapLogger();
try
{
    var builder = Host.CreateApplicationBuilder(args);
    builder.Logging.ClearProviders();
    builder.Services.AddSerilog((services, configuration) => configuration.ReadFrom.Configuration(builder.Configuration));
    builder.Services.AddHookOpsInfrastructure(builder.Configuration, "HookOps.Worker");
    builder.Services.AddHostedService<EventDeliveryWorker>();
    await builder.Build().RunAsync();
}
catch (Exception ex) { Log.Fatal(ex, "Worker terminated unexpectedly"); }
finally { await Log.CloseAndFlushAsync(); }
