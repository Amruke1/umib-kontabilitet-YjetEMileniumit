using Microsoft.AspNetCore.DataProtection.EntityFrameworkCore;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using MiniERP.Models;

namespace MiniERP.Data;

public sealed class AuthDbContext(DbContextOptions<AuthDbContext> options)
    : IdentityDbContext<ApplicationUser, IdentityRole<int>, int>(options), IDataProtectionKeyContext
{
    public DbSet<DataProtectionKey> DataProtectionKeys { get; set; } = null!;
    public DbSet<BusinessProfile> BusinessProfiles => Set<BusinessProfile>();

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);
        builder.HasDefaultSchema("auth");
        builder.Entity<BusinessProfile>(business =>
        {
            business.ToTable("business_profile", table =>
                table.HasCheckConstraint("business_profile_single_installation", "\"Id\" = 1"));
            business.HasKey(value => value.WorkspaceId);
            business.Property(value => value.WorkspaceId).ValueGeneratedNever();
            business.Property(value => value.Id).ValueGeneratedNever();
            business.Property(value => value.Name).HasMaxLength(150).IsRequired();
            business.Property(value => value.RegistrationNumber).HasMaxLength(50);
            business.Property(value => value.VatNumber).HasMaxLength(50);
            business.Property(value => value.Email).HasMaxLength(254);
            business.Property(value => value.Phone).HasMaxLength(30);
            business.Property(value => value.Address).HasMaxLength(300);
        });
        builder.Entity<ApplicationUser>().ToTable("users");
        builder.Entity<ApplicationUser>().Property(user => user.DisplayName).HasMaxLength(100).IsRequired();
        builder.Entity<ApplicationUser>().HasIndex(user => user.WorkspaceId);
        builder.Entity<ApplicationUser>().Property(user => user.WorkspaceId).HasDefaultValue(Guid.Empty);
        builder.Entity<IdentityRole<int>>().ToTable("roles");
        builder.Entity<IdentityUserRole<int>>().ToTable("user_roles");
        builder.Entity<IdentityUserClaim<int>>().ToTable("user_claims");
        builder.Entity<IdentityUserLogin<int>>().ToTable("user_logins");
        builder.Entity<IdentityUserToken<int>>().ToTable("user_tokens");
        builder.Entity<IdentityRoleClaim<int>>().ToTable("role_claims");
        builder.Entity<DataProtectionKey>().ToTable("data_protection_keys");
    }
}
