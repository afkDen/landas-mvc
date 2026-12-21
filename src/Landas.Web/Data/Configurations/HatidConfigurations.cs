using Landas.Web.Models.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Landas.Web.Data.Configurations;

internal static class HatidColumns
{
    /// <summary>"aB" and "AB" are different share ids, which SQL Server's default collation would treat as one.</summary>
    public const string CaseSensitive = "Latin1_General_100_BIN2";
}

public class HatidShareConfiguration : IEntityTypeConfiguration<HatidShare>
{
    public void Configure(EntityTypeBuilder<HatidShare> builder)
    {
        builder.Property(s => s.Id).HasMaxLength(22).IsUnicode(false).UseCollation(HatidColumns.CaseSensitive);
        builder.Property(s => s.WriteTokenHash).HasMaxLength(64);
        builder.Property(s => s.Ciphertext).HasMaxLength(2800);
        builder.Property(s => s.Iv).HasMaxLength(40);
        builder.Property(s => s.NameCiphertext).HasMaxLength(600);
        builder.Property(s => s.RowVersion).IsRowVersion();
        builder.HasOne(s => s.Owner).WithMany().HasForeignKey(s => s.OwnerId).OnDelete(DeleteBehavior.Cascade);
        builder.HasIndex(s => s.ExpiresAt);
        builder.ToTable(t =>
        {
            t.HasCheckConstraint("CK_HatidShares_Id", "LEN([Id]) = 22");
            t.HasCheckConstraint("CK_HatidShares_12Hours", "[ExpiresAt] <= DATEADD(hour, 12, [CreatedAt])");
            t.HasCheckConstraint("CK_HatidShares_Route", "LEN([RouteCiphertext]) <= 44000");
        });
    }
}

public class HatidSubscriberConfiguration : IEntityTypeConfiguration<HatidSubscriber>
{
    public void Configure(EntityTypeBuilder<HatidSubscriber> builder)
    {
        // Plain ASCII, because a SQL Server index key may not be longer than 1700 bytes.
        builder.Property(s => s.Endpoint).HasMaxLength(1024).IsUnicode(false).UseCollation(HatidColumns.CaseSensitive);
        builder.Property(s => s.ShareId).HasMaxLength(22).IsUnicode(false).UseCollation(HatidColumns.CaseSensitive);
        builder.Property(s => s.P256dh).HasMaxLength(200);
        builder.Property(s => s.Auth).HasMaxLength(100);
        builder.HasOne(s => s.Share).WithMany(s => s.Subscribers).HasForeignKey(s => s.ShareId).OnDelete(DeleteBehavior.Cascade);
        builder.HasIndex(s => new { s.ShareId, s.Endpoint }).IsUnique();
        builder.ToTable(t => t.HasCheckConstraint("CK_HatidSubscribers_Https", "[Endpoint] LIKE 'https://%'"));
    }
}

public class HatidEndedConfiguration : IEntityTypeConfiguration<HatidEnded>
{
    public void Configure(EntityTypeBuilder<HatidEnded> builder)
    {
        builder.ToTable("HatidEnded", t =>
        {
            t.HasCheckConstraint("CK_HatidEnded_Id", "LEN([Id]) = 22");
            t.HasCheckConstraint("CK_HatidEnded_24Hours", "[PurgeAt] <= DATEADD(hour, 24, [EndedAt])");
        });
        builder.Property(e => e.Id).HasMaxLength(22).IsUnicode(false).UseCollation(HatidColumns.CaseSensitive);
        builder.Property(e => e.NameCiphertext).HasMaxLength(600);
        builder.HasIndex(e => e.PurgeAt);
    }
}
