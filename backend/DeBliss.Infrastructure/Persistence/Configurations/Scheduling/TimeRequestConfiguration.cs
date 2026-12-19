using DeBliss.Domain.Customers;
using DeBliss.Domain.Scheduling;
using DeBliss.Domain.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace DeBliss.Infrastructure.Persistence.Configurations.Scheduling;

public class TimeRequestConfiguration : IEntityTypeConfiguration<TimeRequest>
{
    public void Configure(EntityTypeBuilder<TimeRequest> builder)
    {
        builder.ToTable("TimeRequests");
        builder.HasKey(request => request.Id);

        builder.Property(request => request.ServiceNameSnapshot).HasMaxLength(200).IsRequired();
        builder.Property(request => request.Note).HasMaxLength(300);
        builder.Property(request => request.ReplyMessage).HasMaxLength(300);
        builder.Property(request => request.Status).HasConversion<string>().HasMaxLength(20).IsRequired();

        builder.HasIndex(request => new { request.Status, request.ExpiresAt });
        builder.HasIndex(request => request.CustomerId);

        builder.HasOne<Customer>()
            .WithMany()
            .HasForeignKey(request => request.CustomerId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<Service>()
            .WithMany()
            .HasForeignKey(request => request.ServiceId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<Appointment>()
            .WithMany()
            .HasForeignKey(request => request.AppointmentId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
