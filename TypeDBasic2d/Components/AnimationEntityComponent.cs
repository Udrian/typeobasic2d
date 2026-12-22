using TypeD.Components;
using TypeD.Helpers;
using TypeD.Models.Data;
using TypeDCore.Components;
using TypeDBasic2d.Code.Entity;
using TypeOEngine.Typedeaf.Core.Entities.Drawables;
using TypeOEngine.Typedeaf.Core.Entities.Interfaces;
using TypeOEngine.Typedeaf.Core.Interfaces;
using TypeOEngine.Typedeaf.TypeOBasic2d.Entities;

namespace TypeDBasic2d.Components;

public static partial class Basic2dComponent
{
    /// <summary>Creates a frame-based animation entity with drawable children.</summary>
    public static Component AnimationEntityComponent() => new()
    {
        ClassName = typeof(AnimationEntity).Name,
        Namespace = typeof(AnimationEntity).Namespace,
        Template = new AnimationEntityComponentTemplate(),
        BaseInheritedComponent = Entity2dComponent(),
        Interfaces = new() { typeof(IAnimationPlayer), typeof(IUpdatable) },
        Icon = "entity2d.png"
    };
}

/// <summary>Allows entity children to participate in animation layers.</summary>
public sealed class AnimationEntityComponentTemplate : ComponentTemplate<AnimationEntityCode>
{
    /// <inheritdoc/>
    public override void ChildrenFilter(FilterHelper filter) => EntityComponentTemplate.FilterChildren(filter);
    /// <inheritdoc/>
    public override string GetInstanceInitializationCode(string instanceExpression) => $"{instanceExpression}.PrepareAnimation();";
}
