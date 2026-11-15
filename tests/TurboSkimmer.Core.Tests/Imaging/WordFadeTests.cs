using TurboSkimmer.Imaging;

namespace TurboSkimmer.Core.Tests.Imaging;

public sealed class WordFadeTests
{
    [Theory]
    [InlineData(0.1, 40, 109, 178)]
    [InlineData(0.4, 100, 136, 142)]
    [InlineData(0.8, 180, 172, 94)]
    public void Blend_ColouredText_MovesEachChannelTowardBackground(double strength, byte r, byte g, byte b)
    {
        Assert.Equal(new Rgb(r, g, b), WordFade.Blend(new(20, 100, 190), new(220, 190, 70), strength));
    }
}
