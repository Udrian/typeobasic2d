using System.Text.Json;
using TypeOEngine.Typedeaf.Core;
using TypeOEngine.Typedeaf.Core.Attributes;
using TypeOEngine.Typedeaf.Core.Common;
using TypeOEngine.Typedeaf.Core.Engine;
using TypeOEngine.Typedeaf.Core.Engine.Events;
using TypeOEngine.Typedeaf.Core.Engine.Graphics.Interfaces;
using TypeOEngine.Typedeaf.Core.Entities.Drawables;
using TypeOEngine.Typedeaf.Core.Entities;
using TypeOEngine.Typedeaf.TypeOBasic2d.Entities;
using TypeOEngine.Typedeaf.TypeOBasic2d.Entities.Drawables;
using TypeOEngine.Typedeaf.TypeOBasic2d.Engine.Events;
using TypeDBasic2d.Typedeaf.Core.Entities.Drawables;
using TypeD.Models.Data;

namespace TypeOBasic2dTest;

public class AnimationEntityTests
{
    [Fact]
    public void InstanceTimelineSignals_AreIndependentAndWorkInRootAndChildPreview()
    {
        Run(scene =>
        {
            var root = scene.Entities.Create<AnimationEntity>("root");
            var parent = scene.Entities.Create<PoseEntity>("parent");
            var child = parent.Entities.Create<AnimationEntity>("child");
            root.Clip = new AnimationClip { EndFrame = 9, FramesPerSecond = 10, Layers = new()
            {
                new() { Events = new() { new() { Name = "Footstep", Frame = 2 } } }
            } };
            var first = root.Events.GetOrCreateLocalSignal<TypeOEvent>("Footstep");
            var second = child.Events.GetOrCreateLocalSignal<TypeOEvent>("Footstep");
            var rootCount = 0;
            var childCount = 0;
            using var rootSubscription = first.Subscribe(_ => rootCount++);
            using var childSubscription = second.Subscribe(_ => childCount++);
            root.Update(0.3);
            Assert.Equal(1, rootCount);
            Assert.Equal(0, childCount);
            root.SetPreviewFrame(3);
            root.EmitPreviewEvents(new[] { "Footstep" });
            Assert.Equal(2, rootCount);
            Assert.Equal(0, childCount);
            child.SetPreviewFrame(3);
            child.EmitPreviewEvents(new[] { "Footstep" });
            Assert.Equal(2, rootCount);
            Assert.Equal(1, childCount);
            Assert.Same(first, root.Events.GetOrCreateLocalSignal<TypeOEvent>("Footstep"));
            Assert.Throws<InvalidOperationException>(() =>
                root.Events.GetOrCreateLocalSignal<AnimationFrameEvent>("Footstep"));
        });
    }

    public sealed class AnimationWithMarkers : AnimationEntity
    {
        [TypeOEvent]
        public EventSignal<TypeOEvent> Footstep { get; private set; }
        [TypeOEvent]
        public EventSignal<TypeOEvent> Other { get; private set; }
    }

    [Fact]
    public void Markers_EmitOnStartCrossingsLoopsAndSelectedLayers()
    {
        Run(scene =>
        {
            var animation = scene.Entities.Create<AnimationWithMarkers>("animation");
            animation.Clip = new AnimationClip { EndFrame = 4, FramesPerSecond = 10, Loop = true,
                Layers = new()
                {
                    new() { Name = "Default", Events = new() { new() { Name = "Footstep", Frame = 0 },
                        new() { Name = "Footstep", Frame = 3 } } },
                    new() { Name = "Alternate", Disabled = true, Events = new() { new() { Name = "Other", Frame = 2 } } }
                } };
            var emitted = new List<string>();
            using var first = animation.Footstep.Subscribe(_ => emitted.Add("Footstep"));
            using var second = animation.Other.Subscribe(_ => emitted.Add("Other"));
            animation.Update(1.0);
            Assert.Equal(new[] { "Footstep", "Footstep", "Footstep", "Footstep", "Footstep" }, emitted);
            emitted.Clear();
            animation.PlayAnimation(new PlayAnimationEvent { Layers = new() { "Alternate" }, StartFrame = 1, Loop = false });
            animation.Update(0.1);
            Assert.Equal(new[] { "Other" }, emitted);
        });
    }

