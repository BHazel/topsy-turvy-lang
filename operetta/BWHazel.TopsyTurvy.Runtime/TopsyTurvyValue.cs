using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using BWHazel.TopsyTurvy.Ast;
using BWHazel.TopsyTurvy.TypeSystem;

namespace BWHazel.TopsyTurvy.Runtime;

/// <summary>
/// Represents a runtime value in the Topsy Turvy interpreter.
/// </summary>
/// <remarks>
/// <para>
/// Instances of <see cref="TopsyTurvyValue"/> only exist at runtime and are not part of the AST.  They are created using static
/// factory methods for each supported literal type to ensure consistency between the underlying .NET value and the Topsy Turvy
/// literal type.
/// </para>
/// <para>
/// The supported types and their .NET representations are:
/// </para>
/// <para>
/// | Topsy Turvy Keyword     | <see cref="LiteralType"/>  | .NET Type                    |
/// |-------------------------|----------------------------|------------------------------|
/// | `PEER`                  | `Integer`                  | `int`                        |
/// | `CHANCELLOR`            | `Long`                     | `long`                       |
/// | `PIRATE`                | `Short`                    | `short`                      |
/// | `SAUSAGE-ROLL`          | `SignedByte`               | `sbyte`                      |
/// | `STANDING PEER`         | `UnsignedInteger`          | `uint`                       |
/// | `STANDING CHANCELLOR`   | `UnsignedLong`             | `ulong`                      |
/// | `STANDING PIRATE`       | `UnsignedShort`            | `ushort`                     |
/// | `STANDING SAUSAGE-ROLL` | `Byte`                     | `byte`                       |
/// | `FATHOM`                | `Double`                   | `double`                     |
/// | `FOOT`                  | `Single`                   | `float`                      |
/// | `YARN`                  | `String`                   | `string`                     |
/// | `STITCH`                | `Char`                     | `char`                       |
/// | `DECREE`                | `Boolean`                  | `bool`                       |
/// | `NAUGHT`                | `Null`                     | `null`                       |
/// | `A LITTLE LIST OF`      | `Array`                    | `List&lt;TopsyTurvyValue&gt;`|
/// | `A GALLERY PICTURE OF`  | `Pointer`                  | `TopsyTurvyPointerTarget`    |
///
/// </para>
/// <para>
/// <see cref="Type"/> is the full type of a value, including the element type of an array, even an empty one, and the
/// pointee type of a pointer.  A <c>NAUGHT</c> value held by a variable keeps the declared type of that variable,
/// while <see cref="LiteralType"/> still reports it as <c>Null</c>.
/// </para>
/// </remarks>
public sealed class TopsyTurvyValue
{
    /// <summary>
    /// Initialises a new instance of the <see cref="TopsyTurvyValue"/> class with the specified raw value and type.
    /// </summary>
    /// <param name="rawValue">The underlying .NET value.</param>
    /// <param name="type">The type of the value.</param>
    private TopsyTurvyValue(object? rawValue, TopsyTurvyType type)
    {
        this.RawValue = rawValue;
        this.Type = type;
    }

    /// <summary>
    /// Initialises a new instance of the <see cref="TopsyTurvyValue"/> class holding a scalar value.
    /// </summary>
    /// <param name="rawValue">The underlying .NET value.</param>
    /// <param name="kind">The scalar kind of the value.</param>
    private TopsyTurvyValue(object rawValue, LiteralType kind)
        : this(rawValue, new ScalarType(kind))
    {
    }

    /// <summary>
    /// Gets the underlying .NET value.
    /// </summary>
    public object? RawValue { get; }

    /// <summary>
    /// Gets the type of this value.
    /// </summary>
    public TopsyTurvyType Type { get; }

    /// <summary>
    /// Gets the scalar kind of content this value holds, or <c>null</c> for an array or a pointer.
    /// </summary>
    /// <remarks>
    /// Any <c>NAUGHT</c> value gives <see cref="LiteralType.Null"/>, whatever its type.
    /// </remarks>
    public LiteralType? LiteralType => this.RawValue is null
        ? Ast.LiteralType.Null
        : this.Type switch
        {
            ScalarType scalar => scalar.Kind,
            ArrayType or PointerType => null,
            _ => Ast.LiteralType.Null
        };

