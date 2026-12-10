using DeBliss.Domain.Notifications.Push;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace DeBliss.Infrastructure.Persistence.Configurations.Notifications;

public class PushDeviceConfiguration : IEntityTypeConfiguration<PushDevice>
{
    public void Configure(EntityTypeBuilder<PushDevice> builder)
    {
        builder.ToTable("PushDevices");
        builder.HasKey(device => device.Id);

        builder.Property(device => device.Token).HasMaxLength(200).IsRequired();
        builder.Property(device => device.InstallationId).HasMaxLength(64);
        builder.Property(device => device.Platform).HasConversion<string>().HasMaxLength(20);
        builder.Property(device => device.AppVersion).HasMaxLength(40);
        builder.Property(device => device.DeactivationReason).HasMaxLength(60);

        // One row per token: a phone that switches accounts moves its row.
        builder.HasIndex(device => device.Token).IsUnique();
        builder.HasIndex(device => new { device.CustomerId, device.IsActive });
        builder.HasIndex(device => device.InstallationId);

        builder.HasOne(device => device.Customer)
            .WithMany()
            .HasForeignKey(device => device.CustomerId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}

public class CustomerPushPreferencesConfiguration : IEntityTypeConfiguration<CustomerPushPreferences>
{
    public void Configure(EntityTypeBuilder<CustomerPushPreferences> builder)
    {
        builder.ToTable("CustomerPushPreferences");
        builder.HasKey(preferences => preferences.Id);

        builder.HasIndex(preferences => preferences.CustomerId).IsUnique();

        builder.HasOne(preferences => preferences.Customer)
            .WithMany()
            .HasForeignKey(preferences => preferences.CustomerId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}

public class PushNotificationConfiguration : IEntityTypeConfiguration<PushNotification>
{
    public void Configure(EntityTypeBuilder<PushNotification> builder)
    {
        builder.ToTable("PushNotifications");
        builder.HasKey(notification => notification.Id);

        builder.Property(notification => notification.Title).HasMaxLength(100).IsRequired();
        builder.Property(notification => notification.Message).HasMaxLength(300).IsRequired();
        builder.Property(notification => notification.ImageUrl).HasMaxLength(500);
        builder.Property(notification => notification.Topic).HasConversion<string>().HasMaxLength(40);
        builder.Property(notification => notification.AudienceKind).HasConversion<string>().HasMaxLength(40);
        builder.Property(notification => notification.AudienceCategoryIds).HasMaxLength(2000);
        builder.Property(notification => notification.LinkTarget).HasConversion<string>().HasMaxLength(30);
        builder.Property(notification => notification.Status).HasConversion<string>().HasMaxLength(30);
        builder.Property(notification => notification.FailureReason).HasMaxLength(500);
        builder.Property(notification => notification.ClaimedBy).HasMaxLength(100);

        builder.Ignore(notification => notification.Category);

        builder.HasIndex(notification => new { notification.Status, notification.ScheduledFor });
        builder.HasIndex(notification => notification.CampaignId);

        builder.HasOne(notification => notification.Campaign)
            .WithMany()
            .HasForeignKey(notification => notification.CampaignId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(notification => notification.CampaignOffer)
            .WithMany()
            .HasForeignKey(notification => notification.CampaignOfferId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(notification => notification.CreatedByUser)
            .WithMany()
            .HasForeignKey(notification => notification.CreatedByUserId)
            .OnDelete(DeleteBehavior.SetNull);
    }
}

public class PushDeliveryConfiguration : IEntityTypeConfiguration<PushDelivery>
{
    public void Configure(EntityTypeBuilder<PushDelivery> builder)
    {
        builder.ToTable("PushDeliveries");
        builder.HasKey(delivery => delivery.Id);

        builder.Property(delivery => delivery.Status).HasConversion<string>().HasMaxLength(20);
        builder.Property(delivery => delivery.TicketId).HasMaxLength(100);
        builder.Property(delivery => delivery.ErrorCode).HasMaxLength(60);
        builder.Property(delivery => delivery.ErrorMessage).HasMaxLength(500);

        // The duplicate-send guard: one real delivery per notification and device.
        builder.HasIndex(delivery => new { delivery.NotificationId, delivery.DeviceId })
            .IsUnique()
            .HasFilter("[IsTest] = 0");

        builder.HasIndex(delivery => new { delivery.NotificationId, delivery.Status });
        builder.HasIndex(delivery => new { delivery.Status, delivery.ReceiptCheckedAt });
        builder.HasIndex(delivery => delivery.CustomerId);

        builder.HasOne(delivery => delivery.Notification)
            .WithMany(notification => notification.Deliveries)
            .HasForeignKey(delivery => delivery.NotificationId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasOne(delivery => delivery.Device)
            .WithMany()
            .HasForeignKey(delivery => delivery.DeviceId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
