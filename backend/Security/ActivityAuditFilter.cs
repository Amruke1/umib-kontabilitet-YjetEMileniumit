using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.AspNetCore.Mvc.Filters;
using MiniERP.Services;

namespace MiniERP.Security;

// Allowlist only known, authenticated mutations. Never serialize action arguments,
// headers, URLs, response bodies or arbitrary user-provided strings into history.
public sealed class ActivityAuditFilter(ActivityTrail trail) : IAsyncActionFilter
{
    private sealed record Operation(string Module, string Action, bool ActorTarget = false);

    private static readonly IReadOnlyDictionary<(string Controller, string Action), Operation> Operations =
        new Dictionary<(string, string), Operation>
        {
            [("Customers", "Post")] = new("customers", "create"),
            [("Customers", "Put")] = new("customers", "update"),
            [("Customers", "Delete")] = new("customers", "delete"),
            [("Products", "Post")] = new("products", "create"),
            [("Products", "Put")] = new("products", "update"),
            [("Suppliers", "Post")] = new("suppliers", "create"),
            [("Suppliers", "Put")] = new("suppliers", "update"),
            [("Inventory", "Create")] = new("documents", "create"),
            [("Inventory", "Edit")] = new("documents", "update"),
            [("Inventory", "Change")] = new("documents", "transition"),
            [("Inventory", "Return")] = new("documents", "credit-note"),
            [("Payments", "Register")] = new("payments", "create"),
            [("Payments", "Reverse")] = new("payments", "reverse"),
            [("StockCounts", "Create")] = new("inventory", "create-count"),
            [("StockCounts", "Post")] = new("inventory", "post-count"),
            [("StockCounts", "Cancel")] = new("inventory", "cancel-count"),
            [("AccountingManagement", "Create")] = new("accounting", "create-period"),
            [("AccountingManagement", "ChangeState")] = new("accounting", "update-period"),
            [("ManualAccounting", "Post")] = new("accounting", "post-journal"),
            [("ManualAccounting", "Reverse")] = new("accounting", "reverse-journal"),
            [("Users", "Post")] = new("users", "create"),
            [("Users", "Put")] = new("users", "update"),
            [("Users", "RecoveryCode")] = new("users", "issue-recovery"),
            [("Business", "Put")] = new("business", "update"),
            [("Auth", "Profile")] = new("security", "update-profile", true),
            [("Auth", "Password")] = new("security", "change-password", true),
            [("Auth", "RecoveryCode")] = new("security", "issue-recovery", true),
            [("Auth", "Logout")] = new("security", "logout", true)
        };

    public async Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
    {
        if (context.ActionDescriptor is not ControllerActionDescriptor descriptor ||
            !Operations.TryGetValue((descriptor.ControllerName, descriptor.ActionName), out var operation) ||
            ActivityActor.FromPrincipal(context.HttpContext.User) is not { } actor)
        {
            await next();
            return;
        }

        // Snapshot the authenticated actor before an action changes a password, role or cookie.
        var executed = await next();
        if (executed.Canceled || executed.Exception is not null) return;
        var status = executed.Result switch
        {
            ObjectResult result => result.StatusCode ?? (result.Value is ProblemDetails problem ? problem.Status ?? 500 : 200),
            StatusCodeResult result => result.StatusCode,
            _ => 0
        };
        if (status is < 200 or >= 300) return;

        var action = operation.Action;
        if (action == "transition")
        {
            // Only the fixed inventory workflow commands may become audit action labels.
            var command = context.RouteData.Values["operation"]?.ToString()?.ToLowerInvariant();
            action = command is "reserve" or "confirm" or "post" or "cancel" ? command : "transition";
        }

        var targetId = operation.ActorTarget ? actor.Id : TargetId(context, executed.Result);
        await trail.RecordAsync(actor, operation.Module, action, targetId, status);
    }

    private static int? TargetId(ActionExecutingContext context, IActionResult? result)
    {
        // For update/reverse/delete, keep the original object ID from the validated route.
        if (context.RouteData.Values.TryGetValue("id", out var value) &&
            int.TryParse(value?.ToString(), out var routeId) && routeId > 0)
            return routeId;
        // For creation, read only the numeric Id property of the successful server response.
        // The result itself is never serialized or persisted.
        if (result is ObjectResult { Value: { } body })
        {
            var property = body.GetType().GetProperty("Id") ?? body.GetType().GetProperty("id");
            if (property?.PropertyType == typeof(int) && property.GetValue(body) is int id && id > 0)
                return id;
        }
        return null;
    }
}
