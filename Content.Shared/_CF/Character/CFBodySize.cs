using Robust.Shared.Prototypes;

namespace Content.Shared.CF.Character;

/// <summary>
/// How big a character is drawn: a height and a width scale for the sprite, kept within the PF2e size of its
/// ancestry or heritage, and the centimetres and kilograms the editor shows for them. Only for the look: reach,
/// space and the rules go by <see cref="CFSize"/> alone.
/// </summary>
public static class CFBodySize
{
    /// <summary>
    /// The heights a size allows, as sprite scales, and the centimetres and kilograms of a body at the middle one.
    /// </summary>
    public readonly record struct Range(float MinHeight, float MaxHeight, float StandardCm, float StandardKg)
    {
        public float Middle => (MinHeight + MaxHeight) / 2f;
    }

    public const float MinWidth = 0.85f;
    public const float MaxWidth = 1.15f;

    public static Range For(CFSize size) => size switch
    {
        CFSize.Tiny => new Range(0.55f, 0.70f, 60f, 8f),
        CFSize.Small => new Range(0.78f, 0.90f, 105f, 30f),
        CFSize.Large => new Range(1.15f, 1.30f, 260f, 200f),
        CFSize.Huge => new Range(1.35f, 1.65f, 420f, 800f),
        CFSize.Gargantuan => new Range(1.70f, 2.00f, 560f, 1600f),
        _ => new Range(0.92f, 1.10f, 170f, 70f),
    };

    /// <summary>
    /// The size a character's ancestry and heritage give it.
    /// </summary>
    public static CFSize SizeOf(IPrototypeManager prototypes, string species, CFCharacterBuildData build)
    {
        var ancestry = CFAttributeMath.FindAncestry(prototypes, species);
        CFHeritagePrototype? heritage = null;
        if (build.Heritage is { } id)
            prototypes.TryIndex(id, out heritage);
        if (heritage != null && !heritage.Fits(ancestry?.ID))
            heritage = null;
        return CFAttributeMath.EffectiveSize(ancestry, heritage);
    }

    /// <summary>
    /// The height and width scales of a build, within its size. A height of 0, or one outside the size,
    /// is moved into it: 0 to the middle, anything else to the nearest end.
    /// </summary>
    public static (float Height, float Width) Of(CFSize size, CFCharacterBuildData build)
        => Clamp(size, build.Height, build.Width);

    public static (float Height, float Width) Of(IPrototypeManager prototypes, string species, CFCharacterBuildData build)
        => Of(SizeOf(prototypes, species, build), build);

    public static (float Height, float Width) Clamp(CFSize size, float height, float width)
    {
        var range = For(size);
        height = height <= 0f || float.IsNaN(height) ? range.Middle : Math.Clamp(height, range.MinHeight, range.MaxHeight);
        width = width <= 0f || float.IsNaN(width) ? 1f : Math.Clamp(width, MinWidth, MaxWidth);
        return (height, width);
    }

    public static float Centimetres(CFSize size, float height)
    {
        var range = For(size);
        return range.StandardCm * height / range.Middle;
    }

    public static float Kilograms(CFSize size, float height, float width)
    {
        var range = For(size);
        var relative = height / range.Middle;
        return range.StandardKg * width * relative * relative;
    }

    public static float HeightFromCentimetres(CFSize size, float centimetres)
    {
        var range = For(size);
        return centimetres / range.StandardCm * range.Middle;
    }

    public static float WidthFromKilograms(CFSize size, float height, float kilograms)
    {
        var range = For(size);
        var relative = height / range.Middle;
        return kilograms / (range.StandardKg * relative * relative);
    }
}
