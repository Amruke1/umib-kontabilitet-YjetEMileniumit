namespace MiniERP.Models;

public sealed class DocumentReturn
{
    public int Id { get; set; }
    public int DocumentId { get; set; }
    public Guid RequestId { get; set; }
    public string Fingerprint { get; set; } = "";
    public DateOnly Date { get; set; }
    public string Reference { get; set; } = "";
    public decimal Net { get; set; }
    public decimal Vat { get; set; }
    public decimal Total { get; set; }
    public decimal Refund { get; set; }
    public string? RefundMethod { get; set; }
    public List<DocumentReturnLine> Lines { get; set; } = [];
}

public sealed class DocumentReturnLine
{
    public int ReturnId { get; set; }
    public int ProductId { get; set; }
    public decimal Quantity { get; set; }
    public decimal Net { get; set; }
    public decimal Vat { get; set; }
    public int VatRate { get; set; }
    public decimal Cost { get; set; }
}
