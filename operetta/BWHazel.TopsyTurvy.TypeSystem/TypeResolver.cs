using System;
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
        ScalarTypeAnnotation scalar => new ScalarType(scalar.Kind),
        ArrayTypeAnnotation array => new ArrayType(Resolve(array.Element)),
        PointerTypeAnnotation pointer => new PointerType(Resolve(pointer.Pointee)),
        _ => throw new NotSupportedException($"Type annotation '{annotation.GetType().Name}' cannot be resolved.")
    };
}
