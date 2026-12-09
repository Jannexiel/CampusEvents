using CampusEvents.Models;

namespace CampusEvents.ViewModels;

// Page-level retrieval state; no role or ownership claims are taken from the browser.
public class AdminEventsViewModel
{
    public IReadOnlyList<AdminEventRowViewModel> Events { get; set; } = Array.Empty<AdminEventRowViewModel>();
    public int TotalCount { get; set; }
    public int CurrentPage { get; set; } = 1;
    public int PageSize { get; set; } = 10;
    public int TotalPages { get; set; }
    public IReadOnlyList<int> PageSizeOptions { get; set; } = new[] { 10, 25, 50 };
}

// Exercise: compact read projection for one Administrator Event card, including the derived
// current Registration count computed by the database query.
public class AdminEventRowViewModel
{
    public int Id { get; set; }
    public string Title { get; set; } = string.Empty;
    public string OrganizerDisplayName { get; set; } = string.Empty;
    public string CategoryName { get; set; } = string.Empty;
    public EventStatus Status { get; set; }
    public string Location { get; set; } = string.Empty;
    public DateTime StartDateTime { get; set; }
    public int CurrentRegistrationCount { get; set; }
}
