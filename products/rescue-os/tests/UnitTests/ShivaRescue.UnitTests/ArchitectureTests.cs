using System.Reflection;
using ShivaRescue.Adapters.Linux;
using ShivaRescue.Application.Workflows;
using ShivaRescue.Domain;
using ShivaRescue.Infrastructure.Commands;

namespace ShivaRescue.UnitTests;

/// <summary>
/// Enforces the dependency rule of the architecture specification: compile-time dependencies point
/// inward. A violation fails the build pipeline instead of eroding the design over time.
/// </summary>
public class ArchitectureTests
{
    private static string[] ProjectReferences(Assembly assembly) =>
        [.. assembly.GetReferencedAssemblies().Select(a => a.Name!).Where(n => n.StartsWith("ShivaRescue.", StringComparison.Ordinal)).Order(StringComparer.Ordinal)];

    private static void DependsOnlyOn(Assembly assembly, params string[] allowed) =>
        Assert.All(ProjectReferences(assembly), reference => Assert.Contains(reference, allowed));

    [Fact]
    public void Domain_depends_on_nothing() =>
        Assert.Empty(ProjectReferences(typeof(RepairJob).Assembly));

    [Fact]
    public void Application_depends_only_on_domain() =>
        DependsOnlyOn(typeof(WorkflowEngine).Assembly, "ShivaRescue.Domain");

    [Fact]
    public void Infrastructure_depends_only_on_application_and_domain() =>
        DependsOnlyOn(typeof(ProcessCommandExecutor).Assembly, "ShivaRescue.Application", "ShivaRescue.Domain");

    [Fact]
    public void Linux_adapters_depend_only_on_application_and_domain() =>
        DependsOnlyOn(typeof(LinuxPlatform).Assembly, "ShivaRescue.Application", "ShivaRescue.Domain");

    [Fact]
    public void Hosting_is_the_only_shared_composition_root() =>
        DependsOnlyOn(typeof(Hosting.RescueHost).Assembly, "ShivaRescue.Adapters.Linux", "ShivaRescue.Application", "ShivaRescue.Domain", "ShivaRescue.Infrastructure");

    [Fact]
    public void Adapters_and_infrastructure_do_not_know_each_other() =>
        Assert.DoesNotContain("ShivaRescue.Infrastructure", ProjectReferences(typeof(LinuxPlatform).Assembly));

    [Fact]
    public void Every_implemented_action_is_in_the_catalog()
    {
        var registry = Application.Modules.ActionSet.CreateRegistry();
        Assert.All(registry.Implemented, id => Assert.NotNull(ActionCatalog.Find(id)));
    }

    [Fact]
    public void No_action_that_changes_data_is_implemented_in_this_release()
    {
        var registry = Application.Modules.ActionSet.CreateRegistry();
        Assert.All(registry.Implemented, id => Assert.Equal(SafetyClass.Read, ActionCatalog.Find(id)!.SafetyClass));
    }
}
