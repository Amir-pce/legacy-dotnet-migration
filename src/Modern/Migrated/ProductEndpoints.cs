using Microsoft.Data.SqlClient;

namespace Modern.Migrated;

/// <summary>
/// The endpoints that have been moved across. They read the same tables the legacy
/// application reads — the database is deliberately not part of this migration.
///
/// The shapes have to match the old responses byte for byte. A caller must not be able
/// to tell whether a route has moved yet, which is what allows them to move one at a
/// time instead of all at once.
/// </summary>
public static class ProductEndpoints
{
    public static IEndpointRouteBuilder MapMigratedProducts(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/products", ListAsync);
        app.MapGet("/api/products/{id:int}", GetAsync);
        return app;
    }

    private static async Task<IResult> ListAsync(
        string? category, IConfiguration config, CancellationToken ct)
    {
        const string sql = """
            SELECT p.Id, p.Sku, p.Name, p.Price, p.InStock, c.Name AS Category
            FROM dbo.Products p
            JOIN dbo.Categories c ON c.Id = p.CategoryId
            WHERE (@category IS NULL OR c.Name = @category)
            ORDER BY p.Sku
            """;

        var rows = await QueryAsync(config, sql, ct, ("@category", (object?)category ?? DBNull.Value));
        return Results.Ok(rows);
    }

    private static async Task<IResult> GetAsync(
        int id, IConfiguration config, CancellationToken ct)
    {
        const string sql = """
            SELECT p.Id, p.Sku, p.Name, p.Price, p.InStock, c.Name AS Category
            FROM dbo.Products p
            JOIN dbo.Categories c ON c.Id = p.CategoryId
            WHERE p.Id = @id
            """;

        var rows = await QueryAsync(config, sql, ct, ("@id", id));

        // Web API's NotFound() returns 404 with an empty body. Matching that matters:
        // a client that treats an empty 404 as "no such product" must keep working.
        return rows.Count == 0 ? Results.NotFound() : Results.Ok(rows[0]);
    }

    private static async Task<List<Dictionary<string, object?>>> QueryAsync(
        IConfiguration config,
        string sql,
        CancellationToken ct,
        params (string Name, object Value)[] parameters)
    {
        var rows = new List<Dictionary<string, object?>>();

        await using var connection = new SqlConnection(config.GetConnectionString("Shop"));
        await using var command = new SqlCommand(sql, connection);

        foreach (var (name, value) in parameters)
        {
            command.Parameters.AddWithValue(name, value);
        }

        await connection.OpenAsync(ct);
        await using var reader = await command.ExecuteReaderAsync(ct);

        while (await reader.ReadAsync(ct))
        {
            var row = new Dictionary<string, object?>();

            for (var i = 0; i < reader.FieldCount; i++)
            {
                // The legacy JSON formatter camel-cases property names. These come from
                // SQL column names, so they are camel-cased here to match.
                var column = reader.GetName(i);
                var key = char.ToLowerInvariant(column[0]) + column[1..];
                row[key] = await reader.IsDBNullAsync(i, ct) ? null : reader.GetValue(i);
            }

            rows.Add(row);
        }

        return rows;
    }
}
