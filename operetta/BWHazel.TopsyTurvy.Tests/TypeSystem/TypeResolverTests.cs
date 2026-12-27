using System;
using BWHazel.TopsyTurvy.Ast;
using BWHazel.TopsyTurvy.Ast.Types;
using BWHazel.TopsyTurvy.TypeSystem;
using Shouldly;
using Xunit;

namespace BWHazel.TopsyTurvy.Tests.TypeSystem;

/// <summary>
/// Tests for the <see cref="TypeResolver"/> class.
/// </summary>
public class TypeResolverTests
{
    /// <summary>
    /// Tests that a nested annotation resolves at every level.
    /// </summary>
    [Fact]
    public void Resolve_NestedAnnotation_ResolvesEveryLevel()
    {
        SourceSpan span = new(new(1, 1), new(1, 2));
        TypeAnnotation annotation = new ArrayTypeAnnotation()
        {
            Span = span,
            Element = new PointerTypeAnnotation()
            {
                Span = span,
                Pointee = new ScalarTypeAnnotation()
                {
                    Span = span,
                    Kind = LiteralType.Long
                }
            }
        };

        TopsyTurvyType result = TypeResolver.Resolve(annotation);

        result.ShouldBe(new ArrayType(new PointerType(new ScalarType(LiteralType.Long))));
    }

    /// <summary>
    /// Tests that an annotation with no resolution is rejected.
    /// </summary>
    [Fact]
    public void Resolve_UnknownAnnotation_Throws()
    {
        TestTypeAnnotation annotation = new()
        {
            Span = new(new(1, 1),
            new(1, 2))
        };

        Action resolve = () => _ = TypeResolver.Resolve(annotation);

        Should.Throw<NotSupportedException>(resolve);
    }
}
