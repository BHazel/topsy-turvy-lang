using System;
using System.Collections.Generic;
using System.Linq;
using BWHazel.TopsyTurvy.TypeSystem;

namespace BWHazel.TopsyTurvy.TypeChecker;

/// <summary>
/// Represents the compile-time signature of a Topsy Turvy function.
/// </summary>
/// <remarks>
/// Signatures compare by the contents of their parameter list.
/// </remarks>
/// <param name="ParameterTypes">The declared type of each parameter, in declaration order.</param>
/// <param name="ReturnType">The declared return type, or <see cref="VoidType"/> for void functions.</param>
public record FunctionSignature(IReadOnlyList<TopsyTurvyType> ParameterTypes, TopsyTurvyType ReturnType)
{
    /// <summary>
    /// Determines whether another signature has the same parameter and return types.
    /// </summary>
    /// <param name="other">The signature to compare against.</param>
    /// <returns><c>true</c> when the signatures are the same, otherwise <c>false</c>.</returns>
    public virtual bool Equals(FunctionSignature? other) =>
        other is not null
        && this.ReturnType == other.ReturnType
        && this.HasSameParameterTypes(other);

    /// <summary>
    /// Determines whether another signature has the same parameter types, including array element and pointee types.
    /// </summary>
    /// <param name="otherSignature">The signature to compare against.</param>
    /// <returns><c>true</c> when both signatures declare identical parameter types, otherwise <c>false</c>.</returns>
    /// <remarks>
    /// Two overloads that differ only in an array element type or a pointee type are distinct, so this is the
    /// test for a duplicate declaration.
    /// </remarks>
    public bool HasSameParameterTypes(FunctionSignature otherSignature) =>
        this.ParameterTypes.SequenceEqual(otherSignature.ParameterTypes);

    /// <inheritdoc/>
    public override int GetHashCode()
    {
        HashCode hash = new();
        hash.Add(this.ReturnType);
        foreach (TopsyTurvyType parameterType in this.ParameterTypes)
        {
            hash.Add(parameterType);
        }

        return hash.ToHashCode();
    }
}
