using System.Collections.Concurrent;
using TypeOEngine.Typedeaf.Core;
using TypeOEngine.Typedeaf.Core.Common;
using TypeOEngine.Typedeaf.Core.Attributes;
using TypeOEngine.Typedeaf.Core.Entities;
using TypeOEngine.Typedeaf.Core.Engine;
using TypeOEngine.Typedeaf.Core.Engine.Contents;
using TypeOEngine.Typedeaf.Core.Engine.Graphics.Interfaces;
using TypeOEngine.Typedeaf.Core.Engine.Interfaces;
using TypeOBasic2d.Typedeaf.Basic2d.Entities.Drawables.Primitives;
using TypeOEngine.Typedeaf.Basic2d;
using TypeOEngine.Typedeaf.TypeOBasic2d.Collision;
using TypeOEngine.Typedeaf.TypeOBasic2d.Entities;
using TypeOEngine.Typedeaf.TypeOBasic2d.Entities.Drawables;

namespace TypeOBasic2dTest;

public class CollisionTestEnvironment : IDisposable
{
    public sealed class CollisionTestGame : Game
    {
        protected override void Initialize() => base.Initialize();
        protected override void Cleanup() => base.Cleanup();
        public override void Update(double dt) { }
        public override void Draw() { }
    }

    public sealed class CapturingLogger : Logger
    {
        public ConcurrentQueue<(LogLevel Level, string Message)> Messages { get; } = new();
        public override void Log(LogLevel level, string log) => Messages.Enqueue((level, log));
        public override void SetOption(ILoggerOption option) { }
        protected override void Initialize() { }
        protected override void Cleanup() { }
    }

    public TypeO Runtime { get; }
    public Collision2d Collision { get; }
    public CapturingLogger Logger => (CapturingLogger)Runtime.Context.Logger;

    public CollisionTestEnvironment()
    {
        Runtime = Assert.IsType<TypeO>(TypeO.Create<CollisionTestGame>("collision-test")
            .LoadModule<Basic2dModule>()
            .SetLogger<CapturingLogger>(new DefaultLoggerOption()));
        Runtime.Context.Game.RunSynchronously = false;
        Runtime.Start();
        Collision = Runtime.Context.GetService<Collision2d>();
        Assert.NotNull(Collision);
    }

    public T Initialize<T>(T drawable) where T : Drawable2d
    {
        Runtime.Context.InitializeObject(drawable);
        return drawable;
    }

    public T InitializeEntity<T>(T entity) where T : Entity2d
    {
        Runtime.Context.InitializeObject(entity);
        return entity;
    }

    public void Dispose()
    {
        Runtime.Context.Exit();
        Runtime.Context.Cleanup();
    }
}

public class Collision2dTests : IClassFixture<CollisionTestEnvironment>
{
    private readonly CollisionTestEnvironment Environment;
    private Collision2d Collision => Environment.Collision;

    public Collision2dTests(CollisionTestEnvironment environment) => Environment = environment;

    private sealed class CollisionConsumer : TypeOObject
    {
        [TypeOInject]
        public Collision2d Collision { get; private set; }
        protected override void Initialize() { }
        protected override void Cleanup() { }
    }

    private class DrawableWithoutCollision : Drawable2d
    {
        public override void Draw(ICanvas canvas) { }
        protected override void Initialize() { }
        protected override void Cleanup() { }
    }

    private sealed class DrawableWithCollision : DrawableWithoutCollision
    {
        [TypeOInject]
        private Collision2d Collision { get; set; }
        public override CollisionShape GetCollisionShape() => Collision.Circle(Vec2.Zero, 1);
    }

    private sealed class AlphaTexture : Texture
    {
        private readonly byte[,] Alpha;

        public AlphaTexture(byte[,] alpha)
        {
            Alpha = alpha;
            Size = new Vec2i(alpha.GetLength(1), alpha.GetLength(0));
        }

        protected override void Create(Vec2i size, byte[] data) { }
        protected override void Load(string path) { }
        protected override void Cleanup() { }
        public override void Save(string path) { }
        public override Color PixelAt(int x, int y) => new((int)Alpha[y, x], 255, 255, 255);
        public override void FlipVertical() { }
        public override void FlipHorizontal() { }
    }

    [Fact]
    public void CollisionService_IsRegisteredAndInjectedIntoTypeOObjects()
    {
        var consumer = new CollisionConsumer();
        Environment.Runtime.Context.InitializeObject(consumer);

        Assert.Same(Collision, consumer.Collision);
        Assert.Same(Environment.Runtime.Context, Collision.OwningContext);
        Assert.True(Collision.Initialized);
        Assert.True(consumer.Collision.Intersects(consumer.Collision.Point(Vec2.Zero), consumer.Collision.Circle(Vec2.Zero, 1)));
    }

    [Fact]
    public void EmptyShape_DoesNotIntersectAnyShapeInEitherOrder()
    {
        var shapes = new[]
        {
            CollisionShape.Empty,
            Collision.Point(Vec2.Zero),
            Collision.Line(new Vec2(-1, 0), new Vec2(1, 0)),
            Collision.Circle(Vec2.Zero, 1),
            Collision.Triangle(new Vec2(-1, -1), new Vec2(1, -1), new Vec2(0, 1)),
            Collision.Box(new Vec2(-1, -1), new Vec2(1, 1)),
            Collision.Polygon(new[] { new Vec2(-1, -1), new Vec2(1, -1), new Vec2(0, 1) })
        };
        foreach (var shape in shapes)
        {
            foreach (var result in new[]
            {
                Collision.FindIntersection(CollisionShape.Empty, shape),
                Collision.FindIntersection(shape, CollisionShape.Empty)
            })
            {
                Assert.False(result.Intersects);
                Assert.Empty(result.Points);
                Assert.Empty(result.Segments);
                Assert.False(result.CoincidentBoundaries);
            }
        }
    }

