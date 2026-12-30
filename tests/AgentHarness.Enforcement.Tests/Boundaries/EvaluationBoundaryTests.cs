using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Operations;
using Xunit;

namespace AgentHarness.Enforcement.Tests.Boundaries;

public sealed class EvaluationBoundaryTests
{
    private const string Scenario = """
        namespace AgentHarness.Evaluation.ScenarioCatalog;
        public record Scenario(string Script);
        """;

    [Fact]
    public void DetectorRequiresBoundSymbols()
    {
        var valid = "class Score { int Read(AgentHarness.Domain.State source) => source.Evidence.Length; }";

        Assert.Empty(Violations([valid]));

        var invalid = "class Score { int Read(AgentHarness.Domain.State source) => source.History.Length; }";

        Assert.Single(Violations([invalid]));

        var script = "class Score { string Read(AgentHarness.Evaluation.ScenarioCatalog.Scenario s) => s.Script; }";

        Assert.Single(Violations([Scenario, script]));

        Assert.Throws<InvalidDataException>(() => Violations(["class Typo { MissingType Source; }"]));
    }

    [Theory]
    [InlineData("class Score { string? Read(AgentHarness.Domain.Evidence observation) => observation.Display; }")]
    [InlineData("class Score { void Read(AgentHarness.Evaluation.ScenarioCatalog.Scenario s) => s.Deconstruct(out _); }")]
    [InlineData("class Score { void Read(AgentHarness.Domain.State s) { var (_,_,_,history,_,_,_,_,_,_,_,_,_) = s; } }")]
    [InlineData("class Score { bool Read(AgentHarness.Domain.State s) => s is (_,_,_,var history,_,_,_,_,_,_,_,_,_); }")]
    public void CannotDeconstructRecordsOrReadPresentation(string body)
    {
        Assert.Single(Violations([Scenario, body]));
    }

    [Fact]
    public void EvaluationCannotReadConversationOrReferenceScripts()
    {
        var project = Path.Combine(SolutionRoot.FindRoot(), "evaluation", "AgentHarness.Evaluation");

        var sources = Directory.EnumerateFiles(project, "*.cs", SearchOption.AllDirectories)
            .Where(path => !path.Split(Path.DirectorySeparatorChar).Any(part => part is "obj" or "bin"))
            .Select(path => CSharpSyntaxTree.ParseText(File.ReadAllText(path), path: path));

        Assert.Empty(Compile(sources));
    }

    private static string[] Violations(IEnumerable<string> sources)
    {
        var violations = Compile(sources.Select(source => CSharpSyntaxTree.ParseText(source)));

        return violations;
    }

    private static string[] Compile(IEnumerable<SyntaxTree> sources)
    {
        const string imports = """
            global using System;
            global using System.Collections.Generic;
            global using System.IO;
            global using System.Linq;
            global using System.Net.Http;
            global using System.Threading;
            global using System.Threading.Tasks;
            """;

        var references = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!).Split(Path.PathSeparator)
            .Distinct().Select(path => MetadataReference.CreateFromFile(path));

        var trees = sources.Prepend(CSharpSyntaxTree.ParseText(imports)).ToArray();

        var compilation = CSharpCompilation.Create("Boundary", trees, references,
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));

        var errors = compilation.GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error).ToArray();

        if (errors.Length > 0)
        {
            throw new InvalidDataException(string.Join(Environment.NewLine, errors.Select(d => d.ToString())));
        }

        var violations = trees.SelectMany(tree => ForbiddenReads(compilation.GetSemanticModel(tree))).ToArray();

        return violations;
    }

    private static IEnumerable<string> ForbiddenReads(SemanticModel model)
    {
        foreach (var node in model.SyntaxTree.GetRoot().DescendantNodes())
        {
            ISymbol? symbol = node switch
            {
                IdentifierNameSyntax name => model.GetSymbolInfo(name).Symbol,
                AssignmentExpressionSyntax assignment => model.GetDeconstructionInfo(assignment).Method,
                ForEachVariableStatementSyntax loop => model.GetDeconstructionInfo(loop).Method,
                RecursivePatternSyntax pattern => (model.GetOperation(pattern) as IRecursivePatternOperation)?.DeconstructSymbol,
                _ => null
            };

            if (symbol is not (IPropertySymbol or IMethodSymbol))
            {
                continue;
            }

            var member = symbol.ContainingType?.ToDisplayString() + "." + symbol.Name;

            bool presentation = member is "AgentHarness.Domain.State.History" or "AgentHarness.Domain.Evidence.Display"
                or "AgentHarness.Domain.State.Deconstruct";

            bool script = member is "AgentHarness.Evaluation.ScenarioCatalog.Scenario.Script"
                or "AgentHarness.Evaluation.ScenarioCatalog.Scenario.Deconstruct";

            if (presentation || script)
            {
                yield return $"EVAL001 {node.GetLocation().GetLineSpan()} Replace {member} with State.Evidence or Scenario.Goal.";
            }
        }
    }
}
