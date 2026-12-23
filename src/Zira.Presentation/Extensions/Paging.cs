using System;
using System.Collections.Generic;
using System.Linq;

namespace Zira.Presentation.Extensions;

// Shared rules for every paged list: allowed page sizes and keeping the page number in range.
public static class Paging
{
    public static readonly IReadOnlyList<int> PageSizes = new[] { 10, 20, 50 };

    public static int NormalizePageSize(int pageSize)
    {
        return PageSizes.Contains(pageSize) ? pageSize : PageSizes[0];
    }

    public static int TotalPages(int totalItems, int pageSize)
    {
        return (int)Math.Ceiling(totalItems / (double)pageSize);
    }

    public static int ClampPage(int page, int totalPages)
    {
        return Math.Clamp(page, 1, Math.Max(1, totalPages));
    }
}
