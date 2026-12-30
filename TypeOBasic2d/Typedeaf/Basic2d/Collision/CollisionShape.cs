using TypeOEngine.Typedeaf.Core.Common;

namespace TypeOEngine.Typedeaf.TypeOBasic2d.Collision;

/// <summary>A closed, two-dimensional collision shape in world coordinates.</summary>
public abstract class CollisionShape
{
    private protected CollisionShape() { }

    /// <summary>A shape with no area or boundary that never intersects another shape.</summary>
    public static CollisionShape Empty { get; } = new EmptyShape();

    internal sealed class EmptyShape : CollisionShape { }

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

    internal sealed class PixelMaskShape(
        int width,
        int height,
        double visibleWidth,
        double visibleHeight,
        byte[] opaquePixels,
        Vec2 origin,
        Vec2 xAxis,
        Vec2 yAxis,
        CollisionSegment[] boundary)
        : CollisionShape
    {
        internal int Width { get; } = width;
        internal int Height { get; } = height;
        internal double VisibleWidth { get; } = visibleWidth;
        internal double VisibleHeight { get; } = visibleHeight;
        internal byte[] OpaquePixels { get; } = opaquePixels;
        internal Vec2 Origin { get; } = origin;
        internal Vec2 XAxis { get; } = xAxis;
        internal Vec2 YAxis { get; } = yAxis;
        internal CollisionSegment[] Boundary { get; } = boundary;
    }
}
