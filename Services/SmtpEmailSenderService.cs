using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using System.Net;
using System.Net.Mail;
using System.Threading;
using System.Threading.Tasks;

namespace Routa.Services;

public class SmtpEmailSenderOptions
{
    public string Host { get; set; } = string.Empty;
    public int Port { get; set; } = 587;
    public string User { get; set; } = string.Empty;
    public string Password { get; set; } = string.Empty;
    public string From { get; set; } = string.Empty;
}

public interface IEmailSenderService
{
    Task SendAsync(string toEmail, string subject, string body, CancellationToken cancellationToken = default);
}

public class SmtpEmailSenderService : IEmailSenderService
{
    private readonly SmtpEmailSenderOptions _options;
    private readonly ILogger<SmtpEmailSenderService> _logger;

    public SmtpEmailSenderService(IOptions<SmtpEmailSenderOptions> options, ILogger<SmtpEmailSenderService> logger)
    {
        _options = options.Value;
        _logger = logger;
    }

    public async Task SendAsync(string toEmail, string subject, string body, CancellationToken cancellationToken = default)
    {
        using var client = new SmtpClient(_options.Host, _options.Port)
        {
            Credentials = new NetworkCredential(_options.User, _options.Password),
            EnableSsl = true
        };
        var mail = new MailMessage(_options.From, toEmail, subject, body)
        {
            IsBodyHtml = true
        };
        await client.SendMailAsync(mail, cancellationToken);
        _logger.LogInformation("SMTP ile mail gönderildi: {toEmail}, konu: {subject}", toEmail, subject);
    }
}

