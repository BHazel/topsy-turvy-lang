using System;

namespace BWHazel.TopsyTurvy.Ast.Types;

/// <summary>
/// Converts between written types and the separate kind, element kind and pointee kind form of a type.
/// </summary>
/// <remarks>
/// A temporary bridge for code which still describes a type as separate <see cref="LiteralType"/> values.
/// </remarks>
public static class LegacyTypeKinds
{
    /// <summary>
    /// Gets the outer kind of a written type.
    /// </summary>
    /// <param name="annotation">The written type.</param>
    /// <returns>The kind.</returns>
    /// <exception cref="NotSupportedException">Thrown when the written type is not handled.</exception>
    public static LiteralType KindOf(TypeAnnotation annotation) => annotation switch
    {
        ScalarTypeAnnotation scalar => scalar.Kind,
        ArrayTypeAnnotation => LiteralType.Array,
        PointerTypeAnnotation => LiteralType.Pointer,
        _ => throw new NotSupportedException($"Type annotation '{annotation.GetType().Name}' is not supported.")
    };

    /// <summary>
    /// Gets the element kind of a written array type.
    /// </summary>
    /// <param name="annotation">The written type, if any.</param>
    /// <returns>The element kind, or <c>null</c> if the type is not an array.</returns>
    public static LiteralType? ElementKindOf(TypeAnnotation? annotation) =>
        annotation is ArrayTypeAnnotation array
            ? KindOf(array.Element)
            : null;

    /// <summary>
    /// Gets the pointee kind of a written pointer type.
    /// </summary>
    /// <param name="annotation">The written type, if any.</param>
    /// <returns>The pointee kind, or <c>null</c> if the type is not a pointer.</returns>
    public static LiteralType? PointeeKindOf(TypeAnnotation? annotation) =>
        annotation is PointerTypeAnnotation pointer
            ? KindOf(pointer.Pointee)
            : null;

    /// <summary>
    /// Builds a written type from its separate kinds.
    /// </summary>
    /// <param name="kind">The outer kind.</param>
    /// <param name="elementKind">The element kind of an array.</param>
    /// <param name="pointeeKind">The pointee kind of a pointer.</param>
    /// <param name="span">The source span to give the written type.</param>
    /// <returns>The written type, in which a missing element or pointee kind is <c>NAUGHT</c>.</returns>
    public static TypeAnnotation Annotate(LiteralType kind, LiteralType? elementKind, LiteralType? pointeeKind, SourceSpan span) => kind switch
    {
        LiteralType.Array => ArrayOf(elementKind, span),
        LiteralType.Pointer => PointerTo(pointeeKind, span),
        _ => new ScalarTypeAnnotation()
        {
            Kind = kind,
            Span = span
        }
    };

    /// <summary>
    /// Builds a written array type.
    /// </summary>
    /// <param name="elementKind">The element kind.</param>
    /// <param name="span">The source span to give the written type.</param>
    /// <returns>The written array type.</returns>
    public static ArrayTypeAnnotation ArrayOf(LiteralType? elementKind, SourceSpan span) => new()
    {
        Element = new ScalarTypeAnnotation()
        {
            Kind = elementKind ?? LiteralType.Null,
            Span = span
        },
        Span = span
    };

    /// <summary>
    /// Builds a written pointer type.
    /// </summary>
    /// <param name="pointeeKind">The pointee kind.</param>
    /// <param name="span">The source span to give the written type.</param>
    /// <returns>The written pointer type.</returns>
    public static PointerTypeAnnotation PointerTo(LiteralType? pointeeKind, SourceSpan span) => new()
    {
        Pointee = new ScalarTypeAnnotation()
        {
            Kind = pointeeKind ?? LiteralType.Null,
            Span = span
        },
        Span = span
    };
}
