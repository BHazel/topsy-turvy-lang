using BWHazel.TopsyTurvy.Sdk.Interop.Bindings;

namespace BWHazel.TopsyTurvy.Tests.LanguageServer;

/// <summary>
/// A binding class declaring an external function within a namespace.
/// </summary>
public sealed class TestNamespacedBindingClass
{
    /// <summary>
    /// Does nothing.
    /// </summary>
    [TopsyTurvyFunction(Namespace = ["Testing"])]
    public static void TestNamespacedWrite()
    {
    }
}
