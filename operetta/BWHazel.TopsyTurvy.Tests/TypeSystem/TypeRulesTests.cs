using BWHazel.TopsyTurvy.Ast;
using BWHazel.TopsyTurvy.TypeSystem;
using Shouldly;
using Xunit;

namespace BWHazel.TopsyTurvy.Tests.TypeSystem;

/// <summary>
/// Tests for the <see cref="TypeRules"/> class.
/// </summary>
public class TypeRulesTests
{
    /// <summary>
    /// Tests that scalar assignment follows the widening order.
    /// </summary>
    /// <param name="target">The kind assigned to.</param>
    /// <param name="value">The kind of the value.</param>
    /// <param name="expected">Whether assignment is allowed.</param>
    [Theory]
    [InlineData(LiteralType.Long, LiteralType.Integer, true)]
    [InlineData(LiteralType.Integer, LiteralType.Long, false)]
    [InlineData(LiteralType.Double, LiteralType.Single, true)]
    [InlineData(LiteralType.Single, LiteralType.Double, false)]
    [InlineData(LiteralType.UnsignedInteger, LiteralType.Integer, true)]
    [InlineData(LiteralType.SignedByte, LiteralType.Byte, false)]
    [InlineData(LiteralType.String, LiteralType.Char, false)]
    public void IsAssignableFrom_Scalars_FollowsWideningOrder(LiteralType target, LiteralType value, bool expected)
    {
        bool result = TypeRules.IsAssignableFrom(new ScalarType(target), new ScalarType(value));

        result.ShouldBe(expected);
    }

    /// <summary>
    /// Tests that <c>NAUGHT</c> may be assigned to a <c>YARN</c>, an array or a pointer only.
    /// </summary>
    [Fact]
    public void IsAssignableFrom_Null_AcceptsOnlyYarnArraysAndPointers()
    {
        ScalarType peer = new(LiteralType.Integer);

        bool yarn = TypeRules.IsAssignableFrom(new ScalarType(LiteralType.String), new NullType());
        bool array = TypeRules.IsAssignableFrom(new ArrayType(peer), new NullType());
        bool pointer = TypeRules.IsAssignableFrom(new PointerType(peer), new NullType());
        bool number = TypeRules.IsAssignableFrom(peer, new NullType());

        yarn.ShouldBeTrue();
        array.ShouldBeTrue();
        pointer.ShouldBeTrue();
        number.ShouldBeFalse();
    }

    /// <summary>
    /// Tests that array element and pointee types are not widened.
    /// </summary>
    [Fact]
    public void IsAssignableFrom_DifferentInnerType_DoesNotWiden()
    {
        ScalarType peer = new(LiteralType.Integer);
        ScalarType chancellor = new(LiteralType.Long);

        bool array = TypeRules.IsAssignableFrom(new ArrayType(chancellor), new ArrayType(peer));
        bool pointer = TypeRules.IsAssignableFrom(new PointerType(chancellor), new PointerType(peer));

        array.ShouldBeFalse();
        pointer.ShouldBeFalse();
    }

    /// <summary>
    /// Tests that any two arrays are comparable without matching.
    /// </summary>
    [Fact]
    public void AreComparable_DifferentElementTypes_IsTrueButDoesNotMatch()
    {
        ArrayType first = new(new ScalarType(LiteralType.Integer));
        ArrayType second = new(new ScalarType(LiteralType.String));

        bool comparable = TypeRules.AreComparable(first, second);
        bool matches = TypeRules.Matches(first, second);

        comparable.ShouldBeTrue();
        matches.ShouldBeFalse();
    }

    /// <summary>
    /// Tests that a pointer to an array or a <c>YARN</c> refers to its contents.
    /// </summary>
    [Fact]
    public void GetPointeeTypeForTarget_ArrayAndYarn_DecayToTheirContents()
    {
        TopsyTurvyType fromArray = TypeRules.GetPointeeTypeForTarget(new ArrayType(new ScalarType(LiteralType.Long)));
        TopsyTurvyType fromYarn = TypeRules.GetPointeeTypeForTarget(new ScalarType(LiteralType.String));

        fromArray.ShouldBe(new ScalarType(LiteralType.Long));
        fromYarn.ShouldBe(new ScalarType(LiteralType.Char));
    }

