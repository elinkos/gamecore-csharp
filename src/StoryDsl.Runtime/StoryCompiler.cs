using System.Text.Json;

namespace StoryDsl;

public sealed class StoryCompiler
{
    private readonly List<StoryDiagnostic> _diagnostics = [];
    private StoryCompileOptions _options = new();
    private string _sourceId = "";
    private int _nodeCount;

    public StoryCompileResult Compile(string sourceId, string json, StoryCompileOptions? options = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(sourceId);
        ArgumentNullException.ThrowIfNull(json);

        _diagnostics.Clear();
        _options = options ?? new StoryCompileOptions();
        _sourceId = sourceId;
        _nodeCount = 0;

        JsonDocument document;
        try
        {
            document = JsonDocument.Parse(json, new JsonDocumentOptions
            {
                MaxDepth = _options.MaxDepth,
                CommentHandling = JsonCommentHandling.Disallow,
                AllowTrailingCommas = false,
            });
        }
        catch (JsonException exception)
        {
            Add(StoryDiagnosticCodes.InvalidJson, exception.Message, "");
            return new StoryCompileResult(null, _diagnostics.ToArray());
        }

        using (document)
        {
            var program = CompileRoot(document.RootElement);
            if (_diagnostics.Any(static item => item.Severity == StoryDiagnosticSeverity.Error))
            {
                program = null;
            }
            return new StoryCompileResult(program, _diagnostics.ToArray());
        }
    }

    private StoryProgram? CompileRoot(JsonElement root)
    {
        if (!RequireObject(root, "")) return null;
        CheckProperties(root, "", ["version", "segments", .. _options.AllowedRootExtensions]);

        var version = ReadInt(root, "version", "");
        if (version is not null && version != _options.SupportedVersion)
        {
            Add(StoryDiagnosticCodes.UnsupportedVersion,
                $"Version {version} is not supported; expected {_options.SupportedVersion}.", "/version");
        }

        if (!TryProperty(root, "segments", "", out var segmentsElement) ||
            !RequireArray(segmentsElement, "/segments"))
        {
            return null;
        }

        var segments = new Dictionary<string, StorySegment>(StringComparer.Ordinal);
        var index = 0;
        foreach (var element in segmentsElement.EnumerateArray())
        {
            var pointer = $"/segments/{index}";
            var segment = CompileSegment(element, pointer);
            if (segment is not null && !segments.TryAdd(segment.Id, segment))
            {
                Add(StoryDiagnosticCodes.DuplicateSegment, $"Segment '{segment.Id}' is duplicated.", pointer + "/name", segment.Id);
            }
            index++;
        }

        if (_options.ValidateJumpTargets)
        {
            foreach (var segment in segments.Values)
            {
                VisitSteps(segment.Steps, step =>
                {
                    if (step is JumpStep jump && !segments.ContainsKey(jump.Target))
                    {
                        Add(StoryDiagnosticCodes.MissingJumpTarget,
                            $"Jump target '{jump.Target}' does not exist.", jump.Location.JsonPointer + "/target", segment.Id, step.Id);
                    }
                });
            }
        }

        foreach (var segment in segments.Values)
        {
            var stepIds = new HashSet<string>(StringComparer.Ordinal);
            VisitSteps(segment.Steps, step =>
            {
                if (step.Id is not null && !stepIds.Add(step.Id))
                {
                    Add(StoryDiagnosticCodes.DuplicateStep,
                        $"Step id '{step.Id}' is duplicated in segment '{segment.Id}'.",
                        step.Location.JsonPointer + "/id", segment.Id, step.Id);
                }
            });
        }

        return new StoryProgram(version ?? _options.SupportedVersion, segments);
    }

    private StorySegment? CompileSegment(JsonElement element, string pointer)
    {
        if (!RequireObject(element, pointer)) return null;
        CheckProperties(element, pointer, ["name", "steps"]);
        var id = ReadNonBlankString(element, "name", pointer);
        var steps = ReadSteps(element, "steps", pointer, id);
        return id is null || steps is null ? null : new StorySegment(id, steps);
    }

    private IReadOnlyList<StoryStep>? ReadSteps(
        JsonElement parent,
        string propertyName,
        string pointer,
        string? segmentId)
    {
        if (!TryProperty(parent, propertyName, pointer, out var element) ||
            !RequireArray(element, pointer + "/" + propertyName)) return null;

        return ReadStepsArray(element, pointer + "/" + propertyName, segmentId);
    }

