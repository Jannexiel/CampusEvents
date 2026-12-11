using CampusEvents.Models;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;

namespace CampusEvents.Data;

public class ApplicationDbContext : IdentityDbContext<ApplicationUser>
{
    public ApplicationDbContext(DbContextOptions<ApplicationDbContext> options)
        : base(options)
    {
    }

    // Lets SqlServerMigrationsDbContext reuse this exact model with its own (SQL Server) migration history.
    protected ApplicationDbContext(DbContextOptions options)
        : base(options)
    {
    }

    public DbSet<Category> Categories => Set<Category>();
    public DbSet<Event> Events => Set<Event>();
    public DbSet<Registration> Registrations => Set<Registration>();

    // SQLite: NOCASE compares ASCII letters case-insensitively. SQL Server / Azure SQL use the database's
    // default case-insensitive collation (SQL_Latin1_General_CP1_CI_AS), so no column collation is declared there.
    public const string CategoryNameCollation = "NOCASE";

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        modelBuilder.Entity<ApplicationUser>()
            .Property(user => user.DisplayName)
            .IsRequired();

        modelBuilder.Entity<Category>(entity =>
        {
            var name = entity.Property(category => category.Name).IsRequired().HasMaxLength(100);
            if (Database.IsSqlite())
            {
                name.UseCollation(CategoryNameCollation);
            }

            entity.HasIndex(category => category.Name).IsUnique();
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

        modelBuilder.Entity<Registration>(entity =>
        {
            entity.HasOne(registration => registration.User).WithMany(user => user.Registrations)
                .HasForeignKey(registration => registration.UserId).OnDelete(DeleteBehavior.Restrict);

            entity.HasOne(registration => registration.Event).WithMany(eventItem => eventItem.Registrations)
                .HasForeignKey(registration => registration.EventId).OnDelete(DeleteBehavior.Restrict);

            entity.HasIndex(registration => registration.EventId);
            entity.HasIndex(registration => new { registration.UserId, registration.EventId }).IsUnique();
        });
    }
}
