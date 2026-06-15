using MeridianAssesment.App;
using MeridianAssesment.Configuration;
using MeridianAssesment.Infrastructure;
using MeridianAssesment.Services;

var configLoader = new AppConfigLoader();
var httpClientFactory = new AssessmentHttpClientFactory();
var attemptLogService = new AttemptLogService();
var workflowService = new LayerOneWorkflowService(configLoader, httpClientFactory, attemptLogService);
var app = new LayerOneApp(workflowService);

var exitCode = await app.RunAsync(args);
Environment.ExitCode = exitCode;
