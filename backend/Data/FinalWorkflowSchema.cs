namespace MiniERP.Data;

internal static class FinalWorkflowSchema
{
    internal static string Sql
    {
        get
        {
            using var stream = typeof(FinalWorkflowSchema).Assembly.GetManifestResourceStream("MiniERP.FinalWorkflow.sql")
                ?? throw new InvalidOperationException("Missing final workflow schema.");
            using var reader = new StreamReader(stream);
            return reader.ReadToEnd();
        }
    }
}
