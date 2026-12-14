# Detective Consumer Test

This project is an independent consumer of `StoryDsl.Runtime`.

It intentionally references no `Game.*` project and no Godot assembly. The
test models a small detective game by registering its own clue commands,
predicates and interrogation interaction, then running a complete route through
the portable compiler and runner.
