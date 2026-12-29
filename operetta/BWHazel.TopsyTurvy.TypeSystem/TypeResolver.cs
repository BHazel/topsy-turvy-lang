using System;
using BWHazel.TopsyTurvy.Ast;
using BWHazel.TopsyTurvy.Ast.Types;

namespace BWHazel.TopsyTurvy.TypeSystem;

/// <summary>
/// Resolves written types into the types they refer to.
/// </summary>
/// <remarks>
/// <para>
/// For example, the written type <c>LITTLE LIST OF PEER</c> is resolved as follows:
/// </para>
/// <code>
/// TypeAnnotation annotation = new ArrayTypeAnnotation()
/// {
///     Element = new ScalarTypeAnnotation()
///     {
///         Kind = LiteralType.Integer,
///         Span = new() { /* ... */ }
///     },
///     Span = new() { /* ... */ }
/// };
///
/// TopsyTurvyType type = TypeResolver.Resolve(annotation);
///
/// // type is new ArrayType(new ScalarType(LiteralType.Integer)).
/// </code>
/// <para>
/// A written <c>NAUGHT</c> resolves to <see cref="NullType"/>.  It is not a valid element or pointee type, so in
/// those positions it resolves to <see cref="ErrorType"/>.
/// </para>
/// </remarks>
public static class TypeResolver
{
    /// <summary>
    /// Resolves a type annotation.
    /// </summary>
    /// <param name="annotation">The annotation.</param>
    /// <returns>The resolved type.</returns>
    /// <exception cref="NotSupportedException">The annotation is of a kind with no resolution.</exception>
    public static TopsyTurvyType Resolve(TypeAnnotation annotation) => annotation switch
    {
        ScalarTypeAnnotation { Kind: LiteralType.Null } => new NullType(),
        ScalarTypeAnnotation scalar => new ScalarType(scalar.Kind),
        ArrayTypeAnnotation array => new ArrayType(ResolveInner(array.Element)),
        PointerTypeAnnotation pointer => new PointerType(ResolveInner(pointer.Pointee)),
        _ => throw new NotSupportedException($"Type annotation '{annotation.GetType().Name}' cannot be resolved.")
    };

    /// <summary>
    /// Resolves an element or pointee type.
    /// </summary>
    /// <param name="annotation">The written element or pointee type.</param>
    /// <returns>The type, or <see cref="ErrorType"/> for <c>NAUGHT</c>.</returns>
    /// <remarks>
    /// <c>NAUGHT</c> is not valid as the inner type and is treated as unknown.
    /// </remarks>
    private static TopsyTurvyType ResolveInner(TypeAnnotation annotation) =>
        annotation is ScalarTypeAnnotation { Kind: LiteralType.Null }
            ? new ErrorType()
            : Resolve(annotation);
}
