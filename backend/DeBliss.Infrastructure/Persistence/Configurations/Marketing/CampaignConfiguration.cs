using DeBliss.Domain.Marketing;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace DeBliss.Infrastructure.Persistence.Configurations.Marketing;

public class CampaignConfiguration : IEntityTypeConfiguration<Campaign>
{
    public void Configure(EntityTypeBuilder<Campaign> builder)
    {
        builder.ToTable("Campaigns");
        builder.HasKey(campaign => campaign.Id);

        builder.Property(campaign => campaign.Name).HasMaxLength(200).IsRequired();
        builder.Property(campaign => campaign.Description).HasMaxLength(2000);
        builder.Property(campaign => campaign.BannerImageUrl).HasMaxLength(1000);
        builder.Property(campaign => campaign.Type).HasConversion<string>().HasMaxLength(20);
        builder.Property(campaign => campaign.PublishState).HasConversion<string>().HasMaxLength(20);
        builder.Property(campaign => campaign.Theme).HasConversion<string>().HasMaxLength(20);

        // Backs the "what is live now" lookup the customer pages make on every open.
        builder.HasIndex(campaign => new { campaign.PublishState, campaign.StartsAt, campaign.EndsAt });
    }
}