    [Fact]
    public void MarkerCallback_SeekingStopsThePreviousTraversal()
    {
        Run(scene =>
        {
            var animation = scene.Entities.Create<AnimationWithMarkers>("animation");
            animation.Clip = new AnimationClip { EndFrame = 9, FramesPerSecond = 10,
                Layers = new() { new() { Events = new()
                {
                    new() { Name = "Footstep", Frame = 2 }, new() { Name = "Other", Frame = 3 }
                } } } };
            var emitted = new List<string>();
            using var first = animation.Footstep.Subscribe(_ =>
            {
                Assert.Equal(2, animation.CurrentFrame);
                emitted.Add("Footstep");
                animation.Seek(1);
            });
            using var second = animation.Other.Subscribe(_ => emitted.Add("Other"));
            animation.Update(0.5);
            Assert.Equal(new[] { "Footstep" }, emitted);
            Assert.Equal(1, animation.CurrentFrame);
            Assert.True(animation.IsPlaying);
        });
    }

    public sealed class AnimationGame : Game
    {
        public Action<AnimationScene> Verify { get; set; }
        protected override void Initialize()
        {
            base.Initialize();
            Verify(Scenes.SetScene<AnimationScene>());
        }
        protected override void Cleanup() => base.Cleanup();
        public override void Update(double dt) => Exit();
        public override void Draw() { }
    }

    public sealed class AnimationScene : Scene
    {
        protected override void Initialize() => base.Initialize();
        protected override void Cleanup()
        {
            Entities.Clear();
            Entities.ProcessRemovals();
            Drawables.Clear();
        }
        public override void Update(double dt) { }
        public override void Draw() { }
        public override void OnEnter(Scene from) { }
        public override void OnExit(Scene to) { }
    }

    public sealed class PoseDrawable : Drawable
    {
        [TypeOProperty]
        public Vec2 Position { get; set; }
        [TypeOProperty]
        public Color Color { get; set; }
        [TypeOProperty]
        public string Label { get; set; } = "";
        public int DrawCount { get; private set; }
        protected override void Initialize() { }
        protected override void Cleanup() { }
        public override void Draw(ICanvas canvas) => DrawCount++;
    }

    public interface IInterfacePose
    {
        [TypeOProperty]
        int Amount { get; set; }
    }

    public sealed class InterfacePoseDrawable : Drawable, IInterfacePose
    {
        public int Amount { get; set; }
        protected override void Initialize() { }
        protected override void Cleanup() { }
        public override void Draw(ICanvas canvas) { }
    }

    public sealed class PoseEntity : Entity
    {
        [TypeOProperty]
        public int Amount { get; set; }
    }

    public sealed class PoseData : EntityData
    {
        [TypeOProperty]
        public int Amount { get; set; }
        protected override void Initialize() { }
    }

    public sealed class PoseLogic : Logic
    {
        protected override void Initialize() { }
        protected override void Cleanup() { }
        public override void Update(double dt) { }
    }

    private static AnimationKeyframe Pose(int frame, Vec2 position, Color color, string label, bool interpolate = false) => new()
    {
        Frame = frame, Interpolate = interpolate,
        Values = new()
        {
            ["Position"] = JsonSerializer.SerializeToElement(position, AnimationClip.SerializationOptions),
            ["Color"] = JsonSerializer.SerializeToElement(color, AnimationClip.SerializationOptions),
            ["Label"] = JsonSerializer.SerializeToElement(label)
        }
    };

    private static void Run(Action<AnimationScene> verify)
    {
        var typeO = Assert.IsType<TypeO>(TypeO.Create<AnimationGame>("animation-test"));
        ((AnimationGame)typeO.Context.Game).Verify = verify;
        typeO.Start();
    }

