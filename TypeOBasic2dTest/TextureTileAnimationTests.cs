using System.Reflection;
using System.Runtime.InteropServices;
using System.Text.Json;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Input.Raw;
using Avalonia.Interactivity;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.Threading;
using Avalonia.VisualTree;
using TypeD.Models.Data;
using TypeD.Models.Data.Hooks;
using TypeD.Models.Data.SaveContexts;
using TypeD.Models.Data.SettingContexts;
using TypeD.Models.Interfaces;
using TypeDBasic2d.Components;
using TypeDBasic2d.Models;
using TypeDBasic2d.Models.Data;
using TypeDBasic2d.View.Dialogs;
using TypeDCore.Components;
using TypeDCore.Models.Data.Hooks;
using TypeDCore.View.Panels;
using TypeDCore.ViewModel.Panels;
using TypeOEngine.Typedeaf.Core.Entities.Drawables;
using TypeOEngine.Typedeaf.Core.Engine;
using TypeOEngine.Typedeaf.TypeOBasic2d.Entities.Drawables;

namespace TypeOBasic2dTest;

public class TileDialogTestApp
{
    public static AppBuilder BuildAvaloniaApp() => AppBuilder.Configure<Application>().UseSkia()
        .UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false });
}

[Collection("EditorStaticResources")]
public class TextureTileAnimationTests
{
    [Theory]
    [InlineData(12, new[] { 10, 12, 14 }, 15)]
    [InlineData(10, new[] { 10, 13, 15 }, 17)]
    public void Sequence_UsesSpriteStartingTileAndExistingTimelineRate(int fps, int[] keys, int end)
    {
        var sequence = new TextureTileSequence(8, 8, 1, 3, fps);
        var size = new PixelSize(25, 17);
        var frames = sequence.CreateFrames(Array.Empty<AnimationKeyframe>(), size, 24, 10);
        Assert.Equal(end, sequence.Validate(size, 24, 10));
        Assert.Equal(keys, frames.Keys);
        Assert.Equal(new[] { 1, 2, 3 }, frames.Values.Select(values => values["CurrentFrame"].GetInt32()));
        for (var offset = 0; offset < sequence.DurationFrames(24); offset++)
        {
            var displayed = frames.Last(frame => frame.Key <= 10 + offset).Value["CurrentFrame"].GetInt32();
            Assert.Equal(displayed, sequence.FrameAtOffset(offset, 24));
        }
        Assert.Equal(new Rect(0, 8, 8, 8), sequence.SourceRectangle(3, size));
    }

    [Theory]
    [InlineData(0, 8, 0, 1, 12, 0)]
    [InlineData(8, 8, 5, 2, 12, 0)]
    [InlineData(8, 8, 0, 1, 25, 0)]
    [InlineData(8, 8, 0, 2, 12, 36000)]
    public void Sequence_RejectsInvalidSettings(int width, int height, int start, int count, int fps, int insertion)
    {
        var sequence = new TextureTileSequence(width, height, start, count, fps);
        Assert.Throws<ArgumentException>(() => sequence.Validate(new PixelSize(24, 16), 24, insertion));
    }

    [Fact]
    public void Sequence_MergesIntermediateKeysAndAddsHoldsWithoutChangingSharedInterpolation()
    {
        var sequence = new TextureTileSequence(8, 8, 1, 3, 6);
        var poses = new[] { new AnimationKeyframe { Frame = 10, Interpolate = true }, new AnimationKeyframe { Frame = 14, Interpolate = true } };
        var frames = sequence.CreateFrames(poses, new PixelSize(24, 16), 24, 10);
        Assert.Equal(new[] { 10, 13, 14, 17, 18 }, frames.Keys);
        Assert.Equal(1, frames[13]["CurrentFrame"].GetInt32());
        Assert.Equal(2, frames[17]["CurrentFrame"].GetInt32());
        Assert.All(poses, pose => Assert.True(pose.Interpolate));
        poses[1].Frame = 11;
        poses[1].Locked = true;
        Assert.Throws<InvalidOperationException>(() => sequence.CreateFrames(poses, new PixelSize(24, 16), 24, 10));
    }

