using KapeldinerService.Domain.Events;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace KapeldinerService.Infrastructure.Postgres.Configurations;

public sealed class QuotaTemplateConfiguration : IEntityTypeConfiguration<QuotaTemplate>
{
    public void Configure(EntityTypeBuilder<QuotaTemplate> builder)
    {
        builder.ToTable("quota_template");
        builder.HasKey(template => template.Id).HasName("pk_quota_template");
        builder.Property(template => template.Id).HasColumnName("id");
        builder.Property(template => template.Name).HasColumnName("name").HasMaxLength(100).IsRequired();
        builder.HasIndex(template => template.Name).IsUnique().HasDatabaseName("ux_quota_template_name");
        builder.HasMany(template => template.Items)
            .WithOne(item => item.Template)
            .HasForeignKey(item => item.TemplateId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}
