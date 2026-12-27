using BWHazel.TopsyTurvy.Ast;

namespace BWHazel.TopsyTurvy.TypeSystem;

/// <summary>
/// Represents one argument of a call being matched against overloads.
/// </summary>
/// <remarks>
/// <para>
/// This holds only what is needed to choose an overload.  The literal value is kept as a literal may take a
/// narrower type than its own, which a variable of the same type may not.
/// </para>
/// <para>
/// For example, the following code in Topsy Turvy calls a function with a <c>PEER</c> variable and a literal:
/// </para>
/// <code>
/// SUMMON describe WITH count AND 5 IF YOU PLEASE.
/// </code>
/// <para>
/// The two arguments would be represented as:
/// </para>
/// <code>
/// new OverloadArgument(new ScalarType(LiteralType.Integer));
/// new OverloadArgument(new ScalarType(LiteralType.Integer), LiteralValue: 5);
/// </code>
/// </remarks>
/// <param name="Type">The type of the argument, or <see cref="ErrorType"/> to leave it out of the match.</param>
/// <param name="LiteralValue">The value when the argument is written as a literal, otherwise <c>null</c>.</param>
public record OverloadArgument(TopsyTurvyType Type, object? LiteralValue = null);
