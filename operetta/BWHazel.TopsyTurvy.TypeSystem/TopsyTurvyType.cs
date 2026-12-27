using BWHazel.TopsyTurvy.Ast;

namespace BWHazel.TopsyTurvy.TypeSystem;

/// <summary>
/// Represents the resolved type of a value, variable, parameter or return value.
/// </summary>
/// <remarks>
/// <para>
/// A type is a single value however deeply it nests.
/// </para>
/// <para>
/// For example, the following code in Topsy Turvy declares an array of 64-bit integers:
/// </para>
/// <code>
/// PRAY WELCOME Scores AS A LITTLE LIST OF CHANCELLOR
/// </code>
/// <para>
/// The variable <c>Scores</c> would have the type:
/// </para>
/// <code>
/// new ArrayType(new ScalarType(LiteralType.Long));
/// </code>
/// </remarks>
public abstract record TopsyTurvyType
{
    /// <summary>
    /// Gets the name of the type as written in Topsy Turvy.
    /// </summary>
    public abstract string DisplayName { get; }
}
