using System.Globalization;
using System.Net;
using System.Net.Mail;
using System.Text;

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

public sealed class SmtpUserEmailSender(IConfiguration configuration) : IUserEmailSender
{
    public async Task<EmailSendResult> SendCredentialsAsync(
        string email,
        string name,
        string login,
        string password,
        CancellationToken cancellationToken)
    {
        UserEmailTemplate template = UserEmailTemplates.Credentials(name, login, password);
        return await SendAsync(email, template.Subject, template.Body, cancellationToken);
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

        return SendAsync(email, "Новый пароль для Капельдинера", body, cancellationToken);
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
        return SendAsync(email, template.Subject, template.Body, cancellationToken, htmlBody: template.HtmlBody);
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
        return SendAsync(email, template.Subject, template.Body, cancellationToken, htmlBody: template.HtmlBody);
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
        return SendAsync(email, template.Subject, template.Body, cancellationToken, htmlBody: template.HtmlBody);
    }

    public Task<EmailSendResult> SendEventAccessRemovedAsync(
        string email,
        string name,
        string eventTitle,
        DateTimeOffset startAt,
        CancellationToken cancellationToken)
    {
        UserEmailTemplate template = UserEmailTemplates.EventAccessRemoved(name, eventTitle, startAt);
        return SendAsync(email, template.Subject, template.Body, cancellationToken, htmlBody: template.HtmlBody);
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
        return SendAsync(email, template.Subject, template.Body, cancellationToken, htmlBody: template.HtmlBody);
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
            template.Subject,
            template.Body,
            cancellationToken,
            pdfAttachment: pdf,
            htmlBody: template.HtmlBody);
    }

    private async Task<EmailSendResult> SendAsync(
        string email,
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
            return EmailSendResult.NotConfigured;
        }

        if (!int.TryParse(configuration["Email:Smtp:Port"], NumberStyles.None, CultureInfo.InvariantCulture, out int port)
            || port is < 1 or > 65535)
        {
            return EmailSendResult.NotConfigured;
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
            return EmailSendResult.NotConfigured;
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
            return EmailSendResult.Sent;
        }
        catch (SmtpException)
        {
            return EmailSendResult.Failed;
        }
    }
}
