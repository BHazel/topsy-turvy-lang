using System;
using BWHazel.TopsyTurvy.Ast;

namespace BWHazel.TopsyTurvy.TypeSystem;

/// <summary>
/// Represents a type which wraps no other type, such as <c>PEER</c> or <c>YARN</c>.
/// </summary>
/// <remarks>
/// <para>
/// For example, the following code in Topsy Turvy declares a <c>PEER</c> variable:
/// </para>
/// <code>
/// PRAY WELCOME Number AS A PEER
/// </code>
/// <para>
/// The variable <c>Number</c> would have the type:
/// </para>
/// <code>
/// new ScalarType(LiteralType.Integer);
/// </code>
/// </remarks>
public sealed record ScalarType : TopsyTurvyType
{
    /// <summary>
    /// Initialises a new instance of the <see cref="ScalarType"/> record.
    /// </summary>
    /// <param name="kind">The kind of scalar.</param>
    /// <exception cref="ArgumentException">The kind is not a scalar, being null, an array or a pointer.</exception>
    public ScalarType(LiteralType kind)
    {
        if (kind is LiteralType.Null or LiteralType.Array or LiteralType.Pointer)
        {
            throw new ArgumentException($"'{kind}' is not a scalar type.", nameof(kind));
        }

        this.Kind = kind;
    }

    /// <summary>
    /// Gets the kind of scalar.
    /// </summary>
    public LiteralType Kind { get; }

    /// <inheritdoc/>
    public override string DisplayName => LiteralTypeNames.ToDisplayName(this.Kind);
}
