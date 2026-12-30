using TypeOEngine.Typedeaf.Core.Common;
using TypeOEngine.Typedeaf.Core.Engine;
using TypeOEngine.Typedeaf.Core.Engine.Services;
using TypeOEngine.Typedeaf.TypeOBasic2d.Entities;
using TypeOEngine.Typedeaf.TypeOBasic2d.Entities.Drawables;
using static TypeOEngine.Typedeaf.TypeOBasic2d.Collision.CollisionShape;

namespace TypeOEngine.Typedeaf.TypeOBasic2d.Collision;

/// <summary>Creates 2D collision shapes and tests their overlap and boundary intersections.</summary>
/// <remarks>Inject this service after loading Basic2dModule. Invalid shape inputs produce an empty shape and log a warning.</remarks>
public class Collision2d : Service
{
    private const double Epsilon = 1e-8;

    /// <summary>Creates a point shape, or an empty shape if its coordinates are invalid.</summary>
    public CollisionShape Point(Vec2 position)
    {
        if (!ValidatePoint(position, nameof(position))) return CollisionShape.Empty;
        return new PointShape(position);
    }

    /// <summary>Creates a finite line segment. Equal endpoints represent a point.</summary>
    public CollisionShape Line(Vec2 start, Vec2 end)
    {
        if (!ValidatePoint(start, nameof(start)) || !ValidatePoint(end, nameof(end)))
            return CollisionShape.Empty;
        return new LineShape(start, end);
    }

    /// <summary>Creates a filled circle. A zero radius represents a point.</summary>
    public CollisionShape Circle(Vec2 center, double radius)
    {
        if (!ValidatePoint(center, nameof(center)) || !ValidateRadius(radius))
            return CollisionShape.Empty;
        return new CircleShape(center, radius);
    }

    /// <summary>Creates a filled triangle from three non-collinear vertices.</summary>
    public CollisionShape Triangle(Vec2 a, Vec2 b, Vec2 c) => Polygon(new[] { a, b, c });

    /// <summary>Creates an axis-aligned box from its opposite corners.</summary>
    public CollisionShape Box(Vec2 cornerA, Vec2 cornerB)
    {
        if (!ValidatePoint(cornerA, nameof(cornerA)) || !ValidatePoint(cornerB, nameof(cornerB)))
            return CollisionShape.Empty;
        var min = new Vec2(Math.Min(cornerA.X, cornerB.X), Math.Min(cornerA.Y, cornerB.Y));
        var max = new Vec2(Math.Max(cornerA.X, cornerB.X), Math.Max(cornerA.Y, cornerB.Y));
        return Polygon(new[] { min, new Vec2(max.X, min.Y), max, new Vec2(min.X, max.Y) });
    }

    /// <summary>Creates a filled simple polygon, including concave polygons.</summary>
    /// <remarks>Vertices are copied. Invalid shapes return an empty shape and log a warning.</remarks>
    public CollisionShape Polygon(IEnumerable<Vec2> vertices)
    {
        var points = vertices?.ToArray();
        if (!ValidatePolygon(points)) return CollisionShape.Empty;
        return new PolygonShape(points);
    }

