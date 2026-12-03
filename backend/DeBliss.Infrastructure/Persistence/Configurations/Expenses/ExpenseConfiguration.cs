using DeBliss.Domain.Expenses;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace DeBliss.Infrastructure.Persistence.Configurations.Expenses;

public class ExpenseConfiguration : IEntityTypeConfiguration<Expense>
{
    public void Configure(EntityTypeBuilder<Expense> builder)
    {
        builder.ToTable("Expenses", table =>
            table.HasCheckConstraint("CK_Expenses_Amount", "[Amount] > 0"));
        builder.HasKey(expense => expense.Id);

        builder.Property(expense => expense.Name).HasMaxLength(200).IsRequired();
        builder.Property(expense => expense.Amount).HasPrecision(18, 2);

        builder.HasOne(expense => expense.CreatedByUser)
            .WithMany()
            .HasForeignKey(expense => expense.CreatedByUserId)
            .OnDelete(DeleteBehavior.SetNull);

        // The daily cash report reads one salon day at a time.
        builder.HasIndex(expense => expense.ExpenseDate);
    }
}
