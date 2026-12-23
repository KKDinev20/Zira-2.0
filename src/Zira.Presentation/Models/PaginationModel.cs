namespace Zira.Presentation.Models;

// What the shared _Pagination partial needs to draw the page links and the page size selector.
public record PaginationModel(int CurrentPage, int TotalPages, int PageSize);
