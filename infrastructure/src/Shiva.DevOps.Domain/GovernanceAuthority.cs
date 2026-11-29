using System.Collections;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;

namespace Shiva.DevOps.Domain;

/// <summary>Which string rules a canonical document was produced under (R02). Digest prefixes are unchanged.</summary>
public enum CanonicalRules
{
    /// <summary>
    /// SDM-CANON-1 exactly as it executed before R02: InvariantGlobalization made Normalize(FormC) a no-op, so strings
    /// were written verbatim. Every historical digest was produced this way; legacy records are verified only under it.
    /// </summary>
    Canon1AsExecuted = 1,

    /// <summary>SDM-CANON-2: identical to SDM-CANON-1 except that strings are really NFC-normalized (ICU globalization).</summary>
    Canon2Nfc = 2,
}

/// <summary>Raised when NFC normalization is not actually available at runtime; canonicalization fails closed.</summary>
public sealed class CanonicalizationUnavailableException(string message) : InvalidOperationException(message);

/// <summary>
/// SDM-CANON-1/-2: deterministic JSON bytes for governance documents. Objects have ordinally sorted property names;
/// UTF-8 without BOM; no insignificant whitespace; string values verbatim (SDM-CANON-1 as executed) or NFC (SDM-CANON-2)
/// and escaped with
/// <see cref="JavaScriptEncoder.UnsafeRelaxedJsonEscaping"/> (the one fixed encoder); GUIDs lowercase "D" form;
/// timestamps UTC "yyyy-MM-ddTHH:mm:ss.fffffffZ"; integers invariant decimal; booleans lowercase; explicit nulls.
/// Set-like arrays are sorted by the caller with ordinal keys; ordered arrays keep their order. Digest =
/// lowercase hex SHA-256 over "SDM:&lt;kind&gt;:v1\n" + canonical bytes. This is SDM-specific, not RFC 8785.
/// </summary>
public static class Canonical
{
    public const string TimestampFormat = "yyyy-MM-ddTHH:mm:ss.fffffffZ";

    /// <summary>Document marker for SDM-CANON-2; absent marker = SDM-CANON-1 as executed.</summary>
    public const string Canon2Name = "SDM-CANON-2";

    /// <summary>True only when Unicode NFC normalization really composes (ICU loaded, invariant globalization off).</summary>
    public static bool NormalizationAvailable { get; } = ProbeNormalization(s => s.Normalize(NormalizationForm.FormC));

    /// <summary>Known-answer probe: decomposed and composed forms (BMP and astral) must compose exactly.</summary>
    public static bool ProbeNormalization(Func<string, string> nfc)
    {
        try
        {
            return nfc("e\u0301") == "\u00e9" && nfc("A\u030A\u0323") == "\u1EA0\u030A" && nfc("\u1100\u1161") == "\uAC00"
                && nfc("\uD834\uDD5E") == "\uD834\uDD57\uD834\uDD65" && nfc("\uFB01") == "\uFB01";
        }
        catch (Exception e) when (e is PlatformNotSupportedException or ArgumentException or InvalidOperationException)
        {
            return false;
        }
    }

    /// <summary>Fails closed: no SDM-CANON-2 document or NFC ingress text is ever produced without working normalization.</summary>
    public static void RequireNormalization()
    {
        if (!NormalizationAvailable)
        {
            throw new CanonicalizationUnavailableException("Unicode NFC normalization is unavailable (invariant globalization or missing ICU); canonicalization refused.");
        }
    }

    /// <summary>The rules a document declares: null = SDM-CANON-1 as executed; unknown names are refused (fail closed).</summary>
    public static CanonicalRules? RulesFor(string? declared) => declared switch
    {
        null => CanonicalRules.Canon1AsExecuted,
        Canon2Name => CanonicalRules.Canon2Nfc,
        _ => null,
    };

    /// <summary>True when the text is exactly the canonical serialization of itself under the given rules.</summary>
    public static bool IsCanonical(string text, CanonicalRules rules)
    {
        try
        {
            using var doc = JsonDocument.Parse(text, new JsonDocumentOptions { MaxDepth = 64, AllowTrailingCommas = false, CommentHandling = JsonCommentHandling.Disallow });
            return string.Equals(SerializeText(doc.RootElement, rules), text, StringComparison.Ordinal);
        }
        catch (Exception e) when (e is JsonException or DomainValidationException)
        {
            return false;
        }
    }

