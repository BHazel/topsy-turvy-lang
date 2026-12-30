namespace BWHazel.TopsyTurvy.Ast.Types;

/// <summary>
/// Represents a written scalar type, such as <c>PEER</c>.
/// </summary>
/// <remarks>
/// <para>
/// For example, the following code in Topsy Turvy declares an unsigned 64-bit variable:
/// </para>
/// <code>
/// PRAY WELCOME BigCount AS A STANDING CHANCELLOR
/// </code>
/// <para>
/// The type <c>STANDING CHANCELLOR</c> would be represented in the AST as:
/// </para>
/// <code>
/// new ScalarTypeAnnotation()
/// {
///     Kind = LiteralType.UnsignedLong,
///     Span = new() { /* ... */ }
/// };
/// </code>
/// <para>
/// Please note examples have commented out sections for brevity.
/// </para>
/// </remarks>
public sealed class ScalarTypeAnnotation : TypeAnnotation
{
    /// <summary>
    /// Gets or initialises the kind of scalar written.
    /// </summary>
    public required LiteralType Kind { get; init; }
}