    [Fact]
    public void DrawableCollisionShape_DefaultIsEmptyAndCanBeOverridden()
    {
        Drawable2d defaultDrawable = Environment.Initialize(new DrawableWithoutCollision());
        Drawable2d customDrawable = Environment.Initialize(new DrawableWithCollision());
        var point = Collision.Point(Vec2.Zero);

        Assert.False(Collision.Intersects(defaultDrawable.GetCollisionShape(), point));
        Assert.True(Collision.Intersects(customDrawable.GetCollisionShape(), point));
    }

    [Fact]
    public void TextureCollision_UsesAlphaPixelsAndReturnsOnlyVisibleBoundaryCrossings()
    {
        var drawable = Environment.Initialize(new DrawableTexture
        {
            Texture = new AlphaTexture(new byte[,] { { 255, 0, 255 } })
        });
        var shape = drawable.GetCollisionShape();

        Assert.True(Collision.Intersects(shape, Collision.Point(new Vec2(0.5, 0.5))));
        Assert.False(Collision.Intersects(shape, Collision.Point(new Vec2(1.5, 0.5))));
        Assert.True(Collision.Intersects(shape, Collision.Point(new Vec2(2.5, 0.5))));

        var crossings = Collision.FindIntersection(shape, Collision.Line(new Vec2(-1, 0.5), new Vec2(4, 0.5)));
        Assert.True(crossings.Intersects);
        Assert.Equal(4, crossings.Points.Count);
        Assert.Contains(crossings.Points, point => point == new Vec2(0, 0.5));
        Assert.Contains(crossings.Points, point => point == new Vec2(1, 0.5));
        Assert.Contains(crossings.Points, point => point == new Vec2(2, 0.5));
        Assert.Contains(crossings.Points, point => point == new Vec2(3, 0.5));
    }

    [Fact]
    public void TextureCollision_UsesCurrentTileFlipClipAndTransform()
    {
        var drawable = Environment.Initialize(new DrawableTexture
        {
            Texture = new AlphaTexture(new byte[,] { { 0, 0, 0, 255 }, { 0, 0, 0, 0 } }),
            TileWidth = 2,
            TileHeight = 2,
            CurrentFrame = 1
        });
        var shape = drawable.GetCollisionShape();
        Assert.True(Collision.Intersects(shape, Collision.Point(new Vec2(1.5, 0.5))));
        Assert.False(Collision.Intersects(shape, Collision.Point(new Vec2(0.5, 0.5))));

        drawable.Flipped = Flipped.Horizontal;
        shape = drawable.GetCollisionShape();
        Assert.True(Collision.Intersects(shape, Collision.Point(new Vec2(0.5, 0.5))));
        Assert.False(Collision.Intersects(shape, Collision.Point(new Vec2(1.5, 0.5))));

        drawable.Flipped = Flipped.None;
        drawable.Size = new Vec2(1.5, 2);
        shape = drawable.GetCollisionShape();
        Assert.True(Collision.Intersects(shape, Collision.Point(new Vec2(1.25, 0.5))));
        Assert.False(Collision.Intersects(shape, Collision.Point(new Vec2(1.75, 0.5))));

        drawable.SizeMode = SizeMode.Stretch;
        drawable.Size = new Vec2(6, 4);
        shape = drawable.GetCollisionShape();
        Assert.True(Collision.Intersects(shape, Collision.Point(new Vec2(4.5, 1))));
        Assert.False(Collision.Intersects(shape, Collision.Point(new Vec2(1.5, 1))));

        drawable.SizeMode = SizeMode.Clip;
        drawable.Size = Vec2.Zero;
        drawable.Position = new Vec2(10, 20);
        drawable.Scale = new Vec2(2, 1);
        drawable.Rotation = 90;
        var transformedPixel = drawable.LocalToWorld(new Vec2(1.5, 0.5));
        Assert.True(Collision.Intersects(drawable.GetCollisionShape(), Collision.Point(transformedPixel)));

        drawable.TileWidth = 8;
        drawable.TileHeight = 8;
        Assert.Same(CollisionShape.Empty, drawable.GetCollisionShape());
    }

    [Fact]
    public void TextureCollision_IntersectsCirclesPolygonsAndOtherMasksWithoutPixelSeams()
    {
        var drawable = Environment.Initialize(new DrawableTexture
        {
            Texture = new AlphaTexture(new byte[,] { { 255, 255 }, { 0, 0 } })
        });
        var shape = drawable.GetCollisionShape();

        Assert.True(Collision.Intersects(shape, Collision.Circle(new Vec2(0.5, 0.5), 0.2)));
        Assert.False(Collision.Intersects(shape, Collision.Circle(new Vec2(1.5, 1.5), 0.2)));
        Assert.True(Collision.Intersects(shape, Collision.Polygon(new[]
        {
            new Vec2(0.2, 0.2), new Vec2(0.8, 0.2), new Vec2(0.5, 0.8)
        })));
        Assert.False(Collision.Intersects(shape, Collision.Polygon(new[]
        {
            new Vec2(0.2, 1.2), new Vec2(0.8, 1.2), new Vec2(0.5, 1.8)
        })));

        var overlapping = Environment.Initialize(new DrawableTexture
        {
            Texture = new AlphaTexture(new byte[,] { { 255 } }),
            Position = new Vec2(0.5, 0.5)
        });
        Assert.True(Collision.Intersects(shape, overlapping.GetCollisionShape()));

        var seamCrossing = Collision.FindIntersection(shape, Collision.Line(new Vec2(1, -1), new Vec2(1, 2)));
        Assert.True(seamCrossing.Intersects);
        Assert.Equal(2, seamCrossing.Points.Count);
        Assert.DoesNotContain(seamCrossing.Points, point => point == new Vec2(1, 0.5));
    }

