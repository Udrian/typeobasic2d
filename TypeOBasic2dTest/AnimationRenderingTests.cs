using System.Text.Json;
using TypeOBasic2d.Typedeaf.Basic2d.Entities.Drawables.Primitives;
using TypeOBasic2dTest.TypeTest;
using TypeOEngine.Typedeaf.Basic2d.Engine.Graphics;
using TypeOEngine.Typedeaf.Core;
using TypeOEngine.Typedeaf.Core.Common;
using TypeOEngine.Typedeaf.Core.Engine.Contents;
using TypeOEngine.Typedeaf.Core.Engine.Contents.ContentExtensions;
using TypeOEngine.Typedeaf.Core.Entities;
using TypeOEngine.Typedeaf.Core.Entities.Drawables;
using TypeOEngine.Typedeaf.TypeOBasic2d.Entities;
using TypeOEngine.Typedeaf.TypeOBasic2d.Entities.Drawables;
using TypeOEngine.Typedeaf.TK.Contents;
using TypeOEngine.Typedeaf.TK.Engine.Graphics;
using OpenTK.Mathematics;

namespace TypeOBasic2dTest;

public class AnimationRenderingTests
{
    public sealed class AnimationScene : Scene
    {
        public override void Update(double dt) { }
        public override void Draw() { }
        protected override void Cleanup()
        {
            Entities.Clear();
            Entities.ProcessRemovals();
            Drawables.Clear();
        }
        public override void OnExit(Scene to) { }
        public override void OnEnter(Scene from) { }
    }

    [Fact]
    public void AnimationFrames_RenderTrianglesPolygonsAndPreloadedTextures()
    {
        var typeO = Utility.DrawTest(context =>
        {
            var scene = context.Game.Scenes.SetScene<AnimationScene>();
            var canvas = context.Game.Scenes.Canvas;
            var animation = scene.Entities.Create<AnimationEntity>("animation");
            animation.Position = new Vec2(5, 10);
            var triangle = animation.Drawables.Create<DrawableTriangle>("triangle");
            triangle.Position = new Vec2(20, 20);
            triangle.Size = new Vec2(40, 40);
            var polygon = animation.Drawables.Create<DrawablePolygon>("polygon");
            polygon.Position = new Vec2(100, 20);
            polygon.Points = new()
            {
                new(new Vec2(0, 0)), new(new Vec2(40, 0)), new(new Vec2(40, 40)), new(new Vec2(0, 40))
            };
            var texture = animation.Drawables.Create<DrawableTexture>("texture");
            texture.Position = new Vec2(200, 20);
            texture.Size = new Vec2(40, 40);
            texture.SizeMode = SizeMode.Stretch;
            AnimationKeyframe ColorPose(int frame, Color color) => new()
            {
                Frame = frame, Values = new() { ["Color"] = JsonSerializer.SerializeToElement(color, AnimationClip.SerializationOptions) }
            };
            animation.Clip = new AnimationClip { Layers = new()
            {
                new() { TargetId = "triangle", Keyframes = new() { ColorPose(0, Color.Red), ColorPose(10, Color.Blue) } },
                new() { TargetId = "polygon", Keyframes = new() { ColorPose(0, Color.Green), ColorPose(10, Color.Yellow) } },
                new() { TargetId = "texture", Keyframes = new()
                {
                    new() { Frame = 0, Values = new() { ["Texture"] = JsonSerializer.SerializeToElement(Path.Combine("Mock", "Resources", "texture.png")) } },
                    new() { Frame = 10, Values = new() { ["Texture"] = JsonSerializer.SerializeToElement<object>(null) } }
                } }
            } };
            animation.PrepareAnimation();
            animation.Seek(0);
            Assert.NotNull(texture.Texture);
            var loadedTexture = texture.Texture;
            canvas.Clear(Color.Black);
            scene.DrawStack.Draw(canvas);
            scene.DrawStack.Draw(canvas);
            canvas.Present();
            var first = canvas.Screenshot();
            Assert.Equal(Color.Red, first.PixelAt(45, 50));
            Assert.Equal(Color.Green, first.PixelAt(115, 40));
            Assert.NotEqual(Color.Black, first.PixelAt(206, 31));
            animation.Seek(10);
            Assert.Null(texture.Texture);
            canvas.Clear(Color.Black);
            scene.DrawStack.Draw(canvas);
            canvas.Present();
            var second = canvas.Screenshot();
            Assert.Equal(Color.Blue, second.PixelAt(45, 50));
            Assert.Equal(Color.Yellow, second.PixelAt(115, 40));
            Assert.Equal(Color.Black, second.PixelAt(206, 31));
            animation.Remove();
            scene.Entities.ProcessRemovals();
            Assert.False(loadedTexture.Initialized);
            context.Exit();
        });
        typeO.Start();
    }

