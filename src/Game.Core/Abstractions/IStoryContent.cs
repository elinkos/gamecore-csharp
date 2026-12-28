using System.Diagnostics.CodeAnalysis;
using Game.Core.Definitions;
using Game.Core.Story;

namespace Game.Foundation.Abstractions;

public interface IStoryContent
{
    StoryDsl.StoryProgram GetStoryProgram(string id);
    bool TryGetStoryProgram(string id, [NotNullWhen(true)] out StoryDsl.StoryProgram? program);
    IReadOnlyCollection<StoryDsl.StoryProgram> GetStoryPrograms();

    StorySegmentEntry GetStorySegment(string id);
    bool TryGetStorySegment(string id, [NotNullWhen(true)] out StorySegmentEntry? entry);
    IReadOnlyCollection<StorySegmentEntry> GetStorySegments();

    StoryBeatDefinition GetStoryBeat(string id);
    bool TryGetStoryBeat(string id, [NotNullWhen(true)] out StoryBeatDefinition? definition);
    IReadOnlyCollection<StoryBeatDefinition> GetStoryBeats();
}
