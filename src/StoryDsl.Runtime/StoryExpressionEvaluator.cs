namespace StoryDsl;

internal static class StoryExpressionEvaluator
{
    public static async ValueTask<IReadOnlyList<StoryValue>> EvaluateArgumentsAsync(
        IReadOnlyList<StoryExpression> expressions,
        IStoryHost host,
        CancellationToken cancellationToken)
    {
        var values = new List<StoryValue>(expressions.Count);
        foreach (var expression in expressions)
        {
            values.Add(await EvaluateAsync(expression, host, cancellationToken));
        }

        return values;
    }

    public static async ValueTask<StoryValue> EvaluateAsync(
        StoryExpression expression,
        IStoryHost host,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        switch (expression)
        {
            case LiteralExpression literal:
                return literal.Value;
            case VariableExpression variable:
                return await host.GetVariableAsync(variable.Name, cancellationToken);
            case PredicateExpression predicate:
            {
                var arguments = await EvaluateArgumentsAsync(predicate.Arguments, host, cancellationToken);
                return StoryValue.FromBoolean(await host.EvaluatePredicateAsync(predicate.Name, arguments, cancellationToken));
            }
            case UnaryExpression { Operator: "not" } unary:
                return StoryValue.FromBoolean(!(await EvaluateAsync(unary.Operand, host, cancellationToken)).RequireBoolean("not"));
            case BinaryExpression binary:
                return await EvaluateBinaryAsync(binary, host, cancellationToken);
            default:
                throw new StoryExecutionException($"Unsupported expression type '{expression.GetType().Name}'.");
        }
    }

    private static async ValueTask<StoryValue> EvaluateBinaryAsync(
        BinaryExpression expression,
        IStoryHost host,
        CancellationToken cancellationToken)
    {
        var left = await EvaluateAsync(expression.Left, host, cancellationToken);
        if (expression.Operator == "and" && !left.RequireBoolean("and"))
        {
            return StoryValue.FromBoolean(false);
        }

        if (expression.Operator == "or" && left.RequireBoolean("or"))
        {
            return StoryValue.FromBoolean(true);
        }

        var right = await EvaluateAsync(expression.Right, host, cancellationToken);
        return expression.Operator switch
        {
            "and" => StoryValue.FromBoolean(right.RequireBoolean("and")),
            "or" => StoryValue.FromBoolean(right.RequireBoolean("or")),
            "==" => StoryValue.FromBoolean(Equal(left, right)),
            "!=" => StoryValue.FromBoolean(!Equal(left, right)),
            ">" => StoryValue.FromBoolean(Number(left, ">") > Number(right, ">")),
            ">=" => StoryValue.FromBoolean(Number(left, ">=") >= Number(right, ">=")),
            "<" => StoryValue.FromBoolean(Number(left, "<") < Number(right, "<")),
            "<=" => StoryValue.FromBoolean(Number(left, "<=") <= Number(right, "<=")),
            _ => throw new StoryExecutionException($"Unsupported binary operator '{expression.Operator}'."),
        };
    }

    private static bool Equal(StoryValue left, StoryValue right)
    {
        if (left.Kind != right.Kind)
        {
            throw new StoryExecutionException("Equality operands must have the same type.");
        }

        return left.Kind switch
        {
            StoryValueKind.Boolean => left.Boolean == right.Boolean,
            StoryValueKind.Number => left.Number.Equals(right.Number),
            StoryValueKind.String => string.Equals(left.Text, right.Text, StringComparison.Ordinal),
            _ => false,
        };
    }

    private static double Number(StoryValue value, string context) => value.Kind == StoryValueKind.Number
        ? value.Number
        : throw new StoryExecutionException($"Operator '{context}' requires numeric operands.");
}
