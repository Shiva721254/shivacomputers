using Microsoft.Extensions.DependencyInjection;
using Shiva.DevOps.Application;
using Shiva.DevOps.Domain;
using Shiva.DevOps.Infrastructure;

namespace Shiva.DevOps.Tests;

/// <summary>SDM-P04-F08: an operator gives a separate account the Auditor role so it can give the independent review.</summary>
public sealed class ReviewerAccountTests
{
    [Fact]
    [Trait("Scenario", "P04-T16")]
    public async Task OperatorGrantsAuditorToASeparateAccountOnly()
    {
        await using var f = await GovFlow.StartAsync();
        var code = await f.Db.ScalarAsync<string>($"SELECT code FROM sdm.projects WHERE id = '{f.ProjectId}'");
        var reviewer = await f.Api.ProvisionAsync(Roles.Member, enrolMfa: false);
        var email = reviewer.Email;
        var ownerEmail = f.Owner.Email;

        Task<string> Grant(string mail, ProjectRole role) => f.Api.ScopeAsync(sp => sp.GetRequiredService<SdmSetup>().GrantMembershipByEmailAsync(mail, code, role, CancellationToken.None));

        Assert.Contains("Auditor", await Grant(email, ProjectRole.Auditor));
        Assert.Contains("already a member", (await Assert.ThrowsAsync<InvalidOperationException>(() => Grant(email, ProjectRole.Observer))).Message);
        Assert.Contains("separate account", (await Assert.ThrowsAsync<InvalidOperationException>(() => Grant(ownerEmail, ProjectRole.Auditor))).Message);
        Assert.Equal(1L, await f.Count("project_memberships", $"user_id = '{reviewer.Id}' AND role = 'Auditor'"));
    }
}
