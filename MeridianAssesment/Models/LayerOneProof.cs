namespace MeridianAssesment.Models;

internal sealed record LayerOneProof(
    DateTimeOffset CapturedAtUtc,
    string Endpoint,
    int RecordCount,
    int PageCount,
    long DecodedByteCount,
    string DecodedSha256,
    string CanonicalJsonSha256);
