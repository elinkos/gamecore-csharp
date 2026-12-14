namespace Game.Core.Battle;

internal readonly record struct CubeCoordinate(int X, int Y, int Z)
{
    public static CubeCoordinate FromAxial(int q, int r) => new(q, -q - r, r);
}