    [Fact]
    public void LayerVisibility_GatesDrawingPickingAndDescendantsWithoutChangingHidden()
    {
        Run(scene =>
        {
            var animation = scene.Entities.Create<AnimationEntity>("animation");
            var first = animation.Drawables.Create<PoseDrawable>("first");
            var second = animation.Drawables.Create<PoseDrawable>("second");
            var shared = animation.Drawables.Create<PoseDrawable>("shared");
            var unlayered = animation.Drawables.Create<PoseDrawable>("unlayered");
            var branch = animation.Entities.Create<PoseEntity>("branch");
            var nested = branch.Drawables.Create<PoseDrawable>("nested");
            var unrelated = scene.Drawables.Create<PoseDrawable>("unrelated");
            animation.Clip = new AnimationClip { Layers = new()
            {
                new() { Name = "First", Targets = new()
                {
                    new() { TargetId = first.ID }, new() { TargetId = shared.ID }, new() { TargetId = branch.ID }
                } },
                new() { Name = "Second", Disabled = true, Targets = new()
                {
                    new() { TargetId = second.ID }, new() { TargetId = shared.ID }
                } }
            } };
            var overlay = new Debug2DDrawable
            {
                TypeOObject = first, Component = new Component(), Size = new Vec2(10, 10)
            };
            scene.DrawStack.Draw(null);
            scene.DrawStack.Draw(null);
            Assert.Equal(new[] { 1, 0, 1, 0, 1, 1 },
                new[] { first.DrawCount, second.DrawCount, shared.DrawCount, unlayered.DrawCount, nested.DrawCount, unrelated.DrawCount });
            Assert.Same(overlay, SelectionController2DDrawable.PickTopMost(new[] { overlay }, new Vec2(5, 5)));
            var saved = animation.Clip.Copy();
            saved.SetActiveLayer(1);
            animation.Clip = saved;
            scene.DrawStack.Draw(null);
            Assert.Equal(new[] { 1, 1, 2, 0, 1 },
                new[] { first.DrawCount, second.DrawCount, shared.DrawCount, unlayered.DrawCount, nested.DrawCount });
            Assert.Null(SelectionController2DDrawable.PickTopMost(new[] { overlay }, new Vec2(5, 5)));
            Assert.False(first.Hidden);
            Assert.False(unlayered.Hidden);
            animation.PlayAnimation(new PlayAnimationEvent { Layers = new() { "First" } });
            scene.DrawStack.Draw(null);
            Assert.Equal(2, first.DrawCount);
            Assert.Equal(1, second.DrawCount);
            Assert.Equal(2, nested.DrawCount);
            first.Hidden = true;
            scene.DrawStack.Draw(null);
            Assert.Equal(2, first.DrawCount);
            first.Hidden = false;
            animation.SetPreviewFrame(0);
            scene.DrawStack.Draw(null);
            Assert.Equal(2, first.DrawCount);
            Assert.Equal(2, second.DrawCount);
            animation.SetPreviewFrame(null);
            scene.DrawStack.Draw(null);
            Assert.Equal(3, first.DrawCount);
            Assert.Equal(2, second.DrawCount);
            Assert.Equal(saved.ToJson(), animation.Clip.ToJson());
            animation.Clip = new AnimationClip();
            scene.DrawStack.Draw(null);
            Assert.Equal(3, first.DrawCount);
            Assert.Equal(2, second.DrawCount);
        });
    }

    [Fact]
    public void PlayInput_OverridesLayersStartAndLoopWithoutChangingSavedSettingsOrPreview()
    {
        Run(scene =>
        {
            var animation = scene.Entities.Create<AnimationEntity>("animation");
            var target = animation.Entities.Create<PoseEntity>("target");
            target.Amount = 3;
            AnimationLayer Layer(string name, bool disabled, int amount) => new()
            {
                Name = name, Disabled = disabled,
                Targets = new() { new() { TargetId = "target", Properties = new() { "Amount" } } },
                Keyframes = new() { new() { TargetValues = new()
                {
                    ["target"] = new() { ["Amount"] = JsonSerializer.SerializeToElement(amount) }
                } } }
            };
            animation.Clip = new AnimationClip
            {
                EndFrame = 9, FramesPerSecond = 10, Loop = true,
                Layers = new() { Layer("Default", false, 10), Layer("Alternate", true, 20) }
            };
            var saved = animation.Clip.ToJson();
            var request = new PlayAnimationEvent { Layers = new() { "Alternate" }, StartFrame = 4, Loop = true };
            animation.Events.HandleInput("Play", request);
            Assert.Equal(4, animation.CurrentFrame);
            Assert.Equal(20, target.Amount);
            request.Layers.Clear();
            animation.Update(0.8);
            Assert.Equal(2, animation.CurrentFrame);
            Assert.Equal(20, target.Amount);
            animation.SetPreviewFrame(5);
            Assert.Equal(10, target.Amount);
            animation.SetPreviewFrame(null);
            Assert.Equal(20, target.Amount);
            animation.Events.HandleInput("Play", new PlayAnimationEvent());
            Assert.Equal(0, animation.CurrentFrame);
            Assert.Equal(10, target.Amount);
            animation.Update(2);
            Assert.False(animation.IsPlaying);
            Assert.Equal(9, animation.CurrentFrame);
            Assert.Equal(saved, animation.Clip.ToJson());
            animation.Events.HandleInput("Play", new PlayAnimationEvent { Layers = new() { "Default", "Alternate" } });
            Assert.Equal(20, target.Amount);
        });
    }

