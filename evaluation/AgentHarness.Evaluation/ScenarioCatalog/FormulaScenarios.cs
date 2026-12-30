using AgentHarness.Domain;
using AgentHarness.Protocol;
using System.Data;
using System.Globalization;
using System.Text.RegularExpressions;

namespace AgentHarness.Evaluation.ScenarioCatalog;

internal static class FormulaScenarios
{
    static Delta Save(string path, string content)
    {
        Delta returnValue = new(Call: new(BuiltinToolNames.WriteFile, Wire.Encode(new
        {
            path,
            content
        })));

        return returnValue;
    }

    static Scenario Formula(string id, string task, string example, Func<decimal, decimal> expected)
    {
        Scenario returnValue = new(id, "generation", $"Create formula.txt containing only an arithmetic expression in x computing {task}. " +
            "Use decimal constants, x, parentheses and + - * / only. No assignment or Markdown.",
            new(), [Save("formula.txt", example), new("Done.")], (dir, _) =>
            {
                var path = Path.Combine(dir, "formula.txt");

                if (!File.Exists(path))
                {
                    return false;
                }

                var source = File.ReadAllText(path).Trim();

                if (source.Length > 128 || !Regex.IsMatch(source, @"^[0-9x.+*/() \-]+$"))
                {
                    return false;
                }
                // Evaluate a restricted expression only. Generated source never runs as a host process.

                using var table = new DataTable { Locale = CultureInfo.InvariantCulture };

                foreach (decimal x in new[] { 0, 1, 2, 7, 32, 55, 100 })
                {
                    var value = table.Compute(source.Replace("x", x.ToString(CultureInfo.InvariantCulture)), null);

                    if (Math.Abs(Convert.ToDecimal(value) - expected(x)) > 0.000001m)
                    {
                        return false;
                    }
                }

                return true;
            }, "formula.txt");

        return returnValue;
    }

    internal static IEnumerable<Scenario> All()
    {
        yield return Formula("tax", "price plus 20 percent tax", "x * 1.2", x => x * 1.2m);

        yield return Formula("area", "area of a square with side x", "x*x", x => x * x);

        yield return Formula("temperature", "degrees Celsius from x degrees Fahrenheit", "(x-32)*5/9", x => (x - 32) * 5 / 9);

        yield return Formula("minutes", "total seconds in x minutes plus 15 seconds", "60*x+15", x => 60 * x + 15);

        yield return Formula("pairs", "number of unordered pairs among x items", "x*(x-1)/2", x => x * (x - 1) / 2);
    }
}
