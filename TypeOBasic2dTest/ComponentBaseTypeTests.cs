using TypeD.Helpers;
using TypeD;
using TypeD.Models.Data;
using TypeD.Models.Interfaces;
using TypeD.Models.Providers.Interfaces;
using TypeDBasic2d.Components;
using TypeDCore.Code.Entity;
using TypeDCore.Components;

namespace TypeOBasic2dTest;

/// <summary>
/// Pins down the root engine type of the 2D component definitions and how it is used for filtering and code generation.
/// </summary>
public class ComponentBaseTypeTests
{
    private const string EntityName = "TypeOEngine.Typedeaf.Core.Entities.Entity";
    private const string DrawableName = "TypeOEngine.Typedeaf.Core.Entities.Drawables.Drawable";

    public static IEnumerable<object[]> Definitions()
    {
        yield return new object[] { "Entity2d", (Func<Component>)Basic2dComponent.Entity2dComponent, EntityName };
        yield return new object[] { "Drawable2d", (Func<Component>)Basic2dComponent.Drawable2dComponent, DrawableName };
        yield return new object[] { "DrawableTexture", (Func<Component>)Basic2dComponent.DrawableTextureComponent, DrawableName };
    }

    [Theory]
    [MemberData(nameof(Definitions))]
    public void Definition_HasExpectedRootType(string _, Func<Component> create, string expected)
    {
        Assert.Equal(expected, create().RootBaseComponent.FullName);
    }

    [Fact]
    public void DerivedComponent_HasRootTypeOfItsBase()
    {
        var player = Derive("Player", Basic2dComponent.Entity2dComponent());
        var boss = Derive("Boss", player);

        Assert.Equal(EntityName, player.RootBaseComponent.FullName);
        Assert.Equal(EntityName, boss.RootBaseComponent.FullName);
    }

    [Fact]
    public void Entity2d_ChildFilterAcceptsEntitiesDrawablesAndData()
    {
        var filter = new FilterHelper { ExactMatch = true };
        Basic2dComponent.Entity2dComponent().Template.ChildrenFilter(filter);

        Assert.False(filter.Filter(EntityName));
        Assert.False(filter.Filter(DrawableName));
        var derivedData = Derive("CustomData", CoreComponent.EntityDataComponent());
        Assert.False(filter.Filter(derivedData.RootBaseComponent.FullName));
        Assert.True(filter.Filter(CoreComponent.SceneComponent().RootBaseComponent.FullName));
    }

    [Fact]
    public void Entity2d_ChildFilterIncludesRegisteredServices()
    {
        var service = new Component { Namespace = "Test", ClassName = "InputService", Template = new ServiceTemplate() };
        var provider = System.Reflection.DispatchProxy.Create<IComponentProvider, Entity2dTest.TestInterfaceProxy>();
        ((Entity2dTest.TestInterfaceProxy)(object)provider).Handler = (method, _) =>
            method.Name == nameof(IComponentProvider.GetBaseTypeComponents) ? new List<Component> { service } : null;
        var resources = System.Reflection.DispatchProxy.Create<IResourceModel, Entity2dTest.TestInterfaceProxy>();
        ((Entity2dTest.TestInterfaceProxy)(object)resources).Handler = (method, _) =>
            method.IsGenericMethod && method.GetGenericArguments()[0] == typeof(IComponentProvider) ? provider : null;
        var property = typeof(TypeD.ViewModel.ViewModelBase).GetProperty("ResourceModel")!;
        var previous = property.GetValue(null);
        property.SetValue(null, resources);
        try
        {
            var filter = new FilterHelper { ExactMatch = true };
            Basic2dComponent.Entity2dComponent().Template.ChildrenFilter(filter);
            Assert.False(filter.Filter(service.FullName));
            Assert.False(filter.Filter(EntityName));
            Assert.False(filter.Filter(DrawableName));
        }
        finally { property.SetValue(null, previous); }
    }

    private sealed class ServiceTemplate : TypeD.Components.ComponentTemplate<EntityCode>, IGameServiceTemplate
    {
        public override void ChildrenFilter(FilterHelper filter) => filter.ExcludeAll = true;
        public IEnumerable<string> GetInitializationCode(Component component, string serviceExpression) => Array.Empty<string>();
    }

    public static IEnumerable<object[]> DrawableDefinitions()
    {
        yield return new object[] { (Func<Component>)Basic2dComponent.Drawable2dComponent };
        yield return new object[] { (Func<Component>)Basic2dComponent.DrawableTextureComponent };
        yield return new object[] { (Func<Component>)Basic2dComponent.DrawableFontComponent };
        yield return new object[] { (Func<Component>)Basic2dComponent.DrawableRectangleComponent };
        yield return new object[] { (Func<Component>)Basic2dComponent.DrawableCircleComponent };
        yield return new object[] { (Func<Component>)Basic2dComponent.DrawableTriangleComponent };
        yield return new object[] { (Func<Component>)Basic2dComponent.DrawablePolygonComponent };
    }

