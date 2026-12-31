using System.Collections.Generic;

namespace BWHazel.TopsyTurvy.Ast;

/// <summary>
/// Represents a try, catch and finally block.
/// </summary>
/// <remarks>
/// <para>
/// This corresponds to the <c>WITH THE GREATEST RESPECT,</c> ... <c>THAT CONCLUDES THE MATTER.</c> block
/// in Topsy Turvy.  The statements in <see cref="TryBlock"/> are guarded.  If a value is thrown within them,
/// (<c>A HIDEOUS CURSE ON</c>) the <see cref="CatchBlock"/>, <c>MODIFIED RAPTURE</c>, is executed with the
/// thrown value bound to <see cref="CaughtValueName"/> with type <see cref="LiteralType.String"/>.  The
/// <see cref="FinallyBlock"/>, <c>DONT GO,</c>, is executed however the block is left.
/// </para>
/// <para>
/// Both the catch and finally clauses are optional, although the parser requires at least one of them.  An
/// absent clause is <c>null</c>, which differs from a clause with no statements: an absent catch clause lets a
/// thrown value propagate, while an empty one discards it.
/// </para>
/// <para>
/// For example, the following block in Topsy Turvy:
/// </para>
/// <code>
/// WITH THE GREATEST RESPECT,
///     BEHOLD SUMMON RaffleVerdict WITH "Solicitor" IF YOU PLEASE.
/// MODIFIED RAPTURE, Grievance
///     BEHOLD Grievance
/// DONT GO,
///     BEHOLD "The raffle is closed."
/// THAT CONCLUDES THE MATTER.
/// </code>
/// <para>
/// would be represented in the AST as a <see cref="TryCatchNode"/> with:
/// * The <see cref="TryBlock"/> property set to a list containing a <see cref="PrintNode"/>.
/// * The <see cref="CatchBlock"/> property set to a list containing a <see cref="PrintNode"/>.
/// * The <see cref="CaughtValueName"/> property set to <c>Grievance</c>.
/// * The <see cref="FinallyBlock"/> property set to a list containing a <see cref="PrintNode"/>.
/// </para>
/// <para>
/// When parsed this would be represented in the AST as:
/// </para>
/// <code>
/// new TryCatchNode()
/// {
///     TryBlock =
///     [
///         new PrintNode()
///         {
///             Expression = new PrefixExpressionNode()
///             {
///                 Operator = Operator.Summon,
///                 Arguments =
///                 [
///                     new IdentifierNode() { Name = "RaffleVerdict", Span = new() { /* ... */ } },
///                     new LiteralNode() { Value = "Solicitor", Type = LiteralType.String, Span = new() { /* ... */ } }
///                 ],
///                 Span = new() { /* ... */ }
///             },
///             Span = new() { /* ... */ }
///         }
///     ],
///     CatchBlock =
///     [
///         new PrintNode() { Expression = new IdentifierNode() { Name = "Grievance", Span = new() { /* ... */ } }, Span = new() { /* ... */ } }
///     ],
///     CaughtValueName = "Grievance",
///     FinallyBlock =
///     [
///         new PrintNode() { Expression = new LiteralNode() { Value = "The raffle is closed.", Type = LiteralType.String, Span = new() { /* ... */ } }, Span = new() { /* ... */ } }
///     ],
///     Span = new() { /* ... */ }
/// };
/// </code>
/// <para>
/// Please note examples have commented out sections for brevity.
/// </para>
/// </remarks>
public class TryCatchNode : Statement
{
    /// <summary>
    /// Gets or initialises the block of guarded statements.
    /// </summary>
    public required IReadOnlyList<Statement> TryBlock { get; init; }

    /// <summary>
    /// Gets or initialises the block of statements to execute on exception, or <c>null</c> if there is no catch clause.
    /// </summary>
    public IReadOnlyList<Statement>? CatchBlock { get; init; }

    /// <summary>
    /// Gets or initialises the name bound to the caught value, or <c>null</c> if there is no catch clause.
    /// </summary>
    public string? CaughtValueName { get; init; }

    /// <summary>
    /// Gets or initialises the location of the caught value name alone, or <c>null</c> if it has no source position.
    /// </summary>
    public SourceSpan? CaughtValueNameSpan { get; init; }

    /// <summary>
    /// Gets or initialises the block of statements which always executes at the end of the block, or <c>null</c> if there is no finally clause.
    /// </summary>
    public IReadOnlyList<Statement>? FinallyBlock { get; init; }
}