    internal CollisionShape PixelMask(
        int width,
        int height,
        double visibleWidth,
        double visibleHeight,
        byte[] opaquePixels,
        Vec2 origin,
        Vec2 xAxis,
        Vec2 yAxis)
    {
        if (width <= 0 || height <= 0 || opaquePixels == null || opaquePixels.Length != (long)width * height ||
            !double.IsFinite(visibleWidth) || !double.IsFinite(visibleHeight) ||
            visibleWidth <= 0 || visibleWidth > width || visibleHeight <= 0 || visibleHeight > height)
        {
            ValidationFailure("Texture collision mask dimensions are invalid.");
            return CollisionShape.Empty;
        }
        if (!ValidatePoint(origin, "texture mask origin") ||
            !ValidatePoint(xAxis, "texture mask X axis") ||
            !ValidatePoint(yAxis, "texture mask Y axis"))
            return CollisionShape.Empty;

        if (!double.IsFinite(Cross(xAxis, yAxis)) || Cross(xAxis, yAxis) == 0)
            return CollisionShape.Empty;
        if (!opaquePixels.Any(pixel => pixel != 0))
            return CollisionShape.Empty;

        var boundary = new List<CollisionSegment>();
        var rowCount = (int)Math.Ceiling(visibleHeight);
        var columnCount = (int)Math.Ceiling(visibleWidth);
        for (var y = 0; y <= rowCount; y++)
        {
            var x = 0;
            while (x < columnCount)
            {
                var above = y > 0 && y - 1 < visibleHeight && IsOpaque(x, y - 1);
                var below = y < height && y < visibleHeight && IsOpaque(x, y);
                if (above == below)
                {
                    x++;
                    continue;
                }
                var start = x;
                do
                {
                    x++;
                    if (x >= columnCount) break;
                    above = y > 0 && y - 1 < visibleHeight && IsOpaque(x, y - 1);
                    below = y < height && y < visibleHeight && IsOpaque(x, y);
                } while (above != below);
                var boundaryY = y == rowCount ? visibleHeight : y;
                AddBoundary(new Vec2(start, boundaryY), new Vec2(Math.Min(x, visibleWidth), boundaryY));
            }
        }
        for (var x = 0; x <= columnCount; x++)
        {
            var y = 0;
            while (y < rowCount)
            {
                var left = x > 0 && x - 1 < visibleWidth && IsOpaque(x - 1, y);
                var right = x < width && x < visibleWidth && IsOpaque(x, y);
                if (left == right)
                {
                    y++;
                    continue;
                }
                var start = y;
                do
                {
                    y++;
                    if (y >= rowCount) break;
                    left = x > 0 && x - 1 < visibleWidth && IsOpaque(x - 1, y);
                    right = x < width && x < visibleWidth && IsOpaque(x, y);
                } while (left != right);
                var boundaryX = x == columnCount ? visibleWidth : x;
                AddBoundary(new Vec2(boundaryX, start), new Vec2(boundaryX, Math.Min(y, visibleHeight)));
            }
        }

        return new PixelMaskShape(width, height, visibleWidth, visibleHeight, opaquePixels, origin, xAxis, yAxis, boundary.ToArray());

        bool IsOpaque(int x, int y) => x >= 0 && x < width && y >= 0 && y < height && opaquePixels[y * width + x] != 0;

        void AddBoundary(Vec2 start, Vec2 end)
        {
            boundary.Add(new CollisionSegment(
                origin + xAxis * start.X + yAxis * start.Y,
                origin + xAxis * end.X + yAxis * end.Y));
        }
    }

    /// <summary>Tests whether two closed shapes overlap or touch.</summary>
    public bool Intersects(CollisionShape first, CollisionShape second) => FindIntersection(first, second).Intersects;

    /// <summary>Finds overlap and boundary intersections in world coordinates.</summary>
    /// <remarks>Null arguments log a warning and return a non-intersecting result.</remarks>
    public CollisionResult FindIntersection(CollisionShape first, CollisionShape second)
    {
        if (first == null || second == null)
        {
            ValidationFailure("Collision shapes must not be null.");
            return new ResultBuilder().Build();
        }
        var result = new ResultBuilder();
        Test(first, second, result);
        return result.Build();
    }

    /// <summary>Tests whether two drawables overlap or touch using their current world-space shapes.</summary>
    public bool Intersects(Drawable2d first, Drawable2d second) => FindIntersection(first, second).Intersects;

    /// <summary>Finds intersections between two drawables using their current world-space shapes.</summary>
    /// <remarks>Null arguments log a warning and return a non-intersecting result.</remarks>
    public CollisionResult FindIntersection(Drawable2d first, Drawable2d second)
    {
        if (first == null || second == null)
        {
            ValidationFailure("Collision drawables must not be null.");
            return new ResultBuilder().Build();
        }
        return FindIntersection(first.GetCollisionShape(), second.GetCollisionShape());
    }