    /// <summary>
    /// Gets a value indicating whether this value holds an array.
    /// </summary>
    public bool IsArray => this.RawValue is not null && this.Type is ArrayType;

    /// <summary>
    /// Gets a value indicating whether this value holds a pointer.
    /// </summary>
    public bool IsPointer => this.RawValue is not null && this.Type is PointerType;

    /// <summary>
    /// Gets the Topsy Turvy name of what this value holds.
    /// </summary>
    public string DisplayName => this.RawValue is null
        ? Keywords.TypeNames.Naught
        : this.Type.DisplayName;

    /// <summary>
    /// Gets the name of the kind of content this value holds, as used in runtime error messages.
    /// </summary>
    public string KindName => this.LiteralType?.ToString()
        ?? (this.IsArray ? "Array" : "Pointer");

    /// <summary>
    /// Creates a 32-bit signed integer value (<c>PEER</c>).
    /// </summary>
    /// <param name="value">The integer value.</param>
    /// <returns>A new <see cref="TopsyTurvyValue"/> representing the integer value.</returns>
    /// <code>
    /// TopsyTurvyValue value = TopsyTurvyValue.Integer(42);
    /// </code>
    public static TopsyTurvyValue Integer(int value) => new(value, Ast.LiteralType.Integer);

    /// <summary>
    /// Creates a 64-bit signed integer value (<c>CHANCELLOR</c>).
    /// </summary>
    /// <param name="value">The long value.</param>
    /// <returns>A new <see cref="TopsyTurvyValue"/> representing the 64-bit signed integer.</returns>
    /// <code>
    /// TopsyTurvyValue value = TopsyTurvyValue.Long(1234567890123456789L);
    /// </code>
    public static TopsyTurvyValue Long(long value) => new(value, Ast.LiteralType.Long);

    /// <summary>
    /// Creates a 16-bit signed integer value (<c>PIRATE</c>).
    /// </summary>
    /// <param name="value">The short value.</param>
    /// <returns>A new <see cref="TopsyTurvyValue"/> representing the 16-bit signed integer.</returns>
    /// <code>
    /// TopsyTurvyValue value = TopsyTurvyValue.Short(30000);
    /// </code>
    public static TopsyTurvyValue Short(short value) => new(value, Ast.LiteralType.Short);

    /// <summary>
    /// Creates an 8-bit signed integer value (<c>SAUSAGE-ROLL</c>).
    /// </summary>
    /// <param name="value">The signed byte value.</param>
    /// <returns>A new <see cref="TopsyTurvyValue"/> representing the 8-bit signed integer.</returns>
    /// <code>
    /// TopsyTurvyValue value = TopsyTurvyValue.SignedByte(127);
    /// </code>
    public static TopsyTurvyValue SignedByte(sbyte value) => new(value, Ast.LiteralType.SignedByte);

    /// <summary>
    /// Creates a 32-bit unsigned integer value (<c>STANDING PEER</c>).
    /// </summary>
    /// <param name="value">The unsigned integer value.</param>
    /// <returns>A new <see cref="TopsyTurvyValue"/> representing the 32-bit unsigned integer.</returns>
    /// <code>
    /// TopsyTurvyValue value = TopsyTurvyValue.UnsignedInteger(4000000000u);
    /// </code>
    public static TopsyTurvyValue UnsignedInteger(uint value) => new(value, Ast.LiteralType.UnsignedInteger);

    /// <summary>
    /// Creates a 64-bit unsigned integer value (<c>STANDING CHANCELLOR</c>).
    /// </summary>
    /// <param name="value">The unsigned long value.</param>
    /// <returns>A new <see cref="TopsyTurvyValue"/> representing the 64-bit unsigned integer.</returns>
    /// <code>
    /// TopsyTurvyValue value = TopsyTurvyValue.UnsignedLong(18000000000000000000UL);
    /// </code>
    public static TopsyTurvyValue UnsignedLong(ulong value) => new(value, Ast.LiteralType.UnsignedLong);

