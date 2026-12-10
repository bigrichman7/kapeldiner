using KapeldinerService.Domain.Events;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace KapeldinerService.Infrastructure.Postgres.Configurations;

public sealed class EmailDeliveryLogConfiguration : IEntityTypeConfiguration<EmailDeliveryLog>
{
    public void Configure(EntityTypeBuilder<EmailDeliveryLog> builder)
    {
        builder.ToTable("email_delivery_log");
        builder.HasKey(log => log.Id).HasName("pk_email_delivery_log");
        builder.Property(log => log.Id).HasColumnName("id");
        builder.Property(log => log.RecipientName).HasColumnName("recipient_name").HasMaxLength(100).IsRequired();
        builder.Property(log => log.RecipientEmail).HasColumnName("recipient_email").HasMaxLength(254).IsRequired();
        builder.Property(log => log.Subject).HasColumnName("subject").HasMaxLength(200).IsRequired();
        builder.Property(log => log.Succeeded).HasColumnName("succeeded").IsRequired();
        builder.Property(log => log.SentAtUtc).HasColumnName("sent_at_utc").IsRequired();
        builder.Property(log => log.ErrorMessage).HasColumnName("error_message").HasMaxLength(1000);
        builder.HasIndex(log => log.SentAtUtc).HasDatabaseName("ix_email_delivery_log_sent_at_utc");
    }
}
