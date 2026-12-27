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
        LiteralType.Array => Keywords.TypeNames.LittleListOf,
        LiteralType.Pointer => Keywords.TypeNames.GalleryPictureOf,
        _ => "unknown"
    };

    /// <summary>
    /// Converts a <see cref="LiteralType"/> to a user-friendly display name, including the element type of an array or the pointee type of a pointer.
    /// </summary>
    /// <param name="type">The type.</param>
    /// <param name="elementType">The array element type, when <paramref name="type"/> is <see cref="LiteralType.Array"/>.</param>
    /// <param name="pointeeType">The pointee type, when <paramref name="type"/> is <see cref="LiteralType.Pointer"/>.</param>
    /// <returns>The user-friendly display name.</returns>
    /// <remarks>
    /// An array whose element type is <see cref="LiteralType.Integer"/> is shown as <c>LITTLE LIST OF PEER</c>, and a
    /// pointer whose pointee type is <see cref="LiteralType.Integer"/> as <c>GALLERY PICTURE OF PEER</c>.  A missing inner
    /// type gives just the keyword, and other types ignore both inner types.
    /// </remarks>
    public static string ToDisplayName(LiteralType type, LiteralType? elementType, LiteralType? pointeeType)
    {
        string displayName = ToDisplayName(type);

        if (type == LiteralType.Array && elementType is not null)
        {
            return $"{displayName} {ToDisplayName(elementType.Value)}";
        }

        if (type == LiteralType.Pointer && pointeeType is not null)
        {
            return $"{displayName} {ToDisplayName(pointeeType.Value)}";
        }

        return displayName;
    }
}
