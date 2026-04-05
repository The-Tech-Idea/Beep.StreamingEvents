using System;
using System.Collections.Generic;
using System.Linq;

namespace TheTechIdea.Beep.StreamandEvents.Admin.Dtos;

public sealed record PagedResult<T>
{
    public IReadOnlyList<T> Items      { get; init; } = [];
    public int              TotalCount { get; init; }
    public int              Page       { get; init; }
    public int              PageSize   { get; init; }

    public int TotalPages => PageSize > 0 ? (int)Math.Ceiling((double)TotalCount / PageSize) : 0;

    public static PagedResult<T> From(IEnumerable<T> items, int total, int page, int pageSize)
        => new() { Items = items.ToList(), TotalCount = total, Page = page, PageSize = pageSize };

    public static PagedResult<T> Empty(int page = 1, int pageSize = 25)
        => new() { Items = [], TotalCount = 0, Page = page, PageSize = pageSize };
}
