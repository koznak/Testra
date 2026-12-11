using System.Collections;
using System.Globalization;
using System.Xml.Linq;
using Microsoft.Extensions.DependencyInjection;
using Testra.Application;
using Testra.Application.Abstractions.Messaging;
using Testra.Application.Abstractions.Persistence;
using Testra.Application.Features.Scenarios;
using Testra.Domain.Entities;
using Testra.Infrastructure;
using Testra.Infrastructure.Persistence;

const string usage = "Usage: testra run <scenario.testra.json> [--environment <name>] [--database <file>] [--junit <report.xml>] [--confirm-host <name>]";
if (args is ["--help"])
{
    Console.WriteLine(usage);
    return 0;
}

if (args.Length < 2 || args[0] != "run" || args.Length % 2 != 0)
{
    Console.Error.WriteLine(usage);
    return 2;
}

string? environmentName = null;
string? reportPath = null;
string? databasePath = null;
var confirmedHosts = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
for (var i = 2; i < args.Length; i += 2)
{
    switch (args[i])
    {
        case "--environment" when environmentName is null:
            environmentName = args[i + 1];
            break;
        case "--confirm-host":
            confirmedHosts.Add(args[i + 1]);
            break;
        case "--database" when databasePath is null:
            databasePath = args[i + 1];
            break;
        case "--junit" when reportPath is null:
            reportPath = args[i + 1];
            break;
        default:
            Console.Error.WriteLine(usage);
            return 2;
    }
}

using var cancellation = new CancellationTokenSource();
Console.CancelKeyPress += (_, e) =>
{
    e.Cancel = true;
    cancellation.Cancel();
};

try
{
    if (reportPath is not null &&
        Path.GetFullPath(reportPath).Equals(Path.GetFullPath(args[1]), StringComparison.OrdinalIgnoreCase))
    {
        Console.Error.WriteLine("Choose a separate path for the JUnit report.");
        return 2;
    }

    var token = cancellation.Token;
    var parsed = ScenarioFile.Read(await File.ReadAllTextAsync(args[1], token));
    if (!parsed.Succeeded || parsed.Value is not { } plan)
    {
        Console.Error.WriteLine(parsed.Error);
        return 2;
    }

    var services = new ServiceCollection();
    services.AddLogging();
    services.AddApplication();
    services.AddInfrastructure(databasePath);
    await using var provider = services.BuildServiceProvider();
    await using var scope = provider.CreateAsyncScope();
    await scope.ServiceProvider.GetRequiredService<DatabaseInitializer>().InitializeAsync(token);
    var workspace = await scope.ServiceProvider.GetRequiredService<IWorkspaceRepository>().GetDefaultAsync(token);

    Guid? environmentId = null;
    if (environmentName is not null)
    {
        var environments = await scope.ServiceProvider.GetRequiredService<IEnvironmentRepository>()
            .GetAllAsync(workspace.Id, token);
        var matches = environments.Where(environment =>
            environment.Name.Equals(environmentName, StringComparison.OrdinalIgnoreCase)).ToArray();
        if (matches.Length != 1)
        {
            Console.Error.WriteLine("Choose an existing, uniquely named Testra environment.");
            return 2;
        }

        environmentId = matches[0].Id;
    }

    const string variablePrefix = "TESTRA_VAR_";
    var variables = System.Environment.GetEnvironmentVariables().Cast<DictionaryEntry>()
        .Where(entry => entry.Key is string name && name.Length > variablePrefix.Length &&
            name.StartsWith(variablePrefix, StringComparison.Ordinal))
        .Select(entry => new Variable
        {
            Key = ((string)entry.Key)[variablePrefix.Length..],
            Value = (string?)entry.Value ?? string.Empty,
            IsEnabled = true,
            IsSecret = true
        }).ToArray();

    var result = await provider.GetRequiredService<IMediator>()
        .SendAsync(new RunScenarioCommand(workspace.Id, environmentId, plan,
            RuntimeVariables: variables,
            ConfirmOrigin: (origin, _) => Task.FromResult(confirmedHosts.Contains(new Uri(origin).IdnHost))), token);
    if (!result.Succeeded || result.Value is not { } run)
    {
        Console.Error.WriteLine(result.Error);
        return 2;
    }

    if (reportPath is not null)
    {
        WriteReport(reportPath, plan, run);
    }

    Console.WriteLine(run.Summary);
    return run.Steps.Count == plan.Steps.Count && run.Steps.All(step => step.Passed) ? 0 : 1;
}
catch (OperationCanceledException)
{
    Console.Error.WriteLine("Scenario run cancelled.");
    return 130;
}
catch (Exception ex)
{
    Console.Error.WriteLine($"Testra could not complete the run ({ex.GetType().Name}).");
    return 2;
}

static void WriteReport(string path, ScenarioPlan plan, ScenarioRunDto run)
{
    var suite = new XElement("testsuite",
        new XAttribute("name", "Testra scenario"),
        new XAttribute("tests", plan.Steps.Count),
        new XAttribute("failures", run.Steps.Count(step => !step.Passed)),
        new XAttribute("skipped", plan.Steps.Count - run.Steps.Count));

    for (var index = 0; index < plan.Steps.Count; index++)
    {
        var test = new XElement("testcase", new XAttribute("name", $"Step {index + 1}"));
        suite.Add(test);
        if (index >= run.Steps.Count)
        {
            test.Add(new XElement("skipped"));
            continue;
        }

        var step = run.Steps[index];
        test.Add(new XAttribute("time", (step.DurationMs / 1000d).ToString(CultureInfo.InvariantCulture)));
        if (!step.Passed)
        {
            test.Add(new XElement("failure", new XAttribute("message", step.TransportFailed
                ? "Request did not complete"
                : $"{step.Assertions.Count(assertion => !assertion.Passed)} checks failed")));
        }
    }

    new XDocument(suite).Save(path);
}
