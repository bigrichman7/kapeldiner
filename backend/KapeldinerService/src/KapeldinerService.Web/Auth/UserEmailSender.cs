using System.Globalization;
using System.Net;
using System.Net.Mail;
using System.Text;
using KapeldinerService.Domain.Events;
using KapeldinerService.Infrastructure.Postgres;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace KapeldinerService.Web.Auth;

public interface IUserEmailSender
{
    Task<EmailSendResult> SendCredentialsAsync(
        string email,
        string name,
        string login,
        string password,
        CancellationToken cancellationToken);

    Task<EmailSendResult> SendPasswordResetAsync(
        string email,
        string name,
        string password,
        CancellationToken cancellationToken);

    Task<EmailSendResult> SendEventQuotaAsync(
        string email,
        string name,
        string eventTitle,
        DateTimeOffset startAt,
        int availableSeats,
        CancellationToken cancellationToken);

    Task<EmailSendResult> SendEventRescheduledAsync(
        string email,
        string name,
        string eventTitle,
        DateTimeOffset previousStartAt,
        DateTimeOffset newStartAt,
        int availableSeats,
        CancellationToken cancellationToken);

    Task<EmailSendResult> SendEventQuotaChangedAsync(
        string email,
        string name,
        string eventTitle,
        DateTimeOffset startAt,
        int availableSeats,
        CancellationToken cancellationToken);

    Task<EmailSendResult> SendEventAccessRemovedAsync(
        string email,
        string name,
        string eventTitle,
        DateTimeOffset startAt,
        CancellationToken cancellationToken);

    Task<EmailSendResult> SendEventCancelledAsync(
        string email,
        string name,
        string eventTitle,
        string? eventDescription,
        DateTimeOffset startAt,
        DateTimeOffset endAt,
        int availableSeats,
        CancellationToken cancellationToken);

    Task<EmailSendResult> SendTicketsAsync(
        string email,
        string name,
        string eventTitle,
        byte[] pdf,
        CancellationToken cancellationToken);
}

public enum EmailSendResult
{
    Sent,
    NotConfigured,
    Failed
}

public sealed class SmtpUserEmailSender : IUserEmailSender
{
    private static readonly Action<ILogger, string, Exception?> LogDeliveryPersistenceFailure =
        LoggerMessage.Define<string>(
            LogLevel.Error,
            new EventId(1, "EmailDeliveryLogPersistence"),
            "Failed to persist email delivery log for {RecipientEmail}");

    private readonly IConfiguration configuration;
    private readonly IDbContextFactory<KapeldinerServiceDbContext>? dbContextFactory;
    private readonly ILogger<SmtpUserEmailSender>? logger;

    public SmtpUserEmailSender(IConfiguration configuration)
    {
        this.configuration = configuration;
    }

    public SmtpUserEmailSender(
        IConfiguration configuration,
        IDbContextFactory<KapeldinerServiceDbContext> dbContextFactory)
    {
        this.configuration = configuration;
        this.dbContextFactory = dbContextFactory;
    }

    public SmtpUserEmailSender(
        IConfiguration configuration,
        IDbContextFactory<KapeldinerServiceDbContext> dbContextFactory,
        ILogger<SmtpUserEmailSender> logger)
    {
        this.configuration = configuration;
        this.dbContextFactory = dbContextFactory;
        this.logger = logger;
    }

    public async Task<EmailSendResult> SendCredentialsAsync(
        string email,
        string name,
        string login,
        string password,
        CancellationToken cancellationToken)
    {
        UserEmailTemplate template = UserEmailTemplates.Credentials(name, login, password);
        return await SendAsync(email, name, template.Subject, template.Body, cancellationToken);
    }

    public Task<EmailSendResult> SendPasswordResetAsync(
        string email,
        string name,
        string password,
        CancellationToken cancellationToken)
    {
        string body = $"Здравствуйте, {name}!\n\n"
            + $"Администратор сменил пароль вашей учетной записи. Новый пароль: {password}\n\n"
            + "Если вы не ожидали этого письма, обратитесь к администратору.";

        return SendAsync(email, name, "Новый пароль для Капельдинера", body, cancellationToken);
    }

    public Task<EmailSendResult> SendEventQuotaAsync(
        string email,
        string name,
        string eventTitle,
        DateTimeOffset startAt,
        int availableSeats,
        CancellationToken cancellationToken)
    {
        UserEmailTemplate template = UserEmailTemplates.EventQuota(
            name,
            eventTitle,
            startAt,
            availableSeats,
            configuration["PublicBaseUrl"]);
        return SendAsync(email, name, template.Subject, template.Body, cancellationToken, htmlBody: template.HtmlBody);
    }

    public Task<EmailSendResult> SendEventRescheduledAsync(
        string email,
        string name,
        string eventTitle,
        DateTimeOffset previousStartAt,
        DateTimeOffset newStartAt,
        int availableSeats,
        CancellationToken cancellationToken)
    {
        UserEmailTemplate template = UserEmailTemplates.EventRescheduled(
            name,
            eventTitle,
            previousStartAt,
            newStartAt,
            availableSeats);
        return SendAsync(email, name, template.Subject, template.Body, cancellationToken, htmlBody: template.HtmlBody);
    }

    public Task<EmailSendResult> SendEventQuotaChangedAsync(
        string email,
        string name,
        string eventTitle,
        DateTimeOffset startAt,
        int availableSeats,
        CancellationToken cancellationToken)
    {
        UserEmailTemplate template = UserEmailTemplates.EventQuotaChanged(
            name,
            eventTitle,
            startAt,
            availableSeats);
        return SendAsync(email, name, template.Subject, template.Body, cancellationToken, htmlBody: template.HtmlBody);
    }

