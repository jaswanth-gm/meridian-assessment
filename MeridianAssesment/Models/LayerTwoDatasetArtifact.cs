namespace MeridianAssesment.Models;

internal sealed record LayerTwoDatasetArtifact(
    string Algorithm,
    int RecordCount,
    IReadOnlyList<string> Data);