    [Fact]
    public void RectangleCollision_UsesWorldTransformAndReturnsSnapshot()
    {
        var drawable = Environment.Initialize(new DrawableRectangle
        {
            Position = new Vec2(10, 20),
            Size = new Vec2(4, 2),
            Origin = new Vec2(0.5, 0.5),
            Scale = new Vec2(-1, 1),
            Rotation = 90,
            Filled = false
        });
        var shape = drawable.GetCollisionShape();
        var inside = Collision.Point(new Vec2(10, 21.5));
        var outside = Collision.Point(new Vec2(11.5, 20));
        Assert.True(Collision.Intersects(shape, inside));
        Assert.False(Collision.Intersects(shape, outside));

        drawable.Position = new Vec2(110, 20);
        Assert.True(Collision.Intersects(shape, inside));
        Assert.False(Collision.Intersects(drawable.GetCollisionShape(), inside));
        Assert.True(Collision.Intersects(drawable.GetCollisionShape(), Collision.Point(new Vec2(110, 21.5))));
    }

    [Fact]
    public void TriangleCollision_UsesTriangleRatherThanBoundingBox()
    {
        var drawable = Environment.Initialize(new DrawableTriangle
        {
            Position = new Vec2(10, 20),
            Size = new Vec2(10, 10),
            Filled = false
        });
        var shape = drawable.GetCollisionShape();

        Assert.True(Collision.Intersects(shape, Collision.Point(new Vec2(15, 25))));
        Assert.False(Collision.Intersects(shape, Collision.Point(new Vec2(11, 21))));
    }

    [Fact]
    public void CircleCollision_UsesRenderedBoundsAndReturnsSnapshot()
    {
        var drawable = Environment.Initialize(new DrawableCircle
        {
            Position = new Vec2(10, 20),
            Size = new Vec2(8, 4),
            Rotation = 90,
            Filled = false
        });
        var shape = drawable.GetCollisionShape();
        var center = Collision.Point(new Vec2(8, 24));
        var crossing = Collision.FindIntersection(shape, Collision.Line(new Vec2(5, 24), new Vec2(11, 24)));

        Assert.True(Collision.Intersects(shape, center));
        Assert.False(Collision.Intersects(shape, Collision.Point(new Vec2(10.1, 24))));
        Assert.Equal(2, crossing.Points.Count);
        Assert.Contains(crossing.Points, point => point.Distance(new Vec2(6, 24)) < 1e-6);
        Assert.Contains(crossing.Points, point => point.Distance(new Vec2(10, 24)) < 1e-6);

        drawable.Position = new Vec2(100, 100);
        Assert.True(Collision.Intersects(shape, center));
        Assert.False(Collision.Intersects(drawable.GetCollisionShape(), center));
    }

    [Fact]
    public void CircleCollision_UsesRendererPolygonRatherThanAnalyticCircle()
    {
        var drawable = Environment.Initialize(new DrawableCircle { Size = new Vec2(10, 10) });
        var angle = Math.PI / 64;
        var nearCurve = new Vec2(5 + 4.999 * Math.Cos(angle), 5 + 4.999 * Math.Sin(angle));

        Assert.False(Collision.Intersects(drawable.GetCollisionShape(), Collision.Point(nearCurve)));
        Assert.True(Collision.Intersects(Collision.Circle(new Vec2(5, 5), 5), Collision.Point(nearCurve)));
    }

    [Fact]
    public void CircleCollision_UsesRotatedBoundingBoxEvenWhenLocalSizeCollapses()
    {
        var drawable = Environment.Initialize(new DrawableCircle { Size = new Vec2(10, 0) });
        Assert.Same(CollisionShape.Empty, drawable.GetCollisionShape());

        drawable.Rotation = 45;
        var bounds = drawable.BoundingBox;
        var center = bounds.Pos + bounds.Size / 2;
        Assert.True(Collision.Intersects(drawable.GetCollisionShape(), Collision.Point(center)));
    }

    [Fact]
    public void DrawableCollisionShapes_ReportTheirBoundaryIntersections()
    {
        var rectangle = Environment.Initialize(new DrawableRectangle { Size = new Vec2(4, 4) });
        var triangle = Environment.Initialize(new DrawableTriangle { Position = new Vec2(2, 1), Size = new Vec2(4, 4) });

        var result = Collision.FindIntersection(rectangle.GetCollisionShape(), triangle.GetCollisionShape());

        Assert.True(result.Intersects);
        Assert.Equal(2, result.Points.Count);
        Assert.Contains(new Vec2(4, 1), result.Points);
        Assert.Contains(new Vec2(2.5, 4), result.Points);
    }

    [Fact]
    public void DrawableQueries_UseCurrentShapesAndReportBoundaryIntersections()
    {
        var rectangle = Environment.Initialize(new DrawableRectangle { Size = new Vec2(4, 4) });
        var triangle = Environment.Initialize(new DrawableTriangle { Position = new Vec2(2, 1), Size = new Vec2(4, 4) });
        var empty = Environment.Initialize(new DrawableWithoutCollision());

        foreach (var result in new[]
        {
            Collision.FindIntersection(rectangle, triangle),
            Collision.FindIntersection(triangle, rectangle)
        })
        {
            Assert.True(result.Intersects);
            Assert.Equal(2, result.Points.Count);
            Assert.Contains(new Vec2(4, 1), result.Points);
            Assert.Contains(new Vec2(2.5, 4), result.Points);
        }
        Assert.True(Collision.Intersects(rectangle, triangle));
        Assert.True(Collision.Intersects(triangle, rectangle));
        Assert.False(Collision.Intersects(rectangle, empty));
        Assert.False(Collision.Intersects(empty, rectangle));

        triangle.Position = new Vec2(20, 20);
        Assert.False(Collision.Intersects(rectangle, triangle));
        Assert.False(Collision.FindIntersection(triangle, rectangle).Intersects);
    }