    private static readonly JsonWriterOptions WriterOptions = new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping, Indented = false, SkipValidation = false };

    /// <summary>Pre-serialized canonical JSON embedded verbatim (it must itself be canonical).</summary>
    public sealed record RawJson(string Text);

    public static RawJson Raw(string canonicalText) => new(canonicalText);

    /// <summary>Builds a canonical object; duplicate keys are rejected.</summary>
    public static SortedDictionary<string, object?> Obj(params (string Key, object? Value)[] properties)
    {
        var result = new SortedDictionary<string, object?>(StringComparer.Ordinal);
        foreach (var (key, value) in properties)
        {
            if (!result.TryAdd(key, value))
            {
                throw new DomainValidationException(key, "Duplicate canonical key.");
            }
        }

        return result;
    }

    /// <summary>New documents: SDM-CANON-2 (NFC). Throws <see cref="CanonicalizationUnavailableException"/> without NFC.</summary>
    public static byte[] Serialize(object? value) => Serialize(value, CanonicalRules.Canon2Nfc);

    public static byte[] Serialize(object? value, CanonicalRules rules)
    {
        if (rules == CanonicalRules.Canon2Nfc)
        {
            RequireNormalization();
        }
        else if (rules != CanonicalRules.Canon1AsExecuted)
        {
            throw new ArgumentOutOfRangeException(nameof(rules));
        }

        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream, WriterOptions))
        {
            Write(writer, value, 0, rules);
        }

        return stream.ToArray();
    }

    public static string SerializeText(object? value) => Encoding.UTF8.GetString(Serialize(value));

    public static string SerializeText(object? value, CanonicalRules rules) => Encoding.UTF8.GetString(Serialize(value, rules));

    public static string Digest(string kind, string canonicalText) => Digest(kind, Encoding.UTF8.GetBytes(canonicalText));

    public static string Digest(string kind, byte[] canonical)
    {
        var prefix = Encoding.UTF8.GetBytes($"SDM:{kind}:v1\n");
        var buffer = new byte[prefix.Length + canonical.Length];
        prefix.CopyTo(buffer, 0);
        canonical.CopyTo(buffer, prefix.Length);
        return Convert.ToHexStringLower(SHA256.HashData(buffer));
    }

    public static string Stamp(DateTimeOffset value) => GovText.Stamp(value);

    /// <summary>Canonicalizes parsed JSON: sorted properties, integers only (no floats); strings NFC under SDM-CANON-2, verbatim under SDM-CANON-1 as executed.</summary>
    private static void WriteElement(Utf8JsonWriter w, JsonElement el, int depth, CanonicalRules rules)
    {
        switch (el.ValueKind)
        {
            case JsonValueKind.Object:
                var props = new SortedDictionary<string, object?>(StringComparer.Ordinal);
                foreach (var p in el.EnumerateObject())
                {
                    if (!props.TryAdd(p.Name, p.Value))
                    {
                        throw new DomainValidationException(p.Name, "Duplicate property.");
                    }
                }

                Write(w, props, depth + 1, rules);
                break;
            case JsonValueKind.Array:
                Write(w, el.EnumerateArray().Select(x => (object?)x).ToList(), depth + 1, rules);
                break;
            case JsonValueKind.String:
                Write(w, el.GetString(), depth, rules);
                break;
            case JsonValueKind.Number:
                w.WriteNumberValue(el.TryGetInt64(out var n) ? n : throw new DomainValidationException("document", "Only integer numbers are canonical."));
                break;
            case JsonValueKind.True or JsonValueKind.False:
                w.WriteBooleanValue(el.GetBoolean());
                break;
            default:
                w.WriteNullValue();
                break;
        }
    }

    private static void Write(Utf8JsonWriter w, object? value, int depth, CanonicalRules rules)
    {
        if (depth > 32)
        {
            throw new DomainValidationException("document", "Canonical document too deep.");
        }

        switch (value)
        {
            case null:
                w.WriteNullValue();
                break;
            case RawJson raw:
                w.WriteRawValue(raw.Text, skipInputValidation: false);
                break;
            case string s:
                w.WriteStringValue(rules == CanonicalRules.Canon2Nfc ? s.Normalize(NormalizationForm.FormC) : s);
                break;
            case bool b:
                w.WriteBooleanValue(b);
                break;
            case int i:
                w.WriteNumberValue(i);
                break;
            case long l:
                w.WriteNumberValue(l);
                break;
            case Guid g:
                w.WriteStringValue(g.ToString("D"));
                break;
            case DateTimeOffset t:
                w.WriteStringValue(Stamp(t));
                break;
            case Enum e:
                w.WriteStringValue(e.ToString());
                break;
            case JsonElement el:
                WriteElement(w, el, depth, rules);
                break;
            case SortedDictionary<string, object?> obj:
                w.WriteStartObject();
                foreach (var (k, v) in obj)
                {
                    w.WritePropertyName(k);
                    Write(w, v, depth + 1, rules);
                }

                w.WriteEndObject();
                break;
            case IEnumerable list:
                w.WriteStartArray();
                foreach (var item in list)
                {
                    Write(w, item, depth + 1, rules);
                }

                w.WriteEndArray();
                break;
            default:
                throw new DomainValidationException("document", $"Type {value.GetType().Name} is not canonical.");
        }
    }
}

