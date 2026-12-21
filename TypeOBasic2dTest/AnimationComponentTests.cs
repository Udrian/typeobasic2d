using System.Reflection;
using System.Text.Json;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using TypeD.Helpers;
using TypeD.Models.Data;
using TypeD.Models.Interfaces;
using TypeD.ViewModel;
using TypeDBasic2d.Code.Entity;
using TypeDBasic2d.Components;
using TypeDCore.Components;
using TypeDCore.Models.Data.PropertyDefinitions;
using TypeOEngine.Typedeaf.Core.Engine;
using TypeOEngine.Typedeaf.Core.Entities.Drawables;
using TypeOEngine.Typedeaf.Core.Entities.Interfaces;
using TypeOEngine.Typedeaf.TypeOBasic2d.Entities;

namespace TypeOBasic2dTest;

[Collection("EditorStaticResources")]
public class AnimationComponentTests
{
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
}

public sealed class AnimationTestShape : Drawable
{
    [TypeOEngine.Typedeaf.Core.Attributes.TypeOProperty]
    public string Label { get; set; }
    protected override void Initialize() { }
    protected override void Cleanup() { }
    public override void Draw(TypeOEngine.Typedeaf.Core.Engine.Graphics.Interfaces.ICanvas canvas) { }
}
