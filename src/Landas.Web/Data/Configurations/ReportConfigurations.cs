using Landas.Web.Models.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.EntityFrameworkCore.ValueGeneration;

namespace Landas.Web.Data.Configurations;

public class ProblemKindConfiguration : IEntityTypeConfiguration<ProblemKind>
{
    public void Configure(EntityTypeBuilder<ProblemKind> builder)
    {
        builder.HasKey(k => k.Code);
        builder.Property(k => k.Code).HasMaxLength(40);
        builder.Property(k => k.NameEn).HasMaxLength(60);
        builder.Property(k => k.NameFil).HasMaxLength(60);
        builder.Property(k => k.HintEn).HasMaxLength(200);
        builder.Property(k => k.HintFil).HasMaxLength(200);
        builder.Property(k => k.Icon).HasMaxLength(60);
        builder.Property(k => k.RowVersion).IsRowVersion();
        builder.ToTable(t => t.HasCheckConstraint("CK_ProblemKinds_Lifespan",
            "([Tier] = 'Temporary' AND [LifespanHours] IS NOT NULL AND [LifespanHours] BETWEEN 1 AND 720) "
            + "OR ([Tier] = 'Permanent' AND [LifespanHours] IS NULL)"));
    }
}

/// <remarks>
/// SQL Server allows only one automatic delete path between two tables. Links to a person are therefore cleared by
/// <c>AccountService.DeleteAsync</c>, not by the database.
/// </remarks>
public class ReportConfiguration : IEntityTypeConfiguration<Report>
{
    public void Configure(EntityTypeBuilder<Report> builder)
    {
        // Random, because the usual ids for SQL Server go up and would tell which report came first.
        builder.Property(r => r.Id).HasValueGenerator<GuidValueGenerator>();
        builder.Property(r => r.KindCode).HasMaxLength(40);
        builder.Property(r => r.AreaCode).HasMaxLength(10);
        builder.Property(r => r.StreetKey).HasMaxLength(64);
        builder.Property(r => r.Note).HasMaxLength(500);
        builder.Property(r => r.Location).HasColumnType("geography");
        builder.Property(r => r.PublicLocation).HasColumnType("geography");
        builder.Property(r => r.RowVersion).IsRowVersion();
        builder.HasOne(r => r.Reporter).WithMany().HasForeignKey(r => r.ReporterId).OnDelete(DeleteBehavior.ClientSetNull);
        builder.HasOne(r => r.Kind).WithMany().HasForeignKey(r => r.KindCode).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne(r => r.Area).WithMany().HasForeignKey(r => r.AreaCode).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne(r => r.MergedInto).WithMany().HasForeignKey(r => r.MergedIntoId).OnDelete(DeleteBehavior.ClientSetNull);
        builder.HasIndex(r => new { r.ReporterId, r.CreatedAt });
        builder.HasIndex(r => new { r.AreaCode, r.Status });
        builder.HasIndex(r => new { r.Status, r.CreatedAt });
        builder.HasIndex(r => r.SubmissionKey).IsUnique();
        builder.ToTable(t => t.HasCheckConstraint("CK_Reports_Expires", "[Tier] = 'Permanent' OR [ExpiresAt] IS NOT NULL"));
    }
}

public class ReportVoteConfiguration : IEntityTypeConfiguration<ReportVote>
{
    public void Configure(EntityTypeBuilder<ReportVote> builder)
    {
        builder.HasOne(v => v.Report).WithMany(r => r.Votes).HasForeignKey(v => v.ReportId).OnDelete(DeleteBehavior.Cascade);
        builder.HasOne(v => v.User).WithMany().HasForeignKey(v => v.UserId).OnDelete(DeleteBehavior.ClientSetNull);
        builder.HasIndex(v => new { v.ReportId, v.UserId }).IsUnique().HasFilter("[UserId] IS NOT NULL");
    }
}

public class ReportPhotoConfiguration : IEntityTypeConfiguration<ReportPhoto>
{
    public void Configure(EntityTypeBuilder<ReportPhoto> builder)
    {
        builder.Property(p => p.Id).HasValueGenerator<GuidValueGenerator>();
        builder.Property(p => p.ContentType).HasMaxLength(20);
        builder.Property(p => p.RowVersion).IsRowVersion();
        builder.HasOne(p => p.Report).WithOne(r => r.Photo).HasForeignKey<ReportPhoto>(p => p.ReportId).OnDelete(DeleteBehavior.Cascade);
        builder.HasOne(p => p.UploadedBy).WithMany().HasForeignKey(p => p.UploadedById).OnDelete(DeleteBehavior.ClientSetNull);
        builder.HasIndex(p => new { p.Status, p.CreatedAt });
        builder.ToTable(t => t.HasCheckConstraint("CK_ReportPhotos_Size", $"DATALENGTH([Content]) BETWEEN 1 AND {ReportPhoto.MaxBytes}"));
    }
}

public class PhotoFlagConfiguration : IEntityTypeConfiguration<PhotoFlag>
{
    public void Configure(EntityTypeBuilder<PhotoFlag> builder)
    {
        builder.HasOne(f => f.Photo).WithMany(p => p.Flags).HasForeignKey(f => f.PhotoId).OnDelete(DeleteBehavior.Cascade);
        builder.HasOne(f => f.User).WithMany().HasForeignKey(f => f.UserId).OnDelete(DeleteBehavior.Cascade);
        builder.HasIndex(f => new { f.PhotoId, f.UserId }).IsUnique();
    }
}

public class RepairConfiguration : IEntityTypeConfiguration<Repair>
{
    public void Configure(EntityTypeBuilder<Repair> builder)
    {
        builder.Property(r => r.AreaCode).HasMaxLength(10);
        builder.Property(r => r.Note).HasMaxLength(500);
        builder.Property(r => r.RowVersion).IsRowVersion();
        builder.HasOne(r => r.Report).WithOne(r => r.Repair).HasForeignKey<Repair>(r => r.ReportId).OnDelete(DeleteBehavior.Cascade);
        builder.HasOne(r => r.Area).WithMany().HasForeignKey(r => r.AreaCode).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne(r => r.Officer).WithMany().HasForeignKey(r => r.OfficerId).OnDelete(DeleteBehavior.ClientSetNull);
        builder.HasIndex(r => new { r.AreaCode, r.Status });
    }
}

public class RepairUpdateConfiguration : IEntityTypeConfiguration<RepairUpdate>
{
    public void Configure(EntityTypeBuilder<RepairUpdate> builder)
    {
        builder.Property(u => u.Note).HasMaxLength(500);
        builder.HasOne(u => u.Repair).WithMany(r => r.Updates).HasForeignKey(u => u.RepairId).OnDelete(DeleteBehavior.Cascade);
        builder.HasOne(u => u.Officer).WithMany().HasForeignKey(u => u.OfficerId).OnDelete(DeleteBehavior.ClientSetNull);
        builder.HasIndex(u => new { u.RepairId, u.CreatedAt });
    }
}
