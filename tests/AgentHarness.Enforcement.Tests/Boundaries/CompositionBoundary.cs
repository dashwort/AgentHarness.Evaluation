using AgentHarness.Adapters.Models;
using AgentHarness.Core.Application;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis;

namespace AgentHarness.Enforcement.Tests.Boundaries;

internal static class CompositionBoundary
{
    internal static string[] FindConstructions(IEnumerable<(string File, string Text)> sources)
    {
        var trees = sources.Select(source => (source.File, Tree: CSharpSyntaxTree.ParseText(source.Text))).ToArray();

        var framework = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!).Split(Path.PathSeparator);

        var references = framework.Concat(new[] { typeof(AgentRunner).Assembly.Location, typeof(HttpModel).Assembly.Location })
            .Distinct().Select(path => MetadataReference.CreateFromFile(path));

        var compilation = CSharpCompilation.Create("CompositionCheck", trees.Select(item => item.Tree), references,
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));

        var violations = new List<string>();

        foreach (var item in trees)
        {
            var model = compilation.GetSemanticModel(item.Tree);

            foreach (var creation in item.Tree.GetRoot().DescendantNodes().OfType<BaseObjectCreationExpressionSyntax>())
            {
                var type = model.GetTypeInfo(creation).Type as INamedTypeSymbol;

                if (IsPortAdapter(type))
                {
                    violations.Add($"{item.File}: {type!.Name}");
                }
            }
        }

        var result = violations.ToArray();

        return result;
    }

    private static bool IsPortAdapter(INamedTypeSymbol? type)
    {
        var result = type?.ContainingAssembly.Name == "AgentHarness.Adapters"
            && type.AllInterfaces.Any(contract => contract.ContainingAssembly.Name == "AgentHarness.Core");

        return result;
    }
}