namespace MiniERP.Models;

public sealed class InventoryDocument
{
    public int Id { get; set; }
    public Guid? RequestId { get; set; }
    public string? RequestFingerprint { get; set; }
    public int DraftVersion { get; set; }
    public string Kind { get; set; } = string.Empty;
    public string Status { get; set; } = "draft";
    public int? CustomerId { get; set; }
    public int? SupplierId { get; set; }
    public string PartyName { get; set; } = string.Empty;
    public DateOnly Date { get; set; }
    public DateOnly DueDate { get; set; }
    public string Reference { get; set; } = string.Empty;
    public List<InventoryDocumentLine> Lines { get; set; } = [];
    public string? VatNumber { get; set; }
    public string? SellerSnapshot { get; set; }
    public decimal Net { get; set; }
    public decimal Vat { get; set; }
    public decimal Total { get; set; }
}

public sealed class InventoryDocumentLine
{
    public int DocumentId { get; set; }
    public int LineNumber { get; set; }
    public int ProductId { get; set; }
    public string Sku { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public decimal Quantity { get; set; }
    public int VatRate { get; set; }
    public decimal UnitPrice { get; set; }
    public decimal Amount { get; set; }
}

public sealed class StockMovement
{
    public int Id { get; set; }
    public int ProductId { get; set; }
    public int? DocumentId { get; set; }
    public int? ReturnId { get; set; }
    public int? StockCountId { get; set; }
    public DateOnly Date { get; set; }
    public decimal Quantity { get; set; }
    public decimal UnitCost { get; set; }
    public decimal Value { get; set; }
}

public sealed class AccountingPeriod
{
    public int Id { get; set; }
    public DateOnly Start { get; set; }
    public DateOnly End { get; set; }
    public bool Closed { get; set; }
}