    /// <summary>Tests whether a world-space point overlaps or touches a drawable.</summary>
    public bool Intersects(Drawable2d drawable, Vec2 point) => FindIntersection(drawable, point).Intersects;

    /// <summary>Tests whether a world-space point overlaps or touches a drawable.</summary>
    public bool Intersects(Vec2 point, Drawable2d drawable) => FindIntersection(drawable, point).Intersects;

    /// <summary>Finds the intersection between a drawable and a world-space point.</summary>
    /// <remarks>A null drawable or invalid point logs a warning and returns a non-intersecting result.</remarks>
    public CollisionResult FindIntersection(Drawable2d drawable, Vec2 point)
    {
        if (drawable == null)
        {
            ValidationFailure("Collision drawables must not be null.");
            return new ResultBuilder().Build();
        }
        return FindIntersection(drawable.GetCollisionShape(), Point(point));
    }

    /// <summary>Finds the intersection between a world-space point and a drawable.</summary>
    /// <remarks>A null drawable or invalid point logs a warning and returns a non-intersecting result.</remarks>
    public CollisionResult FindIntersection(Vec2 point, Drawable2d drawable) => FindIntersection(drawable, point);

    /// <summary>Tests whether two entities have intersecting direct 2D drawables.</summary>
    public bool Intersects(Entity2d first, Entity2d second) => FindIntersections(first, second).Count > 0;

    /// <summary>Finds every intersecting pair of direct 2D drawables owned by the two entities.</summary>
    /// <remarks>
    /// Each hit retains its drawable pair and individual collision result. If both arguments refer to the same entity,
    /// each distinct drawable pair is checked once and no drawable is checked against itself.
    /// </remarks>
    public IReadOnlyList<CollisionEntityIntersection> FindIntersections(Entity2d first, Entity2d second)
    {
        if (first == null || second == null)
        {
            ValidationFailure("Collision entities must not be null.");
            return Array.Empty<CollisionEntityIntersection>();
        }
        if (first.Drawables == null || second.Drawables == null)
        {
            ValidationFailure("Collision entities must be initialized before querying their drawables.");
            return Array.Empty<CollisionEntityIntersection>();
        }

        var firstDrawables = first.Drawables.Get<Drawable2d>().ToArray();
        var secondDrawables = ReferenceEquals(first, second)
            ? firstDrawables
            : second.Drawables.Get<Drawable2d>().ToArray();
        var intersections = new List<CollisionEntityIntersection>();
        for (var i = 0; i < firstDrawables.Length; i++)
        {
            var startIndex = ReferenceEquals(first, second) ? i + 1 : 0;
            for (var j = startIndex; j < secondDrawables.Length; j++)
            {
                var result = FindIntersection(firstDrawables[i], secondDrawables[j]);
                if (result.Intersects)
                    intersections.Add(new CollisionEntityIntersection(firstDrawables[i], secondDrawables[j], result));
            }
        }
        return intersections.AsReadOnly();
    }

    /// <summary>Tests whether a world-space point overlaps or touches any direct 2D drawable owned by the entity.</summary>
    public bool Intersects(Entity2d entity, Vec2 point) => FindIntersections(entity, point).Count > 0;

    /// <summary>Tests whether a world-space point overlaps or touches any direct 2D drawable owned by the entity.</summary>
    public bool Intersects(Vec2 point, Entity2d entity) => Intersects(entity, point);