    /// <summary>
    /// Creates a 16-bit unsigned integer value (<c>STANDING PIRATE</c>).
    /// </summary>
    /// <param name="value">The unsigned short value.</param>
    /// <returns>A new <see cref="TopsyTurvyValue"/> representing the 16-bit unsigned integer.</returns>
    /// <code>
    /// TopsyTurvyValue value = TopsyTurvyValue.UnsignedShort(60000);
    /// </code>
    public static TopsyTurvyValue UnsignedShort(ushort value) => new(value, Ast.LiteralType.UnsignedShort);

    /// <summary>
    /// Creates an 8-bit unsigned integer value (<c>STANDING SAUSAGE-ROLL</c>).
    /// </summary>
    /// <param name="value">The byte value.</param>
    /// <returns>A new <see cref="TopsyTurvyValue"/> representing the 8-bit unsigned integer.</returns>
    /// <code>
    /// TopsyTurvyValue value = TopsyTurvyValue.Byte(255);
    /// </code>
    public static TopsyTurvyValue Byte(byte value) => new(value, Ast.LiteralType.Byte);

    /// <summary>
    /// Creates a 64-bit double-precision floating-point value (<c>FATHOM</c>).
    /// </summary>
    /// <param name="value">The floating-point value.</param>
    /// <returns>A new <see cref="TopsyTurvyValue"/> representing the double-precision float.</returns>
    /// <code>
    /// TopsyTurvyValue value = TopsyTurvyValue.Double(3.14159265358979);
    /// </code>
    public static TopsyTurvyValue Double(double value) => new(value, Ast.LiteralType.Double);

    /// <summary>
    /// Creates a 32-bit single-precision floating-point value (<c>FOOT</c>).
    /// </summary>
    /// <param name="value">The single-precision float value.</param>
    /// <returns>A new <see cref="TopsyTurvyValue"/> representing the single-precision float.</returns>
    /// <code>
    /// TopsyTurvyValue value = TopsyTurvyValue.Single(3.14f);
    /// </code>
    public static TopsyTurvyValue Single(float value) => new(value, Ast.LiteralType.Single);

    /// <summary>
    /// Creates a string value (<c>YARN</c>).
    /// </summary>
    /// <param name="value">The string value.</param>
    /// <returns>A new <see cref="TopsyTurvyValue"/> representing the string.</returns>
    /// <code>
    /// TopsyTurvyValue value = TopsyTurvyValue.String("I am the very model of a modern Major-General!");
    /// </code>
    public static TopsyTurvyValue String(string value) => new(value, Ast.LiteralType.String);

    /// <summary>
    /// Creates a single-character value (<c>STITCH</c>).
    /// </summary>
    /// <param name="value">The character value.</param>
    /// <returns>A new <see cref="TopsyTurvyValue"/> representing the character.</returns>
    /// <code>
    /// TopsyTurvyValue value = TopsyTurvyValue.Char('G');
    /// </code>
    public static TopsyTurvyValue Char(char value) => new(value, Ast.LiteralType.Char);

    /// <summary>
    /// Creates a boolean value (<c>DECREE</c>).
    /// </summary>
    /// <param name="value">The boolean value.</param>
    /// <returns>A new <see cref="TopsyTurvyValue"/> representing the boolean.</returns>
    /// <code>
    /// TopsyTurvyValue yes = TopsyTurvyValue.Boolean(true);
    /// TopsyTurvyValue no = TopsyTurvyValue.Boolean(false);
    /// </code>
    public static TopsyTurvyValue Boolean(bool value) => new(value, Ast.LiteralType.Boolean);

    /// <summary>
    /// Creates a null value (<c>NAUGHT</c>).
    /// </summary>
    /// <param name="declaredType">The type of the variable holding the value, or <c>null</c> for <c>NAUGHT</c> on its own.</param>
    /// <returns>A new <see cref="TopsyTurvyValue"/> representing null.</returns>
    /// <code>
    /// TopsyTurvyValue value = TopsyTurvyValue.Null();
    /// </code>
    public static TopsyTurvyValue Null(TopsyTurvyType? declaredType = null) => new((object?)null, declaredType ?? new NullType());

