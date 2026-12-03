using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Ordering.Domain.Customers;
using Ordering.Domain.Orders;

namespace Ordering.Infrastructure.Persistence;

internal sealed class CustomerConfiguration : IEntityTypeConfiguration<Customer>
{
    public void Configure(EntityTypeBuilder<Customer> b)
    {
        b.ToTable("Customers");
        b.HasKey(c => c.Id);
        b.Property(c => c.Id).HasConversion(id => id.Value, v => new CustomerId(v));
        b.Property(c => c.FullName).HasMaxLength(100).IsRequired();
        b.Property(c => c.NationalId).HasConversion(n => n.Value, v => NationalId.Create(v)).HasMaxLength(11).IsRequired();
        b.HasIndex(c => c.NationalId).IsUnique();
        b.Property(c => c.Phone).HasConversion(p => p.Value, v => PhoneNumber.Create(v)).HasMaxLength(13).IsRequired();
        b.Property(c => c.Email).HasMaxLength(254).IsRequired();
        b.Ignore(c => c.DomainEvents);
    }
}

internal sealed class OrderConfiguration : IEntityTypeConfiguration<Order>
{
    public void Configure(EntityTypeBuilder<Order> b)
    {
        b.ToTable("Orders");
        b.HasKey(o => o.Id);
        b.Property(o => o.Id).HasConversion(id => id.Value, v => new OrderId(v));
        b.Property(o => o.CustomerId).HasConversion(id => id.Value, v => new CustomerId(v));
        b.HasIndex(o => new { o.CustomerId, o.PlacedAtUtc });
        b.HasOne<Customer>().WithMany().HasForeignKey(o => o.CustomerId).OnDelete(DeleteBehavior.Restrict);

        b.Property(o => o.Status).HasConversion<string>().HasMaxLength(20);
        b.Property(o => o.TrackingNumber).HasMaxLength(50);
        b.Property(o => o.CancellationReason).HasMaxLength(500);

        // Value objects are stored as columns of the owner table.
        b.OwnsOne(o => o.ShippingAddress, a =>
        {
            a.Property(x => x.City).HasColumnName("ShippingCity").HasMaxLength(50);
            a.Property(x => x.District).HasColumnName("ShippingDistrict").HasMaxLength(50);
            a.Property(x => x.Street).HasColumnName("ShippingStreet").HasMaxLength(200);
            a.Property(x => x.PostalCode).HasColumnName("ShippingPostalCode").HasMaxLength(5);
        });
        b.OwnsOne(o => o.Total, m =>
        {
            m.Property(x => x.Amount).HasColumnName("TotalAmount").HasPrecision(18, 2);
            m.Property(x => x.Currency).HasColumnName("Currency").HasMaxLength(3);
        });

        // Order lines are part of the aggregate: owned, always loaded with the order.
        b.OwnsMany(o => o.Lines, l =>
        {
            l.ToTable("OrderLines");
            l.WithOwner().HasForeignKey("OrderId");
            l.HasKey(x => x.Id);
            l.Property(x => x.ProductCode).HasMaxLength(50);
            l.Property(x => x.ProductName).HasMaxLength(200);
            l.OwnsOne(x => x.UnitPrice, m =>
            {
                m.Property(x => x.Amount).HasColumnName("UnitPrice").HasPrecision(18, 2);
                m.Property(x => x.Currency).HasColumnName("Currency").HasMaxLength(3);
            });
            l.Ignore(x => x.LineTotal);
        });
        b.Navigation(o => o.Lines).UsePropertyAccessMode(PropertyAccessMode.Field);
        b.Ignore(o => o.DomainEvents);
    }
}
