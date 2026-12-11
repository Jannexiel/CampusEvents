using CampusEvents.Data;
using CampusEvents.Models;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace CampusEvents.Controllers;

public class EventsController(ILogger<EventsController> logger, ApplicationDbContext context) : Controller
{
    public async Task<IActionResult> Index()
    {
        logger.LogInformation("Loading published upcoming events.");

        var now = DateTime.Now;
        var events = await context.Events.AsNoTracking()
            .Include(item => item.Category)
            .Where(item => item.Status == EventStatus.Published && item.StartDateTime > now)
            .OrderBy(item => item.StartDateTime).ThenBy(item => item.Id)
            .ToListAsync();

        return View(events);
    }

    public async Task<IActionResult> Details(int id)
    {
        var eventItem = await context.Events.AsNoTracking().Include(item => item.Category).Include(item => item.Organizer)
            .SingleOrDefaultAsync(item => item.Id == id && item.Status == EventStatus.Published);
        if (eventItem is null)
        {
            Response.StatusCode = StatusCodes.Status404NotFound;
            return View("EventNotFound");
        }
        return View(eventItem);
    }
}
