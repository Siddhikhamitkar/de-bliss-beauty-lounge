using DeBliss.Domain.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace DeBliss.Infrastructure.Persistence.Configurations.Identity;

public class AppSessionConfiguration : IEntityTypeConfiguration<AppSession>
{
    public void Configure(EntityTypeBuilder<AppSession> builder)
    {
        builder.ToTable("AppSessions");
        builder.HasKey(session => session.Id);

        builder.Property(session => session.TokenHash).HasMaxLength(128).IsRequired();
        builder.Property(session => session.SecurityStamp).HasMaxLength(64);
        builder.Property(session => session.EndReason).HasMaxLength(30);

        builder.HasIndex(session => session.TokenHash).IsUnique();
        builder.HasIndex(session => session.FamilyId);
        builder.HasIndex(session => session.UserId);

        builder.HasOne<User>()
            .WithMany()
            .HasForeignKey(session => session.UserId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}