    [Theory]
    [MemberData(nameof(DrawableDefinitions))]
    public void LegacyDrawableTemplateNames_UpgradeToGenericTemplates(Func<Component> create)
    {
        var component = create();
        var oldName = $"TypeDBasic2d.Components.{component.ClassName}ComponentTemplate";
        var initializerType = typeof(Basic2dComponent).Assembly.GetType("TypeDBasic2d.TypeDBasic2dInitializer", true)!;
        var initializer = (TypeDModuleInitializer)Activator.CreateInstance(initializerType)!;
        var formatsType = typeof(Component).Assembly.GetType("TypeD.Models.FormatVersionModel", true)!;
        var formats = (IFormatVersionModel)Activator.CreateInstance(formatsType)!;
        using var registration = formats.Register("TypeOBasic2d", Assert.Single(initializer.FormatVersions));
        var document = System.Text.Json.Nodes.JsonNode.Parse($"{{\"TemplateClass\":\"{oldName}\"}}")!.AsObject();

        var upgraded = formats.Upgrade(document, FormatDocumentKind.Component);

        Assert.Equal(component.Template.GetType().FullName, upgraded["TemplateClass"]!.GetValue<string>());
        Assert.Equal(1, upgraded["FormatVersions"]!["TypeOBasic2d"]!.GetValue<int>());
        Assert.Equal(oldName, document["TemplateClass"]!.GetValue<string>());
        var providerType = typeof(Component).Assembly.GetType("TypeD.Models.Providers.ComponentProvider", true)!;
        var provider = Activator.CreateInstance(providerType)!;
        var createTemplate = providerType.GetMethod("CreateTemplate",
            System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!;
        var resolved = createTemplate.Invoke(provider, new object[] { upgraded["TemplateClass"]!.GetValue<string>() });
        Assert.Equal(component.Template.GetType(), resolved!.GetType());
    }

    [Theory]
    [MemberData(nameof(DrawableDefinitions))]
    public void DrawableDefinitions_RejectAllChildren(Func<Component> create)
    {
        var drawable = create();
        var filter = new FilterHelper();
        drawable.Template.ChildrenFilter(filter);
        var modelType = typeof(Component).Assembly.GetType("TypeD.Models.ComponentModel", throwOnError: true)!;
        var model = (IComponentModel)Activator.CreateInstance(modelType)!;

        Assert.False(drawable.Template.CanHaveChildren);
        Assert.False(drawable.Template.CanAddChild(Basic2dComponent.Entity2dComponent()));
        Assert.False(drawable.Template.CanAddChild(Basic2dComponent.Drawable2dComponent()));
        Assert.True(filter.Filter(EntityName));
        Assert.True(filter.Filter(DrawableName));
        Assert.Throws<InvalidOperationException>(() => model.AddExisting(null, drawable, Basic2dComponent.Drawable2dComponent()));
        Assert.Empty(drawable.Children);
    }

    [Fact]
    public void ChildFilter_DecidesByRootTypeOfDerivedChildren()
    {
        var filter = new FilterHelper();
        Basic2dComponent.Entity2dComponent().Template.ChildrenFilter(filter);

        var derivedDrawable = Derive("Sprite", Basic2dComponent.DrawableTextureComponent());
        var derivedEntity = Derive("ChildEntity", Basic2dComponent.Entity2dComponent());
        var derivedScene = Derive("Level", CoreComponent.SceneComponent());

        Assert.Contains($"{derivedDrawable.RootBaseComponent.FullName};", filter.Filters);
        Assert.Contains($"{derivedEntity.RootBaseComponent.FullName};", filter.Filters);
        Assert.DoesNotContain($"{derivedScene.RootBaseComponent.FullName};", filter.Filters);
    }

    [Fact]
    public void EntityCode_ForEntity2dChild_InheritsFromBaseComponent()
    {
        var player = Derive("Player", Basic2dComponent.Entity2dComponent());
        var code = new EntityCode(player);

        Assert.Equal("TypeOEngine.Typedeaf.TypeOBasic2d.Entities.Entity2d", code.BaseClass);
        Assert.False(code.IsBaseComponentType);
    }

    [Fact]
    public void PublicChildren_ArePickedUpFor2dEntitiesAndDrawables()
    {
        var parent = Derive("Level", CoreComponent.EntityComponent());
        var enemy = Child("Enemy", Basic2dComponent.Entity2dComponent(), true);
        var enemySprite = Child("EnemySprite", Basic2dComponent.DrawableTextureComponent(), true);
        var shadow = Child("Shadow", Basic2dComponent.Drawable2dComponent(), false);
        enemy.Children.Add(enemySprite);
        parent.Children.Add(enemy);
        parent.Children.Add(shadow);

        var generated = new TestEntityCode(parent).GenerateForTest();

        Assert.Contains("public Game.Enemy Enemy", generated);
        Assert.Contains("public Game.EnemySprite EnemySprite", generated);
        Assert.Contains("protected Game.Shadow Shadow", generated);
        Assert.Contains("this.Enemy = this.Entities.Create<Game.Enemy>", generated);
        Assert.Contains("this.EnemySprite = this.Enemy.Drawables.Create<Game.EnemySprite>", generated);
        Assert.Contains("this.Shadow = this.Drawables.Create<Game.Shadow>", generated);
    }

    private sealed class TestEntityCode(Component component) : EntityCode(component)
    {
        public string GenerateForTest()
        {
            Writer.TargetFile = TypeDFile;
            InitTypeDClass();
            Writer.TargetFile = BaseFile;
            InitClass();
            Generate();
            return TypeDFile.Output.ToString();
        }
    }

    private static Component Derive(string name, Component baseComponent) => new()
    {
        ClassName = name,
        Namespace = "Game",
        BaseInheritedComponent = baseComponent
    };

    private static Component Child(string name, Component baseComponent, bool isPublic)
    {
        var child = Derive(name, baseComponent);
        child.Public = isPublic;
        return child;
    }
}
