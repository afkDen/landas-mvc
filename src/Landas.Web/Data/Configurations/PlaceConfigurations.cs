using Landas.Web.Models.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Landas.Web.Data.Configurations;

public class AreaConfiguration : IEntityTypeConfiguration<Area>
{
    public void Configure(EntityTypeBuilder<Area> builder)
    {
        builder.HasKey(a => a.Code);
        builder.Property(a => a.Code).HasMaxLength(10);
        builder.Property(a => a.ParentCode).HasMaxLength(10);
        builder.Property(a => a.Name).HasMaxLength(120);
        builder.Property(a => a.Boundary).HasColumnType("geography");
        builder.Property(a => a.RowVersion).IsRowVersion();
        builder.HasOne(a => a.Parent).WithMany().HasForeignKey(a => a.ParentCode).OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(a => a.Name);
    }
}

public class StationConfiguration : IEntityTypeConfiguration<Station>
{
    public void Configure(EntityTypeBuilder<Station> builder)
    {
        builder.Property(s => s.Slug).HasMaxLength(80);
        builder.Property(s => s.Line).HasMaxLength(20);
        builder.Property(s => s.LineName).HasMaxLength(40);
        builder.Property(s => s.Name).HasMaxLength(120);
        builder.Property(s => s.OtherNames).HasMaxLength(200);
        builder.Property(s => s.OsmRef).HasMaxLength(20);
        builder.Property(s => s.AreaCode).HasMaxLength(10);
        builder.Property(s => s.Location).HasColumnType("geography");
        builder.HasOne(s => s.Area).WithMany().HasForeignKey(s => s.AreaCode).OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(s => s.Slug).IsUnique();
        builder.HasIndex(s => new { s.Line, s.Order });
    }
}

public class FacilityConfiguration : IEntityTypeConfiguration<Facility>
{
    public void Configure(EntityTypeBuilder<Facility> builder)
    {
        builder.Property(f => f.Key).HasMaxLength(120);
        builder.Property(f => f.Label).HasMaxLength(120);
        builder.Property(f => f.RowVersion).IsRowVersion();
        builder.HasOne(f => f.Station).WithMany(s => s.Facilities).HasForeignKey(f => f.StationId).OnDelete(DeleteBehavior.Cascade);
        builder.HasOne(f => f.UpdatedBy).WithMany().HasForeignKey(f => f.UpdatedById).OnDelete(DeleteBehavior.ClientSetNull);
        builder.HasIndex(f => f.Key).IsUnique();
        builder.ToTable(t => t.HasCheckConstraint("CK_Facilities_Planned", "[PlannedFrom] < [PlannedUntil]"));
    }
}

public class VenueConfiguration : IEntityTypeConfiguration<Venue>
{
    public void Configure(EntityTypeBuilder<Venue> builder)
    {
        builder.Property(v => v.OsmRef).HasMaxLength(20);
        builder.Property(v => v.Name).HasMaxLength(200);
        builder.Property(v => v.HoursOverride).HasMaxLength(200);
        builder.Property(v => v.AreaCode).HasMaxLength(10);
        builder.Property(v => v.AccessibleEntrance).HasColumnType("geography");
        builder.Property(v => v.RowVersion).IsRowVersion();
        builder.HasOne(v => v.Area).WithMany().HasForeignKey(v => v.AreaCode).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne(v => v.UpdatedBy).WithMany().HasForeignKey(v => v.UpdatedById).OnDelete(DeleteBehavior.ClientSetNull);
        builder.HasIndex(v => v.OsmRef).IsUnique();
    }
}