    [Fact]
    public void DrawablePointQueries_UseWorldCoordinatesAndReportBoundaryPoints()
    {
        var rectangle = Environment.Initialize(new DrawableRectangle
        {
            Position = new Vec2(10, 20), Size = new Vec2(4, 2),
            Origin = new Vec2(0.5, 0.5), Rotation = 90
        });
        var inside = new Vec2(10, 20);
        var boundary = rectangle.WorldCorners.TopRight;
        var outside = new Vec2(12, 20);

        Assert.True(Collision.Intersects(rectangle, inside));
        Assert.True(Collision.Intersects(inside, rectangle));
        Assert.Empty(Collision.FindIntersection(rectangle, inside).Points);
        Assert.Equal(boundary, Assert.Single(Collision.FindIntersection(rectangle, boundary).Points));
        Assert.Equal(boundary, Assert.Single(Collision.FindIntersection(boundary, rectangle).Points));
        Assert.False(Collision.Intersects(rectangle, outside));
        Assert.False(Collision.Intersects(outside, rectangle));

        rectangle.Position = new Vec2(100, 100);
        Assert.False(Collision.Intersects(rectangle, inside));
    }

    [Fact]
    public void PolygonCollision_UsesNormalizedConcaveVertices()
    {
        var drawable = Environment.Initialize(new DrawablePolygon
        {
            Position = new Vec2(30, 50),
            Origin = new Vec2(0.5, 0.5),
            Scale = new Vec2(2, 1),
            Points = new List<PolygonPoint>
            {
                new(new Vec2(-10, -10)), new(new Vec2(-6, -10)), new(new Vec2(-6, -9)),
                new(new Vec2(-9, -9)), new(new Vec2(-9, -6)), new(new Vec2(-10, -6))
            }
        });
        var shape = drawable.GetCollisionShape();

        Assert.True(Collision.Intersects(shape, Collision.Point(new Vec2(27, 50))));
        Assert.False(Collision.Intersects(shape, Collision.Point(new Vec2(30, 50))));
        var result = Collision.FindIntersection(shape, Collision.Line(new Vec2(25, 50), new Vec2(31, 50)));
        Assert.Contains(new Vec2(26, 50), result.Points);
        Assert.Contains(new Vec2(28, 50), result.Points);
    }

    [Fact]
    public void ZeroSizedOrScaledDrawables_HaveEmptyCollisionShapes()
    {
        var rectangle = Environment.Initialize(new DrawableRectangle());
        var triangle = Environment.Initialize(new DrawableTriangle { Size = new Vec2(5, 5), Scale = new Vec2(0, 1) });
        var polygon = Environment.Initialize(new DrawablePolygon { Scale = new Vec2(1, 0) });

        foreach (var drawable in new Drawable2d[] { rectangle, triangle, polygon })
            Assert.False(Collision.Intersects(drawable.GetCollisionShape(), Collision.Point(Vec2.Zero)));
    }

    [Fact]
    public void ShapePairs_OverlapAndSeparate_InEitherOrder()
    {
        var shapes = new[]
        {
            Collision.Point(new Vec2(0, 0)),
            Collision.Line(new Vec2(-1, 0), new Vec2(1, 0)),
            Collision.Circle(new Vec2(0, 0), 1),
            Collision.Triangle(new Vec2(-2, -1), new Vec2(2, -1), new Vec2(0, 2)),
            Collision.Box(new Vec2(-1, -1), new Vec2(1, 1)),
            Collision.Polygon(new[] { new Vec2(-2, -2), new Vec2(2, -2), new Vec2(2, 0), new Vec2(0, 0), new Vec2(0, 2), new Vec2(-2, 2) })
        };
        var distant = Collision.Box(new Vec2(20, 20), new Vec2(30, 30));
        foreach (var first in shapes)
        {
            foreach (var second in shapes)
            {
                Assert.True(Collision.Intersects(first, second));
                Assert.True(Collision.Intersects(second, first));
            }
            Assert.False(Collision.Intersects(first, distant));
            Assert.False(Collision.Intersects(distant, first));
        }
    }

    [Fact]
    public void CircleIntersection_ReturnsCrossingsAndHandlesTangencyContainmentAndCoincidence()
    {
        var circle = Collision.Circle(new Vec2(0, 0), 5);
        var crossing = Collision.FindIntersection(circle, Collision.Circle(new Vec2(8, 0), 5));
        Assert.True(crossing.Intersects);
        Assert.Equal(2, crossing.Points.Count);
        Assert.Contains(crossing.Points, p => p.Distance(new Vec2(4, 3)) < 1e-8);
        Assert.Contains(crossing.Points, p => p.Distance(new Vec2(4, -3)) < 1e-8);
        Assert.Single(Collision.FindIntersection(circle, Collision.Circle(new Vec2(10, 0), 5)).Points);
        var contained = Collision.FindIntersection(circle, Collision.Circle(new Vec2(0, 0), 2));
        Assert.True(contained.Intersects);
        Assert.Empty(contained.Points);
        Assert.False(contained.CoincidentBoundaries);
        Assert.True(Collision.FindIntersection(circle, Collision.Circle(new Vec2(0, 0), 5)).CoincidentBoundaries);
    }

    [Theory]
    [InlineData(5e-9, 1.0)]
    [InlineData(5e-9, 1.000000001)]
    [InlineData(1e-200, 1.0)]
    public void CirclesWithCloseDistinctCenters_ReturnActualCrossingsInBothOrders(double separation, double secondRadius)
    {
        var firstCenter = Vec2.Zero;
        var secondCenter = new Vec2(separation, 0);
        var a = Collision.Circle(firstCenter, 1);
        var b = Collision.Circle(secondCenter, secondRadius);
        var expectedX = separation * 0.5 + (1 - secondRadius) / separation * (0.5 + secondRadius * 0.5);

        foreach (var result in new[] { Collision.FindIntersection(a, b), Collision.FindIntersection(b, a) })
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
        var a = Collision.Circle(Vec2.Zero, 1);
        var b = Collision.Circle(Vec2.Zero, 1 - 5e-9);

        foreach (var result in new[] { Collision.FindIntersection(a, b), Collision.FindIntersection(b, a) })
        {
            Assert.True(result.Intersects);
            Assert.False(result.CoincidentBoundaries);
            Assert.Empty(result.Points);
        }
    }

