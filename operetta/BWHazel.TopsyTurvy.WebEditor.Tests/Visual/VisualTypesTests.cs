using System;
using System.Linq;
using BWHazel.TopsyTurvy.Ast;
using BWHazel.TopsyTurvy.TypeSystem;
using BWHazel.TopsyTurvy.WebEditor.Visual;

namespace BWHazel.TopsyTurvy.WebEditor.Tests.Visual;

/// <summary>
/// Tests for the <see cref="VisualTypes"/> class.
/// </summary>
public class VisualTypesTests
{
    /// <summary>
    /// Tests that <see cref="VisualTypes.ScalarTypes"/> offers every <see cref="LiteralType"/> value except null.
    /// </summary>
    [Fact]
    public void ScalarTypes_Always_ContainsEveryLiteralTypeExceptNull()
    {
        LiteralType[] expected = [.. Enum.GetValues<LiteralType>().Where(kind => kind != LiteralType.Null)];

        LiteralType?[] offered = [.. VisualTypes.ScalarTypes.Select(VisualTypes.KindOf)];

        offered.ShouldBe(expected.Cast<LiteralType?>());
    }

    /// <summary>
    /// Tests that <see cref="VisualTypes.DeclarableTypes"/> ends with an array and a pointer whose inner types are unchosen.
    /// </summary>
    [Fact]
    public void DeclarableTypes_Always_IncludesUnchosenArrayAndPointer()
    {
        TopsyTurvyType[] expected = [new ArrayType(new ErrorType()), new PointerType(new ErrorType())];

        TopsyTurvyType[] offered = [.. VisualTypes.DeclarableTypes.Skip(VisualTypes.ScalarTypes.Count)];

        offered.ShouldBe(expected);
    }

    /// <summary>
    /// Tests that <see cref="VisualTypes.Including"/> adds <c>NAUGHT</c> to the choices only when it is the current type.
    /// </summary>
    [Fact]
    public void Including_CurrentIsNaught_AddsNaughtToChoices()
    {
        NullType current = new();

        TopsyTurvyType[] choices = [.. VisualTypes.Including(VisualTypes.ScalarTypes, current)];

        choices.ShouldContain(current);
        choices.Length.ShouldBe(VisualTypes.ScalarTypes.Count + 1);
    }

    /// <summary>
    /// Tests that <see cref="VisualTypes.Element"/> returns <c>null</c> when no element type has been chosen.
    /// </summary>
    [Fact]
    public void Element_UnchosenElement_ReturnsNull()
    {
        ArrayType array = new(new ErrorType());

        TopsyTurvyType? element = VisualTypes.Element(array);

        element.ShouldBeNull();
    }

    /// <summary>
    /// Tests that <see cref="VisualTypes.Pointee"/> returns the chosen pointee type.
    /// </summary>
    [Fact]
    public void Pointee_ChosenPointee_ReturnsPointeeType()
    {
        PointerType pointer = new(new ScalarType(LiteralType.Integer));

        TopsyTurvyType? pointee = VisualTypes.Pointee(pointer);

        pointee.ShouldBe(new ScalarType(LiteralType.Integer));
    }

    /// <summary>
    /// Tests that <see cref="VisualTypes.ToAnnotation"/> writes the fallback kind for an unchosen element type.
    /// </summary>
    [Fact]
    public void ToAnnotation_UnchosenElement_WritesFallbackKind()
    {
        SourceSpan span = new(new SourceLocation(1, 1), new SourceLocation(1, 2));

        TopsyTurvyType written = VisualTypes.FromAnnotation(
            VisualTypes.ToAnnotation(new ArrayType(new ErrorType()), LiteralType.String, span));

        written.ShouldBe(new ArrayType(new ScalarType(LiteralType.String)));
    }
}
