using TypeOEngine.Typedeaf.Core.Common;
using TypeOEngine.Typedeaf.TypeOBasic2d.Collision;

namespace TypeOBasic2dTest;

public class Collision2dTests
{
    [Fact]
    public void ShapePairs_OverlapAndSeparate_InEitherOrder()
    {
        var shapes = new[]
        {
            CollisionShape.Point(new Vec2(0, 0)),
            CollisionShape.Line(new Vec2(-1, 0), new Vec2(1, 0)),
            CollisionShape.Circle(new Vec2(0, 0), 1),
            CollisionShape.Triangle(new Vec2(-2, -1), new Vec2(2, -1), new Vec2(0, 2)),
            CollisionShape.Box(new Vec2(-1, -1), new Vec2(1, 1)),
            CollisionShape.Polygon(new[] { new Vec2(-2, -2), new Vec2(2, -2), new Vec2(2, 0), new Vec2(0, 0), new Vec2(0, 2), new Vec2(-2, 2) })
        };
        var distant = CollisionShape.Box(new Vec2(20, 20), new Vec2(30, 30));
        foreach (var first in shapes)
        {
            foreach (var second in shapes)
            {
                Assert.True(Collision2d.Intersects(first, second));
                Assert.True(Collision2d.Intersects(second, first));
            }
            Assert.False(Collision2d.Intersects(first, distant));
            Assert.False(Collision2d.Intersects(distant, first));
        }
    }

    [Fact]
    public void CircleIntersection_ReturnsCrossingsAndHandlesTangencyContainmentAndCoincidence()
    {
        var circle = CollisionShape.Circle(new Vec2(0, 0), 5);
        var crossing = Collision2d.FindIntersection(circle, CollisionShape.Circle(new Vec2(8, 0), 5));
        Assert.True(crossing.Intersects);
        Assert.Equal(2, crossing.Points.Count);
        Assert.Contains(crossing.Points, p => p.Distance(new Vec2(4, 3)) < 1e-8);
        Assert.Contains(crossing.Points, p => p.Distance(new Vec2(4, -3)) < 1e-8);
        Assert.Single(Collision2d.FindIntersection(circle, CollisionShape.Circle(new Vec2(10, 0), 5)).Points);
        var contained = Collision2d.FindIntersection(circle, CollisionShape.Circle(new Vec2(0, 0), 2));
        Assert.True(contained.Intersects);
        Assert.Empty(contained.Points);
        Assert.False(contained.CoincidentBoundaries);
        Assert.True(Collision2d.FindIntersection(circle, CollisionShape.Circle(new Vec2(0, 0), 5)).CoincidentBoundaries);
    }

    [Theory]
    [InlineData(5e-9, 1.0)]
    [InlineData(5e-9, 1.000000001)]
    [InlineData(1e-200, 1.0)]
    public void CirclesWithCloseDistinctCenters_ReturnActualCrossingsInBothOrders(double separation, double secondRadius)
    {
        var firstCenter = Vec2.Zero;
        var secondCenter = new Vec2(separation, 0);
        var a = CollisionShape.Circle(firstCenter, 1);
        var b = CollisionShape.Circle(secondCenter, secondRadius);
        var expectedX = separation * 0.5 + (1 - secondRadius) / separation * (0.5 + secondRadius * 0.5);

        foreach (var result in new[] { Collision2d.FindIntersection(a, b), Collision2d.FindIntersection(b, a) })
        {
            Assert.True(result.Intersects);
            Assert.False(result.CoincidentBoundaries);
            Assert.Equal(2, result.Points.Count);
            foreach (var point in result.Points)
            {
                Assert.InRange(Math.Abs(point.X - expectedX), 0, 1e-12);
                Assert.InRange(Math.Abs(point.Distance(firstCenter) - 1), 0, 1e-12);
                Assert.InRange(Math.Abs(point.Distance(secondCenter) - secondRadius), 0, 1e-12);
            }
            Assert.Contains(result.Points, point => point.Y > 0);
            Assert.Contains(result.Points, point => point.Y < 0);
        }
    }

