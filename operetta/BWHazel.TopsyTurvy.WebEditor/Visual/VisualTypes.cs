using System;
using System.Collections.Generic;
using System.Linq;
using BWHazel.TopsyTurvy.Ast;
using BWHazel.TopsyTurvy.Ast.Types;
using BWHazel.TopsyTurvy.TypeSystem;

namespace BWHazel.TopsyTurvy.WebEditor.Visual;

/// <summary>
/// Provides the types offered by the visual editor and converts between them and written types.
/// </summary>
/// <remarks>
/// An array or pointer whose element or pointee type has not yet been chosen holds an <see cref="ErrorType"/> there.
/// </remarks>
public static class VisualTypes
{
    /// <summary>
    /// The scalar types which can be chosen.
    /// </summary>
    public static readonly IReadOnlyList<TopsyTurvyType> ScalarTypes =
        [.. Enum.GetValues<LiteralType>()
            .Where(static kind => kind != LiteralType.Null)
            .Select(static kind => new ScalarType(kind))];

    /// <summary>
    /// The types which can be chosen as the type of a variable, parameter or return value.
    /// </summary>
    public static readonly IReadOnlyList<TopsyTurvyType> DeclarableTypes =
        [.. ScalarTypes, new ArrayType(new ErrorType()), new PointerType(new ErrorType())];

    /// <summary>
    /// Gets a list of choices which also contains the current type, so that it can always be shown.
    /// </summary>
    /// <param name="choices">The types normally offered.</param>
    /// <param name="current">The currently chosen type.</param>
    /// <returns>The choices, with <c>NAUGHT</c> added when it is the current type.</returns>
    public static IReadOnlyList<TopsyTurvyType> Including(IReadOnlyList<TopsyTurvyType> choices, TopsyTurvyType? current) =>
        current is NullType
            ? [.. choices, current]
            : choices;

    /// <summary>
    /// Gets the outer form of a type, without its element or pointee type.
    /// </summary>
    /// <param name="type">The type.</param>
    /// <returns>The matching entry of <see cref="DeclarableTypes"/> for an array or pointer, otherwise the type itself.</returns>
    public static TopsyTurvyType? Outer(TopsyTurvyType? type) => type switch
    {
        ArrayType => new ArrayType(new ErrorType()),
        PointerType => new PointerType(new ErrorType()),
        _ => type
    };

    /// <summary>
    /// Gets the chosen element type of an array.
    /// </summary>
    /// <param name="type">The type.</param>
    /// <returns>The element type, or <c>null</c> if the type is not an array or no element type has been chosen.</returns>
    public static TopsyTurvyType? Element(TopsyTurvyType? type) =>
        type is ArrayType { Element: not ErrorType } array
            ? array.Element
            : null;

    /// <summary>
    /// Gets the chosen pointee type of a pointer.
    /// </summary>
    /// <param name="type">The type.</param>
    /// <returns>The pointee type, or <c>null</c> if the type is not a pointer or no pointee type has been chosen.</returns>
    public static TopsyTurvyType? Pointee(TopsyTurvyType? type) =>
        type is PointerType { Pointee: not ErrorType } pointer
            ? pointer.Pointee
            : null;

    /// <summary>
    /// Gets the type of a literal kind.
    /// </summary>
    /// <param name="kind">The literal kind.</param>
    /// <returns>The type.</returns>
    public static TopsyTurvyType Scalar(LiteralType kind) =>
        kind == LiteralType.Null
            ? new NullType()
            : new ScalarType(kind);

    /// <summary>
    /// Gets the literal kind of a type.
    /// </summary>
    /// <param name="type">The type.</param>
    /// <returns>The kind, or <c>null</c> if the type is not a scalar or <c>NAUGHT</c>.</returns>
    public static LiteralType? KindOf(TopsyTurvyType? type) => type switch
    {
        ScalarType scalar => scalar.Kind,
        NullType => LiteralType.Null,
        _ => null
    };

    /// <summary>
    /// Gets the type of a written type, keeping a written <c>NAUGHT</c> wherever it appears.
    /// </summary>
    /// <param name="annotation">The written type.</param>
    /// <returns>The type.</returns>
    /// <exception cref="NotSupportedException">Thrown when the written type is not handled.</exception>
    public static TopsyTurvyType FromAnnotation(TypeAnnotation annotation) => annotation switch
    {
        ScalarTypeAnnotation scalar => Scalar(scalar.Kind),
        ArrayTypeAnnotation array => new ArrayType(FromAnnotation(array.Element)),
        PointerTypeAnnotation pointer => new PointerType(FromAnnotation(pointer.Pointee)),
        _ => throw new NotSupportedException($"Type annotation '{annotation.GetType().Name}' is not supported.")
    };

    /// <summary>
    /// Builds the written form of a type.
    /// </summary>
    /// <param name="type">The type.</param>
    /// <param name="fallbackKind">The kind to write where no element or pointee type has been chosen.</param>
    /// <param name="span">The source span to give the written type.</param>
    /// <returns>The written type.</returns>
    /// <exception cref="NotSupportedException">Thrown when the type cannot be written.</exception>
    public static TypeAnnotation ToAnnotation(TopsyTurvyType type, LiteralType fallbackKind, SourceSpan span) => type switch
    {
        ScalarType scalar => new ScalarTypeAnnotation() { Kind = scalar.Kind, Span = span },
        NullType => new ScalarTypeAnnotation() { Kind = LiteralType.Null, Span = span },
        ErrorType => new ScalarTypeAnnotation() { Kind = fallbackKind, Span = span },
        ArrayType array => new ArrayTypeAnnotation() { Element = ToAnnotation(array.Element, fallbackKind, span), Span = span },
        PointerType pointer => new PointerTypeAnnotation() { Pointee = ToAnnotation(pointer.Pointee, fallbackKind, span), Span = span },
        _ => throw new NotSupportedException($"Type '{type.DisplayName}' cannot be written.")
    };
}
