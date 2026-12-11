using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using WebApplication1.Data;
using WebApplication1.Hiring;
using WebApplication1.Identity;
using WebApplication1.Messaging;

namespace WebApplication1.Tests;

/// <summary>
/// Estas pruebas no levantan SQL Server, Redis ni RabbitMQ.
/// El ranking y la transición usan SQLite en memoria. El host de la API también,
/// y el bus no se registra porque la prueba deja vacío RabbitMQ__Host.
/// No cubren el delivery real del outbox ni el job del reloj: eso exige los contenedores.
/// </summary>
public class HiringBehaviorTests
{
    [Fact]
    public async Task Ranking_puts_the_closer_skill_overlap_first()
    {
        await using var db = await NewDatabaseAsync();
        var csharp = new Skill { Name = "C#" };
        var sql = new Skill { Name = "SQL" };
        db.Skills.AddRange(csharp, sql);
        var job = new JobPosting
        {
            Title = "Dev",
            Area = "Producto",
            Description = "Curso",
            SalaryMin = 1,
            SalaryMax = 2,
            Openings = 1,
            Status = JobPostingStatus.Publicada,
            CreatedAt = DateTime.UtcNow
        };
        db.JobPostings.Add(job);
        db.Users.AddRange(
            new AppUser { Id = "ada", UserName = "ada", Email = "ada@localhost" },
            new AppUser { Id = "bea", UserName = "bea", Email = "bea@localhost" });
        var ada = new CandidateProfile { UserId = "ada", DisplayName = "Ada" };
        var bea = new CandidateProfile { UserId = "bea", DisplayName = "Bea" };
        db.CandidateProfiles.AddRange(ada, bea);
        await db.SaveChangesAsync();

        db.Set<JobPostingSkill>().AddRange(
            new JobPostingSkill { JobPostingId = job.Id, SkillId = csharp.Id },
            new JobPostingSkill { JobPostingId = job.Id, SkillId = sql.Id });
        db.Set<CandidateSkill>().AddRange(
            new CandidateSkill { CandidateProfileId = ada.Id, SkillId = csharp.Id },
            new CandidateSkill { CandidateProfileId = ada.Id, SkillId = sql.Id },
            new CandidateSkill { CandidateProfileId = bea.Id, SkillId = sql.Id });
        db.Applications.AddRange(
            new Application { JobPostingId = job.Id, CandidateProfileId = ada.Id, UpdatedAt = DateTime.UtcNow },
            new Application { JobPostingId = job.Id, CandidateProfileId = bea.Id, UpdatedAt = DateTime.UtcNow });
        await db.SaveChangesAsync();

        var ranked = await new HiringQueries(db, TimeProvider.System).RankAsync(job.Id, new SkillOverlapRanker(), CancellationToken.None);

        Assert.Equal(new[] { "Ada", "Bea" }, ranked.Select(candidate => candidate.DisplayName).ToArray());
        Assert.Equal(2, ranked[0].Score);
        Assert.Equal(1, ranked[1].Score);
    }

    [Fact]
    public async Task Illegal_transition_is_not_stored()
    {
        await using var db = await NewDatabaseAsync();
        db.Users.Add(new AppUser { Id = "ada", UserName = "ada", Email = "ada@localhost" });
        var profile = new CandidateProfile { UserId = "ada", DisplayName = "Ada" };
        var job = new JobPosting
        {
            Title = "Dev",
            Area = "Producto",
            Description = "Curso",
            SalaryMin = 1,
            SalaryMax = 2,
            Openings = 1,
            Status = JobPostingStatus.Publicada,
            CreatedAt = DateTime.UtcNow
        };
        db.CandidateProfiles.Add(profile);
        db.JobPostings.Add(job);
        await db.SaveChangesAsync();
        var application = new Application
        {
            JobPostingId = job.Id,
            CandidateProfileId = profile.Id,
            Status = ApplicationStatus.Postulada,
            UpdatedAt = DateTime.UtcNow
        };
        db.Applications.Add(application);
        await db.SaveChangesAsync();

        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton(db);
        services.AddSingleton(TimeProvider.System);
        services.AddScoped<ApplicationHistoryHandler>();
        services.AddScoped<IDomainEventHandler<ApplicationStatusChanged>>(provider => provider.GetRequiredService<ApplicationHistoryHandler>());
        await using var provider = services.BuildServiceProvider();
        var cache = new MemoryDistributedCache(Microsoft.Extensions.Options.Options.Create(new MemoryDistributedCacheOptions()));
        var workflow = new ApplicationWorkflow(
            db,
            new DomainEventDispatcher(provider),
            TimeProvider.System,
            new CacheVersion(cache, provider.GetRequiredService<ILogger<CacheVersion>>()),
            provider.GetRequiredService<ILogger<ApplicationWorkflow>>());

        await Assert.ThrowsAsync<IllegalTransitionException>(() =>
            workflow.MoveAsync(application.Id, ApplicationStatus.Contratada, "recruiter", CancellationToken.None));

        var stored = await db.Applications.AsNoTracking().SingleAsync();
        Assert.Equal(ApplicationStatus.Postulada, stored.Status);
        Assert.Empty(await db.ApplicationHistories.ToListAsync());
    }

    [Fact]
    public async Task Same_message_is_handled_once()
    {
        await using var db = await NewDatabaseAsync();
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton(db);
        await using var provider = services.BuildServiceProvider();
        var consumer = new CountingConsumer(provider.GetRequiredService<IServiceScopeFactory>(), provider.GetRequiredService<ILogger<CountingConsumer>>());
        var message = new ApplicationSubmittedMessage { MessageId = Guid.NewGuid(), ApplicationId = 1 };

        await consumer.ProcessAsync(message, CancellationToken.None);
        await consumer.ProcessAsync(message, CancellationToken.None);

        Assert.Equal(1, consumer.Calls);
        Assert.Equal(1, await db.ProcessedMessages.CountAsync());
    }

    [Fact]
    public async Task Memory_cv_store_roundtrips_without_a_folder()
    {
        var store = new MemoryCvStore();
        var relative = await store.SaveAsync(4, "cv.pdf", new MemoryStream([1, 2, 3]), CancellationToken.None);
        var opened = await store.OpenAsync(relative, CancellationToken.None);

        Assert.NotNull(opened);
        using var copy = new MemoryStream();
        await opened.Content.CopyToAsync(copy);
        Assert.Equal(new byte[] { 1, 2, 3 }, copy.ToArray());
    }

    private static async Task<AppDbContext> NewDatabaseAsync()
    {
        var connection = new Microsoft.Data.Sqlite.SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        var options = new DbContextOptionsBuilder<AppDbContext>().UseSqlite(connection).Options;
        var db = new AppDbContext(options);
        await db.Database.EnsureCreatedAsync();
        return db;
    }

    private sealed class CountingConsumer : IdempotentConsumer<ApplicationSubmittedMessage>
    {
        public int Calls { get; private set; }

        public CountingConsumer(IServiceScopeFactory scopes, ILogger logger) : base(scopes, logger)
        {
        }

        protected override Task HandleAsync(ApplicationSubmittedMessage message, IServiceProvider services, CancellationToken cancellationToken)
        {
            Calls++;
            return Task.CompletedTask;
        }
    }
}
