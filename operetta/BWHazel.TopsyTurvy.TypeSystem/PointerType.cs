using BWHazel.TopsyTurvy.Ast;

namespace BWHazel.TopsyTurvy.TypeSystem;

/// <summary>
/// Represents a pointer type, written <c>GALLERY PICTURE OF</c>.
/// </summary>
/// <remarks>
/// <para>
/// For example, the following code in Topsy Turvy points at a <c>PEER</c> variable <c>Number</c>:
/// </para>
/// <code>
/// NumberPointer IS APPOINTED GALLERY PICTURE TO Number
/// </code>
/// <para>
/// The expression <c>GALLERY PICTURE TO Number</c> would have the type:
/// </para>
/// <code>
/// new PointerType(new ScalarType(LiteralType.Integer));
/// </code>
/// </remarks>
/// <param name="Pointee">The type referred to, or <see cref="ErrorType"/> when it could not be determined.</param>
public sealed record PointerType(TopsyTurvyType Pointee) : TopsyTurvyType
{
    /// <inheritdoc/>
    public override string DisplayName => this.Pointee is ErrorType
        ? Keywords.TypeNames.GalleryPictureOf
        : $"{Keywords.TypeNames.GalleryPictureOf} {this.Pointee.DisplayName}";
}
