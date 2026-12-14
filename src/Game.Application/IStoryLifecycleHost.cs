namespace Game.Application;

public interface IStoryLifecycleHost
{
    void ReturnToMainMenu();
    ValueTask StartNewGameAsync(CancellationToken cancellationToken);
    ValueTask StartNextRoundAsync(CancellationToken cancellationToken);
    void ShowGameOver();
    void ShowGameFin();
}
