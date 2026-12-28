using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using MiniERP.Security;
using MiniERP.Services;

namespace MiniERP.Controllers;

[ApiController]
[Route("api/stock-counts")]
[Authorize(Roles = AppRoles.Administrator + "," + AppRoles.Accountant + "," + AppRoles.Warehouse)]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
[RequestSizeLimit(32 * 1024)]
public sealed class StockCountsController(StockCountWorkflow workflow) : ControllerBase
{
    private string Role => AppRoles.All.First(User.IsInRole);
    private string Actor => User.Identity!.Name!;

    [HttpGet]
    public Task<IActionResult> List([FromQuery] int? beforeId, CancellationToken ct) =>
        Respond(async () => Ok(await workflow.List(beforeId, Role, ct)));

    [HttpGet("{id:int}")]
    public Task<IActionResult> Get(int id, CancellationToken ct) =>
        Respond(async () => Ok(await workflow.Get(id, Role, ct)));

    [HttpPost]
    public Task<IActionResult> Create(NewStockCount input, CancellationToken ct) => Respond(async () =>
    {
        var result = await workflow.Create(input, Role, Actor, ct);
        return result.Created ? Created($"/api/stock-counts/{result.Count.Id}", result.Count) : Ok(result.Count);
    });

    [HttpPost("{id:int}/post")]
    [Authorize(Roles = AppRoles.Administrator + "," + AppRoles.Accountant)]
    public Task<IActionResult> Post(int id, ApproveStockCount input, CancellationToken ct) =>
        Respond(async () => Ok(await workflow.Post(id, input, Role, Actor, ct)));

    [HttpPost("{id:int}/cancel")]
    [Authorize(Roles = AppRoles.Administrator + "," + AppRoles.Accountant)]
    public Task<IActionResult> Cancel(int id, CancellationToken ct) =>
        Respond(async () => Ok(await workflow.Cancel(id, Role, Actor, ct)));

    private async Task<IActionResult> Respond(Func<Task<IActionResult>> action)
    {
        try { return await action(); }
        catch (InventoryException error) { return Problem(statusCode: error.Status, detail: error.Message); }
    }
}