/// <summary>One declared file: exact path, Git blob ID and regular-file mode.</summary>
public sealed record InventoryEntry(string Path, string Blob, string Mode);

public static class Inventory
{
    public const int MaxEntries = 1000;
    public static readonly IReadOnlySet<string> Modes = new HashSet<string>(StringComparer.Ordinal) { "100644", "100755" };

    /// <summary>Validates every path, blob and mode, and rejects duplicates and case/prefix collisions. Sorted by path.</summary>
    public static IReadOnlyList<InventoryEntry> Validate(IReadOnlyList<InventoryEntry>? entries, string field = "inventory")
    {
        if (entries is null || entries.Count > MaxEntries)
        {
            throw new DomainValidationException(field, $"Provide at most {MaxEntries} entries.");
        }

        var clean = new List<InventoryEntry>(entries.Count);
        for (var i = 0; i < entries.Count; i++)
        {
            var e = entries[i] ?? throw new DomainValidationException($"{field}[{i}]", "Entry required.");
            var path = ScopePaths.Validate(e.Path, $"{field}[{i}].path");
            var blob = GitHashes.Validate(e.Blob ?? string.Empty, $"{field}[{i}].blob");
            if (e.Mode is null || !Modes.Contains(e.Mode))
            {
                throw new DomainValidationException($"{field}[{i}].mode", "Only regular file modes 100644 or 100755.");
            }

            clean.Add(new InventoryEntry(path, blob, e.Mode));
        }

        ScopePaths.EnsureNoCollisions(clean.Select(e => e.Path), field);
        return clean.OrderBy(e => e.Path, StringComparer.Ordinal).ToList();
    }

    public static string CanonicalText(IReadOnlyList<InventoryEntry> sorted) =>
        Canonical.SerializeText(sorted.Select(e => (object?)Canonical.Obj(("blob", e.Blob), ("mode", e.Mode), ("path", e.Path))).ToList());

    public static IReadOnlyList<InventoryEntry> Parse(string canonicalText)
    {
        using var doc = JsonDocument.Parse(canonicalText);
        return doc.RootElement.EnumerateArray()
            .Select(e => new InventoryEntry(e.GetProperty("path").GetString()!, e.GetProperty("blob").GetString()!, e.GetProperty("mode").GetString()!))
            .ToList();
    }
}

/// <summary>Exact, portable, conservative repository paths. No globs, directories, aliases or traversal.</summary>
public static class ScopePaths
{
    private static readonly HashSet<string> Reserved = new(StringComparer.OrdinalIgnoreCase)
    {
        "CON", "PRN", "AUX", "NUL", "COM1", "COM2", "COM3", "COM4", "COM5", "COM6", "COM7", "COM8", "COM9",
        "LPT1", "LPT2", "LPT3", "LPT4", "LPT5", "LPT6", "LPT7", "LPT8", "LPT9",
    };

    private static readonly string[] ProtectedNames = [".gitmodules", ".npmrc", ".netrc", "id_rsa", "id_ed25519", "credentials.json"];
    private static readonly string[] ProtectedSuffixes = [".pem", ".key", ".pfx", ".p12"];

