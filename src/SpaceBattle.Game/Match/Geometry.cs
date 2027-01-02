namespace SpaceBattle.Game.Match;

/// <summary>Пересечение отрезка движения с кругом цели (доля длины отрезка).</summary>
public static class Geometry
{
    public static double? HitFraction(Cell start, Cell end, Cell center, double radius, bool allowSeparation = false)
    {
        var dx = end.X - start.X; var dy = end.Y - start.Y;
        var ox = start.X - center.X; var oy = start.Y - center.Y;
        var a = dx * dx + dy * dy;
        if (a <= 0) return null;
        var b = 2 * (ox * dx + oy * dy);
        var c = ox * ox + oy * oy - radius * radius;
        // Из совпавших точек разрешаем разъехаться; не блокируем движение наружу.
        if (c <= 0) return allowSeparation && b >= 0 ? null : 0;
        var discriminant = b * b - 4 * a * c;
        var hit = (-b - Math.Sqrt(discriminant)) / (2 * a);
        // Отрицательный дискриминант даёт NaN, который не проходит проверку отрезка.
        return OnSegment(hit);
    }

    internal static double? OnSegment(double fraction) => fraction is >= 0 and <= 1 ? fraction : null;
}
