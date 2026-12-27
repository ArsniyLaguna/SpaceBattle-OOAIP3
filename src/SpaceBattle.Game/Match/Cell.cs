using System.Text.Json.Serialization;

namespace SpaceBattle.Game.Match;

/// <summary>Координаты с дробной частью. Угол: 0° вправо, 90° вниз.</summary>
public readonly record struct Cell([property: JsonRequired] double X, [property: JsonRequired] double Y)
{
    private const int Precision = 12;
    internal static readonly double Resolution = Math.Pow(10, -Precision);

    public bool IsOnMap(int width, int height) =>
        IsOnAxis(X, width) && IsOnAxis(Y, height);

    internal bool IsOutside(int width, int height) => !IsOnMap(width, height);

    private static bool IsOnAxis(double coordinate, int size) =>
        coordinate >= 0 && coordinate <= size - 1;

    public static Cell Velocity(double degrees, double distance)
    {
        var radians = degrees * Math.PI / 180.0;
        return new Cell(Math.Cos(radians) * distance, Math.Sin(radians) * distance);
    }

    public Cell Add(Cell velocity)
    {
        // Округление устраняет ошибки представления для кратных 90° направлений.
        return new Cell(Math.Round(X + velocity.X, Precision), Math.Round(Y + velocity.Y, Precision));
    }

    public Cell Step(double degrees, double distance) => Add(Velocity(degrees, distance));
}
