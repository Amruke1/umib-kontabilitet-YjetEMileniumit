namespace MiniERP.Data;

internal static class StockCountSchema
{
    internal static string Sql
    {
        get
        {
            using var stream = typeof(StockCountSchema).Assembly.GetManifestResourceStream("MiniERP.StockCounts.sql")
                ?? throw new InvalidOperationException("Missing stock count schema.");
            using var reader = new StreamReader(stream);
            return reader.ReadToEnd();
        }
    }
}
