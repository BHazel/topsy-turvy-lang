using System.Collections.Generic;
using BWHazel.TopsyTurvy.UtopIR.Emitters.Cil;

namespace BWHazel.TopsyTurvy.UtopIR.Tests.Emitters;

/// <summary>
/// Tests for the <see cref="CilNaming"/> class.
/// </summary>
public class CilNamingTests
{
    /// <summary>
    /// Tests that <see cref="CilNaming.IsValidNamespace"/> accepts a dot-separated list of valid identifiers.
    /// </summary>
    /// <param name="value">The namespace to check.</param>
    [Theory]
    [InlineData("Mikado")]
    [InlineData("Mikado.Titipu")]
    [InlineData("_Mikado.Titipu2")]
    public void IsValidNamespace_WithValidNamespace_ReturnsTrue(string value)
    {
        CilNaming.IsValidNamespace(value).ShouldBeTrue();
    }

    /// <summary>
    /// Tests that <see cref="CilNaming.IsValidNamespace"/> rejects an empty value, an empty segment, a segment starting with a digit and a segment with other characters.
    /// </summary>
    /// <param name="value">The namespace to check.</param>
    [Theory]
    [InlineData("")]
    [InlineData("Mikado..Titipu")]
    [InlineData(".Mikado")]
    [InlineData("Mikado.")]
    [InlineData("1Mikado")]
    [InlineData("Mikado.Titi-pu")]
    [InlineData("Mikado.Titipu*Town")]
    public void IsValidNamespace_WithInvalidNamespace_ReturnsFalse(string value)
    {
        CilNaming.IsValidNamespace(value).ShouldBeFalse();
    }

    /// <summary>
    /// Tests that <see cref="CilNaming.ToPascalCase"/> capitalises each word and removes separators.
    /// </summary>
    /// <param name="value">The text to convert.</param>
    /// <param name="expected">The expected Pascal Case name.</param>
    [Theory]
    [InlineData("my-helpers", "MyHelpers")]
    [InlineData("my_helper file", "MyHelperFile")]
    [InlineData("opera", "Opera")]
    [InlineData("Opera", "Opera")]
    public void ToPascalCase_WithSeparatedWords_ReturnsPascalCase(string value, string expected)
    {
        CilNaming.ToPascalCase(value).ShouldBe(expected);
    }

    /// <summary>
    /// Tests that <see cref="CilNaming.ToPascalCase"/> returns a valid identifier when the text starts with a digit or has no letters or digits.
    /// </summary>
    /// <param name="value">The text to convert.</param>
    /// <param name="expected">The expected identifier.</param>
    [Theory]
    [InlineData("2nd-act", "_2ndAct")]
    [InlineData("---", "_")]
    [InlineData("", "_")]
    public void ToPascalCase_WithUnusableText_ReturnsValidIdentifier(string value, string expected)
    {
        CilNaming.ToPascalCase(value).ShouldBe(expected);
    }

    /// <summary>
    /// Tests that <see cref="CilNaming.ToIdentifier"/> replaces invalid characters with underscores and prefixes a leading digit.
    /// </summary>
    /// <param name="value">The text to convert.</param>
    /// <param name="expected">The expected identifier.</param>
    [Theory]
    [InlineData("Titipu", "Titipu")]
    [InlineData("Titi-pu", "Titi_pu")]
    [InlineData("9lives", "_9lives")]
    [InlineData("", "_")]
    public void ToIdentifier_WithText_ReturnsValidIdentifier(string value, string expected)
    {
        CilNaming.ToIdentifier(value).ShouldBe(expected);
    }

    /// <summary>
    /// Tests that <see cref="CilNaming.ToNamespace"/> converts each dot-separated segment and drops empty segments.
    /// </summary>
    /// <param name="value">The text to convert.</param>
    /// <param name="expected">The expected namespace.</param>
    [Theory]
    [InlineData("Mikado.Titipu", "Mikado.Titipu")]
    [InlineData("my-app.v2", "my_app.v2")]
    [InlineData("Mikado..Titipu", "Mikado.Titipu")]
    public void ToNamespace_WithText_ReturnsValidNamespace(string value, string expected)
    {
        CilNaming.ToNamespace(value).ShouldBe(expected);
    }

    /// <summary>
    /// Tests that <see cref="CilNaming.JoinNamespace"/> joins the parts with dots and skips empty parts.
    /// </summary>
    [Fact]
    public void JoinNamespace_WithEmptyParts_SkipsThem()
    {
        IEnumerable<string> parts = ["", "Mikado", "", "Titipu"];

        CilNaming.JoinNamespace(parts).ShouldBe("Mikado.Titipu");
    }

    /// <summary>
    /// Tests that <see cref="CilNaming.JoinNamespace"/> returns an empty string when every part is empty.
    /// </summary>
    [Fact]
    public void JoinNamespace_WithOnlyEmptyParts_ReturnsEmpty()
    {
        CilNaming.JoinNamespace(["", ""]).ShouldBeEmpty();
    }
}
