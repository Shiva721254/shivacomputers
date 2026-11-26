using System.Globalization;
using System.Text.Json;
using Shiva.DevOps.Application;
using Shiva.DevOps.Domain;

namespace Shiva.DevOps.Tests;

/// <summary>Pure domain rules: paths, canonicalization, dependency graph, lifecycle and limits (no database).</summary>
public sealed class GovernanceDomainTests
{
    private static readonly Guid P = Guid.Parse("01900000-0000-7000-8000-000000000001");
    private static readonly DateTimeOffset Now = new(2026, 11, 26, 12, 0, 0, TimeSpan.Zero);

    [Theory]
    [Trait("Scenario", "P02-T10")]
    [InlineData("/etc/passwd")]
    [InlineData("\\\\server\\share")]
    [InlineData("src\\app.cs")]
    [InlineData("../secret")]
    [InlineData("src/../../x")]
    [InlineData("src/./a")]
    [InlineData("src//a")]
    [InlineData("src/a/")]
    [InlineData("%2e%2e/x")]
    [InlineData("src/a\u0001b")]
    [InlineData("src/CON")]
    [InlineData("src/nul.txt")]
    [InlineData(".git/config")]
    [InlineData("src/*.cs")]
    [InlineData("src/a?.cs")]
    [InlineData("src/[ab].cs")]
    [InlineData("C:/x")]
    [InlineData("")]
    [InlineData("src/caf\u00e9.cs")]
    public void UnsafePathsAreRejected(string path) =>
        Assert.Throws<DomainValidationException>(() => ScopePaths.Validate(path, "path"));

    [Fact]
    [Trait("Scenario", "P02-T10")]
    public void CaseAndPrefixCollisionsAreRejected()
    {
        Assert.Equal("src/app.cs", ScopePaths.Validate("src/app.cs", "path"));
        Assert.Throws<DomainValidationException>(() => ScopePaths.EnsureNoCollisions(["src/App.cs", "src/app.cs"], "scope"));
        Assert.Throws<DomainValidationException>(() => ScopePaths.EnsureNoCollisions(["src", "src/app.cs"], "scope"));
        Assert.Throws<DomainValidationException>(() => ScopePaths.EnsureNoCollisions(["src/a.cs", "src/a.cs"], "scope"));
        ScopePaths.EnsureNoCollisions(["src/a.cs", "src/b.cs", "srcx/a.cs"], "scope");
    }

    [Fact]
    [Trait("Scenario", "P02-T10")]
    public void UnsupportedModesAreRejected()
    {
        foreach (var mode in new[] { "120000", "160000", "040000", "100664", "644" })
        {
            Assert.Throws<DomainValidationException>(() => Inventory.Validate([new InventoryEntry("a.txt", new string('a', 40), mode)]));
        }

        Assert.Single(Inventory.Validate([new InventoryEntry("a.txt", new string('a', 40), "100755")]));
    }

    [Fact]
    [Trait("Scenario", "P02-T11")]
    public void CanonicalDigestIsStableAcrossOrderingLocaleAndOffsets()
    {
        var a = Canonical.SerializeText(Canonical.Obj(("b", 2), ("a", "Prose — ünïcødé ✓ \"quoted\" <tag>"), ("t", new DateTimeOffset(2026, 11, 26, 13, 0, 0, TimeSpan.FromHours(1)))));
        var b = Canonical.SerializeText(Canonical.Obj(("t", new DateTimeOffset(2026, 11, 26, 12, 0, 0, TimeSpan.Zero)), ("a", "Prose — ünïcødé ✓ \"quoted\" <tag>"), ("b", 2)));
        Assert.Equal(a, b);
        var previous = CultureInfo.CurrentCulture;
        try
        {
            // The build runs in globalization-invariant mode (no ICU); a culture switch is attempted only when supported.
            CultureInfo.CurrentCulture = CultureInfo.GetCultures(CultureTypes.AllCultures).FirstOrDefault(x => x.Name == "tr-TR") ?? CultureInfo.InvariantCulture;
            var c = Canonical.SerializeText(Canonical.Obj(("a", "Prose — ünïcødé ✓ \"quoted\" <tag>"), ("b", 2), ("t", new DateTimeOffset(2026, 11, 26, 12, 0, 0, TimeSpan.Zero))));
            Assert.Equal(a, c);
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }

        Assert.Equal("{\"a\":\"Prose — ünïcødé ✓ \\\"quoted\\\" <tag>\",\"b\":2,\"t\":\"2026-11-26T12:00:00.0000000Z\"}", a);
        var digest = Canonical.Digest("proposal", a);
        Assert.Matches("^[0-9a-f]{64}$", digest);
        Assert.NotEqual(digest, Canonical.Digest("grant", a));                 // domain separation by kind
        Assert.NotEqual(digest, Canonical.Digest("proposal", a.Replace("b\":2", "b\":3", StringComparison.Ordinal)));
        WriteVectors(a, digest);
    }

