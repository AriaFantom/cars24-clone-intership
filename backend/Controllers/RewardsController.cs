using System.ComponentModel.DataAnnotations;
using backend.Security;
using backend.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace backend.Controllers;

[ApiController, Authorize, Route("api/rewards")]
public sealed class RewardsController(RewardsService rewards, ServiceCatalogProvider catalog) : ControllerBase
{
    [HttpGet("referral")]
    public async Task<IActionResult> Referral(CancellationToken ct)
    {
        var value = await rewards.ReferralDetailsAsync(User.UserId(), ct);
        return Ok(new { value.Code, value.Link, referredByCode = value.Attribution?.ReferralCodeSnapshot });
    }

    [HttpGet("wallet")]
    public Task<IActionResult> Wallet([FromQuery, Range(0, 10000)] int skip = 0, [FromQuery] string? before = null,
        CancellationToken ct = default) => Execute(async () =>
    {
        var value = await rewards.WalletAsync(User.UserId(), skip, before, ct);
        return new
        {
            balance = value.Wallet.Balance, spendableBalance = Math.Max(0, value.Wallet.Balance),
            recoveryBalance = Math.Max(0, -value.Wallet.Balance), value.Wallet.LifetimeEarned,
            entries = value.Entries, vouchers = value.Vouchers, value.NextCursor,
            transactionsAvailable = await rewards.TransactionsAvailableAsync(ct)
        };
    });

    [HttpGet("catalog")]
    public IActionResult Catalog() => Ok(new { catalog.Catalog.Version, services = catalog.Catalog.Services.Where(x => x.Enabled),
        redemptionEnabled = catalog.Catalog.Services.Any(x => x.Enabled && x.PointCost > 0) });

    [HttpGet("deal-sources")]
    public async Task<IActionResult> Sources(CancellationToken ct) => Ok(await rewards.EligibleSourcesAsync(User.UserId(), ct));

    [HttpGet("deals")]
    public async Task<IActionResult> Deals(CancellationToken ct) => Ok(await rewards.MyDealsAsync(User.UserId(), ct));

    [HttpPost("deals"), EnableRateLimiting("marketplace")]
    public Task<IActionResult> Propose([FromBody] DealProposalRequest request, CancellationToken ct) =>
        Execute(() => rewards.ProposeAsync(User.UserId(), request.SourceType, request.SourceId, ct));

    [HttpPost("deals/{id}/confirm"), EnableRateLimiting("marketplace")]
    public Task<IActionResult> Confirm(string id, CancellationToken ct) => Execute(() => rewards.ConfirmAsync(id, User.UserId(), ct));

    [HttpPost("deals/{id}/cancel"), EnableRateLimiting("marketplace")]
    public Task<IActionResult> Cancel(string id, CancellationToken ct) => Execute(() => rewards.CancelAsync(id, User.UserId(), ct));

    [HttpPost("vouchers"), EnableRateLimiting("marketplace")]
    public Task<IActionResult> Redeem([FromBody] VoucherRequest request, CancellationToken ct) =>
        Execute(() => rewards.RedeemAsync(User.UserId(), request.ServiceId, request.IdempotencyKey, ct));

    [HttpPost("vouchers/{id}/cancel"), EnableRateLimiting("marketplace")]
    public Task<IActionResult> CancelVoucher(string id, [FromBody] VoucherCancelRequest request, CancellationToken ct) =>
        Execute(() => rewards.DecideVoucherAsync(id, User.UserId(), "cancel", request.Note, false, ct));

    private async Task<IActionResult> Execute<T>(Func<Task<T>> action)
    {
        try { return Ok(await action()); }
        catch (RewardsUnavailableException error) { return StatusCode(503, new { message = error.Message }); }
        catch (ArgumentException error) { return BadRequest(new { message = error.Message }); }
        catch (InvalidOperationException error) { return Conflict(new { message = error.Message }); }
        catch (KeyNotFoundException) { return NotFound(); }
        catch (UnauthorizedAccessException) { return Forbid(); }
    }
}

public sealed class DealProposalRequest
{
    [Required, RegularExpression("^(booking|offer|conversation)$")] public string SourceType { get; set; } = "";
    [Required, StringLength(30)] public string SourceId { get; set; } = "";
}
public sealed class VoucherRequest
{
    [Required, StringLength(80)] public string ServiceId { get; set; } = "";
    [Required, StringLength(80, MinimumLength = 8)] public string IdempotencyKey { get; set; } = "";
}
public sealed class VoucherCancelRequest { [StringLength(500)] public string Note { get; set; } = "Cancelled by user"; }
