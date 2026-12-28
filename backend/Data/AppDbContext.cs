using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using MiniERP.Models;
using MiniERP.Security;
using System.Runtime.CompilerServices;

namespace MiniERP.Data;

public sealed class AppDbContext(DbContextOptions<AppDbContext> options, IHttpContextAccessor context) : DbContext(options)
{
    internal Guid WorkspaceId { get; } = WorkspaceClaims.GetWorkspaceId(context.HttpContext?.User);
    private string ErpSchema => WorkspaceId == Guid.Empty ? "erp" : WorkspaceProvisioner.SchemaName(WorkspaceId);
    private string CustomersSchema => WorkspaceId == Guid.Empty ? "public" : ErpSchema;

    public DbSet<Customer> Customers => Set<Customer>();
    public DbSet<Product> Products => Set<Product>();
    public DbSet<Supplier> Suppliers => Set<Supplier>();
    public DbSet<InventoryDocument> Documents => Set<InventoryDocument>();
    public DbSet<InventoryDocumentLine> DocumentLines => Set<InventoryDocumentLine>();
    public DbSet<DocumentReturn> DocumentReturns => Set<DocumentReturn>();
    public DbSet<DocumentReturnLine> ReturnLines => Set<DocumentReturnLine>();
    public DbSet<StockMovement> StockMovements => Set<StockMovement>();
    public DbSet<StockCount> StockCounts => Set<StockCount>();
    public DbSet<Payment> Payments => Set<Payment>();
    public DbSet<AccountingPeriod> Periods => Set<AccountingPeriod>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        var customer = modelBuilder.Entity<Customer>();

        customer.ToTable("customers", CustomersSchema, table =>
            table.HasCheckConstraint("customers_name_not_blank", "btrim(name) <> ''"));

        customer.HasKey(value => value.Id).HasName("customers_pkey");

        customer.Property(value => value.Id)
            .HasColumnName("id")
            .HasColumnType("integer")
            .UseIdentityByDefaultColumn();

        customer.Property(value => value.Name)
            .HasColumnName("name")
            .HasColumnType("character varying(150)")
            .HasMaxLength(150)
            .IsRequired();

        customer.Property(value => value.Email)
            .HasColumnName("email")
            .HasColumnType("character varying(254)")
            .HasMaxLength(254)
            .IsRequired(false);

        customer.Property(value => value.Phone)
            .HasColumnName("phone")
            .HasColumnType("character varying(30)")
            .HasMaxLength(30)
            .IsRequired(false);

        var product = modelBuilder.Entity<Product>();
        product.ToTable("products", ErpSchema);
        product.Property(value => value.Sku).HasMaxLength(50);
        product.Property(value => value.Name).HasMaxLength(150);
        product.Property(value => value.SalePrice).HasPrecision(18, 4);
        product.Property(value => value.Stock).HasPrecision(18, 4);
        product.Property(value => value.Reserved).HasPrecision(18, 4);
        product.Property(value => value.AverageCost).HasPrecision(18, 4);
        product.Property(value => value.StockValue).HasPrecision(18, 4);
        product.Property(value => value.MinimumStock).HasPrecision(18, 4);

        var supplier = modelBuilder.Entity<Supplier>();
        supplier.ToTable("suppliers", ErpSchema);
        supplier.Property(value => value.Name).HasMaxLength(150);
        supplier.Property(value => value.Email).HasMaxLength(254);
        supplier.Property(value => value.Phone).HasMaxLength(30);

        var document = modelBuilder.Entity<InventoryDocument>();
        document.ToTable("documents", ErpSchema);
        document.Property(value => value.SellerSnapshot).HasColumnType("jsonb");
        document.Property(value => value.Net).HasPrecision(18, 4);
        document.Property(value => value.Vat).HasPrecision(18, 4);
        document.Property(value => value.Total).HasPrecision(18, 4);

