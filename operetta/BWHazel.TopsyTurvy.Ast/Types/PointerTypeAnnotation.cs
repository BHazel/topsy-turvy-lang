namespace BWHazel.TopsyTurvy.Ast.Types;

/// <summary>
/// Represents a written pointer type, <c>GALLERY PICTURE OF</c> followed by the pointee type.
/// </summary>
/// <remarks>
/// <para>
/// For example, the following code in Topsy Turvy declares a pointer to a <c>PEER</c> value:
/// </para>
/// <code>
/// PRAY WELCOME NumberPointer AS A GALLERY PICTURE OF PEER
/// </code>
/// <para>
/// The type <c>GALLERY PICTURE OF PEER</c> would be represented in the AST as:
/// </para>
/// <code>
/// new PointerTypeAnnotation()
/// {
///     Pointee = new ScalarTypeAnnotation()
///     {
///         Kind = LiteralType.Integer, Span = new() { /* ... */ }
///     },
///     Span = new() { /* ... */ }
/// };
/// </code>
/// <para>
/// Please note examples have commented out sections for brevity.
/// </para>
/// </remarks>
public sealed class PointerTypeAnnotation : TypeAnnotation
{
    /// <summary>
    /// Gets or initialises the pointee type written.
    /// </summary>
    public required TypeAnnotation Pointee { get; init; }
}
