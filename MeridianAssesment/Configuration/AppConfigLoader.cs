namespace MeridianAssesment.Configuration;

internal interface IAppConfigLoader
{
    AppConfig Load();
}

internal sealed class AppConfigLoader : IAppConfigLoader
{
    private const string DefaultBaseUrl = "https://ca-seassessment-api-dev.happywater-190f264d.northcentralus.azurecontainerapps.io";
    private const string DefaultDatasetPath = "api/v1/layer1";
    private const string DefaultLayerTwoOutputRoot = "artifacts/layer2";

    public AppConfig Load()
    {
        LoadDotEnvIfPresent();

        var baseUrl = Environment.GetEnvironmentVariable("ASSESSMENT_BASE_URL")?.Trim();
        if (string.IsNullOrWhiteSpace(baseUrl))
        {
            baseUrl = DefaultBaseUrl;
        }

        if (!Uri.TryCreate(baseUrl, UriKind.Absolute, out var normalizedBaseUri))
        {
            throw new InvalidOperationException("ASSESSMENT_BASE_URL must be a valid absolute URL.");
        }

        var apiKey = Environment.GetEnvironmentVariable("ASSESSMENT_API_KEY")?.Trim() ?? string.Empty;

        var datasetPath = Environment.GetEnvironmentVariable("ASSESSMENT_LAYER1_PATH")?.Trim();
        if (string.IsNullOrWhiteSpace(datasetPath))
        {
            datasetPath = DefaultDatasetPath;
        }

        var outputRoot = Environment.GetEnvironmentVariable("ASSESSMENT_OUTPUT_ROOT")?.Trim();
        if (string.IsNullOrWhiteSpace(outputRoot))
        {
            outputRoot = Path.Combine("artifacts", "layer1");
        }

        var layerTwoKey = Environment.GetEnvironmentVariable("ASSESSMENT_LAYER2_KEY")?.Trim() ?? string.Empty;
        var layerTwoKeyPath = Environment.GetEnvironmentVariable("ASSESSMENT_LAYER2_KEY_PATH")?.Trim() ?? string.Empty;

        var layerTwoOutputRoot = Environment.GetEnvironmentVariable("ASSESSMENT_LAYER2_OUTPUT_ROOT")?.Trim();
        if (string.IsNullOrWhiteSpace(layerTwoOutputRoot))
        {
            layerTwoOutputRoot = DefaultLayerTwoOutputRoot;
        }

        return new AppConfig(
            normalizedBaseUri.ToString().TrimEnd('/') + "/",
            apiKey,
            datasetPath.TrimStart('/'),
            outputRoot,
            layerTwoKey,
            layerTwoKeyPath.TrimStart('/'),
            layerTwoOutputRoot);
    }

    private static void LoadDotEnvIfPresent()
    {
        var envPath = Path.Combine(Directory.GetCurrentDirectory(), ".env");
        if (!File.Exists(envPath))
        {
            return;
        }

        foreach (var line in File.ReadLines(envPath))
        {
            if (string.IsNullOrWhiteSpace(line) || line.StartsWith('#'))
            {
                continue;
            }

            var separatorIndex = line.IndexOf('=');
            if (separatorIndex <= 0)
            {
                continue;
            }

            var key = line[..separatorIndex].Trim();
            var value = line[(separatorIndex + 1)..].Trim();

            if (string.IsNullOrWhiteSpace(key))
            {
                continue;
            }

            if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable(key)))
            {
                Environment.SetEnvironmentVariable(key, value);
            }
        }
    }
}
