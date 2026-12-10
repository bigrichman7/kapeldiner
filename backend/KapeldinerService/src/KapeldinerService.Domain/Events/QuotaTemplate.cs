namespace KapeldinerService.Domain.Events;

public sealed class QuotaTemplate
{
    private QuotaTemplate() { }

    public QuotaTemplate(Guid id, string name)
    {
        Id = id;
        Name = name;
    }

    public Guid Id { get; private set; }

    public string Name { get; private set; } = null!;

    public ICollection<QuotaTemplateItem> Items { get; private set; } = new HashSet<QuotaTemplateItem>();

    public void Rename(string name) => Name = name;

    public void ReplaceItems(IEnumerable<QuotaTemplateItem> items)
    {
        Items.Clear();
        foreach (QuotaTemplateItem item in items)
            Items.Add(item);
    }
}
