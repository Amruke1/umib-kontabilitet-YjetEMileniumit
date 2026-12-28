using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;
using MiniERP.Models;
using MiniERP.Security;

namespace MiniERP.Services;

public sealed class NewInventoryDocument
{
    public int DraftVersion { get; init; }
    [Required]
    public string Kind { get; init; } = string.Empty;
    public Guid RequestId { get; init; }
    public int PartyId { get; init; }
    public DateOnly Date { get; init; }
    public DateOnly DueDate { get; init; }
    [Required(ErrorMessage = "Shkruani referencën."), StringLength(100)]
    public string Reference { get; init; } = string.Empty;
    [Required, MinLength(1), MaxLength(40)]
    public List<NewInventoryLine?> Lines { get; init; } = [];
}

public sealed record NewInventoryLine(int ProductId, decimal Quantity, decimal? UnitPrice, int VatRate = 0);

public sealed record InventoryLine(int ProductId, string Sku, string Name, decimal Quantity,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] decimal? UnitPrice,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] decimal? Amount,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] int? VatRate = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] decimal? VatAmount = null);

public sealed record InventoryDocumentView(int Id, string Kind, string Status, DateOnly Date, DateOnly DueDate,
    string Reference, IReadOnlyList<InventoryLine> Lines, string[] Actions,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? PartyName,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] decimal? Total,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] decimal? Net = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] decimal? Vat = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? VatNumber = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] InvoiceSeller? Seller = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] decimal? Paid = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] decimal? Balance = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] int? PartyId = null,
    int DraftVersion = 0,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] decimal? Credited = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] decimal? Refunded = null);

public sealed record InventoryDocumentResult(InventoryDocumentView Document, bool Created);

public sealed record StockMovementView(int Id, int ProductId, string Sku, string Name, int? DocumentId,
    DateOnly Date, decimal Quantity,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] decimal? UnitCost,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] decimal? Value,
    int? ReturnId = null, int? StockCountId = null);

public sealed class InventoryException(int status, string message) : Exception(message)
{
    public int Status { get; } = status;
}

internal static class InventoryAccess
{
    public const string Purchase = "purchase";
    public const string Sale = "sale";

    public const string Draft = "draft";
    public const string Reserved = "reserved";
    public const string Ready = "ready";
    public const string Posted = "posted";
    public const string Cancelled = "cancelled";

    public const string Reserve = "reserve";
    public const string Confirm = "confirm";
    public const string Post = "post";
    public const string Cancel = "cancel";

    public static bool CanRead(string role, string kind) => kind == Sale || role != AppRoles.Salesperson;

    public static bool CanCreate(string role, string kind) => role == AppRoles.Administrator ||
        (kind == Purchase ? role == AppRoles.Accountant : role == AppRoles.Salesperson);

    public static bool CanAct(string role, string kind, string action) => action switch
    {
        Reserve => kind == Sale && CanCreate(role, Sale),
        Confirm => role is AppRoles.Administrator or AppRoles.Warehouse,
        Post => role is AppRoles.Administrator or AppRoles.Accountant,
        Cancel => CanCreate(role, kind),
        _ => false
    };

    public static bool CanTransition(string kind, string status, string action) => action switch
    {
        Reserve => kind == Sale && status == Draft,
        Confirm => status == (kind == Purchase ? Draft : Reserved),
        Post => status == Ready,
        Cancel => status is Draft or Reserved or Ready,
        _ => false
    };
}
