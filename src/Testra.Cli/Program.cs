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

const string usage = """
    Usage: testra run <scenario.testra.json> [--environment <name>] [--database <file>] [--junit <report.xml>] [--confirm-host <name>]
           testra run-suite <suite.json> [--tag <tag>] [--environment <name>] [--database <file>] [--junit <report.xml>] [--confirm-host <name>]
    """;
if (args is ["--help"])
{
    Console.WriteLine(usage);
    return 0;
}

if (args.Length < 2 || args[0] is not ("run" or "run-suite") || args.Length % 2 != 0)
{
    Console.Error.WriteLine(usage);
    return 2;
}

var suiteMode = args[0] == "run-suite";
var tags = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
string? environmentName = null;
string? reportPath = null;
string? databasePath = null;
var confirmedHosts = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
for (var i = 2; i < args.Length; i += 2)
{
    switch (args[i])
    {
        case "--tag" when suiteMode && !string.IsNullOrWhiteSpace(args[i + 1]):
            tags.Add(args[i + 1].Trim());
            break;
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
    var input = Path.GetFullPath(args[1]);
    var plans = new List<(int Number, ScenarioPlan? Plan, string? Error)>();
    if (suiteMode)
    {
        var manifest = SuiteFile.Read(await File.ReadAllTextAsync(input, token));
        if (!manifest.Succeeded || manifest.Value is not { } entries)
        {
            Console.Error.WriteLine(manifest.Error);
            return 2;
        }

        var directory = Path.GetDirectoryName(input)!;
        for (var index = 0; index < entries.Count; index++)
        {
            var entry = entries[index];
            string scenario;
            try
            {
                scenario = Path.GetFullPath(entry.Path, directory);
                var relative = Path.GetRelativePath(directory, scenario);
                if (Path.IsPathRooted(relative) || relative == ".." ||
                    relative.StartsWith(".." + Path.DirectorySeparatorChar, StringComparison.Ordinal))
                    throw new ArgumentException();
            }
            catch (ArgumentException)
            {
                Console.Error.WriteLine($"Scenario {index + 1} must be under the suite directory.");
                return 2;
            }

            if (reportPath is not null && Path.GetFullPath(reportPath).Equals(scenario, StringComparison.OrdinalIgnoreCase))
            {
                Console.Error.WriteLine("Choose a JUnit path separate from the suite's scenario files.");
                return 2;
            }

            if (tags.Count > 0 && !entry.Tags.Any(tags.Contains))
                continue;

            try
            {
                var parsed = ScenarioFile.Read(await File.ReadAllTextAsync(scenario, token));
                plans.Add((index + 1, parsed.Value, parsed.Succeeded ? null : "Invalid scenario file."));
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                plans.Add((index + 1, null, "Cannot read scenario file."));
            }
        }

        if (plans.Count == 0)
        {
            Console.Error.WriteLine("No scenarios matched the selected tags.");
            return 2;
        }
    }
    else
    {
        var parsed = ScenarioFile.Read(await File.ReadAllTextAsync(input, token));
        if (!parsed.Succeeded || parsed.Value is not { } plan)
        {
            Console.Error.WriteLine(parsed.Error);
            return 2;
        }
        plans.Add((1, plan, null));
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

    var mediator = provider.GetRequiredService<IMediator>();
    var results = new List<XElement>();
    var exitCode = 0;
    foreach (var item in plans)
    {
        var name = suiteMode ? $"Scenario {item.Number}" : "Testra scenario";
        if (item.Plan is null)
        {
            Console.Error.WriteLine($"{name}: {item.Error}");
            results.Add(SetupError(name));
            exitCode = 2;
            continue;
        }

        var result = await mediator.SendAsync(new RunScenarioCommand(workspace.Id, environmentId, item.Plan,
            RuntimeVariables: variables,
            ConfirmOrigin: (origin, _) => Task.FromResult(confirmedHosts.Contains(new Uri(origin).IdnHost))), token);
        if (!result.Succeeded || result.Value is not { } run)
        {
            Console.Error.WriteLine(suiteMode ? $"{name}: scenario setup failed." : result.Error);
            if (!suiteMode) return 2;
            results.Add(SetupError(name));
            exitCode = 2;
            continue;
        }

        results.Add(CreateReport(name, item.Plan, run));
        Console.WriteLine(suiteMode ? $"{name}: {run.Summary}" : run.Summary);
        if (run.Steps.Count != item.Plan.Steps.Count || run.Steps.Any(step => !step.Passed))
            exitCode = Math.Max(exitCode, 1);
    }

    if (reportPath is not null)
    {
        var report = suiteMode
            ? new XElement("testsuites", new XAttribute("name", "Testra suite"),
                new XAttribute("tests", results.Sum(result => (int?)result.Attribute("tests") ?? 0)),
                new XAttribute("failures", results.Sum(result => (int?)result.Attribute("failures") ?? 0)),
                new XAttribute("errors", results.Sum(result => (int?)result.Attribute("errors") ?? 0)),
                new XAttribute("skipped", results.Sum(result => (int?)result.Attribute("skipped") ?? 0)), results)
            : results[0];
        new XDocument(report).Save(reportPath);
    }
    return exitCode;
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

static XElement SetupError(string name) => new("testsuite",
    new XAttribute("name", name), new XAttribute("tests", 1), new XAttribute("errors", 1),
    new XElement("testcase", new XAttribute("name", "Scenario setup"),
        new XElement("error", new XAttribute("message", "Scenario setup failed"))));

static XElement CreateReport(string name, ScenarioPlan plan, ScenarioRunDto run)
{
    var suite = new XElement("testsuite",
        new XAttribute("name", name),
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

    return suite;
}
