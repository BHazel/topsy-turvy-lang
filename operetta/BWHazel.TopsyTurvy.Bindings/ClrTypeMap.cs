using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Linq;
using BWHazel.TopsyTurvy.Ast;
using BWHazel.TopsyTurvy.TypeSystem;

namespace BWHazel.TopsyTurvy.Bindings;

/// <summary>
/// Maps between CLR types and Topsy Turvy types.
/// </summary>
/// <remarks>
/// <para>
/// The parameters and return type of a bound method are CLR types, while the toolchain works with a
/// <see cref="TopsyTurvyType"/>.  This map converts between them: a scalar CLR type becomes a <see cref="ScalarType"/>,
/// and a one-dimensional array of one becomes an <see cref="ArrayType"/>.  Any other type is unmapped.
/// </para>
/// </remarks>
public static class ClrTypeMap
{
    private static readonly IReadOnlyDictionary<Type, LiteralType> ClrToLiteral = new Dictionary<Type, LiteralType>()
    {
        [typeof(int)] = LiteralType.Integer,
        [typeof(long)] = LiteralType.Long,
        [typeof(short)] = LiteralType.Short,
        [typeof(sbyte)] = LiteralType.SignedByte,
        [typeof(uint)] = LiteralType.UnsignedInteger,
        [typeof(ulong)] = LiteralType.UnsignedLong,
        [typeof(ushort)] = LiteralType.UnsignedShort,
        [typeof(byte)] = LiteralType.Byte,
        [typeof(double)] = LiteralType.Double,
        [typeof(float)] = LiteralType.Single,
        [typeof(string)] = LiteralType.String,
        [typeof(char)] = LiteralType.Char,
        [typeof(bool)] = LiteralType.Boolean,
    };

    private static readonly IReadOnlyDictionary<LiteralType, Type> LiteralToClr =
        ClrToLiteral.ToDictionary(pair => pair.Value, pair => pair.Key);

    /// <summary>
    /// Attempts to map a CLR type to its Topsy Turvy <see cref="LiteralType"/>.
    /// </summary>
    /// <param name="clrType">The CLR type to map.</param>
    /// <param name="literalType">The mapped <see cref="LiteralType"/> when this method returns <c>true</c>.</param>
    /// <returns><c>true</c> if the type is mapped, otherwise <c>false</c>.</returns>
    public static bool TryGetLiteralType(Type clrType, out LiteralType literalType) =>
        ClrToLiteral.TryGetValue(clrType, out literalType);

    /// <summary>
    /// Attempts to map a Topsy Turvy <see cref="LiteralType"/> to its CLR type.
    /// </summary>
    /// <param name="literalType">The literal type to map.</param>
    /// <param name="clrType">The mapped CLR type when this method returns <c>true</c>.</param>
    /// <returns><c>true</c> if the type is mapped, otherwise <c>false</c>.</returns>
    public static bool TryGetClrType(LiteralType literalType, out Type? clrType) =>
        LiteralToClr.TryGetValue(literalType, out clrType);

    /// <summary>
    /// Attempts to map a CLR type, which may be an array, to its Topsy Turvy type.
    /// </summary>
    /// <param name="clrType">The CLR type to map.</param>
    /// <param name="type">The mapped type when this method returns <c>true</c>, otherwise <c>null</c>.</param>
    /// <returns><c>true</c> if <paramref name="clrType"/> is a mapped scalar or a one-dimensional array of one, otherwise <c>false</c>.</returns>
    /// <remarks>
    /// An array of arrays is not supported: the element type is mapped through the same scalar table
    /// <see cref="TryGetLiteralType"/> uses, so a nested array element type returns <c>false</c> in the same way as
    /// any other unmapped type.
    /// </remarks>
    public static bool TryGetTopsyTurvyType(Type clrType, [NotNullWhen(true)] out TopsyTurvyType? type)
    {
        if (TryGetLiteralType(clrType, out LiteralType scalarKind))
        {
            type = new ScalarType(scalarKind);
            return true;
        }

        if (clrType.IsSZArray
            && clrType.GetElementType() is Type elementClrType
            && TryGetLiteralType(elementClrType, out LiteralType elementKind))
        {
            type = new ArrayType(new ScalarType(elementKind));
            return true;
        }

        type = null;
        return false;
    }
}
