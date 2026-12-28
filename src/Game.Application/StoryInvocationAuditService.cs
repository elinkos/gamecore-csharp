using Game.Foundation.Abstractions;
using Game.Core.Story;
using StoryDsl;

namespace Game.Application;

public enum StoryInvocationAuditStatus
{
    Valid,
    Deferred,
    Invalid,
}

public sealed record StoryInvocationAuditIssue(
    string Code,
    StoryInvocationAuditStatus Status,
    string InvocationKind,
    string Name,
    string SourceId,
    string JsonPointer,
    string Message);

public sealed record StoryInvocationAuditReport(
    int CommandCount,
    int PredicateCount,
    int DeferredCount,
    IReadOnlyList<StoryInvocationAuditIssue> Issues)
{
    public int ErrorCount => Issues.Count(issue => issue.Status == StoryInvocationAuditStatus.Invalid);
    public bool IsReady => ErrorCount == 0;
}

public sealed class StoryInvocationAuditService
{
    private readonly IContentRepository _content;
    private readonly IReadOnlyDictionary<string, StoryInvocationDescriptor> _commands;
    private readonly IReadOnlyDictionary<string, StoryInvocationDescriptor> _predicates;

    public StoryInvocationAuditService(
        IContentRepository content,
        IReadOnlyDictionary<string, StoryInvocationDescriptor> applicationCommands,
        IReadOnlyDictionary<string, StoryInvocationDescriptor> predicates)
    {
        ArgumentNullException.ThrowIfNull(content);
        ArgumentNullException.ThrowIfNull(applicationCommands);
        ArgumentNullException.ThrowIfNull(predicates);
        _content = content;
        _commands = applicationCommands
            .Concat(StoryHostCommandContract.GetCommands())
            .ToDictionary(entry => entry.Key, entry => entry.Value, StringComparer.Ordinal);
        _predicates = predicates;
    }

    public StoryInvocationAuditReport Audit()
    {
        var issues = new List<StoryInvocationAuditIssue>();
        var commandCount = 0;
        var predicateCount = 0;
        foreach (var segment in _content.GetStorySegments().OrderBy(entry => entry.Id, StringComparer.Ordinal))
        {
            VisitSteps(segment.Segment.Steps, issues, ref commandCount, ref predicateCount);
        }

        var ordered = issues
            .OrderBy(issue => issue.Status)
            .ThenBy(issue => issue.SourceId, StringComparer.Ordinal)
            .ThenBy(issue => issue.JsonPointer, StringComparer.Ordinal)
            .ThenBy(issue => issue.Code, StringComparer.Ordinal)
            .ToArray();
        return new StoryInvocationAuditReport(
            commandCount,
            predicateCount,
            ordered.Count(issue => issue.Status == StoryInvocationAuditStatus.Deferred),
            ordered);
    }

    private void VisitSteps(
        IReadOnlyList<StoryStep> steps,
        List<StoryInvocationAuditIssue> issues,
        ref int commandCount,
        ref int predicateCount)
    {
        foreach (var step in steps)
        {
            switch (step)
            {
                case CommandStep command:
                    commandCount++;
                    AuditInvocation("command", command.Name, command.Arguments, command.Location, _commands, issues);
                    foreach (var argument in command.Arguments)
                    {
                        VisitExpression(argument, command.Location, issues, ref predicateCount);
                    }
                    break;
                case ChoiceStep choice:
                    foreach (var option in choice.Options)
                    {
                        VisitSteps(option.Steps, issues, ref commandCount, ref predicateCount);
                    }
                    break;
                case BranchStep branch:
                    foreach (var branchCase in branch.Cases)
                    {
                        VisitExpression(branchCase.Condition, branchCase.Location, issues, ref predicateCount);
                        VisitSteps(branchCase.Steps, issues, ref commandCount, ref predicateCount);
                    }
                    if (branch.Fallback is not null)
                    {
                        VisitSteps(branch.Fallback, issues, ref commandCount, ref predicateCount);
                    }
                    break;
                case InteractionStep interaction:
                    foreach (var outcome in interaction.Outcomes.Values)
                    {
                        VisitSteps(outcome, issues, ref commandCount, ref predicateCount);
                    }
                    break;
            }
        }
    }