    [Fact]
    public void CloseContainedCircles_DoNotReportBoundaryCrossings()
    {
        var a = Collision.Circle(Vec2.Zero, 1);
        var b = Collision.Circle(new Vec2(1e-9, 0), 1 - 5e-9);

        foreach (var result in new[] { Collision.FindIntersection(a, b), Collision.FindIntersection(b, a) })
        {
            Assert.True(result.Intersects);
            Assert.False(result.CoincidentBoundaries);
            Assert.Empty(result.Points);
        }
    }

    [Fact]
    public void InternallyTangentCircles_ReportOneBoundaryPointInBothOrders()
    {
        var a = Collision.Circle(Vec2.Zero, 5);
        var b = Collision.Circle(new Vec2(2, 0), 3);

        foreach (var result in new[] { Collision.FindIntersection(a, b), Collision.FindIntersection(b, a) })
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
        var a = Collision.Circle(Vec2.Zero, 1);
        var b = Collision.Circle(new Vec2(1 - radius, 0), radius);

        foreach (var result in new[] { Collision.FindIntersection(a, b), Collision.FindIntersection(b, a) })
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
        var a = Collision.Circle(Vec2.Zero, 1);
        var b = Collision.Circle(new Vec2(2 + gap, 0), 1);

        foreach (var result in new[] { Collision.FindIntersection(a, b), Collision.FindIntersection(b, a) })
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
        var line = Collision.Line(new Vec2(0, 0), new Vec2(5, 0));
        var overlap = Collision.FindIntersection(line, Collision.Line(new Vec2(8, 0), new Vec2(2, 0)));
        Assert.True(overlap.Intersects);
        var segment = Assert.Single(overlap.Segments);
        Assert.Equal(new Vec2(2, 0), segment.Start);
        Assert.Equal(new Vec2(5, 0), segment.End);
        Assert.Single(Collision.FindIntersection(line, Collision.Line(new Vec2(5, 0), new Vec2(8, 0))).Points);
        Assert.False(Collision.Intersects(line, Collision.Line(new Vec2(6, 0), new Vec2(8, 0))));
    }

    [Theory]
    [InlineData(0.5)]
    [InlineData(0.0000005)]
    public void NearlyParallelLongSegments_DoNotMissCrossing(double offset)
    {
        var a = Collision.Line(new Vec2(0, 0), new Vec2(1e9, 0));
        var b = Collision.Line(new Vec2(0, -offset), new Vec2(1e9, offset));
        var result = Collision.FindIntersection(a, b);
        Assert.True(result.Intersects);
        Assert.InRange(Assert.Single(result.Points).X, 499999999.9, 500000000.1);
    }

    [Theory]
    [InlineData(0.000000005, true)]
    [InlineData(0.000000011, false)]
    public void NearlyParallelSegments_UseDistanceToleranceInBothOrders(double offset, bool intersects)
    {
        var a = Collision.Line(new Vec2(0, 0), new Vec2(10, 0));
        var b = Collision.Line(new Vec2(2, offset), new Vec2(8, offset * 1.1));

        var forward = Collision.FindIntersection(a, b);
        var reverse = Collision.FindIntersection(b, a);
        Assert.Equal(intersects, forward.Intersects);
        Assert.Equal(intersects, reverse.Intersects);
        Assert.Equal(intersects, Collision.Intersects(a, Collision.Point(new Vec2(2, offset))));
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
        var a = Collision.Line(new Vec2(0, 0), new Vec2(1, 0));
        var b = Collision.Line(new Vec2(1 + 9e-9, 9e-9), new Vec2(1 + 9e-9, 1));
        var point = Collision.Point(new Vec2(1 + 9e-9, 9e-9));
        var circle = Collision.Circle(new Vec2(1 + 9e-9, 9e-9), 0);

        Assert.False(Collision.Intersects(a, b));
        Assert.False(Collision.Intersects(b, a));
        Assert.False(Collision.Intersects(point, a));
        Assert.False(Collision.Intersects(a, circle));
        Assert.False(Collision.Intersects(circle, a));
    }

    [Fact]
    public void ShortNonzeroSegment_IsNotCollapsedToItsStart()
    {
        var line = Collision.Line(Vec2.Zero, new Vec2(9e-9, 0));
        var point = Collision.Point(new Vec2(18e-9, 0));
        var circle = Collision.Circle(new Vec2(18e-9, 0), 0);
        var otherLine = Collision.Line(new Vec2(18e-9, 0), new Vec2(18e-9, 1));

        Assert.True(Collision.Intersects(point, line));
        Assert.True(Collision.Intersects(line, circle));
        Assert.True(Collision.Intersects(line, otherLine));
        Assert.True(Collision.Intersects(otherLine, line));
    }

    [Fact]
    public void SegmentEndpointNearCircle_UsesEuclideanDistance()
    {
        var line = Collision.Line(new Vec2(-1, 1 - 5e-9), new Vec2(-0.00014, 1 - 5e-9));
        var circle = Collision.Circle(Vec2.Zero, 1);

        Assert.True(Collision.Intersects(line, circle));
        Assert.True(Collision.Intersects(circle, line));
        Assert.Single(Collision.FindIntersection(line, circle).Points);
    }

    [Fact]
    public void ConcavePolygon_UsesActualInteriorAndReportsCrossings()
    {
        var polygon = Collision.Polygon(new[]
        {
            new Vec2(0, 0), new Vec2(4, 0), new Vec2(4, 1),
            new Vec2(1, 1), new Vec2(1, 4), new Vec2(0, 4)
        });
        Assert.False(Collision.Intersects(polygon, Collision.Point(new Vec2(2, 2))));
        Assert.True(Collision.Intersects(polygon, Collision.Point(new Vec2(0.5, 2))));
        var result = Collision.FindIntersection(polygon, Collision.Line(new Vec2(-1, 2), new Vec2(3, 2)));
        Assert.Equal(2, result.Points.Count);
        Assert.Contains(new Vec2(0, 2), result.Points);
        Assert.Contains(new Vec2(1, 2), result.Points);
    }

