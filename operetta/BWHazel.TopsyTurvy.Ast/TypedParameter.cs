using System.Text.Json.Serialization;
using BWHazel.TopsyTurvy.Ast.Types;

namespace BWHazel.TopsyTurvy.Ast;

/// <summary>
/// Represents a function parameter with its declared name, type and source location.
/// </summary>
/// <remarks>
/// The type corresponds to the <c>AS A &lt;type&gt;</c> annotation that is required for every parameter in a
/// <c>UNDER THE TERMS OF</c> clause, for example <c>AS A LITTLE LIST OF YARN</c>.
/// </remarks>
/// <param name="Name">The parameter identifier as written.</param>
/// <param name="TypeAnnotation">The declared type of the parameter.</param>
/// <param name="Span">The source span covering the parameter identifier token.</param>
public record TypedParameter(string Name, TypeAnnotation TypeAnnotation, SourceSpan Span)
{
    /// <summary>
    /// Gets the kind of the parameter type.
    /// </summary>
    [JsonIgnore]
    public LiteralType Type => LegacyTypeKinds.KindOf(this.TypeAnnotation);

    /// <summary>
    /// Gets the element kind of an array parameter, otherwise <c>null</c>.
    /// </summary>
    [JsonIgnore]
    public LiteralType? ArrayElementType => LegacyTypeKinds.ElementKindOf(this.TypeAnnotation);

    /// <summary>
    /// Gets the pointee kind of a pointer parameter, otherwise <c>null</c>.
    /// </summary>
    [JsonIgnore]
    public LiteralType? PointeeType => LegacyTypeKinds.PointeeKindOf(this.TypeAnnotation);
}