    private void VisitExpression(
        StoryExpression expression,
        StoryLocation location,
        List<StoryInvocationAuditIssue> issues,
        ref int predicateCount)
    {
        switch (expression)
        {
            case PredicateExpression predicate:
                predicateCount++;
                AuditInvocation("predicate", predicate.Name, predicate.Arguments, location, _predicates, issues);
                foreach (var argument in predicate.Arguments)
                {
                    VisitExpression(argument, location, issues, ref predicateCount);
                }
                break;
            case UnaryExpression unary:
                VisitExpression(unary.Operand, location, issues, ref predicateCount);
                break;
            case BinaryExpression binary:
                VisitExpression(binary.Left, location, issues, ref predicateCount);
                VisitExpression(binary.Right, location, issues, ref predicateCount);
                break;
        }
    }

    private static void AuditInvocation(
        string kind,
        string name,
        IReadOnlyList<StoryExpression> arguments,
        StoryLocation location,
        IReadOnlyDictionary<string, StoryInvocationDescriptor> descriptors,
        List<StoryInvocationAuditIssue> issues)
    {
        if (!descriptors.TryGetValue(name, out var descriptor))
        {
            issues.Add(Issue("STORY_INVOCATION_UNKNOWN", StoryInvocationAuditStatus.Invalid, kind, name, location,
                $"Story {kind} '{name}' is not registered by the application or host contract."));
            return;
        }

        var required = descriptor.Parameters.Count(parameter => !parameter.Optional && !parameter.Variadic);
        var variadic = descriptor.Parameters.LastOrDefault()?.Variadic == true;
        var maximum = variadic ? int.MaxValue : descriptor.Parameters.Count;
        if (arguments.Count < required || arguments.Count > maximum)
        {
            issues.Add(Issue("STORY_INVOCATION_ARGUMENT_COUNT", StoryInvocationAuditStatus.Invalid, kind, name, location,
                $"Story {kind} '{name}' expects {(variadic ? $"at least {required}" : $"{required}..{maximum}")} arguments, " +
                $"got {arguments.Count}: {FormatArguments(arguments)}."));
            return;
        }

        for (var index = 0; index < arguments.Count && descriptor.Parameters.Count > 0; index++)
        {
            var parameter = index < descriptor.Parameters.Count
                ? descriptor.Parameters[index]
                : descriptor.Parameters[^1];
            var argument = arguments[index];
            if (argument is VariableExpression)
            {
                issues.Add(Issue("STORY_INVOCATION_ARGUMENT_DEFERRED", StoryInvocationAuditStatus.Deferred, kind, name, location,
                    $"Story {kind} '{name}' argument {index + 1} uses a variable and requires runtime type validation."));
                continue;
            }
            if (argument is not LiteralExpression literal || parameter.Type == StoryInvocationParameterType.Any)
            {
                continue;
            }
            if (!Matches(parameter.Type, literal.Value))
            {
                issues.Add(Issue("STORY_INVOCATION_ARGUMENT_TYPE", StoryInvocationAuditStatus.Invalid, kind, name, location,
                    $"Story {kind} '{name}' argument '{parameter.Name}' expects {parameter.Type}, got {literal.Value.Kind}."));
            }
        }
    }

    private static bool Matches(StoryInvocationParameterType expected, StoryValue actual) => expected switch
    {
        StoryInvocationParameterType.String => actual.Kind == StoryValueKind.String,
        StoryInvocationParameterType.Int32 => actual.Kind == StoryValueKind.Number &&
            actual.Number % 1d == 0d && actual.Number >= int.MinValue && actual.Number <= int.MaxValue,
        StoryInvocationParameterType.Number => actual.Kind == StoryValueKind.Number,
        StoryInvocationParameterType.Boolean => actual.Kind == StoryValueKind.Boolean,
        StoryInvocationParameterType.Any => true,
        _ => false,
    };

    private static StoryInvocationAuditIssue Issue(
        string code,
        StoryInvocationAuditStatus status,
        string kind,
        string name,
        StoryLocation location,
        string message) =>
        new(code, status, kind, name, location.SourceId, location.JsonPointer, message);

    private static string FormatArguments(IReadOnlyList<StoryExpression> arguments) =>
        string.Join(", ", arguments.Select(argument => argument switch
        {
            LiteralExpression literal => $"{literal.Value.Kind}({literal.Value})",
            VariableExpression variable => $"variable({variable.Name})",
            _ => argument.GetType().Name,
        }));
}
