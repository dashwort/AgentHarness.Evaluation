using AgentHarness.Enforcement.Tests.Boundaries;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.CSharp;
using Xunit;

namespace AgentHarness.Enforcement.Tests;

public sealed class NamespaceLayoutTests
{
    private static readonly string[] Projects =
    [
        "evaluation/AgentHarness.Evaluation",
        "src/AgentHarness.EvalCli",
        "tests/AgentHarness.Enforcement.Tests",
        "tests/AgentHarness.Tests"
    ];

    [Fact]
    public void SourceNamespacesMatchFolders()
    {
        var root = SolutionRoot.FindRoot();

        var violations = Projects.SelectMany(project => FindViolations(Path.Combine(root, project))).ToArray();

        Assert.Empty(violations);
    }

    private static IEnumerable<string> FindViolations(string directory)
    {
        var projectNamespace = Path.GetFileName(directory);

        foreach (var file in Directory.EnumerateFiles(directory, "*.cs", SearchOption.AllDirectories))
        {
            var relative = Path.GetRelativePath(directory, file);

            var parts = relative.Split(Path.DirectorySeparatorChar);

            if (ShouldSkip(projectNamespace, relative, parts))
            {
                continue;
            }

            var expected = string.Join(".", new[] { projectNamespace }.Concat(parts.SkipLast(1)));

            foreach (var violation in FindTypeViolations(file, expected))
            {
                yield return violation;
            }
        }
    }

    private static bool ShouldSkip(string projectNamespace, string relative, string[] parts)
    {
        bool generated = parts.Any(part => part is "obj" or "bin");

        bool entryPoint = projectNamespace == "AgentHarness.EvalCli" && relative == "Program.cs";

        bool result = generated || entryPoint;

        return result;
    }

    private static IEnumerable<string> FindTypeViolations(string file, string expected)
    {
        var syntax = CSharpSyntaxTree.ParseText(File.ReadAllText(file)).GetRoot();

        var types = syntax.DescendantNodes().OfType<BaseTypeDeclarationSyntax>()
            .Where(type => !type.Ancestors().OfType<BaseTypeDeclarationSyntax>().Any());

        foreach (var type in types)
        {
            var actual = string.Join(".", type.Ancestors().OfType<BaseNamespaceDeclarationSyntax>()
                .Reverse().Select(ns => ns.Name.ToString()));

            if (actual != expected)
            {
                yield return $"{file}: {type.Identifier} uses '{actual}', expected '{expected}'";
            }
        }
    }
}
