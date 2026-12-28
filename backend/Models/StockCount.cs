namespace MiniERP.Models;

public sealed class StockCount
{
    public int Id { get; set; }
    public Guid RequestId { get; set; }
    public int ProductId { get; set; }
    public string Sku { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public DateOnly Date { get; set; }
    public decimal ExpectedStock { get; set; }
    public decimal CountedStock { get; set; }
    public decimal ExpectedStockValue { get; set; }
    public int? ExpectedMovementId { get; set; }
    public string Reason { get; set; } = string.Empty;
    public string Status { get; set; } = "draft";
    public string CreatedBy { get; set; } = string.Empty;
    public DateTime CreatedAt { get; set; }
    public string? FinalizedBy { get; set; }
    public DateTime? FinalizedAt { get; set; }
    public decimal? ValueDelta { get; set; }
    public decimal? UnitCost { get; set; }
}
