using System.Globalization;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.Localization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using OpenTelemetry.Metrics;
using OpenTelemetry.Trace;
using Scalar.AspNetCore;
using WebApplication1.Data;
using WebApplication1.Extensions;
using WebApplication1.Health;
using WebApplication1.Hiring;
using WebApplication1.Hubs;
using WebApplication1.Identity;
using WebApplication1.Middleware;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddControllersWithViews(options =>
{
    options.Filters.Add<HiringExceptionFilter>();
});
builder.Services.AddProblemDetails();
builder.Services.Configure<FormOptions>(options =>
{
    options.MultipartBodyLengthLimit = builder.Configuration.GetValue<long?>("Hiring:MaxCvBytes") ?? 2 * 1024 * 1024;
});
builder.Services.AddHiringApp(builder.Configuration);

// Trazas, no logs. El log es una línea con ids. La traza es cuánto tardó la petición y la consulta.
// En Development salen por la consola. No reemplazan el TraceId que viaja en el mensaje:
// ese id une el clic con el worker; la traza une los tramos de un proceso.
if (builder.Configuration.GetValue<bool>("Telemetry:Console"))
{
    builder.Services.AddOpenTelemetry()
        .WithTracing(tracing => tracing
            .AddAspNetCoreInstrumentation()
            .AddEntityFrameworkCoreInstrumentation()
            .AddConsoleExporter())
        .WithMetrics(metrics => metrics
            .AddAspNetCoreInstrumentation()
            .AddConsoleExporter());
}

var app = builder.Build();

// Este middleware es el de afuera para /api: escribe ProblemDetails y no deja pasar la excepción
// a la página HTML. El resto de las rutas sigue hacia la página de desarrollo o a /Home/Error.
app.UseMiddleware<ApiProblemMiddleware>();

if (app.Environment.IsDevelopment())
{
    app.UseDeveloperExceptionPage();
}
else
{
    app.UseExceptionHandler("/Home/Error");
    app.UseHsts();
}

var culture = new CultureInfo("es");
app.UseRequestLocalization(new RequestLocalizationOptions
{
    DefaultRequestCulture = new RequestCulture(culture),
    SupportedCultures = [culture],
    SupportedUICultures = [culture]
});

app.UseMiddleware<SecurityHeadersMiddleware>();
app.UseHttpsRedirection();
app.UseRouting();
app.UseCors("clients");
app.UseAuthentication();
app.UseAuthorization();
app.UseRateLimiter();
app.UseOutputCache();
app.UseMiddleware<RequestTimingMiddleware>();

if (!RunningUnderEfTools())
{
    using var scope = app.Services.CreateScope();
    var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
    if (db.Database.ProviderName?.Contains("Sqlite", StringComparison.OrdinalIgnoreCase) == true)
        db.Database.EnsureCreated();
    else if (app.Environment.IsDevelopment())
        db.Database.Migrate();

    if (app.Environment.IsDevelopment())
        await IdentitySeeder.SeedAsync(app.Services);
}

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
    app.MapScalarApiReference();
}

app.MapHealthChecks("/health/live", new Microsoft.AspNetCore.Diagnostics.HealthChecks.HealthCheckOptions
{
    Predicate = _ => false
});
app.MapHealthChecks("/health/ready");
app.MapHealthChecks("/health");

app.MapStaticAssets();
app.MapHub<PipelineHub>("/hubs/pipeline");

// Una operación de una línea no necesita un controller. El tablero sí: tiene vista, caché y formulario.
// /api/v1 es el contrato. Quitar un campo o cambiar el significado de un estado obliga a v2.
// Agregar un campo que el cliente puede ignorar no.
app.MapGet("/api/v1/jobs/open-count", async (HiringQueries queries, CancellationToken cancellationToken) =>
{
    var count = await queries.CountOpenAsync(cancellationToken);
    return Results.Ok(new { count });
}).AllowAnonymous();

app.MapControllerRoute(
        name: "default",
        pattern: "{controller=Home}/{action=Index}/{id?}")
    .WithStaticAssets();

app.MapControllers();
app.Run();

static bool RunningUnderEfTools()
{
    return Environment.GetCommandLineArgs()
        .Any(arg => arg.Contains("ef.dll", StringComparison.OrdinalIgnoreCase));
}
