namespace BWHazel.TopsyTurvy.Ast.Types;

/// <summary>
/// Represents a type as written in source code.
/// </summary>
/// <remarks>
/// Kept apart from <c>TopsyTurvyType</c> because the parser cannot tell what a name refers to
/// whereas <c>TypeResolver</c> turns one into the other.
/// <para>
/// For example, the following code in Topsy Turvy declares a <c>PEER</c> variable:
/// </para>
/// <code>
/// PRAY WELCOME Number AS A PEER
/// </code>
/// <para>
/// The type written after <c>AS A</c> would be represented in the AST by a subclass of
/// <see cref="TypeAnnotation"/>, here a <see cref="ScalarTypeAnnotation"/>:
/// </para>
/// <code>
/// new ScalarTypeAnnotation()
/// {
///     Kind = LiteralType.Integer,
///     Span = new() { /* ... */ }
/// };
/// </code>
/// <para>
/// Please note examples have commented out sections for brevity.
/// </para>
/// </remarks>
public abstract class TypeAnnotation : Node;
