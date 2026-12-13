using System.Globalization;
using System.Xml.Linq;

namespace Testra.Application.Features.Scenarios;

public static class JUnitReport
{
    public static XElement Combine(IEnumerable<XElement> results) =>
        new XElement("testsuites", new XAttribute("name", "Testra suite"),
            new[] { "tests", "failures", "errors", "skipped" }.Select(key =>
                new XAttribute(key, results.Sum(result => (int?)result.Attribute(key) ?? 0))), results);

    public static XElement CreateReport(string name, ScenarioPlan plan, ScenarioRunDto run)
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
}
