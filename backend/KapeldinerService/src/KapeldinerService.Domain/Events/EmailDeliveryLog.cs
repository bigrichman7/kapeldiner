namespace KapeldinerService.Domain.Events;

public sealed class EmailDeliveryLog
{
    private EmailDeliveryLog() { }

    public EmailDeliveryLog(
        string recipientName,
        string recipientEmail,
        string subject,
        bool succeeded,
        DateTime sentAtUtc,
        string? errorMessage)
    {
        Id = Guid.NewGuid();
        RecipientName = recipientName;
        RecipientEmail = recipientEmail;
        Subject = subject;
        Succeeded = succeeded;
        SentAtUtc = sentAtUtc;
        ErrorMessage = errorMessage;
    }

    public Guid Id { get; private set; }
    public string RecipientName { get; private set; } = null!;
    public string RecipientEmail { get; private set; } = null!;
    public string Subject { get; private set; } = null!;
    public bool Succeeded { get; private set; }
    public DateTime SentAtUtc { get; private set; }
    public string? ErrorMessage { get; private set; }
}
