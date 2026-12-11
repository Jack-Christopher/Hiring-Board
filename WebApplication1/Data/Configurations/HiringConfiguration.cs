using WebApplication1.Messaging;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using WebApplication1.Hiring;

namespace WebApplication1.Data.Configurations;

/// <summary>
/// El índice de postulaciones es el par (búsqueda, estado), no el estado solo.
/// El embudo siempre filtra por una búsqueda y después agrupa por estado. Un índice solo de estado
/// ordena el embudo de toda la empresa y no ayuda a esa consulta. El índice único
/// (búsqueda, candidato) es el que convierte el segundo POST en un 409: la comprobación en memoria
/// pierde la carrera si dos requests pasan el <c>Any</c> antes de insertar.
/// </summary>
public class JobPostingConfiguration : IEntityTypeConfiguration<JobPosting>
{
    public void Configure(EntityTypeBuilder<JobPosting> builder)
    {
        builder.ToTable("JobPostings");
        builder.Property(job => job.Title).HasMaxLength(120).IsRequired();
        builder.Property(job => job.Area).HasMaxLength(80).IsRequired();
        builder.Property(job => job.Description).HasMaxLength(4000).IsRequired();
        builder.Property(job => job.SalaryMin).HasPrecision(12, 2);
        builder.Property(job => job.SalaryMax).HasPrecision(12, 2);
        builder.Property(job => job.CreatedAt).HasConversion(UtcDateTime.Converter);
        builder.Property(job => job.ClosesOn).HasConversion(UtcDateTime.NullableConverter);
        builder.HasIndex(job => new { job.Status, job.ClosesOn });

        // Borrado lógico. Las consultas normales no ven la fila. IgnoreQueryFilters la trae de vuelta
        // cuando el reclutador abre el archivo. Un DELETE físico rompería la historia de postulaciones
        // o la borraría en cascada, y las dos cosas son pérdida de datos.
        builder.HasQueryFilter(job => !job.IsWithdrawn);
    }
}

public class SkillConfiguration : IEntityTypeConfiguration<Skill>
{
    public void Configure(EntityTypeBuilder<Skill> builder)
    {
        builder.ToTable("Skills");
        builder.Property(skill => skill.Name).HasMaxLength(80).IsRequired();
        builder.HasIndex(skill => skill.Name).IsUnique();
    }
}

public class JobPostingSkillConfiguration : IEntityTypeConfiguration<JobPostingSkill>
{
    public void Configure(EntityTypeBuilder<JobPostingSkill> builder)
    {
        builder.ToTable("JobPostingSkills");
        builder.HasKey(row => new { row.JobPostingId, row.SkillId });
        builder.HasOne(row => row.JobPosting).WithMany(job => job.Skills).HasForeignKey(row => row.JobPostingId);
        builder.HasOne(row => row.Skill).WithMany(skill => skill.Jobs).HasForeignKey(row => row.SkillId);
    }
}

public class CandidateProfileConfiguration : IEntityTypeConfiguration<CandidateProfile>
{
    public void Configure(EntityTypeBuilder<CandidateProfile> builder)
    {
        builder.ToTable("CandidateProfiles");
        builder.Property(profile => profile.DisplayName).HasMaxLength(120).IsRequired();
        builder.Property(profile => profile.CvRelativePath).HasMaxLength(260);
        builder.HasIndex(profile => profile.UserId).IsUnique();
        builder.HasOne(profile => profile.User).WithMany().HasForeignKey(profile => profile.UserId);
    }
}

public class CandidateSkillConfiguration : IEntityTypeConfiguration<CandidateSkill>
{
    public void Configure(EntityTypeBuilder<CandidateSkill> builder)
    {
        builder.ToTable("CandidateSkills");
        builder.HasKey(row => new { row.CandidateProfileId, row.SkillId });
        builder.HasOne(row => row.Candidate).WithMany(profile => profile.Skills).HasForeignKey(row => row.CandidateProfileId);
        builder.HasOne(row => row.Skill).WithMany(skill => skill.Candidates).HasForeignKey(row => row.SkillId);
    }
}

public class ApplicationConfiguration : IEntityTypeConfiguration<Application>
{
    public void Configure(EntityTypeBuilder<Application> builder)
    {
        builder.ToTable("Applications");
        builder.Property(application => application.UpdatedAt).HasConversion(UtcDateTime.Converter);
        builder.Property(application => application.IntakeRecordedAt).HasConversion(UtcDateTime.NullableConverter);
        builder.Property(application => application.RowVersion).IsRowVersion();
        builder.HasIndex(application => new { application.JobPostingId, application.Status });
        builder.HasIndex(application => new { application.JobPostingId, application.CandidateProfileId }).IsUnique();
        builder.HasOne(application => application.JobPosting)
            .WithMany(job => job.Applications)
            .HasForeignKey(application => application.JobPostingId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne(application => application.Candidate)
            .WithMany(profile => profile.Applications)
            .HasForeignKey(application => application.CandidateProfileId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}

public class InterviewConfiguration : IEntityTypeConfiguration<Interview>
{
    public void Configure(EntityTypeBuilder<Interview> builder)
    {
        builder.ToTable("Interviews");
        builder.Property(interview => interview.ScheduledAt).HasConversion(UtcDateTime.Converter);
        builder.HasOne(interview => interview.Application)
            .WithMany(application => application.Interviews)
            .HasForeignKey(interview => interview.ApplicationId);
    }
}

public class ApplicationHistoryConfiguration : IEntityTypeConfiguration<ApplicationHistory>
{
    public void Configure(EntityTypeBuilder<ApplicationHistory> builder)
    {
        builder.ToTable("ApplicationHistory");
        builder.Property(row => row.ActorId).HasMaxLength(450).IsRequired();
        builder.Property(row => row.At).HasConversion(UtcDateTime.Converter);
        builder.HasOne(row => row.Application)
            .WithMany(application => application.History)
            .HasForeignKey(row => row.ApplicationId);
    }
}

public class ProcessedMessageConfiguration : IEntityTypeConfiguration<ProcessedMessage>
{
    public void Configure(EntityTypeBuilder<ProcessedMessage> builder)
    {
        builder.ToTable("ProcessedMessages");
        builder.HasKey(message => message.Id);
        builder.Property(message => message.ProcessedAt).HasConversion(UtcDateTime.Converter);
    }
}

/// <summary>
/// Tabla propia del outbox. Vive en la misma base que la postulación para confirmarse en la misma
/// transacción. No es una tabla de negocio: la escribe el handler y la vacía el despachador del sitio.
/// El índice por <see cref="OutboxRow.SentAt"/> es el que usa el poll de "todavía no salió".
/// </summary>
public class OutboxRowConfiguration : IEntityTypeConfiguration<OutboxRow>
{
    public void Configure(EntityTypeBuilder<OutboxRow> builder)
    {
        builder.ToTable("OutboxRows");
        builder.Property(row => row.TypeName).HasMaxLength(120);
        builder.Property(row => row.TraceId).HasMaxLength(64);
        builder.Property(row => row.LastError).HasMaxLength(500);
        builder.Property(row => row.CreatedAt).HasConversion(UtcDateTime.Converter);
        builder.Property(row => row.SentAt).HasConversion(UtcDateTime.NullableConverter);
        builder.HasIndex(row => row.SentAt);
        builder.HasIndex(row => row.MessageId).IsUnique();
    }
}
