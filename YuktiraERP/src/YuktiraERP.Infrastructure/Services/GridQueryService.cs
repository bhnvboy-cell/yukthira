using System.Globalization;
using System.Linq.Expressions;
using System.Reflection;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using YuktiraERP.Core.Interfaces;

namespace YuktiraERP.Infrastructure.Services;

public class GridQueryService : IGridQueryService
{
    private static readonly Regex ClauseRegex = new(
        @"^(?<field>\w+)\s+(?<op>eq|neq|gt|gte|lt|lte|contains|startswith)\s+(?<value>.+)$",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    public IQueryable<T> Apply<T>(IQueryable<T> source, GridQuery query) where T : class
    {
        if (!string.IsNullOrWhiteSpace(query.Filter))
        {
            var predicate = BuildFilter<T>(query.Filter!);
            source = source.Where(predicate);
        }

        if (!string.IsNullOrWhiteSpace(query.Sort))
        {
            source = ApplySort(source, query.Sort!);
        }

        var page = Math.Max(1, query.Page);
        var size = Math.Clamp(query.PageSize, 1, 500);
        return source.Skip((page - 1) * size).Take(size);
    }

    public async Task<GridPage<T>> QueryAsync<T>(IQueryable<T> source, GridQuery query,
        CancellationToken ct = default) where T : class
    {
        var total = await source.CountAsync(ct);
        var rows = await Apply(source, query).ToListAsync(ct);
        return new GridPage<T>(total, Math.Max(1, query.Page), Math.Clamp(query.PageSize, 1, 500), rows);
    }

    private static Expression<Func<T, bool>> BuildFilter<T>(string filter)
    {
        var param = Expression.Parameter(typeof(T), "x");
        Expression? body = null;

        foreach (var raw in filter.Split(" and ", StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var match = ClauseRegex.Match(raw);
            if (!match.Success)
                throw new ArgumentException($"Invalid filter clause '{raw}'. Expected 'Field op Value'.", nameof(filter));

            var field = match.Groups["field"].Value;
            var op = match.Groups["op"].Value.ToLowerInvariant();
            var rawValue = match.Groups["value"].Value.Trim().Trim('\'');

            var prop = typeof(T).GetProperty(field,
                BindingFlags.Public | BindingFlags.Instance | BindingFlags.IgnoreCase);
            if (prop == null)
                throw new ArgumentException($"Unknown filter field '{field}' on {typeof(T).Name}.", nameof(filter));

            var member = Expression.Property(param, prop);
            var clause = BuildClause(member, prop.PropertyType, op, rawValue, field);
            body = body == null ? clause : Expression.AndAlso(body, clause);
        }

        if (body == null)
            throw new ArgumentException("Filter is empty.", nameof(filter));

        return Expression.Lambda<Func<T, bool>>(body, param);
    }

    private static Expression BuildClause(MemberExpression member, Type type, string op, string rawValue, string field)
    {
        if (op is "contains" or "startswith")
        {
            if (type != typeof(string))
                throw new ArgumentException($"Operator '{op}' is only valid on string field '{field}'.");
            var method = typeof(string).GetMethod(op == "contains" ? nameof(string.Contains) : nameof(string.StartsWith),
                new[] { typeof(string) })!;
            return Expression.Call(member, method, Expression.Constant(rawValue));
        }

        object converted;
        try
        {
            converted = ConvertValue(type, rawValue);
        }
        catch (Exception ex) when (ex is FormatException or OverflowException or InvalidCastException)
        {
            throw new ArgumentException($"Value '{rawValue}' is not valid for field '{field}' ({type.Name}).");
        }

        var constant = Expression.Constant(converted, type);
        return op switch
        {
            "eq" => Expression.Equal(member, constant),
            "neq" => Expression.NotEqual(member, constant),
            "gt" => Expression.GreaterThan(member, constant),
            "gte" => Expression.GreaterThanOrEqual(member, constant),
            "lt" => Expression.LessThan(member, constant),
            "lte" => Expression.LessThanOrEqual(member, constant),
            _ => throw new ArgumentException($"Unsupported operator '{op}'.")
        };
    }

    private static object ConvertValue(Type type, string raw)
    {
        var underlying = Nullable.GetUnderlyingType(type) ?? type;
        if (underlying == typeof(string)) return raw;
        if (underlying == typeof(Guid)) return Guid.Parse(raw);
        if (underlying == typeof(bool)) return bool.Parse(raw);
        if (underlying == typeof(DateTime)) return DateTime.Parse(raw, CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal);
        return Convert.ChangeType(raw, underlying, CultureInfo.InvariantCulture);
    }

    private static IQueryable<T> ApplySort<T>(IQueryable<T> source, string sort)
    {
        var first = true;
        foreach (var raw in sort.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var parts = raw.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            var field = parts[0];
            var descending = parts.Length > 1 && parts[1].Equals("desc", StringComparison.OrdinalIgnoreCase);

            var prop = typeof(T).GetProperty(field,
                BindingFlags.Public | BindingFlags.Instance | BindingFlags.IgnoreCase);
            if (prop == null)
                throw new ArgumentException($"Unknown sort field '{field}' on {typeof(T).Name}.");

            var param = Expression.Parameter(typeof(T), "x");
            var body = Expression.Property(param, prop);
            var lambda = Expression.Lambda(body, param);

            var methodName = first
                ? (descending ? nameof(Queryable.OrderByDescending) : nameof(Queryable.OrderBy))
                : (descending ? nameof(Queryable.ThenByDescending) : nameof(Queryable.ThenBy));
            var method = typeof(Queryable).GetMethods()
                .First(m => m.Name == methodName && m.GetParameters().Length == 2)
                .MakeGenericMethod(typeof(T), prop.PropertyType);

            source = (IQueryable<T>)method.Invoke(null, new object[] { source, lambda })!;
            first = false;
        }
        return source;
    }
}