    /// <summary>
    /// Creates an array value from a list of elements (<c>A LITTLE LIST OF</c>).
    /// </summary>
    /// <param name="elements">The ordered list of elements.</param>
    /// <param name="elementType">The declared element type of the array.</param>
    /// <remarks>
    /// The list is stored by reference; two array variables assigned to the same list share the same underlying storage,
    /// implementing reference semantics for arrays.
    /// </remarks>
    /// <returns>A new <see cref="TopsyTurvyValue"/> wrapping the element list.</returns>
    /// <code>
    /// List&lt;TopsyTurvyValue&gt; elements =
    /// [
    ///     TopsyTurvyValue.Integer(1),
    ///     TopsyTurvyValue.Integer(2),
    ///     TopsyTurvyValue.Integer(3),
    /// ];
    /// 
    /// TopsyTurvyValue value = TopsyTurvyValue.Array(elements, new ScalarType(LiteralType.Integer));
    /// </code>
    public static TopsyTurvyValue Array(List<TopsyTurvyValue> elements, TopsyTurvyType elementType) => new(elements, new ArrayType(elementType));

    /// <summary>
    /// Creates a pointer value referring to the given target (<c>A GALLERY PICTURE OF</c>).
    /// </summary>
    /// <param name="target">The location this pointer refers to.</param>
    /// <param name="pointeeType">The type of the value the pointer refers to, which every pointer value must carry.</param>
    /// <remarks>
    /// An unassigned pointer is represented by <see cref="Null"/>, not by this factory: a
    /// pointer value always carries a real target.
    /// </remarks>
    /// <returns>A new <see cref="TopsyTurvyValue"/> wrapping the pointer target.</returns>
    /// <code>
    /// TopsyTurvyPointerTarget target = TopsyTurvyPointerTarget.ForVariable(environment, "Number");
    /// TopsyTurvyValue value = TopsyTurvyValue.Pointer(target, new ScalarType(LiteralType.Integer));
    /// </code>
    public static TopsyTurvyValue Pointer(TopsyTurvyPointerTarget target, TopsyTurvyType pointeeType) => new(target, new PointerType(pointeeType));

    /// <summary>
    /// Converts this value to the declared type of the variable, element or parameter receiving it.
    /// </summary>
    /// <param name="declaredType">The declared type.</param>
    /// <remarks>
    /// Numbers are widened, and an integer is narrowed where its value fits.  <c>NAUGHT</c> takes the declared type.
    /// A value of an unrelated type is returned unchanged, as rejecting it is the job of the type checker.
    /// </remarks>
    /// <returns>The converted value.</returns>
    /// <exception cref="TopsyTurvyRuntimeException">Thrown when a number is out of range for the declared type.</exception>
    public TopsyTurvyValue ConvertTo(TopsyTurvyType declaredType)
    {
        if (declaredType is NullType or ErrorType || this.Type == declaredType)
        {
            return this;
        }

        if (this.RawValue is null)
        {
            return Null(declaredType);
        }

        if (declaredType is not ScalarType target || !TypeRules.IsNumeric(target) || !TypeRules.IsNumeric(this.Type))
        {
            return this;
        }

        if (TypeRules.IsAssignableFrom(target, this.Type))
        {
            return this.CastTo(target.Kind);
        }

        object? number = TypeRules.IsInteger(this.Type)
            ? this.LiteralType == Ast.LiteralType.UnsignedLong && (ulong)this.RawValue > long.MaxValue
                ? null
                : this.ToInt64()
            : this.ToDouble();

        return TypeRules.CheckNumericLiteral(number, target) switch
        {
            NumericLiteralFit.Fits => this.CastTo(target.Kind),
            NumericLiteralFit.NotApplicable when number is double => this,
            _ => throw new TopsyTurvyRuntimeException($"{this} is out of range for {target.DisplayName}.")
        };
    }

