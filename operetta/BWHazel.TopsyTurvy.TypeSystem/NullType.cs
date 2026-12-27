using BWHazel.TopsyTurvy.Ast;

namespace BWHazel.TopsyTurvy.TypeSystem;

/// <summary>
/// Represents the type of the <c>NAUGHT</c> literal.
/// </summary>
/// <remarks>
/// <para>
/// <b>This is a type of the compiler and toolchain rather than a Topsy Turvy type as it cannot be written
/// in a type annotation.  In the language, <c>NAUGHT</c> is a value and not a type.</b>
/// </para>
/// <para>
/// For example, the following code in Topsy Turvy declares a string variable with no value:
/// </para>
/// <code>
/// PRAY WELCOME Name AS A YARN BEING NAUGHT
/// </code>
/// <para>
/// The expression <c>NAUGHT</c> would have the type:
/// </para>
/// <code>
/// new NullType();
/// </code>
/// </remarks>
public sealed record NullType : TopsyTurvyType
{
    /// <inheritdoc/>
    public override string DisplayName => Keywords.TypeNames.Naught;
}
