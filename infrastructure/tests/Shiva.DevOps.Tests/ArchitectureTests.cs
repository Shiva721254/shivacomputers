using System.Reflection;
using Microsoft.Extensions.Configuration;
using Shiva.DevOps.Application;
using Shiva.DevOps.Domain;
using Shiva.DevOps.Infrastructure;

namespace Shiva.DevOps.Tests;

/// <summary>P01-T06: approved project dependencies only. P01-T16/T18 structural checks. P02 governance boundary checks.</summary>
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
        // Phase 4 (owner decision 2 Dec 2026) authorizes exactly one GitHub write: opening a pull request. No merge,
        // update or delete exists; branch pushes go through git with a ref that must not exist yet.
        Assert.Equal(["GitHubPullRequests.CreateAsync"], suspicious);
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
    public void RealProviderNeedsTheReadOnlyAppAndAiActivationIsNotPossibleByConfiguration()
    {
        // P05-F01 replaced the Phase 1 rule "synthetic only": the mode switch alone still stops startup; the real
        // observer needs the complete read-only App settings (covered in GitHubReadTests, P05-T01).
        var config = new Microsoft.Extensions.Configuration.ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["ConnectionStrings:Sdm"] = "Host=127.0.0.1;Database=x;Username=x",
            ["Observer:Mode"] = "GitHub",
        }).Build();
        var ex = Assert.Throws<InvalidOperationException>(() => { DependencyInjection.AddSdmInfrastructure(new Microsoft.Extensions.DependencyInjection.ServiceCollection(), config); });
        Assert.Contains("Observer:Mode=GitHub needs", ex.Message, StringComparison.Ordinal);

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

    // ---- SDM-P02: governance boundary (no execution capability, no external calls, no unsafe rendering) ----

    private static readonly string[] GovernanceSources =
    [
        "src/Shiva.DevOps.Domain/GovernancePlanning.cs", "src/Shiva.DevOps.Domain/GovernanceAuthority.cs", "src/Shiva.DevOps.Domain/GovernanceKnowledge.cs",
        "src/Shiva.DevOps.Domain/GovernancePolicy.cs", "src/Shiva.DevOps.Application/GovernanceContracts.cs", "src/Shiva.DevOps.Application/IGovernanceStore.cs",
        "src/Shiva.DevOps.Application/GovernancePlanningService.cs", "src/Shiva.DevOps.Application/GovernanceApprovalService.cs",
        "src/Shiva.DevOps.Application/GovernancePolicyEvaluator.cs", "src/Shiva.DevOps.Application/GovernanceExportService.cs",
        "src/Shiva.DevOps.Infrastructure/GovernanceStore.cs", "src/Shiva.DevOps.Infrastructure/GovernanceEntityConfigurations.cs",
        "src/Shiva.DevOps.Api/GovernancePlanningController.cs", "src/Shiva.DevOps.Api/GovernanceAuthorityController.cs", "src/Shiva.DevOps.Api/GovernanceKnowledgeController.cs",
    ];

    [Fact]
    [Trait("Scenario", "P02-T30")]
    public void GovernanceCodeHasNoExecutionOrNetworkCapability()
    {
        var root = FindRepositoryRoot();
        string[] forbidden = ["HttpClient", "System.Diagnostics.Process", "Process.Start", "WebRequest", "Socket", "IGitHubObserver", "GitHubObserver", "BackgroundService",
            "OutboxMessage", "SyncJob", "ProcessStartInfo", "File.Write", "Environment.GetEnvironmentVariable"];
        foreach (var path in GovernanceSources)
        {
            var text = File.ReadAllText(Path.Combine(root, path));
            foreach (var token in forbidden)
            {
                Assert.False(text.Contains(token, StringComparison.Ordinal), $"{path} contains {token}");
            }
        }

        // Every evaluation DTO and grant DTO can only say executionAllowed = false.
        Assert.Contains("ExecutionAllowed: false", File.ReadAllText(Path.Combine(root, "src/Shiva.DevOps.Application/GovernanceApprovalService.cs")), StringComparison.Ordinal);
        Assert.DoesNotContain("ExecutionAllowed: true", string.Concat(GovernanceSources.Select(p => File.ReadAllText(Path.Combine(root, p)))), StringComparison.Ordinal);
    }

    [Fact]
    [Trait("Scenario", "P02-T30")]
    [Trait("Scenario", "P02-T56")]
    public void GovernanceRespectsLayeringAndRegistersOnlySyntheticServices()
    {
        Assert.Contains(typeof(GovernancePlanningService).Assembly, new[] { Application });
        Assert.Contains(typeof(GovernanceStore).Assembly, new[] { Infrastructure });
        Assert.Contains(typeof(Milestone).Assembly, new[] { Domain });
        var config = new Microsoft.Extensions.Configuration.ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["ConnectionStrings:Sdm"] = "Host=127.0.0.1;Database=x;Username=x",
        }).Build();
        var services = DependencyInjection.AddSdmInfrastructure(new Microsoft.Extensions.DependencyInjection.ServiceCollection(), config);
        Assert.Contains(services, d => d.ServiceType == typeof(IGovernanceStore) && d.ImplementationType == typeof(GovernanceStore));
        Assert.Contains(services, d => d.ServiceType == typeof(IGovernanceFaults) && d.ImplementationType == typeof(NoGovernanceFaults));
        Assert.Contains(services, d => d.ServiceType == typeof(IGitHubObserver) && d.ImplementationType == typeof(SyntheticGitHubObserver));
        Assert.DoesNotContain(services, d => d.ImplementationType == typeof(GitHubObserver));
    }

    [Fact]
    [Trait("Scenario", "P02-T15")]
    [Trait("Scenario", "P02-T46")]
    public void GovernanceControllersRequireAuthentication()
    {
        foreach (var type in new[] { typeof(Shiva.DevOps.Api.GovernancePlanningController), typeof(Shiva.DevOps.Api.GovernanceAuthorityController), typeof(Shiva.DevOps.Api.GovernanceKnowledgeController) })
        {
            Assert.True(typeof(Shiva.DevOps.Api.GovernanceControllerBase).IsAssignableFrom(type));
            Assert.DoesNotContain(type.GetMethods(), m => m.GetCustomAttributes(typeof(Microsoft.AspNetCore.Authorization.AllowAnonymousAttribute), true).Length > 0);
        }

        var attribute = typeof(Shiva.DevOps.Api.GovernanceControllerBase).GetCustomAttributes(typeof(Microsoft.AspNetCore.Authorization.AuthorizeAttribute), true);
        Assert.Single(attribute);
    }

    [Fact]
    [Trait("Scenario", "P02-T49")]
    public void FrontendNeverRendersRawHtml()
    {
        var root = FindRepositoryRoot();
        foreach (var file in Directory.GetFiles(Path.Combine(root, "frontend", "src"), "*.*", SearchOption.AllDirectories).Where(f => f.EndsWith(".vue", StringComparison.Ordinal) || f.EndsWith(".ts", StringComparison.Ordinal)))
        {
            var text = File.ReadAllText(file);
            Assert.False(text.Contains("v-html", StringComparison.Ordinal), file);
            Assert.False(text.Contains("innerHTML", StringComparison.Ordinal), file);
            Assert.False(text.Contains("localStorage", StringComparison.Ordinal) || text.Contains("sessionStorage", StringComparison.Ordinal), file);
            Assert.False(text.Contains("eval(", StringComparison.Ordinal), file);
        }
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
