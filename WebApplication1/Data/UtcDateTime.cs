using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace WebApplication1.Data;

/// <summary>
/// SQL Server guarda <c>datetime2</c> sin zona. Al leer, EF deja <see cref="DateTimeKind.Unspecified"/>
/// y un JSON sin la Z se interpreta como hora local en el cliente. El conversor no cambia la columna:
/// al materializar, marca el valor como UTC, que es lo que escribimos.
/// </summary>
public static class UtcDateTime
{
    public static readonly ValueConverter<DateTime, DateTime> Converter = new(
        value => value,
        value => DateTime.SpecifyKind(value, DateTimeKind.Utc));

    public static readonly ValueConverter<DateTime?, DateTime?> NullableConverter = new(
        value => value,
        value => value.HasValue ? DateTime.SpecifyKind(value.Value, DateTimeKind.Utc) : value);
}
