namespace WebApplication1.Hiring;

/// <summary>
/// Estados de una búsqueda. No es el mismo eje que el de una postulación:
/// la búsqueda se publica o se cierra; la persona avanza por el embudo.
/// Cerrada no borra la fila. Retirada es el borrado lógico, en <see cref="JobPosting.IsWithdrawn"/>.
/// </summary>
public enum JobPostingStatus
{
    Borrador = 0,
    Publicada = 1,
    Cerrada = 2
}

/// <summary>
/// Estados de una postulación. El número se guarda en SQL; el salto legal vive en
/// <see cref="ApplicationState"/>, no en este enum. Un enum solo dice qué valores existen.
/// </summary>
public enum ApplicationStatus
{
    Postulada = 0,
    Screening = 1,
    Entrevista = 2,
    Oferta = 3,
    Contratada = 4,
    Rechazada = 5
}

public static class StatusText
{
    public static string For(JobPostingStatus status) => status switch
    {
        JobPostingStatus.Borrador => "Borrador",
        JobPostingStatus.Publicada => "Publicada",
        JobPostingStatus.Cerrada => "Cerrada",
        _ => status.ToString()
    };

    public static string For(ApplicationStatus status) => status switch
    {
        ApplicationStatus.Postulada => "Postulada",
        ApplicationStatus.Screening => "Screening",
        ApplicationStatus.Entrevista => "Entrevista",
        ApplicationStatus.Oferta => "Oferta",
        ApplicationStatus.Contratada => "Contratada",
        ApplicationStatus.Rechazada => "Rechazada",
        _ => status.ToString()
    };
}
