using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using System.Text;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using WebApplication1.Data;
using WebApplication1.Health;
using WebApplication1.Hiring;
using WebApplication1.Hubs;
using WebApplication1.Identity;
using WebApplication1.Messaging;
using WebApplication1.OpenApi;
using WebApplication1.Options;

namespace WebApplication1.Extensions;

/// <summary>
/// Quién implementa qué. <c>Program.cs</c> se queda con el orden de la petición.
/// Las contraseñas no se leen de <c>appsettings.json</c>. El entorno pisa al JSON de Development,
/// y ese JSON pisa al base. <c>IOptions&lt;HiringOptions&gt;</c> ve el resultado de ese orden.
/// </summary>
public static class ServiceCollectionExtensions
{
    public static IServiceCollection AddHiringApp(this IServiceCollection services, IConfiguration configuration)
    {
        var connectionString = configuration.GetConnectionString("SqlServerConnection");
        if (string.IsNullOrWhiteSpace(connectionString))
        {
            throw new InvalidOperationException(
                "Falta ConnectionStrings:SqlServerConnection. En la máquina de desarrollo está en appsettings.Development.json; en Compose la pisa la variable ConnectionStrings__SqlServerConnection.");
        }

        // Scoped: una instancia por petición. El worker abre otro alcance por mensaje.
        // Un singleton no puede guardar este contexto: lo capturaría el primero y lo usaría el segundo.
        services.AddDbContext<AppDbContext>(options =>
            options.UseSqlServer(connectionString));

        services.Configure<HiringOptions>(configuration.GetSection(HiringOptions.SectionName));
        services.Configure<ClientCorsOptions>(configuration.GetSection(ClientCorsOptions.SectionName));

        var jwt = configuration.GetSection(JwtOptions.SectionName).Get<JwtOptions>() ?? new JwtOptions();
        if (string.IsNullOrWhiteSpace(jwt.Key) || jwt.Key.Length < 32)
        {
            throw new InvalidOperationException(
                "Jwt:Key debe tener al menos 32 caracteres. En Development está en appsettings.Development.json; en un despliegue, en la variable Jwt__Key.");
        }

        services.Configure<JwtOptions>(configuration.GetSection(JwtOptions.SectionName));
        services.AddSingleton<JwtTokenService>();
        services.AddSingleton(TimeProvider.System);

        services.AddIdentity<AppUser, IdentityRole>(options =>
            {
                options.SignIn.RequireConfirmedEmail = false;
                options.User.RequireUniqueEmail = true;
                options.Password.RequiredLength = 8;
                options.Password.RequireDigit = true;
                options.Password.RequireUppercase = true;
                options.Password.RequireLowercase = true;
                options.Password.RequireNonAlphanumeric = true;
                options.Lockout.MaxFailedAccessAttempts = 5;
                options.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(5);
                options.Lockout.AllowedForNewUsers = true;
            })
            .AddEntityFrameworkStores<AppDbContext>()
            .AddDefaultTokenProviders();

        services.ConfigureApplicationCookie(options =>
        {
            options.LoginPath = "/Account/Login";
            options.AccessDeniedPath = "/Account/Denied";
            options.Cookie.HttpOnly = true;
            options.Cookie.SameSite = SameSiteMode.Lax;
            options.Cookie.SecurePolicy = CookieSecurePolicy.SameAsRequest;
            options.ExpireTimeSpan = TimeSpan.FromHours(8);
            options.SlidingExpiration = true;
        });

        services.AddAuthentication()
            .AddJwtBearer(JwtBearerDefaults.AuthenticationScheme, options =>
            {
                options.MapInboundClaims = false;
                options.TokenValidationParameters = new TokenValidationParameters
                {
                    ValidateIssuer = true,
                    ValidIssuer = jwt.Issuer,
                    ValidateAudience = true,
                    ValidAudience = jwt.Audience,
                    ValidateIssuerSigningKey = true,
                    IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwt.Key)),
                    ValidateLifetime = true,
                    ClockSkew = TimeSpan.FromMinutes(1),
                    NameClaimType = ClaimTypes.Name,
                    RoleClaimType = ClaimTypes.Role
                };
            })
            .AddPolicyScheme(AuthSchemes.Smart, "Cookie o JWT", options =>
            {
                options.ForwardDefaultSelector = context =>
                    context.Request.Path.StartsWithSegments("/api")
                        ? JwtBearerDefaults.AuthenticationScheme
                        : IdentityConstants.ApplicationScheme;
            });

        services.PostConfigure<AuthenticationOptions>(options =>
        {
            options.DefaultScheme = AuthSchemes.Smart;
            options.DefaultAuthenticateScheme = AuthSchemes.Smart;
            options.DefaultChallengeScheme = AuthSchemes.Smart;
        });

        services.AddAuthorization(options =>
        {
            options.AddPolicy("Recruiter", policy => policy.RequireRole(AppRoles.Admin, AppRoles.Recruiter));
            options.AddPolicy("ViewApplication", policy => policy.Requirements.Add(new ViewApplicationRequirement()));
            options.AddPolicy("ViewProfile", policy => policy.Requirements.Add(new ViewProfileRequirement()));
        });
        services.AddSingleton<IAuthorizationHandler, ViewApplicationHandler>();
        services.AddSingleton<IAuthorizationHandler, ViewProfileHandler>();

        services.AddRateLimiter(options =>
        {
            options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
            options.AddPolicy("login", httpContext =>
                RateLimitPartition.GetFixedWindowLimiter(
                    httpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown",
                    _ => new FixedWindowRateLimiterOptions
                    {
                        PermitLimit = 10,
                        Window = TimeSpan.FromMinutes(1),
                        QueueLimit = 0
                    }));
        });

        var redis = configuration.GetConnectionString("Redis");
        if (string.IsNullOrWhiteSpace(redis))
        {
            // Sin cadena, el proceso arranca igual (los tests, un Rider sin Redis).
            // Esta caché no se comparte entre procesos y muere con el sitio. No es el Redis del curso.
            services.AddDistributedMemoryCache();
        }
        else
        {
            services.AddStackExchangeRedisCache(options => options.Configuration = redis);
        }

        services.AddScoped<CacheAside>();
        services.AddScoped<CacheVersion>();
        services.AddScoped<HiringQueries>();
        services.AddScoped<SqlJobBoard>();
        services.AddScoped<IJobBoard>(provider => new CachedJobBoard(
            provider.GetRequiredService<SqlJobBoard>(),
            provider.GetRequiredService<CacheAside>(),
            provider.GetRequiredService<CacheVersion>()));
        services.AddScoped<SqlRanking>();
        services.AddScoped<IRanking>(provider => new CachedRanking(
            provider.GetRequiredService<SqlRanking>(),
            provider.GetRequiredService<CacheAside>(),
            provider.GetRequiredService<CacheVersion>()));
        services.AddScoped<ICandidateRanker, SkillOverlapRanker>();
        services.AddScoped<ICandidateRanker, RecentInterviewRanker>();
        services.AddScoped<ICvStore, DiskCvStore>();
        services.AddScoped<ApplicationWorkflow>();
        services.AddScoped<JobPostingWorkflow>();
        services.AddScoped<DomainEventDispatcher>();
        services.AddScoped<ApplicationHistoryHandler>();
        services.AddScoped<IDomainEventHandler<ApplicationStatusChanged>>(provider => provider.GetRequiredService<ApplicationHistoryHandler>());
        services.AddScoped<IDomainEventHandler<ApplicationSubmitted>>(provider => provider.GetRequiredService<ApplicationHistoryHandler>());
        services.AddScoped<OutboxHandler>();
        services.AddScoped<IDomainEventHandler<ApplicationStatusChanged>>(provider => provider.GetRequiredService<OutboxHandler>());
        services.AddScoped<IDomainEventHandler<ApplicationSubmitted>>(provider => provider.GetRequiredService<OutboxHandler>());
        services.AddScoped<PipelineNotifier>();
        services.AddScoped<IDomainEventHandler<ApplicationStatusChanged>>(provider => provider.GetRequiredService<PipelineNotifier>());
        services.AddScoped<IDomainEventHandler<ApplicationSubmitted>>(provider => provider.GetRequiredService<PipelineNotifier>());

        services.AddSignalR();
        services.AddOutputCache(options =>
        {
            options.AddPolicy("public-board", builder => builder.AddPolicy<AnonymousBoardCachePolicy>());
        });
        services.AddSingleton<AnonymousBoardCachePolicy>();

        var webhook = configuration["Hiring:HiredWebhookUrl"];
        services.AddHttpClient<HiredWebhook>(client =>
        {
            if (!string.IsNullOrWhiteSpace(webhook))
                client.BaseAddress = new Uri(webhook);
            client.Timeout = TimeSpan.FromSeconds(5);
        });

        var origins = configuration.GetSection(ClientCorsOptions.SectionName + ":Origins").Get<string[]>() ?? [];
        services.AddCors(options =>
        {
            options.AddPolicy("clients", policy =>
            {
                // AllowAnyOrigin junto con AllowCredentials (cookies o Authorization) lo rechaza el navegador
                // y, si se forzara, cualquier sitio podría llamar la API con la credencial del usuario.
                // SameSite no reemplaza esto: SameSite decide cuándo se adjunta la cookie, CORS quién puede leer la respuesta.
                // Sin orígenes configurados la política no abre a nadie. El sitio Razor es el mismo origen y no pasa por CORS.
                if (origins.Length == 0)
                    return;
                policy.WithOrigins(origins).AllowAnyHeader().AllowAnyMethod().AllowCredentials();
            });
        });

        services.AddHealthChecks()
            .AddDbContextCheck<AppDbContext>("database")
            .AddCheck<RedisHealthCheck>("redis")
            .AddCheck<RabbitHealthCheck>("rabbit");

        services.AddOpenApi(options =>
        {
            options.AddDocumentTransformer<BearerSecuritySchemeTransformer>();
            options.AddOperationTransformer<BearerSecuritySchemeTransformer>();
        });

        BusRegistration.AddHiringPublisher(services, configuration);
        return services;
    }
}

/// <summary>
/// El aviso HTTP vive en el worker. El sitio registra el cliente igual para que el tipo exista
/// si un test lo pide. <c>new HttpClient()</c> abre un socket por llamada y cachea el DNS para siempre.
/// La fábrica reutiliza los handlers y respeta el TTL del nombre. Sin URL, el cliente no llama a nadie.
/// </summary>
public sealed class HiredWebhook
{
    private readonly HttpClient _http;
    private readonly ILogger<HiredWebhook> _logger;

    public HiredWebhook(HttpClient http, ILogger<HiredWebhook> logger)
    {
        _http = http;
        _logger = logger;
    }

    public async Task NotifyAsync(int applicationId, CancellationToken cancellationToken)
    {
        if (_http.BaseAddress is null)
        {
            _logger.LogInformation("Contratación {ApplicationId} sin webhook configurado", applicationId);
            return;
        }

        using var response = await _http.PostAsJsonAsync("/hired", new { applicationId }, cancellationToken);
        response.EnsureSuccessStatusCode();
    }
}