    [Fact]
    public void PlaybackInputs_EmitLifecycleEventsAndRetainTimeWhenPausedOrStopped()
    {
        Run(scene =>
        {
            var animation = scene.Entities.Create<AnimationEntity>("animation");
            animation.AutoPlay = false;
            animation.Clip = new AnimationClip { EndFrame = 9, FramesPerSecond = 10 };
            var events = new List<(string Name, int Frame)>();
            foreach (var name in new[] { "Start", "Stop", "Pause", "Resume", "Loop", "Complete" })
                animation.Events.GetSignal<AnimationFrameEvent>("OnAnimation" + name).Subscribe(evt =>
                {
                    Assert.Same(animation, evt.Sender);
                    events.Add((name, evt.Frame));
                });
            animation.Events.HandleInput("Play", new PlayAnimationEvent { StartFrame = 2 });
            animation.Events.HandleInput("Pause", new TypeOEvent());
            animation.Events.HandleInput("Pause", new TypeOEvent());
            animation.Update(1);
            Assert.Equal(2, animation.CurrentFrame);
            animation.Events.HandleInput("Unpause", new TypeOEvent());
            animation.Update(0.1);
            Assert.Equal(3, animation.CurrentFrame);
            animation.Events.HandleInput("Seek", new AnimationFrameEvent { Frame = 6 });
            animation.Events.HandleInput("Stop", new TypeOEvent());
            animation.Events.HandleInput("Stop", new TypeOEvent());
            animation.Update(1);
            Assert.Equal(6, animation.CurrentFrame);
            animation.Events.HandleInput("Seek", new AnimationFrameEvent { Frame = 7 });
            Assert.False(animation.IsPlaying);
            animation.Play();
            animation.Update(1);
            animation.Update(1);
            Assert.Equal(new[]
            {
                ("Start", 2), ("Pause", 2), ("Resume", 2), ("Stop", 6), ("Start", 7), ("Complete", 9)
            }, events);
            animation.Events.HandleInput("Play", new PlayAnimationEvent { StartFrame = 8, Loop = true });
            animation.Update(0.3);
            Assert.Equal(("Loop", 1), events.Last());
            Assert.True(animation.IsPlaying);
        });
    }

    [Fact]
    public void AutomaticStart_IsObservedAfterWiringAndPreviewDoesNotEmitPlaybackEvents()
    {
        Run(scene =>
        {
            var animation = scene.Entities.Create<AnimationEntity>("animation");
            animation.Clip = new AnimationClip { EndFrame = 3, FramesPerSecond = 10 };
            var starts = 0;
            var completes = 0;
            var pauses = 0;
            animation.OnAnimationStart.Subscribe(_ => starts++);
            animation.OnAnimationComplete.Subscribe(_ => completes++);
            animation.OnAnimationPause.Subscribe(_ => pauses++);
            animation.PrepareAnimation();
            animation.SetPreviewFrame(2);
            animation.Pause = true;
            animation.Pause = false;
            animation.Update(1);
            Assert.Equal(0, starts);
            Assert.Equal(0, pauses);
            animation.SetPreviewFrame(null);
            animation.Update(0);
            Assert.Equal(1, starts);
            animation.PrepareAnimation();
            animation.Update(1);
            animation.Update(1);
            Assert.Equal(1, starts);
            Assert.Equal(1, completes);
        });
    }

    [Fact]
    public void InvalidPlayRequests_DoNotChangeActivePlayback()
    {
        Run(scene =>
        {
            var animation = scene.Entities.Create<AnimationEntity>("animation");
            animation.Clip = new AnimationClip { EndFrame = 9, FramesPerSecond = 10, Loop = true };
            animation.Events.HandleInput("Play", new PlayAnimationEvent { StartFrame = 4, Loop = true });
            var starts = 0;
            animation.OnAnimationStart.Subscribe(_ => starts++);
            foreach (var request in new[]
            {
                new PlayAnimationEvent { StartFrame = -1 },
                new PlayAnimationEvent { StartFrame = 10 },
                new PlayAnimationEvent { Layers = new() { "missing" } },
                new PlayAnimationEvent { Layers = null }
            })
                Assert.ThrowsAny<ArgumentException>(() => animation.Events.HandleInput("Play", request));
            Assert.Equal(4, animation.CurrentFrame);
            Assert.Equal(0, starts);
            animation.Update(0.8);
            Assert.Equal(2, animation.CurrentFrame);
            Assert.True(animation.IsPlaying);
        });
    }

