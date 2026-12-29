using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using MiniERP.Data;
using MiniERP.Security;
using MiniERP.Services;

namespace MiniERP.Controllers;

[ApiController]
[Route("api/activity")]
[Authorize(Policy = AccessPolicies.Administration)]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class ActivityController(AuthDbContext db) : ControllerBase
{
    private static readonly HashSet<string> Modules = new(StringComparer.Ordinal)
    {
        "customers", "products", "suppliers", "documents", "payments", "inventory",
        "accounting", "users", "business", "security"
    };

    [HttpGet]
    public async Task<IActionResult> Get([FromQuery] string? module, [FromQuery] int? actorId,
        [FromQuery] DateOnly? from, [FromQuery] DateOnly? to, [FromQuery] long? beforeId, CancellationToken ct)
    {
        if ((module is not null && !Modules.Contains(module)) || actorId is <= 0 || beforeId is <= 0 ||
            (from.HasValue && to.HasValue && from.Value > to.Value) ||
            from == DateOnly.MinValue || to == DateOnly.MaxValue)
            return Problem(statusCode: 400, detail: "Kontrolloni filtrat dhe intervalin e datave.");

        // Workspace comes exclusively from the authenticated cookie. No workspace selector
        // or global audit query is exposed to a business administrator.
        var workspaceId = WorkspaceClaims.GetWorkspaceId(User);
        var query = db.Database.SqlQuery<ActivityEntry>($"""
            SELECT id AS "Id", actor_id AS "ActorId", actor_name AS "ActorName",
                   actor_role AS "ActorRole", module AS "Module", action AS "Action",
                   target_id AS "TargetId", status_code AS "StatusCode", occurred_at AS "OccurredAt"
            FROM auth.activity_events WHERE workspace_id = {workspaceId}
            """);
        if (module is not null) query = query.Where(e => e.Module == module);
        if (actorId is int actor) query = query.Where(e => e.ActorId == actor);
        if (from is DateOnly start)
        {
            var lower = start.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc);
            query = query.Where(e => e.OccurredAt >= lower);
        }
        if (to is DateOnly end)
        {
            var upper = end.AddDays(1).ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc);
            query = query.Where(e => e.OccurredAt < upper);
        }
        if (beforeId is long cursor) query = query.Where(e => e.Id < cursor);
        var entries = await query.OrderByDescending(e => e.Id).Take(51).ToArrayAsync(ct);
        var page = entries.Take(50).ToArray();
        return Ok(new { entries = page, nextBeforeId = entries.Length > 50 ? (long?)page[^1].Id : null });
    }

    [HttpGet("actors")]
    public async Task<IActionResult> Actors(CancellationToken ct)
    {
        // Historical actors survive name/role changes; one label per ID, most recent known name.
        var workspaceId = WorkspaceClaims.GetWorkspaceId(User);
        var actors = await db.Database.SqlQuery<ActivityActorOption>($"""
            SELECT DISTINCT ON (actor_id) actor_id AS "Id", actor_name AS "Name"
            FROM auth.activity_events WHERE workspace_id = {workspaceId}
            ORDER BY actor_id, id DESC
            """).ToArrayAsync(ct);
        return Ok(actors.OrderBy(a => a.Name, StringComparer.OrdinalIgnoreCase).ThenBy(a => a.Id));
    }
}

public sealed class ActivityActorOption
{
    public int Id { get; set; }
    public string Name { get; set; } = string.Empty;
}
