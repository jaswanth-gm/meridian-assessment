namespace MeridianAssesment.Configuration;

internal sealed record AppConfig(
    string BaseUrl,
    string ApiKey,
    string DatasetPath,
    string OutputRoot,
    string LayerTwoKey,
    string LayerTwoKeyPath,
    string LayerTwoOutputRoot);
