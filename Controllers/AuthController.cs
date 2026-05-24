using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using System.IdentityModel.Tokens.Jwt;
using System.Globalization;
using System.Security.Cryptography;
using System.Security.Claims;
using Routa.DTOs;
using Routa.Models;
using Routa.Services;

namespace Routa.Controllers;

[ApiController]
[Route("api/[controller]")]
public class AuthController : ControllerBase
{
    private const string PasswordResetProvider = "password_reset";
    private const string PasswordResetTokenName = "code_with_expiry";

    private readonly UserManager<ApplicationUser> _userManager;
    private readonly SignInManager<ApplicationUser> _signInManager;
    private readonly IJwtService _jwtService;
    private readonly IEmailSenderService _emailSenderService;

    public AuthController(
        UserManager<ApplicationUser> userManager,
        SignInManager<ApplicationUser> signInManager,
        IJwtService jwtService,
        IEmailSenderService emailSenderService)
    {
        _userManager = userManager;
        _signInManager = signInManager;
        _jwtService = jwtService;
        _emailSenderService = emailSenderService;
    }

    [HttpPost("register")]
    [AllowAnonymous]
    public async Task<IActionResult> Register([FromBody] RegisterRequestDto dto)
    {
        var user2 = await  _userManager.FindByEmailAsync(dto.Email);
        if (user2 != null)
        { return BadRequest(new { message = "Böyle bir kullanıcı zaten var." }); }
        var user = new ApplicationUser
        {
            UserName = dto.Email,
            Email = dto.Email,
            PhoneNumber = dto.PhoneNumber,
            Location = dto.Location
        };
        var result = await _userManager.CreateAsync(user, dto.Password);
        if (!result.Succeeded)
        {
            return BadRequest(result.Errors);
        }
        return Ok();
    }

    [HttpPost("login")]
    [AllowAnonymous]
    public async Task<ActionResult<AuthResponseDto>> Login([FromBody] LoginRequestDto dto)
    {
        var user = await _userManager.FindByEmailAsync(dto.Email);
        if (user == null)
        {
            return Unauthorized();
        }

        var passwordValid = await _userManager.CheckPasswordAsync(user, dto.Password);
        if (!passwordValid)
        {
            return Unauthorized();
        }

        var token = _jwtService.GenerateToken(user);
        return Ok(new AuthResponseDto(token));
    }

    [HttpGet("me")]
    [Authorize]
    public async Task<ActionResult<UserProfileDto>> GetMe()
    {
        var user = await GetCurrentUserAsync();
        if (user is null)
        {
            return Unauthorized();
        }

        return Ok(new UserProfileDto(user.Email ?? string.Empty, user.PhoneNumber, user.Location));
    }

    [HttpPut("profile")]
    [Authorize]
    public async Task<ActionResult<UserProfileDto>> UpdateProfile([FromBody] UpdateProfileRequestDto dto)
    {
        var user = await GetCurrentUserAsync();
        if (user is null)
        {
            return Unauthorized();
        }

        user.PhoneNumber = string.IsNullOrWhiteSpace(dto.PhoneNumber) ? null : dto.PhoneNumber.Trim();
        user.Location = string.IsNullOrWhiteSpace(dto.Location) ? null : dto.Location.Trim();

        var result = await _userManager.UpdateAsync(user);
        if (!result.Succeeded)
        {
            return BadRequest(result.Errors);
        }

        return Ok(new UserProfileDto(user.Email ?? string.Empty, user.PhoneNumber, user.Location));
    }

    [HttpPost("change-password")]
    [Authorize]
    public async Task<IActionResult> ChangePassword([FromBody] ChangePasswordRequestDto dto)
    {
        var user = await GetCurrentUserAsync();
        if (user is null)
        {
            return Unauthorized();
        }

        var result = await _userManager.ChangePasswordAsync(user, dto.CurrentPassword, dto.NewPassword);
        if (!result.Succeeded)
        {
            return BadRequest(result.Errors);
        }

        return Ok(new { message = "Şifre başarıyla güncellendi." });
    }

    [HttpPost("forgot-password")]
    [AllowAnonymous]
    public async Task<IActionResult> ForgotPassword([FromBody] ForgotPasswordRequestDto dto)
    {
        var user = await _userManager.FindByEmailAsync(dto.Email);
        if (user is null)
        {
            return BadRequest(new { message = "Böyle bir kullanıcı bulunamadı" });
        }
        var code = RandomNumberGenerator.GetInt32(0, 1_000_000).ToString("D6");
        var expiresAt = DateTime.UtcNow.AddMinutes(10);
        var value = $"{code}:{expiresAt:o}";
        await _userManager.SetAuthenticationTokenAsync(user, PasswordResetProvider, PasswordResetTokenName, value);
        var body = $"Şifre sıfırlama kodunuz: {code}. Kod 10 dakika geçerlidir.";
        await _emailSenderService.SendAsync(user.Email!, "Şifre Sıfırlama Kodu", body);
        return Ok(new { message = "doğrulama kodu gönderildi." });
    }

    [HttpPost("forgot-password/verify")]
    [AllowAnonymous]
    public async Task<IActionResult> VerifyResetCode([FromBody] VerifyResetCodeRequestDto dto)
    {
        var user = await _userManager.FindByEmailAsync(dto.Email);
        if (user is null)
        {
            return BadRequest(new { message = "Kod doğrulanamadı." });
        }
        var stored = await _userManager.GetAuthenticationTokenAsync(user, PasswordResetProvider, PasswordResetTokenName);
        if (!PasswordService<ApplicationUser>.IsResetCodeValid(stored, dto.Code))
        {
            return BadRequest(new { message = "Kod doğrulanamadı." });
        }
        return Ok(new { message = "Kod doğrulandı." });
    }

    [HttpPost("forgot-password/reset")]
    [AllowAnonymous]
    public async Task<IActionResult> ResetPassword([FromBody] ResetPasswordRequestDto dto)
    {
        var user = await _userManager.FindByEmailAsync(dto.Email);
        if (user is null)
        {
            return BadRequest(new { message = "İşlem başarısız." });
        }
        var stored = await _userManager.GetAuthenticationTokenAsync(user, PasswordResetProvider, PasswordResetTokenName);
        if (!PasswordService<ApplicationUser>.IsResetCodeValid(stored, dto.Code))
        {
            return BadRequest(new { message = "Kod hatalı veya süresi dolmuş." });
        }
        var resetToken = await _userManager.GeneratePasswordResetTokenAsync(user);
        var result = await _userManager.ResetPasswordAsync(user, resetToken, dto.NewPassword);
        if (!result.Succeeded)
        {
            return BadRequest(result.Errors);
        }
        await _userManager.RemoveAuthenticationTokenAsync(user, PasswordResetProvider, PasswordResetTokenName);
        return Ok(new { message = "Şifre başarıyla güncellendi." });
    }

    private async Task<ApplicationUser?> GetCurrentUserAsync()
    {
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier)
                     ?? User.FindFirstValue(JwtRegisteredClaimNames.Sub);

        if (string.IsNullOrWhiteSpace(userId))
        {
            return null;
        }

        return await _userManager.FindByIdAsync(userId);
    }
}
