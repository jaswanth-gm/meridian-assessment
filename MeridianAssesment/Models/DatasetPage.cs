namespace MeridianAssesment.Models;

internal sealed record DatasetPage(
    IReadOnlyList<string> Data,
    bool HasMore,
    int Page,
    int PageSize,
    int Total);
