using System.Text;

namespace Game.Application;

public sealed record MudCommand
{
    public required string Name { get; init; }
    public string Argument { get; init; } = "";
    public IReadOnlyList<string> Tokens { get; init; } = [];
}

public sealed class MudCommandParser
{
    public MudCommand? Parse(string? commandLine)
    {
        if (string.IsNullOrWhiteSpace(commandLine))
        {
            return null;
        }

        var tokens = Tokenize(commandLine);
        if (tokens.Count == 0)
        {
            return null;
        }

        return new MudCommand
        {
            Name = NormalizeCommand(tokens[0]),
            Argument = string.Join(" ", tokens.Skip(1)).Trim(),
            Tokens = tokens,
        };
    }

    private static string NormalizeCommand(string command) =>
        command.Trim().ToLowerInvariant() switch
        {
            "l" => "look",
            "move" or "walk" or "travel" => "go",
            "search" => "explore",
            _ => command.Trim(),
        };

    private static IReadOnlyList<string> Tokenize(string commandLine)
    {
        var tokens = new List<string>();
        var current = new StringBuilder();
        char? quote = null;

        foreach (var character in commandLine.Trim())
        {
            if (quote is { } activeQuote)
            {
                if (character == '\\')
                {
                    current.Append(character);
                    continue;
                }

                if (character == activeQuote)
                {
                    if (current.Length > 0 && current[^1] == '\\')
                    {
                        current.Remove(current.Length - 1, 1);
                    }
                    else
                    {
                        quote = null;
                        continue;
                    }
                }

                current.Append(character);
                continue;
            }

            if (character is '"' or '\'')
            {
                quote = character;
                continue;
            }

            if (char.IsWhiteSpace(character))
            {
                FlushToken(tokens, current);
                continue;
            }

            current.Append(character);
        }

        FlushToken(tokens, current);
        return tokens;
    }

    private static void FlushToken(ICollection<string> tokens, StringBuilder current)
    {
        if (current.Length == 0)
        {
            return;
        }

        tokens.Add(current.ToString());
        current.Clear();
    }
}
