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
            var error = ValidateArgument(argument, request.Target, tool);
            if (error is not null)
            {
                errors.Add(error);
            }
        }
        ValidateTimeout(request, errors);
        return errors;
    }

    private static void ValidateTimeout(CommandRequest request, List<string> errors)
    {
        if (request.Timeout is { } timeout && timeout <= TimeSpan.Zero)
        {
            errors.Add("Timeout must be positive.");
        }
    }

    private static string? ValidateArgument(CommandArgument argument, string? target, ToolDefinition tool)
    {
        if (string.IsNullOrEmpty(argument.Value) || argument.Value.Any(char.IsControl))
        {
            return "Arguments must be nonempty and may not contain control characters.";
        }
        return argument.Kind switch
        {
            ArgumentKind.Flag or ArgumentKind.Literal => tool.AllowedArguments.Contains(argument.Value)
                ? null : $"Argument '{argument.Value}' is not allowed for {tool.Id}.",
            ArgumentKind.Device => ValidateDevice(argument.Value, target, tool),
            _ => "Unknown argument kind.",
        };
    }

    private static string? ValidateDevice(string device, string? target, ToolDefinition tool)
    {
        if (tool.DevicePattern is null)
        {
            return $"{tool.Id} does not take device arguments.";
        }
        if (!tool.DevicePattern.IsMatch(device))
        {
            return $"Device '{device}' does not match the allowed device pattern for {tool.Id}.";
        }
        return string.Equals(device, target, StringComparison.Ordinal)
            ? null : $"Device '{device}' is outside the request's target scope ({target ?? "none"}).";
    }
}