    [Fact]
    [Trait("Scenario", "P02-T11")]
    public void DuplicateAndUnknownJsonMembersAreRejected()
    {
        Assert.ThrowsAny<JsonException>(() => JsonSerializer.Deserialize<ApproveRequest>("{\"proposalDigest\":\"a\",\"proposalDigest\":\"b\",\"acknowledged\":true}", GovernanceJson.Options));
        Assert.ThrowsAny<JsonException>(() => JsonSerializer.Deserialize<ApproveRequest>("{\"proposalDigest\":\"a\",\"acknowledged\":true,\"actor\":\"owner\"}", GovernanceJson.Options));
        Assert.ThrowsAny<JsonException>(() => JsonSerializer.Deserialize<ApproveRequest>("{\"ProposalDigest\":\"a\",\"acknowledged\":true}", GovernanceJson.Options));
        Assert.ThrowsAny<JsonException>(() => JsonSerializer.Deserialize<ApproveRequest>("{\"proposalDigest\":\"a\",\"acknowledged\":\"true\"}", GovernanceJson.Options));
        Assert.ThrowsAny<JsonException>(() => JsonSerializer.Deserialize<EvaluateRequest>("{\"taskId\":\"01900000-0000-7000-8000-000000000001\",\"operation\":3}", GovernanceJson.Options));
        var nested = string.Concat(Enumerable.Repeat("{\"a\":", 20)) + "1" + new string('}', 20);
        Assert.ThrowsAny<JsonException>(() => JsonSerializer.Deserialize<JsonElement>(nested, GovernanceJson.Options));
    }

    [Fact]
    [Trait("Scenario", "P02-T04")]
    public void SelfDirectAndIndirectCyclesAreDetected()
    {
        Guid a = Guid.CreateVersion7(), b = Guid.CreateVersion7(), c = Guid.CreateVersion7();
        Assert.Throws<GovernanceRuleException>(() => TaskDependency.Create(P, a, a, Now));
        (Guid, Guid)[] edges = [(a, b), (b, c)];
        Assert.True(DependencyGraph.WouldCycle(edges, b, a));
        Assert.True(DependencyGraph.WouldCycle(edges, c, a));
        Assert.False(DependencyGraph.WouldCycle(edges, a, c));
        Assert.Equal(DependencyGraph.Digest([(a, b), (b, c)]), DependencyGraph.Digest([(b, c), (a, b)]));
    }

    [Fact]
    [Trait("Scenario", "P02-T01")]
    public void MilestoneTransitionsAreEnforced()
    {
        var m = Milestone.Create(P, "M1", "Milestone", "d", Now);
        Assert.Equal(MilestoneState.Draft, m.State);
        Assert.Throws<GovernanceRuleException>(() => m.Update(null, null, MilestoneState.Closed, [], Now));
        m.Update(null, null, MilestoneState.Active, [], Now);
        Assert.Equal(MilestoneState.Active, m.State);
        var exec = DevelopmentTask.Create(P, m.Id, "T-1", "Exec", "Objective", DevelopmentTaskType.Execution, Now);
        Assert.Throws<GovernanceRuleException>(() => m.Update(null, null, MilestoneState.Closed, [exec], Now));
        Assert.Throws<GovernanceRuleException>(() => m.Update(null, null, MilestoneState.Closed, [], Now));
        var plan = DevelopmentTask.Create(P, m.Id, "T-2", "Plan", "Objective", DevelopmentTaskType.Planning, Now);
        plan.Update(null, null, DevelopmentTaskState.Ready, null, null, true, Guid.CreateVersion7(), Now);
        plan.Update(null, null, DevelopmentTaskState.PlanningComplete, null, "docs/plan.md", true, Guid.CreateVersion7(), Now);
        m.Update(null, null, MilestoneState.Closed, [plan], Now);
        Assert.Equal(MilestoneState.Closed, m.State);
        Assert.Throws<GovernanceRuleException>(() => m.Update(null, null, MilestoneState.Active, [], Now));
    }

