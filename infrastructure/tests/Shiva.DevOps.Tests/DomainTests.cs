using Shiva.DevOps.Domain;

namespace Shiva.DevOps.Tests;

public sealed class DomainTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 26, 10, 0, 0, TimeSpan.Zero);

    [Theory]
    [InlineData("web", "WEB")]
    [InlineData(" Shiva-Web1 ", "SHIVA-WEB1")]
    public void ProjectCodesAreNormalized(string input, string expected) => Assert.Equal(expected, Project.ValidateCode(input));

    [Theory]
    [InlineData("")]
    [InlineData("1ABC")]
    [InlineData("A")]
    [InlineData("AB CD")]
    [InlineData("A<script>")]
    public void InvalidProjectCodesAreRejected(string input) => Assert.Throws<DomainValidationException>(() => Project.ValidateCode(input));

    [Fact]
    public void ProjectUpdateRequiresCurrentVersion()
    {
        var project = Project.Create("WEB", "Website", Now);
        project.Update(1, "Website 2", null, Now.AddMinutes(1));
        Assert.Equal(2, project.Version);
        Assert.Throws<StaleVersionException>(() => project.Update(1, "stale", null, Now.AddMinutes(2)));
    }

    [Theory]
    [InlineData("0123456789abcdef0123456789abcdef01234567", true)]
    [InlineData("0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef", true)]
    [InlineData("0123456789ABCDEF0123456789abcdef01234567", false)]
    [InlineData("0123456789abcdef", false)]
    [InlineData("zz23456789abcdef0123456789abcdef01234567", false)]
    public void GitHashesAcceptSha1AndSha256HexOnly(string value, bool valid) => Assert.Equal(valid, GitHashes.IsValid(value));

    [Theory]
    [InlineData("main", true)]
    [InlineData("feature/x", true)]
    [InlineData("../evil", false)]
    [InlineData("a..b", false)]
    [InlineData("bad name", false)]
    [InlineData("x.lock", false)]
    public void BranchNamesAreValidated(string name, bool valid)
    {
        if (valid)
        {
            Assert.Equal(name, RefNames.Validate(name));
        }
        else
        {
            Assert.Throws<DomainValidationException>(() => RefNames.Validate(name));
        }
    }

    [Fact]
    public void ExternalIdsArePositive()
    {
        Assert.Throws<DomainValidationException>(() => GitHubAccount.Create(0, "acme", GitHubAccountType.User));
        Assert.Throws<DomainValidationException>(() => GitHubAccount.Create(-5, "acme", GitHubAccountType.User));
    }

    [Fact]
    public void OlderObservationsNeverOverwriteNewerOnes()
    {
        var repo = Repository.Discover(Guid.NewGuid(), 42, "acme/one", RepositoryVisibility.Private, "main", false, ProviderMode.Synthetic, Now);
        Assert.False(repo.ApplyObservation(repo.AccountId, "acme/renamed", RepositoryVisibility.Private, "main", false, Now.AddMinutes(-5)));
        Assert.Equal("acme/one", repo.Name);
        Assert.True(repo.ApplyObservation(repo.AccountId, "acme/renamed", RepositoryVisibility.Private, "main", false, Now.AddMinutes(5)));
        Assert.Equal("acme/renamed", repo.Name);
        Assert.Equal(42, repo.ExternalId);
    }

    [Theory]
    [Trait("Scenario", "P01-T27")]
    [InlineData(1, 0.0)]
    [InlineData(2, 1.0)]
    [InlineData(3, 0.5)]
    [InlineData(30, 1.0)]
    public void BackoffIsBoundedAndGrows(int attempt, double jitter)
    {
        var delay = SyncJob.Backoff(attempt, null, jitter);
        Assert.InRange(delay, TimeSpan.FromSeconds(4), TimeSpan.FromMinutes(15));
        Assert.True(SyncJob.Backoff(attempt + 1, null, 0.5) >= SyncJob.Backoff(attempt, null, 0.5) || delay == TimeSpan.FromMinutes(15));
    }

    [Fact]
    [Trait("Scenario", "P01-T27")]
    public void ProviderRetryAfterIsRespectedButCapped()
    {
        Assert.Equal(TimeSpan.FromSeconds(120), SyncJob.Backoff(1, TimeSpan.FromSeconds(120), 0.5));
        Assert.Equal(TimeSpan.FromMinutes(15), SyncJob.Backoff(1, TimeSpan.FromHours(3), 0.5));
    }

    [Fact]
    public void NonCompletedRunsCannotHaveAConclusion() =>
        Assert.Throws<DomainValidationException>(() => PipelineObservation.Observe(Guid.NewGuid(), 1, 1, "ci", new string('a', 40), PipelineStatus.InProgress, PipelineConclusion.Failure, Now));

    [Fact]
    public void ProviderTextIsSanitized() => Assert.Equal("title", SafeText.Truncate("ti\u0000tle\n", 10));

    [Fact]
    public void IdempotencyKeysAreValidated() =>
        Assert.Throws<DomainValidationException>(() => SyncJob.Request(Guid.NewGuid(), "short", "f", "user:x", Now));

    [Fact]
    public void AccessLostOnlyBySeparateOperationAndStaleKeepsData()
    {
        var access = InstallationRepository.Seen(Guid.NewGuid(), Guid.NewGuid(), false, Now);
        access.MarkStale();
        Assert.Equal(AccessState.Stale, access.AccessState);
        access.MarkSeen(false, Now.AddMinutes(1));
        Assert.Equal(AccessState.Accessible, access.AccessState);
        access.MarkAccessLost();
        Assert.Equal(AccessState.AccessLost, access.AccessState);
    }

    [Theory]
    [Trait("Scenario", "R01-T15")]
    [InlineData(0, false)]
    [InlineData(2, false)]
    [InlineData(3, true)]
    [InlineData(4, true)]
    public void AttemptBudgetIsExhaustedAtMaximumAttempts(int attempts, bool exhausted) =>
        Assert.Equal(exhausted, SyncJob.IsExhausted(attempts));

    [Fact]
    [Trait("Scenario", "R01-T10")]
    public void OnlyCompleteErrorFreeCollectionsAreAuthoritative()
    {
        Assert.True(Shiva.DevOps.Application.CollectionState.Complete.IsAuthoritative);
        Assert.False(new Shiva.DevOps.Application.CollectionState(Shiva.DevOps.Application.ObservationStatus.Partial, Shiva.DevOps.Application.ObserverError.None).IsAuthoritative);
        var notModified = new Shiva.DevOps.Application.CollectionState(Shiva.DevOps.Application.ObservationStatus.Stale, Shiva.DevOps.Application.ObserverError.NotModified);
        Assert.False(notModified.IsAuthoritative);
        Assert.True(notModified.IsNotModified);
    }
}
