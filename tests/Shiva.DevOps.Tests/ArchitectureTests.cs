using System.Reflection;
using Microsoft.Extensions.Configuration;
using Shiva.DevOps.Application;
using Shiva.DevOps.Domain;
using Shiva.DevOps.Infrastructure;

namespace Shiva.DevOps.Tests;

/// <summary>P01-T06: approved project dependencies only. P01-T16/T18 structural checks.</summary>
public sealed class ArchitectureTests
{
    private static readonly Assembly Domain = typeof(Project).Assembly;
    private static readonly Assembly Application = typeof(IGitHubObserver).Assembly;
    private static readonly Assembly Infrastructure = typeof(SdmDbContext).Assembly;
    private static readonly Assembly Api = typeof(Shiva.DevOps.Api.Program).Assembly;
    private static readonly Assembly Worker = typeof(Shiva.DevOps.Worker.Program).Assembly;

    private static string[] References(Assembly assembly) => assembly.GetReferencedAssemblies().Select(a => a.Name!).ToArray();

    [Fact]
    [Trait("Scenario", "P01-T06")]
    public void DomainDependsOnNothingButTheRuntime()
    {
        var refs = References(Domain);
        Assert.All(refs, r => Assert.True(r.StartsWith("System", StringComparison.Ordinal) || r == "netstandard", $"Domain references {r}"));
    }

    [Fact]
    [Trait("Scenario", "P01-T06")]
    public void ApplicationDependsOnlyOnDomain()
    {
        var refs = References(Application).Where(r => !r.StartsWith("System", StringComparison.Ordinal)).ToArray();
        Assert.Equal(["Shiva.DevOps.Domain"], refs);
    }

    [Theory]
    [Trait("Scenario", "P01-T06")]
    [InlineData("Microsoft.EntityFrameworkCore")]
    [InlineData("Npgsql")]
    [InlineData("Microsoft.AspNetCore")]
    [InlineData("Shiva.DevOps.Infrastructure")]
    [InlineData("Shiva.DevOps.Api")]
    public void InnerLayersDoNotReferenceOuterLayers(string forbidden)
    {
        Assert.DoesNotContain(References(Domain), r => r.StartsWith(forbidden, StringComparison.Ordinal));
        Assert.DoesNotContain(References(Application), r => r.StartsWith(forbidden, StringComparison.Ordinal));
    }

    [Fact]
    [Trait("Scenario", "P01-T06")]
    public void CompositionRootsUseInfrastructureAndNotEachOther()
    {
        Assert.Contains("Shiva.DevOps.Infrastructure", References(Api));
        Assert.Contains("Shiva.DevOps.Infrastructure", References(Worker));
        Assert.DoesNotContain("Shiva.DevOps.Worker", References(Api));
        Assert.DoesNotContain("Shiva.DevOps.Api", References(Worker));
        Assert.DoesNotContain("Shiva.DevOps.Api", References(Infrastructure));
    }

    [Fact]
    [Trait("Scenario", "P01-T18")]
    public void ObserverContractHasNoMutationOperations()
    {
        var methods = typeof(IGitHubObserver).GetMethods().Where(m => !m.IsSpecialName).Select(m => m.Name).ToList();
        Assert.All(methods, m => Assert.StartsWith("Get", m, StringComparison.Ordinal));
        Assert.Equal(5, methods.Count);
    }

    [Fact]
    [Trait("Scenario", "P01-T18")]
    public void NoGitHubClientTypeExposesWriteVerbs()
    {
        var suspicious = Infrastructure.GetTypes().Where(t => t.Name.Contains("GitHub", StringComparison.Ordinal))
            .SelectMany(t => t.GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly))
            .Where(m => m.Name.StartsWith("Create", StringComparison.Ordinal) || m.Name.StartsWith("Update", StringComparison.Ordinal)
                        || m.Name.StartsWith("Delete", StringComparison.Ordinal) || m.Name.StartsWith("Merge", StringComparison.Ordinal)
                        || m.Name.StartsWith("Push", StringComparison.Ordinal) || m.Name.StartsWith("Post", StringComparison.Ordinal))
            .Select(m => $"{m.DeclaringType!.Name}.{m.Name}").ToList();
        Assert.Empty(suspicious);
    }

    [Fact]
    [Trait("Scenario", "P01-T16")]
    public void ShippedConfigurationContainsNoCredentials()
    {
        var root = FindRepositoryRoot();
        foreach (var file in new[] { "src/Shiva.DevOps.Api/appsettings.json", "src/Shiva.DevOps.Worker/appsettings.json" })
        {
            var text = File.ReadAllText(Path.Combine(root, file));
            Assert.DoesNotContain("Password=", text, StringComparison.OrdinalIgnoreCase);
            Assert.Contains("\"Sdm\": \"\"", text, StringComparison.Ordinal);
        }
    }

    [Fact]
    [Trait("Scenario", "P01-T40")]
    public void RealProviderAndAiActivationAreNotPossibleByConfiguration()
    {
        var config = new Microsoft.Extensions.Configuration.ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["ConnectionStrings:Sdm"] = "Host=127.0.0.1;Database=x;Username=x",
            ["Observer:Mode"] = "GitHub",
        }).Build();
        var ex = Assert.Throws<InvalidOperationException>(() => { DependencyInjection.AddSdmInfrastructure(new Microsoft.Extensions.DependencyInjection.ServiceCollection(), config); });
        Assert.Contains("synthetic", ex.Message, StringComparison.OrdinalIgnoreCase);

        // No AI SDK or provider client is referenced anywhere in the solution.
        foreach (var assembly in new[] { Domain, Application, Infrastructure, Api, Worker })
        {
            Assert.DoesNotContain(References(assembly), r => r.Contains("OpenAI", StringComparison.OrdinalIgnoreCase)
                || r.Contains("Anthropic", StringComparison.OrdinalIgnoreCase) || r.Contains("Octokit", StringComparison.OrdinalIgnoreCase));
        }
    }

    [Fact]
    [Trait("Scenario", "P01-T16")]
    public void MissingConnectionStringFailsClosed()
    {
        var config = new Microsoft.Extensions.Configuration.ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { ["ConnectionStrings:Sdm"] = "" }).Build();
        Assert.Throws<InvalidOperationException>(() => { DependencyInjection.AddSdmInfrastructure(new Microsoft.Extensions.DependencyInjection.ServiceCollection(), config); });
    }

    internal static string FindRepositoryRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "Shiva.DevOps.slnx")))
        {
            dir = dir.Parent;
        }

        return dir?.FullName ?? throw new InvalidOperationException("Repository root not found.");
    }
}
