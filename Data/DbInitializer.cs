using CampusEvents.Models;
using Microsoft.EntityFrameworkCore;

namespace CampusEvents.Data;

public static class DbInitializer
{
    public static async Task SeedAsync(ApplicationDbContext db)
    {
        if (await db.Events.AnyAsync()) return;

        var user = new ApplicationUser { Id = "seed-organizer-001", DisplayName = "Campus Events Office" };
        var academic = new Category { Name = "Academic" };
        var social = new Category { Name = "Social" };
        var career = new Category { Name = "Career" };
        db.Users.Add(user);
        db.Categories.AddRange(academic, social, career);
        await db.SaveChangesAsync();

        var now = DateTime.Now;
        var events = new[]
        {
            new Event { Title="Library Research Night", Description="An evening workshop on research databases and source evaluation.", Location="Main Library, Room 204", StartDateTime=DateTime.Today.AddDays(30).AddHours(18), EndDateTime=DateTime.Today.AddDays(30).AddHours(20), Capacity=60, Status=EventStatus.Published, CreatedAt=now, CategoryId=academic.Id, OrganizerId=user.Id },
            new Event { Title="Career Networking Lunch", Description="Meet local employers and practice short professional introductions.", Location="Student Center Ballroom", StartDateTime=DateTime.Today.AddDays(50).AddHours(12), EndDateTime=DateTime.Today.AddDays(50).AddHours(14), Capacity=100, Status=EventStatus.Published, CreatedAt=now, CategoryId=career.Id, OrganizerId=user.Id },
            new Event { Title="Student Film Evening", Description="A relaxed campus screening and discussion hosted by the student community.", Location="Arts Hall Auditorium", StartDateTime=DateTime.Today.AddDays(40).AddHours(19), EndDateTime=DateTime.Today.AddDays(40).AddHours(21), Capacity=80, Status=EventStatus.Published, CreatedAt=now, CategoryId=social.Id, OrganizerId=user.Id },
            new Event { Title="Unpublished Planning Session", Description="An internal draft event.", Location="Planning Office", StartDateTime=DateTime.Today.AddDays(70).AddHours(15), EndDateTime=DateTime.Today.AddDays(70).AddHours(16), Capacity=20, Status=EventStatus.Draft, CreatedAt=now, CategoryId=academic.Id, OrganizerId=user.Id },
            new Event { Title="Cancelled Campus Fair", Description="This event has been cancelled.", Location="Main Quad", StartDateTime=DateTime.Today.AddDays(90).AddHours(10), EndDateTime=DateTime.Today.AddDays(90).AddHours(12), Capacity=200, Status=EventStatus.Cancelled, CreatedAt=now, CategoryId=social.Id, OrganizerId=user.Id },
            new Event { Title="Past Research Workshop", Description="A past published event used to demonstrate catalog filtering.", Location="Main Library", StartDateTime=DateTime.Today.AddDays(-10).AddHours(13), EndDateTime=DateTime.Today.AddDays(-10).AddHours(14), Capacity=40, Status=EventStatus.Published, CreatedAt=now.AddDays(-20), CategoryId=academic.Id, OrganizerId=user.Id }
        };
        db.Events.AddRange(events);
        await db.SaveChangesAsync();
    }
}
