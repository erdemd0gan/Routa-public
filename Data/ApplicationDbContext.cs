using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using Routa.Models;

namespace Routa.Data;

public class ApplicationDbContext : IdentityDbContext<ApplicationUser>
{
    public ApplicationDbContext(DbContextOptions<ApplicationDbContext> options) : base(options)
    {
    }

    public DbSet<Place> Places => Set<Place>();
    public DbSet<Tag> Tags => Set<Tag>();
    public DbSet<UserRoute> UserRoutes => Set<UserRoute>();
    public DbSet<RouteItem> RouteItems => Set<RouteItem>();
    public DbSet<UserFavoritePlace> FavoritePlaces => Set<UserFavoritePlace>();

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);

        // Place: string Id (Google Place Id) Primary Key
        builder.Entity<Place>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Id).HasMaxLength(256);
            entity.Property(e => e.Name).HasMaxLength(500).IsRequired();
            entity.Property(e => e.Address).HasMaxLength(1000);
            entity.Property(e => e.ExcludedFromLeisureRouting);
            // Category: Enum'ı veritabanına string olarak kaydet (okunabilirlik için)
            entity.Property(e => e.Category)
                .HasConversion<string>()
                .HasMaxLength(50);
            // PriceLevel: 0-4 arası (Google price_level)
            entity.Property(e => e.PriceLevel);
        });

        // Tag: Guid Id Primary Key, Name benzersiz
        builder.Entity<Tag>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.HasIndex(e => e.Name).IsUnique();
            entity.Property(e => e.Name).HasMaxLength(200).IsRequired();
        });

        // Place <-> Tag: Çoka-çok ilişki (EF Core modern many-to-many)
        builder.Entity<Place>()
            .HasMany(p => p.Tags)
            .WithMany(t => t.Places);

        // UserRoute: Guid Id, UserId (ApplicationUser ile)
        builder.Entity<UserRoute>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.Property(e => e.UserId).HasMaxLength(450).IsRequired();
            entity.Property(e => e.Status)
                .HasConversion<string>()
                .HasMaxLength(50);
            entity.HasOne<ApplicationUser>()
                .WithMany()
                .HasForeignKey(e => e.UserId)
                .OnDelete(DeleteBehavior.Cascade);
            entity.HasMany(e => e.RouteItems)
                .WithOne(e => e.UserRoute)
                .HasForeignKey(e => e.UserRouteId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        // RouteItem: UserRoute ve Place ile ilişki
        builder.Entity<RouteItem>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.Property(e => e.PlaceId).HasMaxLength(256).IsRequired();
            entity.Property(e => e.Order).HasColumnName("DisplayOrder");
            entity.HasOne(e => e.Place)
                .WithMany()
                .HasForeignKey(e => e.PlaceId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        // UserFavoritePlace: Kullanıcı favorileri (UserId + PlaceId benzersiz)
        builder.Entity<UserFavoritePlace>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.Property(e => e.UserId).HasMaxLength(450).IsRequired();
            entity.Property(e => e.PlaceId).HasMaxLength(256).IsRequired();
            entity.HasIndex(e => new { e.UserId, e.PlaceId }).IsUnique();
            entity.HasOne(e => e.User)
                .WithMany()
                .HasForeignKey(e => e.UserId)
                .OnDelete(DeleteBehavior.Cascade);
            entity.HasOne(e => e.Place)
                .WithMany()
                .HasForeignKey(e => e.PlaceId)
                .OnDelete(DeleteBehavior.Cascade);
        });
    }
}