    /// <summary>
    /// Evaluates the truthiness of this value in a boolean context.
    /// </summary>
    /// <remarks>
    /// <para>
    /// For each supported type, a value is considered truthy when:
    /// * All integer types (<c>PEER</c>, <c>CHANCELLOR</c>, <c>PIRATE</c>, <c>SAUSAGE-ROLL</c> and their unsigned variants): Any non-zero value.
    /// * Floating-point types (<c>FATHOM</c>, <c>FOOT</c>): Any non-zero value.
    /// * <c>YARN</c>: Any non-empty string.
    /// * <c>STITCH</c>: Any character other than the null character (<c>'\0'</c>).
    /// * <c>DECREE</c>: <c>true</c>.
    /// * <c>NAUGHT</c>: Never truthy.
    /// * Arrays: Non-empty.
    /// * Pointers: Always truthy, since an unassigned pointer is represented by <c>NAUGHT</c> rather than a pointer value.
    /// </para>
    /// </remarks>
    /// <returns><c>true</c> for truthy values; otherwise <c>false</c>.</returns>
    /// <code>
    /// TopsyTurvyValue.Integer(1).IsTruthy();       // true
    /// TopsyTurvyValue.Integer(0).IsTruthy();       // false
    /// TopsyTurvyValue.String("hello").IsTruthy();  // true
    /// TopsyTurvyValue.String("").IsTruthy();       // false
    /// TopsyTurvyValue.Null().IsTruthy();           // false
    /// </code>
    public bool IsTruthy() => LiteralType switch
    {
        Ast.LiteralType.Integer => (int)this.RawValue! != 0,
        Ast.LiteralType.Long => (long)this.RawValue! != 0L,
        Ast.LiteralType.Short => (short)this.RawValue! != 0,
        Ast.LiteralType.SignedByte => (sbyte)this.RawValue! != 0,
        Ast.LiteralType.UnsignedInteger => (uint)this.RawValue! != 0u,
        Ast.LiteralType.UnsignedLong => (ulong)this.RawValue! != 0UL,
        Ast.LiteralType.UnsignedShort => (ushort)this.RawValue! != 0,
        Ast.LiteralType.Byte => (byte)this.RawValue! != 0,
        Ast.LiteralType.Double => (double)this.RawValue! != 0.0,
        Ast.LiteralType.Single => (float)this.RawValue! != 0.0f,
        Ast.LiteralType.String => !string.IsNullOrEmpty((string)this.RawValue!),
        Ast.LiteralType.Char => (char)this.RawValue! != '\0',
        Ast.LiteralType.Boolean => (bool)this.RawValue!,
        Ast.LiteralType.Null => false,
        _ when this.IsArray => ((List<TopsyTurvyValue>)this.RawValue!).Count > 0,
        _ when this.IsPointer => true,
        _ => true
    };

    /// <summary>
    /// Casts this value to the specified target type.
    /// </summary>
    /// <param name="targetType">The target Topsy Turvy type.</param>
    /// <remarks>
    /// <para>
    /// All numeric types (<c>PEER</c>, <c>CHANCELLOR</c>, <c>PIRATE</c>, <c>SAUSAGE-ROLL</c> and their unsigned
    /// variants, <c>FATHOM</c>, <c>FOOT</c>) can be cast to any other numeric type.  Integer values are truncated or
    /// widened as needed and floating-point values lose the fractional part when cast to an integer type.
    /// </para>
    /// <para>
    /// <c>STITCH</c> casts to integer types as the Unicode code-point of the character, whereas integer types cast to
    /// <c>STITCH</c> using the code-point as a character.  Casting a <c>YARN</c> to <c>STITCH</c> takes the first
    /// character of the string.  Casting an empty string is a runtime error.
    /// </para>
    /// <para>
    /// Arrays can only be cast to <c>YARN</c> (via <see cref="ToString"/>) or <c>DECREE</c> (via <see cref="IsTruthy"/>).
    /// Casting an array to any other type throws a <see cref="TopsyTurvyRuntimeException"/>.  Pointers follow the
    /// same restriction: a pointer can only be cast to <c>YARN</c>, which renders its synthetic display address, or
    /// <c>DECREE</c>.
    /// </para>
    /// </remarks>
    /// <returns>A new <see cref="TopsyTurvyValue"/> of the target type.</returns>
    /// <exception cref="TopsyTurvyRuntimeException">Thrown when the value cannot be cast to the target type.</exception>
    /// <code>
    /// // Casting to Long
    /// TopsyTurvyValue peer = TopsyTurvyValue.Integer(42);
    /// TopsyTurvyValue chancellor = peer.CastTo(LiteralType.Long);
    ///
    /// // Casting to Integer
    /// TopsyTurvyValue fathom = TopsyTurvyValue.Double(3.9);
    /// TopsyTurvyValue truncated = fathom.CastTo(LiteralType.Integer);
    /// </code>
    public TopsyTurvyValue CastTo(LiteralType targetType)
    {
        if (LiteralType == targetType)
        {
            return this;
        }

        if (this.IsArray && targetType is not (Ast.LiteralType.String or Ast.LiteralType.Boolean))
        {
            throw new TopsyTurvyRuntimeException($"Cannot cast an array to {targetType}.");
        }

        if (this.IsPointer && targetType is not (Ast.LiteralType.String or Ast.LiteralType.Boolean))
        {
            throw new TopsyTurvyRuntimeException($"Cannot cast a pointer to {targetType}.");
        }

        return targetType switch
        {
            Ast.LiteralType.Integer => Integer((int)this.ToInt64()),
            Ast.LiteralType.Long => Long(this.ToInt64()),
            Ast.LiteralType.Short => Short((short)this.ToInt64()),
            Ast.LiteralType.SignedByte => SignedByte((sbyte)this.ToInt64()),
            Ast.LiteralType.UnsignedInteger => UnsignedInteger((uint)this.ToUInt64()),
            Ast.LiteralType.UnsignedLong => UnsignedLong(this.ToUInt64()),
            Ast.LiteralType.UnsignedShort => UnsignedShort((ushort)this.ToUInt64()),
            Ast.LiteralType.Byte => Byte((byte)this.ToUInt64()),
            Ast.LiteralType.Double => Double(this.ToDouble()),
            Ast.LiteralType.Single => Single((float)this.ToDouble()),
            Ast.LiteralType.Char => Char(this.ToChar()),
            Ast.LiteralType.String => String(this.ToString()),
            Ast.LiteralType.Boolean => Boolean(this.IsTruthy()),
            Ast.LiteralType.Null => Null(),
            _ => this
        };
    }

