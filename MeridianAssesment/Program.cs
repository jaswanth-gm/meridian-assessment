using System.Net;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

var app = new LayerOneApp();
var exitCode = await app.RunAsync(args);
Environment.ExitCode = exitCode;

internal sealed class LayerOneApp
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true
    };

    public async Task<int> RunAsync(string[] args)
    {
        var command = args.Length > 0 ? args[0].ToLowerInvariant() : "layer1";

        return command switch
        {
            "help" or "--help" or "-h" => ShowHelp(),
            "health" => await RunHealthAsync(),
            "layer1" => await RunLayerOneAsync(),
            _ => UnknownCommand(command)
        };
    }

    private static int ShowHelp()
    {
        Console.WriteLine("Meridian Assessment Helper");
        Console.WriteLine();
        Console.WriteLine("Commands:");
        Console.WriteLine("  layer1  - run the Layer 1 helper workflow");
        Console.WriteLine("  health  - call health endpoint");
        Console.WriteLine("  help    - show this message");
        return 0;
    }

    private static int UnknownCommand(string command)
    {
        Console.Error.WriteLine($"Unknown command '{command}'. Run 'help' to see valid commands.");
        return 1;
    }

    private async Task<int> RunHealthAsync()
    {
        var startedUtc = DateTimeOffset.UtcNow;

        try
        {
            var config = LoadConfig();
            using var client = CreateHttpClient(config, includeAuthorization: false);

            using var response = await client.GetAsync("api/v1/health");
            var body = await response.Content.ReadAsStringAsync();

            Console.WriteLine($"Status: {(int)response.StatusCode} {response.StatusCode}");
            Console.WriteLine(body);

            await AppendAttemptLogAsync(
                config.OutputRoot,
                AttemptLogEntry.FromResponse("health", "api/v1/health", startedUtc, response));

            return response.IsSuccessStatusCode ? 0 : 1;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine(ex.Message);
            await AppendAttemptLogAsync(
                Path.Combine("artifacts", "layer1"),
                AttemptLogEntry.FromException("health", "api/v1/health", startedUtc, ex));
            return 1;
        }
    }

    private async Task<int> RunLayerOneAsync()
    {
        var startedUtc = DateTimeOffset.UtcNow;
        var endpoint = string.Empty;
        AppConfig? config = null;

        try
        {
            config = LoadConfig();
            ValidateLayerOneRequirements(config);
            using var client = CreateHttpClient(config);
            endpoint = config.DatasetPath;

            Console.WriteLine("Layer 1 workflow initialized.");
            Console.WriteLine($"Base URL: {config.BaseUrl}");
            Console.WriteLine($"Dataset endpoint: {config.DatasetPath}");

            using var response = await client.GetAsync(config.DatasetPath, HttpCompletionOption.ResponseHeadersRead);
            if (!response.IsSuccessStatusCode)
            {
                await PrintErrorEnvelopeAsync(response);
                await AppendAttemptLogAsync(
                    config.OutputRoot,
                    AttemptLogEntry.FromResponse("layer1", config.DatasetPath, startedUtc, response));
                return 1;
            }

            var payloadBytes = await response.Content.ReadAsByteArrayAsync();
            var outputDirectory = Path.GetFullPath(config.OutputRoot);
            Directory.CreateDirectory(outputDirectory);

            var contentType = response.Content.Headers.ContentType?.ToString() ?? "application/octet-stream";
            var extension = ResolveFileExtension(contentType);
            var datasetFilePath = Path.Combine(outputDirectory, $"dataset{extension}");
            await File.WriteAllBytesAsync(datasetFilePath, payloadBytes);

            var proof = CreateProof(config.DatasetPath, contentType, payloadBytes);
            var proofPath = Path.Combine(outputDirectory, "layer1-proof.json");
            var proofJson = JsonSerializer.Serialize(proof, JsonOptions);
            await File.WriteAllTextAsync(proofPath, proofJson, Encoding.UTF8);

            await AppendAttemptLogAsync(
                config.OutputRoot,
                AttemptLogEntry.FromResponse("layer1", config.DatasetPath, startedUtc, response));

            Console.WriteLine($"Saved dataset: {datasetFilePath}");
            Console.WriteLine($"Saved proof:   {proofPath}");
            Console.WriteLine($"SHA-256:       {proof.Sha256}");
            Console.WriteLine($"Byte count:    {proof.ByteCount}");

            return 0;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine(ex.Message);
            await AppendAttemptLogAsync(
                config?.OutputRoot ?? Path.Combine("artifacts", "layer1"),
                AttemptLogEntry.FromException("layer1", endpoint, startedUtc, ex));
            return 1;
        }
    }

    private static AppConfig LoadConfig()
    {
        const string defaultBaseUrl = "https://ca-seassessment-api-dev.happywater-190f264d.northcentralus.azurecontainerapps.io";

        var baseUrl = Environment.GetEnvironmentVariable("ASSESSMENT_BASE_URL")?.Trim();
        if (string.IsNullOrWhiteSpace(baseUrl))
        {
            baseUrl = defaultBaseUrl;
        }

        if (!Uri.TryCreate(baseUrl, UriKind.Absolute, out var normalizedBaseUri))
        {
            throw new InvalidOperationException("ASSESSMENT_BASE_URL must be a valid absolute URL.");
        }

        var apiKey = Environment.GetEnvironmentVariable("ASSESSMENT_API_KEY")?.Trim() ?? string.Empty;
        var datasetPath = Environment.GetEnvironmentVariable("ASSESSMENT_LAYER1_PATH")?.Trim();
        if (string.IsNullOrWhiteSpace(datasetPath))
        {
            datasetPath = "api/v1/layer1";
        }

        var outputRoot = Environment.GetEnvironmentVariable("ASSESSMENT_OUTPUT_ROOT")?.Trim();
        if (string.IsNullOrWhiteSpace(outputRoot))
        {
            outputRoot = Path.Combine("artifacts", "layer1");
        }

        return new AppConfig(
            normalizedBaseUri.ToString().TrimEnd('/') + "/",
            apiKey,
            datasetPath.TrimStart('/'),
            outputRoot);
    }

    private static void ValidateLayerOneRequirements(AppConfig config)
    {
        if (string.IsNullOrWhiteSpace(config.ApiKey))
        {
            throw new InvalidOperationException("ASSESSMENT_API_KEY is required for authenticated Layer 1 requests.");
        }
    }

    private static async Task PrintErrorEnvelopeAsync(HttpResponseMessage response)
    {
        var body = await response.Content.ReadAsStringAsync();
        var prefix = $"Request failed with {(int)response.StatusCode} {response.StatusCode}.";

        if (string.IsNullOrWhiteSpace(body))
        {
            Console.Error.WriteLine(prefix);
            return;
        }

        try
        {
            var envelope = JsonSerializer.Deserialize<ErrorEnvelope>(body);
            if (!string.IsNullOrWhiteSpace(envelope?.Error))
            {
                Console.Error.WriteLine($"{prefix} {envelope.Error}");
                return;
            }
        }
        catch
        {
        }

        Console.Error.WriteLine($"{prefix} Body: {body}");
    }

    private static LayerOneProof CreateProof(string endpoint, string contentType, byte[] payload)
    {
        var hash = Convert.ToHexString(SHA256.HashData(payload)).ToLowerInvariant();

        return new LayerOneProof(
            DateTimeOffset.UtcNow,
            endpoint,
            payload.LongLength,
            hash,
            contentType);
    }

    private static async Task AppendAttemptLogAsync(string outputRoot, AttemptLogEntry entry)
    {
        var outputDirectory = Path.GetFullPath(outputRoot);
        Directory.CreateDirectory(outputDirectory);

        var logPath = Path.Combine(outputDirectory, "attempt-log.ndjson");
        var line = JsonSerializer.Serialize(entry);
        await File.AppendAllTextAsync(logPath, line + Environment.NewLine, Encoding.UTF8);
    }

    private static string ResolveFileExtension(string contentType)
    {
        if (contentType.Contains("json", StringComparison.OrdinalIgnoreCase))
        {
            return ".json";
        }

        if (contentType.Contains("text", StringComparison.OrdinalIgnoreCase) || contentType.Contains("csv", StringComparison.OrdinalIgnoreCase))
        {
            return ".txt";
        }

        return ".bin";
    }

    private static HttpClient CreateHttpClient(AppConfig config, bool includeAuthorization = true)
    {
        var client = new HttpClient
        {
            BaseAddress = new Uri(config.BaseUrl)
        };

        if (includeAuthorization && !string.IsNullOrWhiteSpace(config.ApiKey))
        {
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", config.ApiKey);
        }

        return client;
    }
}

internal sealed record AppConfig(string BaseUrl, string ApiKey, string DatasetPath, string OutputRoot);
internal sealed record ErrorEnvelope(string? Error);
internal sealed record LayerOneProof(
    DateTimeOffset CapturedAtUtc,
    string Endpoint,
    long ByteCount,
    string Sha256,
    string ContentType);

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
