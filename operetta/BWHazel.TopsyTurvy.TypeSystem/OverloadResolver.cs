using System;
using System.Collections.Generic;

namespace BWHazel.TopsyTurvy.TypeSystem;

/// <summary>
/// Chooses between overloads by the types of the arguments to a call.
/// </summary>
/// <remarks>
/// <para>
/// For example, the following code in Topsy Turvy declares two overloads and calls one of them:
/// </para>
/// <code>
/// IT IS MY DUTY TO PERFORM describe UNDER THE TERMS OF value AS A PEER
///   BEHOLD "a whole number"
/// MY DUTY IS DISCHARGED.
///
/// IT IS MY DUTY TO PERFORM describe UNDER THE TERMS OF value AS A YARN
///   BEHOLD "a piece of text"
/// MY DUTY IS DISCHARGED.
///
/// SUMMON describe WITH 5 IF YOU PLEASE.
/// </code>
/// <para>
/// Each overload can be represented by its parameter types, and resolving that call written as:
/// </para>
/// <code>
/// TopsyTurvyType[] describePeer = [new ScalarType(LiteralType.Integer)];
/// TopsyTurvyType[] describeYarn = [new ScalarType(LiteralType.String)];
///
/// OverloadResolution&lt;TopsyTurvyType[]&gt; resolution = OverloadResolver.Resolve(
///     candidates: [describePeer, describeYarn],
///     parameterTypes: candidate =&gt; candidate,
///     arguments: [new OverloadArgument(new ScalarType(LiteralType.Integer), LiteralValue: 5)]);
///
/// // resolution.Outcome is OverloadOutcome.Matched.
/// // resolution.Match is describePeer.
/// // resolution.ArityMatches holds describePeer and describeYarn.
/// </code>
/// <para>
/// A candidate may be of any type, and the match returned is one of the objects passed in.  The
/// <c>parameterTypes</c> function tells the resolver where a candidate keeps its parameter types: above the
/// candidate is that list itself, so it is returned unchanged.  Had each overload instead been a
/// <c>Duty(string Description, TopsyTurvyType[] Parameters)</c> record, the function would be
/// <c>duty =&gt; duty.Parameters</c> and the match a whole <c>Duty</c>, description included.
/// </para>
/// </remarks>
public static class OverloadResolver
{
    /// <summary>
    /// Resolves a call against a set of overloads.
    /// </summary>
    /// <remarks>
    /// An overload needing fewer literals to be narrowed always beats one needing more.  Between overloads
    /// needing the same number, the smallest total widening distance wins.  Narrowed literals count alike
    /// however narrow the parameter, so equally good narrow overloads are ambiguous.
    /// </remarks>
    /// <typeparam name="TCandidate">The kind of overload being chosen between.</typeparam>
    /// <param name="candidates">The overloads sharing the called name.</param>
    /// <param name="parameterTypes">Gets the parameter types of an overload, in order.</param>
    /// <param name="arguments">The call arguments, in order.</param>
    /// <returns>The outcome of the match.</returns>
    public static OverloadResolution<TCandidate> Resolve<TCandidate>(
        IReadOnlyList<TCandidate> candidates,
        Func<TCandidate, IReadOnlyList<TopsyTurvyType>> parameterTypes,
        IReadOnlyList<OverloadArgument> arguments)
        where TCandidate : class
    {
        List<TCandidate> arityMatches = [];
        TCandidate? best = null;
        (int Narrowed, int Distance) bestScore = default;
        bool isAmbiguous = false;

        foreach (TCandidate candidate in candidates)
        {
            IReadOnlyList<TopsyTurvyType> parameters = parameterTypes(candidate);
            if (parameters.Count != arguments.Count)
            {
                continue;
            }

            arityMatches.Add(candidate);
            if (Score(parameters, arguments) is not { } score)
            {
                continue;
            }

            int comparison = best is null
                ? -1
                : score.CompareTo(bestScore);

            if (comparison < 0)
            {
                best = candidate;
                bestScore = score;
                isAmbiguous = false;
            }
            else if (comparison == 0)
            {
                isAmbiguous = true;
            }
        }

        OverloadOutcome outcome = best is null
            ? OverloadOutcome.NoMatch
            : isAmbiguous
                ? OverloadOutcome.Ambiguous
                : OverloadOutcome.Matched;

        return new(outcome, outcome == OverloadOutcome.Matched ? best : null, arityMatches);
    }

    /// <summary>
    /// Scores how well a parameter list accepts the arguments, lower being better.
    /// </summary>
    /// <param name="parameters">The parameter types, as many as there are arguments.</param>
    /// <param name="arguments">The call arguments.</param>
    /// <returns>The number of literals narrowed and the total widening distance, or <c>null</c> if an argument is rejected.</returns>
    private static (int Narrowed, int Distance)? Score(IReadOnlyList<TopsyTurvyType> parameters, IReadOnlyList<OverloadArgument> arguments)
    {
        int narrowed = 0;
        int distance = 0;

        for (int i = 0; i < parameters.Count; i++)
        {
            TopsyTurvyType parameter = parameters[i];
            OverloadArgument argument = arguments[i];
            if (argument.Type is ErrorType || TypeRules.Matches(parameter, argument.Type))
            {
                continue;
            }

            NumericLiteralFit fit = TypeRules.CheckNumericLiteral(argument.LiteralValue, parameter);
            if (fit == NumericLiteralFit.OutOfRange)
            {
                return null;
            }

            if (TypeRules.IsAssignableFrom(parameter, argument.Type))
            {
                distance += TypeRules.WideningDistance(argument.Type, parameter);
            }
            else if (fit == NumericLiteralFit.Fits)
            {
                narrowed++;
            }
            else
            {
                return null;
            }
        }

        return (narrowed, distance);
    }
}
