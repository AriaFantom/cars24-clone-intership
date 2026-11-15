using System.ComponentModel.DataAnnotations;
using backend.Models;
using backend.Services;
using Microsoft.AspNetCore.Mvc;
using MongoDB.Bson;
using MongoDB.Driver;
using System.Security.Claims;
using backend.Security;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.RateLimiting;

namespace backend.Controllers;

[ApiController]
[Route("api/users")]
public sealed class UserAuthController(UserService users, RewardsService rewards) : ControllerBase
{
    [HttpGet("{id}")]
    [Authorize]
    public async Task<ActionResult<UserResponse>> GetById(string id, CancellationToken cancellationToken)
    {
        if (!ObjectId.TryParse(id, out _)) return BadRequest("Invalid user ID.");
        if (id != User.UserId()) return NotFound();
        var user = await users.GetByIdAsync(id, cancellationToken);
        return user is null ? NotFound() : Ok(ToResponse(user));
    }

    [HttpPost("signup")]
    [EnableRateLimiting("auth")]
    public async Task<IActionResult> Signup([FromBody] SignupRequest request, CancellationToken cancellationToken)
    {
        var email = request.Email.Trim();
        if (await users.GetByEmailAsync(email, cancellationToken) is not null)
            return Conflict(new { message = "Email is already registered." });

        var user = new User
        {
            FullName = request.FullName.Trim(), Email = email,
            NormalizedEmail = UserService.NormalizeEmail(email),
            Phone = request.Phone.Trim(), NormalizedPhone = UserService.NormalizePhone(request.Phone),
            PasswordHash = PasswordHasher.Hash(request.Password)
        };

        try
        {
            await rewards.RegisterAsync(user, request.ReferralCode, cancellationToken);
        }
        catch (MongoWriteException exception) when (exception.WriteError.Category == ServerErrorCategory.DuplicateKey)
        {
            return Conflict(new { message = "Email is already registered." });
        }
        catch (ArgumentException exception) when (exception.ParamName == "referralCode")
        {
            return BadRequest(new { message = exception.Message, field = "referralCode" });
        }
        catch (RewardsUnavailableException exception)
        {
            return StatusCode(503, new { message = exception.Message, field = "referralCode" });
        }

        await SignIn(user);
        return CreatedAtAction(nameof(GetById), new { id = user.Id }, ToResponse(user));
    }

    [HttpPost("login")]
    [EnableRateLimiting("auth")]
    public async Task<IActionResult> Login([FromBody] LoginRequest request, CancellationToken cancellationToken)
    {
        var user = await users.GetByEmailAsync(request.Email, cancellationToken);
        if (user is null || !PasswordHasher.Verify(request.Password, user.PasswordHash))
            return Unauthorized(new { message = "Invalid credentials." });

        await SignIn(user);
        return Ok(ToResponse(user));
    }

    [HttpGet("me")]
    [Authorize]
    public async Task<IActionResult> Me(CancellationToken cancellationToken)
    {
        var user = await users.GetByIdAsync(User.UserId(), cancellationToken);
        return user is null ? Unauthorized() : Ok(ToResponse(user));
    }

    [HttpPost("logout")]
    [Authorize]
    public async Task<IActionResult> Logout()
    {
        await HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
        return NoContent();
    }

    private Task SignIn(User user) => HttpContext.SignInAsync(CookieAuthenticationDefaults.AuthenticationScheme,
        new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, user.Id!)], CookieAuthenticationDefaults.AuthenticationScheme)),
        new AuthenticationProperties { IsPersistent = false, AllowRefresh = false });

    private static UserResponse ToResponse(User user) =>
        new(user.Id!, user.FullName, user.Email, user.Phone);
}

public sealed class SignupRequest
{
    [Required, StringLength(100)] public string FullName { get; set; } = string.Empty;
    [Required, EmailAddress, StringLength(254)] public string Email { get; set; } = string.Empty;
    [Required, StringLength(128, MinimumLength = 12)] public string Password { get; set; } = string.Empty;
    [Required, Phone, StringLength(30)] public string Phone { get; set; } = string.Empty;
    [StringLength(32)] public string? ReferralCode { get; set; }
}

public sealed class LoginRequest
{
    [Required, EmailAddress, StringLength(254)] public string Email { get; set; } = string.Empty;
    [Required, StringLength(128)] public string Password { get; set; } = string.Empty;
}

public sealed record UserResponse(string Id, string FullName, string Email, string Phone);
