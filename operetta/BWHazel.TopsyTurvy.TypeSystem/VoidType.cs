namespace BWHazel.TopsyTurvy.TypeSystem;

/// <summary>
/// Represents the absence of a value, such as the result of a function with no <c>TO FIND</c> type.
/// </summary>
/// <remarks>
/// <para>
/// <b>This is a type of the compiler and toolchain rather than a Topsy Turvy type as it cannot be written
/// in a type annotation.  In the language, a function returning no value simply omits <c>TO FIND</c>.</b>
/// </para>
/// <para>
/// For example, the following code in Topsy Turvy calls a function declared with no <c>TO FIND</c> type:
/// </para>
/// <code>
/// SUMMON greet WITH "Ko-Ko" IF YOU PLEASE.
/// </code>
/// <para>
/// The call would have the type:
/// </para>
/// <code>
/// new VoidType();
/// </code>
/// </remarks>
public sealed record VoidType : TopsyTurvyType
{
    /// <inheritdoc/>
    public override string DisplayName => "void";
}
