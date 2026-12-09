using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using MiniERP.Security;
using MiniERP.Services;

namespace MiniERP.Controllers;

[ApiController]
[Authorize(Policy = AccessPolicies.ProductRead)]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
[RequestSizeLimit(32 * 1024)]
public sealed class InventoryController(InventoryWorkflow workflow) : ControllerBase
{
    private string Role => AppRoles.All.First(User.IsInRole);

    [HttpGet("api/documents")]
    public Task<IActionResult> List([FromQuery] string kind, [FromQuery] int? beforeId, CancellationToken ct) =>
        Respond(async () => Ok(await workflow.List(kind, beforeId, Role, ct)));

    [HttpGet("api/documents/{id:int}")]
    public Task<IActionResult> Get(int id, CancellationToken ct) =>
        Respond(async () => Ok(await workflow.Get(id, Role, ct)));

    [HttpPost("api/documents")]
    public Task<IActionResult> Create(NewInventoryDocument input, CancellationToken ct) => Respond(async () =>
    {
        var result = await workflow.Create(input, Role, ct);
        return result.Created ? Created($"/api/documents/{result.Document.Id}", result.Document) : Ok(result.Document);
    });

    [HttpPost("api/documents/{id:int}/actions/{operation}")]
    public Task<IActionResult> Change(int id, string operation, CancellationToken ct) =>
        Respond(async () => Ok(await workflow.Change(id, operation, Role, User.Identity!.Name!, ct)));

    [HttpGet("api/stock-movements")]
    public async Task<IActionResult> History([FromQuery] int? productId, [FromQuery] int? beforeId, CancellationToken ct) =>
        Ok(await workflow.History(productId, beforeId, Role, ct));

    private async Task<IActionResult> Respond(Func<Task<IActionResult>> perform)
    {
        try { return await perform(); }
        catch (InventoryException error)
        {
            return Problem(statusCode: error.Status, detail: error.Message);
        }
    }
}
