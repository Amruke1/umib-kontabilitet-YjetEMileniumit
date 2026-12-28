using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using MiniERP.Security;
using MiniERP.Services;

namespace MiniERP.Controllers;

[ApiController]
[Route("api/payments")]
[Authorize(Roles = AppRoles.Administrator + "," + AppRoles.Accountant)]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
[RequestSizeLimit(8192)]
public sealed class PaymentsController(PaymentWorkflow workflow) : ControllerBase
{
    [HttpGet("documents")]
    public Task<IActionResult> Documents([FromQuery] string kind, [FromQuery] int? beforeId, CancellationToken ct) =>
        Respond(async () => Ok(await workflow.Documents(kind, beforeId, ct)));

    [HttpGet("documents/{id:int}")]
    public Task<IActionResult> Document(int id, CancellationToken ct) =>
        Respond(async () => Ok(await workflow.Document(id, ct)));

    [HttpGet("document/{id:int}")]
    public Task<IActionResult> History(int id, [FromQuery] int? beforeId, CancellationToken ct) =>
        Respond(async () => Ok(await workflow.History(id, beforeId, ct)));

    [HttpPost]
    public Task<IActionResult> Register(NewPayment input, CancellationToken ct) => Respond(async () =>
    {
        var result = await workflow.Register(input, User.Identity!.Name!, ct);
        return result.Created ? StatusCode(201, result.Payment) : Ok(result.Payment);
    });

    [HttpPost("{id:int}/reverse")]
    public Task<IActionResult> Reverse(int id, ReversePayment input, CancellationToken ct) =>
        Respond(async () => Ok(await workflow.Reverse(id, input.Date, User.Identity!.Name!, ct)));

    private async Task<IActionResult> Respond(Func<Task<IActionResult>> action)
    {
        try { return await action(); }
        catch (InventoryException ex) { return Problem(statusCode: ex.Status, detail: ex.Message); }
    }
}
