using System.Security.Cryptography;
using System.Text;

namespace Shiva.DevOps.Domain;

/// <summary>
/// SDM-P04-F03 operator-prepared patch for one task, uploaded by the owner. Append-only: a new upload supersedes the
/// previous one for the scripted agent, but every upload stays on record with its SHA-256. The text is data that the
/// agent applies with <c>git apply</c>; it is never executed.
/// </summary>
public sealed class PreparedPatch
{
    public const int MaxBytes = 1_048_576;

    private PreparedPatch()
    {
        Patch = Sha256 = string.Empty;
    }

    public Guid Id { get; private set; }
    public Guid ProjectId { get; private set; }
    public Guid TaskId { get; private set; }
    public string Patch { get; private set; }
    public string Sha256 { get; private set; }
    public Guid UploadedBy { get; private set; }
    public DateTimeOffset UploadedAt { get; private set; }

    public static PreparedPatch Upload(Guid projectId, Guid taskId, string? patch, Guid ownerId, DateTimeOffset now)
    {
        if (string.IsNullOrWhiteSpace(patch) || Encoding.UTF8.GetByteCount(patch) > MaxBytes)
        {
            throw new DomainValidationException("patch", "A patch is required and may be at most 1 MB.");
        }

        if (!(patch.StartsWith("diff --git ", StringComparison.Ordinal) || patch.StartsWith("--- ", StringComparison.Ordinal)) || patch.Contains('\0'))
        {
            throw new DomainValidationException("patch", "Upload a unified diff (for example from git diff).");
        }

        return new PreparedPatch
        {
            Id = Guid.CreateVersion7(),
            ProjectId = projectId,
            TaskId = taskId,
            Patch = patch,
            Sha256 = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(patch))),
            UploadedBy = ownerId,
            UploadedAt = GovText.Micro(now),
        };
    }
}