    [Fact]
    public void TextureTiles_RenderSelectedFramesWithAnimationTransformsClippingAndFlipping()
    {
        Utility.DrawTest(context =>
        {
            var scene = context.Game.Scenes.SetScene<AnimationScene>();
            var canvas = Assert.IsType<TKCanvas>(context.Game.Scenes.Canvas);
            // Use a pixel-aligned projection for exact atlas-edge checks.
            canvas.ProjectionMatrix = Matrix4.CreateOrthographicOffCenter(0, (float)canvas.Viewport.Size.X,
                (float)canvas.Viewport.Size.Y, 0, -1, 100);
            var pixels = new byte[16 * 16 * 4];
            var magenta = new Color(255, 0, 255);
            var colors = new[] { Color.Red, Color.Green, Color.Blue, Color.White };
            for (var y = 0; y < 16; y++)
                for (var x = 0; x < 16; x++)
                {
                    var color = colors[y / 8 * 2 + x / 8];
                    if (y >= 8 && x < 8)
                        color = y < 12 ? (x < 4 ? Color.Blue : Color.Cyan)
                            : (x < 4 ? Color.Yellow : magenta);
                    var index = (y * 16 + x) * 4;
                    pixels[index] = color.R;
                    pixels[index + 1] = color.G;
                    pixels[index + 2] = color.B;
                    pixels[index + 3] = color.A;
                }
            var image = context.Game.ContentLoader.CreateTexture<TKTexture>(new Vec2i(16, 16), pixels);
            var animation = scene.Entities.Create<AnimationEntity>("animation");
            animation.Position = new Vec2(5, 10);
            var sprite = animation.Drawables.Create<DrawableTexture>("sprite", option: new DrawableTextureOption
            {
                Texture = image, TileWidth = 8, TileHeight = 8, Position = new Vec2(20, 20)
            });
            Texture Render()
            {
                canvas.Clear(Color.Black);
                sprite.Draw(canvas);
                canvas.Present();
                return canvas.Screenshot();
            }
            foreach (var mode in new[] { SizeMode.Clip, SizeMode.Auto })
            {
                sprite.SizeMode = mode;
                foreach (var frame in new[] { 0, 1, 2, 3, 999 })
                {
                    sprite.CurrentFrame = frame;
                    var screenshot = Render();
                    Assert.Equal(colors[Math.Min(frame, 3)], screenshot.PixelAt(27, 32));
                    Assert.Equal(Color.Black, screenshot.PixelAt(34, 32));
                    Assert.Equal(Color.Black, screenshot.PixelAt(27, 39));
                }
            }
            animation.Clip = new AnimationClip { Layers = new()
            {
                new() { TargetId = "sprite", Keyframes = new()
                {
                    new() { Frame = 0, Values = new() { ["CurrentFrame"] = JsonSerializer.SerializeToElement(0) } },
                    new() { Frame = 1, Values = new() { ["CurrentFrame"] = JsonSerializer.SerializeToElement(2) } }
                } }
            } };
            animation.PrepareAnimation();
            animation.Seek(1);
            Assert.Equal(Color.Blue, Render().PixelAt(27, 32));

            sprite.CurrentFrame = 1;
            sprite.SizeMode = SizeMode.Stretch;
            sprite.Size = new Vec2(32, 24);
            sprite.Scale = new Vec2(2, 2);
            var stretched = Render();
            Assert.Equal(Color.Green, stretched.PixelAt(25, 30));
            Assert.Equal(Color.Green, stretched.PixelAt(88, 77));
            Assert.Equal(Color.Black, stretched.PixelAt(89, 77));

            sprite.CurrentFrame = 2;
            sprite.SizeMode = SizeMode.Clip;
            sprite.Size = new Vec2(4, 4);
            foreach (var (flipped, expected) in new[]
            {
                (Flipped.None, Color.Blue), (Flipped.Horizontal, Color.Cyan),
                (Flipped.Vertical, Color.Yellow), (Flipped.Both, magenta)
            })
            {
                sprite.Flipped = flipped;
                var screenshot = Render();
                Assert.Equal(expected, screenshot.PixelAt(28, 33));
                Assert.Equal(Color.Black, screenshot.PixelAt(34, 33));
            }
            sprite.Origin = new Vec2(0.5, 0.5);
            sprite.Rotation = 90;
            var rotated = Render();
            Assert.Equal(magenta, rotated.PixelAt(25, 30));
            Assert.Equal(Color.Black, rotated.PixelAt(30, 30));

            sprite.Flipped = Flipped.None;
            sprite.Origin = Vec2.Zero;
            sprite.Rotation = 0;
            sprite.Scale = Vec2.One;
            sprite.SizeMode = SizeMode.Auto;
            sprite.Size = Vec2.Zero;
            sprite.CurrentFrame = 3;
            canvas.Clear(Color.Black);
            canvas.DrawImage(image, new Vec2(100, 100), source: new Rectangle(104, 104, 8, 8));
            sprite.Draw(canvas);
            canvas.DrawImage(image, new Vec2(150, 100));
            canvas.Present();
            var mixed = canvas.Screenshot();
            Assert.Equal(Color.White, mixed.PixelAt(26, 31));
            Assert.Equal(Color.Red, mixed.PixelAt(152, 102));
            Assert.Equal(Color.Green, mixed.PixelAt(162, 102));
            context.Exit();
        }).Start();
    }
}