    [Fact]
    public void StartSubscriber_CanStopPlaybackWithoutTimeAdvancingOrCompleting()
    {
        Run(scene =>
        {
            var animation = scene.Entities.Create<AnimationEntity>("animation");
            animation.Clip = new AnimationClip { EndFrame = 3 };
            var stops = 0;
            var completes = 0;
            animation.OnAnimationStart.Subscribe(_ => animation.Events.HandleInput("Stop", new TypeOEvent()));
            animation.OnAnimationStop.Subscribe(_ => stops++);
            animation.OnAnimationComplete.Subscribe(_ => completes++);
            animation.Update(1);
            Assert.False(animation.IsPlaying);
            Assert.Equal(0, animation.CurrentFrame);
            Assert.Equal(1, stops);
            Assert.Equal(0, completes);
        });
    }

    [Fact]
    public void PlaybackInputs_BeforePreparationAreNotOverriddenByAutoPlay()
    {
        Run(scene =>
        {
            var stopped = scene.Entities.Create<AnimationEntity>("stopped");
            stopped.Events.HandleInput("Stop", new TypeOEvent());
            stopped.PrepareAnimation();
            Assert.False(stopped.IsPlaying);
            var started = scene.Entities.Create<AnimationEntity>("started");
            started.AutoPlay = false;
            var starts = 0;
            started.OnAnimationStart.Subscribe(_ => starts++);
            started.Events.HandleInput("Play", new PlayAnimationEvent { StartFrame = 2 });
            started.PrepareAnimation();
            Assert.True(started.IsPlaying);
            Assert.Equal(0, starts);
            started.Update(0);
            Assert.Equal(2, started.CurrentFrame);
            Assert.Equal(1, starts);
        });
    }

    [Fact]
    public void Layers_AnimateMultipleChildKindsAndBlendOverlapsWithoutChangingDrawOrder()
    {
        Run(scene =>
        {
            var animation = scene.Entities.Create<AnimationEntity>("animation");
            var shape = animation.Drawables.Create<PoseDrawable>("shape");
            shape.Position = new Vec2(3, 4);
            shape.Label = "base";
            shape.DrawOrder = 17;
            var entity = animation.Entities.Create<PoseEntity>("entity");
            entity.Amount = 4;
            var data = animation.CreateData<PoseData>("data");
            data.Amount = 5;
            var logic = animation.Logics.Create<PoseLogic>(id: "logic");
            var lower = new AnimationLayer
            {
                Targets = new()
                {
                    new() { TargetId = "shape", Properties = new() { "Position", "Label" } },
                    new() { TargetId = "entity", Properties = new() { "Amount" } },
                    new() { TargetId = "data", Properties = new() { "Amount" } },
                    new() { TargetId = "logic", Properties = new() { "Pause" } }
                },
                Keyframes = new() { new() { Frame = 5, TargetValues = new()
                {
                    ["shape"] = new() { ["Position"] = JsonSerializer.SerializeToElement(new Vec2(10, 20)),
                        ["Label"] = JsonSerializer.SerializeToElement("lower"),
                        ["Color"] = JsonSerializer.SerializeToElement(Color.White, AnimationClip.SerializationOptions) },
                    ["entity"] = new() { ["Amount"] = JsonSerializer.SerializeToElement(10) },
                    ["data"] = new() { ["Amount"] = JsonSerializer.SerializeToElement(15) },
                    ["logic"] = new() { ["Pause"] = JsonSerializer.SerializeToElement(true) }
                } } }
            };
            var upper = new AnimationLayer
            {
                Blend = true, Weight = 0.25,
                Targets = new() { new() { TargetId = "shape", Properties = new() { "Position", "Label" } } },
                Keyframes = new() { new() { Frame = 5, TargetValues = new()
                {
                    ["shape"] = new() { ["Position"] = JsonSerializer.SerializeToElement(new Vec2(30, 40)),
                        ["Label"] = JsonSerializer.SerializeToElement("upper") }
                } } }
            };
            var clip = new AnimationClip { Layers = new() { lower, upper } };
            animation.Clip = clip;
            animation.Seek(0);
            Assert.Equal(new Vec2(3, 4), shape.Position);
            Assert.Equal("base", shape.Label);
            Assert.Equal(4, entity.Amount);
            animation.Seek(5);
            Assert.Equal(new Vec2(15, 25), shape.Position);
            Assert.Equal("lower", shape.Label);
            Assert.Equal(10, entity.Amount);
            Assert.Equal(15, data.Amount);
            Assert.True(logic.Pause);
            Assert.Equal(17, shape.DrawOrder);
            upper.Weight = 0.5;
            animation.Clip = clip;
            Assert.Equal(new Vec2(20, 30), shape.Position);
            Assert.Equal("upper", shape.Label);
            upper.Blend = false;
            animation.Clip = clip;
            Assert.Equal(new Vec2(30, 40), shape.Position);
            clip.Layers.Reverse();
            animation.Clip = clip;
            Assert.Equal(new Vec2(10, 20), shape.Position);
            animation.Seek(0);
            Assert.Equal(new Vec2(3, 4), shape.Position);
            Assert.Equal("base", shape.Label);
            Assert.Equal(4, entity.Amount);
            Assert.Equal(5, data.Amount);
            Assert.False(logic.Pause);
            animation.SetPreviewBaseValue(shape, "Position", new Vec2(6, 7));
            animation.Seek(5);
            animation.Seek(0);
            Assert.Equal(new Vec2(6, 7), shape.Position);
            animation.Clip = new AnimationClip();
            Assert.Equal(17, shape.DrawOrder);
        });
    }