    /// <summary>
    /// Returns the string representation of this value.
    /// </summary>
    /// <remarks>
    /// Values render according to the following rules:
    /// * Numeric values render as their decimal representation.
    /// * String values render as the raw string, not quoted.
    /// * Boolean values render as <c>VERITY</c> (<c>true</c>) or <c>NAY</c> (<c>false</c>).
    /// * Character values render as the bare character, not quoted.
    /// * Null renders as <c>NAUGHT</c>.
    /// * Arrays render as a comma-separated, bracket-enclosed list.
    /// * Pointers render as a synthetic, address-shaped hexadecimal string derived from the target handle identifier, with no relation to any real memory location.
    /// * All other types use the default .NET <see cref="object.ToString"/> of their underlying value.
    /// </remarks>
    /// <returns>A string representation of this value.</returns>
    /// <code>
    /// TopsyTurvyValue.Boolean(true).ToString();   // "VERITY"
    /// TopsyTurvyValue.Boolean(false).ToString();  // "NAY"
    /// TopsyTurvyValue.Null().ToString();          // "NAUGHT"
    /// TopsyTurvyValue.Integer(42).ToString();     // "42"
    /// TopsyTurvyValue.Char('G').ToString();       // "G"
    /// </code>
    public override string ToString() => LiteralType switch
    {
        Ast.LiteralType.Boolean => (bool)this.RawValue!
            ? Keywords.Literals.Verity
            : Keywords.Literals.Nay,
        Ast.LiteralType.Null => Keywords.Literals.Naught,
        _ when this.IsArray => "[" + string.Join(", ", ((List<TopsyTurvyValue>)this.RawValue!).Select(v => v.ToString())) + "]",
        _ when this.IsPointer => ((TopsyTurvyPointerTarget)this.RawValue!).ToString(),
        Ast.LiteralType.Char => ((char)this.RawValue!).ToString(),
        _ => this.RawValue?.ToString() ?? Keywords.Literals.Naught
    };

