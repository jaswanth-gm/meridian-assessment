using System.Net.Http.Headers;
using MeridianAssesment.Configuration;

namespace MeridianAssesment.Infrastructure;

internal interface IAssessmentHttpClientFactory
{
    HttpClient Create(AppConfig config, bool includeAuthorization = true);
}

internal sealed class AssessmentHttpClientFactory : IAssessmentHttpClientFactory
{
    public HttpClient Create(AppConfig config, bool includeAuthorization = true)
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
