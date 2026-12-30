namespace BWHazel.TopsyTurvy.TypeSystem;

/// <summary>
/// Represents a type which could not be determined due to an error already reported.
/// </summary>
/// <remarks>
/// <para>
/// <b>This is a type of the compiler and toolchain rather than a Topsy Turvy type as it cannot be written
/// in a type annotation.  It exists only while a programme is being analysed.</b>
/// </para>
/// <para>
/// The type rules accept it everywhere, so that one mistake does not produce a chain of further diagnostics.
/// </para>
/// <para>
/// For example, the following code in Topsy Turvy uses a variable which was never declared:
/// </para>
/// <code>
/// BEHOLD Missing
/// </code>
/// <para>
/// Once the error is reported, the expression <c>Missing</c> would have the type:
/// </para>
/// <code>
/// new ErrorType();
/// </code>
/// </remarks>
public sealed record ErrorType : TopsyTurvyType
{
    /// <inheritdoc/>
    public override string DisplayName => "unknown";
}