    /// <summary>
    /// Tests that a numeric literal is checked against the range of a type.
    /// </summary>
    /// <param name="value">The literal value.</param>
    /// <param name="target">The kind it is to take.</param>
    /// <param name="expected">The expected fit.</param>
    [Theory]
    [InlineData(127, LiteralType.SignedByte, NumericLiteralFit.Fits)]
    [InlineData(128, LiteralType.SignedByte, NumericLiteralFit.OutOfRange)]
    [InlineData(-1, LiteralType.UnsignedInteger, NumericLiteralFit.OutOfRange)]
    [InlineData(-1, LiteralType.UnsignedLong, NumericLiteralFit.OutOfRange)]
    [InlineData(3000000000L, LiteralType.UnsignedInteger, NumericLiteralFit.Fits)]
    [InlineData(3000000000L, LiteralType.Integer, NumericLiteralFit.OutOfRange)]
    [InlineData(1.5, LiteralType.Single, NumericLiteralFit.Fits)]
    [InlineData(1e300, LiteralType.Single, NumericLiteralFit.OutOfRange)]
    [InlineData(1.5, LiteralType.Integer, NumericLiteralFit.NotApplicable)]
    [InlineData("1", LiteralType.Integer, NumericLiteralFit.NotApplicable)]
    public void CheckNumericLiteral_Value_ReportsFit(object value, LiteralType target, NumericLiteralFit expected)
    {
        NumericLiteralFit result = TypeRules.CheckNumericLiteral(value, new ScalarType(target));

        result.ShouldBe(expected);
    }

    /// <summary>
    /// Tests that a literal operand takes the other operand type only when it fits.
    /// </summary>
    /// <param name="value">The integer literal.</param>
    /// <param name="expected">The expected kind.</param>
    [Theory]
    [InlineData(1, LiteralType.SignedByte)]
    [InlineData(1000, LiteralType.Integer)]
    public void GetLiteralOperandType_Literal_TakesOtherTypeOnlyWhenItFits(int value, LiteralType expected)
    {
        TopsyTurvyType result = TypeRules.GetLiteralOperandType(value, new ScalarType(LiteralType.Integer), new ScalarType(LiteralType.SignedByte));

        result.ShouldBe(new ScalarType(expected));
    }

    /// <summary>
    /// Tests that each numeric kind accepts the next narrower one and not the reverse.
    /// </summary>
    /// <param name="wider">The wider kind.</param>
    /// <param name="narrower">The next narrower kind.</param>
    [Theory]
    [InlineData(LiteralType.Double, LiteralType.Single)]
    [InlineData(LiteralType.Single, LiteralType.UnsignedLong)]
    [InlineData(LiteralType.UnsignedLong, LiteralType.Long)]
    [InlineData(LiteralType.Long, LiteralType.UnsignedInteger)]
    [InlineData(LiteralType.UnsignedInteger, LiteralType.Integer)]
    [InlineData(LiteralType.Integer, LiteralType.UnsignedShort)]
    [InlineData(LiteralType.UnsignedShort, LiteralType.Short)]
    [InlineData(LiteralType.Short, LiteralType.Byte)]
    [InlineData(LiteralType.Byte, LiteralType.SignedByte)]
    public void IsAssignableFrom_AdjacentKinds_WidensOneWayOnly(LiteralType wider, LiteralType narrower)
    {
        ScalarType first = new(wider);
        ScalarType second = new(narrower);

        bool widening = TypeRules.IsAssignableFrom(first, second);
        bool narrowing = TypeRules.IsAssignableFrom(second, first);

        widening.ShouldBeTrue();
        narrowing.ShouldBeFalse();
    }

    /// <summary>
    /// Tests that the wider of two adjacent numeric kinds is chosen whichever comes first.
    /// </summary>
    /// <param name="wider">The wider kind.</param>
    /// <param name="narrower">The next narrower kind.</param>
    [Theory]
    [InlineData(LiteralType.Double, LiteralType.Single)]
    [InlineData(LiteralType.Single, LiteralType.UnsignedLong)]
    [InlineData(LiteralType.UnsignedLong, LiteralType.Long)]
    [InlineData(LiteralType.Long, LiteralType.UnsignedInteger)]
    [InlineData(LiteralType.UnsignedInteger, LiteralType.Integer)]
    [InlineData(LiteralType.Integer, LiteralType.UnsignedShort)]
    [InlineData(LiteralType.UnsignedShort, LiteralType.Short)]
    [InlineData(LiteralType.Short, LiteralType.Byte)]
    [InlineData(LiteralType.Byte, LiteralType.SignedByte)]
    public void WiderOf_AdjacentKinds_ChoosesWiderInEitherOrder(LiteralType wider, LiteralType narrower)
    {
        ScalarType first = new(wider);
        ScalarType second = new(narrower);

        TopsyTurvyType forwards = TypeRules.WiderOf(first, second);
        TopsyTurvyType backwards = TypeRules.WiderOf(second, first);

        forwards.ShouldBe(first);
        backwards.ShouldBe(first);
    }

