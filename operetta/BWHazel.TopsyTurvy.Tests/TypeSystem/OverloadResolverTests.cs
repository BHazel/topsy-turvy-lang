using System.Collections.Generic;
using System.Linq;
using BWHazel.TopsyTurvy.Ast;
using BWHazel.TopsyTurvy.TypeSystem;
using Shouldly;
using Xunit;

namespace BWHazel.TopsyTurvy.Tests.TypeSystem;

/// <summary>
/// Tests for the <see cref="OverloadResolver"/> class.
/// </summary>
public class OverloadResolverTests
{
    /// <summary>
    /// Tests that an exact match beats a widening one.
    /// </summary>
    [Fact]
    public void Resolve_ExactAndWideningCandidates_ChoosesExact()
    {
        IReadOnlyList<TopsyTurvyType[]> candidates =
        [
            Parameters(LiteralType.Long),
            Parameters(LiteralType.Integer)
        ];

        OverloadResolution<TopsyTurvyType[]> result = Resolve(candidates, new(new ScalarType(LiteralType.Integer)));

        result.Match.ShouldBeSameAs(candidates[1]);
    }

    /// <summary>
    /// Tests that widening a literal beats narrowing it.
    /// </summary>
    [Fact]
    public void Resolve_LiteralWithWideningAndNarrowingCandidates_ChoosesWidening()
    {
        IReadOnlyList<TopsyTurvyType[]> candidates =
        [
            Parameters(LiteralType.SignedByte),
            Parameters(LiteralType.Long)
        ];

        OverloadResolution<TopsyTurvyType[]> result = Resolve(candidates, new(new ScalarType(LiteralType.Integer), 5));

        result.Match.ShouldBeSameAs(candidates[1]);
    }

    /// <summary>
    /// Tests that equally good narrowing candidates are ambiguous.
    /// </summary>
    [Fact]
    public void Resolve_LiteralWithOnlyNarrowingCandidates_IsAmbiguous()
    {
        IReadOnlyList<TopsyTurvyType[]> candidates =
        [
            Parameters(LiteralType.SignedByte),
            Parameters(LiteralType.Short)
        ];

        OverloadResolution<TopsyTurvyType[]> result = Resolve(candidates, new(new ScalarType(LiteralType.Integer), 5));

        result.Outcome.ShouldBe(OverloadOutcome.Ambiguous);
    }

    /// <summary>
    /// Tests that a literal outside the parameter range is rejected even where its type would widen.
    /// </summary>
    [Fact]
    public void Resolve_LiteralOutOfRange_DoesNotMatch()
    {
        IReadOnlyList<TopsyTurvyType[]> candidates =
        [
            Parameters(LiteralType.UnsignedLong)
        ];

        OverloadResolution<TopsyTurvyType[]> result = Resolve(candidates, new(new ScalarType(LiteralType.Integer), -1));

        result.Outcome.ShouldBe(OverloadOutcome.NoMatch);
    }

    /// <summary>
    /// Tests that <c>NAUGHT</c> does not favour a <c>YARN</c> over an array.
    /// </summary>
    [Fact]
    public void Resolve_NullWithYarnAndArrayCandidates_IsAmbiguous()
    {
        IReadOnlyList<TopsyTurvyType[]> candidates = [
            Parameters(LiteralType.String),
            [new ArrayType(new ScalarType(LiteralType.Integer))]
        ];

        OverloadResolution<TopsyTurvyType[]> result = Resolve(candidates, new(new NullType()));

        result.Outcome.ShouldBe(OverloadOutcome.Ambiguous);
    }

    /// <summary>
    /// Tests that overloads of another arity are not considered.
    /// </summary>
    [Fact]
    public void Resolve_WrongArgumentCount_LeavesNoArityMatches()
    {
        IReadOnlyList<TopsyTurvyType[]> candidates = [Parameters(LiteralType.Integer)];

        OverloadResolution<TopsyTurvyType[]> result = OverloadResolver.Resolve(candidates, candidate => candidate, []);

        result.Outcome.ShouldBe(OverloadOutcome.NoMatch);
        result.ArityMatches.ShouldBeEmpty();
    }

