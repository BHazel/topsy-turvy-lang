namespace BWHazel.TopsyTurvy.TypeSystem;

/// <summary>
/// Defines how a numeric literal relates to a numeric type it is to be given.
/// </summary>
public enum NumericLiteralFit
{
    /// <summary>The literal is not numeric, or cannot take this kind of type.</summary>
    NotApplicable,

    /// <summary>The literal can take the type.</summary>
    Fits,

    /// <summary>The literal is numeric but its value lies outside the range of the type.</summary>
    OutOfRange
}