    /// <summary>
    /// Tests that the first type is returned when either is not numeric.
    /// </summary>
    [Fact]
    public void WiderOf_NonNumericType_ReturnsFirst()
    {
        ScalarType yarn = new(LiteralType.String);

        TopsyTurvyType result = TypeRules.WiderOf(yarn, new ScalarType(LiteralType.Double));

        result.ShouldBe(yarn);
    }

    /// <summary>
    /// Tests that the widening distance counts the steps between two numeric kinds.
    /// </summary>
    /// <param name="from">The starting kind.</param>
    /// <param name="to">The kind widened to.</param>
    /// <param name="expected">The number of steps.</param>
    [Theory]
    [InlineData(LiteralType.Integer, LiteralType.Integer, 0)]
    [InlineData(LiteralType.Integer, LiteralType.Long, 2)]
    [InlineData(LiteralType.SignedByte, LiteralType.Double, 9)]
    [InlineData(LiteralType.String, LiteralType.Double, 0)]
    public void WideningDistance_Types_CountsSteps(LiteralType from, LiteralType to, int expected)
    {
        int result = TypeRules.WideningDistance(new ScalarType(from), new ScalarType(to));

        result.ShouldBe(expected);
    }

    /// <summary>
    /// Tests that scalar kinds are classified as numeric and integer.
    /// </summary>
    /// <param name="kind">The kind.</param>
    /// <param name="numeric">Whether it is numeric.</param>
    /// <param name="integer">Whether it is an integer.</param>
    [Theory]
    [InlineData(LiteralType.SignedByte, true, true)]
    [InlineData(LiteralType.UnsignedLong, true, true)]
    [InlineData(LiteralType.Single, true, false)]
    [InlineData(LiteralType.Double, true, false)]
    [InlineData(LiteralType.String, false, false)]
    [InlineData(LiteralType.Char, false, false)]
    [InlineData(LiteralType.Boolean, false, false)]
    public void IsNumericAndIsInteger_Kinds_ClassifyCorrectly(LiteralType kind, bool numeric, bool integer)
    {
        ScalarType type = new(kind);

        bool isNumeric = TypeRules.IsNumeric(type);
        bool isInteger = TypeRules.IsInteger(type);

        isNumeric.ShouldBe(numeric);
        isInteger.ShouldBe(integer);
    }

    /// <summary>
    /// Tests that an array of numbers is not itself numeric.
    /// </summary>
    [Fact]
    public void IsNumeric_CompoundType_IsFalse()
    {
        ArrayType type = new(new ScalarType(LiteralType.Integer));

        bool result = TypeRules.IsNumeric(type);

        result.ShouldBeFalse();
    }

    /// <summary>
    /// Tests that an undetermined element or pointee type matches any other.
    /// </summary>
    [Fact]
    public void Matches_ErrorInnerType_MatchesAnyInnerType()
    {
        ScalarType peer = new(LiteralType.Integer);

        bool element = TypeRules.Matches(new ArrayType(peer), new ArrayType(new ErrorType()));
        bool pointee = TypeRules.Matches(new PointerType(new ErrorType()), new PointerType(peer));
        bool outer = TypeRules.Matches(new ArrayType(new ErrorType()), new PointerType(peer));

        element.ShouldBeTrue();
        pointee.ShouldBeTrue();
        outer.ShouldBeFalse();
    }

    /// <summary>
    /// Tests that an erroneous value is accepted and a missing value is not.
    /// </summary>
    [Fact]
    public void IsAssignableFrom_ErrorAndVoid_AcceptsOnlyError()
    {
        ScalarType peer = new(LiteralType.Integer);

        bool errorValue = TypeRules.IsAssignableFrom(peer, new ErrorType());
        bool errorTarget = TypeRules.IsAssignableFrom(new ErrorType(), peer);
        bool voidValue = TypeRules.IsAssignableFrom(peer, new VoidType());

        errorValue.ShouldBeTrue();
        errorTarget.ShouldBeTrue();
        voidValue.ShouldBeFalse();
    }

    /// <summary>
    /// Tests that a pointer can be compared with <c>NAUGHT</c>.
    /// </summary>
    [Fact]
    public void AreComparable_PointerAndNull_IsTrueEitherWayRound()
    {
        PointerType pointer = new(new ScalarType(LiteralType.Integer));

        bool pointerFirst = TypeRules.AreComparable(pointer, new NullType());
        bool nullFirst = TypeRules.AreComparable(new NullType(), pointer);

        pointerFirst.ShouldBeTrue();
        nullFirst.ShouldBeTrue();
    }

    /// <summary>
    /// Tests that an erroneous value is comparable and a missing value is not.
    /// </summary>
    [Fact]
    public void AreComparable_ErrorAndVoid_AcceptsOnlyError()
    {
        ScalarType peer = new(LiteralType.Integer);

        bool error = TypeRules.AreComparable(new ErrorType(), peer);
        bool missing = TypeRules.AreComparable(new VoidType(), peer);

        error.ShouldBeTrue();
        missing.ShouldBeFalse();
    }

