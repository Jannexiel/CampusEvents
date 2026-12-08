using CampusEvents.Models;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;

namespace CampusEvents.Data;

public class ApplicationDbContext(DbContextOptions<ApplicationDbContext> options)
    : IdentityDbContext<ApplicationUser>(options)
{
    public DbSet<Category> Categories => Set<Category>();
    public DbSet<Event> Events => Set<Event>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        modelBuilder.Entity<ApplicationUser>()
            .Property(user => user.DisplayName)
            .IsRequired();

        modelBuilder.Entity<Category>(entity =>
        {
            entity.HasIndex(category => category.Name).IsUnique();
            entity.Property(category => category.Name).HasMaxLength(80).IsRequired();
        });

        modelBuilder.Entity<Event>(entity =>
        {
            entity.ToTable(table =>
            {
                table.HasCheckConstraint("CK_Events_DateOrder", "EndDateTime > StartDateTime");
                table.HasCheckConstraint("CK_Events_Capacity", "Capacity > 0");
            });

            entity.Property(eventItem => eventItem.Title).HasMaxLength(160).IsRequired();
            entity.Property(eventItem => eventItem.Description).HasMaxLength(3000).IsRequired();
            entity.Property(eventItem => eventItem.Location).HasMaxLength(200).IsRequired();
            entity.Property(eventItem => eventItem.OrganizerId).IsRequired();

            entity.HasOne(eventItem => eventItem.Category)
                .WithMany(category => category.Events)
                .HasForeignKey(eventItem => eventItem.CategoryId)
                .OnDelete(DeleteBehavior.Restrict);

            entity.HasOne(eventItem => eventItem.Organizer)
                .WithMany(user => user.OrganizedEvents)
                .HasForeignKey(eventItem => eventItem.OrganizerId)
                .OnDelete(DeleteBehavior.Restrict);
        });
    }
}
