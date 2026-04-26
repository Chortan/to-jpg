using Roimarmier.ToJpg.Service;

var builder = Host.CreateApplicationBuilder(args);

builder.Services.AddWindowsService(o => o.ServiceName = "ToJpg");
builder.Services.AddSystemd();

builder.Services
    .AddOptions<ToJpgSettings>()
    .BindConfiguration(ToJpgSettings.Section)
    .ValidateOnStart();

builder.Services.AddHostedService<Worker>();

var host = builder.Build();
host.Run();
