using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.Options;
using Routa.DTOs;
using Routa.Services;
using System.Security.Claims;

namespace Routa.Controllers;

[ApiController]
[Route("api/[controller]")]
public class ContactController : ControllerBase
{
    private readonly IEmailSenderService _emailSenderService;
    private readonly IDistributedCache _cache;
    private readonly SmtpEmailSenderOptions _smtpOptions;
    private readonly ILogger<ContactController> _logger;

    public ContactController(
        IEmailSenderService emailSenderService,
        IDistributedCache cache,
        IOptions<SmtpEmailSenderOptions> smtpOptions,
        ILogger<ContactController> logger)
    {
        _emailSenderService = emailSenderService;
        _cache = cache;
        _smtpOptions = smtpOptions.Value;
        _logger = logger;
    }

    [HttpPost]
    public async Task<IActionResult> SendContactMessage([FromBody] ContactRequestDto dto)
    {
        if (!ModelState.IsValid)
        {
            return BadRequest(ModelState);
        }

        // Spam Koruması: Aynı IP veya User'dan 2 dakikada bir mesaj
        var identifier = User.FindFirstValue(ClaimTypes.NameIdentifier) ?? HttpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown";
        var cacheKey = $"contact_limit_{identifier}";

        try
        {
            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(1));
            var existing = await _cache.GetStringAsync(cacheKey, cts.Token);
            if (existing != null)
            {
                return StatusCode(429, new { message = "Lütfen çok sık mesaj göndermeyiniz. Biraz bekleyip tekrar deneyin." });
            }
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Redis bağlantısı kurulamadığı veya zaman aşımına uğradığı için spam kontrolü atlandı.");
        }

        try
        {
            var adminEmail = _smtpOptions.From; // Geri bildirimler gönderen adrese (admin) gitsin
            var subject = $"[Routa İletişim] {dto.Subject}";
            var body = $@"
                <h3>Yeni İletişim Formu Mesajı</h3>
                <p><b>Gönderen:</b> {dto.Name} ({dto.Email})</p>
                <p><b>Konu:</b> {dto.Subject}</p>
                <p><b>Mesaj:</b></p>
                <p>{dto.Message.Replace("\n", "<br>")}</p>
            ";

            using var mailCts = new CancellationTokenSource(TimeSpan.FromSeconds(10));
            await _emailSenderService.SendAsync(adminEmail, subject, body, mailCts.Token);

            try
            {
                using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(1));
                // Rate limit set (2 dakika)
                await _cache.SetStringAsync(cacheKey, "sent", new DistributedCacheEntryOptions
                {
                    AbsoluteExpirationRelativeToNow = TimeSpan.FromMinutes(2)
                }, cts.Token);
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Redis bağlantısı kurulamadığı veya zaman aşımına uğradığı için rate limit set edilemedi.");
            }

            return Ok(new { message = "Mesajınız başarıyla iletildi. Teşekkür ederiz!" });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "İletişim mesajı gönderilirken hata oluştu.");
            return StatusCode(500, new { message = "Mesaj gönderilirken teknik bir hata oluştu. Lütfen daha sonra tekrar deneyin." });
        }
    }
}
