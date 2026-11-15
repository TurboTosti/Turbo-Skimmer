using TurboSkimmer.Settings;

namespace TurboSkimmer.Overlay;

/// <summary>How <see cref="OverlayRenderer"/> draws a scene: the parts of the user's settings that the
/// renderer needs.</summary>
/// <param name="FontFamily">The font family of the redrawn words (R15).</param>
/// <param name="DimEnabled">True when the overlay darkens the parts of the screen without text (R21, T11).</param>
/// <param name="DimOpacity">How dark the dim layer is, <see cref="AppSettings.MinDimOpacity"/> to
/// <see cref="AppSettings.MaxDimOpacity"/>.</param>
/// <param name="FadeRestEnabled">True when only Rest fades toward the word background.</param>
/// <param name="FadeRestStrength">The fraction of background colour in Rest.</param>
internal sealed record OverlayStyle(string FontFamily, bool DimEnabled, double DimOpacity,
    bool FadeRestEnabled = false, double FadeRestStrength = AppSettings.DefaultFadeRestStrength)
{
    /// <summary>The style of the default settings.</summary>
    public static OverlayStyle Default { get; } = From(new AppSettings());

    /// <summary>The style of the user's settings. Invalid values become their defaults first (see
    /// <see cref="AppSettings.Validate"/>).</summary>
    public static OverlayStyle From(AppSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        AppSettings valid = settings.Validate(out _);
        return new OverlayStyle(valid.FontFamily, valid.DimEnabled, valid.DimOpacity,
            valid.FadeRestEnabled, valid.FadeRestStrength);
    }
}
