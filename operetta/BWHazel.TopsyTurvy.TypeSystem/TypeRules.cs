using System;
using BWHazel.TopsyTurvy.Ast;

namespace BWHazel.TopsyTurvy.TypeSystem;

/// <summary>
/// Defines the rules by which Topsy Turvy types are compared, widened and assigned.
/// </summary>
public static class TypeRules
{
    private static readonly LiteralType[] NumericWideningOrder =
    [
        LiteralType.Double,
        LiteralType.Single,
        LiteralType.UnsignedLong,
        LiteralType.Long,
        LiteralType.UnsignedInteger,
        LiteralType.Integer,
        LiteralType.UnsignedShort,
        LiteralType.Short,
        LiteralType.Byte,
        LiteralType.SignedByte
    ];

    /// <summary>
    /// Determines whether a type is an integer or floating-point type.
    /// </summary>
    /// <param name="type">The type.</param>
    /// <returns><c>true</c> if the type is numeric, otherwise <c>false</c>.</returns>
    public static bool IsNumeric(TopsyTurvyType type) =>
        type is ScalarType scalar && WideningIndex(scalar.Kind) >= 0;

    /// <summary>
    /// Determines whether a type is a signed or unsigned integer type.
    /// </summary>
    /// <param name="type">The type.</param>
    /// <returns><c>true</c> if the type is an integer type, otherwise <c>false</c>.</returns>
    public static bool IsInteger(TopsyTurvyType type) =>
        IsNumeric(type) && ((ScalarType)type).Kind is not (LiteralType.Double or LiteralType.Single);

    /// <summary>
    /// Determines whether two types match exactly, with no widening.
    /// </summary>
    /// <remarks>
    /// <see cref="ErrorType"/> matches anything, including when it is only an element or pointee type.  It marks a
    /// part whose error has already been reported, so no further diagnostic should follow from it.
    /// </remarks>
    /// <param name="expected">The expected type.</param>
    /// <param name="actual">The actual type.</param>
    /// <returns><c>true</c> if the types match, otherwise <c>false</c>.</returns>
    public static bool Matches(TopsyTurvyType expected, TopsyTurvyType actual) => (expected, actual) switch
    {
        (ErrorType, _) or (_, ErrorType) => true,
        (ArrayType left, ArrayType right) => Matches(left.Element, right.Element),
        (PointerType left, PointerType right) => Matches(left.Pointee, right.Pointee),
        _ => expected == actual
    };

    /// <summary>
    /// Determines whether a value of one type can be assigned to a target of another.
    /// </summary>
    /// <remarks>
    /// <c>NAUGHT</c> may be assigned to a <c>YARN</c>, an array or a pointer.  A numeric value may be widened.
    /// Array element and pointee types must match exactly, as both are shared by reference.
    /// </remarks>
    /// <param name="target">The type being assigned to, such as that of a variable, array element or parameter.</param>
    /// <param name="value">The type of the value.</param>
    /// <returns><c>true</c> if the value can be assigned, otherwise <c>false</c>.</returns>
    public static bool IsAssignableFrom(TopsyTurvyType target, TopsyTurvyType value)
    {
        if (value is NullType)
        {
            return target is ArrayType or
                PointerType or 
                ErrorType or
                ScalarType { Kind: LiteralType.String };
        }

        if (Matches(target, value))
        {
            return true;
        }

        return IsNumeric(target)
            && IsNumeric(value)
            && WideningIndex(((ScalarType)target).Kind) <= WideningIndex(((ScalarType)value).Kind);
    }

    /// <summary>
    /// Determines whether values of two types can be compared with each other.
    /// </summary>
    /// <remarks>
    /// This also decides whether the two arms of a ternary expression can share it.  Any two arrays are comparable,
    /// as are any two pointers, whatever they hold: a caller needing the inner types to agree also uses
    /// <see cref="Matches"/>.  A pointer is comparable with <c>NAUGHT</c>.
    /// </remarks>
    /// <param name="first">The first type.</param>
    /// <param name="second">The second type.</param>
    /// <returns><c>true</c> if the types are comparable, otherwise <c>false</c>.</returns>
    public static bool AreComparable(TopsyTurvyType first, TopsyTurvyType second) => (first, second) switch
    {
        (ErrorType, _) or (_, ErrorType) => true,
        (ArrayType, ArrayType) or (PointerType, PointerType) => true,
        (PointerType, NullType) or (NullType, PointerType) => true,
        _ => first == second || (IsNumeric(first) && IsNumeric(second))
    };

    /// <summary>
    /// Gets the wider of two numeric types.
    /// </summary>
    /// <param name="first">The first type.</param>
    /// <param name="second">The second type.</param>
    /// <returns>The wider numeric type, or <paramref name="first"/> if either type is not numeric.</returns>
    public static TopsyTurvyType WiderOf(TopsyTurvyType first, TopsyTurvyType second)
    {
        if (!IsNumeric(first) || !IsNumeric(second))
        {
            return first;
        }

        return WideningIndex(((ScalarType)first).Kind) <= WideningIndex(((ScalarType)second).Kind)
            ? first
            : second;
    }

