using System.Diagnostics.CodeAnalysis;
using Game.Core.Definitions;

namespace Game.Foundation.Abstractions;

public interface IItemContent
{
    ItemDefinition GetItem(string id);
    bool TryGetItem(string id, [NotNullWhen(true)] out ItemDefinition? definition);
    IReadOnlyCollection<ItemDefinition> GetItems();

    EquipmentDefinition GetEquipment(string id);
    bool TryGetEquipment(string id, [NotNullWhen(true)] out EquipmentDefinition? definition);
}