    [Fact]
    public void CircleAndPolygon_ContainmentCrossingAndTangency()
    {
        var box = Collision.Box(new Vec2(0, 0), new Vec2(10, 10));
        var contained = Collision.FindIntersection(box, Collision.Circle(new Vec2(5, 5), 1));
        Assert.True(contained.Intersects);
        Assert.Empty(contained.Points);
        var crossing = Collision.FindIntersection(box, Collision.Circle(new Vec2(0, 5), 2));
        Assert.Equal(2, crossing.Points.Count);
        var tangent = Collision.FindIntersection(box, Collision.Circle(new Vec2(-2, 5), 2));
        Assert.Equal(new Vec2(0, 5), Assert.Single(tangent.Points));
    }

    [Fact]
    public void SmallCircle_DoesNotIntersectDistantLine()
    {
        var circle = Collision.Circle(Vec2.Zero, 0.000001);
        var line = Collision.Line(new Vec2(-1, 0.0001), new Vec2(1, 0.0001));
        Assert.False(Collision.Intersects(circle, line));
        Assert.False(Collision.Intersects(line, circle));
    }

    [Fact]
    public void Polygons_ReportSharedEdgesAndContainment()
    {
        var box = Collision.Box(new Vec2(0, 0), new Vec2(4, 4));
        var adjacent = Collision.Box(new Vec2(4, 1), new Vec2(6, 3));
        var result = Collision.FindIntersection(box, adjacent);
        Assert.True(result.Intersects);
        var edge = Assert.Single(result.Segments);
        Assert.True((edge.Start == new Vec2(4, 1) && edge.End == new Vec2(4, 3)) ||
                    (edge.Start == new Vec2(4, 3) && edge.End == new Vec2(4, 1)));
        var contained = Collision.FindIntersection(box, Collision.Box(new Vec2(1, 1), new Vec2(2, 2)));
        Assert.True(contained.Intersects);
        Assert.Empty(contained.Points);
        Assert.Empty(contained.Segments);
    }

    [Fact]
    public void DegenerateLineAndCircle_ArePoints()
    {
        var line = Collision.Line(new Vec2(1, 1), new Vec2(1, 1));
        var circle = Collision.Circle(new Vec2(1, 1), 0);
        Assert.True(Collision.Intersects(line, circle));
        Assert.True(Collision.Intersects(circle, line));
        Assert.False(Collision.Intersects(circle, Collision.Point(new Vec2(2, 1))));
    }

    [Fact]
    public void Polygon_CopiesVertices()
    {
        var vertices = new[] { new Vec2(0, 0), new Vec2(2, 0), new Vec2(0, 2) };
        var triangle = Collision.Polygon(vertices);
        vertices[0] = new Vec2(100, 100);
        Assert.True(Collision.Intersects(triangle, Collision.Point(new Vec2(0.5, 0.5))));
    }
}

public class CollisionWarningTests : IClassFixture<CollisionTestEnvironment>
{
    private readonly CollisionTestEnvironment Environment;
    private Collision2d Collision => Environment.Collision;

    public CollisionWarningTests(CollisionTestEnvironment environment) => Environment = environment;

    [Fact]
    public void InvalidShapeFactories_ReturnEmptyAndLogWarnings()
    {
        AssertInvalid(() => Collision.Point(new Vec2(double.NaN, 0)), "position");
        AssertInvalid(() => Collision.Line(Vec2.Zero, new Vec2(double.PositiveInfinity, 0)), "end");
        AssertInvalid(() => Collision.Circle(Vec2.Zero, -1), "radius");
        AssertInvalid(() => Collision.Circle(Vec2.Zero, double.NaN), "radius");
        AssertInvalid(() => Collision.Circle(new Vec2(double.NaN, 0), 1), "center");
        AssertInvalid(() => Collision.Box(Vec2.Zero, new Vec2(double.NaN, 0)), "cornerB");
        AssertInvalid(() => Collision.Box(Vec2.Zero, new Vec2(0, 1)), "polygon");
        AssertInvalid(() => Collision.Triangle(Vec2.Zero, new Vec2(1, 0), new Vec2(2, 0)), "polygon");
        AssertInvalid(() => Collision.Polygon(null), "polygon");
        AssertInvalid(() => Collision.Polygon(new[] { Vec2.Zero, new Vec2(1, 0) }), "polygon");
        AssertInvalid(() => Collision.Polygon(new[] { Vec2.Zero, Vec2.Zero, new Vec2(0, 1) }), "polygon");
        AssertInvalid(() => Collision.Polygon(new[] { Vec2.Zero, new Vec2(3, 2), new Vec2(0, 3), new Vec2(2, 0) }), "polygon");
        AssertInvalid(() => Collision.Polygon(new[] { Vec2.Zero, new Vec2(double.NaN, 0), new Vec2(0, 1) }), "polygon");

        void AssertInvalid(Func<CollisionShape> create, string expected)
        {
            Environment.Logger.Messages.Clear();
            Assert.Same(CollisionShape.Empty, create());
            var warning = Assert.Single(Environment.Logger.Messages);
            Assert.Equal(LogLevel.Warning, warning.Level);
            Assert.Contains(expected, warning.Message, StringComparison.OrdinalIgnoreCase);
        }
    }

    [Fact]
    public void InvalidShape_LogsOnlyToTheOwningContext()
    {
        using var other = new CollisionTestEnvironment();
        Environment.Logger.Messages.Clear();
        other.Logger.Messages.Clear();

        Assert.Same(CollisionShape.Empty, Collision.Circle(Vec2.Zero, -1));

        Assert.Equal(LogLevel.Warning, Assert.Single(Environment.Logger.Messages).Level);
        Assert.Empty(other.Logger.Messages);
    }