    /// <summary>
    /// Gets the number of steps between two numeric types in the widening order.
    /// </summary>
    /// <param name="from">The type of the value.</param>
    /// <param name="to">The type being widened to.</param>
    /// <returns>The number of steps, or zero if either type is not numeric.</returns>
    public static int WideningDistance(TopsyTurvyType from, TopsyTurvyType to) =>
        IsNumeric(from) && IsNumeric(to)
            ? Math.Abs(WideningIndex(((ScalarType)from).Kind) - WideningIndex(((ScalarType)to).Kind))
            : 0;

    /// <summary>
    /// Gets the pointee type of a pointer formed to a variable.
    /// </summary>
    /// <remarks>
    /// A pointer to an array refers to its first element, and a pointer to a <c>YARN</c> to its first <c>STITCH</c>.
    /// </remarks>
    /// <param name="target">The type of the variable.</param>
    /// <returns>The pointee type.</returns>
    public static TopsyTurvyType GetPointeeTypeForTarget(TopsyTurvyType target) => target switch
    {
        ArrayType array => array.Element,
        ScalarType { Kind: LiteralType.String } => new ScalarType(LiteralType.Char),
        _ => target
    };

    /// <summary>
    /// Determines whether a numeric literal can take a given type.
    /// </summary>
    /// <remarks>
    /// An integer literal can take any integer type whose range holds it, and either floating-point type.  A
    /// decimal literal can take only a floating-point type, never an integer type.
    /// </remarks>
    /// <param name="value">The boxed literal value.</param>
    /// <param name="target">The type the literal is to take.</param>
    /// <returns>
    /// <see cref="NumericLiteralFit.Fits"/> if the literal can take the type,
    /// <see cref="NumericLiteralFit.OutOfRange"/> if it is a number the type cannot hold, or
    /// <see cref="NumericLiteralFit.NotApplicable"/> if the value or the type is not numeric, or a decimal literal
    /// is offered to an integer type.
    /// </returns>
    public static NumericLiteralFit CheckNumericLiteral(object? value, TopsyTurvyType target)
    {
        if (!IsNumeric(target))
        {
            return NumericLiteralFit.NotApplicable;
        }

        LiteralType kind = ((ScalarType)target).Kind;
        return value switch
        {
            int number => CheckIntegerLiteral(number, kind),
            long number => CheckIntegerLiteral(number, kind),
            double number when kind == LiteralType.Double => NumericLiteralFit.Fits,
            double number when kind == LiteralType.Single => float.IsFinite((float)number)
                ? NumericLiteralFit.Fits
                : NumericLiteralFit.OutOfRange,
            _ => NumericLiteralFit.NotApplicable
        };
    }

    /// <summary>
    /// Decides which type a number written in code has when it is combined with a value of another type.
    /// </summary>
    /// <remarks>
    /// <para>
    /// A literal adopts the type of the other operand when its value fits that type, and otherwise keeps its own.
    /// </para>
    /// <para>
    /// For example, where <c>Small</c> is a <c>SAUSAGE-ROLL</c>, the <c>1</c> in <c>SUM OF Small AND 1</c> is treated
    /// as a <c>SAUSAGE-ROLL</c>, so the sum is a <c>SAUSAGE-ROLL</c> too.  In <c>SUM OF Small AND 1000</c>, the value
    /// <c>1000</c> does not fit so it remains a <c>PEER</c>.
    /// </para>
    /// </remarks>
    /// <param name="value">The boxed literal value.</param>
    /// <param name="literalType">The type of the literal on its own.</param>
    /// <param name="otherType">The type of the other operand, which is not a literal.</param>
    /// <returns><paramref name="otherType"/> if the literal can take it, otherwise <paramref name="literalType"/>.</returns>
    public static TopsyTurvyType GetLiteralOperandType(object? value, TopsyTurvyType literalType, TopsyTurvyType otherType) =>
        CheckNumericLiteral(value, otherType) == NumericLiteralFit.Fits
            ? otherType
            : literalType;

    /// <summary>
    /// Determines whether an integer literal lies within the range of a numeric kind.
    /// </summary>
    /// <param name="number">The literal value.</param>
    /// <param name="kind">The numeric kind.</param>
    /// <returns>Whether the value fits or is out of range.</returns>
    private static NumericLiteralFit CheckIntegerLiteral(long number, LiteralType kind)
    {
        bool fits = kind switch
        {
            LiteralType.SignedByte => number is >= sbyte.MinValue and <= sbyte.MaxValue,
            LiteralType.Byte => number is >= byte.MinValue and <= byte.MaxValue,
            LiteralType.Short => number is >= short.MinValue and <= short.MaxValue,
            LiteralType.UnsignedShort => number is >= ushort.MinValue and <= ushort.MaxValue,
            LiteralType.Integer => number is >= int.MinValue and <= int.MaxValue,
            LiteralType.UnsignedInteger => number is >= uint.MinValue and <= uint.MaxValue,
            LiteralType.UnsignedLong => number >= 0,
            LiteralType.Long or LiteralType.Double or LiteralType.Single => true,
            _ => throw new NotSupportedException($"'{kind}' is not a numeric type.")
        };

        return fits
            ? NumericLiteralFit.Fits
            : NumericLiteralFit.OutOfRange;
    }

    /// <summary>
    /// Gets the position of a kind in the widening order, widest first.
    /// </summary>
    /// <param name="kind">The kind.</param>
    /// <returns>The position, or -1 if the kind is not numeric.</returns>
    private static int WideningIndex(LiteralType kind) => Array.IndexOf(NumericWideningOrder, kind);
}
