using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Sergin.MeterMinder.Connector.Infrastructure.Data.CosemObjects;

/// <summary>
/// <c>cn.cosem_object</c>, a plain table like <c>cn.cosem_request</c>. No foreign key to the profile: profiles are soft deleted,
/// never removed. An object is its profile, its logical name and its class.
/// </summary>
internal sealed class CosemObjectEntityTypeConfiguration : IEntityTypeConfiguration<CosemObjectRecord>
{
    public void Configure(EntityTypeBuilder<CosemObjectRecord> builder)
    {
        builder.ToTable("cosem_object");

        builder.HasKey(o => new { o.DeviceProfileId, o.Obis, o.ClassId });

        builder.Property(o => o.Obis).IsRequired();
        builder.Property(o => o.AttributeAccess).HasColumnType("jsonb").IsRequired();
        builder.Property(o => o.MethodAccess).HasColumnType("jsonb").IsRequired();
        builder.Property(o => o.ReadAtUtc).IsRequired();
    }
}
