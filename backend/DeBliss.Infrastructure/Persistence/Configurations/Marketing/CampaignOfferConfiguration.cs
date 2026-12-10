using DeBliss.Domain.Marketing;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace DeBliss.Infrastructure.Persistence.Configurations.Marketing;

public class CampaignOfferConfiguration : IEntityTypeConfiguration<CampaignOffer>
{
    public void Configure(EntityTypeBuilder<CampaignOffer> builder)
    {
        builder.ToTable("CampaignOffers");
        builder.HasKey(offer => offer.Id);

        builder.Property(offer => offer.Title).HasMaxLength(200).IsRequired();
        builder.Property(offer => offer.Description).HasMaxLength(2000);
        builder.Property(offer => offer.ImageUrl).HasMaxLength(1000);
        builder.Property(offer => offer.Terms).HasMaxLength(4000);
        builder.Property(offer => offer.OriginalPrice).HasPrecision(18, 2);
        builder.Property(offer => offer.PromoPrice).HasPrecision(18, 2);
        builder.Property(offer => offer.Section).HasConversion<string>().HasMaxLength(20);
        builder.Property(offer => offer.AvailabilityMode).HasConversion<string>().HasMaxLength(20);
        builder.Property(offer => offer.EligibleDays).HasConversion<int>();

        builder.Ignore(offer => offer.DiscountPercent);
        builder.Ignore(offer => offer.EffectiveValidFrom);
        builder.Ignore(offer => offer.EffectiveValidUntil);

        // Offers live and die with their campaign row; campaigns are archived,
        // never deleted, so the cascade only matters for an unused draft.
        builder.HasOne(offer => offer.Campaign)
            .WithMany(campaign => campaign.Offers)
            .HasForeignKey(offer => offer.CampaignId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasOne(offer => offer.Service)
            .WithMany()
            .HasForeignKey(offer => offer.ServiceId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(offer => new { offer.CampaignId, offer.Section, offer.DisplayOrder });
    }
}

public class CampaignOfferStaffConfiguration : IEntityTypeConfiguration<CampaignOfferStaff>
{
    public void Configure(EntityTypeBuilder<CampaignOfferStaff> builder)
    {
        builder.ToTable("CampaignOfferStaff");
        builder.HasKey(link => new { link.CampaignOfferId, link.StaffId });

        builder.HasOne(link => link.CampaignOffer)
            .WithMany(offer => offer.Staff)
            .HasForeignKey(link => link.CampaignOfferId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasOne(link => link.Staff)
            .WithMany()
            .HasForeignKey(link => link.StaffId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}

public class CampaignOfferDateConfiguration : IEntityTypeConfiguration<CampaignOfferDate>
{
    public void Configure(EntityTypeBuilder<CampaignOfferDate> builder)
    {
        builder.ToTable("CampaignOfferDates");
        builder.HasKey(row => new { row.CampaignOfferId, row.Date });

        builder.HasOne(row => row.CampaignOffer)
            .WithMany(offer => offer.Dates)
            .HasForeignKey(row => row.CampaignOfferId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}

public class CampaignOfferReservedSlotConfiguration : IEntityTypeConfiguration<CampaignOfferReservedSlot>
{
    public void Configure(EntityTypeBuilder<CampaignOfferReservedSlot> builder)
    {
        builder.ToTable("CampaignOfferReservedSlots");
        builder.HasKey(slot => slot.Id);

        builder.HasOne(slot => slot.CampaignOffer)
            .WithMany(offer => offer.ReservedSlots)
            .HasForeignKey(slot => slot.CampaignOfferId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasOne(slot => slot.Staff)
            .WithMany()
            .HasForeignKey(slot => slot.StaffId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(slot => new { slot.CampaignOfferId, slot.StartsAt });
    }
}
