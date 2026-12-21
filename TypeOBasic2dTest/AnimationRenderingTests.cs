using System.Text.Json;
using TypeOBasic2d.Typedeaf.Basic2d.Entities.Drawables.Primitives;
using TypeOBasic2dTest.TypeTest;
using TypeOEngine.Typedeaf.Basic2d.Engine.Graphics;
using TypeOEngine.Typedeaf.Core;
using TypeOEngine.Typedeaf.Core.Common;
using TypeOEngine.Typedeaf.Core.Engine.Contents.ContentExtensions;
using TypeOEngine.Typedeaf.Core.Entities.Drawables;
using TypeOEngine.Typedeaf.TypeOBasic2d.Entities;
using TypeOEngine.Typedeaf.TypeOBasic2d.Entities.Drawables;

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
}