    [Fact]
    public void InvalidCircleDrawable_LogsWarningAndReturnsEmpty()
    {
        var drawable = Environment.Initialize(new DrawableCircle { Size = new Vec2(double.NaN, 10) });
        Environment.Logger.Messages.Clear();

        Assert.Same(CollisionShape.Empty, drawable.GetCollisionShape());
        var warning = Assert.Single(Environment.Logger.Messages);
        Assert.Equal(LogLevel.Warning, warning.Level);
    }

    [Fact]
    public void NullIntersectionArguments_ReturnNoIntersectionAndLogWarnings()
    {
        foreach (var firstIsNull in new[] { true, false })
        {
            Environment.Logger.Messages.Clear();
            var result = firstIsNull
                ? Collision.FindIntersection(null, CollisionShape.Empty)
                : Collision.FindIntersection(CollisionShape.Empty, null);
            Assert.False(result.Intersects);
            Assert.Empty(result.Points);
            Assert.Empty(result.Segments);
            Assert.False(result.CoincidentBoundaries);
            var warning = Assert.Single(Environment.Logger.Messages);
            Assert.Equal(LogLevel.Warning, warning.Level);
            Assert.Contains("null", warning.Message, StringComparison.OrdinalIgnoreCase);
        }
    }

    [Fact]
    public void InvalidDrawableQueries_LogWarningsAndReturnNoIntersection()
    {
        var drawable = Environment.Initialize(new DrawableRectangle { Size = new Vec2(4, 4) });
        var invalidPoint = new Vec2(double.NaN, 0);
        var queries = new Func<CollisionResult>[]
        {
            () => Collision.FindIntersection((Drawable2d)null, drawable),
            () => Collision.FindIntersection(drawable, (Drawable2d)null),
            () => Collision.FindIntersection((Drawable2d)null, Vec2.Zero),
            () => Collision.FindIntersection(Vec2.Zero, (Drawable2d)null),
            () => Collision.FindIntersection(drawable, invalidPoint),
            () => Collision.FindIntersection(invalidPoint, drawable)
        };

        foreach (var query in queries)
        {
            Environment.Logger.Messages.Clear();
            var result = query();
            Assert.False(result.Intersects);
            Assert.Empty(result.Points);
            Assert.Empty(result.Segments);
            Assert.False(result.CoincidentBoundaries);
            Assert.Equal(LogLevel.Warning, Assert.Single(Environment.Logger.Messages).Level);
        }
    }

    [Fact]
    public void EntityQueries_ReturnEveryDirectDrawablePairAndItsIntersection()
    {
        var first = Environment.InitializeEntity(new Entity2d());
        var firstRectangle = first.Drawables.Create<DrawableRectangle>();
        firstRectangle.Size = new Vec2(10, 10);
        var firstTriangle = first.Drawables.Create<DrawableTriangle>();
        firstTriangle.Position = new Vec2(20, 0);
        firstTriangle.Size = new Vec2(10, 10);
        var firstEmpty = first.Drawables.Create<DrawableRectangle>();
        var second = Environment.InitializeEntity(new Entity2d());
        var contained = second.Drawables.Create<DrawableRectangle>();
        contained.Position = new Vec2(2, 2);
        contained.Size = new Vec2(2, 2);
        var crossing = second.Drawables.Create<DrawableRectangle>();
        crossing.Position = new Vec2(25, 0);
        crossing.Size = new Vec2(10, 10);
        var outside = second.Drawables.Create<DrawableRectangle>();
        outside.Position = new Vec2(100, 100);
        outside.Size = new Vec2(2, 2);

        var intersections = Collision.FindIntersections(first, second);

        Assert.Equal(2, intersections.Count);
        Assert.Contains(intersections, hit =>
            ReferenceEquals(hit.FirstDrawable, firstRectangle) &&
            ReferenceEquals(hit.SecondDrawable, contained) &&
            hit.Result.Intersects && hit.Result.Points.Count == 0);
        var boundaryHit = Assert.Single(intersections, hit =>
            ReferenceEquals(hit.FirstDrawable, firstTriangle) &&
            ReferenceEquals(hit.SecondDrawable, crossing));
        Assert.True(boundaryHit.Result.Intersects);
        Assert.NotEmpty(boundaryHit.Result.Points);
        Assert.DoesNotContain(intersections, hit => ReferenceEquals(hit.FirstDrawable, firstEmpty));
        Assert.True(Collision.Intersects(first, second));
    }

    [Fact]
    public void EntitySelfQuery_ChecksDistinctDrawablePairsOnlyOnce()
    {
        var entity = Environment.InitializeEntity(new Entity2d());
        var first = entity.Drawables.Create<DrawableRectangle>();
        first.Size = new Vec2(10, 10);
        var second = entity.Drawables.Create<DrawableRectangle>();
        second.Position = new Vec2(5, 0);
        second.Size = new Vec2(10, 10);
        var third = entity.Drawables.Create<DrawableRectangle>();
        third.Position = new Vec2(100, 100);
        third.Size = new Vec2(10, 10);

        var intersections = Collision.FindIntersections(entity, entity);

        var hit = Assert.Single(intersections);
        Assert.Same(first, hit.FirstDrawable);
        Assert.Same(second, hit.SecondDrawable);
        Assert.True(hit.Result.Intersects);
        Assert.True(Collision.Intersects(entity, entity));
    }

    [Fact]
    public void EntityQueries_UseCurrentNestedTransformSnapshots()
    {
        var first = Environment.InitializeEntity(new Entity2d
        {
            Position = new Vec2(10, 20),
            Scale = new Vec2(2, 1),
            Rotation = 90
        });
        var firstDrawable = first.Drawables.Create<DrawableRectangle>();
        firstDrawable.Size = new Vec2(4, 2);
        firstDrawable.Origin = new Vec2(0.5, 0.5);
        var second = Environment.InitializeEntity(new Entity2d());
        var secondDrawable = second.Drawables.Create<DrawableRectangle>();
        secondDrawable.Position = new Vec2(9, 20);
        secondDrawable.Size = new Vec2(2, 2);

        var hit = Assert.Single(Collision.FindIntersections(first, second));
        Assert.Same(firstDrawable, hit.FirstDrawable);
        Assert.Same(secondDrawable, hit.SecondDrawable);
        Assert.True(hit.Result.Intersects);

        second.Position = new Vec2(100, 100);
        Assert.Empty(Collision.FindIntersections(first, second));
    }