    [Fact]
    public void ConcentricCirclesWithDistinctRadii_AreContainedNotCoincident()
    {
        var a = CollisionShape.Circle(Vec2.Zero, 1);
        var b = CollisionShape.Circle(Vec2.Zero, 1 - 5e-9);

        foreach (var result in new[] { Collision2d.FindIntersection(a, b), Collision2d.FindIntersection(b, a) })
        {
            Assert.True(result.Intersects);
            Assert.False(result.CoincidentBoundaries);
            Assert.Empty(result.Points);
        }
    }

    [Fact]
    public void CloseContainedCircles_DoNotReportBoundaryCrossings()
    {
        var a = CollisionShape.Circle(Vec2.Zero, 1);
        var b = CollisionShape.Circle(new Vec2(1e-9, 0), 1 - 5e-9);

        foreach (var result in new[] { Collision2d.FindIntersection(a, b), Collision2d.FindIntersection(b, a) })
        {
            Assert.True(result.Intersects);
            Assert.False(result.CoincidentBoundaries);
            Assert.Empty(result.Points);
        }
    }

    [Fact]
    public void InternallyTangentCircles_ReportOneBoundaryPointInBothOrders()
    {
        var a = CollisionShape.Circle(Vec2.Zero, 5);
        var b = CollisionShape.Circle(new Vec2(2, 0), 3);

        foreach (var result in new[] { Collision2d.FindIntersection(a, b), Collision2d.FindIntersection(b, a) })
        {
            Assert.True(result.Intersects);
            Assert.False(result.CoincidentBoundaries);
            Assert.Equal(new Vec2(5, 0), Assert.Single(result.Points));
        }
    }

    [Fact]
    public void CloseInternallyTangentCircles_ReportOneBoundaryPoint()
    {
        var radius = 1 - 5e-9;
        var a = CollisionShape.Circle(Vec2.Zero, 1);
        var b = CollisionShape.Circle(new Vec2(1 - radius, 0), radius);

        foreach (var result in new[] { Collision2d.FindIntersection(a, b), Collision2d.FindIntersection(b, a) })
        {
            Assert.False(result.CoincidentBoundaries);
            Assert.True(Assert.Single(result.Points).Distance(new Vec2(1, 0)) < 1e-12);
        }
    }

    [Theory]
    [InlineData(5e-9, true)]
    [InlineData(2e-8, false)]
    public void ExternallySeparatedCircles_RespectContactTolerance(double gap, bool intersects)
    {
        var a = CollisionShape.Circle(Vec2.Zero, 1);
        var b = CollisionShape.Circle(new Vec2(2 + gap, 0), 1);

        foreach (var result in new[] { Collision2d.FindIntersection(a, b), Collision2d.FindIntersection(b, a) })
        {
            Assert.Equal(intersects, result.Intersects);
            Assert.False(result.CoincidentBoundaries);
            if (intersects)
                Assert.True(Assert.Single(result.Points).Distance(new Vec2(1 + gap / 2, 0)) < 1e-12);
            else
                Assert.Empty(result.Points);
        }
    }

    [Fact]
    public void CollinearSegments_ReturnSharedSegmentOrSingleTouch()
    {
        var line = CollisionShape.Line(new Vec2(0, 0), new Vec2(5, 0));
        var overlap = Collision2d.FindIntersection(line, CollisionShape.Line(new Vec2(8, 0), new Vec2(2, 0)));
        Assert.True(overlap.Intersects);
        var segment = Assert.Single(overlap.Segments);
        Assert.Equal(new Vec2(2, 0), segment.Start);
        Assert.Equal(new Vec2(5, 0), segment.End);
        Assert.Single(Collision2d.FindIntersection(line, CollisionShape.Line(new Vec2(5, 0), new Vec2(8, 0))).Points);
        Assert.False(Collision2d.Intersects(line, CollisionShape.Line(new Vec2(6, 0), new Vec2(8, 0))));
    }

    [Theory]
    [InlineData(0.5)]
    [InlineData(0.0000005)]
    public void NearlyParallelLongSegments_DoNotMissCrossing(double offset)
    {
        var a = CollisionShape.Line(new Vec2(0, 0), new Vec2(1e9, 0));
        var b = CollisionShape.Line(new Vec2(0, -offset), new Vec2(1e9, offset));
        var result = Collision2d.FindIntersection(a, b);
        Assert.True(result.Intersects);
        Assert.InRange(Assert.Single(result.Points).X, 499999999.9, 500000000.1);
    }

