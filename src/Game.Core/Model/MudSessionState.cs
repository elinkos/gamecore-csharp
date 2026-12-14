using Game.Core.Persistence;

namespace Game.Core.Model;

public sealed class MudSessionState
{
    public const int MaxOutputEntries = 100;

    private readonly HashSet<string> _visitedRoomIds = new(StringComparer.Ordinal);
    private readonly List<string> _outputBuffer = [];

    public string CurrentRoomId { get; private set; } = "";

    public IReadOnlySet<string> VisitedRoomIds => _visitedRoomIds;

    public IReadOnlyList<string> OutputBuffer => _outputBuffer;

    public static MudSessionState Restore(MudSessionStateRecord? record)
    {
        if (record is null)
        {
            return new MudSessionState();
        }

        var state = new MudSessionState();
        if (!string.IsNullOrWhiteSpace(record.CurrentRoomId))
        {
            state.SetCurrentRoom(record.CurrentRoomId);
        }

        foreach (var roomId in record.VisitedRoomIds ?? [])
        {
            state.MarkVisited(roomId);
        }

        foreach (var output in record.OutputBuffer ?? [])
        {
            state.AppendOutput(output);
        }

        return state;
    }

    public void SetCurrentRoom(string roomId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(roomId);
        CurrentRoomId = roomId.Trim();
        MarkVisited(CurrentRoomId);
    }

    public void MarkVisited(string roomId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(roomId);
        _visitedRoomIds.Add(roomId.Trim());
    }

    public void AppendOutput(string output)
    {
        if (string.IsNullOrWhiteSpace(output))
        {
            return;
        }

        _outputBuffer.Add(output.Trim());
        while (_outputBuffer.Count > MaxOutputEntries)
        {
            _outputBuffer.RemoveAt(0);
        }
    }

    public void AppendOutput(IEnumerable<string> outputs)
    {
        ArgumentNullException.ThrowIfNull(outputs);
        foreach (var output in outputs)
        {
            AppendOutput(output);
        }
    }

    public void ClearOutput() => _outputBuffer.Clear();

    public MudSessionStateRecord ToRecord() =>
        new(
            CurrentRoomId,
            _visitedRoomIds.OrderBy(static id => id, StringComparer.Ordinal).ToArray(),
            _outputBuffer.ToArray());
}