    public Task<EmailSendResult> SendEventAccessRemovedAsync(
        string email,
        string name,
        string eventTitle,
        DateTimeOffset startAt,
        CancellationToken cancellationToken)
    {
        UserEmailTemplate template = UserEmailTemplates.EventAccessRemoved(name, eventTitle, startAt);
        return SendAsync(email, name, template.Subject, template.Body, cancellationToken, htmlBody: template.HtmlBody);
    }

    public Task<EmailSendResult> SendEventCancelledAsync(
        string email,
        string name,
        string eventTitle,
        string? eventDescription,
        DateTimeOffset startAt,
        DateTimeOffset endAt,
        int availableSeats,
        CancellationToken cancellationToken)
    {
        UserEmailTemplate template = UserEmailTemplates.EventCancelled(name, eventTitle, startAt);
        return SendAsync(email, name, template.Subject, template.Body, cancellationToken, htmlBody: template.HtmlBody);
    }

    public Task<EmailSendResult> SendTicketsAsync(
        string email,
        string name,
        string eventTitle,
        byte[] pdf,
        CancellationToken cancellationToken)
    {
        UserEmailTemplate template = UserEmailTemplates.Tickets(name, eventTitle);
        return SendAsync(
            email,
            name,
            template.Subject,
            template.Body,
            cancellationToken,
            pdfAttachment: pdf,
            htmlBody: template.HtmlBody);
    }

    private async Task<EmailSendResult> SendAsync(
        string email,
        string name,
        string subject,
        string body,
        CancellationToken cancellationToken,
        byte[]? pdfAttachment = null,
        string? htmlBody = null)
    {
        string? host = configuration["Email:Smtp:Host"];
        string? fromAddress = configuration["Email:Smtp:FromAddress"];
        string? userName = configuration["Email:Smtp:UserName"];
        string? passwordSetting = configuration["Email:Smtp:Password"];
        if (string.IsNullOrWhiteSpace(host)
            || string.IsNullOrWhiteSpace(fromAddress)
            || string.IsNullOrWhiteSpace(configuration["Email:Smtp:Port"])
            || (string.IsNullOrWhiteSpace(userName) != string.IsNullOrWhiteSpace(passwordSetting)))
        {
            EmailSendResult notConfigured = EmailSendResult.NotConfigured;
            await RecordDeliveryAsync(name, email, subject, notConfigured, "SMTP is not configured", cancellationToken);
            return notConfigured;
        }

        if (!int.TryParse(configuration["Email:Smtp:Port"], NumberStyles.None, CultureInfo.InvariantCulture, out int port)
            || port is < 1 or > 65535)
        {
            EmailSendResult notConfigured = EmailSendResult.NotConfigured;
            await RecordDeliveryAsync(name, email, subject, notConfigured, "SMTP port is invalid", cancellationToken);
            return notConfigured;
        }

        string fromName = configuration["Email:Smtp:FromName"] ?? "Капельдинер";
        using var message = new MailMessage
        {
            Subject = subject,
            Body = body,
            BodyEncoding = Encoding.UTF8,
            SubjectEncoding = Encoding.UTF8
        };
        if (!string.IsNullOrWhiteSpace(htmlBody))
        {
            message.AlternateViews.Add(
                AlternateView.CreateAlternateViewFromString(htmlBody, Encoding.UTF8, "text/html"));
        }
        try
        {
            message.From = new MailAddress(fromAddress, fromName);
            message.To.Add(new MailAddress(email));
            if (pdfAttachment is not null)
            {
                message.Attachments.Add(new Attachment(
                    new MemoryStream(pdfAttachment, writable: false),
                    "tickets.pdf",
                    "application/pdf"));
            }
        }
        catch (FormatException)
        {
            EmailSendResult notConfigured = EmailSendResult.NotConfigured;
            await RecordDeliveryAsync(name, email, subject, notConfigured, "Recipient or sender email address is invalid", cancellationToken);
            return notConfigured;
        }

        using var client = new SmtpClient(host, port)
        {
            EnableSsl = true,
            UseDefaultCredentials = string.IsNullOrWhiteSpace(userName)
        };
        if (!string.IsNullOrWhiteSpace(userName))
        {
            client.Credentials = new NetworkCredential(userName, passwordSetting);
        }

        try
        {
            await client.SendMailAsync(message, cancellationToken);
            await RecordDeliveryAsync(name, email, subject, EmailSendResult.Sent, null, cancellationToken);
            return EmailSendResult.Sent;
        }
        catch (SmtpException exception)
        {
            await RecordDeliveryAsync(name, email, subject, EmailSendResult.Failed, exception.Message, cancellationToken);
            return EmailSendResult.Failed;
        }
    }

    private async Task RecordDeliveryAsync(
        string recipientName,
        string recipientEmail,
        string subject,
        EmailSendResult result,
        string? errorMessage,
        CancellationToken cancellationToken)
    {
        if (dbContextFactory is null)
            return;
        try
        {
            await using KapeldinerServiceDbContext dbContext =
                await dbContextFactory.CreateDbContextAsync(cancellationToken);
            dbContext.EmailDeliveryLogs.Add(new EmailDeliveryLog(
                recipientName,
                recipientEmail,
                subject,
                result == EmailSendResult.Sent,
                DateTime.UtcNow,
                result == EmailSendResult.Sent ? null : errorMessage));
            await dbContext.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException exception)
        {
            if (logger is not null)
                LogDeliveryPersistenceFailure(logger, recipientEmail, exception);
        }
        catch (InvalidOperationException exception)
        {
            if (logger is not null)
                LogDeliveryPersistenceFailure(logger, recipientEmail, exception);
        }
    }
}
