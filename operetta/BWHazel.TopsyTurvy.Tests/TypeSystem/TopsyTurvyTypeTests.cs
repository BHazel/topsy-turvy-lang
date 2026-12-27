using System;
using BWHazel.TopsyTurvy.Ast;
using BWHazel.TopsyTurvy.TypeSystem;
using Shouldly;
using Xunit;

namespace BWHazel.TopsyTurvy.Tests.TypeSystem;

/// <summary>
/// Tests for the <see cref="TopsyTurvyType"/> records.
/// </summary>
public class TopsyTurvyTypeTests
{
    /// <summary>
    /// Tests that the display name of a nested type names every level.
    /// </summary>
    [Fact]
    public void DisplayName_NestedType_NamesEveryLevel()
    {
        TopsyTurvyType type = new ArrayType(new PointerType(new ScalarType(LiteralType.UnsignedInteger)));

        string displayName = type.DisplayName;

        displayName.ShouldBe("LITTLE LIST OF GALLERY PICTURE OF STANDING PEER");
    }

    /// <summary>
    /// Tests that an undetermined inner type is left out of the display name.
    /// </summary>
    [Fact]
    public void DisplayName_UnknownInnerType_NamesOnlyTheOuterType()
    {
        TopsyTurvyType type = new ArrayType(new ErrorType());

        string displayName = type.DisplayName;

        displayName.ShouldBe("LITTLE LIST OF");
    }

    /// <summary>
    /// Tests that a scalar type cannot be made from a kind which is not a scalar.
    /// </summary>
    /// <param name="kind">The rejected kind.</param>
    [Theory]
    [InlineData(LiteralType.Null)]
    [InlineData(LiteralType.Array)]
    [InlineData(LiteralType.Pointer)]
    public void ScalarType_NonScalarKind_Throws(LiteralType kind)
    {
        Action create = () => _ = new ScalarType(kind);

        Should.Throw<ArgumentException>(create);
    }
}
