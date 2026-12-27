using System.Collections.Generic;
using BWHazel.TopsyTurvy.UtopIR.Ast;

namespace BWHazel.TopsyTurvy.UtopIR.Emitters.Cil;

/// <summary>
/// Determines which .NET class each function of a programme belongs to.
/// </summary>
public static class CilFunctionClassMap
{
    /// <summary>
    /// Builds the class name for each function from the file it was declared in.
    /// </summary>
    /// <param name="entryFileName">The name of the entry file without directory or extension.</param>
    /// <param name="functionSourceFiles">The name of the file each function was declared in, keyed by its full UtopIR function name.</param>
    /// <returns>A map from full UtopIR function name to class name, which leaves out the functions that belong on the <c>Opera</c> class.</returns>
    /// <remarks>
    /// A function without a namespace in the entry file stays on <c>Opera</c>, so it is left out of the map.
    /// Every other function is placed on a class named after its file in Pascal Case.
    /// </remarks>
    public static IReadOnlyDictionary<string, string> Build(string entryFileName, IReadOnlyDictionary<string, string> functionSourceFiles)
    {
        Dictionary<string, string> classes = [];
        foreach ((string functionName, string fileName) in functionSourceFiles)
        {
            bool isEntryFileFunctionWithoutNamespace = fileName == entryFileName && !functionName.Contains(UtopIRKeywords.NamespaceDelimiter);
            if (!isEntryFileFunctionWithoutNamespace)
            {
                classes[functionName] = CilNaming.ToPascalCase(fileName);
            }
        }

        return classes;
    }
}
