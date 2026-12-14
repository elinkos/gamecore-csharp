namespace Game.Application;

public interface IGameActionResultHost
{
    ValueTask HandleActionResultAsync(
        GameActionResult actionResult,
        CancellationToken cancellationToken);
}

public interface IStoryActionResultHost : IGameActionResultHost;