    public static string Validate(string? path, string field)
    {
        var value = path ?? string.Empty;
        if (value.Length == 0 || Encoding.UTF8.GetByteCount(value) > 512)
        {
            throw new DomainValidationException(field, "Path must be 1–512 bytes.");
        }

        foreach (var c in value)
        {
            var ok = c is (>= 'a' and <= 'z') or (>= 'A' and <= 'Z') or (>= '0' and <= '9') or '.' or '_' or '-' or '/';
            if (!ok)
            {
                throw new DomainValidationException(field, "Only portable ASCII letters, digits, '.', '_', '-' and '/' are allowed.");
            }
        }

        if (value.StartsWith('/') || value.EndsWith('/'))
        {
            throw new DomainValidationException(field, "Use a relative file path without leading or trailing '/'.");
        }

        foreach (var segment in value.Split('/'))
        {
            if (segment.Length is 0 or > 128 || segment is "." or ".." || segment.EndsWith('.'))
            {
                throw new DomainValidationException(field, "Empty, dot, dot-dot, over-long or trailing-dot segments are not allowed.");
            }

            if (string.Equals(segment, ".git", StringComparison.OrdinalIgnoreCase))
            {
                throw new DomainValidationException(field, "'.git' path components are not allowed.");
            }

            var stem = segment.Split('.')[0];
            if (Reserved.Contains(stem))
            {
                throw new DomainValidationException(field, "Windows reserved names are not allowed.");
            }
        }

        return value;
    }

    /// <summary>Rejects exact duplicates, case-insensitive aliases and file/directory prefix collisions.</summary>
    public static void EnsureNoCollisions(IEnumerable<string> paths, string field)
    {
        var all = paths.ToList();
        var lowered = new HashSet<string>(StringComparer.Ordinal);
        foreach (var p in all)
        {
            if (!lowered.Add(p.ToLowerInvariant()))
            {
                throw new DomainValidationException(field, "Duplicate or case-colliding path.");
            }
        }

        foreach (var p in lowered)
        {
            var slash = p.IndexOf('/', StringComparison.Ordinal);
            while (slash > 0)
            {
                if (lowered.Contains(p[..slash]))
                {
                    throw new DomainValidationException(field, "A path is both a file and a directory.");
                }

                slash = p.IndexOf('/', slash + 1);
            }
        }
    }

    /// <summary>Built-in hard-protected change targets (a restrictive name policy, not a secret scanner).</summary>
    public static bool IsHardProtected(string path)
    {
        var lower = path.ToLowerInvariant();
        var final = lower[(lower.LastIndexOf('/') + 1)..];
        return lower.Split('/').Contains(".git")
            || lower.StartsWith(".github/workflows/", StringComparison.Ordinal)
            || final == ".env" || final.StartsWith(".env.", StringComparison.Ordinal)
            || ProtectedNames.Contains(final)
            || ProtectedSuffixes.Any(s => final.EndsWith(s, StringComparison.Ordinal));
    }
}

/// <summary>Branch rules. Protected refs may be read as baselines, never targeted for change.</summary>
public static class GovernanceRefs
{
    private static readonly string[] ProtectedRoots = ["main", "master", "production", "release"];

    public static bool IsProtected(string refName, string defaultBranch) =>
        string.Equals(refName, defaultBranch, StringComparison.Ordinal)
        || ProtectedRoots.Any(r => refName == r || refName.StartsWith(r + "/", StringComparison.Ordinal));

    /// <summary>feature/… or remediation/… with lowercase, digit, '.', '_', '-' segments; no wildcards.</summary>
    public static bool IsWorkRef(string? refName)
    {
        if (refName is null || refName.Length > 200)
        {
            return false;
        }

        var parts = refName.Split('/');
        if (parts.Length < 2 || parts[0] is not ("feature" or "remediation"))
        {
            return false;
        }

        return parts.Skip(1).All(p => p.Length is >= 1 and <= 64
            && p.All(c => c is (>= 'a' and <= 'z') or (>= '0' and <= '9') or '.' or '_' or '-')
            && char.IsAsciiLetterOrDigit(p[0]) && !p.EndsWith('.') && !p.EndsWith(".lock", StringComparison.Ordinal) && !p.Contains("..", StringComparison.Ordinal));
    }
}

