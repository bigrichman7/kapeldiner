using KapeldinerService.Domain.Events;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace KapeldinerService.Infrastructure.Postgres.Configurations;

public sealed class QuotaTemplateItemConfiguration : IEntityTypeConfiguration<QuotaTemplateItem>
{
    public void Configure(EntityTypeBuilder<QuotaTemplateItem> builder)
    {
        builder.ToTable("quota_template_item");
        builder.HasKey(item => new { item.TemplateId, item.UserId }).HasName("pk_quota_template_item");
        builder.Property(item => item.TemplateId).HasColumnName("template_id");
        builder.Property(item => item.UserId).HasColumnName("user_id").IsRequired();
        builder.Property(item => item.AvailableSeats).HasColumnName("available_seats").IsRequired();
    }
}
