using CampusEvents.Data;
using CampusEvents.Models;
using CampusEvents.ViewModels;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace CampusEvents.Controllers;

public class EventsController(ILogger<EventsController> logger, ApplicationDbContext context) : Controller
{
    private const int DefaultPageSize = 10;
    private static readonly int[] AllowedPageSizes = [10, 25, 50];

    public async Task<IActionResult> Index(string? search, int? categoryId, int? page, int? pageSize)
    {
        logger.LogInformation("Loading published upcoming events with search, category, and paging.");

        var pageSizeWasSupplied = Request.Query.ContainsKey(nameof(pageSize));
        if (pageSizeWasSupplied && (!pageSize.HasValue || !AllowedPageSizes.Contains(pageSize.Value)))
        {
            Response.StatusCode = StatusCodes.Status400BadRequest;
            return View("BadRequest", new ErrorPageViewModel
            {
                Title = "Invalid page size",
                Message = "Choose a page size of 10, 25, or 50.",
                ReturnUrl = Url.Action(nameof(Index), "Events"),
                ReturnLabel = "Return to events"
            });
        }

        var currentPageSize = pageSize.GetValueOrDefault(DefaultPageSize);
        var now = DateTime.Now;
        IQueryable<Event> query = context.Events.AsNoTracking()
            .Include(item => item.Category)
            .Where(item => item.Status == EventStatus.Published && item.StartDateTime > now);

        if (!string.IsNullOrWhiteSpace(search))
        {
            var searchTerm = search.Trim();
            query = query.Where(item => item.Title.Contains(searchTerm) || item.Location.Contains(searchTerm));
        }

        if (categoryId.HasValue)
            query = query.Where(item => item.CategoryId == categoryId.Value);

        var totalCount = await query.CountAsync();
        var totalPages = (int)Math.Ceiling(totalCount / (double)currentPageSize);
        var currentPage = Math.Max(page.GetValueOrDefault(1), 1);
        if (totalPages > 0) currentPage = Math.Min(currentPage, totalPages);
        else currentPage = 1;

        var events = await query.OrderBy(item => item.StartDateTime).ThenBy(item => item.Id)
            .Skip((currentPage - 1) * currentPageSize).Take(currentPageSize).ToListAsync();
        var categories = await context.Categories.AsNoTracking().OrderBy(category => category.Name).ToListAsync();

        return View(new EventSearchViewModel
        {
            Events = events,
            Categories = categories,
            Search = search,
            CategoryId = categoryId,
            CurrentPage = currentPage,
            PageSize = currentPageSize,
            PageSizeOptions = AllowedPageSizes,
            TotalCount = totalCount,
            TotalPages = totalPages
        });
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
