using System.Linq.Expressions;

namespace WebApplication1.Hiring;

/// <summary>
/// Specification. Un predicado con nombre que se puede combinar y que EF traduce a SQL,
/// porque guarda un <see cref="Expression"/> y no un <c>Func</c>. Un <c>Func</c> se ejecutaría
/// en el proceso, después de traer las filas. Sirve cuando la misma regla se usa en dos pantallas
/// (el tablero y el archivo de búsquedas quietas). Un filtro de una sola línea, usado una vez,
/// no necesita este tipo: un método privado con nombre alcanza y se lee igual.
/// </summary>
public interface ISpecification<T>
{
    Expression<Func<T, bool>> Criteria { get; }
}

public static class SpecificationExtensions
{
    public static ISpecification<T> And<T>(this ISpecification<T> left, ISpecification<T> right) =>
        new AndSpecification<T>(left, right);

    public static IQueryable<T> Where<T>(this IQueryable<T> source, ISpecification<T> specification) =>
        source.Where(specification.Criteria);
}

public sealed class AndSpecification<T> : ISpecification<T>
{
    public AndSpecification(ISpecification<T> left, ISpecification<T> right)
    {
        Criteria = ExpressionCombiner.And(left.Criteria, right.Criteria);
    }

    public Expression<Func<T, bool>> Criteria { get; }
}

public sealed class PublishedJob : ISpecification<JobPosting>
{
    public Expression<Func<JobPosting, bool>> Criteria { get; } =
        job => job.Status == JobPostingStatus.Publicada && !job.IsWithdrawn;
}

public sealed class StillOpen : ISpecification<JobPosting>
{
    public StillOpen(DateTime utcNow)
    {
        Criteria = job => job.ClosesOn == null || job.ClosesOn >= utcNow;
    }

    public Expression<Func<JobPosting, bool>> Criteria { get; }
}

public sealed class TitleContains : ISpecification<JobPosting>
{
    public TitleContains(string? query)
    {
        var text = query?.Trim() ?? "";
        Criteria = text.Length == 0
            ? job => true
            : job => job.Title.Contains(text) || job.Area.Contains(text);
    }

    public Expression<Func<JobPosting, bool>> Criteria { get; }
}

/// <summary>
/// Búsqueda publicada que tiene alguna postulación quieta. Se combina con <see cref="PublishedJob"/>.
/// "Quieta" es: no terminó (contratada o rechazada) y nadie la movió desde el corte.
/// </summary>
public sealed class HasStalledApplication : ISpecification<JobPosting>
{
    public HasStalledApplication(DateTime olderThanUtc)
    {
        Criteria = job => job.Applications.Any(application =>
            application.Status != ApplicationStatus.Contratada
            && application.Status != ApplicationStatus.Rechazada
            && application.UpdatedAt < olderThanUtc);
    }

    public Expression<Func<JobPosting, bool>> Criteria { get; }
}

/// <summary>
/// Junta dos lambdas en una. <c>Expression.Invoke</c> no lo traduce SQL Server.
/// Hay que reescribir el cuerpo para que las dos usen el mismo parámetro.
/// </summary>
public static class ExpressionCombiner
{
    public static Expression<Func<T, bool>> And<T>(Expression<Func<T, bool>> left, Expression<Func<T, bool>> right)
    {
        var parameter = Expression.Parameter(typeof(T), "entity");
        var leftBody = new ParameterReplaceVisitor(left.Parameters[0], parameter).Visit(left.Body)!;
        var rightBody = new ParameterReplaceVisitor(right.Parameters[0], parameter).Visit(right.Body)!;
        return Expression.Lambda<Func<T, bool>>(Expression.AndAlso(leftBody, rightBody), parameter);
    }

    private sealed class ParameterReplaceVisitor : ExpressionVisitor
    {
        private readonly ParameterExpression _from;
        private readonly ParameterExpression _to;

        public ParameterReplaceVisitor(ParameterExpression from, ParameterExpression to)
        {
            _from = from;
            _to = to;
        }

        protected override Expression VisitParameter(ParameterExpression node) =>
            node == _from ? _to : base.VisitParameter(node);
    }
}
