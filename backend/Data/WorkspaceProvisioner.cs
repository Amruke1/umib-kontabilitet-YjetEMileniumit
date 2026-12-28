using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace MiniERP.Data;

public sealed class WorkspaceProvisioner(AuthDbContext auth)
{
    internal static string SchemaName(Guid workspaceId) => $"workspace_{workspaceId:N}";

    public async Task CreateAsync(Guid workspaceId, CancellationToken ct)
    {
        var transaction = auth.Database.CurrentTransaction;
        if (workspaceId == Guid.Empty || transaction is null)
            throw new InvalidOperationException("Workspace setup requires a new workspace and an active transaction.");

        var schema = SchemaName(workspaceId);
        await using var command = auth.Database.GetDbConnection().CreateCommand();
        command.Transaction = transaction.GetDbTransaction();
        // PostgreSQL identifiers cannot be parameters. The schema is derived only from a server-generated GUID.
        command.CommandText = $"CREATE SCHEMA {schema}";
        await command.ExecuteNonQueryAsync(ct);
        foreach (var script in new[] { "customers.sql", "erp.sql", "erp-stock-workflow.sql", "erp-document-lines.sql" })
        {
            var sql = await File.ReadAllTextAsync(Path.Combine(AppContext.BaseDirectory, "Database", script), ct);
            // These scripts run inside the same transaction as account creation.
            command.CommandText = sql.ReplaceLineEndings("\n").Replace("\nBEGIN;\n", "\n", StringComparison.Ordinal)
                .Replace("\nCOMMIT;", "\n", StringComparison.Ordinal)
                .Replace("CREATE SCHEMA erp;", "", StringComparison.Ordinal)
                .Replace("erp.", schema + ".", StringComparison.Ordinal)
                .Replace("public.", schema + ".", StringComparison.Ordinal);
            await command.ExecuteNonQueryAsync(ct);
        }
        command.CommandText = FinalWorkflowSchema.Sql.Replace("erp.", schema + ".", StringComparison.Ordinal);
        await command.ExecuteNonQueryAsync(ct);
        command.CommandText = StockCountSchema.Sql.Replace("erp.", schema + ".", StringComparison.Ordinal);
        await command.ExecuteNonQueryAsync(ct);
    }
}
