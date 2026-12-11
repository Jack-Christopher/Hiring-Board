using Microsoft.EntityFrameworkCore;
using WebApplication1.Data;
using WebApplication1.Extensions;
using WebApplication1.Options;
using WebApplication1.Worker;
using WebApplication1.Worker.Consumers;

var builder = Host.CreateApplicationBuilder(args);

var webSettings = Path.GetFullPath(Path.Combine(builder.Environment.ContentRootPath, "..", "WebApplication1"));
builder.Configuration
    .AddJsonFile(Path.Combine(webSettings, "appsettings.json"), optional: true)
    .AddJsonFile(Path.Combine(webSettings, $"appsettings.{builder.Environment.EnvironmentName}.json"), optional: true)
    .AddEnvironmentVariables();

var connectionString = builder.Configuration.GetConnectionString("SqlServerConnection")
    ?? throw new InvalidOperationException("El worker necesita ConnectionStrings:SqlServerConnection.");

builder.Services.AddDbContext<AppDbContext>(options => options.UseSqlServer(connectionString));
builder.Services.Configure<HiringOptions>(builder.Configuration.GetSection(HiringOptions.SectionName));
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddHttpClient<HiredWebhook>(client =>
{
    var url = builder.Configuration["Hiring:HiredWebhookUrl"];
    if (!string.IsNullOrWhiteSpace(url))
        client.BaseAddress = new Uri(url);
    client.Timeout = TimeSpan.FromSeconds(5);
});

builder.Services.AddSingleton<ApplicationSubmittedConsumer>();
builder.Services.AddSingleton<ApplicationStatusChangedConsumer>();
if (!string.IsNullOrWhiteSpace(builder.Configuration["RabbitMQ:Host"]))
    builder.Services.AddHostedService<HiringQueueHost>();

builder.Services.AddHostedService<CloseExpiredPostingsJob>();

var host = builder.Build();
await host.RunAsync();
