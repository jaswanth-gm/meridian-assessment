using MeridianAssesment.Services;

namespace MeridianAssesment.App;

internal sealed class LayerOneApp
{
    private readonly ILayerOneWorkflowService _workflowService;

    public LayerOneApp(ILayerOneWorkflowService workflowService)
    {
        _workflowService = workflowService;
    }

    public async Task<int> RunAsync(string[] args)
    {
        var command = args.Length > 0 ? args[0].ToLowerInvariant() : "layer1";

        return command switch
        {
            "help" or "--help" or "-h" => ShowHelp(),
            "health" => await _workflowService.RunHealthAsync(),
            "layer1" => await _workflowService.RunLayerOneAsync(),
            "layer2" => await _workflowService.RunLayerTwoAsync(),
            _ => UnknownCommand(command)
        };
    }

    private static int ShowHelp()
    {
        Console.WriteLine("Meridian Assessment Helper");
        Console.WriteLine();
        Console.WriteLine("Commands:");
        Console.WriteLine("  layer1  - run the Layer 1 helper workflow");
        Console.WriteLine("  layer2  - run the Layer 2 helper workflow");
        Console.WriteLine("  health  - call health endpoint");
        Console.WriteLine("  help    - show this message");
        return 0;
    }

    private static int UnknownCommand(string command)
    {
        Console.Error.WriteLine($"Unknown command '{command}'. Run 'help' to see valid commands.");
        return 1;
    }
}
