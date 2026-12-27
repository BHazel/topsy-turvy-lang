using System.Collections.Generic;
using System.Linq;
using BWHazel.TopsyTurvy.Ast;

namespace BWHazel.TopsyTurvy.TypeChecker;

/// <summary>
/// Represents the compile-time signature of a Topsy Turvy function.
/// </summary>
/// <param name="ParameterTypes">The declared type of each parameter, in declaration order.</param>
/// <param name="ReturnType">The declared return type, or <c>null</c> for void functions.</param>
/// <param name="ParameterArrayElementTypes">
/// The declared array element type of each parameter, in declaration order and with the same length as
/// <paramref name="ParameterTypes"/>; an entry is <c>null</c> for a parameter that is not an array.
/// </param>
/// <param name="ReturnArrayElementType">The declared array element type of the return type, or <c>null</c> when the function does not return an array.</param>
/// <param name="ParameterPointeeTypes">
/// The declared pointee type of each parameter, in declaration order and with the same length as
/// <paramref name="ParameterTypes"/>; an entry is <c>null</c> for a parameter that is not a pointer.
/// </param>
/// <param name="ReturnPointeeType">The declared pointee type of the return type, or <c>null</c> when the function does not return a pointer.</param>
public record FunctionSignature(
    IReadOnlyList<LiteralType> ParameterTypes,
    LiteralType? ReturnType,
    IReadOnlyList<LiteralType?> ParameterArrayElementTypes,
    LiteralType? ReturnArrayElementType,
    IReadOnlyList<LiteralType?> ParameterPointeeTypes,
    LiteralType? ReturnPointeeType)
{
    /// <summary>
    /// Gets the declared array element type of the parameter at a position.
    /// </summary>
    /// <param name="index">The zero-based parameter position.</param>
    /// <returns>The element type, or <c>null</c> when the parameter is not an array.</returns>
    public LiteralType? GetParameterArrayElementType(int index) => this.ParameterArrayElementTypes[index];

    /// <summary>
    /// Gets the declared pointee type of the parameter at a position.
    /// </summary>
    /// <param name="index">The zero-based parameter position.</param>
    /// <returns>The pointee type, or <c>null</c> when the parameter is not a pointer.</returns>
    public LiteralType? GetParameterPointeeType(int index) => this.ParameterPointeeTypes[index];

    /// <summary>
    /// Determines whether another signature has the same parameter types, including array element and pointee types.
    /// </summary>
    /// <param name="otherSignature">The signature to compare against.</param>
    /// <returns><c>true</c> when both signatures declare identical parameter types, array element types and pointee types; otherwise <c>false</c>.</returns>
    /// <remarks>
    /// Two overloads that differ only in an array element type or a pointee type are distinct, so this is the
    /// test for a duplicate declaration.
    /// </remarks>
    public bool HasSameParameterTypes(FunctionSignature otherSignature) =>
        this.ParameterTypes.SequenceEqual(otherSignature.ParameterTypes)
        && Enumerable.Range(0, this.ParameterTypes.Count)
            .All(index => this.GetParameterArrayElementType(index) == otherSignature.GetParameterArrayElementType(index)
                && this.GetParameterPointeeType(index) == otherSignature.GetParameterPointeeType(index));
}
