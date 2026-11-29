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
    [Trait("Scenario", "P02-R01-T11")]
    [Trait("Scenario", "P02-R01-T09")]
    [Trait("Scenario", "P02-R02-T03")]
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
        // R02 resolves R01-IR-05: ICU globalization is enabled, so decomposed and composed forms hash identically.
        Assert.Equal(GovernanceExportService.PayloadDigest(System.Text.Encoding.UTF8.GetBytes("{\"s\":\"e\u0301\"}"), "k"), GovernanceExportService.PayloadDigest(System.Text.Encoding.UTF8.GetBytes("{\"s\":\"\u00e9\"}"), "k"));
        Assert.ThrowsAny<Exception>(() => GovernanceExportService.PayloadDigest(System.Text.Encoding.UTF8.GetBytes("[1]"), "k"));
        Assert.Equal("2026-11-26T12:00:00.0000000Z", GovText.Stamp(new DateTimeOffset(2026, 11, 26, 13, 0, 0, TimeSpan.FromHours(1))));
        Assert.Equal("2026-11-26T12:00:00.1234560Z", GovText.Stamp(new DateTimeOffset(2026, 11, 26, 12, 0, 0, TimeSpan.Zero).AddTicks(1234567)));

        if (Environment.GetEnvironmentVariable("SDM_EVIDENCE_DIR") is { Length: > 0 } dir)
        {
            File.WriteAllText(Path.Combine(dir, "CANONICALIZATION-VECTORS-R02.json"), JsonSerializer.Serialize(new
            {
                scheme = "SDM-CANON-2 export digest",
                rule = "Parse the response body; drop the top-level exportDigest member; write canonical JSON (ordinal key order at every level, arrays in order, explicit null, true/false, integers only, strings NFC with relaxed escaping); SHA-256 of UTF-8 \"SDM:<kind>:v1\\n\" + bytes; lowercase hex.",
                vectors = new object[]
                {
                    new { kind = "assignment-export", input = json, digest = d1 },
                    new { kind = "assignment-export", input = reordered, digest = d1, note = "same members, different order and exportDigest" },
                    new { kind = "handoff-export", input = json, digest = GovernanceExportService.PayloadDigest(System.Text.Encoding.UTF8.GetBytes(json), "handoff-export") },
                    new { kind = "k", input = "{\"s\":\"\\u00e9\"}", digest = GovernanceExportService.PayloadDigest(System.Text.Encoding.UTF8.GetBytes("{\"s\":\"é\"}"), "k"), note = "escaped and literal NFC text are equal" },
                },
                rejected = new[] { "duplicate keys", "non-integer numbers", "non-object root" },
                normalization = "Effective (R02): string values are NFC-normalized via ICU; decomposed and composed forms produce identical digests (R01-IR-05 resolved)",
                nfcVector = new { input = "{\"s\":\"e\\u0301\"}", digest = GovernanceExportService.PayloadDigest(System.Text.Encoding.UTF8.GetBytes("{\"s\":\"e\u0301\"}"), "k"), note = "equals the composed vector above" },
            }, new JsonSerializerOptions { WriteIndented = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping }));
        }
    }

    // ------------------------------------------------------------------ R02: globalization and Unicode canonicalization

    /// <summary>Inserts a member before the first (top-level, key-sorted) "code" member.</summary>
    private static string InsertFirst(string doc, string member)
    {
        var at = doc.IndexOf("\"code\":", StringComparison.Ordinal);
        return doc[..at] + member + doc[at..];
    }

    private static string MarkFirst(string doc, string marker) => InsertFirst(doc, $"\"canonicalization\":\"{marker}\",");

    private static readonly (string A, string B)[] EquivalentPairs =   // canonically equivalent forms (either side may be the NFC form)
    [
        ("e\u0301", "\u00e9"),                                   // combining acute
        ("A\u030A", "\u00C5"),                                   // ring above
        ("A\u030A\u0323", "\u1EA0\u030A"),                       // canonical reordering needed (ccc 220 before 230)
        ("A\u0323\u030A", "\u1EA0\u030A"),                       // same marks, already in canonical order
        ("\u1100\u1161\u11A8", "\uAC01"),                        // Hangul jamo -> syllable
        ("\u0928\u093C", "\u0929"),                              // Devanagari nukta: composes normally
        ("\u0915\u093C", "\u0958"),                              // U+0958 is a composition exclusion: both forms -> 0915 093C
        ("\uD834\uDD5E", "\uD834\uDD57\uD834\uDD65"),            // astral composition exclusion decomposes
        ("Z\u0307", "\u017B"),
    ];

    [Fact]
    [Trait("Scenario", "P02-R02-T01")]
    public void RuntimeGlobalizationIsIcuAndNormalizationReallyComposes()
    {
        Assert.False(AppContext.TryGetSwitch("System.Globalization.Invariant", out var invariant) && invariant);
        Assert.True(Canonical.NormalizationAvailable);
        Assert.Equal("\u00e9", "e\u0301".Normalize(System.Text.NormalizationForm.FormC));
        Assert.False("e\u0301".IsNormalized(System.Text.NormalizationForm.FormC));   // invariant mode wrongly reported true
        Assert.Equal("\u0130", "i".ToUpper(new CultureInfo("tr-TR")));                 // real culture data is loaded (ICU)

        // The built application's runtime configuration carries the same setting.
        var api = Path.Combine(AppContext.BaseDirectory, "Shiva.DevOps.Api.runtimeconfig.json");
        Assert.True(File.Exists(api), api);
        {
            using var rc = JsonDocument.Parse(File.ReadAllText(api));
            Assert.False(rc.RootElement.GetProperty("runtimeOptions").GetProperty("configProperties").GetProperty("System.Globalization.Invariant").GetBoolean());
        }
    }

    [Fact]
    [Trait("Scenario", "P02-R02-T02")]
    public void NormalizationProbeDetectsANoOpAndCanonicalizationFailsClosed()
    {
        Assert.False(Canonical.ProbeNormalization(x => x));                                   // what InvariantGlobalization did
        Assert.False(Canonical.ProbeNormalization(_ => throw new PlatformNotSupportedException()));
        Assert.False(Canonical.ProbeNormalization(x => x.Normalize(System.Text.NormalizationForm.FormD)));
        Assert.True(Canonical.ProbeNormalization(x => x.Normalize(System.Text.NormalizationForm.FormC)));
        Assert.Throws<ArgumentOutOfRangeException>(() => Canonical.Serialize("x", (CanonicalRules)7));
        Assert.Null(Canonical.RulesFor("SDM-CANON-3"));
        Assert.Null(Canonical.RulesFor(""));
        Assert.Equal(CanonicalRules.Canon1AsExecuted, Canonical.RulesFor(null));
        Assert.Equal(CanonicalRules.Canon2Nfc, Canonical.RulesFor("SDM-CANON-2"));
    }

    [Fact]
    [Trait("Scenario", "P02-R02-T12")]
    public void WithoutWorkingNormalizationNewCanonicalizationIsRefusedButLegacyVerificationStillWorks()
    {
        // Runs in every lane; the G-INV lane executes this test host with InvariantGlobalization forced on.
        var legacy = "{\"a\":\"e\u0301\"}";
        Assert.True(Canonical.IsCanonical(legacy, CanonicalRules.Canon1AsExecuted));
        Assert.Equal("fc8210957f682bf4fd8e6666a32f047be981073cf22df176ab14d944b3509429", Canonical.Digest("proposal", legacy));   // Python hashlib
        Console.WriteLine($"P02-R02-T12 branch: {(Canonical.NormalizationAvailable ? "icu-available" : "FAIL-CLOSED-INVARIANT")}");
        if (Canonical.NormalizationAvailable)
        {
            Assert.Equal("{\"a\":\"\u00e9\"}", Canonical.SerializeText(Canonical.Obj(("a", "e\u0301"))));
            return;
        }

        Assert.Throws<CanonicalizationUnavailableException>(() => Canonical.SerializeText(Canonical.Obj(("a", "x"))));
        Assert.Throws<CanonicalizationUnavailableException>(() => Canonical.IsCanonical(legacy, CanonicalRules.Canon2Nfc));
        Assert.Throws<CanonicalizationUnavailableException>(() => GovText.Required("t", "plain", 10));
        Assert.Throws<CanonicalizationUnavailableException>(() => ProposalDocuments.CanonicalIntact(MarkFirst(GovernancePersistenceTests.GoldenLegacyDocument, "SDM-CANON-2")));
        Assert.True(ProposalDocuments.CanonicalIntact(GovernancePersistenceTests.GoldenLegacyDocument));     // legacy still verifiable
    }

    [Fact]
    [Trait("Scenario", "P02-R02-T03")]
    public void EquivalentUnicodeRepresentationsProduceIdenticalNewDigests()
    {
        foreach (var (a, b) in EquivalentPairs)
        {
            Assert.Equal(Canonical.SerializeText(Canonical.Obj(("s", a))), Canonical.SerializeText(Canonical.Obj(("s", b))));
            Assert.Equal(Canonical.Digest("proposal", Canonical.SerializeText(Canonical.Obj(("s", a)))), Canonical.Digest("proposal", Canonical.SerializeText(Canonical.Obj(("s", b)))));
            Assert.Equal(GovText.Required("t", a, 100), GovText.Required("t", b, 100));
            Assert.True(GovText.Required("t", a, 100).IsNormalized(System.Text.NormalizationForm.FormC));
            using var ja = JsonDocument.Parse(JsonSerializer.Serialize(new { s = a, n = new[] { a } }));
            using var jb = JsonDocument.Parse(JsonSerializer.Serialize(new { s = b, n = new[] { b } }));
            Assert.Equal(Canonical.SerializeText(ja.RootElement), Canonical.SerializeText(jb.RootElement));
            // Historical rules keep the supplied code points (that is what was actually hashed before R02).
            if (!string.Equals(a, b, StringComparison.Ordinal))
            {
                Assert.NotEqual(Canonical.SerializeText(Canonical.Obj(("s", a)), CanonicalRules.Canon1AsExecuted), Canonical.SerializeText(Canonical.Obj(("s", b)), CanonicalRules.Canon1AsExecuted));
            }
        }

        // NFC, not NFKC: compatibility characters are preserved.
        Assert.Equal("{\"s\":\"\uFB01 \u2460\"}", Canonical.SerializeText(Canonical.Obj(("s", "\uFB01 \u2460"))));
    }

    [Fact]
    [Trait("Scenario", "P02-R02-T04")]
    public void CanonicalizationIsDeterministicAndCultureIndependent()
    {
        var obj = Canonical.Obj(("i", 1), ("I", 2), ("\u0131", 3), ("\u00e4", 4), ("a", 5), ("z", 6), ("Z", 7), ("\u00df", 8), ("ss", 9), ("s", "e\u0301 \u0130 i"));
        var reference = Canonical.SerializeText(obj);
        var original = CultureInfo.CurrentCulture;
        try
        {
            foreach (var name in new[] { "tr-TR", "de-DE", "sv-SE", "lt-LT", "ja-JP", "ar-SA", "th-TH", "" })
            {
                CultureInfo.CurrentCulture = CultureInfo.CurrentUICulture = new CultureInfo(name);
                Assert.Equal(reference, Canonical.SerializeText(obj));
                Assert.Equal(reference, Canonical.SerializeText(obj));
                Assert.Equal("2026-11-26T12:00:00.0000000Z", GovText.Stamp(new DateTimeOffset(2026, 11, 26, 12, 0, 0, TimeSpan.Zero)));
                using var parsed = JsonDocument.Parse(reference);
                Assert.Equal(reference, Canonical.SerializeText(parsed.RootElement));                  // idempotent
                Assert.True(Canonical.IsCanonical(reference, CanonicalRules.Canon2Nfc));
                Assert.Equal("{\"n\":-9007199254740991}", Canonical.SerializeText(Canonical.Obj(("n", -9007199254740991L))));
            }
        }
        finally
        {
            CultureInfo.CurrentCulture = CultureInfo.CurrentUICulture = original;
        }

        // Keys are ordered ordinally (UTF-16 code units), never linguistically.
        Assert.Equal("{\"I\":2,\"Z\":7,\"a\":5,\"i\":1,\"s\":\"\u00e9 \u0130 i\",\"ss\":9,\"z\":6,\"\u00df\":8,\"\u00e4\":4,\"\u0131\":3}", reference);
    }

    [Fact]
    [Trait("Scenario", "P02-R02-T05")]
    public void HistoricalDigestsAreUnchangedAndVerifiableUnderTheirOriginalRules()
    {
        // Golden pre-R01 document from commit 6cb46f9: digest independently computed with Python hashlib over the fixture.
        Assert.Equal("55355f9c2b6101eed1fc58fef0f88c0a46e3d2be416e1041fa4ef71544478513", Canonical.Digest("proposal", GovernancePersistenceTests.GoldenLegacyDocument));
        Assert.True(ProposalDocuments.CanonicalIntact(GovernancePersistenceTests.GoldenLegacyDocument));
        Assert.Null(ProposalDocuments.Parse(GovernancePersistenceTests.GoldenLegacyDocument).Canonicalization);

        // A pre-R02 document containing decomposed text (what the invariant-mode writer actually stored): its stored
        // bytes and digest are kept, it verifies as SDM-CANON-1, and it is NOT canonical under SDM-CANON-2.
        var legacy = "{\"a\":\"e\u0301\",\"b\":\"\u00e9\"}";
        Assert.Equal("13d8247902a749acda63bc243a833f6e85562b3e8727bea1ce0f79ddd179e43c", Canonical.Digest("proposal", legacy));   // Python hashlib
        Assert.True(Canonical.IsCanonical(legacy, CanonicalRules.Canon1AsExecuted));
        Assert.False(Canonical.IsCanonical(legacy, CanonicalRules.Canon2Nfc));
        Assert.Equal("f55f7567397c405437bf17d4a78bad9020778c09ee009e386cf0a50ffc0824bf", Canonical.Digest("proposal", Canonical.SerializeText(Canonical.Obj(("a", "e\u0301"), ("b", "\u00e9")))));   // new CANON-2 digest differs, never substituted

        // Built-in policy, inventory and grant digests are pure ASCII: identical under both rules.
        Assert.Equal(PolicyProfile.BuiltIn.CanonicalText(), Canonical.SerializeText(JsonDocument.Parse(PolicyProfile.BuiltIn.CanonicalText()).RootElement, CanonicalRules.Canon1AsExecuted));
    }

    [Fact]
    [Trait("Scenario", "P02-R02-T06")]
    public void LegacyOrTamperedCanonicalizationFailsClosed()
    {
        var golden = GovernancePersistenceTests.GoldenLegacyDocument;
        string Mark(string marker) => MarkFirst(golden, marker);
        Assert.True(ProposalDocuments.CanonicalIntact(Mark("SDM-CANON-2")));             // ASCII content: canonical under CANON-2 too
        Assert.False(ProposalDocuments.CanonicalIntact(Mark("SDM-CANON-9")));            // unknown rules
        Assert.False(ProposalDocuments.CanonicalIntact(Mark("sdm-canon-2")));            // exact, case-sensitive marker
        Assert.False(ProposalDocuments.CanonicalIntact(golden + " "));                    // not canonical bytes
        Assert.False(ProposalDocuments.CanonicalIntact(golden.Replace("{\"code\":", "{ \"code\":", StringComparison.Ordinal)));
        Assert.False(ProposalDocuments.CanonicalIntact("{"));
        Assert.False(ProposalDocuments.CanonicalIntact(InsertFirst(golden, "\"unexpected\":1,")));

        // Claiming SDM-CANON-2 for a document whose text is not NFC is rejected (no silent upgrade of a legacy record).
        var decomposed = golden.Replace("\"projectCode\":\"", "\"projectCode\":\"E\u0301", StringComparison.Ordinal);
        Assert.True(ProposalDocuments.CanonicalIntact(decomposed));                       // still a valid SDM-CANON-1 record
        Assert.False(ProposalDocuments.CanonicalIntact(MarkFirst(decomposed, "SDM-CANON-2")));

        // Incomplete-reason reporting refuses any document not produced under SDM-CANON-2.
        Assert.Contains(ProposalDocuments.Parse(golden).IncompleteReasons(), r => r.StartsWith("LEGACY_", StringComparison.Ordinal));
    }

    [Fact]
    [Trait("Scenario", "P02-R02-T08")]
    public void IngressRejectsUnassignedCodePointsAndKeepsAstralText()
    {
        Assert.Throws<DomainValidationException>(() => GovText.Required("t", "a\u0378b", 10));          // unassigned BMP
        Assert.Throws<DomainValidationException>(() => GovText.Required("t", "a\uDB40\uDE00", 10));    // unassigned plane 14
        Assert.Equal("\uD83D\uDE00 \u6F22", GovText.Required("t", "\uD83D\uDE00 \u6F22", 10));
        Assert.Throws<DomainValidationException>(() => GovText.Required("t", "a\uD800", 10));           // lone surrogate still rejected
    }
}
