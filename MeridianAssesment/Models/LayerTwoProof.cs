namespace MeridianAssesment.Models;

internal sealed record LayerTwoProof(
    DateTimeOffset CapturedAtUtc,
    string KeySource,
    string Algorithm,
    int RecordCount,
    long DecryptedByteCount,
    string DecryptedSha256,
    string CanonicalJsonSha256);