public enum ProposalDecisionKind
{
    Approved = 0,
    Rejected = 1,
    Withdrawn = 2,
}

public enum ChangeKind
{
    Create = 0,
    Modify = 1,
    Delete = 2,
}

public enum RevocationKind
{
    OwnerRevoked = 0,
    MaterialDrift = 1,
}

/// <summary>Immutable programme proposal: the exact canonical document and its server-computed digest.</summary>
public sealed class ApprovalProposal
{
    public const int MaxDocumentBytes = 1_048_576;
    public const int SchemaVersion = 1;

    private ApprovalProposal()
    {
        ProposalCode = CanonicalDocument = ProposalDigest = string.Empty;
    }

    public Guid Id { get; private set; }
    public Guid ProjectId { get; private set; }
    public string ProposalCode { get; private set; }
    public int DocumentSchema { get; private set; }
    public string CanonicalDocument { get; private set; }
    public string ProposalDigest { get; private set; }
    public Guid SubmittedBy { get; private set; }
    public DateTimeOffset SubmittedAt { get; private set; }
    public DateTimeOffset ExpiresAt { get; private set; }

    public static ApprovalProposal Create(Guid id, Guid projectId, string code, string canonicalDocument, Guid submittedBy, DateTimeOffset submittedAt, DateTimeOffset expiresAt)
    {
        if (Encoding.UTF8.GetByteCount(canonicalDocument) > MaxDocumentBytes)
        {
            throw new GovernanceRuleException("proposal_too_large", "The proposal document exceeds 1 MiB.");
        }

        if (expiresAt <= submittedAt || expiresAt - submittedAt > TimeSpan.FromDays(7))
        {
            throw new DomainValidationException("durationHours", "Expiry must be after submission and within 7 days.");
        }

        return new ApprovalProposal
        {
            Id = id,
            ProjectId = projectId,
            ProposalCode = GovText.Code("code", code),
            DocumentSchema = SchemaVersion,
            CanonicalDocument = canonicalDocument,
            ProposalDigest = Canonical.Digest("proposal", canonicalDocument),
            SubmittedBy = submittedBy,
            SubmittedAt = GovText.Micro(submittedAt),
            ExpiresAt = GovText.Micro(expiresAt),
        };
    }
}

public sealed class ProposalTask
{
    public Guid ProjectId { get; private set; }
    public Guid ProposalId { get; private set; }
    public Guid TaskId { get; private set; }
    public long TaskVersion { get; private set; }

    public static ProposalTask Create(Guid projectId, Guid proposalId, Guid taskId, long version) =>
        new() { ProjectId = projectId, ProposalId = proposalId, TaskId = taskId, TaskVersion = version };
}

/// <summary>The single terminal decision for a proposal.</summary>
public sealed class ProposalDecision
{
    private ProposalDecision()
    {
        ProposalDigest = Reason = string.Empty;
    }

    public Guid Id { get; private set; }
    public Guid ProjectId { get; private set; }
    public Guid ProposalId { get; private set; }
    public string ProposalDigest { get; private set; }
    public ProposalDecisionKind Decision { get; private set; }
    public Guid DecidedBy { get; private set; }
    public DateTimeOffset DecidedAt { get; private set; }
    public string Reason { get; private set; }
    public Guid OperationId { get; private set; }

    public static ProposalDecision Create(Guid projectId, Guid proposalId, string digest, ProposalDecisionKind kind, Guid by, DateTimeOffset at, string reason, Guid operationId) => new()
    {
        Id = Guid.CreateVersion7(),
        ProjectId = projectId,
        ProposalId = proposalId,
        ProposalDigest = digest,
        Decision = kind,
        DecidedBy = by,
        DecidedAt = GovText.Micro(at),
        Reason = GovText.Required("reason", reason, 1000),
        OperationId = operationId,
    };
}

/// <summary>Immutable grant snapshot: an internal planning record. Never an execution permit or capability.</summary>
public sealed class ExecutionGrant
{
    private ExecutionGrant()
    {
        ProposalDigest = GrantDigest = string.Empty;
    }

