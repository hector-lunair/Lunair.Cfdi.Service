using System.Reflection;
using NetArchTest.Rules;

namespace Lunair.Cfdi.Service.ArchitectureTests;

public class SliceBoundaryTests
{
    private const string Root = "Lunair.Cfdi.Service";
    private const string Features = Root + ".Features";

    private static readonly Assembly Service = typeof(Program).Assembly;

    [Fact]
    public void Domain_does_not_depend_on_other_layers() =>
        AssertNoDependency(Root + ".Domain", Features, Root + ".Infrastructure", Root + ".Shared");

    [Fact]
    public void Infrastructure_does_not_depend_on_features() =>
        AssertNoDependency(Root + ".Infrastructure", Features);

    [Fact]
    public void Features_do_not_depend_on_each_other() => AssertIndependent(ChildrenOf(Features));

    [Fact]
    public void Slices_in_a_feature_do_not_depend_on_each_other()
    {
        foreach (var feature in ChildrenOf(Features))
        {
            AssertIndependent(ChildrenOf(feature));
        }
    }

    private static string[] ChildrenOf(string parent) =>
        [.. Service.GetTypes()
            .Select(type => type.Namespace)
            .OfType<string>()
            .Where(name => name.StartsWith(parent + ".", StringComparison.Ordinal))
            .Select(name => $"{parent}.{name[(parent.Length + 1)..].Split('.')[0]}")
            .Distinct()];

    private static void AssertIndependent(string[] namespaces)
    {
        foreach (var current in namespaces)
        {
            AssertNoDependency(current, [.. namespaces.Where(other => other != current)]);
        }
    }

    private static void AssertNoDependency(string from, params string[] to)
    {
        if (to.Length == 0)
        {
            return;
        }

        var result = Types.InAssembly(Service)
            .That().ResideInNamespaceMatching($@"^{from.Replace(".", @"\.")}(\.|$)")
            .ShouldNot().HaveDependencyOnAny(to)
            .GetResult();

        Assert.True(result.IsSuccessful,
            $"{from} must not depend on {string.Join(", ", to)}: {string.Join(", ", result.FailingTypeNames ?? [])}");
    }
}
