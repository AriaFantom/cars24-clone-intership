using System.ComponentModel.DataAnnotations;
using backend.Security;
using backend.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace backend.Controllers;

[ApiController, Authorize, Route("api/staff")]
public sealed class StaffRewardsController(RewardsService rewards, StaffAccessService staff) : ControllerBase
{
    [HttpGet("capabilities")]
    public async Task<IActionResult> Capabilities(CancellationToken ct)
    {
        var allowed = staff.IsStaff(User.UserId());
        return Ok(new { isStaff = allowed, rewardsTransactionsAvailable = allowed && await rewards.TransactionsAvailableAsync(ct) });
    }

    [HttpGet("deals")]
    public Task<IActionResult> Deals([FromQuery] string? status, CancellationToken ct) => Execute(() => rewards.StaffDealsAsync(User.UserId(), status, ct));

    [HttpPost("deals/{id}/{decision}"), EnableRateLimiting("marketplace")]
    public Task<IActionResult> DecideDeal(string id, string decision, [FromBody] StaffDecisionRequest request, CancellationToken ct) => decision switch
    {
        "approve" => Execute(() => rewards.ApproveAsync(id, User.UserId(), request.Note, request.ExternalReference!, ct)),
        "reject" => Execute(() => rewards.RejectAsync(id, User.UserId(), request.Note, request.ExternalReference!, ct)),
        "reverse" => Execute(() => rewards.ReverseAsync(id, User.UserId(), request.Note, request.ExternalReference!, ct)),
        _ => Task.FromResult<IActionResult>(NotFound())
    };

    [HttpGet("vouchers")]
    public Task<IActionResult> Vouchers([FromQuery] string? status, CancellationToken ct) => Execute(() => rewards.StaffVouchersAsync(User.UserId(), status, ct));

    [HttpPost("vouchers/{id}/{decision}"), EnableRateLimiting("marketplace")]
    public Task<IActionResult> DecideVoucher(string id, string decision, [FromBody] StaffVoucherDecisionRequest request, CancellationToken ct) =>
        decision is "fulfill" or "cancel" ? Execute(() => rewards.DecideVoucherAsync(id, User.UserId(), decision, request.Note, true, ct))
            : Task.FromResult<IActionResult>(NotFound());

    private async Task<IActionResult> Execute<T>(Func<Task<T>> action)
    {
        try { return Ok(await action()); }
        catch (RewardsUnavailableException error) { return StatusCode(503, new { message = error.Message }); }
        catch (UnauthorizedAccessException) { return Forbid(); }
        catch (KeyNotFoundException) { return NotFound(); }
        catch (InvalidOperationException error) { return Conflict(new { message = error.Message }); }
    }
}

public sealed class StaffDecisionRequest
{
    [Required, StringLength(1000, MinimumLength = 3)] public string Note { get; set; } = "";
    [Required, StringLength(200, MinimumLength = 3)] public string? ExternalReference { get; set; }
}
public sealed class StaffVoucherDecisionRequest
{
    [Required, StringLength(1000, MinimumLength = 3)] public string Note { get; set; } = "";
}
