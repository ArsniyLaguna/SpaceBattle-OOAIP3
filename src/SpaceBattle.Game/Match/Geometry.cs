namespace SpaceBattle.Game.Match;

/// <summary>Пересечение отрезка движения с кругом цели (доля длины отрезка).</summary>
internal static class Geometry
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
        if (allowSeparation && c <= 0 && b >= 0) return null;
        if (c <= 0) return 0;
        var discriminant = b * b - 4 * a * c;
        if (discriminant < 0) return null;
        var hit = (-b - Math.Sqrt(discriminant)) / (2 * a);
        return hit >= 0 && hit <= 1 ? hit : null;
    }
}
