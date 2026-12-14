namespace Game.Application.Composition;

public sealed record ProgressionModule(
    ProgressionModuleContext Context,
    CharacterService Characters,
    SkillMasteryService SkillMastery,
    LifeOriginService LifeOrigin,
    CultivationService Cultivation,
    SkillService Skills);

public static class ProgressionModuleAssembler
{
    public static ProgressionModule Create(GameSession session)
    {
        ArgumentNullException.ThrowIfNull(session);
        var context = new ProgressionModuleContext(
            session.State,
            session.Config,
            session.ContentRepository,
            session.Events);
        var characters = new CharacterService(session);
        return new ProgressionModule(
            context,
            characters,
            // 成长代表服务：只依赖模块上下文与跨模块 contract（roadmap Step 4）。
            new SkillMasteryService(context),
            new LifeOriginService(
                context,
                grantStatPoints: (characterId, points) => characters.GrantStatPoints(characterId, points),
                random: session.RandomService),
            new CultivationService(session),
            new SkillService(session));
    }
}
