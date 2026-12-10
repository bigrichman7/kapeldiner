namespace KapeldinerService.Domain.Events;

public sealed class QuotaTemplateItem
{
    private QuotaTemplateItem() { }

    public QuotaTemplateItem(Guid templateId, Guid userId, int availableSeats)
    {
        TemplateId = templateId;
        UserId = userId;
        AvailableSeats = availableSeats;
    }

    public Guid TemplateId { get; private set; }

    public Guid UserId { get; private set; }

    public int AvailableSeats { get; private set; }

    public QuotaTemplate Template { get; private set; } = null!;

    public void ChangeAvailableSeats(int availableSeats) => AvailableSeats = availableSeats;
}
