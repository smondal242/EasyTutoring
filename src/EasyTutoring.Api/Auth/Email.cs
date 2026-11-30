using MailKit.Net.Smtp;
using MailKit.Security;
using MimeKit;

namespace EasyTutoring.Api.Auth;

public interface IEmailSender
{
    Task SendAsync(string to, string subject, string textBody, CancellationToken ct = default);
}

/// <summary>Used when no SMTP host is configured: writes the email to the log.</summary>
public sealed class LogEmailSender(ILogger<LogEmailSender> log) : IEmailSender
{
    public Task SendAsync(string to, string subject, string textBody, CancellationToken ct = default)
    {
        log.LogInformation("EMAIL to {To}: {Subject}\n{Body}", to, subject, textBody);
        return Task.CompletedTask;
    }
}

/// <summary>SMTP via MailKit. Local dev: Mailpit (localhost:1025). Cloud: SES / Azure Communication Services / Resend SMTP.</summary>
public sealed class SmtpEmailSender(IConfiguration config) : IEmailSender
{
    public async Task SendAsync(string to, string subject, string textBody, CancellationToken ct = default)
    {
        var msg = new MimeMessage();
        msg.From.Add(MailboxAddress.Parse(config["Smtp:From"] ?? "EasyTutoring <no-reply@localhost>"));
        msg.To.Add(MailboxAddress.Parse(to));
        msg.Subject = subject;
        msg.Body = new TextPart("plain") { Text = textBody };

        using var client = new SmtpClient();
        var host = config["Smtp:Host"]!;
        var port = config.GetValue("Smtp:Port", 587);
        var tls = config.GetValue("Smtp:UseTls", false)
            ? SecureSocketOptions.StartTls : SecureSocketOptions.None;
        await client.ConnectAsync(host, port, tls, ct);
        if (!string.IsNullOrEmpty(config["Smtp:User"]))
            await client.AuthenticateAsync(config["Smtp:User"]!, config["Smtp:Password"] ?? "", ct);
        await client.SendAsync(msg, ct);
        await client.DisconnectAsync(true, ct);
    }
}
