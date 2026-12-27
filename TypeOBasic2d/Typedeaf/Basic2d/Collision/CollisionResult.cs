using TypeOEngine.Typedeaf.Core.Common;

namespace TypeOEngine.Typedeaf.TypeOBasic2d.Collision;

/// <summary>A portion of two boundaries that overlaps along a finite line segment.</summary>
public readonly record struct CollisionSegment(Vec2 Start, Vec2 End);

/// <summary>The overlap and boundary intersections of two shapes.</summary>
public sealed class CollisionResult
{
    internal CollisionResult(bool intersects, IEnumerable<Vec2> points, IEnumerable<CollisionSegment> segments, bool coincidentBoundaries)
    {
        Intersects = intersects;
        Points = Array.AsReadOnly(points.ToArray());
        Segments = Array.AsReadOnly(segments.ToArray());
        CoincidentBoundaries = coincidentBoundaries;
    }

    /// <summary>Whether the closed shapes overlap, including touching and containment.</summary>
    public bool Intersects { get; }
    /// <summary>Boundary crossings or representative near-contact points in world coordinates; containment may have none.</summary>
    public IReadOnlyList<Vec2> Points { get; }
    /// <summary>Shared or approximately coincident boundary segments in world coordinates.</summary>
    public IReadOnlyList<CollisionSegment> Segments { get; }
    /// <summary>Whether both nonzero circles have exactly the same center and radius.</summary>
    public bool CoincidentBoundaries { get; }
}