    public Guid Id { get; private set; }
    public Guid ProjectId { get; private set; }
    public Guid ProposalId { get; private set; }
    public Guid DecisionId { get; private set; }
    public string ProposalDigest { get; private set; }
    public Guid ApprovedBy { get; private set; }
    public DateTimeOffset ApprovedAt { get; private set; }
    public DateTimeOffset ExpiresAt { get; private set; }
    public long GlobalEpoch { get; private set; }
    public long ProjectEpoch { get; private set; }
    public string GrantDigest { get; private set; }

    public static ExecutionGrant Create(Guid projectId, ApprovalProposal proposal, ProposalDecision decision, long globalEpoch, long projectEpoch)
    {
        var grant = new ExecutionGrant
        {
            Id = Guid.CreateVersion7(),
            ProjectId = projectId,
            ProposalId = proposal.Id,
            DecisionId = decision.Id,
            ProposalDigest = proposal.ProposalDigest,
            ApprovedBy = decision.DecidedBy,
            ApprovedAt = decision.DecidedAt,
            ExpiresAt = proposal.ExpiresAt,
            GlobalEpoch = globalEpoch,
            ProjectEpoch = projectEpoch,
        };
        if (grant.ApprovedAt >= grant.ExpiresAt)
        {
            throw new GovernanceRuleException("proposal_expired", "The proposal has expired.");
        }

        grant.GrantDigest = grant.ComputeDigest();
        return grant;
    }

    /// <summary>"SDM:grant:v1" digest over the immutable identity, times, owner, epochs and schema version.</summary>
    public string ComputeDigest() => Canonical.Digest("grant", Canonical.SerializeText(Canonical.Obj(
        ("approvedAt", ApprovedAt), ("approvedBy", ApprovedBy), ("decisionId", DecisionId), ("expiresAt", ExpiresAt),
        ("globalEpoch", GlobalEpoch), ("grantId", Id), ("projectEpoch", ProjectEpoch), ("projectId", ProjectId),
        ("proposalDigest", ProposalDigest), ("proposalId", ProposalId), ("schemaVersion", ApprovalProposal.SchemaVersion))));
}

public sealed class GrantScopeEntry
{
    private GrantScopeEntry()
    {
        BindingKey = Path = string.Empty;
    }

    public Guid Id { get; private set; }
    public Guid ProjectId { get; private set; }
    public Guid GrantId { get; private set; }
    public string BindingKey { get; private set; }
    public string Path { get; private set; }
    public ChangeKind ChangeKind { get; private set; }
    public string? ExpectedBlob { get; private set; }
    public string? ExpectedMode { get; private set; }
    public string? AllowedMode { get; private set; }

    public static GrantScopeEntry Create(Guid projectId, Guid grantId, ScopeRule rule) => new()
    {
        Id = Guid.CreateVersion7(),
        ProjectId = projectId,
        GrantId = grantId,
        BindingKey = rule.BindingKey,
        Path = rule.Path,
        ChangeKind = rule.ChangeKind,
        ExpectedBlob = rule.ExpectedBlob,
        ExpectedMode = rule.ExpectedMode,
        AllowedMode = rule.AllowedMode,
    };
}

/// <summary>A scope rule as captured in the immutable proposal.</summary>
public sealed record ScopeRule(string BindingKey, string Path, ChangeKind ChangeKind, string? ExpectedBlob, string? ExpectedMode, string? AllowedMode);

public sealed class GrantOperationEntry
{
    public Guid Id { get; private set; }
    public Guid ProjectId { get; private set; }
    public Guid GrantId { get; private set; }
    public GovernanceOperation Operation { get; private set; }

    public static GrantOperationEntry Create(Guid projectId, Guid grantId, GovernanceOperation operation) =>
        new() { Id = Guid.CreateVersion7(), ProjectId = projectId, GrantId = grantId, Operation = operation };
}

public sealed class GrantGate
{
    private GrantGate()
    {
        GateCode = Description = string.Empty;
    }

    public Guid Id { get; private set; }
    public Guid ProjectId { get; private set; }
    public Guid GrantId { get; private set; }
    public string GateCode { get; private set; }
    public GovernanceOperation Operation { get; private set; }
    public GateKind GateKind { get; private set; }
    public string Description { get; private set; }

    public static GrantGate Create(Guid projectId, Guid grantId, GateDefinition gate) => new()
    {
        Id = Guid.CreateVersion7(),
        ProjectId = projectId,
        GrantId = grantId,
        GateCode = gate.Code,
        Operation = gate.Operation,
        GateKind = gate.Kind,
        Description = gate.Description,
    };
}