    /// <summary>Finds every direct 2D drawable on the entity intersected by a world-space point.</summary>
    /// <remarks>Null or uninitialized entities and invalid points log a warning and return no hits.</remarks>
    public IReadOnlyList<CollisionEntityPointIntersection> FindIntersections(Entity2d entity, Vec2 point)
    {
        if (entity == null)
        {
            ValidationFailure("Collision entity must not be null.");
            return Array.Empty<CollisionEntityPointIntersection>();
        }
        if (entity.Drawables == null)
        {
            ValidationFailure("Collision entity must be initialized before querying its drawables.");
            return Array.Empty<CollisionEntityPointIntersection>();
        }

        var pointShape = Point(point);
        if (ReferenceEquals(pointShape, CollisionShape.Empty))
            return Array.Empty<CollisionEntityPointIntersection>();

        var intersections = new List<CollisionEntityPointIntersection>();
        foreach (var drawable in entity.Drawables.Get<Drawable2d>())
        {
            var result = FindIntersection(drawable.GetCollisionShape(), pointShape);
            if (result.Intersects)
                intersections.Add(new CollisionEntityPointIntersection(drawable, result));
        }
        return intersections.AsReadOnly();
    }

    /// <summary>Finds every direct 2D drawable on an entity intersected by a world-space point.</summary>
    /// <remarks>Null or uninitialized entities and invalid points log a warning and return no hits.</remarks>
    public IReadOnlyList<CollisionEntityPointIntersection> FindIntersections(Vec2 point, Entity2d entity) =>
        FindIntersections(entity, point);

    /// <inheritdoc/>
    protected override void Initialize() { }

    /// <inheritdoc/>
    protected override void Cleanup() { }

    private static void Test(CollisionShape first, CollisionShape second, ResultBuilder result)
    {
        if (first is EmptyShape || second is EmptyShape)
            return;
        if (first is PixelMaskShape firstMask)
        {
            PixelMaskAgainst(firstMask, second, result);
            return;
        }
        if (second is PixelMaskShape secondMask)
        {
            PixelMaskAgainst(secondMask, first, result);
            return;
        }
        if (first is PointShape point)
            PointAgainst(point.Position, second, result);
        else if (second is PointShape otherPoint)
            PointAgainst(otherPoint.Position, first, result);
        else if (first is LineShape line)
            LineAgainst(line.Start, line.End, second, result);
        else if (second is LineShape otherLine)
            LineAgainst(otherLine.Start, otherLine.End, first, result);
        else if (first is CircleShape circle && second is CircleShape otherCircle)
            CircleCircle(circle, otherCircle, result);
        else if (first is CircleShape circleA && second is PolygonShape polygonB)
            CirclePolygon(circleA, polygonB, result);
        else if (first is PolygonShape polygonA && second is CircleShape circleB)
            CirclePolygon(circleB, polygonA, result);
        else if (first is PolygonShape polygon && second is PolygonShape otherPolygon)
            PolygonPolygon(polygon, otherPolygon, result);
        else
            throw new NotSupportedException("Unsupported collision shape.");
    }

    private static void PixelMaskAgainst(PixelMaskShape mask, CollisionShape shape, ResultBuilder result)
    {
        if (shape is PointShape point)
        {
            if (Contains(mask, point.Position) || mask.Boundary.Any(edge => OnSegment(point.Position, edge.Start, edge.End)))
                result.AddPoint(point.Position);
            return;
        }

        if (shape is LineShape line)
        {
            foreach (var edge in mask.Boundary)
                SegmentSegment(line.Start, line.End, edge.Start, edge.End, result);
            if (Contains(mask, line.Start) || Contains(mask, line.End))
                result.Intersects = true;
            return;
        }

        if (shape is CircleShape circle)
        {
            foreach (var edge in mask.Boundary)
                SegmentCircle(edge.Start, edge.End, circle, result);
            if (Contains(mask, circle.Center) || HasInteriorSample(mask, point => (point - circle.Center).Length() <= circle.Radius + Epsilon))
                result.Intersects = true;
            return;
        }

        if (shape is PolygonShape polygon)
        {
            foreach (var edge in mask.Boundary)
                foreach (var polygonEdge in Edges(polygon.Vertices))
                    SegmentSegment(edge.Start, edge.End, polygonEdge.Start, polygonEdge.End, result);
            if (polygon.Vertices.Any(point => Contains(mask, point)) ||
                HasInteriorSample(mask, point => Contains(polygon.Vertices, point)))
                result.Intersects = true;
            return;
        }

        if (shape is PixelMaskShape otherMask)
        {
            foreach (var edge in mask.Boundary)
                foreach (var otherEdge in otherMask.Boundary)
                    SegmentSegment(edge.Start, edge.End, otherEdge.Start, otherEdge.End, result);
            if (HasInteriorSample(mask, point => Contains(otherMask, point)) ||
                HasInteriorSample(otherMask, point => Contains(mask, point)))
                result.Intersects = true;
            return;
        }

        throw new NotSupportedException("Unsupported collision shape.");
    }

