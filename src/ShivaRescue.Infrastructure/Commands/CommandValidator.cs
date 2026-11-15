using ShivaRescue.Application.Abstractions;

namespace ShivaRescue.Infrastructure.Commands;

/// <summary>Checks a request's typed arguments against the tool manifest. Pure; no side effects.</summary>
public static class CommandValidator
{
    public static IReadOnlyList<string> Validate(CommandRequest request, ToolDefinition tool)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(tool);
        var errors = new List<string>();

        foreach (var argument in request.Arguments)
        {
            if (argument.Value.Any(char.IsControl))
            {
                errors.Add("Arguments may not contain control characters.");
                continue;
            }

            switch (argument.Kind)
            {
                case ArgumentKind.Flag or ArgumentKind.Literal when !tool.AllowedArguments.Contains(argument.Value):
                    errors.Add($"Argument '{argument.Value}' is not allowed for {tool.Id}.");
                    break;
                case ArgumentKind.Device when tool.DevicePattern is null:
                    errors.Add($"{tool.Id} does not take device arguments.");
                    break;
                case ArgumentKind.Device when !tool.DevicePattern.IsMatch(argument.Value):
                    errors.Add($"Device '{argument.Value}' does not match the allowed device pattern for {tool.Id}.");
                    break;
                case ArgumentKind.Device when !string.Equals(argument.Value, request.Target, StringComparison.Ordinal):
                    errors.Add($"Device '{argument.Value}' is outside the request's target scope ({request.Target ?? "none"}).");
                    break;
            }
        }

        if (request.Timeout is { } timeout && timeout <= TimeSpan.Zero)
        {
            errors.Add("Timeout must be positive.");
        }

        return errors;
    }
}
