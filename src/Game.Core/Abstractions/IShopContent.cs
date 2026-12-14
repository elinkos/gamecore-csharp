using System.Diagnostics.CodeAnalysis;
using Game.Core.Definitions;

namespace Game.Core.Abstractions;

public interface IShopContent
{
    ShopDefinition GetShop(string id);
    bool TryGetShop(string id, [NotNullWhen(true)] out ShopDefinition? definition);
    IReadOnlyCollection<ShopDefinition> GetShops();
}
