using System.Text.Json;
using Landas.Web.Models.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Landas.Web.Data.Configurations;

public class MapathonConfiguration : IEntityTypeConfiguration<Mapathon>
{
    public void Configure(EntityTypeBuilder<Mapathon> builder)
    {
        builder.Property(m => m.Name).HasMaxLength(80);
        builder.Property(m => m.Description).HasMaxLength(500);
        builder.Property(m => m.AreaCode).HasMaxLength(10);
        builder.Property(m => m.Boundary).HasColumnType("geography");
        builder.Property(m => m.RowVersion).IsRowVersion();
        builder.HasOne(m => m.Area).WithMany().HasForeignKey(m => m.AreaCode).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne(m => m.Organizer).WithMany().HasForeignKey(m => m.OrganizerId).OnDelete(DeleteBehavior.ClientSetNull);
        builder.HasIndex(m => m.EndsAt);
        builder.ToTable(t => t.HasCheckConstraint("CK_Mapathons_Dates", "[StartsAt] < [EndsAt]"));
    }
}

public class StreetTaskConfiguration : IEntityTypeConfiguration<StreetTask>
{
    public void Configure(EntityTypeBuilder<StreetTask> builder)
    {
        builder.Property(t => t.StreetKey).HasMaxLength(64);
        builder.Property(t => t.StreetName).HasMaxLength(200);
        builder.Property(t => t.Line).HasColumnType("geography");
        builder.Property(t => t.RowVersion).IsRowVersion();
        builder.HasOne(t => t.Mapathon).WithMany(m => m.Tasks).HasForeignKey(t => t.MapathonId).OnDelete(DeleteBehavior.Cascade);
        builder.HasIndex(t => new { t.MapathonId, t.StreetKey }).IsUnique();
        builder.HasIndex(t => t.Status);
    }
}

public class StreetCheckConfiguration : IEntityTypeConfiguration<StreetCheck>
{
    public void Configure(EntityTypeBuilder<StreetCheck> builder)
    {
        // The comparer lets EF Core notice when an answer inside the dictionary changes.
        var comparer = new ValueComparer<Dictionary<string, string>>(
            (a, b) => a!.Count == b!.Count && !a.Except(b).Any(),
            answers => answers.Aggregate(0, (hash, pair) => hash ^ HashCode.Combine(pair.Key, pair.Value)),
            answers => new Dictionary<string, string>(answers));
        builder.Property(c => c.Answers)
            .HasMaxLength(500)
            .HasConversion(
                answers => JsonSerializer.Serialize(answers, JsonSerializerOptions.Default),
                json => JsonSerializer.Deserialize<Dictionary<string, string>>(json, JsonSerializerOptions.Default)!,
                comparer);
        builder.HasOne(c => c.StreetTask).WithMany(t => t.Checks).HasForeignKey(c => c.StreetTaskId).OnDelete(DeleteBehavior.Cascade);
        builder.HasOne(c => c.User).WithMany().HasForeignKey(c => c.UserId).OnDelete(DeleteBehavior.ClientSetNull);
        builder.HasIndex(c => new { c.StreetTaskId, c.UserId, c.Kind }).IsUnique().HasFilter("[UserId] IS NOT NULL");
        builder.HasIndex(c => c.ClientId).IsUnique();
    }
}

public class WeatherNoticeConfiguration : IEntityTypeConfiguration<WeatherNotice>
{
    public void Configure(EntityTypeBuilder<WeatherNotice> builder)
    {
        builder.Property(n => n.AreaCode).HasMaxLength(10);
        builder.Property(n => n.Source).HasMaxLength(120);
        builder.Property(n => n.RowVersion).IsRowVersion();
        builder.HasOne(n => n.Area).WithMany().HasForeignKey(n => n.AreaCode).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne(n => n.SetBy).WithMany().HasForeignKey(n => n.SetById).OnDelete(DeleteBehavior.ClientSetNull);
        builder.HasIndex(n => n.Until);
    }
}

public class ActivityLogConfiguration : IEntityTypeConfiguration<ActivityLog>
{
    public void Configure(EntityTypeBuilder<ActivityLog> builder)
    {
        builder.Property(a => a.Action).HasMaxLength(60);
        builder.Property(a => a.Target).HasMaxLength(120);
        builder.Property(a => a.Details).HasMaxLength(2000);
        builder.HasIndex(a => a.At);
        builder.HasIndex(a => new { a.Action, a.At });
    }
}