    [Fact]
    [Trait("Scenario", "P02-T02")]
    public void RequirementRevisionDigestsDifferAndCriteriaAreValidated()
    {
        var req = Guid.CreateVersion7();
        var r1 = RequirementRevision.Create(P, req, 1, "Title", "Body", [new AcceptanceCriterion("AC-1", "One")], Guid.CreateVersion7(), Now);
        var r2 = RequirementRevision.Create(P, req, 2, "Title", "Body changed", [new AcceptanceCriterion("AC-1", "One")], Guid.CreateVersion7(), Now);
        Assert.NotEqual(r1.ContentDigest, r2.ContentDigest);
        Assert.Throws<DomainValidationException>(() => RequirementRevision.Create(P, req, 3, "T", "B", [new("AC-1", "a"), new("AC-1", "b")], Guid.CreateVersion7(), Now));
        Assert.Throws<DomainValidationException>(() => RequirementRevision.Create(P, req, 3, "T", "B", [], Guid.CreateVersion7(), Now));
    }

    [Fact]
    [Trait("Scenario", "P02-T03")]
    public void TaskTypesAndCompletionRules()
    {
        var exec = DevelopmentTask.Create(P, Guid.CreateVersion7(), "T-1", "Task", "Objective", DevelopmentTaskType.Execution, Now);
        Assert.Equal(DevelopmentTaskState.Draft, exec.State);
        Assert.Equal(1, exec.Version);
        exec.Update(null, null, DevelopmentTaskState.Ready, null, null, true, Guid.CreateVersion7(), Now);
        Assert.ThrowsAny<Exception>(() => exec.Update(null, null, DevelopmentTaskState.PlanningComplete, null, "docs/x.md", true, Guid.CreateVersion7(), Now));
        Assert.Equal(2, exec.Version);
        var plan = DevelopmentTask.Create(P, Guid.CreateVersion7(), "T-2", "Plan", "Objective", DevelopmentTaskType.Planning, Now);
        plan.Update(null, null, DevelopmentTaskState.Ready, null, null, true, Guid.CreateVersion7(), Now);
        Assert.ThrowsAny<Exception>(() => plan.Update(null, null, DevelopmentTaskState.PlanningComplete, null, null, true, Guid.CreateVersion7(), Now));
        Assert.ThrowsAny<Exception>(() => plan.Update(null, null, DevelopmentTaskState.PlanningComplete, null, "docs/x.md", false, Guid.CreateVersion7(), Now));
    }

    [Fact]
    [Trait("Scenario", "P02-T48")]
    public void HandoffReferencesAreSafeMetadataWithDigest()
    {
        var a = Guid.CreateVersion7();
        var h = HandoffCheckpoint.Create(P, null, null, "Summary", "Next", [new EvidenceReference("Report", "https://example.test/r", new string('a', 64))], a, Now);
        Assert.Matches("^[0-9a-f]{64}$", h.SnapshotDigest);
        Assert.Contains("\"evidenceVerified\"", Canonical.SerializeText(Canonical.Obj(("evidenceVerified", false))), StringComparison.Ordinal);
        Assert.Throws<DomainValidationException>(() => HandoffCheckpoint.Create(P, null, null, "S", "N", [new EvidenceReference("x", "\\\\host\\share", null)], a, Now));
        Assert.Throws<DomainValidationException>(() => HandoffCheckpoint.Create(P, null, null, "S", "N", [new EvidenceReference("x", "file:///etc/passwd", null)], a, Now));
        Assert.Throws<DomainValidationException>(() => HandoffCheckpoint.Create(P, null, null, "S", "N", Enumerable.Repeat(new EvidenceReference("x", "r", null), 21).ToList(), a, Now));
    }