    [Fact]
    public void DisabledLayers_RestoreBaseValuesWithoutOverwritingHiddenSettings()
    {
        Run(scene =>
        {
            var animation = scene.Entities.Create<AnimationEntity>("animation");
            var shape = animation.Drawables.Create<PoseDrawable>("shape");
            shape.Position = new Vec2(3, 4);
            var clip = new AnimationClip
            {
                Layers = new()
                {
                    new() { TargetId = "shape", Keyframes = new() { Pose(0, new Vec2(10, 20), Color.White, "lower") } },
                    new() { TargetId = "shape", Blend = true, Weight = 0.5,
                        Keyframes = new() { Pose(0, new Vec2(30, 40), Color.White, "upper") } }
                }
            };
            animation.Clip = clip;
            Assert.Equal(new Vec2(20, 30), shape.Position);
            clip.Layers[1].Disabled = true;
            animation.Clip = clip;
            Assert.Equal(new Vec2(10, 20), shape.Position);
            clip.Layers[0].Disabled = true;
            var restored = AnimationClip.FromJson(clip.ToJson());
            Assert.All(restored.Layers, layer => Assert.True(layer.Disabled));
            animation.Clip = restored;
            animation.Seek(10);
            animation.Update(0.1);
            Assert.Equal(new Vec2(3, 4), shape.Position);
            Assert.False(shape.Hidden);
            animation.SetPreviewBaseValue(shape, "Position", new Vec2(6, 7));
            clip.Layers[1].Disabled = false;
            animation.Clip = clip;
            Assert.Equal(new Vec2(30, 40), shape.Position);
            clip.Layers[1].Disabled = true;
            animation.Clip = clip;
            Assert.Equal(new Vec2(6, 7), shape.Position);
            Assert.False(shape.Hidden);
        });
    }

    [Fact]
    public void Poses_HoldInterpolateAndSeekBackwardWithoutChangingDiscreteValues()
    {
        Run(scene =>
        {
            var animation = scene.Entities.Create<AnimationEntity>("animation");
            var target = animation.Drawables.Create<PoseDrawable>("pose");
            var clip = new AnimationClip
            {
                EndFrame = 20,
                Layers = new() { new() { TargetId = "pose", Keyframes = new()
                {
                    Pose(0, Vec2.Zero, new Color(255, 0, 0, 0), "first"),
                    Pose(10, new Vec2(100, 50), new Color(255, 100, 100, 100), "second")
                } } }
            };
            animation.Clip = clip;
            animation.PrepareAnimation();
            animation.Seek(5);
            Assert.Equal(Vec2.Zero, target.Position);
            clip.Layers[0].Keyframes[0].Interpolate = true;
            animation.Clip = clip;
            animation.PrepareAnimation();
            animation.Seek(5);
            Assert.Equal(new Vec2(50, 25), target.Position);
            Assert.Equal(new Color(255, 50, 50, 50), target.Color);
            Assert.Equal("first", target.Label);
            animation.Seek(10);
            Assert.Equal("second", target.Label);
            animation.Seek(0);
            Assert.Equal(Vec2.Zero, target.Position);
            Assert.Equal("first", target.Label);
            scene.DrawStack.Draw(null);
            scene.DrawStack.Draw(null);
            Assert.Equal(1, target.DrawCount);
            Assert.Same(animation, target.Parent);
            Assert.Same(scene.DrawStack, target.DrawStack);
        });
    }