    [Fact]
    public void GeneratedSequence_HoldsTilesWhileOtherChildInterpolationContinuesAtRuntime()
    {
        var sprite = new Component();
        sprite.Properties.Add(new Property { Name = "ID", Type = typeof(string), Value = "sprite" });
        foreach (var name in new[] { "TileWidth", "TileHeight", "CurrentFrame" })
            sprite.Properties.Add(new Property { Name = name, Type = typeof(int), Value = 0 });
        var clip = new AnimationClip { EndFrame = 11, Layers = new()
        {
            new() { Targets = new()
            {
                new() { TargetId = "sprite", Properties = new() },
                new() { TargetId = "other", Properties = new() { "Amount" } }
            }, Keyframes = new()
            {
                new() { Frame = 0, Interpolate = true, TargetValues = new()
                {
                    ["other"] = new() { ["Amount"] = JsonSerializer.SerializeToElement(0) }
                } },
                new() { Frame = 8, TargetValues = new()
                {
                    ["other"] = new() { ["Amount"] = JsonSerializer.SerializeToElement(8) }
                } }
            } }
        } };
        var model = new TimelinePanelViewModel();
        model.LoadClip(clip, new Dictionary<string, Component> { ["sprite"] = sprite });
        var sequence = new TextureTileSequence(8, 8, 0, 3, 6);
        model.MergeTargetKeyframes(model.SelectedLayer, model.SelectedLayerTarget,
            sequence.CreateFrames(clip.Layers[0].Keyframes, new PixelSize(24, 8), 24, 0), 11);
        var typeO = Assert.IsType<TypeO>(TypeO.Create<AnimationEntityTests.AnimationGame>("tile-sequence-test"));
        ((AnimationEntityTests.AnimationGame)typeO.Context.Game).Verify = scene =>
        {
            var animation = scene.Entities.Create<TypeOEngine.Typedeaf.TypeOBasic2d.Entities.AnimationEntity>();
            var texture = animation.Drawables.Create<DrawableTexture>("sprite");
            var other = animation.Entities.Create<AnimationEntityTests.PoseEntity>("other");
            animation.Clip = model.ExportClip();
            animation.PrepareAnimation();
            for (var frame = 0; frame <= 11; frame++)
            {
                animation.Seek(frame);
                Assert.Equal(frame / 4, texture.CurrentFrame);
                Assert.Equal(Math.Min(frame, 8), other.Amount);
                Assert.Equal(8, texture.TileWidth);
                Assert.Equal(8, texture.TileHeight);
            }
        };
        typeO.Start();
    }

