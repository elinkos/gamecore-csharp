using System.Text.Json;
using System.Text.Json.Serialization;

namespace StoryDsl;

public sealed record StoryProgram(int Version, IReadOnlyDictionary<string, StorySegment> Segments);

public sealed record StorySegment(string Id, IReadOnlyList<StoryStep> Steps)
{
    public string Name => Id;
}

[JsonPolymorphic(TypeDiscriminatorPropertyName = "type")]
[JsonDerivedType(typeof(DialogueStep), "dialogue")]
[JsonDerivedType(typeof(CommandStep), "command")]
[JsonDerivedType(typeof(JumpStep), "jump")]
[JsonDerivedType(typeof(ChoiceStep), "choice")]
[JsonDerivedType(typeof(BranchStep), "branch")]
[JsonDerivedType(typeof(InteractionStep), "interaction")]
public abstract record StoryStep(string? Id, StoryLocation Location);

public sealed record DialogueStep(
    string? Id,
    StoryLocation Location,
    string Speaker,
    string Text) : StoryStep(Id, Location);

public sealed record CommandStep(
    string? Id,
    StoryLocation Location,
    string Name,
    IReadOnlyList<StoryExpression> Arguments) : StoryStep(Id, Location)
{
    public IReadOnlyList<StoryExpression> Args => Arguments;
}

public sealed record JumpStep(
    string? Id,
    StoryLocation Location,
    string Target) : StoryStep(Id, Location);

public sealed record ChoiceStep(
    string? Id,
    StoryLocation Location,
    string Speaker,
    string Text,
    IReadOnlyList<StoryChoiceOption> Options) : StoryStep(Id, Location)
{
    public StoryChoicePrompt Prompt => new(Speaker, Text);
}

public sealed record StoryChoicePrompt(string Speaker, string Text);

public sealed record StoryChoiceOption(
    string Text,
    IReadOnlyList<StoryStep> Steps,
    StoryLocation Location);

public sealed record BranchStep(
    string? Id,
    StoryLocation Location,
    IReadOnlyList<StoryBranchCase> Cases,
    IReadOnlyList<StoryStep>? Fallback) : StoryStep(Id, Location);

public sealed record StoryBranchCase(
    StoryExpression Condition,
    IReadOnlyList<StoryStep> Steps,
    StoryLocation Location)
{
    public StoryExpression When => Condition;
}

public sealed record InteractionStep(
    string? Id,
    StoryLocation Location,
    string Kind,
    IReadOnlyDictionary<string, StoryValue> Properties,
    IReadOnlyDictionary<string, IReadOnlyList<StoryStep>> Outcomes) : StoryStep(Id, Location);

[JsonPolymorphic(TypeDiscriminatorPropertyName = "type")]
[JsonDerivedType(typeof(LiteralExpression), "literal")]
[JsonDerivedType(typeof(VariableExpression), "variable")]
[JsonDerivedType(typeof(PredicateExpression), "predicate")]
[JsonDerivedType(typeof(UnaryExpression), "unary")]
[JsonDerivedType(typeof(BinaryExpression), "binary")]
public abstract record StoryExpression;

public sealed record LiteralExpression(StoryValue Value) : StoryExpression;

public sealed record VariableExpression(string Name) : StoryExpression;

public sealed record PredicateExpression(
    string Name,
    IReadOnlyList<StoryExpression> Arguments) : StoryExpression;

public sealed record UnaryExpression(string Operator, StoryExpression Operand) : StoryExpression;

public sealed record BinaryExpression(
    string Operator,
    StoryExpression Left,
    StoryExpression Right) : StoryExpression;

public enum StoryValueKind
{
    Boolean,
    Number,
    String,
}

[JsonConverter(typeof(StoryValueJsonConverter))]
public readonly record struct StoryValue
{
    private StoryValue(StoryValueKind kind, bool boolean, double number, string? text)
    {
        Kind = kind;
        Boolean = boolean;
        Number = number;
        Text = text;
    }

    public StoryValueKind Kind { get; }
    public bool Boolean { get; }
    public double Number { get; }
    public string? Text { get; }

    public static StoryValue FromBoolean(bool value) => new(StoryValueKind.Boolean, value, 0, null);
    public static StoryValue FromNumber(double value) => new(StoryValueKind.Number, false, value, null);
    public static StoryValue FromString(string value) => new(StoryValueKind.String, false, 0, value);

    public bool RequireBoolean(string context) => Kind == StoryValueKind.Boolean
        ? Boolean
        : throw new StoryExecutionException($"{context} requires boolean, got {Kind}.");

    public override string ToString() => Kind switch
    {
        StoryValueKind.Boolean => Boolean ? "true" : "false",
        StoryValueKind.Number => Number.ToString(System.Globalization.CultureInfo.InvariantCulture),
        StoryValueKind.String => Text ?? "",
        _ => "",
    };
}

public sealed class StoryValueJsonConverter : JsonConverter<StoryValue>
{
    public override StoryValue Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) =>
        reader.TokenType switch
        {
            JsonTokenType.True => StoryValue.FromBoolean(true),
            JsonTokenType.False => StoryValue.FromBoolean(false),
            JsonTokenType.Number => ReadFiniteNumber(ref reader),
            JsonTokenType.String => StoryValue.FromString(reader.GetString()!),
            _ => throw new JsonException($"StoryValue expects boolean, number, or string, got {reader.TokenType}."),
        };

    public override void Write(Utf8JsonWriter writer, StoryValue value, JsonSerializerOptions options)
    {
        switch (value.Kind)
        {
            case StoryValueKind.Boolean:
                writer.WriteBooleanValue(value.Boolean);
                break;
            case StoryValueKind.Number:
                if (!double.IsFinite(value.Number))
                {
                    throw new JsonException($"StoryValue number must be finite, got {value.Number}.");
                }
                writer.WriteNumberValue(value.Number);
                break;
            case StoryValueKind.String:
                writer.WriteStringValue(value.Text ?? "");
                break;
            default:
                throw new JsonException($"Unsupported StoryValueKind '{value.Kind}'.");
        }
    }

    private static StoryValue ReadFiniteNumber(ref Utf8JsonReader reader)
    {
        var number = reader.GetDouble();
        if (!double.IsFinite(number))
        {
            throw new JsonException($"StoryValue number must be finite, got {number}.");
        }
        return StoryValue.FromNumber(number);
    }
}

public sealed record StoryLocation(string SourceId, string JsonPointer, string? SegmentId = null, string? StepId = null);