    /// <summary>
    /// Tests that an overload which only widens the arguments beats one which must narrow a literal.
    /// </summary>
    /// <remarks>
    /// The call passes the literal <c>5</c> and a <c>PEER</c> variable.  One overload takes the variable exactly but
    /// needs <c>5</c> as a <c>PIRATE</c>.  The other widens both arguments a long way, and still wins.
    /// </remarks>
    [Fact]
    public void Resolve_LiteralNarrowedByOneOverload_ChoosesOverloadWhichOnlyWidens()
    {
        TopsyTurvyType[] narrowing = Parameters(LiteralType.Short, LiteralType.Integer);
        TopsyTurvyType[] widening = Parameters(LiteralType.Long, LiteralType.Double);

        OverloadResolution<TopsyTurvyType[]> result = OverloadResolver.Resolve(
            [narrowing, widening],
            candidate => candidate,
            [new(new ScalarType(LiteralType.Integer), 5), new(new ScalarType(LiteralType.Integer))]);

        result.Match.ShouldBeSameAs(widening);
    }

    /// <summary>
    /// Tests that when two overloads both narrow a literal, the one widening the other argument less wins.
    /// </summary>
    /// <remarks>
    /// The call passes the literal <c>5</c> and a <c>PEER</c> variable.  Both overloads need <c>5</c> as a
    /// <c>PIRATE</c>, so the variable decides: <c>CHANCELLOR</c> is closer to <c>PEER</c> than <c>FATHOM</c> is.
    /// </remarks>
    [Fact]
    public void Resolve_LiteralNarrowedByBothOverloads_ChoosesCloserWidening()
    {
        TopsyTurvyType[] toFathom = Parameters(LiteralType.Short, LiteralType.Double);
        TopsyTurvyType[] toChancellor = Parameters(LiteralType.Short, LiteralType.Long);

        OverloadResolution<TopsyTurvyType[]> result = OverloadResolver.Resolve(
            [toFathom, toChancellor],
            candidate => candidate,
            [new(new ScalarType(LiteralType.Integer), 5), new(new ScalarType(LiteralType.Integer))]);

        result.Match.ShouldBeSameAs(toChancellor);
    }

    /// <summary>
    /// Tests that an erroneous argument neither favours nor rejects an overload.
    /// </summary>
    [Fact]
    public void Resolve_ErrorArgument_IsIgnored()
    {
        IReadOnlyList<TopsyTurvyType[]> candidates =
        [
            Parameters(LiteralType.String, LiteralType.Integer),
            Parameters(LiteralType.String, LiteralType.String)
        ];

        OverloadResolution<TopsyTurvyType[]> result = OverloadResolver.Resolve(
            candidates,
            candidate => candidate,
            [new(new ErrorType()), new(new ScalarType(LiteralType.Integer))]);

        result.Match.ShouldBeSameAs(candidates[0]);
    }

    /// <summary>
    /// Creates the parameter list of an overload taking scalars.
    /// </summary>
    /// <param name="kinds">The kind of each parameter.</param>
    /// <returns>The parameter types.</returns>
    private static TopsyTurvyType[] Parameters(params LiteralType[] kinds) =>
        [.. kinds.Select(kind => new ScalarType(kind))];

    /// <summary>
    /// Resolves a call with one argument.
    /// </summary>
    /// <param name="candidates">The overloads.</param>
    /// <param name="argument">The argument.</param>
    /// <returns>The outcome of the match.</returns>
    private static OverloadResolution<TopsyTurvyType[]> Resolve(IReadOnlyList<TopsyTurvyType[]> candidates, OverloadArgument argument) =>
        OverloadResolver.Resolve(candidates, candidate => candidate, [argument]);
}