    [Theory]
    [InlineData(0.000000005, true)]
    [InlineData(0.000000011, false)]
    public void NearlyParallelSegments_UseDistanceToleranceInBothOrders(double offset, bool intersects)
    {
        var a = CollisionShape.Line(new Vec2(0, 0), new Vec2(10, 0));
        var b = CollisionShape.Line(new Vec2(2, offset), new Vec2(8, offset * 1.1));

        var forward = Collision2d.FindIntersection(a, b);
        var reverse = Collision2d.FindIntersection(b, a);
        Assert.Equal(intersects, forward.Intersects);
        Assert.Equal(intersects, reverse.Intersects);
        Assert.Equal(intersects, Collision2d.Intersects(a, CollisionShape.Point(new Vec2(2, offset))));
        if (intersects)
        {
            var expected = new Vec2(2, offset / 2);
            Assert.True(Assert.Single(forward.Points).Distance(expected) < 1e-12);
            Assert.True(Assert.Single(reverse.Points).Distance(expected) < 1e-12);
        }
        else
        {
            Assert.Empty(forward.Points);
            Assert.Empty(reverse.Points);
        }
    }

    [Fact]
    public void SegmentEndpoints_UseEuclideanDistanceForTolerance()
    {
        var a = CollisionShape.Line(new Vec2(0, 0), new Vec2(1, 0));
        var b = CollisionShape.Line(new Vec2(1 + 9e-9, 9e-9), new Vec2(1 + 9e-9, 1));
        var point = CollisionShape.Point(new Vec2(1 + 9e-9, 9e-9));
        var circle = CollisionShape.Circle(new Vec2(1 + 9e-9, 9e-9), 0);

        Assert.False(Collision2d.Intersects(a, b));
        Assert.False(Collision2d.Intersects(b, a));
        Assert.False(Collision2d.Intersects(point, a));
        Assert.False(Collision2d.Intersects(a, circle));
        Assert.False(Collision2d.Intersects(circle, a));
    }

    [Fact]
    public void ShortNonzeroSegment_IsNotCollapsedToItsStart()
    {
        var line = CollisionShape.Line(Vec2.Zero, new Vec2(9e-9, 0));
        var point = CollisionShape.Point(new Vec2(18e-9, 0));
        var circle = CollisionShape.Circle(new Vec2(18e-9, 0), 0);
        var otherLine = CollisionShape.Line(new Vec2(18e-9, 0), new Vec2(18e-9, 1));

        Assert.True(Collision2d.Intersects(point, line));
        Assert.True(Collision2d.Intersects(line, circle));
        Assert.True(Collision2d.Intersects(line, otherLine));
        Assert.True(Collision2d.Intersects(otherLine, line));
    }

    [Fact]
    public void SegmentEndpointNearCircle_UsesEuclideanDistance()
    {
        var line = CollisionShape.Line(new Vec2(-1, 1 - 5e-9), new Vec2(-0.00014, 1 - 5e-9));
        var circle = CollisionShape.Circle(Vec2.Zero, 1);

        Assert.True(Collision2d.Intersects(line, circle));
        Assert.True(Collision2d.Intersects(circle, line));
        Assert.Single(Collision2d.FindIntersection(line, circle).Points);
    }

    [Fact]
    public void ConcavePolygon_UsesActualInteriorAndReportsCrossings()
    {
        var polygon = CollisionShape.Polygon(new[]
        {
            new Vec2(0, 0), new Vec2(4, 0), new Vec2(4, 1),
            new Vec2(1, 1), new Vec2(1, 4), new Vec2(0, 4)
        });
        Assert.False(Collision2d.Intersects(polygon, CollisionShape.Point(new Vec2(2, 2))));
        Assert.True(Collision2d.Intersects(polygon, CollisionShape.Point(new Vec2(0.5, 2))));
        var result = Collision2d.FindIntersection(polygon, CollisionShape.Line(new Vec2(-1, 2), new Vec2(3, 2)));
        Assert.Equal(2, result.Points.Count);
        Assert.Contains(new Vec2(0, 2), result.Points);
        Assert.Contains(new Vec2(1, 2), result.Points);
    }