        var line = modelBuilder.Entity<InventoryDocumentLine>();
        line.ToTable("document_lines", ErpSchema);
        line.HasKey(value => new { value.DocumentId, value.LineNumber });
        line.Property(value => value.LineNumber).ValueGeneratedNever();
        line.HasOne<InventoryDocument>().WithMany(value => value.Lines)
            .HasForeignKey(value => value.DocumentId).OnDelete(DeleteBehavior.Restrict);
        line.HasOne<Product>().WithMany().HasForeignKey(value => value.ProductId).OnDelete(DeleteBehavior.Restrict);
        line.HasIndex(value => new { value.DocumentId, value.ProductId }).IsUnique();
        line.HasIndex(value => value.ProductId);
        line.Property(value => value.Sku).HasMaxLength(50);
        line.Property(value => value.Name).HasMaxLength(150);
        line.Property(value => value.Quantity).HasPrecision(18, 4);
        line.Property(value => value.UnitPrice).HasPrecision(18, 4);
        line.Property(value => value.Amount).HasPrecision(18, 4);

        var movement = modelBuilder.Entity<StockMovement>();
        movement.ToTable("stock_movements", ErpSchema);
        movement.Property(value => value.Quantity).HasPrecision(18, 4);
        movement.Property(value => value.UnitCost).HasPrecision(18, 4);
        movement.Property(value => value.Value).HasPrecision(18, 4);

        var count = modelBuilder.Entity<StockCount>();
        count.ToTable("stock_counts", ErpSchema);
        count.Property(value => value.Sku).HasMaxLength(50);
        count.Property(value => value.Name).HasMaxLength(150);
        count.Property(value => value.Reason).HasMaxLength(300);
        count.Property(value => value.ExpectedStock).HasPrecision(18, 4);
        count.Property(value => value.CountedStock).HasPrecision(18, 4);
        count.Property(value => value.ExpectedStockValue).HasPrecision(18, 4);
        count.Property(value => value.ValueDelta).HasPrecision(18, 4);
        count.Property(value => value.UnitCost).HasPrecision(18, 4);
        count.HasIndex(value => value.RequestId).IsUnique();

        var payment = modelBuilder.Entity<Payment>();
        payment.ToTable("payments", ErpSchema);
        payment.Property(value => value.Amount).HasPrecision(18, 4);
        payment.HasOne<InventoryDocument>().WithMany().HasForeignKey(value => value.DocumentId).OnDelete(DeleteBehavior.Restrict);
        payment.HasIndex(value => value.RequestId).IsUnique();
        payment.HasIndex(value => value.DocumentId);

        modelBuilder.Entity<AccountingPeriod>().ToTable("periods", ErpSchema);
        var credit = modelBuilder.Entity<DocumentReturn>();
        credit.ToTable("document_returns", ErpSchema);
        credit.Property(value => value.Net).HasPrecision(18, 4);
        credit.Property(value => value.Vat).HasPrecision(18, 4);
        credit.Property(value => value.Total).HasPrecision(18, 4);
        credit.Property(value => value.Refund).HasPrecision(18, 4);
        var returnLine = modelBuilder.Entity<DocumentReturnLine>();
        returnLine.ToTable("return_lines", ErpSchema);
        returnLine.HasKey(value => new { value.ReturnId, value.ProductId });
        returnLine.HasOne<DocumentReturn>().WithMany(value => value.Lines).HasForeignKey(value => value.ReturnId);
        returnLine.Property(value => value.Quantity).HasPrecision(18, 4);
        returnLine.Property(value => value.Net).HasPrecision(18, 4);
        returnLine.Property(value => value.Vat).HasPrecision(18, 4);
        returnLine.Property(value => value.Cost).HasPrecision(18, 4);
    }

    internal IQueryable<T> Query<T>(FormattableString sql) => Database.SqlQuery<T>(InWorkspace(sql));

    internal Task<int> ExecuteAsync(FormattableString sql, CancellationToken ct) =>
        Database.ExecuteSqlInterpolatedAsync(InWorkspace(sql), ct);

    // Substitute only schema names from trusted SQL templates. Query values stay parameterized.
    private FormattableString InWorkspace(FormattableString sql) => WorkspaceId == Guid.Empty ? sql
        : FormattableStringFactory.Create(sql.Format.Replace("erp.", ErpSchema + ".", StringComparison.Ordinal),
            sql.GetArguments());
}

public sealed class WorkspaceModelCacheKey : IModelCacheKeyFactory
{
    public object Create(DbContext context, bool designTime) =>
        context is AppDbContext db ? (context.GetType(), db.WorkspaceId, designTime) : (context.GetType(), designTime);
}