    [Fact]
    [Trait("Scenario", "P02-T47")]
    public void RiskScoreAndDispositionReasons()
    {
        var r = RiskRecord.Create(P, null, "R-1", "Risk", "Description", 4, 5, "Mitigate", Guid.CreateVersion7(), null, Now);
        Assert.Equal(20, r.Score);
        Assert.Throws<DomainValidationException>(() => RiskRecord.Create(P, null, "R-2", "Risk", "D", 6, 1, "T", Guid.CreateVersion7(), null, Now));
        Assert.Throws<DomainValidationException>(() => r.Update(null, null, null, null, null, null, null, RiskState.Accepted, null, Now));
        r.Update(null, null, null, null, null, null, null, RiskState.Accepted, "Accepted for the synthetic phase.", Now);
        Assert.Equal(2, r.Version);
    }

    [Fact]
    [Trait("Scenario", "P02-T39")]
    public void EffectivePolicyIsTheIntersection()
    {
        var project = new PolicyProfile([GovernanceOperation.PlanAssignment, GovernanceOperation.LocalImplement, GovernanceOperation.LocalVerify], ["feature/"], ["docs/a.md"], 48, 200, false);
        var repo = new PolicyProfile([GovernanceOperation.LocalImplement], ["feature/", "remediation/"], ["secrets/k"], 168, 500, true);
        var e = EffectivePolicy.From(PolicyProfile.Validate(project), PolicyProfile.Validate(repo));
        Assert.Equal([GovernanceOperation.LocalImplement], e.Operations.ToArray());
        Assert.Equal(48, e.MaxGrantHours);
        Assert.Equal(200, e.MaxScopeEntries);
        Assert.True(e.RequireIndependentReview);
        Assert.True(e.AllowsRef("feature/x"));
        Assert.False(e.AllowsRef("remediation/x"));
        Assert.True(e.IsProtectedPath("docs/a.md"));
        Assert.True(e.IsProtectedPath("secrets/k"));
        Assert.True(e.IsProtectedPath(".github/workflows/ci.yml"));
        Assert.Throws<DomainValidationException>(() => PolicyProfile.Validate(project with { MaxGrantHours = 169 }));
        Assert.Throws<DomainValidationException>(() => PolicyProfile.Validate(project with { AllowedRefPrefixes = ["main"] }));
    }

    [Fact]
    [Trait("Scenario", "P02-T19")]
    public void ProtectedRefsAndWorkRefs()
    {
        foreach (var r in new[] { "main", "master", "production", "release", "release/1.0", "production/eu", "trunk" })
        {
            Assert.True(GovernanceRefs.IsProtected(r, "trunk"), r);
        }

        Assert.False(GovernanceRefs.IsProtected("feature/x", "main"));
        Assert.True(GovernanceRefs.IsWorkRef("feature/x"));
        Assert.True(GovernanceRefs.IsWorkRef("remediation/y"));
        Assert.False(GovernanceRefs.IsWorkRef("develop"));
        Assert.False(GovernanceRefs.IsWorkRef("feature/"));
    }

    [Fact]
    [Trait("Scenario", "P02-T16")]
    public void ProposalExpiryIsBounded()
    {
        Assert.ThrowsAny<Exception>(() => ApprovalProposal.Create(Guid.CreateVersion7(), P, "P-1", "{}", Guid.CreateVersion7(), Now, Now));
        Assert.ThrowsAny<Exception>(() => ApprovalProposal.Create(Guid.CreateVersion7(), P, "P-1", "{}", Guid.CreateVersion7(), Now, Now.AddDays(7).AddTicks(10)));
        var ok = ApprovalProposal.Create(Guid.CreateVersion7(), P, "P-1", "{}", Guid.CreateVersion7(), Now, Now.AddDays(7));
        Assert.Equal(Canonical.Digest("proposal", "{}"), ok.ProposalDigest);
    }

