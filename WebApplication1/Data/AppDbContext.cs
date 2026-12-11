using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using WebApplication1.Data.Configurations;
using WebApplication1.Hiring;
using WebApplication1.Identity;
using WebApplication1.Messaging;

namespace WebApplication1.Data;

/// <summary>
/// Unidad de trabajo. Identity y la contratación viven en la misma base para que la postulación,
/// la historia y el outbox confirmen en una transacción. El contexto es scoped: uno por petición
/// y, en el worker, uno por mensaje. Un singleton que lo guarde mezcla filas de dos mensajes.
/// </summary>
public class AppDbContext : IdentityDbContext<AppUser>
{
    public AppDbContext(DbContextOptions<AppDbContext> options)
        : base(options)
    {
    }

    public DbSet<JobPosting> JobPostings => Set<JobPosting>();

    public DbSet<Skill> Skills => Set<Skill>();

    public DbSet<CandidateProfile> CandidateProfiles => Set<CandidateProfile>();

    public DbSet<Application> Applications => Set<Application>();

    public DbSet<Interview> Interviews => Set<Interview>();

    public DbSet<ApplicationHistory> ApplicationHistories => Set<ApplicationHistory>();

    public DbSet<ProcessedMessage> ProcessedMessages => Set<ProcessedMessage>();

    public DbSet<OutboxRow> OutboxRows => Set<OutboxRow>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(AppDbContext).Assembly);

        // SQL Server genera el rowversion. SQLite no, y el INSERT lo omite porque es un token
        // generado por la base. El default deja la prueba en memoria sin cambiar la migración de SQL Server:
        // esta rama no corre cuando el proveedor es SQL Server, que es el de dotnet ef.
        if (Database.ProviderName?.Contains("Sqlite", StringComparison.OrdinalIgnoreCase) == true)
        {
            modelBuilder.Entity<Application>().Property(application => application.RowVersion)
                .HasDefaultValueSql("X'01'");
        }
    }
}