    private IReadOnlyList<StoryStep> ReadStepsArray(
        JsonElement element,
        string arrayPointer,
        string? segmentId)
    {
        var steps = new List<StoryStep>();
        var index = 0;
        foreach (var stepElement in element.EnumerateArray())
        {
            if (++_nodeCount > _options.MaxNodes)
            {
                Add(StoryDiagnosticCodes.InvalidValue, $"Story exceeds maximum node count {_options.MaxNodes}.", arrayPointer);
                break;
            }
            var step = CompileStep(stepElement, $"{arrayPointer}/{index}", segmentId);
            if (step is not null) steps.Add(step);
            index++;
        }
        return steps;
    }

    private StoryStep? CompileStep(JsonElement element, string pointer, string? segmentId)
    {
        if (!RequireObject(element, pointer)) return null;
        var kind = ReadNonBlankString(element, "kind", pointer);
        var id = ReadOptionalNonBlankString(element, "id", pointer);
        if (kind is null) return null;
        var location = new StoryLocation(_sourceId, pointer, segmentId, id);

        return kind switch
        {
            "dialogue" => CompileDialogue(element, location, id),
            "command" => CompileCommand(element, location, id),
            "jump" => CompileJump(element, location, id),
            "choice" => CompileChoice(element, location, id),
            "branch" => CompileBranch(element, location, id),
            "interaction" => CompileInteraction(element, location, id),
            _ => InvalidStep(kind, location),
        };
    }

    private StoryStep? CompileDialogue(JsonElement element, StoryLocation location, string? id)
    {
        CheckProperties(element, location.JsonPointer, ["id", "kind", "speaker", "text"]);
        var speaker = ReadPresentationString(element, "speaker", location.JsonPointer);
        var text = ReadPresentationString(element, "text", location.JsonPointer);
        return speaker is null || text is null ? null : new DialogueStep(id, location, speaker, text);
    }

    private StoryStep? CompileCommand(JsonElement element, StoryLocation location, string? id)
    {
        CheckProperties(element, location.JsonPointer, ["id", "kind", "name", "args"]);
        var name = ReadNonBlankString(element, "name", location.JsonPointer);
        var args = ReadExpressions(element, "args", location.JsonPointer, valueArguments: true);
        if (name is null || args is null) return null;
        ValidateInvocation(name, args, location, isPredicate: false);
        return new CommandStep(id, location, name, args);
    }

    private StoryStep? CompileJump(JsonElement element, StoryLocation location, string? id)
    {
        CheckProperties(element, location.JsonPointer, ["id", "kind", "target"]);
        var target = ReadNonBlankString(element, "target", location.JsonPointer);
        return target is null ? null : new JumpStep(id, location, target);
    }

    private StoryStep? CompileChoice(JsonElement element, StoryLocation location, string? id)
    {
        CheckProperties(element, location.JsonPointer, ["id", "kind", "prompt", "options"]);
        if (!TryProperty(element, "prompt", location.JsonPointer, out var prompt) ||
            !RequireObject(prompt, location.JsonPointer + "/prompt")) return null;
        CheckProperties(prompt, location.JsonPointer + "/prompt", ["speaker", "text"]);
        var speaker = ReadPresentationString(prompt, "speaker", location.JsonPointer + "/prompt");
        var text = ReadPresentationString(prompt, "text", location.JsonPointer + "/prompt");
        if (!TryProperty(element, "options", location.JsonPointer, out var optionsElement) ||
            !RequireArray(optionsElement, location.JsonPointer + "/options")) return null;

        var options = new List<StoryChoiceOption>();
        var index = 0;
        foreach (var option in optionsElement.EnumerateArray())
        {
            var pointer = location.JsonPointer + "/options/" + index;
            if (RequireObject(option, pointer))
            {
                CheckProperties(option, pointer, ["text", "steps"]);
                var optionText = ReadNonBlankString(option, "text", pointer);
                var steps = ReadSteps(option, "steps", pointer, location.SegmentId);
                if (optionText is not null && steps is not null)
                    options.Add(new StoryChoiceOption(optionText, steps, location with { JsonPointer = pointer }));
            }
            index++;
        }
        if (options.Count == 0) Add(StoryDiagnosticCodes.InvalidValue, "Choice must contain at least one option.", location.JsonPointer + "/options", location.SegmentId, id);
        return speaker is null || text is null ? null : new ChoiceStep(id, location, speaker, text, options);
    }