    /// <summary>
    /// Converts this numeric value to a <see cref="long"/> for use in integer cast operations.
    /// </summary>
    /// <remarks>
    /// Unsigned values larger than <see cref="long.MaxValue"/> are truncated.  Floating-point values lose their
    /// fractional part.  String values are parsed but an unparseable string throws a <see cref="TopsyTurvyRuntimeException"/>.
    /// </remarks>
    /// <returns>The value represented as a <see cref="long"/>.</returns>
    /// <exception cref="TopsyTurvyRuntimeException">Thrown when the source type cannot be converted to an integer.</exception>
    private long ToInt64() => this.LiteralType switch
    {
        Ast.LiteralType.Integer => (long)(int)this.RawValue!,
        Ast.LiteralType.Long => (long)this.RawValue!,
        Ast.LiteralType.Short => (long)(short)this.RawValue!,
        Ast.LiteralType.SignedByte => (long)(sbyte)this.RawValue!,
        Ast.LiteralType.UnsignedInteger => (long)(uint)this.RawValue!,
        Ast.LiteralType.UnsignedLong => (long)(ulong)this.RawValue!,
        Ast.LiteralType.UnsignedShort => (long)(ushort)this.RawValue!,
        Ast.LiteralType.Byte => (long)(byte)this.RawValue!,
        Ast.LiteralType.Double => (long)(double)this.RawValue!,
        Ast.LiteralType.Single => (long)(float)this.RawValue!,
        Ast.LiteralType.Boolean => (bool)this.RawValue! ? 1L : 0L,
        Ast.LiteralType.Null => 0L,
        Ast.LiteralType.Char => (long)(char)this.RawValue!,
        Ast.LiteralType.String =>
            long.TryParse((string)this.RawValue!, NumberStyles.Integer, CultureInfo.InvariantCulture, out long parsedLong)
                ? parsedLong
                : int.TryParse((string)this.RawValue!, NumberStyles.Integer, CultureInfo.InvariantCulture, out int parsedInt)
                    ? (long)parsedInt
                    : throw new TopsyTurvyRuntimeException(this.GetInvalidCastErrorMessage(Keywords.TypeNames.Peer)),
        _ => throw new TopsyTurvyRuntimeException($"Cannot convert {this.KindName} to an integer.")
    };

    /// <summary>
    /// Converts this numeric value to a <see cref="ulong"/> for use in unsigned integer cast operations.
    /// </summary>
    /// <remarks>
    /// Negative signed values wrap according to two's-complement truncation.  String values are parsed as
    /// <see cref="ulong"/> but an unparseable string throws a <see cref="TopsyTurvyRuntimeException"/>.
    /// </remarks>
    /// <returns>The value represented as a <see cref="ulong"/>.</returns>
    /// <exception cref="TopsyTurvyRuntimeException">Thrown when the source type cannot be converted to an unsigned integer.</exception>
    private ulong ToUInt64() => this.LiteralType switch
    {
        Ast.LiteralType.Integer => (ulong)(int)this.RawValue!,
        Ast.LiteralType.Long => (ulong)(long)this.RawValue!,
        Ast.LiteralType.Short => (ulong)(short)this.RawValue!,
        Ast.LiteralType.SignedByte => (ulong)(sbyte)this.RawValue!,
        Ast.LiteralType.UnsignedInteger => (ulong)(uint)this.RawValue!,
        Ast.LiteralType.UnsignedLong => (ulong)this.RawValue!,
        Ast.LiteralType.UnsignedShort => (ulong)(ushort)this.RawValue!,
        Ast.LiteralType.Byte => (ulong)(byte)this.RawValue!,
        Ast.LiteralType.Double => (ulong)(double)this.RawValue!,
        Ast.LiteralType.Single => (ulong)(float)this.RawValue!,
        Ast.LiteralType.Boolean => (bool)this.RawValue! ? 1UL : 0UL,
        Ast.LiteralType.Null => 0UL,
        Ast.LiteralType.Char => (ulong)(char)this.RawValue!,
        Ast.LiteralType.String =>
            ulong.TryParse((string)this.RawValue!, NumberStyles.Integer, CultureInfo.InvariantCulture, out ulong parsed)
                ? parsed
                : throw new TopsyTurvyRuntimeException(this.GetInvalidCastErrorMessage(Keywords.TypeNames.Standing + " " + Keywords.TypeNames.Peer)),
        _ => throw new TopsyTurvyRuntimeException($"Cannot convert {this.KindName} to an unsigned integer.")
    };

