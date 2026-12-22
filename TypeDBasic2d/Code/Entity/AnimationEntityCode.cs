using TypeD.Code;
using TypeD.Models.Data;
using TypeOEngine.Typedeaf.TypeOBasic2d.Entities;

namespace TypeDBasic2d.Code.Entity;

/// <summary>Generates owned drawable children and prepares their animation after initialization.</summary>
public class AnimationEntityCode : Entity2dCode
{
    /// <inheritdoc/>
    public override Type TypeOBaseType => typeof(AnimationEntity);
    /// <summary>Creates animation code generation.</summary>
    public AnimationEntityCode(Component component) : base(component) { }

    /// <inheritdoc/>
    protected override void InitClass()
    {
        AddFunction(new Function(IsBaseComponentType
            ? "protected virtual void InternalInitialize()" : "protected override void InternalInitialize()", () =>
        {
            if (!IsBaseComponentType) Writer.AddLine("base.InternalInitialize();");
        }));
        AddFunction(new Function("public override void Update(double dt)", () => Writer.AddLine("base.Update(dt);")));
        AddFunction(new Function("protected override void Cleanup()", () => Writer.AddLine("base.Cleanup();")));
    }

    /// <inheritdoc/>
    protected override void InitTypeDClass()
    {
        AddFunction(new Function("protected override void Initialize()", () =>
        {
            Writer.AddLine("base.Initialize();");
            TypeDInitializeCode();
            if (IsBaseComponentType) Writer.AddLine("InternalInitialize();");
            Writer.AddLine("PrepareAnimation();");
        }));
    }
}