    private StoryStep? CompileBranch(JsonElement element, StoryLocation location, string? id)
    {
        CheckProperties(element, location.JsonPointer, ["id", "kind", "cases", "fallback"]);
        if (!TryProperty(element, "cases", location.JsonPointer, out var casesElement) ||
            !RequireArray(casesElement, location.JsonPointer + "/cases")) return null;
        var cases = new List<StoryBranchCase>();
        var index = 0;
        foreach (var item in casesElement.EnumerateArray())
        {
            var pointer = location.JsonPointer + "/cases/" + index;
            if (RequireObject(item, pointer))
            {
                CheckProperties(item, pointer, ["when", "steps"]);
                var condition = ReadExpressionProperty(item, "when", pointer, false, location.SegmentId, id);
                var steps = ReadSteps(item, "steps", pointer, location.SegmentId);
                if (condition is not null && steps is not null)
                    cases.Add(new StoryBranchCase(condition, steps, location with { JsonPointer = pointer }));
            }
            index++;
        }
        if (cases.Count == 0) Add(StoryDiagnosticCodes.InvalidValue, "Branch must contain at least one case.", location.JsonPointer + "/cases", location.SegmentId, id);
        IReadOnlyList<StoryStep>? fallback = null;
        if (element.TryGetProperty("fallback", out var fallbackElement) && fallbackElement.ValueKind != JsonValueKind.Null)
        {
            fallback = ReadSteps(element, "fallback", location.JsonPointer, location.SegmentId);
        }
        return new BranchStep(id, location, cases, fallback);
    }

    private StoryStep? CompileInteraction(JsonElement element, StoryLocation location, string? id)
    {
        CheckProperties(element, location.JsonPointer, ["id", "kind", "interaction", "properties", "outcomes"]);
        var interaction = ReadNonBlankString(element, "interaction", location.JsonPointer);
        var properties = new Dictionary<string, StoryValue>(StringComparer.Ordinal);
        if (element.TryGetProperty("properties", out var propertyElement))
        {
            if (RequireObject(propertyElement, location.JsonPointer + "/properties"))
            {
                CheckDuplicateProperties(propertyElement, location.JsonPointer + "/properties");
                foreach (var property in propertyElement.EnumerateObject())
                {
                    var value = ReadLiteral(property.Value, location.JsonPointer + "/properties/" + Escape(property.Name));
                    if (value is not null) properties[property.Name] = value.Value;
                }
            }
        }
        return interaction is null ? null : CompileInteractionOutcomes(element, location, id, interaction, properties);
    }

    private InteractionStep CompileInteractionOutcomes(
        JsonElement element, StoryLocation location, string? id, string kind,
        IReadOnlyDictionary<string, StoryValue> properties)
    {
        var outcomes = new Dictionary<string, IReadOnlyList<StoryStep>>(StringComparer.Ordinal);
        var requiresOutcome = !_options.Schema.TryGetInteraction(kind, out var schema) || schema.RequiresOutcome;
        if (element.TryGetProperty("outcomes", out var outcomesElement))
        {
            if (RequireObject(outcomesElement, location.JsonPointer + "/outcomes"))
            {
                CheckDuplicateProperties(outcomesElement, location.JsonPointer + "/outcomes");
                foreach (var property in outcomesElement.EnumerateObject())
                {
                    var outcomePointer = location.JsonPointer + "/outcomes/" + Escape(property.Name);
                    if (property.Value.ValueKind != JsonValueKind.Array)
                    {
                        Add(StoryDiagnosticCodes.InvalidValue, "Interaction outcome must be an array.", outcomePointer);
                        continue;
                    }

                    outcomes[property.Name] = ReadStepsArray(property.Value, outcomePointer, location.SegmentId);
                }
            }
        }
        else if (requiresOutcome)
        {
            Add(StoryDiagnosticCodes.RequiredProperty, "Required property 'outcomes' is missing.", location.JsonPointer);
        }

        ValidateInteraction(kind, properties, outcomes, location);
        return new InteractionStep(id, location, kind, properties, outcomes);
    }

