using TypeOEngine.Typedeaf.Core.Common;

namespace TypeOEngine.Typedeaf.TypeOBasic2d.Collision;

/// <summary>A closed, two-dimensional collision shape in world coordinates.</summary>
public abstract class CollisionShape
{
    private protected CollisionShape() { }

    /// <summary>Creates a point shape.</summary>
    public static CollisionShape Point(Vec2 position)
    {
        Collision2d.ValidatePoint(position, nameof(position));
        return new PointShape(position);
    }

    /// <summary>Creates a finite line segment. Equal endpoints represent a point.</summary>
    public static CollisionShape Line(Vec2 start, Vec2 end)
    {
        Collision2d.ValidatePoint(start, nameof(start));
        Collision2d.ValidatePoint(end, nameof(end));
        return new LineShape(start, end);
    }

    /// <summary>Creates a filled circle. A zero radius represents a point.</summary>
    public static CollisionShape Circle(Vec2 center, double radius)
    {
        Collision2d.ValidatePoint(center, nameof(center));
        if (!double.IsFinite(radius) || radius < 0)
            throw new ArgumentOutOfRangeException(nameof(radius));
        return new CircleShape(center, radius);
    }

    /// <summary>Creates a filled triangle from three non-collinear vertices.</summary>
    public static CollisionShape Triangle(Vec2 a, Vec2 b, Vec2 c) => Polygon(new[] { a, b, c });

    /// <summary>Creates an axis-aligned box from its opposite corners.</summary>
    public static CollisionShape Box(Vec2 cornerA, Vec2 cornerB)
    {
        Collision2d.ValidatePoint(cornerA, nameof(cornerA));
        Collision2d.ValidatePoint(cornerB, nameof(cornerB));
        var min = new Vec2(Math.Min(cornerA.X, cornerB.X), Math.Min(cornerA.Y, cornerB.Y));
        var max = new Vec2(Math.Max(cornerA.X, cornerB.X), Math.Max(cornerA.Y, cornerB.Y));
        return Polygon(new[] { min, new Vec2(max.X, min.Y), max, new Vec2(min.X, max.Y) });
    }

    /// <summary>Creates a filled simple polygon, including concave polygons.</summary>
    /// <remarks>Vertices are copied. Repeated vertices, crossing edges and zero-area polygons are rejected.</remarks>
    public static CollisionShape Polygon(IEnumerable<Vec2> vertices)
    {
        ArgumentNullException.ThrowIfNull(vertices);
        var points = vertices.ToArray();
        Collision2d.ValidatePolygon(points);
        return new PolygonShape(points);
    }

    internal sealed class PointShape(Vec2 position) : CollisionShape
    {
        internal Vec2 Position { get; } = position;
    }

    internal sealed class LineShape(Vec2 start, Vec2 end) : CollisionShape
    {
        internal Vec2 Start { get; } = start;
        internal Vec2 End { get; } = end;
    }

    internal sealed class CircleShape(Vec2 center, double radius) : CollisionShape
    {
        internal Vec2 Center { get; } = center;
        internal double Radius { get; } = radius;
    }

    internal sealed class PolygonShape(Vec2[] vertices) : CollisionShape
    {
        internal Vec2[] Vertices { get; } = vertices;
    }
}