    private static void WriteVectors(string canonical, string digest)
    {
        if (Environment.GetEnvironmentVariable("SDM_EVIDENCE_DIR") is not { Length: > 0 } dir)
        {
            return;
        }

        var vectors = new[]
        {
            new { kind = "proposal", canonical, digest },
            new { kind = "grant", canonical, digest = Canonical.Digest("grant", canonical) },
            new { kind = "policy", canonical = PolicyProfile.BuiltIn.CanonicalText(), digest = PolicySnapshot.BuiltInDigest },
            new { kind = "inventory", canonical = Inventory.CanonicalText([new InventoryEntry("b.txt", new string('b', 40), "100644"), new InventoryEntry("a.txt", new string('a', 40), "100755")]),
                  digest = Canonical.Digest("inventory", Inventory.CanonicalText([new InventoryEntry("a.txt", new string('a', 40), "100755"), new InventoryEntry("b.txt", new string('b', 40), "100644")])) },
        };
        File.WriteAllText(Path.Combine(dir, "CANONICALIZATION-VECTORS.json"), JsonSerializer.Serialize(new
        {
            scheme = "SDM-CANON-1",
            rule = "digest = lowercase hex SHA-256 of UTF-8 \"SDM:<kind>:v1\\n\" followed by canonical JSON bytes (sorted keys, no whitespace, UTC 7-digit timestamps)",
            vectors,
        }, new JsonSerializerOptions { WriteIndented = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping }));
    }

    [Fact]
    [Trait("Scenario", "P02-R01-T09")]
    public void ExportDigestMatchesAGoldenVectorComputedOutsideDotNet()
    {
        // QA-9: expected hex computed with Python hashlib over b"SDM:assignment-export:v1\n" + b'{"a":1,"b":[true,null,"x"]}'
        // (keys sorted, exportDigest dropped, compact). Recorded in evidence as GOLDEN-DIGEST-VECTOR-R01.txt.
        var body = System.Text.Encoding.UTF8.GetBytes("{ \"exportDigest\": \"ignored\", \"b\": [true, null, \"x\"], \"a\": 1 }");
        Assert.Equal("0d2e8a1cef163f6e6f963a137412aed0f76e1795f986c66f8509bff3332c0ee9", Application.GovernanceExportService.PayloadDigest(body, "assignment-export"));
    }