    private IReadOnlyList<StoryExpression>? ReadExpressions(JsonElement parent, string propertyName, string pointer, bool valueArguments)
    {
        if (!TryProperty(parent, propertyName, pointer, out var element) || !RequireArray(element, pointer + "/" + propertyName)) return null;
        var result = new List<StoryExpression>();
        var index = 0;
        foreach (var item in element.EnumerateArray())
        {
            var expression = CompileExpression(item, $"{pointer}/{propertyName}/{index}", valueArguments, segmentId: null, stepId: null);
            if (expression is not null) result.Add(expression);
            index++;
        }
        return result;
    }

    private StoryExpression? ReadExpressionProperty(JsonElement parent, string name, string pointer, bool valueOnly, string? segmentId = null, string? stepId = null) =>
        TryProperty(parent, name, pointer, out var element) ? CompileExpression(element, pointer + "/" + name, valueOnly, segmentId, stepId) : null;

    private StoryExpression? CompileExpression(JsonElement element, string pointer, bool valueOnly, string? segmentId = null, string? stepId = null)
    {
        var literal = ReadLiteral(element, pointer, reportInvalid: false);
        if (literal is not null) return new LiteralExpression(literal.Value);
        if (element.ValueKind != JsonValueKind.Array)
        {
            Add(StoryDiagnosticCodes.InvalidValue, "Expression must be a literal or expression array.", pointer, segmentId, stepId);
            return null;
        }
        var items = element.EnumerateArray().ToArray();
        if (items.Length == 0 || items[0].ValueKind != JsonValueKind.String)
        {
            Add(StoryDiagnosticCodes.InvalidValue, "Expression array must start with an operator string.", pointer, segmentId, stepId);
            return null;
        }
        var op = items[0].GetString()!;
        if (op == "var")
        {
            if (items.Length != 2 || items[1].ValueKind != JsonValueKind.String || string.IsNullOrWhiteSpace(items[1].GetString()))
            {
                Add(StoryDiagnosticCodes.InvalidValue, "Variable expression must be ['var', <non-empty name>].", pointer, segmentId, stepId);
                return null;
            }
            return new VariableExpression(items[1].GetString()!);
        }
        if (valueOnly)
        {
            Add(StoryDiagnosticCodes.InvalidValue, "Value argument only supports literals and variables.", pointer, segmentId, stepId);
            return null;
        }
        if (op == "pred")
        {
            if (items.Length < 2 || items[1].ValueKind != JsonValueKind.String || string.IsNullOrWhiteSpace(items[1].GetString()))
            {
                Add(StoryDiagnosticCodes.InvalidValue, "Predicate expression requires a non-empty name.", pointer, segmentId, stepId);
                return null;
            }
            var args = new List<StoryExpression>();
            for (var index = 2; index < items.Length; index++)
            {
                var argument = CompileExpression(items[index], pointer + "/" + index, true, segmentId, stepId);
                if (argument is not null) args.Add(argument);
            }
            var name = items[1].GetString()!;
            ValidateInvocation(name, args, new StoryLocation(_sourceId, pointer, segmentId, stepId), isPredicate: true);
            return new PredicateExpression(name, args);
        }
        if (op == "not" && items.Length == 2)
        {
            var operand = CompileExpression(items[1], pointer + "/1", false, segmentId, stepId);
            return operand is null ? null : new UnaryExpression(op, operand);
        }
        if (op is "and" or "or" or "==" or "!=" or ">" or ">=" or "<" or "<=" && items.Length == 3)
        {
            var left = CompileExpression(items[1], pointer + "/1", false, segmentId, stepId);
            var right = CompileExpression(items[2], pointer + "/2", false, segmentId, stepId);
            return left is null || right is null ? null : new BinaryExpression(op, left, right);
        }
        Add(StoryDiagnosticCodes.InvalidValue, $"Unsupported expression operator or arity '{op}'.", pointer, segmentId, stepId);
        return null;
    }

    private void ValidateInvocation(string name, IReadOnlyList<StoryExpression> args, StoryLocation location, bool isPredicate)
    {
        var found = isPredicate ? _options.Schema.TryGetPredicate(name, out var schema) : _options.Schema.TryGetCommand(name, out schema);
        var required = isPredicate ? _options.Schema.RequireKnownPredicates : _options.Schema.RequireKnownCommands;
        if (!found)
        {
            if (required) Add(isPredicate ? StoryDiagnosticCodes.UnknownPredicate : StoryDiagnosticCodes.UnknownCommand,
                $"{(isPredicate ? "Predicate" : "Command")} '{name}' is not registered.", location.JsonPointer, location.SegmentId, location.StepId);
            return;
        }
        ValidateArguments(name, args, schema, location, isPredicate);
    }