public sealed record GateDefinition(string Code, GovernanceOperation Operation, GateKind Kind, string Description);

/// <summary>One-way revocation (owner) or recorded material drift (system). No resurrection.</summary>
public sealed class GrantRevocation
{
    private GrantRevocation()
    {
        Reason = string.Empty;
    }

    public Guid Id { get; private set; }
    public Guid ProjectId { get; private set; }
    public Guid GrantId { get; private set; }
    public RevocationKind Kind { get; private set; }
    public Guid? RevokedBy { get; private set; }
    public DateTimeOffset RevokedAt { get; private set; }
    public string Reason { get; private set; }
    public Guid OperationId { get; private set; }

    public static GrantRevocation Create(Guid projectId, Guid grantId, RevocationKind kind, Guid? by, DateTimeOffset at, string reason, Guid operationId)
    {
        if ((kind == RevocationKind.OwnerRevoked) != by.HasValue)
        {
            throw new DomainValidationException("revokedBy", "Owner revocations record the owner; drift records have no user.");
        }

        return new GrantRevocation
        {
            Id = Guid.CreateVersion7(),
            ProjectId = projectId,
            GrantId = grantId,
            Kind = kind,
            RevokedBy = by,
            RevokedAt = GovText.Micro(at),
            Reason = GovText.Required("reason", reason, 1000),
            OperationId = operationId,
        };
    }
}

/// <summary>Emergency-stop state for "global" or "project:&lt;uuid&gt;". Every change increments epoch and version.</summary>
public sealed class GovernanceControl
{
    public const string GlobalKey = "global";

    private GovernanceControl()
    {
        ScopeKey = Reason = string.Empty;
    }

    public string ScopeKey { get; private set; }
    public Guid? ProjectId { get; private set; }
    public bool IsStopped { get; private set; }
    public long Epoch { get; private set; }
    public long Version { get; private set; }
    public string Reason { get; private set; }
    public Guid? ChangedBy { get; private set; }
    public DateTimeOffset ChangedAt { get; private set; }

    public static string ProjectKey(Guid projectId) => "project:" + projectId.ToString("D");

    /// <summary>The lazily created project row starts exactly like the virtual default (epoch 1, version 1).</summary>
    public static GovernanceControl NewProject(Guid projectId, DateTimeOffset now) => new()
    {
        ScopeKey = ProjectKey(projectId),
        ProjectId = projectId,
        IsStopped = false,
        Epoch = 1,
        Version = 1,
        Reason = "initial",
        ChangedAt = GovText.Micro(now),
    };

    public void Set(bool stopped, string reason, Guid actor, DateTimeOffset now)
    {
        IsStopped = stopped;
        Reason = GovText.Required("reason", reason, 1000);
        ChangedBy = actor;
        ChangedAt = GovText.Micro(now);
        Epoch++;
        Version++;
    }
}

/// <summary>Durable idempotency record. Stores identity and status only, never a session token or response body.</summary>
public sealed class GovernanceIdempotency
{
    private GovernanceIdempotency()
    {
        RouteKey = IdempotencyKey = RequestDigest = string.Empty;
    }

    public Guid Id { get; private set; }
    public Guid ActorId { get; private set; }
    public Guid? ProjectId { get; private set; }
    public string RouteKey { get; private set; }
    public string IdempotencyKey { get; private set; }
    public string RequestDigest { get; private set; }
    public int ResponseStatus { get; private set; }
    public Guid? ResourceId { get; private set; }
    public Guid OperationId { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }

    public static GovernanceIdempotency Create(Guid actor, Guid? projectId, string routeKey, string key, string digest, int status, Guid? resourceId, Guid operationId, DateTimeOffset now) => new()
    {
        Id = Guid.CreateVersion7(),
        ActorId = actor,
        ProjectId = projectId,
        RouteKey = routeKey.Length <= 200 ? routeKey : throw new DomainValidationException("route", "Route key too long."),
        IdempotencyKey = key,
        RequestDigest = digest,
        ResponseStatus = status,
        ResourceId = resourceId,
        OperationId = operationId,
        CreatedAt = GovText.Micro(now),
    };
}
