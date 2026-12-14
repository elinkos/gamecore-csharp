namespace Game.Core.Story;

public sealed record StoryScript(int Version, IReadOnlyList<Segment> Segments);
public sealed record Segment(string Name, IReadOnlyList<Step> Steps);
public abstract record Step;
public sealed record DialogueStep(string Speaker, string Text) : Step;
public sealed record CommandStep(string Name, IReadOnlyList<ExprNode> Args) : Step;
public sealed record JumpStep(string Target) : Step;
public sealed record ChoiceStep(ChoicePrompt Prompt, IReadOnlyList<ChoiceOption> Options) : Step;
public sealed record ChoicePrompt(string Speaker, string Text);
public sealed record ChoiceOption(string Text, IReadOnlyList<Step> Steps);
public sealed record BattleStep(
    string EncounterId,
    IReadOnlyDictionary<BattleOutcome, IReadOnlyList<Step>> Outcomes,
    bool ApplyResultProjection = false) : Step;
public sealed record BranchStep(IReadOnlyList<BranchCase> Cases, IReadOnlyList<Step>? Fallback) : Step;
public sealed record BranchCase(ExprNode When, IReadOnlyList<Step> Steps);

public abstract record ExprNode;
public sealed record LiteralExprNode(ExprValue Value) : ExprNode;
public sealed record VariableExprNode(string Name) : ExprNode;
public sealed record PredicateExprNode(string Name, IReadOnlyList<ExprNode> Arguments) : ExprNode;
public sealed record NotExprNode(ExprNode Operand) : ExprNode;
public sealed record BinaryExprNode(ExprBinaryOperator Operator, ExprNode Left, ExprNode Right) : ExprNode;

public enum ExprBinaryOperator
{
    And,
    Or,
    Equal,
    NotEqual,
    GreaterThan,
    GreaterThanOrEqual,
    LessThan,
    LessThanOrEqual,
}
