using System.Reflection;
using System.Text.Json;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using TypeD.Helpers;
using TypeD.Commands;
using TypeD.Models.Data.Hooks;
using TypeD.Models.Data.SaveContexts;
using TypeD.Models.Data;
using TypeD.Models.Data.PropertyDefinitions;
using TypeD.Models.Interfaces;
using TypeD.ViewModel;
using TypeDBasic2d.Code.Entity;
using TypeDBasic2d.Components;
using TypeDBasic2d;
using TypeDCore.Components;
using TypeDCore.Models.Data.Hooks;
using TypeDCore.Models.Data.PropertyDefinitions;
using TypeOEngine.Typedeaf.Core.Engine;
using TypeOEngine.Typedeaf.Core.Engine.Events;
using TypeOEngine.Typedeaf.Core.Entities.Drawables;
using TypeOEngine.Typedeaf.Core.Entities.Interfaces;
using TypeOEngine.Typedeaf.TypeOBasic2d.Entities;
using TypeOEngine.Typedeaf.TypeOBasic2d.Engine.Events;

namespace TypeOBasic2dTest;

[Collection("EditorStaticResources")]
public class AnimationComponentTests
{
    [Fact]
    public void ExplorerActiveLayer_ChangesOnlySelectedInstanceAndSupportsOneUndo()
    {
        var project = (Project)System.Runtime.CompilerServices.RuntimeHelpers.GetUninitializedObject(typeof(Project));
        var owner = new Component { ClassName = "Owner", Namespace = "Game", Template = new Entity2dComponentTemplate() };
        var animation = new Component { BaseInheritedComponent = Basic2dComponent.AnimationEntityComponent() };
        typeof(Component).GetProperty(nameof(Component.ParentComponent)).SetValue(animation, owner);
        owner.Children.Add(animation);
        var original = new AnimationClip { EndFrame = 20, FramesPerSecond = 10, Loop = true, Layers = new()
        {
            new() { Name = "Idle", Blend = true, Weight = 0.3 },
            new() { Name = "Run" }, new() { Name = "Jump", Disabled = true }
        } };
        var property = new Property { Name = "Clip", Type = typeof(AnimationClip), Value = original };
        animation.Properties.Add(property);
        var hooks = (IHookModel)Activator.CreateInstance(typeof(Component).Assembly.GetType("TypeD.Models.HookModel", true));
        var history = (ICommandHistoryModel)Activator.CreateInstance(typeof(Component).Assembly.GetType("TypeD.Models.CommandHistoryModel", true));
        var saved = new ComponentSaveContext { Components = new() };
        var errors = new List<string>();
        CustomCommand changeProperty = null;
        var registry = Proxy<IEditorCommandRegistry>((method, args) =>
        {
            if (method.Name == nameof(IEditorCommandRegistry.Register)) return new EmptyRegistration();
            if (method.Name != nameof(IEditorCommandRegistry.Execute)) throw new NotSupportedException(method.Name);
            Assert.Equal("component.change-property", args[0]);
            if (!changeProperty.CanExecute(args[1])) return false;
            changeProperty.Execute(args[1]);
            return true;
        });
        var resources = Proxy<IResourceModel>((method, _) =>
        {
            var service = method.GetGenericArguments()[0];
            if (service == typeof(IEditorCommandRegistry)) return registry;
            if (service == typeof(IHookModel)) return hooks;
            if (service == typeof(ICommandHistoryModel)) return history;
            if (service == typeof(INodeSelectionModel)) return Proxy<INodeSelectionModel>((_, _) => null);
            if (service == typeof(IProjectModel)) return Proxy<IProjectModel>((_, _) => null);
            if (service == typeof(ISaveModel)) return Proxy<ISaveModel>((method, _) =>
                method.Name == nameof(ISaveModel.GetSaveContext) ? saved : null);
            if (service == typeof(ILogModel)) return Proxy<ILogModel>((_, args) => { errors.Add((string)args[0]); return null; });
            throw new NotSupportedException(service.Name);
        });
        changeProperty = (CustomCommand)Activator.CreateInstance(typeof(CoreComponent).Assembly.GetType(
            "TypeDCore.Commands.ChangePropertyCommand", true), new object[] { resources });
        using var registration = (IDisposable)changeProperty;
        var initializer = new TypeDBasic2dInitializer();
        typeof(TypeD.TypeDModuleInitializer).GetProperty(nameof(TypeD.TypeDModuleInitializer.Resources)).SetValue(initializer, resources);
        typeof(TypeDBasic2dInitializer).GetProperty("Project", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(initializer, project);
        var hook = new ComponentContextMenuHook
        {
            Project = project, OpenedComponent = owner, SelectedComponent = animation, Menu = new TypeD.View.Menu()
        };
        initializer.ConfigureAnimationLayers(hook);
        var submenu = Assert.Single(hook.Menu.Items);
        Assert.Equal("_Set active layer", submenu.Name);
        Assert.Equal(new[] { "Idle", "Run", "Jump" }, submenu.Items.Select(item => item.Name));
        submenu.Items[2].Click(null);
        var updated = Assert.IsType<AnimationClip>(property.Value);
        Assert.Equal(new[] { true, true, false }, updated.Layers.Select(layer => layer.Disabled));
        Assert.Equal(new[] { false, false, true }, original.Layers.Select(layer => layer.Disabled));
        Assert.Equal(0.3, updated.Layers[0].Weight);
        Assert.True(updated.Layers[0].Blend);
        Assert.True(updated.Loop);
        Assert.Equal(20, updated.EndFrame);
        Assert.Same(owner, Assert.Single(saved.Components));
        Assert.Single(history.Entries);
        Assert.True(history.Undo());
        Assert.Same(original, property.Value);
        Assert.True(history.Redo());
        Assert.Same(updated, property.Value);
        submenu.Items[0].Click(null);
        Assert.Same(updated, property.Value);
        Assert.Single(errors);
        property.ReadOnly = true;
        hook.Menu = new TypeD.View.Menu();
        initializer.ConfigureAnimationLayers(hook);
        Assert.False(Assert.Single(hook.Menu.Items).IsEnabled);
    }

    [Fact]
    public void PlayPayload_OffersTargetLayerNamesIncludingDisabledLayers()
    {
        var target = new Component { BaseInheritedComponent = Basic2dComponent.AnimationEntityComponent() };
        target.Properties.Add(new Property
        {
            Name = "Clip", Type = typeof(AnimationClip),
            Value = new AnimationClip
            {
                Layers = new()
                {
                    new() { Name = "Idle" }, new() { Name = "Run", Disabled = true },
                    new() { Name = "Idle" }, new() { Name = "run" }, new() { Name = "" }
                }
            }
        });
        var initializer = new TypeDBasic2dInitializer();
        var hook = new EventGraphPayloadPropertyHook
        {
            Target = target, EventType = typeof(PlayAnimationEvent),
            Property = new Property { Name = "Layers", Type = typeof(List<string>), Value = new List<string>() }
        };
        initializer.ConfigureAnimationPayload(hook);
        Assert.Equal(new[] { "Idle", "Run", "run" }, hook.Property.DynamicOptions(null));
        hook.Property = new Property { Name = "StartFrame", Type = typeof(int) };
        initializer.ConfigureAnimationPayload(hook);
        Assert.Null(hook.Property.DynamicOptions);
        hook.Property = new Property { Name = "Layers", Type = typeof(List<string>) };
        hook.Target = new Component { BaseInheritedComponent = Basic2dComponent.Entity2dComponent() };
        initializer.ConfigureAnimationPayload(hook);
        Assert.Null(hook.Property.DynamicOptions);
    }

    [Fact]
    public void AnimationGraph_DiscoversTypedPortsAndGeneratesWorkingPlaybackConnections()
    {
        var root = new Component
        {
            Namespace = "Game", ClassName = "AnimationGraphOwner",
            BaseInheritedComponent = Basic2dComponent.Entity2dComponent(), Template = new Entity2dComponentTemplate()
        };
        var child = new Component
        {
            Namespace = typeof(AnimationEntity).Namespace, ClassName = nameof(AnimationEntity),
            BaseInheritedComponent = Basic2dComponent.AnimationEntityComponent(), Template = new AnimationEntityComponentTemplate()
        };
        child.Properties.Add(new Property { Name = "ID", Type = typeof(string), Value = "animation", ReadOnly = true });
        child.Properties.Add(new Property
        {
            Name = "Clip", Type = typeof(AnimationClip),
            Value = new AnimationClip { EndFrame = 5, FramesPerSecond = 10, Loop = true }
        });
        root.Children.Add(child);
        foreach (var (name, payload) in new[]
        {
            ("Play", typeof(PlayAnimationEvent)), ("Stop", typeof(TypeOEvent)),
            ("Seek", typeof(AnimationFrameEvent)), ("Pause", typeof(TypeOEvent)), ("Unpause", typeof(TypeOEvent))
        })
        {
            root.EventGraph.Emitters.Add(new EventGraphPort { Name = "Request" + name, EventType = payload.FullName });
            root.EventGraph.Connections.Add(new EventConnection
            {
                Source = EventGraph.SelfKey, Signal = "Request" + name, EventType = payload.FullName,
                Target = "animation", Input = name,
                PayloadValues = name == "Play" ? new() { ["StartFrame"] = JsonSerializer.SerializeToElement(2) }
                    : name == "Seek" ? new() { ["Frame"] = JsonSerializer.SerializeToElement(4) } : null
            });
        }
        foreach (var (signal, values) in new (string, Dictionary<string, JsonElement>)[]
        {
            ("RequestRestart", null),
            ("RequestLoop", new()
            {
                ["StartFrame"] = JsonSerializer.SerializeToElement(4),
                ["Loop"] = JsonSerializer.SerializeToElement(true)
            })
        })
        {
            root.EventGraph.Emitters.Add(new EventGraphPort { Name = signal, EventType = typeof(PlayAnimationEvent).FullName });
            root.EventGraph.Connections.Add(new EventConnection
            {
                Source = EventGraph.SelfKey, Signal = signal, EventType = typeof(PlayAnimationEvent).FullName,
                Target = "animation", Input = "Play", PayloadValues = values
            });
        }
        var outputs = new[] { "Start", "Stop", "Pause", "Resume", "Loop", "Complete" };
        foreach (var name in outputs)
            root.EventGraph.Connections.Add(new EventConnection
            {
                Source = "animation", Signal = "OnAnimation" + name,
                EventType = typeof(AnimationFrameEvent).FullName, Handler = "Record" + name
            });
        root.EventGraph.Connections.Add(new EventConnection
        {
            Source = EventGraph.GlobalKey, Signal = "GameStarted", EventType = typeof(GameStartedEvent).FullName,
            Target = "animation", Input = "Play", PayloadValues = new()
            {
                ["Layers"] = JsonSerializer.SerializeToElement(new[] { "Selected" }),
                ["StartFrame"] = JsonSerializer.SerializeToElement(3),
                ["Loop"] = JsonSerializer.SerializeToElement(true)
            }
        });
        var definition = new AnimationClipPropertyDefinition();
        var definitions = new IPropertyDefinition[]
        {
            definition, new StringListPropertyDefinition(), new Int32PropertyDefinition(), new BooleanPropertyDefinition()
        }.ToDictionary(item => item.Type);
        var properties = Proxy<IPropertyModel>((method, args) =>
            method.Name == nameof(IPropertyModel.Get) && definitions.TryGetValue((Type)args[0], out var found) ? found : null);
        var resources = Proxy<IResourceModel>((method, _) =>
            method.GetGenericArguments()[0] == typeof(IPropertyModel) ? properties : null);
        var previous = ViewModelBase.ResourceModel;
        typeof(ViewModelBase).GetProperty(nameof(ViewModelBase.ResourceModel)).SetValue(null, resources);
        try
        {
            var (source, generated) = new TestParentCode(root).GenerateForTest();
            var handlers = "namespace Game { public partial class AnimationGraphOwner { " +
                "public System.Collections.Generic.List<string> Notifications = new(); " +
                string.Join(" ", outputs.Select(name =>
                    $"partial void Record{name}(global::{typeof(AnimationFrameEvent).FullName} e) => Notifications.Add(\"{name}:\" + e.Frame);")) +
                " } }";
            var references = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES"))
                .Split(Path.PathSeparator).Select(path => MetadataReference.CreateFromFile(path))
                .Append(MetadataReference.CreateFromFile(typeof(AnimationClip).Assembly.Location))
                .Append(MetadataReference.CreateFromFile(typeof(AnimationEntity).Assembly.Location));
            var compilation = CSharpCompilation.Create("AnimationGraphCompatibility",
                new[] { source, generated, handlers }.Select(text => CSharpSyntaxTree.ParseText(text)), references,
                new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
            using var output = new MemoryStream();
            var result = compilation.Emit(output);
            Assert.True(result.Success, string.Join(Environment.NewLine, result.Diagnostics));
            var generatedType = Assembly.Load(output.ToArray()).GetType(root.FullName, throwOnError: true);
            var engine = Assert.IsType<TypeO>(TypeO.Create<AnimationEntityTests.AnimationGame>("animation-graph"));
            ((AnimationEntityTests.AnimationGame)engine.Context.Game).Verify = scene =>
            {
                var owner = Assert.IsAssignableFrom<Entity2d>(scene.Entities.Create(generatedType, "owner"));
                owner.Entities.Update(0);
                var animation = Assert.Single(owner.Entities.List<AnimationEntity>());
                animation.Update(0);
                var notifications = Assert.IsType<List<string>>(generatedType.GetField("Notifications").GetValue(owner));
                Assert.Equal(new[] { "Start:0" }, notifications);
                notifications.Clear();
                owner.Events.GetSignal<PlayAnimationEvent>("RequestPlay").Emit(new PlayAnimationEvent { StartFrame = 4, Loop = true });
                owner.Events.GetSignal<TypeOEvent>("RequestPause").Emit(new TypeOEvent());
                animation.Update(1);
                Assert.Equal(2, animation.CurrentFrame);
                owner.Events.GetSignal<TypeOEvent>("RequestUnpause").Emit(new TypeOEvent());
                owner.Events.GetSignal<AnimationFrameEvent>("RequestSeek").Emit(new AnimationFrameEvent { Frame = 1 });
                owner.Events.GetSignal<TypeOEvent>("RequestStop").Emit(new TypeOEvent());
                owner.Events.GetSignal<PlayAnimationEvent>("RequestRestart").Emit(new PlayAnimationEvent { StartFrame = 4, Loop = true });
                animation.Update(1);
                owner.Events.GetSignal<PlayAnimationEvent>("RequestLoop").Emit(new PlayAnimationEvent());
                animation.Update(0.3);
                Assert.Equal(new[]
                {
                    "Start:2", "Pause:2", "Resume:2", "Stop:4", "Start:0", "Complete:5", "Start:4", "Loop:1"
                }, notifications);
                var target = animation.Entities.Create<AnimationEntityTests.PoseEntity>("target");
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
                    EndFrame = 5, FramesPerSecond = 10,
                    Layers = new() { Layer("Default", false, 10), Layer("Selected", true, 20) }
                };
                var saved = animation.Clip.ToJson();
                Assert.Equal(10, target.Amount);
                engine.Context.Game.GameStarted.Emit(new GameStartedEvent());
                Assert.Equal(3, animation.CurrentFrame);
                Assert.Equal(20, target.Amount);
                animation.Update(0.4);
                Assert.Equal(1, animation.CurrentFrame);
                Assert.True(animation.IsPlaying);
                Assert.Equal(saved, animation.Clip.ToJson());
            };
            engine.Start();
        }
        finally
        {
            typeof(ViewModelBase).GetProperty(nameof(ViewModelBase.ResourceModel)).SetValue(null, previous);
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AnimationComponent_GeneratesCompilableOwnedChildrenAndSavedClip(bool nested)
    {
        var root = Basic2dComponent.AnimationEntityComponent();
        var component = new Component
        {
            Namespace = "Game", ClassName = "AnimatedShape",
            BaseInheritedComponent = nested ? Basic2dComponent.Entity2dComponent() : root,
            Template = nested ? new Entity2dComponentTemplate() : new AnimationEntityComponentTemplate()
        };
        var shape = new Component
        {
            Namespace = typeof(AnimationTestShape).Namespace, ClassName = nameof(AnimationTestShape),
            BaseInheritedComponent = CoreComponent.DrawableComponent()
        };
        shape.Properties.Add(new Property { Name = "ID", Type = typeof(string), Value = "shape", ReadOnly = true });
        shape.Properties.Add(new Property { Name = "Label", Type = typeof(string), Value = "designer" });
        var owner = component;
        if (nested)
        {
            owner = new Component
            {
                Namespace = typeof(AnimationEntity).Namespace, ClassName = nameof(AnimationEntity),
                BaseInheritedComponent = root, Template = new AnimationEntityComponentTemplate()
            };
            owner.Properties.Add(new Property { Name = "ID", Type = typeof(string), Value = "inner", ReadOnly = true });
            component.Children.Add(owner);
        }
        owner.Children.Add(shape);
        var clip = new AnimationClip { Layers = new() { new() { TargetId = shape.ID, Keyframes = nested ? new()
        {
            new() { Values = new() { ["Label"] = JsonSerializer.SerializeToElement("pose") } }
        } : new() } } };
        owner.Properties.Add(new Property { Name = nameof(AnimationEntity.Clip), Type = typeof(AnimationClip), Value = clip });
        var definition = new AnimationClipPropertyDefinition();
        var properties = Proxy<IPropertyModel>((method, args) =>
            method.Name == nameof(IPropertyModel.Get) && (Type)args[0] == typeof(AnimationClip) ? definition : null);
        var resources = Proxy<IResourceModel>((method, _) =>
            method.GetGenericArguments()[0] == typeof(IPropertyModel) ? properties : null);
        var previous = ViewModelBase.ResourceModel;
        typeof(ViewModelBase).GetProperty(nameof(ViewModelBase.ResourceModel)).SetValue(null, resources);
        try
        {
            var (source, generated) = nested
                ? new TestParentCode(component).GenerateForTest()
                : new TestCode(component).GenerateForTest();
            Assert.Contains("base.Initialize();", generated);
            Assert.True(generated.IndexOf("Drawables.Create", StringComparison.Ordinal)
                < generated.IndexOf("PrepareAnimation();", StringComparison.Ordinal));
            Assert.Contains("AnimationClip.FromJson(", generated);
            if (!nested)
            {
                Assert.Contains("base.Update(dt);", source);
                Assert.Contains("base.Cleanup();", source);
            }
            var references = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES"))
                .Split(Path.PathSeparator).Select(path => MetadataReference.CreateFromFile(path))
                .Append(MetadataReference.CreateFromFile(typeof(AnimationClip).Assembly.Location))
                .Append(MetadataReference.CreateFromFile(typeof(AnimationEntity).Assembly.Location))
                .Append(MetadataReference.CreateFromFile(typeof(AnimationTestShape).Assembly.Location));
            var compilation = CSharpCompilation.Create("AnimationComponentCompatibility",
                new[] { source, generated }.Select(text => CSharpSyntaxTree.ParseText(text)), references,
                new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
            using var output = new MemoryStream();
            var result = compilation.Emit(output);
            Assert.True(result.Success, string.Join(Environment.NewLine, result.Diagnostics));
            var generatedType = Assembly.Load(output.ToArray()).GetType(component.FullName, throwOnError: true);
            var typeO = Assert.IsType<TypeO>(
                TypeO.Create<AnimationEntityTests.AnimationGame>("generated-animation"));
            ((AnimationEntityTests.AnimationGame)typeO.Context.Game).Verify = scene =>
            {
                var entity = Assert.IsAssignableFrom<Entity2d>(scene.Entities.Create(generatedType, "animation"));
                entity.Entities.Update(0);
                var drawableOwner = nested ? entity.Entities.List<AnimationEntity>().Single() : Assert.IsAssignableFrom<AnimationEntity>(entity);
                var target = drawableOwner.Drawables.Get<AnimationTestShape>().Single();
                Assert.Equal(nested ? "pose" : "designer", target.Label);
                Assert.Same(drawableOwner, target.Parent);
                Assert.Same(scene.DrawStack, target.DrawStack);
            };
            typeO.Start();
            var filter = new FilterHelper();
            root.Template.ChildrenFilter(filter);
            Assert.False(filter.Filter(typeof(Drawable).FullName));
            Assert.False(filter.Filter(typeof(TypeOEngine.Typedeaf.Core.Entities.Entity).FullName));
            Assert.True(root.Template.CanHaveChildren);
            Assert.True(root.IsBasedOn(typeof(TypeOEngine.Typedeaf.Core.Entities.Entity)));
            Assert.True(root.HasInterface(typeof(IAnimationPlayer)));
            var restored = AnimationClip.FromJson(clip.ToJson());
            Assert.Equal(shape.ID, restored.Layers[0].TargetId);
        }
        finally
        {
            typeof(ViewModelBase).GetProperty(nameof(ViewModelBase.ResourceModel)).SetValue(null, previous);
        }
    }

    private sealed class TestCode(Component component) : AnimationEntityCode(component)
    {
        public (string Source, string Generated) GenerateForTest()
        {
            Writer.TargetFile = BaseFile;
            InitClass();
            Writer.TargetFile = TypeDFile;
            InitTypeDClass();
            Generate();
            return (BaseFile.Output.ToString(), TypeDFile.Output.ToString());
        }
    }

    private sealed class TestParentCode(Component component) : Entity2dCode(component)
    {
        public (string Source, string Generated) GenerateForTest()
        {
            Writer.TargetFile = BaseFile;
            InitClass();
            Writer.TargetFile = TypeDFile;
            InitTypeDClass();
            Generate();
            return (BaseFile.Output.ToString(), TypeDFile.Output.ToString());
        }
    }

    private static T Proxy<T>(Func<MethodInfo, object[], object> callback) where T : class
    {
        var proxy = DispatchProxy.Create<T, CallbackProxy>();
        ((CallbackProxy)(object)proxy).Callback = callback;
        return proxy;
    }

    public class CallbackProxy : DispatchProxy
    {
        public Func<MethodInfo, object[], object> Callback { get; set; }
        protected override object Invoke(MethodInfo targetMethod, object[] args) => Callback(targetMethod, args);
    }

    private sealed class EmptyRegistration : IDisposable
    {
        public void Dispose() { }
    }
}

public sealed class AnimationTestShape : Drawable
{
    [TypeOEngine.Typedeaf.Core.Attributes.TypeOProperty]
    public string Label { get; set; }
    protected override void Initialize() { }
    protected override void Cleanup() { }
    public override void Draw(TypeOEngine.Typedeaf.Core.Engine.Graphics.Interfaces.ICanvas canvas) { }
}