    private static bool Contains(PixelMaskShape mask, Vec2 point)
    {
        var delta = point - mask.Origin;
        var determinant = Cross(mask.XAxis, mask.YAxis);
        var x = Cross(delta, mask.YAxis) / determinant;
        var y = Cross(mask.XAxis, delta) / determinant;
        var epsilonX = Epsilon * mask.YAxis.Length() / Math.Abs(determinant);
        var epsilonY = Epsilon * mask.XAxis.Length() / Math.Abs(determinant);
        if (x < -epsilonX || y < -epsilonY || x > mask.VisibleWidth + epsilonX || y > mask.VisibleHeight + epsilonY)
            return false;

        var xFloor = (int)Math.Floor(x);
        var yFloor = (int)Math.Floor(y);
        var xCandidates = Math.Abs(x - Math.Round(x)) <= epsilonX ? new[] { xFloor - 1, xFloor } : new[] { xFloor };
        var yCandidates = Math.Abs(y - Math.Round(y)) <= epsilonY ? new[] { yFloor - 1, yFloor } : new[] { yFloor };
        foreach (var pixelY in yCandidates)
            foreach (var pixelX in xCandidates)
                if (pixelX >= 0 && pixelX < mask.Width && pixelY >= 0 && pixelY < mask.Height &&
                    pixelX < mask.VisibleWidth && pixelY < mask.VisibleHeight &&
                    mask.OpaquePixels[pixelY * mask.Width + pixelX] != 0)
                    return true;
        return false;
    }

    private static bool HasInteriorSample(PixelMaskShape mask, Func<Vec2, bool> predicate)
    {
        for (var y = 0; y < mask.Height && y < mask.VisibleHeight; y++)
        {
            var sampleY = y + Math.Min(0.5, (mask.VisibleHeight - y) / 2);
            for (var x = 0; x < mask.Width && x < mask.VisibleWidth; x++)
            {
                if (mask.OpaquePixels[y * mask.Width + x] == 0) continue;
                var sampleX = x + Math.Min(0.5, (mask.VisibleWidth - x) / 2);
                var point = mask.Origin + mask.XAxis * sampleX + mask.YAxis * sampleY;
                if (predicate(point)) return true;
            }
        }
        return false;
    }

    private static void PointAgainst(Vec2 point, CollisionShape shape, ResultBuilder result)
    {
        switch (shape)
        {
            case PointShape other:
                if (Near(point, other.Position)) result.AddPoint(point);
                break;
            case LineShape line:
                if (OnSegment(point, line.Start, line.End)) result.AddPoint(point);
                break;
            case CircleShape circle:
                var distance = (point - circle.Center).Length();
                if (distance <= circle.Radius + Epsilon) result.Intersects = true;
                if (Math.Abs(distance - circle.Radius) <= Epsilon) result.AddPoint(point);
                break;
            case PolygonShape polygon:
                if (Contains(polygon.Vertices, point)) result.Intersects = true;
                if (Edges(polygon.Vertices).Any(edge => OnSegment(point, edge.Start, edge.End))) result.AddPoint(point);
                break;
            default:
                throw new NotSupportedException("Unsupported collision shape.");
        }
    }

