namespace BWHazel.TopsyTurvy.Ast.Types;

/// <summary>
/// Represents a written array type, <c>LITTLE LIST OF</c> followed by the element type.
/// </summary>
/// <remarks>
/// <para>
/// For example, the following code in Topsy Turvy declares an array of strings:
/// </para>
/// <code>
/// PRAY WELCOME miscreants AS A LITTLE LIST OF YARN
/// </code>
/// <para>
/// The type <c>LITTLE LIST OF YARN</c> would be represented in the AST as:
/// </para>
/// <code>
/// new ArrayTypeAnnotation()
/// {
///     Element = new ScalarTypeAnnotation()
///     {
///         Kind = LiteralType.String, Span = new() { /* ... */ }
///     },
///     Span = new() { /* ... */ }
/// };
/// </code>
/// <para>
/// Please note examples have commented out sections for brevity.
/// </para>
/// </remarks>
public sealed class ArrayTypeAnnotation : TypeAnnotation
{
    /// <summary>
    /// Gets or initialises the element type written.
    /// </summary>
    public required TypeAnnotation Element { get; init; }
}