    private void ValidateArguments(string name, IReadOnlyList<StoryExpression> args, StoryInvocationSchema schema, StoryLocation location, bool isPredicate)
    {
        var variadic = schema.Parameters.LastOrDefault()?.Variadic == true;
        var minimum = schema.Parameters.Count(item => !item.Optional && !item.Variadic);
        var maximum = variadic ? int.MaxValue : schema.Parameters.Count;
        if (args.Count < minimum || args.Count > maximum)
        {
            Add(StoryDiagnosticCodes.ArgumentCount,
                $"Invocation '{name}' expects {(variadic ? $"at least {minimum}" : $"{minimum}..{maximum}")} arguments, got {args.Count}.",
                location.JsonPointer, location.SegmentId, location.StepId);
        }
        for (var index = 0; index < args.Count && schema.Parameters.Count > 0; index++)
        {
            var parameter = index < schema.Parameters.Count ? schema.Parameters[index] : schema.Parameters[^1];
            if (parameter.Type is not null && args[index] is LiteralExpression literal && literal.Value.Kind != parameter.Type)
            {
                var argPointer = isPredicate
                    ? $"{location.JsonPointer}/{index + 2}"
                    : $"{location.JsonPointer}/args/{index}";
                Add(StoryDiagnosticCodes.ArgumentType,
                    $"Invocation '{name}' argument '{parameter.Name}' expects {parameter.Type}, got {literal.Value.Kind}.",
                    argPointer, location.SegmentId, location.StepId);
            }
        }
    }

    private void ValidateInteraction(string kind, IReadOnlyDictionary<string, StoryValue> properties,
        IReadOnlyDictionary<string, IReadOnlyList<StoryStep>> outcomes, StoryLocation location)
    {
        if (!_options.Schema.TryGetInteraction(kind, out var schema))
        {
            Add(StoryDiagnosticCodes.UnknownInteraction, $"Interaction '{kind}' is not registered.", location.JsonPointer, location.SegmentId, location.StepId);
            return;
        }
        foreach (var required in schema.RequiredProperties)
            if (!properties.ContainsKey(required)) Add(StoryDiagnosticCodes.RequiredProperty, $"Interaction '{kind}' requires property '{required}'.", location.JsonPointer + "/properties", location.SegmentId, location.StepId);
        foreach (var property in properties.Keys)
            if (!schema.RequiredProperties.Contains(property) && !schema.OptionalProperties.Contains(property)) Add(StoryDiagnosticCodes.UnknownProperty, $"Interaction '{kind}' does not support property '{property}'.", location.JsonPointer + "/properties/" + Escape(property), location.SegmentId, location.StepId);
        if (schema.RequiresOutcome && outcomes.Count == 0) Add(StoryDiagnosticCodes.InteractionOutcome, $"Interaction '{kind}' requires at least one outcome.", location.JsonPointer + "/outcomes", location.SegmentId, location.StepId);
        foreach (var outcome in outcomes.Keys)
            if (!schema.AllowedOutcomes.Contains(outcome)) Add(StoryDiagnosticCodes.InteractionOutcome, $"Interaction '{kind}' does not support outcome '{outcome}'.", location.JsonPointer + "/outcomes/" + Escape(outcome), location.SegmentId, location.StepId);
    }

    private StoryStep? InvalidStep(string kind, StoryLocation location)
    {
        Add(StoryDiagnosticCodes.InvalidValue, $"Unsupported step kind '{kind}'.", location.JsonPointer + "/kind", location.SegmentId, location.StepId);
        return null;
    }

    private static void VisitSteps(IEnumerable<StoryStep> steps, Action<StoryStep> visitor)
    {
        foreach (var step in steps)
        {
            visitor(step);
            switch (step)
            {
                case ChoiceStep choice:
                    foreach (var option in choice.Options) VisitSteps(option.Steps, visitor);
                    break;
                case BranchStep branch:
                    foreach (var item in branch.Cases) VisitSteps(item.Steps, visitor);
                    if (branch.Fallback is not null) VisitSteps(branch.Fallback, visitor);
                    break;
                case InteractionStep interaction:
                    foreach (var outcome in interaction.Outcomes.Values) VisitSteps(outcome, visitor);
                    break;
            }
        }
    }