    [Fact]
    public void CircleAndPolygon_ContainmentCrossingAndTangency()
    {
        var box = CollisionShape.Box(new Vec2(0, 0), new Vec2(10, 10));
        var contained = Collision2d.FindIntersection(box, CollisionShape.Circle(new Vec2(5, 5), 1));
        Assert.True(contained.Intersects);
        Assert.Empty(contained.Points);
        var crossing = Collision2d.FindIntersection(box, CollisionShape.Circle(new Vec2(0, 5), 2));
        Assert.Equal(2, crossing.Points.Count);
        var tangent = Collision2d.FindIntersection(box, CollisionShape.Circle(new Vec2(-2, 5), 2));
        Assert.Equal(new Vec2(0, 5), Assert.Single(tangent.Points));
    }

    [Fact]
    public void SmallCircle_DoesNotIntersectDistantLine()
    {
        var circle = CollisionShape.Circle(Vec2.Zero, 0.000001);
        var line = CollisionShape.Line(new Vec2(-1, 0.0001), new Vec2(1, 0.0001));
        Assert.False(Collision2d.Intersects(circle, line));
        Assert.False(Collision2d.Intersects(line, circle));
    }

    [Fact]
    public void Polygons_ReportSharedEdgesAndContainment()
    {
        var box = CollisionShape.Box(new Vec2(0, 0), new Vec2(4, 4));
        var adjacent = CollisionShape.Box(new Vec2(4, 1), new Vec2(6, 3));
        var result = Collision2d.FindIntersection(box, adjacent);
        Assert.True(result.Intersects);
        var edge = Assert.Single(result.Segments);
        Assert.True((edge.Start == new Vec2(4, 1) && edge.End == new Vec2(4, 3)) ||
                    (edge.Start == new Vec2(4, 3) && edge.End == new Vec2(4, 1)));
        var contained = Collision2d.FindIntersection(box, CollisionShape.Box(new Vec2(1, 1), new Vec2(2, 2)));
        Assert.True(contained.Intersects);
        Assert.Empty(contained.Points);
        Assert.Empty(contained.Segments);
    }

    [Fact]
    public void DegenerateLineAndCircle_ArePoints()
    {
        var line = CollisionShape.Line(new Vec2(1, 1), new Vec2(1, 1));
        var circle = CollisionShape.Circle(new Vec2(1, 1), 0);
        Assert.True(Collision2d.Intersects(line, circle));
        Assert.True(Collision2d.Intersects(circle, line));
        Assert.False(Collision2d.Intersects(circle, CollisionShape.Point(new Vec2(2, 1))));
    }

    [Fact]
    public void Polygon_RejectsInvalidInputsAndCopiesVertices()
    {
        Assert.Throws<ArgumentException>(() => CollisionShape.Triangle(new Vec2(0, 0), new Vec2(1, 0), new Vec2(2, 0)));
        Assert.Throws<ArgumentException>(() => CollisionShape.Polygon(new[] { new Vec2(0, 0), new Vec2(2, 0), new Vec2(1, 0), new Vec2(1, 1), new Vec2(0, 1) }));
        Assert.Throws<ArgumentException>(() => CollisionShape.Polygon(new[] { new Vec2(0, 0), new Vec2(3, 2), new Vec2(0, 3), new Vec2(2, 0) }));
        Assert.Throws<ArgumentOutOfRangeException>(() => CollisionShape.Circle(Vec2.Zero, -1));
        Assert.Throws<ArgumentException>(() => CollisionShape.Point(new Vec2(double.NaN, 0)));
        var vertices = new[] { new Vec2(0, 0), new Vec2(2, 0), new Vec2(0, 2) };
        var triangle = CollisionShape.Polygon(vertices);
        vertices[0] = new Vec2(100, 100);
        Assert.True(Collision2d.Intersects(triangle, CollisionShape.Point(new Vec2(0.5, 0.5))));
    }
}