    [Fact]
    public async Task Dialog_PreviewsWithoutEditingConfirmsOneUndoAndCleansUp()
    {
        using var session = HeadlessUnitTestSession.StartNew(typeof(TileDialogTestApp));
        await session.Dispatch(() =>
        {
            Application.Current.Styles.Add(new Avalonia.Themes.Fluent.FluentTheme());
            var folder = Path.Combine(Path.GetTempPath(), $"typeo-tile-dialog-{Guid.NewGuid():N}");
            var content = Path.Combine(folder, "content");
            Directory.CreateDirectory(content);
            var path = Path.Combine(content, "sheet.png");
            using (var bitmap = new WriteableBitmap(new PixelSize(16, 8), new Vector(96, 96), PixelFormat.Bgra8888, AlphaFormat.Opaque))
            {
                using (var buffer = bitmap.Lock())
                    for (var y = 0; y < 8; y++)
                        for (var x = 0; x < 16; x++)
                            Marshal.WriteInt32(buffer.Address, y * buffer.RowBytes + x * 4, x < 8 ? unchecked((int)0xFFFF0000) : unchecked((int)0xFF0000FF));
                bitmap.Save(path);
            }
            var projectData = Activator.CreateInstance(typeof(Project).Assembly.GetType("TypeD.Models.DTO.ProjectDTO", true));
            var project = (Project)Activator.CreateInstance(typeof(Project), BindingFlags.Instance | BindingFlags.NonPublic,
                null, new[] { folder, projectData }, null);
            var animation = new Component
            {
                ClassName = "Animation", BaseInheritedComponent = Basic2dComponent.AnimationEntityComponent()
            };
            var clipProperty = new Property { Name = "Clip", Type = typeof(AnimationClip), Value = new AnimationClip { EndFrame = 2 } };
            animation.Properties.Add(clipProperty);
            var child = new Component { ClassName = "Sprite", BaseInheritedComponent = Basic2dComponent.DrawableTextureComponent() };
            child.Properties.Add(new Property { Name = "ID", Type = typeof(string), Value = "sprite" });
            child.Properties.Add(new Property { Name = "Texture", Type = typeof(TypeOEngine.Typedeaf.Core.Engine.Contents.Texture), Value = "sheet.png" });
            foreach (var name in new[] { "TileWidth", "TileHeight", "CurrentFrame" })
                child.Properties.Add(new Property { Name = name, Type = typeof(int), Value = name == "CurrentFrame" ? 0 : 8 });
            animation.Children.Add(child);
            typeof(Component).GetProperty(nameof(Component.ParentComponent)).SetValue(child, animation);
            var assembly = typeof(Component).Assembly;
            var hooks = (IHookModel)Activator.CreateInstance(assembly.GetType("TypeD.Models.HookModel", true));
            var registry = (IEditorCommandRegistry)Activator.CreateInstance(assembly.GetType("TypeD.Models.EditorCommandRegistry", true));
            var selection = (INodeSelectionModel)Activator.CreateInstance(assembly.GetType("TypeD.Models.NodeSelectionModel", true));
            var history = (ICommandHistoryModel)Activator.CreateInstance(assembly.GetType("TypeD.Models.CommandHistoryModel", true));
            var saves = new ComponentSaveContext { Components = new List<Component> { animation } };
            var errors = new List<string>();
            var settings = new MainWindowSettingContext();
            var resources = Proxy<IResourceModel>((method, _) =>
            {
                var type = method.GetGenericArguments()[0];
                if (type == typeof(IHookModel)) return hooks;
                if (type == typeof(IEditorCommandRegistry)) return registry;
                if (type == typeof(INodeSelectionModel)) return selection;
                if (type == typeof(ICommandHistoryModel)) return history;
                if (type == typeof(ISettingModel)) return Proxy<ISettingModel>((_, _) => settings);
                if (type == typeof(ISaveModel)) return Proxy<ISaveModel>((method, _) =>
                    method.Name == nameof(ISaveModel.GetSaveContext) ? saves : method.ReturnType == typeof(bool) ? false : null);
                if (type == typeof(IProjectModel)) return Proxy<IProjectModel>((_, _) => null);
                if (type == typeof(ILogModel)) return Proxy<ILogModel>((method, args) =>
                {
                    if (method.Name == nameof(ILogModel.Log)) errors.Add(args[0]?.ToString());
                    return null;
                });
                throw new InvalidOperationException(type.Name);
            });
            registry.Init(resources);
            selection.Init(resources);
            using var selectionLifetime = (IDisposable)selection;
            using var changeProperty = (IDisposable)Activator.CreateInstance(typeof(CoreComponent).Assembly.GetType(
                "TypeDCore.Commands.ChangePropertyCommand", true), new object[] { resources });
            hooks.Shoot(new ComponentFocusHook { Project = project, Component = animation, Root = true });
            using var panel = new TimelinePanel(project, resources);
            using var integration = new TextureAnimationTimeline(project, resources);
            var window = new Window { Width = 1100, Height = 520, Content = panel };
            window.Show();
            void Layout() { Dispatcher.UIThread.RunJobs(); window.UpdateLayout(); }
            T Find<T>(Window dialog, string name) where T : Control =>
                dialog.GetVisualDescendants().OfType<T>().Single(control => control.Name == name);
            void Click(Window dialog, string name)
            {
                Find<Button>(dialog, name).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Layout();
            }
            var model = Assert.IsType<TimelinePanelViewModel>(panel.DataContext);
            model.AddLayer();
            model.SelectedTarget = child;
            model.AddTarget();
            model.CurrentFrame = 2;
            Layout();
            TextureTileAnimationDialog Open()
            {
                Layout();
                var row = panel.GetVisualDescendants().OfType<Border>()
                    .Single(border => ReferenceEquals(border.DataContext, model.SelectedLayerTarget) && border.ContextMenu != null);
                var point = row.TranslatePoint(new Point(8, 8), window).Value;
                window.MouseMove(point, RawInputModifiers.None);
                window.MouseDown(point, MouseButton.Right, RawInputModifiers.None);
                window.MouseUp(point, MouseButton.Right, RawInputModifiers.None);
                var item = Assert.Single(row.ContextMenu.Items.OfType<MenuItem>(), item => Equals(item.Header, "Generate tile animation..."));
                Assert.True(item.IsEnabled);
                item.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
                row.ContextMenu.Close();
                Layout();
                return Assert.IsType<TextureTileAnimationDialog>(Assert.Single(window.OwnedWindows));
            }
            try
            {
                var before = model.ExportClip().ToJson();
                var dialog = Open();
                Find<NumericUpDown>(dialog, "TileFrameCountInput").Value = 3;
                Assert.False(Find<Button>(dialog, "ConfirmTileAnimation").IsEnabled);
                Assert.Contains("full tiles", Find<TextBlock>(dialog, "TileAnimationError").Text);
                Find<NumericUpDown>(dialog, "TileFrameCountInput").Value = 2;
                Find<NumericUpDown>(dialog, "TileFpsInput").Value = 12;
                dialog.StopPreview();
                dialog.AdvancePreview(0);
                int PreviewPixel()
                {
                    Dispatcher.UIThread.RunJobs();
                    dialog.UpdateLayout();
                    using var rendered = dialog.CaptureRenderedFrame();
                    using var buffer = rendered.Lock();
                    var preview = Find<Control>(dialog, "TileAnimationPreview");
                    var point = preview.TranslatePoint(new Point(preview.Bounds.Width / 2, preview.Bounds.Height / 2), dialog).Value * dialog.RenderScaling;
                    var pixel = Marshal.ReadInt32(buffer.Address, (int)point.Y * buffer.RowBytes + (int)point.X * 4);
                    return buffer.Format == PixelFormat.Rgba8888
                        ? ((pixel & 0xFF) << 16) | (pixel & 0xFF00) | ((pixel >> 16) & 0xFF)
                        : pixel & 0xFFFFFF;
                }
                Assert.Equal(0xFF0000, PreviewPixel());
                dialog.AdvancePreview(2.0 / 24);
                Assert.Equal(0x0000FF, PreviewPixel());
                Assert.Equal(before, model.ExportClip().ToJson());
                Click(dialog, "CancelTileAnimation");
                Assert.Equal(before, model.ExportClip().ToJson());
                dialog.AdvancePreview(0);
                var textureProperty = child.Properties.Single(property => property.Name == "Texture");
                textureProperty.Value = "missing.png";
                dialog = Open();
                Assert.False(Find<Button>(dialog, "ConfirmTileAnimation").IsEnabled);
                Assert.NotEmpty(Find<TextBlock>(dialog, "TileAnimationError").Text);
                Click(dialog, "CancelTileAnimation");
                Assert.Contains("missing.png", Assert.Single(errors));
                errors.Clear();
                textureProperty.Value = "sheet.png";
                dialog = Open();
                Find<NumericUpDown>(dialog, "TileFrameCountInput").Value = 2;
                Find<NumericUpDown>(dialog, "TileFpsInput").Value = 12;
                Assert.True(Find<Button>(dialog, "ConfirmTileAnimation").IsEnabled);
                Click(dialog, "ConfirmTileAnimation");
                Assert.Empty(window.OwnedWindows);
                Assert.Equal(new[] { 2, 4 }, model.SelectedLayer.Keyframes);
                Assert.Equal(5, model.EndFrame);
                Assert.Equal(24, model.FramesPerSecond);
                var saved = Assert.IsType<AnimationClip>(clipProperty.Value);
                Assert.Equal(1, saved.Layers[0].Keyframes[1].TargetValues["sprite"]["CurrentFrame"].GetInt32());
                Assert.True(history.Undo());
                Assert.Equal(before, model.ExportClip().ToJson());
                Assert.True(history.Redo());
                Assert.Equal(new[] { 2, 4 }, model.SelectedLayer.Keyframes);
                dialog = Open();
                integration.Dispose();
                Assert.Empty(window.OwnedWindows);
                Assert.Empty(hooks.Shoot(new TimelineChildContextMenuHook
                {
                    Project = project, Target = model.SelectedLayerTarget
                }).Items);
                Assert.Empty(errors);
            }
            finally
            {
                window.Close();
                File.Delete(path);
                Directory.Delete(content);
                Directory.Delete(folder);
            }
        }, CancellationToken.None);
    }

    private static T Proxy<T>(Func<MethodInfo, object[], object> handler) where T : class
    {
        var proxy = DispatchProxy.Create<T, AnimationComponentTests.CallbackProxy>();
        ((AnimationComponentTests.CallbackProxy)(object)proxy).Callback = handler;
        return proxy;
    }
}