    [Fact]
    [Trait("Scenario", "P02-R01-T11-partial")]
    [Trait("KnownLimitation", "R01-IR-05")]
    [Trait("Scenario", "P02-R01-T09")]
    public void ExportCanonicalizationVectors()
    {
        // Ordering, explicit nulls, arrays in order, booleans, invariant integers, UTC timestamps, non-ASCII prose.
        var json = "{\"z\":null,\"a\":[3,1,2],\"m\":{\"y\":true,\"b\":-9007199254740991},\"t\":\"2026-11-26T12:00:00.0000000Z\",\"s\":\"Résumé ✓ 漢字 😀 <&>\",\"exportDigest\":\"ignored\"}";
        var reordered = "{\"exportDigest\":\"other\",\"s\":\"Résumé ✓ 漢字 😀 <&>\",\"t\":\"2026-11-26T12:00:00.0000000Z\",\"m\":{\"b\":-9007199254740991,\"y\":true},\"a\":[3,1,2],\"z\":null}";
        var d1 = GovernanceExportService.PayloadDigest(System.Text.Encoding.UTF8.GetBytes(json), "assignment-export");
        Assert.Equal(d1, GovernanceExportService.PayloadDigest(System.Text.Encoding.UTF8.GetBytes(reordered), "assignment-export"));
        Assert.Equal(d1, GovernanceApiTests.IndependentDigest(json, "assignment-export"));
        Assert.NotEqual(d1, GovernanceExportService.PayloadDigest(System.Text.Encoding.UTF8.GetBytes(json.Replace("[3,1,2]", "[1,2,3]", StringComparison.Ordinal)), "assignment-export"));
        Assert.NotEqual(d1, GovernanceExportService.PayloadDigest(System.Text.Encoding.UTF8.GetBytes(json.Replace("\"z\":null", "\"z\":\"\"", StringComparison.Ordinal)), "assignment-export"));
        Assert.NotEqual(d1, GovernanceExportService.PayloadDigest(System.Text.Encoding.UTF8.GetBytes(json.Replace("\"z\":null,", string.Empty, StringComparison.Ordinal)), "assignment-export"));
        Assert.NotEqual(d1, GovernanceExportService.PayloadDigest(System.Text.Encoding.UTF8.GetBytes(json), "handoff-export"));
        Assert.Equal(GovernanceExportService.PayloadDigest(System.Text.Encoding.UTF8.GetBytes("{\"s\":\"\\u00e9\"}"), "k"), GovernanceExportService.PayloadDigest(System.Text.Encoding.UTF8.GetBytes("{\"s\":\"é\"}"), "k"));
        Assert.ThrowsAny<Exception>(() => GovernanceExportService.PayloadDigest(System.Text.Encoding.UTF8.GetBytes("{\"a\":1,\"a\":2}"), "k"));
        Assert.ThrowsAny<Exception>(() => GovernanceExportService.PayloadDigest(System.Text.Encoding.UTF8.GetBytes("{\"a\":1.5}"), "k"));
        // Observed limitation (internal finding R01-IR-05): the build sets InvariantGlobalization=true, under which
        // string.Normalize(FormC) does not compose. Canonical bytes are therefore deterministic over the supplied code
        // points, but decomposed and composed forms hash differently. Fixing it needs protected files (Domain,
        // Directory.Build.props), so it is reported, not changed. This assertion records the actual behaviour.
        Assert.NotEqual(GovernanceExportService.PayloadDigest(System.Text.Encoding.UTF8.GetBytes("{\"s\":\"e\u0301\"}"), "k"), GovernanceExportService.PayloadDigest(System.Text.Encoding.UTF8.GetBytes("{\"s\":\"\u00e9\"}"), "k"));
        Assert.ThrowsAny<Exception>(() => GovernanceExportService.PayloadDigest(System.Text.Encoding.UTF8.GetBytes("[1]"), "k"));
        Assert.Equal("2026-11-26T12:00:00.0000000Z", GovText.Stamp(new DateTimeOffset(2026, 11, 26, 13, 0, 0, TimeSpan.FromHours(1))));
        Assert.Equal("2026-11-26T12:00:00.1234560Z", GovText.Stamp(new DateTimeOffset(2026, 11, 26, 12, 0, 0, TimeSpan.Zero).AddTicks(1234567)));

        if (Environment.GetEnvironmentVariable("SDM_EVIDENCE_DIR") is { Length: > 0 } dir)
        {
            File.WriteAllText(Path.Combine(dir, "CANONICALIZATION-VECTORS-R01.json"), JsonSerializer.Serialize(new
            {
                scheme = "SDM-CANON-1 export digest",
                rule = "Parse the response body; drop the top-level exportDigest member; write canonical JSON (ordinal key order at every level, arrays in order, explicit null, true/false, integers only, strings NFC with relaxed escaping); SHA-256 of UTF-8 \"SDM:<kind>:v1\\n\" + bytes; lowercase hex.",
                vectors = new object[]
                {
                    new { kind = "assignment-export", input = json, digest = d1 },
                    new { kind = "assignment-export", input = reordered, digest = d1, note = "same members, different order and exportDigest" },
                    new { kind = "handoff-export", input = json, digest = GovernanceExportService.PayloadDigest(System.Text.Encoding.UTF8.GetBytes(json), "handoff-export") },
                    new { kind = "k", input = "{\"s\":\"\\u00e9\"}", digest = GovernanceExportService.PayloadDigest(System.Text.Encoding.UTF8.GetBytes("{\"s\":\"é\"}"), "k"), note = "escaped and literal NFC text are equal" },
                },
                rejected = new[] { "duplicate keys", "non-integer numbers", "non-object root" },
                normalization = "NOT effective in this build (InvariantGlobalization=true): strings are hashed as supplied; decomposed and composed forms differ (finding R01-IR-05)",
            }, new JsonSerializerOptions { WriteIndented = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping }));
        }
    }
}