    [Fact]
    public void EntityPointQueries_ReturnEachDirectDrawableHitAndItsResult()
    {
        var entity = Environment.InitializeEntity(new Entity2d
        {
            Position = new Vec2(10, 20),
            Scale = new Vec2(2, 1),
            Rotation = 90
        });
        var first = entity.Drawables.Create<DrawableRectangle>();
        first.Size = new Vec2(10, 10);
        var second = entity.Drawables.Create<DrawableRectangle>();
        second.Size = new Vec2(10, 10);
        var outside = entity.Drawables.Create<DrawableRectangle>();
        outside.Position = new Vec2(100, 100);
        outside.Size = new Vec2(2, 2);

        var point = first.WorldCorners.TopRight;
        var hits = Collision.FindIntersections(entity, point);

        Assert.Equal(2, hits.Count);
        var firstHit = Assert.Single(hits, hit => ReferenceEquals(hit.Drawable, first));
        Assert.True(firstHit.Result.Intersects);
        Assert.True(Assert.Single(firstHit.Result.Points).Distance(point) < 1e-8);
        var secondHit = Assert.Single(hits, hit => ReferenceEquals(hit.Drawable, second));
        Assert.True(secondHit.Result.Intersects);
        Assert.True(Assert.Single(secondHit.Result.Points).Distance(point) < 1e-8);
        Assert.DoesNotContain(hits, hit => ReferenceEquals(hit.Drawable, outside));
        Assert.True(Collision.Intersects(entity, point));
        Assert.True(Collision.Intersects(point, entity));
    }

    [Fact]
    public void EntityQueries_EmptyAndUninitializedEntitiesAreSafe()
    {
        var empty = Environment.InitializeEntity(new Entity2d());
        var other = Environment.InitializeEntity(new Entity2d());
        other.Drawables.Create<DrawableRectangle>().Size = new Vec2(2, 2);
        var uninitialized = new Entity2d();

        Assert.Empty(Collision.FindIntersections(empty, other));
        Assert.False(Collision.Intersects(empty, other));
        Environment.Logger.Messages.Clear();
        Assert.Empty(Collision.FindIntersections(uninitialized, other));
        Assert.False(Collision.Intersects(uninitialized, other));
        Assert.Equal(2, Environment.Logger.Messages.Count);
        Assert.All(Environment.Logger.Messages, message =>
        {
            Assert.Equal(LogLevel.Warning, message.Level);
            Assert.Contains("initialized", message.Message, StringComparison.OrdinalIgnoreCase);
        });
    }

    [Fact]
    public void NullEntityQueries_LogWarningAndReturnNoIntersections()
    {
        var entity = Environment.InitializeEntity(new Entity2d());
        Environment.Logger.Messages.Clear();

        Assert.Empty(Collision.FindIntersections(null, entity));
        Assert.False(Collision.Intersects(entity, null));

        Assert.Equal(2, Environment.Logger.Messages.Count);
        Assert.All(Environment.Logger.Messages, message =>
        {
            Assert.Equal(LogLevel.Warning, message.Level);
            Assert.Contains("entities", message.Message, StringComparison.OrdinalIgnoreCase);
        });
    }

    [Fact]
    public void EntityPointQueries_InvalidInputsLogWarningsAndReturnNoHits()
    {
        var entity = Environment.InitializeEntity(new Entity2d());
        var uninitialized = new Entity2d();
        var invalidPoint = new Vec2(double.NaN, 0);

        var queries = new Func<IReadOnlyList<CollisionEntityPointIntersection>>[]
        {
            () => Collision.FindIntersections((Entity2d)null, Vec2.Zero),
            () => Collision.FindIntersections(uninitialized, Vec2.Zero),
            () => Collision.FindIntersections(entity, invalidPoint),
            () => Collision.FindIntersections(invalidPoint, entity)
        };
        foreach (var query in queries)
        {
            Environment.Logger.Messages.Clear();
            Assert.Empty(query());
            Assert.Equal(LogLevel.Warning, Assert.Single(Environment.Logger.Messages).Level);
        }

        Assert.False(Collision.Intersects(entity, invalidPoint));
    }

    [Fact]
    public void MalformedPolygon_LogsWarningEvenWithSingularTransform()
    {
        var drawable = Environment.Initialize(new DrawablePolygon { Points = null });
        Environment.Logger.Messages.Clear();
        Assert.Same(CollisionShape.Empty, drawable.GetCollisionShape());
        var warning = Assert.Single(Environment.Logger.Messages);
        Assert.Equal(LogLevel.Warning, warning.Level);
        Assert.Contains("polygon", warning.Message, StringComparison.OrdinalIgnoreCase);

        drawable.Points = new List<PolygonPoint>
        {
            new(new Vec2(0, 0)), new(new Vec2(3, 2)),
            new(new Vec2(0, 3)), new(new Vec2(2, 0))
        };
        Environment.Logger.Messages.Clear();
        Assert.Same(CollisionShape.Empty, drawable.GetCollisionShape());
        Assert.Equal(LogLevel.Warning, Assert.Single(Environment.Logger.Messages).Level);

        Environment.Logger.Messages.Clear();
        drawable.Scale = new Vec2(0, 1);
        Assert.Same(CollisionShape.Empty, drawable.GetCollisionShape());
        Assert.Equal(LogLevel.Warning, Assert.Single(Environment.Logger.Messages).Level);

        Environment.Logger.Messages.Clear();
        drawable.Points = new List<PolygonPoint>
        {
            new(new Vec2(0, 0)), new(new Vec2(2, 0)), new(new Vec2(0, 2))
        };
        Assert.Same(CollisionShape.Empty, drawable.GetCollisionShape());
        Assert.Empty(Environment.Logger.Messages);
    }
}
