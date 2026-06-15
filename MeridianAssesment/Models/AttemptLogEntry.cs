namespace MeridianAssesment.Models;

internal sealed record AttemptLogEntry(
    DateTimeOffset TimestampUtc,
    string Command,
    string Endpoint,
    int? StatusCode,
    string? Error,
    string? RetryAfter,
    string? RateLimitRemaining)
{
    public static AttemptLogEntry FromResponse(string command, string endpoint, DateTimeOffset startedUtc, HttpResponseMessage response)
    {
        response.Headers.TryGetValues("Retry-After", out var retryAfterValues);
        response.Headers.TryGetValues("RateLimit-Remaining", out var rateRemainingValues);

        return new AttemptLogEntry(
            startedUtc,
            command,
            endpoint,
            (int)response.StatusCode,
            null,
            retryAfterValues?.FirstOrDefault(),
            rateRemainingValues?.FirstOrDefault());
    }

    public static AttemptLogEntry FromException(string command, string endpoint, DateTimeOffset startedUtc, Exception ex)
    {
        return new AttemptLogEntry(
            startedUtc,
            command,
            endpoint,
            null,
            ex.Message,
            null,
            null);
    }
}