    /// <summary>
    /// Tests that a pointer to an ordinary scalar refers to that type.
    /// </summary>
    [Fact]
    public void GetPointeeTypeForTarget_OrdinaryScalar_IsItsOwnType()
    {
        ScalarType peer = new(LiteralType.Integer);

        TopsyTurvyType result = TypeRules.GetPointeeTypeForTarget(peer);

        result.ShouldBe(peer);
    }

    /// <summary>
    /// Tests that literals are accepted at the limits of each range and rejected beyond them.
    /// </summary>
    /// <param name="value">The literal value.</param>
    /// <param name="target">The kind it is to take.</param>
    /// <param name="expected">The expected fit.</param>
    [Theory]
    [InlineData(-128, LiteralType.SignedByte, NumericLiteralFit.Fits)]
    [InlineData(127, LiteralType.SignedByte, NumericLiteralFit.Fits)]
    [InlineData(0, LiteralType.Byte, NumericLiteralFit.Fits)]
    [InlineData(255, LiteralType.Byte, NumericLiteralFit.Fits)]
    [InlineData(-32768, LiteralType.Short, NumericLiteralFit.Fits)]
    [InlineData(32767, LiteralType.Short, NumericLiteralFit.Fits)]
    [InlineData(0, LiteralType.UnsignedShort, NumericLiteralFit.Fits)]
    [InlineData(65535, LiteralType.UnsignedShort, NumericLiteralFit.Fits)]
    [InlineData(int.MinValue, LiteralType.Integer, NumericLiteralFit.Fits)]
    [InlineData(int.MaxValue, LiteralType.Integer, NumericLiteralFit.Fits)]
    [InlineData(0, LiteralType.UnsignedInteger, NumericLiteralFit.Fits)]
    [InlineData(4294967295L, LiteralType.UnsignedInteger, NumericLiteralFit.Fits)]
    [InlineData(-129, LiteralType.SignedByte, NumericLiteralFit.OutOfRange)]
    [InlineData(128, LiteralType.SignedByte, NumericLiteralFit.OutOfRange)]
    [InlineData(-1, LiteralType.Byte, NumericLiteralFit.OutOfRange)]
    [InlineData(256, LiteralType.Byte, NumericLiteralFit.OutOfRange)]
    [InlineData(-32769, LiteralType.Short, NumericLiteralFit.OutOfRange)]
    [InlineData(32768, LiteralType.Short, NumericLiteralFit.OutOfRange)]
    [InlineData(-1, LiteralType.UnsignedShort, NumericLiteralFit.OutOfRange)]
    [InlineData(65536, LiteralType.UnsignedShort, NumericLiteralFit.OutOfRange)]
    [InlineData(int.MinValue - 1L, LiteralType.Integer, NumericLiteralFit.OutOfRange)]
    [InlineData(int.MaxValue + 1L, LiteralType.Integer, NumericLiteralFit.OutOfRange)]
    [InlineData(-1, LiteralType.UnsignedInteger, NumericLiteralFit.OutOfRange)]
    [InlineData(uint.MaxValue + 1L, LiteralType.UnsignedInteger, NumericLiteralFit.OutOfRange)]
    [InlineData(long.MinValue, LiteralType.Long, NumericLiteralFit.Fits)]
    [InlineData(long.MaxValue, LiteralType.Long, NumericLiteralFit.Fits)]
    [InlineData(0, LiteralType.UnsignedLong, NumericLiteralFit.Fits)]
    [InlineData(long.MaxValue, LiteralType.UnsignedLong, NumericLiteralFit.Fits)]
    [InlineData(1, LiteralType.Double, NumericLiteralFit.Fits)]
    [InlineData(1.5, LiteralType.Double, NumericLiteralFit.Fits)]
    [InlineData(1, LiteralType.String, NumericLiteralFit.NotApplicable)]
    public void CheckNumericLiteral_RangeLimits_ReportsFit(object value, LiteralType target, NumericLiteralFit expected)
    {
        NumericLiteralFit result = TypeRules.CheckNumericLiteral(value, new ScalarType(target));

        result.ShouldBe(expected);
    }

    /// <summary>
    /// Tests that a decimal literal takes the <c>FOOT</c> type of the other operand.
    /// </summary>
    [Fact]
    public void GetLiteralOperandType_DecimalBesideFoot_IsFoot()
    {
        ScalarType foot = new(LiteralType.Single);

        TopsyTurvyType result = TypeRules.GetLiteralOperandType(1.5, new ScalarType(LiteralType.Double), foot);

        result.ShouldBe(foot);
    }
}
