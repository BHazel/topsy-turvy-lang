namespace BWHazel.TopsyTurvy.Ast;

/// <summary>
/// Represents a function parameter with its declared name, type and source location.
/// </summary>
/// <remarks>
/// <para>
/// The <see cref="Type"/> corresponds to the <c>AS A &lt;type&gt;</c> annotation
///  that is required for every parameter in a <c>UNDER THE TERMS OF</c> clause.
/// </para>
/// <para>
/// A <see cref="LiteralType"/> alone
/// cannot say what an array holds or what a pointer refers to, so an array parameter also carries its
/// <c>ArrayElementType</c> and a pointer parameter its <c>PointeeType</c>.  For example,
/// <c>AS A LITTLE LIST OF YARN</c> is <see cref="LiteralType.Array"/> with an element type of
/// <see cref="LiteralType.String"/>, and <c>AS A GALLERY PICTURE OF PEER</c> is <see cref="LiteralType.Pointer"/>
/// with a pointee type of <see cref="LiteralType.Integer"/>.  At most one of the two is non-<c>null</c>.
/// </para>
/// </remarks>
/// <param name="Name">The parameter identifier as written.</param>
/// <param name="Type">The declared <see cref="LiteralType"/> for this parameter.</param>
/// <param name="Span">The source span covering the parameter identifier token.</param>
/// <param name="ArrayElementType">The declared element type, when <paramref name="Type"/> is <see cref="LiteralType.Array"/>; otherwise <c>null</c>.</param>
/// <param name="PointeeType">The declared pointee type, when <paramref name="Type"/> is <see cref="LiteralType.Pointer"/>; otherwise <c>null</c>.</param>
public record TypedParameter(string Name, LiteralType Type, SourceSpan Span, LiteralType? ArrayElementType = null, LiteralType? PointeeType = null);
