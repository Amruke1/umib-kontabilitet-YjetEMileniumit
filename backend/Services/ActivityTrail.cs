using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using MiniERP.Data;
using MiniERP.Security;

namespace MiniERP.Services;

public sealed record ActivityActor(Guid WorkspaceId, int Id, string Name, string Role)
{
    public static ActivityActor? FromPrincipal(ClaimsPrincipal user)
    {
        var name = user.Identity?.Name;
        if (user.Identity?.IsAuthenticated != true ||
            !int.TryParse(user.FindFirstValue(ClaimTypes.NameIdentifier), out var id) || id <= 0 ||
            string.IsNullOrWhiteSpace(name))
            return null;
        var role = AppRoles.All.FirstOrDefault(user.IsInRole);
        return role is null ? null : new ActivityActor(WorkspaceClaims.GetWorkspaceId(user), id, name, role);
    }
}

// Successful action history is intentionally not part of the accounting transaction.
// Record before returning the response, but never turn a committed business operation into
// an apparent failure if the secondary audit insert cannot be stored.
public sealed class ActivityTrail(IServiceScopeFactory scopes, ILogger<ActivityTrail> logger)
{
    public async Task RecordAsync(ActivityActor actor, string module, string action, int? targetId, int statusCode)
    {
        try
        {
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
            await using var scope = scopes.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<AuthDbContext>();
            db.Database.SetCommandTimeout(5);
            var target = targetId ?? 0;
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT INTO auth.activity_events
                    (workspace_id, actor_id, actor_name, actor_role, module, action, target_id, status_code)
                VALUES ({actor.WorkspaceId}, {actor.Id}, {actor.Name}, {actor.Role}, {module}, {action},
                        NULLIF({target}, 0), {statusCode})
                """, timeout.Token);
        }
        catch (Exception exception)
        {
            // No request/response bodies, identity secrets or database error details in logs.
            logger.LogError("Activity recording failed for {Module}/{Action} ({FailureType}).",
                module, action, exception.GetType().Name);
        }
    }
}

public sealed class ActivityEntry
{
    public long Id { get; set; }
    public int ActorId { get; set; }
    public string ActorName { get; set; } = string.Empty;
    public string ActorRole { get; set; } = string.Empty;
    public string Module { get; set; } = string.Empty;
    public string Action { get; set; } = string.Empty;
    public int? TargetId { get; set; }
    public int StatusCode { get; set; }
    public DateTime OccurredAt { get; set; }
}
