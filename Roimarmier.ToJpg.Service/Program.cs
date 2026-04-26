using Roimarmier.ToJpg.Service;
using Serilog;

var builder = Host.CreateApplicationBuilder(args);

builder.Services.AddWindowsService(o => o.ServiceName = "ToJpg");
builder.Services.AddSystemd();

builder.Services
    .AddOptions<ToJpgSettings>()
    .BindConfiguration(ToJpgSettings.Section)
    .ValidateOnStart();

builder.Services.AddHostedService<Worker>();

Log.Logger = new LoggerConfiguration()
    .ReadFrom.Configuration(builder.Configuration)
    .CreateLogger();

builder.Logging.ClearProviders();
builder.Logging.AddSerilog(Log.Logger, dispose: true);

var host = builder.Build();

try
{
    host.Run();
}
finally
{
    await Log.CloseAndFlushAsync();
}