    private static void LineAgainst(Vec2 start, Vec2 end, CollisionShape shape, ResultBuilder result)
    {
        if (start == end)
        {
            PointAgainst(start, shape, result);
            return;
        }

        switch (shape)
        {
            case LineShape line:
                SegmentSegment(start, end, line.Start, line.End, result);
                break;
            case CircleShape circle:
                SegmentCircle(start, end, circle, result);
                if ((start - circle.Center).Length() <= circle.Radius + Epsilon ||
                    (end - circle.Center).Length() <= circle.Radius + Epsilon)
                    result.Intersects = true;
                break;
            case PolygonShape polygon:
                foreach (var edge in Edges(polygon.Vertices))
                    SegmentSegment(start, end, edge.Start, edge.End, result);
                if (Contains(polygon.Vertices, start) || Contains(polygon.Vertices, end))
                    result.Intersects = true;
                break;
            default:
                throw new NotSupportedException("Unsupported collision shape.");
        }
    }

    private static void CircleCircle(CircleShape a, CircleShape b, ResultBuilder result)
    {
        if (a.Radius == 0) { PointAgainst(a.Center, b, result); return; }
        if (b.Radius == 0) { PointAgainst(b.Center, a, result); return; }
        var delta = b.Center - a.Center;
        var scale = Math.Max(Math.Abs(delta.X), Math.Abs(delta.Y));
        var distance = scale == 0 ? 0 : scale * (delta / scale).Length();
        var radiiSum = a.Radius + b.Radius;
        if (distance > radiiSum + Epsilon) return;
        result.Intersects = true;
        if (distance == 0)
        {
            result.CoincidentBoundaries = a.Radius == b.Radius;
            return;
        }
        var direction = delta / distance;
        if (distance > radiiSum)
        {
            var pointA = a.Center + direction * a.Radius;
            var pointB = b.Center - direction * b.Radius;
            result.AddPoint(pointA * 0.5 + pointB * 0.5);
            return;
        }
        if (distance < Math.Abs(a.Radius - b.Radius)) return;
        var along = distance * 0.5 +
            (a.Radius - b.Radius) / distance * (a.Radius * 0.5 + b.Radius * 0.5);
        var heightSquared = (a.Radius - along) * (a.Radius + along);
        var basePoint = a.Center + direction * along;
        var height = Math.Sqrt(Math.Max(0, heightSquared));
        var perpendicular = new Vec2(-direction.Y, direction.X) * height;
        result.AddPoint(basePoint + perpendicular);
        result.AddPoint(basePoint - perpendicular);
    }

    private static void CirclePolygon(CircleShape circle, PolygonShape polygon, ResultBuilder result)
    {
        if (circle.Radius == 0) { PointAgainst(circle.Center, polygon, result); return; }
        foreach (var edge in Edges(polygon.Vertices))
            SegmentCircle(edge.Start, edge.End, circle, result);
        if (Contains(polygon.Vertices, circle.Center) ||
            polygon.Vertices.Any(point => (point - circle.Center).Length() <= circle.Radius + Epsilon))
            result.Intersects = true;
    }

    private static void PolygonPolygon(PolygonShape a, PolygonShape b, ResultBuilder result)
    {
        foreach (var edgeA in Edges(a.Vertices))
            foreach (var edgeB in Edges(b.Vertices))
                SegmentSegment(edgeA.Start, edgeA.End, edgeB.Start, edgeB.End, result);
        if (Contains(a.Vertices, b.Vertices[0]) || Contains(b.Vertices, a.Vertices[0]))
            result.Intersects = true;
    }

