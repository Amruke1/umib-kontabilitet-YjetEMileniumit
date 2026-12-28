using System.Data;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using MiniERP.Data;
using MiniERP.Models;
using MiniERP.Security;
using Npgsql;
using static MiniERP.Services.InventoryAccess;

namespace MiniERP.Services;

public sealed class InventoryWorkflow(AppDbContext db, AuthDbContext auth)
{
    public const int PageSize = 50;
    private const decimal MaxMoney = 99_999_999_999_999.99m;
    private const decimal MaxUnitPrice = 9_999_999_999.9999m;
    private const decimal MaxLineQuantity = 1_000_000m;

    public async Task<IReadOnlyList<InventoryDocumentView>> List(
        string kind, int? beforeId, string role, CancellationToken ct)
    {
        ValidateKind(kind);
        if (!CanRead(role, kind)) throw Forbidden();
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, ct);
        var query = db.Documents.AsNoTracking().Include(document => document.Lines).Where(document => document.Kind == kind);
        if (beforeId is not null) query = query.Where(document => document.Id < beforeId);
        var documents = await query.OrderByDescending(document => document.Id).Take(PageSize).ToListAsync(ct);
        var postedIds = documents.Where(document => CanSeePaymentTotal(document, role)).Select(document => document.Id).ToArray();
        var paid = await DocumentSettlement.Load(db, postedIds, ct);
        return documents.Select(document => View(document, role, ReadLines(document),
            CanSeePaymentTotal(document, role) ? paid.GetValueOrDefault(document.Id) : null)).ToArray();
    }

    public async Task<InventoryDocumentView> Get(int id, string role, CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, ct);
        var document = await VisibleDocuments(role).AsNoTracking().Include(document => document.Lines).SingleOrDefaultAsync(item => item.Id == id, ct);
        if (document is null) throw Missing();
        return View(document, role, ReadLines(document), await Paid(document, role, ct));
    }

    private static NewInventoryLine[] Validate(NewInventoryDocument input, string role)
    {
        ValidateKind(input.Kind);
        if (!CanCreate(role, input.Kind)) throw Forbidden();
        if (input.RequestId == Guid.Empty || input.PartyId < 1 || input.Date == DateOnly.MinValue ||
            input.DueDate == DateOnly.MinValue || input.DueDate < input.Date)
            throw Invalid("Kontrolloni datat dhe zgjidhni klientin ose furnitorin.");
        if (input.Lines.Count is < 1 or > 40 || input.Lines.Any(line => line is null))
            throw Invalid("Dokumenti duhet të ketë nga 1 deri në 40 rreshta.");

        var lines = input.Lines.OfType<NewInventoryLine>().ToArray();
        if (lines.Select(line => line.ProductId).Distinct().Count() != lines.Length)
            throw Invalid("Secili produkt duhet të figurojë vetëm një herë në dokument.");
        foreach (var line in lines)
        {
            if (line.VatRate is not (0 or 8 or 18)) throw Invalid("Norma e TVSH-së nuk lejohet.");
            if (line.ProductId < 1 || line.Quantity is <= 0 or > MaxLineQuantity || Round4(line.Quantity) != line.Quantity)
                throw Invalid("Sasia duhet të jetë pozitive, me deri në katër shifra dhjetore.");
        }
        return lines;
    }

    public async Task<InventoryDocumentResult> Create(NewInventoryDocument input, string role, CancellationToken ct)
    {
        var lines = Validate(input, role);
        var fingerprint = Fingerprint(input, lines);
        try
        {
            await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
            var existing = await db.Documents.AsNoTracking().Include(document => document.Lines)
                .SingleOrDefaultAsync(document => document.RequestId == input.RequestId, ct);
            if (existing is not null)
            {
                if (existing.RequestFingerprint is { } original ? original != fingerprint : !MatchesLegacy(existing, input, lines))
                    throw Conflict("Ky identifikues është përdorur me të dhëna të tjera. Rifreskoni dokumentet para se të krijoni një dokument të ri.");
                return new InventoryDocumentResult(View(existing, role, ReadLines(existing), await Paid(existing, role, ct)), false);
            }
            var created = new InventoryDocument
            {
                RequestId = input.RequestId,
                RequestFingerprint = fingerprint,
                Kind = input.Kind
            };
            await Populate(created, input, lines, ct);
            db.Documents.Add(created);
            await db.SaveChangesAsync(ct);
            await transaction.CommitAsync(ct);
            return new InventoryDocumentResult(View(created, role, ReadLines(created)), true);
        }
        catch (Exception ex) when (IsConcurrentWrite(ex))
        {
            throw Conflict("Kërkesa tjetër po ruhet njëkohësisht. Provoni përsëri.");
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.ForeignKeyViolation })
        {
            throw Conflict("Klienti ose furnitori ndryshoi. Rifreskoni listën dhe provoni përsëri.");
        }
    }

    public async Task<InventoryDocumentView> Edit(int id, NewInventoryDocument input, string role, CancellationToken ct)
    {
        var lines = Validate(input, role);
        try
        {
            await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
            var document = await VisibleDocuments(role).Include(d => d.Lines).SingleOrDefaultAsync(d => d.Id == id, ct) ?? throw Missing();
            if (document.Kind != input.Kind || !CanCreate(role, document.Kind)) throw Forbidden();
            if (document.Status != Draft || document.DraftVersion != input.DraftVersion)
                throw Conflict("Drafti është ndryshuar ose nuk është më draft. Rifreskoni listën.");
            // Capture legacy request identity before editing it.
            document.RequestFingerprint ??= Fingerprint(new NewInventoryDocument
            {
                Kind = document.Kind, PartyId = (document.CustomerId ?? document.SupplierId)!.Value,
                Date = document.Date, DueDate = document.DueDate, Reference = document.Reference
            }, ReadLines(document).Select(l => new NewInventoryLine(l.ProductId, l.Quantity,
                document.Kind == Purchase ? l.UnitPrice : null, l.VatRate ?? 0)).ToArray());
            db.DocumentLines.RemoveRange(document.Lines);
            await db.SaveChangesAsync(ct);
            document.Lines.Clear();
            await Populate(document, input, lines, ct);
            document.DraftVersion++;
            await db.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);
            return View(document, role, ReadLines(document));
        }
        catch (Exception ex) when (IsConcurrentWrite(ex))
        { throw Conflict("Drafti ndryshoi njëkohësisht. Rifreskoni dhe provoni përsëri."); }
    }

    private async Task Populate(InventoryDocument document, NewInventoryDocument input, NewInventoryLine[] lines, CancellationToken ct)
    {
        var party = await PartyName(input.Kind, input.PartyId, ct);
        var ids = lines.Select(line => line.ProductId).ToArray();
        var products = await db.Products.AsNoTracking().Where(p => ids.Contains(p.Id) && p.Active).ToDictionaryAsync(p => p.Id, ct);
        if (products.Count != lines.Length) throw Invalid("Zgjidhni produkte aktive nga katalogu.");
        var snapshots = lines.Select(line => Snapshot(line, products[line.ProductId], input.Kind)).ToArray();
        var vatNumber = await VatNumber(ct);
        if (vatNumber is null && lines.Any(l => l.VatRate != 0))
            throw Invalid("Plotësoni numrin e TVSH-së në profilin e biznesit.");
        if (vatNumber is not null && input.Kind == Sale && lines.Any(l => l.VatRate == 0))
            throw Invalid("Për shitjet e tatueshme zgjidhni normën 8% ose 18%.");
        var net = snapshots.Sum(line => line.Amount!.Value);
        var vat = snapshots.Sum(line => line.VatAmount!.Value);
        if (net + vat > MaxMoney) throw Invalid("Shuma e dokumentit tejkalon kufirin e lejuar.");
        document.CustomerId = input.Kind == Sale ? input.PartyId : null;
        document.SupplierId = input.Kind == Purchase ? input.PartyId : null;
        document.PartyName = party;
        document.Date = input.Date;
        document.DueDate = input.DueDate;
        document.Reference = input.Reference.Trim();
        document.VatNumber = vatNumber;
        document.Net = net;
        document.Vat = vat;
        document.Total = net + vat;
        document.Lines = snapshots.Select((line, index) => new InventoryDocumentLine
        {
            DocumentId = document.Id, LineNumber = index + 1, ProductId = line.ProductId,
            Sku = line.Sku, Name = line.Name, Quantity = line.Quantity, UnitPrice = line.UnitPrice!.Value,
            VatRate = line.VatRate!.Value, Amount = line.Amount!.Value
        }).ToList();
        if (document.Id != 0) db.DocumentLines.AddRange(document.Lines);
    }

    private static string Fingerprint(NewInventoryDocument input, NewInventoryLine[] lines) =>
        Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(new
        {
            input.Kind, input.PartyId, input.Date, input.DueDate, Reference = input.Reference.Trim(),
            Lines = lines.Select(l => new { l.ProductId, Quantity = l.Quantity.ToString("G29", System.Globalization.CultureInfo.InvariantCulture),
                Price = input.Kind == Purchase ? l.UnitPrice?.ToString("G29", System.Globalization.CultureInfo.InvariantCulture) : null, l.VatRate })
        })));

    private static bool MatchesLegacy(InventoryDocument existing, NewInventoryDocument input, NewInventoryLine[] lines) =>
        existing.Kind == input.Kind && (existing.CustomerId ?? existing.SupplierId) == input.PartyId &&
        existing.Date == input.Date && existing.DueDate == input.DueDate && existing.Reference == input.Reference.Trim() &&
        existing.Lines.Count == lines.Length && existing.Lines.OrderBy(l => l.LineNumber).Zip(lines).All(pair =>
            pair.First.ProductId == pair.Second.ProductId && pair.First.Quantity == pair.Second.Quantity &&
            pair.First.VatRate == pair.Second.VatRate && (existing.Kind == Sale || pair.First.UnitPrice == pair.Second.UnitPrice));

    public async Task<InventoryDocumentView> Change(int id, string action, string role, string actor, CancellationToken ct)
    {
        var next = action switch
        {
            Reserve => Reserved,
            Confirm => Ready,
            Post => Posted,
            Cancel => Cancelled,
            _ => throw Invalid("Veprimi nuk njihet.")
        };

        try
        {
            await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
            await db.ExecuteAsync($"LOCK TABLE erp.periods IN SHARE MODE", ct);
            var document = await VisibleDocuments(role).Include(item => item.Lines).SingleOrDefaultAsync(item => item.Id == id, ct);
            if (document is null) throw Missing();
            if (!CanAct(role, document.Kind, action)) throw Forbidden();
            var lines = ReadLines(document);
            if (document.Status == next) return View(document, role, lines, await Paid(document, role, ct));
            if (!CanTransition(document.Kind, document.Status, action))
                throw Conflict("Dokumenti nuk është në statusin e duhur për këtë veprim.");

            if (action == Post)
            {
                // Serialize with business profile updates so the issued snapshot and VAT agree.
                await db.Database.ExecuteSqlRawAsync(AccountLock.Sql, ct);
                var profile = await auth.BusinessProfiles.AsNoTracking()
                    .SingleOrDefaultAsync(p => p.WorkspaceId == db.WorkspaceId, ct);
                if (document.VatNumber != profile?.VatNumber)
                    throw Conflict("Statusi i TVSH-së ka ndryshuar. Rishikoni dokumentin.");
                if (lines.Sum(l => l.Amount) != document.Net || lines.Sum(l => l.VatAmount) != document.Vat ||
                    document.Total != document.Net + document.Vat)
                    throw Conflict("Totali ose TVSH-ja nuk përputhen me rreshtat.");
                if (document.Kind == Sale && profile is not null)
                    document.SellerSnapshot = InvoiceSeller.FromProfile(profile).Serialize();
            }
            if (action == Post && await db.Periods.AsNoTracking()
                    .AnyAsync(period => period.Closed && period.Start <= document.Date && period.End >= document.Date, ct))
                throw Conflict("Periudha e dokumentit është e mbyllur.");

            var keepsReservation = document.Kind == Sale && (document.Status is Reserved or Ready);
            if (action == Reserve || action == Post || (action == Cancel && keepsReservation))
            {
                var ids = lines.Select(line => line.ProductId).ToArray();
                if (action == Post)
                    await PostingChronology.RequireStockDate(db, ids, document.Date, ct);
                var products = await db.Products.Where(product => ids.Contains(product.Id))
                    .ToDictionaryAsync(product => product.Id, ct);
                if (products.Count != lines.Count)
                    throw Conflict("Një produkt i dokumentit mungon në katalog.");

                decimal cost = 0;
                foreach (var line in lines)
                {
                    var product = products[line.ProductId];
                    if (action == Reserve) HoldStock(line, product);
                    if (action == Cancel) ReleaseStock(line, product);
                    if (action == Post)
                    {
                        var movement = MoveStock(line, product, document);
                        db.StockMovements.Add(movement);
                        cost += Math.Abs(movement.Value);
                    }
                }

                if (action == Post)
                    await CreateJournal(document, cost, actor, ct);
            }

            document.Status = next;
            await db.SaveChangesAsync(ct);
            await transaction.CommitAsync(ct);
            return View(document, role, lines, await Paid(document, role, ct));
        }
        catch (Exception ex) when (IsConcurrentWrite(ex))
        {
            throw Conflict("Stoku ose dokumenti ndryshoi njëkohësisht. Rifreskoni listën dhe provoni përsëri.");
        }
    }

    public async Task<IReadOnlyList<StockMovementView>> History(
        int? productId, int? beforeId, string role, CancellationToken ct)
    {
        var showValue = role is AppRoles.Administrator or AppRoles.Accountant;
        var query = db.StockMovements.AsNoTracking();
        if (productId is not null) query = query.Where(movement => movement.ProductId == productId);
        if (beforeId is not null) query = query.Where(movement => movement.Id < beforeId);
        return await (from movement in query
                      join product in db.Products.AsNoTracking() on movement.ProductId equals product.Id
                      orderby movement.Id descending
                      select new StockMovementView(movement.Id, movement.ProductId, product.Sku, product.Name,
                          movement.DocumentId, movement.Date, movement.Quantity,
                          showValue ? movement.UnitCost : null, showValue ? movement.Value : null, movement.ReturnId, movement.StockCountId))
            .Take(PageSize).ToListAsync(ct);
    }

    private IQueryable<InventoryDocument> VisibleDocuments(string role) => role == AppRoles.Salesperson
        ? db.Documents.Where(document => document.Kind == Sale)
        : db.Documents;

    private async Task<string> PartyName(string kind, int partyId, CancellationToken ct)
    {
        var name = kind == Purchase
            ? await db.Suppliers.Where(supplier => supplier.Id == partyId && supplier.Active)
                .Select(supplier => supplier.Name).SingleOrDefaultAsync(ct)
            : await db.Customers.Where(customer => customer.Id == partyId)
                .Select(customer => customer.Name).SingleOrDefaultAsync(ct);
        return name ?? throw Invalid("Zgjidhni një klient ose furnitor të vlefshëm.");
    }

    private static InventoryLine Snapshot(NewInventoryLine line, Product product, string kind)
    {
        var price = kind == Purchase ? line.UnitPrice ?? 0 : product.SalePrice;
        if (price is <= 0 or > MaxUnitPrice || Round4(price) != price)
            throw Invalid("Çmimi i njësisë duhet të jetë pozitiv, me deri në katër shifra dhjetore.");
        var amount = RoundMoney(line.Quantity * price);
        if (amount < 0.01m || amount > MaxMoney)
            throw Invalid("Shuma e secilit rresht duhet të jetë të paktën 0,01 EUR dhe brenda kufirit të lejuar.");

        return new InventoryLine(product.Id, product.Sku, product.Name, line.Quantity, price, amount, line.VatRate, Tax(amount, line.VatRate));
    }

    private static void HoldStock(InventoryLine line, Product product)
    {
        if (!product.Active) throw Conflict($"Produkti {line.Sku} është joaktiv.");
        if (product.Stock - product.Reserved < line.Quantity)
            throw Conflict($"Stoku i disponueshëm nuk mjafton për {line.Sku}.");
        product.Reserved += line.Quantity;
    }

    private static void ReleaseStock(InventoryLine line, Product product)
    {
        if (product.Reserved < line.Quantity)
            throw Conflict($"Rezervimi i {line.Sku} nuk përputhet me stokun.");
        product.Reserved -= line.Quantity;
    }

    private static StockMovement MoveStock(InventoryLine line, Product product, InventoryDocument document)
    {
        var isPurchase = document.Kind == Purchase;
        decimal value;
        if (isPurchase)
        {
            value = line.Amount ?? throw Conflict("Dokumenti nuk ka vlerë të ruajtur.");
            product.Stock += line.Quantity;
            product.StockValue += value;
            if (product.Stock > MaxMoney || product.StockValue > MaxMoney)
                throw Conflict("Sasia ose vlera e stokut tejkalon kufirin e lejuar.");
        }
        else
        {
            if (product.Stock < line.Quantity || product.Reserved < line.Quantity)
                throw Conflict($"Rezervimi i {line.Sku} nuk përputhet me stokun.");
            value = product.Stock == line.Quantity
                ? product.StockValue
                : RoundMoney(product.StockValue * (line.Quantity / product.Stock));
            ReleaseStock(line, product);
            product.Stock -= line.Quantity;
            product.StockValue -= value;
        }

        product.AverageCost = product.Stock == 0 ? 0 : Round4(product.StockValue / product.Stock);
        return new StockMovement
        {
            ProductId = product.Id,
            DocumentId = document.Id,
            Date = document.Date,
            Quantity = isPurchase ? line.Quantity : -line.Quantity,
            UnitCost = Round4(value / line.Quantity),
            Value = isPurchase ? value : -value
        };
    }

    private async Task CreateJournal(InventoryDocument document, decimal cost, string actor, CancellationToken ct)
    {
        var isPurchase = document.Kind == Purchase;
        var description = $"{(isPurchase ? "Blerje" : "Shitje")} #{document.Id} · {document.Reference}";
        var source = $"document:{document.Id}";
        var entry = new List<(string Code, decimal Debit, decimal Credit)>
        {
            (isPurchase ? "1200" : "1100", isPurchase ? document.Net : document.Total, 0),
            (isPurchase ? "2000" : "4000", 0, isPurchase ? document.Total : document.Net)
        };
        if (document.Vat > 0)
        {
            if (isPurchase) entry.Add(("1300", document.Vat, 0));
            else entry.Add(("2100", 0, document.Vat));
        }
        if (!isPurchase && cost > 0)
        {
            entry.Add(("5000", cost, 0));
            entry.Add(("1200", 0, cost));
        }
        if (cost > MaxMoney) throw Conflict("Kostoja e dokumentit tejkalon kufirin e lejuar.");

        await db.ExecuteAsync($"""
            INSERT INTO erp.journals ("Date", "Description", "Source", "CreatedBy", "CreatedAt")
            VALUES ({document.Date}, {description}, {source}, {actor}, {DateTime.UtcNow})
            """, ct);
        var codes = entry.Select(line => line.Code).ToArray();
        var debits = entry.Select(line => line.Debit).ToArray();
        var credits = entry.Select(line => line.Credit).ToArray();
        var inserted = await db.ExecuteAsync($"""
            INSERT INTO erp.journal_lines ("JournalEntryId", "AccountId", "Debit", "Credit")
            SELECT journal."Id", account."Id", line.debit, line.credit
            FROM erp.journals AS journal
            CROSS JOIN unnest({codes}::text[], {debits}::numeric[], {credits}::numeric[]) AS line(code, debit, credit)
            JOIN erp.accounts AS account ON account."Code" = line.code AND account."Active"
            WHERE journal."Source" = {source}
            """, ct);
        if (inserted != entry.Count) throw Conflict("Mungojnë llogaritë kontabël aktive për postimin.");
    }

    private static List<InventoryLine> ReadLines(InventoryDocument document) =>
        document.Lines.OrderBy(line => line.LineNumber)
            .Select(line => new InventoryLine(line.ProductId, line.Sku, line.Name,
                line.Quantity, line.UnitPrice, line.Amount, line.VatRate, Tax(line.Amount, line.VatRate))).ToList();

    private static bool CanSeePaymentTotal(InventoryDocument document, string role) =>
        role != AppRoles.Warehouse && document.Status == Posted;

    private async Task<DocumentSettlement?> Paid(InventoryDocument document, string role, CancellationToken ct)
    {
        if (!CanSeePaymentTotal(document, role)) return null;
        return await DocumentSettlement.For(db, document.Id, ct);
    }

    private static InventoryDocumentView View(InventoryDocument document, string role, IReadOnlyList<InventoryLine> lines,
        DocumentSettlement? paid = null)
    {
        var warehouse = role == AppRoles.Warehouse;
        var actions = new[] { Reserve, Confirm, Post, Cancel }
            .Where(action => CanAct(role, document.Kind, action) && CanTransition(document.Kind, document.Status, action))
            .ToArray();
        return new InventoryDocumentView(document.Id, document.Kind, document.Status, document.Date, document.DueDate,
            document.Reference, warehouse ? lines.Select(line => line with { UnitPrice = null, Amount = null, VatRate = null, VatAmount = null }).ToArray() : lines,
            actions, warehouse ? null : document.PartyName, warehouse ? null : document.Total,
            warehouse ? null : document.Net, warehouse ? null : document.Vat, warehouse ? null : document.VatNumber,
            warehouse ? null : InvoiceSeller.Deserialize(document.SellerSnapshot),
            warehouse ? null : paid?.Paid, warehouse || paid is null ? null : document.Total - paid.Credited - paid.Paid,
            warehouse ? null : document.CustomerId ?? document.SupplierId, document.DraftVersion,
            warehouse ? null : paid?.Credited, warehouse ? null : paid?.Refunded);
    }

    private static bool IsConcurrentWrite(Exception error)
    {
        var databaseError = error.GetBaseException() as PostgresException;
        return databaseError is { SqlState: PostgresErrorCodes.SerializationFailure or PostgresErrorCodes.DeadlockDetected } ||
            databaseError is { SqlState: PostgresErrorCodes.UniqueViolation, ConstraintName: "documents_request_id_key" };
    }

    private static void ValidateKind(string kind)
    {
        if (kind is not (Purchase or Sale)) throw Invalid("Zgjidhni blerje ose porosi.");
    }

    private Task<string?> VatNumber(CancellationToken ct) =>
        auth.BusinessProfiles.AsNoTracking().Where(p => p.WorkspaceId == db.WorkspaceId)
            .Select(p => p.VatNumber).SingleOrDefaultAsync(ct);

    private static decimal Tax(decimal net, int rate) => RoundMoney(net * rate / 100m);

    private static decimal RoundMoney(decimal amount) => decimal.Round(amount, 2, MidpointRounding.AwayFromZero);
    private static decimal Round4(decimal quantity) => decimal.Round(quantity, 4, MidpointRounding.AwayFromZero);
    private static InventoryException Invalid(string detail) => new(StatusCodes.Status400BadRequest, detail);
    private static InventoryException Forbidden() => new(StatusCodes.Status403Forbidden, "Nuk keni leje për këtë veprim.");
    private static InventoryException Missing() => new(StatusCodes.Status404NotFound, "Dokumenti nuk u gjet.");
    private static InventoryException Conflict(string detail) => new(StatusCodes.Status409Conflict, detail);
}
