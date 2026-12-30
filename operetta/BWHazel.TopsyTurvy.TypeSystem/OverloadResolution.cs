using System.Collections.Generic;

namespace BWHazel.TopsyTurvy.TypeSystem;

/// <summary>
/// Represents the outcome of resolving a call against overloads.
/// </summary>
/// <remarks>
/// <para>
/// <c>Outcome</c> says whether a call could be resolved and should be checked first.  <c>Match</c> is set only
/// for <see cref="OverloadOutcome.Matched"/>, and is one of the candidate objects given to
/// <see cref="OverloadResolver"/>, so everything known about that overload is available from it.
/// </para>
/// <para>
/// <c>ArityMatches</c> is filled whatever the outcome so that a failed call can be explained.  When it is empty
/// no overload takes that number of arguments. When it is not, the argument types were rejected or more than one
/// overload accepted them equally well.
/// </para>
/// </remarks>
/// <typeparam name="TCandidate">The kind of overload being chosen between.</typeparam>
/// <param name="Outcome">The result of the match.</param>
/// <param name="Match">The chosen overload when <paramref name="Outcome"/> is <see cref="OverloadOutcome.Matched"/>, otherwise <c>null</c>.</param>
/// <param name="ArityMatches">The overloads taking as many parameters as there are arguments, in the order they were given.</param>
public record OverloadResolution<TCandidate>(OverloadOutcome Outcome, TCandidate? Match, IReadOnlyList<TCandidate> ArityMatches)
    where TCandidate : class;
