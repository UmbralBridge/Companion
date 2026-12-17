namespace UmbralBridge.Companion.Tests;

public class BrandTests
{
    [Fact]
    public void ThemePreferencesAreIndependent()
    {
        Assert.True(BrandedForm.IsDark(0));
        Assert.False(BrandedForm.IsDark(1, true));
        Assert.True(BrandedForm.IsDark(null, true));
        Assert.False(BrandedForm.IsDark(null));
    }

    [Theory]
    [InlineData(16)]
    [InlineData(20)]
    [InlineData(24)]
    [InlineData(32)]
    [InlineData(48)]
    [InlineData(64)]
    public void BothIconsHaveNativeSizesAndDistinctPalettes(int size)
    {
        using var light = BrandedForm.LoadIcon(false, size);
        using var dark = BrandedForm.LoadIcon(true, size);
        Assert.Equal(size, light.Width);
        Assert.Equal(size, dark.Width);
        using var a = light.ToBitmap();
        using var b = dark.ToBitmap();
        Assert.Equal(0, a.GetPixel(0, 0).A);
        Assert.Equal(0, b.GetPixel(0, 0).A);
        Assert.True(b.GetPixel(size / 4, size / 2).G > a.GetPixel(size / 4, size / 2).G);
    }
}
