namespace MiniERP.Models;

public sealed class Payment
{
    public int Id { get; set; }
    public int DocumentId { get; set; }
    public DateOnly Date { get; set; }
    public decimal Amount { get; set; }
    public string Method { get; set; } = string.Empty;
    public string Reference { get; set; } = string.Empty;
    public Guid RequestId { get; set; }
    public bool Reversed { get; set; }
}
