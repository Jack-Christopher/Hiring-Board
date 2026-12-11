using Microsoft.Extensions.Options;
using HiringOptions = WebApplication1.Options.HiringOptions;

namespace WebApplication1.Hiring;

/// <summary>
/// Adapter. El perfil pide guardar y abrir. No sabe si abajo hay un disco, un blob o un diccionario.
/// No es un repositorio genérico: no esconde las tablas, esconde un sistema de afuera (el archivo).
/// Un <c>IRepository&lt;T&gt;</c> que envuelve un DbSet no adapta nada y tapa el SQL que este curso quiere leer.
/// Sustitución: <see cref="MemoryCvStore"/> entra en los tests donde el perfil espera <see cref="ICvStore"/>.
/// El perfil no pregunta "¿estoy en disco?".
/// </summary>
public interface ICvStore
{
    Task<string> SaveAsync(int profileId, string originalFileName, Stream content, CancellationToken cancellationToken);

    Task<CvFile?> OpenAsync(string relativePath, CancellationToken cancellationToken);
}

public sealed record CvFile(Stream Content, string ContentType, string DownloadName);

public sealed class DiskCvStore : ICvStore
{
    private static readonly HashSet<string> Allowed = new(StringComparer.OrdinalIgnoreCase) { ".pdf", ".docx" };
    private readonly string _root;
    private readonly long _maxBytes;
    private readonly ILogger<DiskCvStore> _logger;

    public DiskCvStore(IWebHostEnvironment environment, IOptions<HiringOptions> options, ILogger<DiskCvStore> logger)
    {
        var configured = options.Value.CvRoot;
        _root = string.IsNullOrWhiteSpace(configured)
            ? Path.Combine(environment.ContentRootPath, "App_Data", "cvs")
            : configured;
        _maxBytes = options.Value.MaxCvBytes;
        _logger = logger;

        var root = Path.GetFullPath(_root);
        var webRoot = Path.GetFullPath(environment.WebRootPath);
        if (root.StartsWith(webRoot, StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException(
                "La carpeta del CV está dentro de wwwroot. Todo lo que hay ahí se puede pedir por URL, sin pasar por la autorización.");
        }
    }

    public async Task<string> SaveAsync(int profileId, string originalFileName, Stream content, CancellationToken cancellationToken)
    {
        var extension = Path.GetExtension(originalFileName);
        if (!Allowed.Contains(extension))
            throw new DomainRuleException("El CV tiene que ser PDF o DOCX.");

        using var buffer = new MemoryStream();
        var chunk = new byte[81920];
        var total = 0;
        int read;
        while ((read = await content.ReadAsync(chunk, cancellationToken)) > 0)
        {
            total += read;
            if (total > _maxBytes)
                throw new DomainRuleException("El CV supera el tamaño permitido.");
            buffer.Write(chunk, 0, read);
        }

        if (total == 0)
            throw new DomainRuleException("El archivo está vacío.");
        if (!HeaderMatches(extension, buffer.GetBuffer()))
            throw new DomainRuleException("El contenido no coincide con la extensión.");

        var relative = Path.Combine(profileId.ToString(), Guid.NewGuid().ToString("N") + extension.ToLowerInvariant());
        var full = FullPath(relative);
        Directory.CreateDirectory(Path.GetDirectoryName(full)!);
        buffer.Position = 0;
        await using var file = File.Create(full);
        await buffer.CopyToAsync(file, cancellationToken);

        // El id del perfil alcanza para seguir el hecho. La ruta y los bytes no van al log.
        _logger.LogInformation("CV guardado para el perfil {ProfileId}", profileId);
        return relative.Replace('\\', '/');
    }

    public Task<CvFile?> OpenAsync(string relativePath, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(relativePath) || relativePath.Contains("..", StringComparison.Ordinal))
            return Task.FromResult<CvFile?>(null);

        string full;
        try
        {
            full = FullPath(relativePath);
        }
        catch (InvalidOperationException)
        {
            return Task.FromResult<CvFile?>(null);
        }

        if (!File.Exists(full))
            return Task.FromResult<CvFile?>(null);

        var extension = Path.GetExtension(full);
        var stream = File.OpenRead(full);
        var type = extension.Equals(".pdf", StringComparison.OrdinalIgnoreCase) ? "application/pdf" : "application/vnd.openxmlformats-officedocument.wordprocessingml.document";
        return Task.FromResult<CvFile?>(new CvFile(stream, type, "cv" + extension));
    }

    private string FullPath(string relative)
    {
        var root = Path.GetFullPath(_root);
        var full = Path.GetFullPath(Path.Combine(root, relative));
        if (!full.StartsWith(root, StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Ruta de CV fuera de la carpeta configurada.");
        return full;
    }

    private static bool HeaderMatches(string extension, byte[] content)
    {
        if (content.Length < 4)
            return false;
        if (extension.Equals(".pdf", StringComparison.OrdinalIgnoreCase))
            return content[0] == (byte)'%' && content[1] == (byte)'P' && content[2] == (byte)'D' && content[3] == (byte)'F';
        return content[0] == (byte)'P' && content[1] == (byte)'K';
    }
}

/// <summary>
/// El otro adaptador. Los tests no crean carpetas ni dependen del disco del agente.
/// </summary>
public sealed class MemoryCvStore : ICvStore
{
    private readonly Dictionary<string, byte[]> _files = new(StringComparer.Ordinal);

    public async Task<string> SaveAsync(int profileId, string originalFileName, Stream content, CancellationToken cancellationToken)
    {
        using var buffer = new MemoryStream();
        await content.CopyToAsync(buffer, cancellationToken);
        var relative = profileId + "/" + Guid.NewGuid().ToString("N") + Path.GetExtension(originalFileName);
        _files[relative] = buffer.ToArray();
        return relative;
    }

    public Task<CvFile?> OpenAsync(string relativePath, CancellationToken cancellationToken)
    {
        if (!_files.TryGetValue(relativePath, out var bytes))
            return Task.FromResult<CvFile?>(null);
        return Task.FromResult<CvFile?>(new CvFile(new MemoryStream(bytes), "application/octet-stream", "cv"));
    }
}