    [Fact]
    public void Playback_UsesOwningUpdateLoopAndPreviewSuppressesRuntimeTime()
    {
        Run(scene =>
        {
            var animation = scene.Entities.Create<AnimationEntity>("animation");
            animation.Clip = new AnimationClip { EndFrame = 9, FramesPerSecond = 10, Loop = true };
            animation.PrepareAnimation();
            scene.UpdateLoop.Update(0);
            scene.UpdateLoop.Update(0.35);
            Assert.Equal(3, animation.CurrentFrame);
            animation.SetPreviewFrame(7);
            scene.UpdateLoop.Update(1);
            Assert.Equal(7, animation.CurrentFrame);
            animation.SetPreviewFrame(null);
            scene.UpdateLoop.Update(0.5);
            Assert.Equal(2, animation.CurrentFrame);
            animation.Clip = new AnimationClip { EndFrame = 9, FramesPerSecond = 10 };
            animation.PrepareAnimation();
            animation.Play();
            animation.Update(2);
            Assert.Equal(9, animation.CurrentFrame);
            Assert.False(animation.IsPlaying);
            animation.Play();
            Assert.Equal(0, animation.CurrentFrame);
            animation.Remove();
            scene.Entities.ProcessRemovals();
            Assert.False(animation.Initialized);
            scene.UpdateLoop.Update(0);
        });
    }

    [Fact]
    public void Layers_KeepBaseValuesBeforeFirstPoseAndCleanupDestroysOwnedDrawables()
    {
        Run(scene =>
        {
            var animation = scene.Entities.Create<AnimationEntity>("animation");
            var target = animation.Drawables.Create<PoseDrawable>("pose");
            animation.Clip = new AnimationClip
            {
                Layers = new() { new() { TargetId = "pose", Keyframes = new() { Pose(10, Vec2.Zero, Color.White, "") } } }
            };
            animation.PrepareAnimation();
            animation.Seek(0);
            scene.DrawStack.Draw(null);
            scene.DrawStack.Draw(null);
            Assert.False(target.Hidden);
            Assert.Equal(1, target.DrawCount);
            animation.Seek(10);
            scene.DrawStack.Draw(null);
            Assert.False(target.Hidden);
            Assert.Equal(2, target.DrawCount);
            target.Hidden = true;
            scene.DrawStack.Draw(null);
            Assert.Equal(2, target.DrawCount);
            animation.Remove();
            scene.Entities.ProcessRemovals();
            Assert.False(target.Initialized);
            Assert.Empty(animation.Drawables.Get<Drawable>());
        });
    }

    [Fact]
    public void ClipSerialization_PreservesPosesAndRejectsDuplicateFramesAndMissingTargets()
    {
        var clip = new AnimationClip
        {
            Layers = new() { new() { TargetId = "shape", Keyframes = new() { Pose(0, new Vec2(3, 4), Color.White, "pose") } } }
        };
        var restored = AnimationClip.FromJson(clip.ToJson());
        Assert.Equal(new Vec2(3, 4), restored.Layers[0].Keyframes[0].Values["Position"]
            .Deserialize<Vec2>(AnimationClip.SerializationOptions));
        clip.Layers[0].Keyframes.Add(Pose(0, Vec2.Zero, Color.White, ""));
        Assert.Throws<InvalidOperationException>(clip.Validate);
        Run(scene =>
        {
            var animation = scene.Entities.Create<AnimationEntity>("animation");
            animation.Clip = restored;
            Assert.Throws<InvalidOperationException>(animation.PrepareAnimation);
        });
    }

