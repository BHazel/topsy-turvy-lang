namespace BWHazel.TopsyTurvy.TypeSystem;

/// <summary>
/// Defines the result of matching a call against overloads.
/// </summary>
public enum OverloadOutcome
{
    /// <summary>Exactly one overload matches best.</summary>
    Matched,

    /// <summary>Two or more overloads match equally well.</summary>
    Ambiguous,

    /// <summary>No overload accepts the arguments.</summary>
    NoMatch
}
