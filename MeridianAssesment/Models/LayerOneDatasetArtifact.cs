namespace MeridianAssesment.Models;

internal sealed record LayerOneDatasetArtifact(
    int RecordCount,
    int PageCount,
    IReadOnlyList<string> Data);
