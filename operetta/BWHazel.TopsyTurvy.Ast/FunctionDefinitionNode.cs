using System.Collections.Generic;
using System.Text.Json.Serialization;
using BWHazel.TopsyTurvy.Ast.Types;

namespace BWHazel.TopsyTurvy.Ast;

/// <summary>
/// Represents a function definition.
/// </summary>
/// <remarks>
/// <para>
/// This corresponds to the <c>IT IS MY DUTY TO PERFORM</c> ... <c>MY DUTY IS DISCHARGED.</c>
/// function definition block in Topsy Turvy.  Every function definition consists of a
/// <see cref="Name"/> for the function, a list of typed <see cref="Parameters"/>, an optional
/// <see cref="ReturnTypeAnnotation"/>, and a <see cref="Body"/> of <see cref="Statement"/>s to execute
/// when the function is called.
/// </para>
/// <para>
/// Each parameter carries its name, declared type, and source location as a single <see cref="TypedParameter"/>.
/// The <see cref="ReturnTypeAnnotation"/> is <c>null</c> for void functions (those declared without <c>TO FIND</c>).
/// When non-null it holds the type that every <see cref="ReturnNode"/> in the body must evaluate to.  Parameter and
/// return types are written as <see cref="TypeAnnotation"/>, which for an array or a pointer also holds the element or pointee type.
/// </para>
/// <para>
/// For example, the following function sums the number of Conservative and Liberal lords:
/// </para>
/// <code>
/// IT IS MY DUTY TO PERFORM TotalLords UNDER THE TERMS OF Conservatives AS A PEER AND Liberals AS A PEER TO FIND PEER
///     AND SO I FIND SUM OF Conservatives AND Liberals
/// MY DUTY IS DISCHARGED.
/// </code>
/// <para>
/// would be represented in the AST as a <see cref="FunctionDefinitionNode"/> with:
/// * The <see cref="Name"/> property set to <c>TotalLords</c>.
/// * The <see cref="Parameters"/> property set to a list of two <see cref="TypedParameter"/> records: <c>Conservatives AS A PEER</c> and <c>Liberals AS A PEER</c>.
/// * The <see cref="ReturnTypeAnnotation"/> property set to a <see cref="ScalarTypeAnnotation"/> of kind <see cref="LiteralType"/><c>.Integer</c>.
/// * The <see cref="Body"/> property set to a list containing a single <see cref="ReturnNode"/>.
/// </para>
/// <para>
/// When parsed this would be represented in the AST as:
/// </para>
/// <code>
/// new FunctionDefinitionNode()
/// {
///     Name = "TotalLords",
///     Parameters =
///     [
///         new TypedParameter(
///             "Conservatives",
///             new ScalarTypeAnnotation()
///             {
///                 Kind = LiteralType.Integer,
///                 Span = new() { /* ... */ }
///             },
///             new() { /* ... */ }
///         ),
///         new TypedParameter(
///             "Liberals",
///             new ScalarTypeAnnotation()
///             {
///                 Kind = LiteralType.Integer,
///                 Span = new() { /* ... */ }
///             },
///             new() { /* ... */ }
///         )
///     ],
///     ReturnTypeAnnotation = new ScalarTypeAnnotation()
///     {
///         Kind = LiteralType.Integer,
///         Span = new() { /* ... */ }
///     },
///     Body =
///     [
///         new ReturnNode()
///         {
///             Value = new PrefixExpressionNode()
///             {
///                 Operator = Operator.Sum,
///                 Arguments =
///                 [
///                     new IdentifierNode() { Name = "Conservatives", Span = new() { /* ... */ } },
///                     new IdentifierNode() { Name = "Liberals", Span = new() { /* ... */ } }
///                 ],
///                 Span = new() { /* ... */ }
///             },
///             Span = new() { /* ... */ }
///         }
///     ],
///     Span = new() { /* ... */ }
/// };
/// </code>
/// <para>
/// Please note examples have commented out sections for brevity.
/// </para>
/// </remarks>
public class FunctionDefinitionNode : Statement
{
    /// <summary>
    /// Gets or initialises the name of the function.
    /// </summary>
    public required string Name { get; init; }

    /// <summary>
    /// Gets or initialises the source span of the <see cref="Name"/> identifier itself.
    /// </summary>
    /// <remarks>
    /// <see cref="Node.Span"/> covers the whole <c>IT IS MY DUTY TO PERFORM</c> ... <c>MY DUTY IS DISCHARGED.</c>
    /// statement, starting at that keyword, not the name; use <c>NameSpan</c> when only the position of the
    /// identifier itself is needed, e.g. in <c>SymbolTable</c>.
    /// </remarks>
    public required SourceSpan NameSpan { get; init; }

    /// <summary>
    /// Gets or initialises the list of typed parameters.
    /// </summary>
    public required IReadOnlyList<TypedParameter> Parameters { get; init; }

    /// <summary>
    /// Gets or initialises the declared return type of the function, or <c>null</c> if the function is void.
    /// </summary>
    public TypeAnnotation? ReturnTypeAnnotation { get; init; }

    /// <summary>
    /// Gets the kind of the return type, or <c>null</c> if the function is void.
    /// </summary>
    [JsonIgnore]
    public LiteralType? ReturnType => this.ReturnTypeAnnotation is null
        ? null
        : LegacyTypeKinds.KindOf(this.ReturnTypeAnnotation);

    /// <summary>
    /// Gets the element kind of a returned array, otherwise <c>null</c>.
    /// </summary>
    [JsonIgnore]
    public LiteralType? ReturnArrayElementType => LegacyTypeKinds.ElementKindOf(this.ReturnTypeAnnotation);

    /// <summary>
    /// Gets the pointee kind of a returned pointer, otherwise <c>null</c>.
    /// </summary>
    [JsonIgnore]
    public LiteralType? ReturnPointeeType => LegacyTypeKinds.PointeeKindOf(this.ReturnTypeAnnotation);

    /// <summary>
    /// Gets or initialises the block of statements in the function body.
    /// </summary>
    /// <remarks>
    /// Return statements are represented by <see cref="ReturnNode"/>.
    /// </remarks>
    public required IReadOnlyList<Statement> Body { get; init; }
}