    /// <summary>
    /// Converts this value to a <see cref="double"/> for use in floating-point cast and arithmetic operations.
    /// </summary>
    /// <remarks>
    /// String values are parsed but an unparseable string throws a <see cref="TopsyTurvyRuntimeException"/>.
    /// </remarks>
    /// <returns>The value represented as a <see cref="double"/>.</returns>
    /// <exception cref="TopsyTurvyRuntimeException">Thrown when the source type cannot be converted to a floating-point value.</exception>
    private double ToDouble() => this.LiteralType switch
    {
        Ast.LiteralType.Integer => (double)(int)this.RawValue!,
        Ast.LiteralType.Long => (double)(long)this.RawValue!,
        Ast.LiteralType.Short => (double)(short)this.RawValue!,
        Ast.LiteralType.SignedByte => (double)(sbyte)this.RawValue!,
        Ast.LiteralType.UnsignedInteger => (double)(uint)this.RawValue!,
        Ast.LiteralType.UnsignedLong => (double)(ulong)this.RawValue!,
        Ast.LiteralType.UnsignedShort => (double)(ushort)this.RawValue!,
        Ast.LiteralType.Byte => (double)(byte)this.RawValue!,
        Ast.LiteralType.Double => (double)this.RawValue!,
        Ast.LiteralType.Single => (double)(float)this.RawValue!,
        Ast.LiteralType.Boolean => (bool)this.RawValue! ? 1.0 : 0.0,
        Ast.LiteralType.Null => 0.0,
        Ast.LiteralType.Char => (double)(char)this.RawValue!,
        Ast.LiteralType.String =>
            double.TryParse((string)this.RawValue!, NumberStyles.Float, CultureInfo.InvariantCulture, out double parsed)
                ? parsed
                : throw new TopsyTurvyRuntimeException(this.GetInvalidCastErrorMessage(Keywords.TypeNames.Fathom)),
        _ => throw new TopsyTurvyRuntimeException($"Cannot convert {this.KindName} to a floating-point value.")
    };

    /// <summary>
    /// Converts this value to a <see cref="char"/> for use in character cast operations.
    /// </summary>
    /// <remarks>
    /// Integer types cast using the Unicode code-point.  String values take the first character but casting an empty
    /// string throws a <see cref="TopsyTurvyRuntimeException"/>.
    /// </remarks>
    /// <returns>The value represented as a <see cref="char"/>.</returns>
    /// <exception cref="TopsyTurvyRuntimeException">Thrown when the source type cannot be converted to a character.</exception>
    private char ToChar() => this.LiteralType switch
    {
        Ast.LiteralType.Integer => (char)(int)this.RawValue!,
        Ast.LiteralType.Long => (char)(long)this.RawValue!,
        Ast.LiteralType.Short => (char)(short)this.RawValue!,
        Ast.LiteralType.SignedByte => (char)(sbyte)this.RawValue!,
        Ast.LiteralType.UnsignedInteger => (char)(uint)this.RawValue!,
        Ast.LiteralType.UnsignedLong => (char)(ulong)this.RawValue!,
        Ast.LiteralType.UnsignedShort => (char)(ushort)this.RawValue!,
        Ast.LiteralType.Byte => (char)(byte)this.RawValue!,
        Ast.LiteralType.Double => (char)(double)this.RawValue!,
        Ast.LiteralType.Single => (char)(float)this.RawValue!,
        Ast.LiteralType.Boolean => (bool)this.RawValue! ? '\x01' : '\0',
        Ast.LiteralType.Null => '\0',
        Ast.LiteralType.Char => (char)this.RawValue!,
        Ast.LiteralType.String when !string.IsNullOrEmpty((string)this.RawValue!) => ((string)this.RawValue!)[0],
        Ast.LiteralType.String => throw new TopsyTurvyRuntimeException("Cannot cast an empty YARN to STITCH."),
        _ => throw new TopsyTurvyRuntimeException($"Cannot convert {this.KindName} to a character.")
    };

    /// <summary>
    /// Builds an error message for an invalid cast operation.
    /// </summary>
    /// <param name="targetType">The target Topsy Turvy type keyword.</param>
    /// <returns>An error message indicating the invalid cast.</returns>
    private string GetInvalidCastErrorMessage(string targetType) => $"Cannot cast '{this.RawValue}' to {targetType}.";
}
