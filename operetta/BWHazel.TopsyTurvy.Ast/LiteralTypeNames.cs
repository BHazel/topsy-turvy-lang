using System;
using BWHazel.TopsyTurvy.Ast.Types;

namespace BWHazel.TopsyTurvy.Ast;

/// <summary>
/// Converts <see cref="LiteralType"/> values to their Topsy Turvy display names.
/// </summary>
public static class LiteralTypeNames
{
    /// <summary>
    /// Converts a <see cref="LiteralType"/> to a user-friendly display name.
    /// </summary>
    /// <param name="type">The type.</param>
    /// <returns>The user-friendly display name.</returns>
    public static string ToDisplayName(LiteralType type) => type switch
    {
        LiteralType.Integer => Keywords.TypeNames.Peer,
        LiteralType.Long => Keywords.TypeNames.Chancellor,
        LiteralType.Short => Keywords.TypeNames.Pirate,
        LiteralType.SignedByte => Keywords.TypeNames.SausageRoll,
        LiteralType.UnsignedInteger => $"{Keywords.TypeNames.Standing} {Keywords.TypeNames.Peer}",
        LiteralType.UnsignedLong => $"{Keywords.TypeNames.Standing} {Keywords.TypeNames.Chancellor}",
        LiteralType.UnsignedShort => $"{Keywords.TypeNames.Standing} {Keywords.TypeNames.Pirate}",
        LiteralType.Byte => $"{Keywords.TypeNames.Standing} {Keywords.TypeNames.SausageRoll}",
        LiteralType.Double => Keywords.TypeNames.Fathom,
        LiteralType.Single => Keywords.TypeNames.Foot,
        LiteralType.String => Keywords.TypeNames.Yarn,
        LiteralType.Char => Keywords.TypeNames.Stitch,
        LiteralType.Boolean => Keywords.TypeNames.Decree,
        LiteralType.Null => Keywords.TypeNames.Naught,
        _ => "unknown"
    };

    /// <summary>
    /// Converts a written type to the Topsy Turvy keywords which express it.
    /// </summary>
    /// <param name="annotation">The written type.</param>
    /// <returns>The keywords, such as <c>LITTLE LIST OF PEER</c>.</returns>
    /// <exception cref="NotSupportedException">Thrown when the written type is not handled.</exception>
    public static string ToDisplayName(TypeAnnotation annotation) => annotation switch
    {
        ScalarTypeAnnotation scalar => ToDisplayName(scalar.Kind),
        ArrayTypeAnnotation array => $"{Keywords.TypeNames.LittleListOf} {ToDisplayName(array.Element)}",
        PointerTypeAnnotation pointer => $"{Keywords.TypeNames.GalleryPictureOf} {ToDisplayName(pointer.Pointee)}",
        _ => throw new NotSupportedException($"Type annotation '{annotation.GetType().Name}' is not supported.")
    };
}
