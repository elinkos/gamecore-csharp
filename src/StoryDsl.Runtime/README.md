# StoryDsl.Runtime

`StoryDsl.Runtime` is a host-agnostic narrative compiler and execution engine. It depends only on the .NET base class library and `System.Text.Json`; it has no dependency on Godot or any `Game.*` project.

## Capabilities

- Strict JSON compilation with stable diagnostic codes and JSON Pointer locations.
- Dialogue, commands, choices, branches, jumps and host-defined interactions.
- Boolean, numeric and string values; variables, predicates and short-circuit expressions.
- Explicit command, predicate and interaction schemas.
- Unknown, duplicate and missing property detection.
- Version, invocation arity/type, segment, step id, jump and outcome validation.
- Structured asynchronous execution results.
- Observer-based event tracing that does not control whether execution occurs.
- Cancellation, host exception context and configurable execution budgets.

The engine intentionally has no built-in battle, quest, inventory or UI concept. Games register those capabilities as commands, predicates and interactions.

## Compile

```csharp
var schema = new StorySchema()
    .AddCommand(new StoryInvocationSchema(
        "grant_currency",
        [
            new StoryParameterSchema("currency", StoryValueKind.String),
            new StoryParameterSchema("amount", StoryValueKind.Number),
        ]))
    .AddInteraction(new StoryInteractionSchema(
        "combat",
        new HashSet<string>(["encounterId"], StringComparer.Ordinal),
        new HashSet<string>(StringComparer.Ordinal),
        new HashSet<string>(["win", "lose"], StringComparer.Ordinal)));

var result = new StoryCompiler().Compile(
    "chapter-1.story.json",
    json,
    new StoryCompileOptions { Schema = schema });
var program = result.RequireProgram();
```

## Run

Implement `IStoryHost` for game state and presentation, then run the compiled program:

```csharp
var result = await new StoryRunner().RunAsync(
    program,
    new StoryRunRequest("chapter_1", MaxExecutedSteps: 100_000),
    host,
    observer,
    cancellationToken);
```

`IStoryObserver` is optional. Execution always occurs exactly once when `RunAsync` is awaited; observing or not observing events does not change side effects.

## Extension Boundary

- Commands perform game actions and may request a jump.
- Predicates query game rules for branch conditions.
- Interactions hand control to a game-specific subsystem and return a named outcome.
- Root extensions allow an owning game to add a validated envelope around the portable story language.

Keep game-specific persistence, rewards, map placement and presentation outside this package.