    [Fact]
    public void ClipAssignedBeforeChildren_IsPreparedAfterChildInitialization()
    {
        Run(scene =>
        {
            var animation = scene.Entities.Create<AnimationEntity>("animation");
            animation.AutoPlay = false;
            animation.Clip = new AnimationClip
            {
                Layers = new() { new() { TargetId = "pose", Keyframes = new()
                {
                    Pose(0, new Vec2(12, 34), Color.White, "ready")
                } } }
            };
            var target = animation.Drawables.Create<PoseDrawable>("pose");
            animation.PrepareAnimation();
            scene.DrawStack.Draw(null);
            scene.DrawStack.Draw(null);
            Assert.Equal(new Vec2(12, 34), target.Position);
            Assert.Equal(1, target.DrawCount);
            Assert.False(animation.IsPlaying);
        });
    }

    [Fact]
    public void Layers_ControlVisibilityWithoutChangingDrawOrderOrHiddenSettings()
    {
        Run(scene =>
        {
            var animation = scene.Entities.Create<AnimationEntity>("animation");
            var first = animation.Drawables.Create<PoseDrawable>("first");
            var second = animation.Drawables.Create<PoseDrawable>("second");
            var unlayered = animation.Drawables.Create<PoseDrawable>("unlayered");
            first.DrawOrder = 7;
            second.DrawOrder = 9;
            unlayered.DrawOrder = 12;
            animation.Clip = new AnimationClip { Layers = new()
            {
                new() { TargetId = "second" },
                new() { TargetId = "first", Keyframes = new() { Pose(10, Vec2.Zero, Color.White, "") } }
            } };
            Assert.False(first.Hidden);
            Assert.False(second.Hidden);
            Assert.False(unlayered.Hidden);
            scene.DrawStack.Draw(null);
            scene.DrawStack.Draw(null);
            Assert.Equal(1, first.DrawCount);
            Assert.Equal(1, second.DrawCount);
            Assert.Equal(0, unlayered.DrawCount);
            animation.Seek(10);
            scene.DrawStack.Draw(null);
            Assert.Equal(2, first.DrawCount);
            Assert.Equal(new Drawable[] { first, second, unlayered }, scene.DrawStack.GetDrawablesInDrawOrder());
            animation.Seek(0);
            animation.Clip = new AnimationClip();
            scene.DrawStack.Draw(null);
            Assert.Equal(2, first.DrawCount);
            Assert.False(first.Hidden);
            Assert.Equal(7, first.DrawOrder);
            Assert.Equal(9, second.DrawOrder);
            Assert.Equal(12, unlayered.DrawOrder);
        });
    }

    [Fact]
    public void LegacyDrawOrderPose_DoesNotOverrideLayersAndInterfacePropertiesRemainAnimatable()
    {
        Run(scene =>
        {
            var animation = scene.Entities.Create<AnimationEntity>("animation");
            var texture = animation.Drawables.Create<DrawableTexture>("texture");
            var other = animation.Drawables.Create<InterfacePoseDrawable>("other");
            animation.Clip = AnimationClip.FromJson(new AnimationClip { Layers = new()
            {
                new() { TargetId = "texture", Keyframes = new()
                {
                    new() { Values = new()
                    {
                        ["DrawOrder"] = JsonSerializer.SerializeToElement(99),
                        ["Position"] = JsonSerializer.SerializeToElement(new Vec2(12, 34), AnimationClip.SerializationOptions),
                        ["Hidden"] = JsonSerializer.SerializeToElement(true)
                    } }
                } },
                new() { TargetId = "other", Keyframes = new()
                {
                    new() { Values = new() { ["Amount"] = JsonSerializer.SerializeToElement(7) } }
                } }
            } }.ToJson());
            Assert.Equal(new Vec2(12, 34), texture.Position);
            Assert.True(texture.Hidden);
            Assert.Equal(0, texture.DrawOrder);
            Assert.Equal(0, other.DrawOrder);
            Assert.Equal(7, other.Amount);
            animation.Seek(1);
            Assert.Equal(0, texture.DrawOrder);
            animation.Clip = new AnimationClip { Layers = new()
            {
                new() { Targets = new() { new() { TargetId = "texture", Properties = new() { "DrawOrder" } } },
                    Keyframes = new() { new() { TargetValues = new()
                    {
                        ["texture"] = new() { ["DrawOrder"] = JsonSerializer.SerializeToElement(4) }
                    } } } }
            } };
            Assert.Equal(4, texture.DrawOrder);
        });
    }
}