    private static void SegmentCircle(Vec2 start, Vec2 end, CircleShape circle, ResultBuilder result)
    {
        var direction = end - start;
        var length = direction.Length();
        if (length == 0)
        {
            PointAgainst(start, circle, result);
            return;
        }
        var unit = direction / length;
        var offset = start - circle.Center;
        var projection = -(offset.X * unit.X + offset.Y * unit.Y);
        var closest = offset + unit * projection;
        var distance = closest.Length();
        if (distance > circle.Radius + Epsilon) return;
        var heightSquared = circle.Radius * circle.Radius - distance * distance;
        var height = Math.Sqrt(Math.Max(0, heightSquared));
        AddAt(projection - height);
        AddAt(projection + height);

        var nearest = ClosestPoint(circle.Center, start, end);
        var nearestDistance = (nearest - circle.Center).Length();
        if (nearestDistance > circle.Radius && nearestDistance <= circle.Radius + Epsilon)
            result.AddPoint(nearest);

        void AddAt(double distance)
        {
            if (distance >= 0 && distance <= length)
                result.AddPoint(start + unit * distance);
            else if (distance >= -Epsilon && distance <= length + Epsilon)
            {
                var endpoint = distance < 0 ? start : end;
                if (Math.Abs((endpoint - circle.Center).Length() - circle.Radius) <= Epsilon)
                    result.AddPoint(endpoint);
            }
        }
    }

    private static void SegmentSegment(Vec2 a, Vec2 b, Vec2 c, Vec2 d, ResultBuilder result)
    {
        var ab = b - a;
        var cd = d - c;
        var abLength = ab.Length();
        var cdLength = cd.Length();
        if (abLength == 0) { if (OnSegment(a, c, d)) result.AddPoint(a); return; }
        if (cdLength == 0) { if (OnSegment(c, a, b)) result.AddPoint(c); return; }
        var denominator = Cross(ab, cd);
        var offset = c - a;
        if (denominator == 0)
        {
            if (Math.Abs(Cross(offset, ab)) > Epsilon * abLength ||
                Math.Abs(Cross(d - a, ab)) > Epsilon * abLength) return;
            var unit = ab / abLength;
            var from = Math.Max(0, Math.Min(Dot(c - a, unit), Dot(d - a, unit)));
            var to = Math.Min(abLength, Math.Max(Dot(c - a, unit), Dot(d - a, unit)));
            if (from <= to)
            {
                if (to - from <= Epsilon) result.AddPoint(a + unit * ((from + to) / 2));
                else result.AddSegment(a + unit * from, a + unit * to);
                return;
            }
        }
        else
        {
            var t = Cross(offset, cd) / denominator;
            var u = Cross(offset, ab) / denominator;
            if (t >= 0 && t <= 1 && u >= 0 && u <= 1)
            {
                result.AddPoint(a + ab * t);
                return;
            }
        }

        var closestA = a;
        var closestB = ClosestPoint(a, c, d);
        var bestDistance = (closestA - closestB).LengthSquared();
        Consider(b, ClosestPoint(b, c, d));
        Consider(ClosestPoint(c, a, b), c);
        Consider(ClosestPoint(d, a, b), d);
        if (bestDistance <= Epsilon * Epsilon)
            result.AddPoint((closestA + closestB) * 0.5);

        void Consider(Vec2 pointA, Vec2 pointB)
        {
            var distance = (pointA - pointB).LengthSquared();
            if (distance < bestDistance)
            {
                closestA = pointA;
                closestB = pointB;
                bestDistance = distance;
            }
        }
    }

    private static bool Contains(Vec2[] vertices, Vec2 point)
    {
        var inside = false;
        foreach (var (start, end) in Edges(vertices))
        {
            if (OnSegment(point, start, end)) return true;
            if ((start.Y > point.Y) != (end.Y > point.Y) &&
                point.X < (end.X - start.X) * (point.Y - start.Y) / (end.Y - start.Y) + start.X)
                inside = !inside;
        }
        return inside;
    }

    private static bool OnSegment(Vec2 point, Vec2 start, Vec2 end)
    {
        return Near(point, ClosestPoint(point, start, end));
    }

    private static Vec2 ClosestPoint(Vec2 point, Vec2 start, Vec2 end)
    {
        var direction = end - start;
        var lengthSquared = direction.LengthSquared();
        if (lengthSquared == 0) return start;
        var position = Math.Clamp(Dot(point - start, direction) / lengthSquared, 0, 1);
        return start + direction * position;
    }

