using Landas.Web.Models.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Landas.Web.Data.Configurations;

public class ApplicationUserConfiguration : IEntityTypeConfiguration<ApplicationUser>
{
    public void Configure(EntityTypeBuilder<ApplicationUser> builder)
    {
        builder.Property(u => u.DisplayName).HasMaxLength(40);
        builder.Property(u => u.Language).HasMaxLength(3);
        builder.ToTable(t => t.HasCheckConstraint("CK_AspNetUsers_Language", "[Language] IN ('en', 'fil')"));
    }
}

public class RoleGrantConfiguration : IEntityTypeConfiguration<RoleGrant>
{
    public void Configure(EntityTypeBuilder<RoleGrant> builder)
    {
        builder.Property(g => g.AreaCode).HasMaxLength(10);
        builder.HasOne(g => g.User).WithMany().HasForeignKey(g => g.UserId).OnDelete(DeleteBehavior.Cascade);
        builder.HasOne(g => g.Area).WithMany().HasForeignKey(g => g.AreaCode).OnDelete(DeleteBehavior.Restrict);

        // No filter: SQL Server then also refuses a second admin grant, where the area is null.
        builder.HasIndex(g => new { g.UserId, g.Role, g.AreaCode }).IsUnique().HasFilter(null);
        builder.ToTable(t => t.HasCheckConstraint("CK_RoleGrants_Area", "[AreaCode] IS NOT NULL OR [Role] = 'Admin'"));
    }
}

public class RecoveryCodeConfiguration : IEntityTypeConfiguration<RecoveryCode>
{
    public void Configure(EntityTypeBuilder<RecoveryCode> builder)
    {
        builder.Property(c => c.CodeHash).HasMaxLength(64);
        builder.HasIndex(c => c.CodeHash).IsUnique();
        builder.HasOne(c => c.User).WithMany().HasForeignKey(c => c.UserId).OnDelete(DeleteBehavior.Cascade);
    }
}

public class SavedPlaceConfiguration : IEntityTypeConfiguration<SavedPlace>
{
    public void Configure(EntityTypeBuilder<SavedPlace> builder)
    {
        builder.Property(p => p.Name).HasMaxLength(200);
        builder.Property(p => p.AreaName).HasMaxLength(200);
        builder.Property(p => p.Kind).HasMaxLength(40);
        builder.Property(p => p.PlaceId).HasMaxLength(128);
        builder.Property(p => p.Location).HasColumnType("geography");
        builder.Property(p => p.RowVersion).IsRowVersion();
        builder.HasOne(p => p.User).WithMany().HasForeignKey(p => p.UserId).OnDelete(DeleteBehavior.Cascade);
        builder.HasIndex(p => new { p.UserId, p.Shortcut }).IsUnique().HasFilter("[Shortcut] IS NOT NULL");
        builder.HasIndex(p => new { p.UserId, p.UpdatedAt });
    }
}

public class WalkingProfileConfiguration : IEntityTypeConfiguration<WalkingProfile>
{
    public void Configure(EntityTypeBuilder<WalkingProfile> builder)
    {
        builder.Property(p => p.Name).HasMaxLength(32);
        builder.Property(p => p.RowVersion).IsRowVersion();
        builder.HasOne(p => p.User).WithMany().HasForeignKey(p => p.UserId).OnDelete(DeleteBehavior.Cascade);
        builder.HasIndex(p => p.UserId);
        builder.HasIndex(p => new { p.UserId, p.IsActive }).IsUnique().HasFilter("[IsActive] = 1");
        builder.ToTable(t =>
        {
            t.HasCheckConstraint("CK_WalkingProfiles_Incline", "[MaxInclinePermille] BETWEEN 0 AND 1000");
            t.HasCheckConstraint("CK_WalkingProfiles_Width", "[MinWidthCm] BETWEEN 1 AND 1000");
            t.HasCheckConstraint("CK_WalkingProfiles_Kerb", "[MaxKerbMm] BETWEEN 0 AND 1000");
            t.HasCheckConstraint("CK_WalkingProfiles_Speed", "[SpeedMps] BETWEEN 0.1 AND 10");
        });
    }
}

public class UserSettingConfiguration : IEntityTypeConfiguration<UserSetting>
{
    public void Configure(EntityTypeBuilder<UserSetting> builder)
    {
        builder.HasKey(s => s.UserId);
        builder.Property(s => s.RowVersion).IsRowVersion();
        builder.HasOne(s => s.User).WithOne().HasForeignKey<UserSetting>(s => s.UserId).OnDelete(DeleteBehavior.Cascade);
        builder.ToTable(t => t.HasCheckConstraint("CK_UserSettings_TextSize", "[TextSize] BETWEEN 100 AND 200"));
    }
}
