using BWHazel.TopsyTurvy.Ast;
using BWHazel.TopsyTurvy.TypeSystem;

namespace BWHazel.TopsyTurvy.TypeChecker;

/// <summary>
/// Builds a <see cref="TopsyTurvyType"/> from the separate type fields of the current AST and bindings.
/// </summary>
/// <remarks>
/// This is temporary: it will be removed once the AST and bindings carry a single type.
/// </remarks>
internal static class DeclaredTypes
{
    /// <summary>
    /// Builds a type from a kind and whatever it wraps.
    /// </summary>
    /// <param name="type">The kind of type.</param>
    /// <param name="elementType">The element type, when <paramref name="type"/> is an array.</param>
    /// <param name="pointeeType">The pointee type, when <paramref name="type"/> is a pointer.</param>
    /// <returns>The type, with <see cref="ErrorType"/> for a missing or <c>NAUGHT</c> inner type.</returns>
    public static TopsyTurvyType From(LiteralType type, LiteralType? elementType, LiteralType? pointeeType) => type switch
    {
        LiteralType.Null => new NullType(),
        LiteralType.Array => new ArrayType(Inner(elementType)),
        LiteralType.Pointer => new PointerType(Inner(pointeeType)),
        _ => new ScalarType(type)
    };

    /// <summary>
    /// Builds a return type, where the absence of a kind means a void function.
    /// </summary>
    /// <param name="type">The kind of type, or <c>null</c> for void.</param>
    /// <param name="elementType">The element type, when <paramref name="type"/> is an array.</param>
    /// <param name="pointeeType">The pointee type, when <paramref name="type"/> is a pointer.</param>
    /// <returns>The return type.</returns>
    public static TopsyTurvyType FromReturn(LiteralType? type, LiteralType? elementType, LiteralType? pointeeType) =>
        type is null
            ? new VoidType()
            : From(type.Value, elementType, pointeeType);

    /// <summary>
    /// Builds an element or pointee type.
    /// </summary>
    /// <param name="type">The kind of the inner type.</param>
    /// <returns>The inner type.</returns>
    private static TopsyTurvyType Inner(LiteralType? type) =>
        type is null or LiteralType.Null
            ? new ErrorType()
            : From(type.Value, elementType: null, pointeeType: null);
}
