using Fondslupe.Web.Holdings;

namespace Fondslupe.Tests.Holdings;

public sealed class IsinValidatorTests
{
    [Theory]
    [InlineData("IE00B4X9L533")]
    [InlineData("DE0002635307")]
    [InlineData("IE00B3WJKG14")]
    [InlineData("IE00B0M63177")]
    [InlineData("IE0003UVYC20")]
    [InlineData("LU0192223062")]
    [InlineData("US0378331005")]
    public void TryNormalize_AcceptsSyntacticallyValidIsins(string isin)
    {
        Assert.True(IsinValidator.TryNormalize(isin, out var normalized));
        Assert.Equal(isin, normalized);
    }

    [Fact]
    public void TryNormalize_AcceptsLowercaseInputAndReturnsCanonicalUppercase()
    {
        Assert.True(IsinValidator.TryNormalize("ie00b4x9l533", out var normalized));
        Assert.Equal("IE00B4X9L533", normalized);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("IE00B4X9L53")]
    [InlineData("IE00B4X9L5339")]
    [InlineData("1E00B4X9L533")]
    [InlineData("IE00B4X9L53A")]
    [InlineData("IE00B4X9L53-")]
    [InlineData("IE00B4X9L534")]
    [InlineData("DE0002635308")]
    [InlineData(" IE00B4X9L533")]
    [InlineData("IE00B4X9L533 ")]
    public void TryNormalize_RejectsMalformedOrChecksumInvalidIsins(string? isin)
    {
        Assert.False(IsinValidator.TryNormalize(isin, out var normalized));
        Assert.Equal(string.Empty, normalized);
    }
}
