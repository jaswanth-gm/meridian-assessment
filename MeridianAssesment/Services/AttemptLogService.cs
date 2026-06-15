using System.Text;
using System.Text.Json;
using MeridianAssesment.Models;

namespace MeridianAssesment.Services;

internal interface IAttemptLogService
{
    Task AppendAsync(string outputRoot, AttemptLogEntry entry);
}

internal sealed class AttemptLogService : IAttemptLogService
{
    public async Task AppendAsync(string outputRoot, AttemptLogEntry entry)
    {
        var outputDirectory = Path.GetFullPath(outputRoot);
        Directory.CreateDirectory(outputDirectory);

        var logPath = Path.Combine(outputDirectory, "attempt-log.ndjson");
        var line = JsonSerializer.Serialize(entry);
        await File.AppendAllTextAsync(logPath, line + Environment.NewLine, Encoding.UTF8);
    }
}
