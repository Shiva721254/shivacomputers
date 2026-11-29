using System.Text.Json;
using ShivaRescue.Application.Workflows;
using ShivaRescue.Domain;

namespace ShivaRescue.Infrastructure.Workflows;

public sealed record LoadedWorkflow(string Source, WorkflowDefinition? Definition, IReadOnlyList<string> Errors);

/// <summary>
/// Reads workflow JSON strictly: unknown properties are errors, so a typo cannot silently disable a safety
/// setting. Semantic checks (actions, ordering, approvals) are done by <see cref="WorkflowValidator"/>.
/// </summary>
public static class WorkflowJsonLoader
{
    private static readonly HashSet<string> RootProperties = ["$schema", "schema", "workflowId", "name", "version", "description", "requiresConsent", "steps"];
    private static readonly HashSet<string> StepProperties = ["id", "action", "onFailure", "requires", "timeoutSeconds"];

    public static IReadOnlyList<LoadedWorkflow> LoadDirectory(string directory)
    {
        if (!Directory.Exists(directory))
        {
            return [];
        }

        return [.. Directory.EnumerateFiles(directory, "*.json").Order(StringComparer.Ordinal).Select(LoadFile)];
    }

    public static LoadedWorkflow LoadFile(string path)
    {
        try
        {
            return Parse(File.ReadAllText(path), path);
        }
        catch (IOException ex)
        {
            return new LoadedWorkflow(path, null, [ex.Message]);
        }
    }

    public static LoadedWorkflow Parse(string json, string source = "inline")
    {
        var errors = new List<string>();
        try
        {
            using var document = JsonDocument.Parse(json);
            var root = document.RootElement;

            foreach (var property in root.EnumerateObject().Where(p => !RootProperties.Contains(p.Name)))
            {
                errors.Add($"Unknown property '{property.Name}'.");
            }

            if (Text(root, "schema") != WorkflowDefinition.Schema)
            {
                errors.Add($"schema must be '{WorkflowDefinition.Schema}'.");
            }

            var id = Text(root, "workflowId");
            var name = Text(root, "name");
            var version = Text(root, "version");
            if (id is null || name is null || version is null)
            {
                errors.Add("workflowId, name and version are required.");
            }

            var consent = new List<ConsentScope>();
            if (root.TryGetProperty("requiresConsent", out var c))
            {
                foreach (var item in c.EnumerateArray())
                {
                    if (Enum.TryParse<ConsentScope>(item.GetString(), ignoreCase: false, out var scope))
                    {
                        consent.Add(scope);
                    }
                    else
                    {
                        errors.Add($"Unknown consent scope '{item.GetString()}'.");
                    }
                }
            }
            else
            {
                consent.Add(ConsentScope.Diagnose);
            }

            var steps = new List<WorkflowStep>();
            if (!root.TryGetProperty("steps", out var stepArray) || stepArray.ValueKind != JsonValueKind.Array)
            {
                errors.Add("steps must be an array.");
            }
            else
            {
                foreach (var s in stepArray.EnumerateArray())
                {
                    if (ParseStep(s, errors) is { } step)
                    {
                        steps.Add(step);
                    }
                }
            }

            if (errors.Count > 0)
            {
                return new LoadedWorkflow(source, null, errors);
            }

            var definition = new WorkflowDefinition(id!, name!, version!, steps)
            {
                Description = Text(root, "description"),
                RequiresConsent = consent,
            };
            return new LoadedWorkflow(source, definition, []);
        }
        catch (Exception ex) when (ex is JsonException or InvalidOperationException or KeyNotFoundException)
        {
            return new LoadedWorkflow(source, null, ["Invalid JSON: " + ex.Message]);
        }
    }

    private static WorkflowStep? ParseStep(JsonElement s, List<string> errors)
    {
        foreach (var property in s.EnumerateObject().Where(p => !StepProperties.Contains(p.Name)))
        {
            errors.Add($"Unknown step property '{property.Name}'.");
        }

        var action = Text(s, "action");
        if (action is null)
        {
            errors.Add("Every step needs an action.");
            return null;
        }

        var onFailure = FailureBehavior.Stop;
        if (Text(s, "onFailure") is { } failure)
        {
            if (failure == "stop")
            {
                onFailure = FailureBehavior.Stop;
            }
            else if (failure == "continue")
            {
                onFailure = FailureBehavior.Continue;
            }
            else if (failure.StartsWith("route:", StringComparison.Ordinal) && failure.Length > 6)
            {
                onFailure = FailureBehavior.RouteToWorkflow(failure[6..]);
            }
            else
            {
                errors.Add($"Step '{action}': onFailure must be stop, continue or route:<workflowId>.");
            }
        }

        TimeSpan? timeout = null;
        if (s.TryGetProperty("timeoutSeconds", out var t))
        {
            timeout = TimeSpan.FromSeconds(t.GetInt32());
        }

        return new WorkflowStep(Text(s, "id") ?? action, action)
        {
            OnFailure = onFailure,
            Requires = s.TryGetProperty("requires", out var r) ? [.. r.EnumerateArray().Select(x => x.GetString() ?? string.Empty)] : [],
            Timeout = timeout,
        };
    }

    private static string? Text(JsonElement e, string name) =>
        e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
}
