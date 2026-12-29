using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using MiniERP.Data;
using Npgsql;
using Microsoft.AspNetCore.Authorization;

namespace MiniERP.Controllers;

[ApiController]
[Route("health")]
[AllowAnonymous]
public class HealthController(AppDbContext db, AuthDbContext auth, ILogger<HealthController> logger) : ControllerBase
{
    [HttpGet]
    public IActionResult Get() => Ok(new { status = "ok" });

    [HttpGet("ready")]
    public async Task<IActionResult> Ready(CancellationToken cancellationToken)
    {
        try
        {
            await db.Customers.AsNoTracking().OrderBy(customer => customer.Id).Select(customer => customer.Id)
                .Take(1).ToArrayAsync(cancellationToken);
            await auth.Users.AsNoTracking().OrderBy(user => user.Id).Select(user => user.Id)
                .Take(1).ToArrayAsync(cancellationToken);
            await auth.BusinessProfiles.AsNoTracking().Select(business => business.Id)
                .Take(1).ToArrayAsync(cancellationToken);
            await db.Products.AsNoTracking().Select(product => new { product.Id, product.MinimumStock }).Take(1)
                .ToArrayAsync(cancellationToken);
            await db.Suppliers.AsNoTracking().Select(supplier => supplier.Id).Take(1).ToArrayAsync(cancellationToken);
            await db.Documents.AsNoTracking().Select(document => new { document.RequestId, document.SellerSnapshot }).Take(1)
                .ToArrayAsync(cancellationToken);
            await db.DocumentLines.AsNoTracking().Select(line => line.DocumentId).Take(1)
                .ToArrayAsync(cancellationToken);
            await db.DocumentReturns.AsNoTracking().Select(note => note.Id).Take(1)
                .ToArrayAsync(cancellationToken);
            await db.StockCounts.AsNoTracking().Select(count => count.Id).Take(1).ToArrayAsync(cancellationToken);
            await db.StockMovements.AsNoTracking().Select(movement => movement.StockCountId).Take(1).ToArrayAsync(cancellationToken);
            await auth.Database.SqlQuery<string>($"SELECT auth.gmail_mailbox({"healthcheck@gmail.com"}) AS \"Value\"")
                .SingleAsync(cancellationToken);
            await auth.Database.SqlQuery<long>($"SELECT id AS \"Value\" FROM auth.activity_events LIMIT 1")
                .ToArrayAsync(cancellationToken);
            return Ok(new { status = "ready" });
        }
        catch (Exception exception) when (exception is NpgsqlException or TimeoutException)
        {
            logger.LogWarning("Database readiness check failed ({FailureType}).", exception.GetType().Name);
            return StatusCode(StatusCodes.Status503ServiceUnavailable, new { status = "unavailable" });
        }
    }
}
