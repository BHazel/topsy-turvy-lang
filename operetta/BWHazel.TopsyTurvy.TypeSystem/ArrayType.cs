using BWHazel.TopsyTurvy.Ast;

namespace BWHazel.TopsyTurvy.TypeSystem;

/// <summary>
/// Represents an array type, written <c>LITTLE LIST OF</c>.
/// </summary>
/// <remarks>
/// <para>
/// For example, the following code in Topsy Turvy declares an array of strings:
/// </para>
/// <code>
/// PRAY WELCOME miscreants AS A LITTLE LIST OF YARN
/// </code>
/// <para>
/// The variable <c>miscreants</c> would have the type:
/// </para>
/// <code>
/// new ArrayType(new ScalarType(LiteralType.String));
/// </code>
/// </remarks>
/// <param name="Element">The type of each element, or <see cref="ErrorType"/> when it could not be determined.</param>
public sealed record ArrayType(TopsyTurvyType Element) : TopsyTurvyType
{
    /// <inheritdoc/>
    public override string DisplayName => this.Element is ErrorType
        ? Keywords.TypeNames.LittleListOf
        : $"{Keywords.TypeNames.LittleListOf} {this.Element.DisplayName}";
}
