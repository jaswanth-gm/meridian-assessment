using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using MeridianAssesment.Configuration;
using MeridianAssesment.Infrastructure;
using MeridianAssesment.Models;

namespace MeridianAssesment.Services;

internal interface ILayerOneWorkflowService
{
    Task<int> RunHealthAsync();
    Task<int> RunLayerOneAsync();
    Task<int> RunLayerTwoAsync();
}

internal sealed class LayerOneWorkflowService : ILayerOneWorkflowService
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true
    };

    private static readonly string[] DefaultLayerTwoKeyPathCandidates =
    {
        "api/v1/layer2",
        "api/v1/layer2/key",
        "api/v1/layer2/issue-key",
        "api/v1/layer2/decryption-key",
        "api/v1/layer2/token",
        "api/v1/key",
        "api/v1/keys/layer2"
    };

    private static readonly string[] LayerTwoDiscoveryMetadataPaths =
    {
        "",
        "api/v1",
        "api/v1/health",
        "swagger/v1/swagger.json",
        "openapi/v1.json",
        "openapi.json"
    };

    private readonly IAppConfigLoader _configLoader;
    private readonly IAssessmentHttpClientFactory _httpClientFactory;
    private readonly IAttemptLogService _attemptLogService;

    public LayerOneWorkflowService(
        IAppConfigLoader configLoader,
        IAssessmentHttpClientFactory httpClientFactory,
        IAttemptLogService attemptLogService)
    {
        _configLoader = configLoader;
        _httpClientFactory = httpClientFactory;
        _attemptLogService = attemptLogService;
    }

    public async Task<int> RunHealthAsync()
    {
        var startedUtc = DateTimeOffset.UtcNow;

        try
        {
            var config = _configLoader.Load();
            using var client = _httpClientFactory.Create(config, includeAuthorization: false);

            using var response = await client.GetAsync("api/v1/health");
            var body = await response.Content.ReadAsStringAsync();

            Console.WriteLine($"Status: {(int)response.StatusCode} {response.StatusCode}");
            Console.WriteLine(body);

            await _attemptLogService.AppendAsync(
                config.OutputRoot,
                AttemptLogEntry.FromResponse("health", "api/v1/health", startedUtc, response));

            return response.IsSuccessStatusCode ? 0 : 1;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine(ex.Message);
            await _attemptLogService.AppendAsync(
                Path.Combine("artifacts", "layer1"),
                AttemptLogEntry.FromException("health", "api/v1/health", startedUtc, ex));
            return 1;
        }
    }

    public async Task<int> RunLayerOneAsync()
    {
        var startedUtc = DateTimeOffset.UtcNow;
        var endpoint = string.Empty;
        AppConfig? config = null;

        try
        {
            config = _configLoader.Load();
            ValidateLayerOneRequirements(config);
            using var client = _httpClientFactory.Create(config);
            endpoint = config.DatasetPath;

            Console.WriteLine("Layer 1 workflow initialized.");
            Console.WriteLine($"Base URL: {config.BaseUrl}");
            Console.WriteLine($"Dataset endpoint: {config.DatasetPath}");

            var allRecords = new List<string>();
            var page = 1;
            var pageSize = 25;
            var pageCount = 0;
            HttpStatusCode finalStatusCode = HttpStatusCode.OK;

            while (true)
            {
                var pagedPath = $"{config.DatasetPath}?page={page}&page_size={pageSize}";
                using var response = await GetWithRateLimitRetryAsync(client, pagedPath);
                finalStatusCode = response.StatusCode;

                if (!response.IsSuccessStatusCode)
                {
                    await PrintErrorEnvelopeAsync(response);
                    await _attemptLogService.AppendAsync(
                        config.OutputRoot,
                        AttemptLogEntry.FromResponse("layer1", pagedPath, startedUtc, response));
                    return 1;
                }

                var payloadBytes = await response.Content.ReadAsByteArrayAsync();
                var datasetPage = ParseDatasetPage(payloadBytes, pagedPath);

                if (datasetPage.Data.Count == 0)
                {
                    throw new InvalidOperationException($"Endpoint '{pagedPath}' returned an empty data page unexpectedly.");
                }

                allRecords.AddRange(datasetPage.Data);
                pageCount++;

                if (!datasetPage.HasMore)
                {
                    break;
                }

                page = datasetPage.Page + 1;
                pageSize = datasetPage.PageSize;
            }

            var outputDirectory = Path.GetFullPath(config.OutputRoot);
            Directory.CreateDirectory(outputDirectory);

            var datasetArtifact = new LayerOneDatasetArtifact(
                allRecords.Count,
                pageCount,
                allRecords);

            var datasetFilePath = Path.Combine(outputDirectory, "dataset.json");
            var datasetJson = JsonSerializer.Serialize(datasetArtifact, JsonOptions);
            await File.WriteAllTextAsync(datasetFilePath, datasetJson, Encoding.UTF8);

            var proof = CreateProof(config.DatasetPath, datasetArtifact);
            var proofPath = Path.Combine(outputDirectory, "layer1-proof.json");
            var proofJson = JsonSerializer.Serialize(proof, JsonOptions);
            await File.WriteAllTextAsync(proofPath, proofJson, Encoding.UTF8);

            await _attemptLogService.AppendAsync(
                config.OutputRoot,
                new AttemptLogEntry(
                    startedUtc,
                    "layer1",
                    config.DatasetPath,
                    (int)finalStatusCode,
                    null,
                    null,
                    null));

            Console.WriteLine($"Saved dataset: {datasetFilePath}");
            Console.WriteLine($"Saved proof:   {proofPath}");
            Console.WriteLine($"Records:       {proof.RecordCount}");
            Console.WriteLine($"Pages:         {proof.PageCount}");
            Console.WriteLine($"SHA-256 raw:   {proof.DecodedSha256}");
            Console.WriteLine($"SHA-256 json:  {proof.CanonicalJsonSha256}");

            return 0;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine(ex.Message);
            await _attemptLogService.AppendAsync(
                config?.OutputRoot ?? Path.Combine("artifacts", "layer1"),
                AttemptLogEntry.FromException("layer1", endpoint, startedUtc, ex));
            return 1;
        }
    }

    public async Task<int> RunLayerTwoAsync()
    {
        var startedUtc = DateTimeOffset.UtcNow;
        AppConfig? config = null;
        var keySource = "env:ASSESSMENT_LAYER2_KEY";

        try
        {
            config = _configLoader.Load();
            ValidateAuthenticatedRequirements(config, "Layer 2");

            Console.WriteLine("Layer 2 workflow initialized.");

            var layerOneDatasetPath = Path.Combine(Path.GetFullPath(config.OutputRoot), "dataset.json");
            if (!File.Exists(layerOneDatasetPath))
            {
                throw new InvalidOperationException($"Layer 1 dataset artifact not found at '{layerOneDatasetPath}'. Run layer1 first.");
            }

            var layerOneDataset = JsonSerializer.Deserialize<LayerOneDatasetArtifact>(await File.ReadAllTextAsync(layerOneDatasetPath, Encoding.UTF8));
            if (layerOneDataset is null || layerOneDataset.Data.Count == 0)
            {
                throw new InvalidOperationException("Layer 1 dataset artifact is empty or unreadable.");
            }

            using var client = _httpClientFactory.Create(config);
            var layerTwoKey = await ResolveLayerTwoKeyAsync(client, config);
            if (layerTwoKey.Source != "env:ASSESSMENT_LAYER2_KEY")
            {
                keySource = layerTwoKey.Source;
            }

            var algorithm = (Environment.GetEnvironmentVariable("ASSESSMENT_LAYER2_ALGORITHM")?.Trim() ?? "xor").ToLowerInvariant();
            var keyBytes = ParseKeyBytes(layerTwoKey.Value);
            if (keyBytes.Length == 0)
            {
                throw new InvalidOperationException("Resolved Layer 2 key is empty.");
            }

            var decryptedRecords = new List<byte[]>(layerOneDataset.Data.Count);
            foreach (var encodedCipherText in layerOneDataset.Data)
            {
                var cipherBytes = Convert.FromBase64String(encodedCipherText);
                var decrypted = DecryptRecord(cipherBytes, keyBytes, algorithm);
                decryptedRecords.Add(decrypted);
            }

            var decryptedArtifact = new LayerTwoDatasetArtifact(
                algorithm,
                decryptedRecords.Count,
                decryptedRecords.Select(Convert.ToBase64String).ToList());

            var outputDirectory = Path.GetFullPath(config.LayerTwoOutputRoot);
            Directory.CreateDirectory(outputDirectory);

            var decryptedPath = Path.Combine(outputDirectory, "decrypted-dataset.json");
            await File.WriteAllTextAsync(decryptedPath, JsonSerializer.Serialize(decryptedArtifact, JsonOptions), Encoding.UTF8);

            var proof = CreateLayerTwoProof(keySource, algorithm, decryptedArtifact, decryptedRecords);
            var proofPath = Path.Combine(outputDirectory, "layer2-proof.json");
            await File.WriteAllTextAsync(proofPath, JsonSerializer.Serialize(proof, JsonOptions), Encoding.UTF8);

            await _attemptLogService.AppendAsync(
                config.LayerTwoOutputRoot,
                new AttemptLogEntry(
                    startedUtc,
                    "layer2",
                    keySource,
                    200,
                    null,
                    null,
                    null));

            Console.WriteLine($"Saved decrypted dataset: {decryptedPath}");
            Console.WriteLine($"Saved Layer 2 proof:    {proofPath}");
            Console.WriteLine($"Algorithm:              {proof.Algorithm}");
            Console.WriteLine($"SHA-256 decrypted:      {proof.DecryptedSha256}");

            return 0;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine(ex.Message);
            await _attemptLogService.AppendAsync(
                config?.LayerTwoOutputRoot ?? Path.Combine("artifacts", "layer2"),
                AttemptLogEntry.FromException("layer2", keySource, startedUtc, ex));
            return 1;
        }
    }

    private static void ValidateLayerOneRequirements(AppConfig config)
    {
        ValidateAuthenticatedRequirements(config, "Layer 1");
    }

    private static void ValidateAuthenticatedRequirements(AppConfig config, string layerName)
    {
        if (string.IsNullOrWhiteSpace(config.ApiKey))
        {
            throw new InvalidOperationException($"ASSESSMENT_API_KEY is required for authenticated {layerName} requests.");
        }
    }

    private static Task<HttpResponseMessage> GetWithRateLimitRetryAsync(HttpClient client, string path)
    {
        return SendWithRateLimitRetryAsync(client, HttpMethod.Get, path, content: null);
    }

    private static async Task<HttpResponseMessage> SendWithRateLimitRetryAsync(HttpClient client, HttpMethod method, string path, HttpContent? content)
    {
        const int maxAttempts = 5;

        for (var attempt = 1; attempt <= maxAttempts; attempt++)
        {
            using var request = new HttpRequestMessage(method, path)
            {
                Content = content
            };

            var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead);
            if (response.StatusCode != HttpStatusCode.TooManyRequests)
            {
                return response;
            }

            if (attempt == maxAttempts)
            {
                return response;
            }

            var delay = ResolveRetryDelay(response);
            response.Dispose();
            await Task.Delay(delay);
        }

        throw new InvalidOperationException("Retry logic ended unexpectedly.");
    }

    private static TimeSpan ResolveRetryDelay(HttpResponseMessage response)
    {
        if (response.Headers.TryGetValues("Retry-After", out var values))
        {
            var first = values.FirstOrDefault();
            if (int.TryParse(first, out var seconds) && seconds > 0)
            {
                return TimeSpan.FromSeconds(seconds);
            }
        }

        return TimeSpan.FromSeconds(1);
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

    private static DatasetPage ParseDatasetPage(byte[] payload, string endpoint)
    {
        using var document = JsonDocument.Parse(payload);
        var root = document.RootElement;

        if (!root.TryGetProperty("data", out var dataElement) || dataElement.ValueKind != JsonValueKind.Array)
        {
            throw new InvalidOperationException($"Endpoint '{endpoint}' is missing a valid 'data' array.");
        }

        var data = dataElement.EnumerateArray()
            .Where(element => element.ValueKind == JsonValueKind.String)
            .Select(element => element.GetString()!)
            .ToList();

        var hasMore = root.TryGetProperty("has_more", out var hasMoreElement) && hasMoreElement.GetBoolean();
        var page = root.TryGetProperty("page", out var pageElement) ? pageElement.GetInt32() : 1;
        var pageSize = root.TryGetProperty("page_size", out var pageSizeElement) ? pageSizeElement.GetInt32() : data.Count;
        var total = root.TryGetProperty("total", out var totalElement) ? totalElement.GetInt32() : data.Count;

        return new DatasetPage(data, hasMore, page, pageSize, total);
    }

    private static LayerOneProof CreateProof(string endpoint, LayerOneDatasetArtifact dataset)
    {
        var decodedBytes = dataset.Data.SelectMany(Convert.FromBase64String).ToArray();
        var decodedHash = Convert.ToHexString(SHA256.HashData(decodedBytes)).ToLowerInvariant();

        var canonicalJsonBytes = JsonSerializer.SerializeToUtf8Bytes(dataset, new JsonSerializerOptions { WriteIndented = false });
        var canonicalJsonHash = Convert.ToHexString(SHA256.HashData(canonicalJsonBytes)).ToLowerInvariant();

        return new LayerOneProof(
            DateTimeOffset.UtcNow,
            endpoint,
            dataset.RecordCount,
            dataset.PageCount,
            decodedBytes.LongLength,
            decodedHash,
            canonicalJsonHash);
    }

    private static async Task<(string Value, string Source)> ResolveLayerTwoKeyAsync(HttpClient client, AppConfig config)
    {
        if (!string.IsNullOrWhiteSpace(config.LayerTwoKey))
        {
            return (config.LayerTwoKey, "env:ASSESSMENT_LAYER2_KEY");
        }

        if (!string.IsNullOrWhiteSpace(config.LayerTwoKeyPath))
        {
            return await FetchLayerTwoKeyFromEndpointAsync(client, config.LayerTwoKeyPath, throwOnFailure: true);
        }

        var candidatePaths = BuildLayerTwoKeyPathCandidates(config.DatasetPath).ToList();
        var discoveredPaths = await DiscoverLayerTwoKeyPathCandidatesAsync(client);
        if (discoveredPaths.Count > 0)
        {
            candidatePaths = discoveredPaths
                .Concat(candidatePaths)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();
        }

        Console.WriteLine("ASSESSMENT_LAYER2_KEY_PATH not set. Probing likely Layer 2 key endpoints...");

        foreach (var candidatePath in candidatePaths)
        {
            var resolved = await FetchLayerTwoKeyFromEndpointAsync(client, candidatePath, throwOnFailure: false);
            if (!string.IsNullOrWhiteSpace(resolved.Value))
            {
                Console.WriteLine($"Discovered Layer 2 key endpoint: {candidatePath}");
                return resolved;
            }
        }

        var attempted = string.Join(", ", candidatePaths);
        throw new InvalidOperationException(
            $"Layer 2 key unresolved. Set ASSESSMENT_LAYER2_KEY or ASSESSMENT_LAYER2_KEY_PATH. Tried: {attempted}");
    }

    private static async Task<(string Value, string Source)> FetchLayerTwoKeyFromEndpointAsync(HttpClient client, string path, bool throwOnFailure)
    {
        var attempts = new[]
        {
            (Method: HttpMethod.Get, Content: (HttpContent?)null),
            (Method: HttpMethod.Post, Content: (HttpContent?)new StringContent("{}", Encoding.UTF8, "application/json"))
        };

        HttpStatusCode? lastStatusCode = null;

        foreach (var attempt in attempts)
        {
            using var response = await SendWithRateLimitRetryAsync(client, attempt.Method, path, attempt.Content);
            lastStatusCode = response.StatusCode;

            if (!response.IsSuccessStatusCode)
            {
                continue;
            }

            var body = await response.Content.ReadAsStringAsync();
            var key = ParseKeyFromBody(body);
            if (!string.IsNullOrWhiteSpace(key))
            {
                return (key, $"{attempt.Method}:{path}");
            }
        }

        if (throwOnFailure)
        {
            throw new InvalidOperationException($"Failed to resolve Layer 2 key from endpoint '{path}'. Last status: {(int?)lastStatusCode} {lastStatusCode}");
        }

        return (string.Empty, string.Empty);
    }

    private static async Task<List<string>> DiscoverLayerTwoKeyPathCandidatesAsync(HttpClient client)
    {
        var discovered = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var metadataPath in LayerTwoDiscoveryMetadataPaths)
        {
            using var response = await SendWithRateLimitRetryAsync(client, HttpMethod.Get, metadataPath, content: null);
            if (!response.IsSuccessStatusCode)
            {
                continue;
            }

            var body = await response.Content.ReadAsStringAsync();
            foreach (var candidate in ExtractLikelyKeyPathCandidates(body))
            {
                discovered.Add(candidate);
            }
        }

        return discovered.ToList();
    }

    private static List<string> ExtractLikelyKeyPathCandidates(string body)
    {
        if (string.IsNullOrWhiteSpace(body))
        {
            return [];
        }

        try
        {
            using var document = JsonDocument.Parse(body);
            return ExtractLikelyKeyPathCandidates(document.RootElement).ToList();
        }
        catch
        {
            return [];
        }
    }

    private static IEnumerable<string> ExtractLikelyKeyPathCandidates(JsonElement element)
    {
        switch (element.ValueKind)
        {
            case JsonValueKind.Object:
                foreach (var property in element.EnumerateObject())
                {
                    var normalizedName = NormalizeCandidatePath(property.Name);
                    if (IsLikelyKeyPathCandidate(normalizedName))
                    {
                        yield return normalizedName;
                    }

                    if (property.Value.ValueKind == JsonValueKind.String)
                    {
                        var normalizedValue = NormalizeCandidatePath(property.Value.GetString());
                        if (IsLikelyKeyPathCandidate(normalizedValue))
                        {
                            yield return normalizedValue;
                        }
                    }

                    foreach (var nested in ExtractLikelyKeyPathCandidates(property.Value))
                    {
                        yield return nested;
                    }
                }

                break;

            case JsonValueKind.Array:
                foreach (var item in element.EnumerateArray())
                {
                    foreach (var nested in ExtractLikelyKeyPathCandidates(item))
                    {
                        yield return nested;
                    }
                }

                break;

            case JsonValueKind.String:
                var normalized = NormalizeCandidatePath(element.GetString());
                if (IsLikelyKeyPathCandidate(normalized))
                {
                    yield return normalized;
                }

                break;
        }
    }

    private static string NormalizeCandidatePath(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return string.Empty;
        }

        var trimmed = value.Trim();
        if (Uri.TryCreate(trimmed, UriKind.Absolute, out var uri))
        {
            return uri.AbsolutePath.TrimStart('/');
        }

        return trimmed.TrimStart('/');
    }

    private static bool IsLikelyKeyPathCandidate(string? path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return false;
        }

        return path.Contains("layer2", StringComparison.OrdinalIgnoreCase)
            && (path.Contains("key", StringComparison.OrdinalIgnoreCase)
                || path.Contains("token", StringComparison.OrdinalIgnoreCase)
                || path.Contains("decrypt", StringComparison.OrdinalIgnoreCase)
                || path.Contains("issue", StringComparison.OrdinalIgnoreCase));
    }

    private static IEnumerable<string> BuildLayerTwoKeyPathCandidates(string datasetPath)
    {
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        var extraCandidates = Environment.GetEnvironmentVariable("ASSESSMENT_LAYER2_KEY_CANDIDATES")
            ?.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            ?? [];

        foreach (var candidate in extraCandidates)
        {
            var normalized = candidate.TrimStart('/');
            if (!string.IsNullOrWhiteSpace(normalized) && seen.Add(normalized))
            {
                yield return normalized;
            }
        }

        var normalizedDatasetPath = datasetPath.Trim('/');
        if (!string.IsNullOrWhiteSpace(normalizedDatasetPath))
        {
            var derivedRoots = new[]
            {
                normalizedDatasetPath,
                normalizedDatasetPath.Replace("layer1", "layer2", StringComparison.OrdinalIgnoreCase),
                normalizedDatasetPath.Replace("dataset", "layer2", StringComparison.OrdinalIgnoreCase)
            };

            foreach (var root in derivedRoots.Where(static root => !string.IsNullOrWhiteSpace(root)).Distinct(StringComparer.OrdinalIgnoreCase))
            {
                if (seen.Add(root))
                {
                    yield return root;
                }

                if (seen.Add($"{root}/key"))
                {
                    yield return $"{root}/key";
                }

                if (seen.Add($"{root}/issue-key"))
                {
                    yield return $"{root}/issue-key";
                }
            }
        }

        foreach (var candidate in DefaultLayerTwoKeyPathCandidates)
        {
            if (seen.Add(candidate))
            {
                yield return candidate;
            }
        }
    }

    private static string ParseKeyFromBody(string body)
    {
        if (string.IsNullOrWhiteSpace(body))
        {
            return string.Empty;
        }

        try
        {
            using var document = JsonDocument.Parse(body);
            return TryFindKeyString(document.RootElement);
        }
        catch
        {
            var raw = body.Trim();
            return IsPlausibleKeyString(raw) ? raw : string.Empty;
        }
    }

    private static string TryFindKeyString(JsonElement element)
    {
        switch (element.ValueKind)
        {
            case JsonValueKind.Object:
            {
                foreach (var property in element.EnumerateObject())
                {
                    if (property.Value.ValueKind == JsonValueKind.String && IsLikelyKeyField(property.Name))
                    {
                        var value = property.Value.GetString() ?? string.Empty;
                        if (IsPlausibleKeyString(value))
                        {
                            return value;
                        }
                    }
                }

                foreach (var property in element.EnumerateObject())
                {
                    var nested = TryFindKeyString(property.Value);
                    if (!string.IsNullOrWhiteSpace(nested))
                    {
                        return nested;
                    }
                }

                break;
            }

            case JsonValueKind.Array:
                foreach (var item in element.EnumerateArray())
                {
                    var nested = TryFindKeyString(item);
                    if (!string.IsNullOrWhiteSpace(nested))
                    {
                        return nested;
                    }
                }

                break;
        }

        return string.Empty;
    }

    private static bool IsLikelyKeyField(string fieldName)
    {
        return fieldName.Contains("key", StringComparison.OrdinalIgnoreCase)
            || fieldName.Contains("token", StringComparison.OrdinalIgnoreCase)
            || fieldName.Contains("secret", StringComparison.OrdinalIgnoreCase)
            || string.Equals(fieldName, "value", StringComparison.OrdinalIgnoreCase);
    }

    private static bool IsPlausibleKeyString(string value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return false;
        }

        var trimmed = value.Trim();
        return trimmed.Length is >= 4 and <= 256;
    }

    private static byte[] ParseKeyBytes(string rawKey)
    {
        try
        {
            return Convert.FromBase64String(rawKey);
        }
        catch
        {
            return Encoding.UTF8.GetBytes(rawKey);
        }
    }

    private static byte[] DecryptRecord(byte[] cipherBytes, byte[] keyBytes, string algorithm)
    {
        return algorithm switch
        {
            "xor" => XorDecrypt(cipherBytes, keyBytes),
            "aes-cbc" => AesCbcDecrypt(cipherBytes, keyBytes),
            _ => throw new InvalidOperationException($"Unsupported ASSESSMENT_LAYER2_ALGORITHM '{algorithm}'. Supported: xor, aes-cbc")
        };
    }

    private static byte[] XorDecrypt(byte[] input, byte[] key)
    {
        var output = new byte[input.Length];

        for (var i = 0; i < input.Length; i++)
        {
            output[i] = (byte)(input[i] ^ key[i % key.Length]);
        }

        return output;
    }

    private static byte[] AesCbcDecrypt(byte[] cipherBytes, byte[] keyBytes)
    {
        if (keyBytes.Length is not (16 or 24 or 32))
        {
            throw new InvalidOperationException("AES-CBC key must be 16/24/32 bytes. Provide ASSESSMENT_LAYER2_KEY as raw/base64 material.");
        }

        if (cipherBytes.Length < 32)
        {
            throw new InvalidOperationException("Cipher record is too short for AES-CBC with IV prefix.");
        }

        var iv = cipherBytes.Take(16).ToArray();
        var payload = cipherBytes.Skip(16).ToArray();

        using var aes = Aes.Create();
        aes.Mode = CipherMode.CBC;
        aes.Padding = PaddingMode.PKCS7;
        aes.Key = keyBytes;
        aes.IV = iv;

        using var decryptor = aes.CreateDecryptor();
        return decryptor.TransformFinalBlock(payload, 0, payload.Length);
    }

    private static LayerTwoProof CreateLayerTwoProof(string keySource, string algorithm, LayerTwoDatasetArtifact artifact, IReadOnlyList<byte[]> decryptedRecords)
    {
        var decryptedBytes = decryptedRecords.SelectMany(static bytes => bytes).ToArray();
        var decryptedHash = Convert.ToHexString(SHA256.HashData(decryptedBytes)).ToLowerInvariant();

        var canonicalJsonBytes = JsonSerializer.SerializeToUtf8Bytes(artifact, new JsonSerializerOptions { WriteIndented = false });
        var canonicalJsonHash = Convert.ToHexString(SHA256.HashData(canonicalJsonBytes)).ToLowerInvariant();

        return new LayerTwoProof(
            DateTimeOffset.UtcNow,
            keySource,
            algorithm,
            artifact.RecordCount,
            decryptedBytes.LongLength,
            decryptedHash,
            canonicalJsonHash);
    }
}