    private void CheckProperties(JsonElement element, string pointer, IReadOnlyCollection<string> allowed)
    {
        CheckDuplicateProperties(element, pointer);
        foreach (var property in element.EnumerateObject())
            if (!allowed.Contains(property.Name, StringComparer.Ordinal)) Add(StoryDiagnosticCodes.UnknownProperty, $"Property '{property.Name}' is not allowed here.", pointer + "/" + Escape(property.Name));
    }

    private void CheckDuplicateProperties(JsonElement element, string pointer)
    {
        var names = new HashSet<string>(StringComparer.Ordinal);
        foreach (var property in element.EnumerateObject())
            if (!names.Add(property.Name)) Add(StoryDiagnosticCodes.DuplicateProperty, $"Property '{property.Name}' is duplicated.", pointer + "/" + Escape(property.Name));
    }

    private bool TryProperty(JsonElement parent, string name, string pointer, out JsonElement value)
    {
        if (parent.TryGetProperty(name, out value)) return true;
        Add(StoryDiagnosticCodes.RequiredProperty, $"Required property '{name}' is missing.", pointer);
        return false;
    }

    private string? ReadNonBlankString(JsonElement parent, string name, string pointer)
    {
        if (!TryProperty(parent, name, pointer, out var value)) return null;
        if (value.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(value.GetString())) return value.GetString();
        Add(StoryDiagnosticCodes.InvalidValue, $"Property '{name}' must be a non-empty string.", pointer + "/" + name);
        return null;
    }

    private string? ReadOptionalNonBlankString(JsonElement parent, string name, string pointer)
    {
        if (!parent.TryGetProperty(name, out var value)) return null;
        if (value.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(value.GetString())) return value.GetString();
        Add(StoryDiagnosticCodes.InvalidValue, $"Property '{name}' must be a non-empty string.", pointer + "/" + name);
        return null;
    }

    private string? ReadPresentationString(JsonElement parent, string name, string pointer)
    {
        if (!_options.AllowEmptyPresentationText)
        {
            return ReadNonBlankString(parent, name, pointer);
        }
        if (!TryProperty(parent, name, pointer, out var value)) return null;
        if (value.ValueKind == JsonValueKind.String) return value.GetString() ?? "";
        Add(StoryDiagnosticCodes.InvalidValue, $"Property '{name}' must be a string.", pointer + "/" + name);
        return null;
    }

    private int? ReadInt(JsonElement parent, string name, string pointer)
    {
        if (!TryProperty(parent, name, pointer, out var value)) return null;
        if (value.TryGetInt32(out var result)) return result;
        Add(StoryDiagnosticCodes.InvalidValue, $"Property '{name}' must be an integer.", pointer + "/" + name);
        return null;
    }

    private StoryValue? ReadLiteral(JsonElement value, string pointer, bool reportInvalid = true)
    {
        if (value.ValueKind == JsonValueKind.String) return StoryValue.FromString(value.GetString()!);
        if (value.ValueKind is JsonValueKind.True or JsonValueKind.False) return StoryValue.FromBoolean(value.GetBoolean());
        if (value.ValueKind == JsonValueKind.Number && value.TryGetDouble(out var number) && double.IsFinite(number)) return StoryValue.FromNumber(number);
        if (reportInvalid) Add(StoryDiagnosticCodes.InvalidValue, "Value must be string, finite number or boolean.", pointer);
        return null;
    }

    private bool RequireObject(JsonElement element, string pointer)
    {
        if (element.ValueKind == JsonValueKind.Object) return true;
        Add(StoryDiagnosticCodes.InvalidValue, "Value must be an object.", pointer);
        return false;
    }

    private bool RequireArray(JsonElement element, string pointer)
    {
        if (element.ValueKind == JsonValueKind.Array) return true;
        Add(StoryDiagnosticCodes.InvalidValue, "Value must be an array.", pointer);
        return false;
    }

    private void Add(string code, string message, string pointer, string? segment = null, string? step = null) =>
        _diagnostics.Add(new StoryDiagnostic(code, StoryDiagnosticSeverity.Error, message,
            new StoryLocation(_sourceId, pointer, segment, step)));

    private static string Escape(string value) => value.Replace("~", "~0", StringComparison.Ordinal).Replace("/", "~1", StringComparison.Ordinal);
}
