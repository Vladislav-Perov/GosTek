using Xunit;

namespace GosTek.Tests;

public class ThemeCustomizationTests
{
    [Fact]
    public void CustomAccentsKeepReadableTextAcrossTheColorCube()
    {
        var surfaces = new[] { "#303033", "#3C3A3E", "#FFFFFF", "#F2F3F0" }.Select(Color.FromArgb).ToArray();
        for (int r = 0; r <= 255; r += 17)
        for (int g = 0; g <= 255; g += 17)
        for (int b = 0; b <= 255; b += 17)
        {
            var accent = Color.FromRgb(r, g, b);
            Assert.True(ThemeService.Contrast(accent, ThemeService.PickContrastingText(accent)) >= 4.5);
            foreach (var surface in surfaces)
                Assert.True(ThemeService.Contrast(surface, ThemeService.ReadableInk(accent, surface)) >= 4.5);
        }
    }
    [Fact]
    public void Defaults_PreserveOriginalAppearance()
    {
        ThemeService.ResetAppearance();

        Assert.Equal(ThemeAccentPreset.Default, ThemeService.AccentPreset);
        Assert.Equal(ThemeSurfacePreset.Default, ThemeService.SurfacePreset);
        Assert.Equal(ThemeCornerPreset.Default, ThemeService.CornerPreset);
        Assert.False(ThemeService.HasCustomAppearance);
        Assert.Equal(10, ThemeService.GetButtonCornerRadius(ThemeCornerPreset.Default));
        Assert.Equal(6, ThemeService.GetButtonCornerRadius(ThemeCornerPreset.Sharp));
        Assert.Equal(14, ThemeService.GetButtonCornerRadius(ThemeCornerPreset.Soft));
    }

    [Theory]
    [InlineData("#0d6b57", true, "#0D6B57")]
    [InlineData("243B5C", true, "#243B5C")]
    [InlineData("  #aabbcc  ", true, "#AABBCC")]
    [InlineData("#FFF", false, "#0D6B57")]
    [InlineData("#ZZZZZZ", false, "#0D6B57")]
    [InlineData(null, false, "#0D6B57")]
    public void TryNormalizeHex_ValidatesAndUppercases(string? input, bool expectedOk, string expectedHex)
    {
        bool ok = ThemeService.TryNormalizeHex(input, out string normalized);
        Assert.Equal(expectedOk, ok);
        Assert.Equal(expectedHex, normalized);
    }

    [Fact]
    public void PickContrastingText_SelectsReadableForeground()
    {
        Assert.Equal(Colors.White, ThemeService.PickContrastingText(Color.FromArgb("#0D6B57")));
        Assert.Equal(Colors.White, ThemeService.PickContrastingText(Color.FromArgb("#1D4ED8")));
        Assert.Equal(Color.FromArgb("#151922"), ThemeService.PickContrastingText(Color.FromArgb("#FFBE48")));
        Assert.Equal(Color.FromArgb("#151922"), ThemeService.PickContrastingText(Color.FromArgb("#F5F5F5")));
    }

    [Fact]
    public void RgbHslRoundtrip_PreservesHexColor()
    {
        var original = Color.FromArgb("#1D4ED8");
        var (h, s, l) = ThemeService.RgbToHsl(original);
        var restored = ThemeService.HslToColor(h, s, l);

        Assert.Equal("#1D4ED8", ThemeService.ColorToHex(restored));
    }

    [Fact]
    public void EnsureReadableAccentInk_AdaptsDarkAndLightBackgrounds()
    {
        var darkBlue = Color.FromArgb("#14223B");
        var onDark = ThemeService.EnsureReadableAccentInk(darkBlue, onDarkBackground: true);
        Assert.True(ThemeService.RgbToHsl(onDark).L >= 0.58);

        var brightYellow = Color.FromArgb("#FFE45E");
        var onLight = ThemeService.EnsureReadableAccentInk(brightYellow, onDarkBackground: false);
        Assert.True(ThemeService.RgbToHsl(onLight).L <= 0.36);
    }

    [Fact]
    public void ResolveAccentHex_HandlesAllPresetsAndCustom()
    {
        Assert.Equal("#FFC45D", ThemeService.ResolveAccentHex(ThemeAccentPreset.Default, null, isDark: false));
        Assert.Equal("#FFBE48", ThemeService.ResolveAccentHex(ThemeAccentPreset.Default, null, isDark: true));
        Assert.Equal("#0D6B57", ThemeService.ResolveAccentHex(ThemeAccentPreset.Emerald, null, isDark: false));
        Assert.Equal("#35C69A", ThemeService.ResolveAccentHex(ThemeAccentPreset.Emerald, null, isDark: true));
        Assert.Equal("#7A2244", ThemeService.ResolveAccentHex(ThemeAccentPreset.Custom, "#7a2244", isDark: false));
    }
}
