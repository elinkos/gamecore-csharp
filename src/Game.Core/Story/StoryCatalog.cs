namespace Game.Core.Story;

public sealed record StorySegmentEntry(
    string Id,
    string ScriptId,
    StoryDsl.StoryProgram Program,
    StoryDsl.StorySegment Segment);