    private static IEnumerable<CollisionSegment> Edges(Vec2[] vertices)
    {
        for (var i = 0; i < vertices.Length; i++)
            yield return new CollisionSegment(vertices[i], vertices[(i + 1) % vertices.Length]);
    }

    private static double Dot(Vec2 a, Vec2 b) => a.X * b.X + a.Y * b.Y;
    private static double Cross(Vec2 a, Vec2 b) => a.X * b.Y - a.Y * b.X;
    private static bool Near(Vec2 a, Vec2 b) => (a - b).Length() <= Epsilon;

    private bool ValidatePoint(Vec2 point, string name)
    {
        if (!double.IsFinite(point.X) || !double.IsFinite(point.Y))
            return ValidationFailure($"{name} coordinates must be finite.");
        return true;
    }

    private bool ValidateRadius(double radius)
    {
        if (!double.IsFinite(radius) || radius < 0)
            return ValidationFailure("A circle radius must be finite and nonnegative.");
        return true;
    }

    private bool ValidatePolygon(Vec2[] vertices)
    {
        if (vertices == null || vertices.Length < 3)
            return ValidationFailure("A polygon requires at least three vertices.");
        for (var i = 0; i < vertices.Length; i++)
            if (!ValidatePoint(vertices[i], $"Polygon vertex {i}")) return false;
        for (var i = 0; i < vertices.Length; i++)
            for (var j = i + 1; j < vertices.Length; j++)
                if (Near(vertices[i], vertices[j]))
                    return ValidationFailure("Polygon vertices must be distinct.");

        var area = 0.0;
        for (var i = 1; i < vertices.Length - 1; i++)
            area += Cross(vertices[i] - vertices[0], vertices[i + 1] - vertices[0]);
        if (Math.Abs(area) <= Epsilon * Epsilon)
            return ValidationFailure("A polygon must have nonzero area.");
        for (var i = 0; i < vertices.Length; i++)
        {
            var nextI = (i + 1) % vertices.Length;
            var nextNextI = (i + 2) % vertices.Length;
            var incoming = vertices[nextI] - vertices[i];
            var outgoing = vertices[nextNextI] - vertices[nextI];
            if (Math.Abs(Cross(incoming, outgoing)) <= Epsilon * incoming.Length() &&
                Dot(incoming, outgoing) < 0)
                return ValidationFailure("Adjacent polygon edges must not overlap.");
            for (var j = i + 1; j < vertices.Length; j++)
            {
                var nextJ = (j + 1) % vertices.Length;
                if (i == j || nextI == j || nextJ == i) continue;
                var intersection = new ResultBuilder();
                SegmentSegment(vertices[i], vertices[nextI], vertices[j], vertices[nextJ], intersection);
                if (intersection.Intersects)
                    return ValidationFailure("A polygon must not intersect itself.");
            }
        }
        return true;
    }

    private bool ValidationFailure(string message)
    {
        Context.Logger.Log(LogLevel.Warning, message);
        return false;
    }

    private sealed class ResultBuilder
    {
        private readonly List<Vec2> Points = new();
        private readonly List<CollisionSegment> Segments = new();
        internal bool Intersects { get; set; }
        internal bool CoincidentBoundaries { get; set; }

        internal void AddPoint(Vec2 point)
        {
            Intersects = true;
            if (!Points.Any(existing => Near(existing, point))) Points.Add(point);
        }

        internal void AddSegment(Vec2 start, Vec2 end)
        {
            Intersects = true;
            if (!Segments.Any(segment => (Near(segment.Start, start) && Near(segment.End, end)) ||
                                         (Near(segment.Start, end) && Near(segment.End, start))))
                Segments.Add(new CollisionSegment(start, end));
        }

        internal CollisionResult Build() => new(Intersects, Points, Segments, CoincidentBoundaries);
    }
}
