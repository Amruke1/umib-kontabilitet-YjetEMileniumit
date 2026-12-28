namespace MiniERP.Models;

public sealed class Product
{
    public int Id { get; set; }
    public string Sku { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public decimal SalePrice { get; set; }
    public decimal Stock { get; set; }
    public decimal Reserved { get; set; }
    public decimal AverageCost { get; set; }
    public decimal StockValue { get; set; }
    public decimal MinimumStock { get; set; }
    public bool Active { get; set; } = true;
}
