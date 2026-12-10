using TurboSkimmer.Bolding;

namespace TurboSkimmer.Core.Tests.Bolding;

public sealed class SyllableLanguageTests
{
    [Theory]
    [InlineData("en", SyllableLanguage.English)]
    [InlineData("en-US", SyllableLanguage.English)]
    [InlineData("en-GB", SyllableLanguage.English)]
    [InlineData("EN-us", SyllableLanguage.English)]
    [InlineData("En", SyllableLanguage.English)]
    [InlineData("en-Latn-US", SyllableLanguage.English)]
    [InlineData("nl", SyllableLanguage.Dutch)]
    [InlineData("nl-NL", SyllableLanguage.Dutch)]
    [InlineData("nl-BE", SyllableLanguage.Dutch)]
    [InlineData("NL-nl", SyllableLanguage.Dutch)]
    [InlineData("de-DE", SyllableLanguage.None)]
    [InlineData("fr", SyllableLanguage.None)]
    [InlineData("auto", SyllableLanguage.None)]
    [InlineData("eng", SyllableLanguage.None)] // not "en" or "en-*"
    [InlineData("nld", SyllableLanguage.None)]
    [InlineData("enx-US", SyllableLanguage.None)]
    [InlineData("en_US", SyllableLanguage.None)] // an underscore is not a BCP 47 subtag separator
    [InlineData("en-", SyllableLanguage.None)] // a hyphen without a subtag
    [InlineData("nl-", SyllableLanguage.None)]
    [InlineData("EN-", SyllableLanguage.None)]
    [InlineData("en--US", SyllableLanguage.None)] // an empty subtag between two hyphens
    [InlineData("nl-NL-", SyllableLanguage.None)] // an empty subtag at the end
    [InlineData("nl-Latn-NL", SyllableLanguage.Dutch)]
    [InlineData("en-x-private", SyllableLanguage.English)]
    [InlineData(" en", SyllableLanguage.None)]
    [InlineData("e", SyllableLanguage.None)]
    [InlineData("n", SyllableLanguage.None)]
    [InlineData("", SyllableLanguage.None)]
    [InlineData(null, SyllableLanguage.None)]
    public void FromOcrTag_Tag_GivesTheLanguage(string? tag, SyllableLanguage expected)
    {
        Assert.Equal(expected, SyllableLanguages.FromOcrTag(tag));
    }
}
