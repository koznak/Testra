using System.Collections;
using Testra.Application.Abstractions.ImportExport;
using Testra.Application.Abstractions.Security;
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
           testra run-collection <postman.json> [--folder <name>] [--data <rows.json|rows.csv>] [--environment <name>] [--database <file>] [--junit <report.xml>] [--confirm-host <name>]
           testra run-suite <suite.json> [--tag <tag>] [--environment <name>] [--database <file>] [--junit <report.xml>] [--confirm-host <name>]
           For AI-generated steps in run or run-suite add --approve-origin <https://host[:port]> per origin.
    """;
if (args is ["--help"])
{
    Console.WriteLine(usage);
    return 0;
}

if (args.Length < 2 || args[0] is not ("run" or "run-suite" or "run-collection") || args.Length % 2 != 0)
{
    Console.Error.WriteLine(usage);
    return 2;
}

var collectionMode = args[0] == "run-collection";
string? folderName = null;
string? dataPath = null;
var suiteMode = args[0] == "run-suite";
var tags = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
string? environmentName = null;
string? reportPath = null;
string? databasePath = null;
var approvedOrigins = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
var confirmedHosts = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
for (var i = 2; i < args.Length; i += 2)
{
    switch (args[i])
    {
        case "--folder" when collectionMode && folderName is null:
            folderName = args[i + 1];
            break;
        case "--data" when collectionMode && dataPath is null:
            dataPath = args[i + 1];
            break;
        case "--tag" when suiteMode && !string.IsNullOrWhiteSpace(args[i + 1]):
            tags.Add(args[i + 1].Trim());
            break;
        case "--environment" when environmentName is null:
            environmentName = args[i + 1];
            break;
        case "--approve-origin" when !collectionMode:
            if (!Uri.TryCreate(args[i + 1], UriKind.Absolute, out var origin) ||
                origin.Scheme is not ("http" or "https") || origin.AbsolutePath != "/" ||
                origin.UserInfo.Length + origin.Query.Length + origin.Fragment.Length > 0)
            {
                Console.Error.WriteLine("Use a full HTTP(S) origin without a path or credentials.");
                return 2;
            }
            approvedOrigins.Add(origin.GetLeftPart(UriPartial.Authority));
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
        new[] { args[1], dataPath, databasePath }.Any(path => path != null &&
            Path.GetFullPath(reportPath).Equals(Path.GetFullPath(path), StringComparison.OrdinalIgnoreCase)))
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
    else if (!collectionMode)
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

    CollectionRun? collectionRun = null;
    List<Variable[]> rows = [[]];
    if (collectionMode)
    {
        try
        {
            var collection = await provider.GetRequiredService<ICollectionImporter>()
                .ImportPostmanV21Async(await File.ReadAllTextAsync(input, token), workspace.Id, token);
            var matches = collection.Folders.Where(f => string.Equals(f.Name, folderName, StringComparison.OrdinalIgnoreCase)).ToList();
            if (folderName != null && matches.Count != 1)
                throw new InvalidDataException("Choose a unique folder name.");
            collectionRun = CollectionRun.Create(collection, provider.GetRequiredService<ISecretProtector>(),
                matches.SingleOrDefault()?.Id, stored: false);
            if (dataPath != null)
                rows = IterationData.Read(await File.ReadAllTextAsync(dataPath, token), dataPath.EndsWith(".csv", StringComparison.OrdinalIgnoreCase));
            for (int i = 1; i <= rows.Count; i++) plans.Add((i, collectionRun.Plan, null));
        }
        catch (InvalidDataException ex)
        {
            Console.Error.WriteLine(ex.Message);
            return 2;
        }
    }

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
        var name = collectionMode ? $"Iteration {item.Number}" : suiteMode ? $"Scenario {item.Number}" : "Testra scenario";
        if (item.Plan is null)
        {
            Console.Error.WriteLine($"{name}: {item.Error}");
            results.Add(SetupError(name));
            exitCode = 2;
            continue;
        }

        var result = await mediator.SendAsync(new RunScenarioCommand(workspace.Id, environmentId, item.Plan,
            RuntimeVariables: collectionMode ? [.. variables, .. rows[item.Number - 1]] : variables, Collection: collectionRun,
            ConfirmOrigin: (approval, _) =>
            {
                if (!approval.Generated) return Task.FromResult(confirmedHosts.Contains(new Uri(approval.Origin).IdnHost));
                var approved = approvedOrigins.Contains(approval.Origin);
                if (!approved) Console.Error.WriteLine("AI draft step needs an explicit --approve-origin for its resolved destination.");
                return Task.FromResult(approved);
            }), token);
        if (!result.Succeeded || result.Value is not { } run)
        {
            Console.Error.WriteLine(suiteMode ? $"{name}: scenario setup failed." : result.Error);
            if (!suiteMode) return 2;
            results.Add(SetupError(name));
            exitCode = 2;
            continue;
        }

        results.Add(JUnitReport.CreateReport(name, item.Plan, run));
        Console.WriteLine(suiteMode ? $"{name}: {run.Summary}" : run.Summary);
        if (run.Steps.Count != item.Plan.Steps.Count || run.Steps.Any(step => !step.Passed))
            exitCode = Math.Max(exitCode, 1);
    }

    if (reportPath is not null)
    {
        var report = suiteMode || collectionMode
            ? JUnitReport.Combine(results)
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
