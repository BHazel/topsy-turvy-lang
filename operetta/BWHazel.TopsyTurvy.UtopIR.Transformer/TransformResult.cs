using System.Collections.Generic;
using BWHazel.TopsyTurvy.UtopIR.Ast;

namespace BWHazel.TopsyTurvy.UtopIR.Transformer;

/// <summary>
/// The outcome of transforming a programme together with the files it imports.
/// </summary>
/// <param name="Program">The flattened UtopIR programme, holding the functions of every file.</param>
/// <param name="FunctionSourceFiles">The name of the source file each function was declared in, keyed by its full UtopIR function name and omitting the implicit <c>Opera</c> entry point.</param>
/// <remarks>
/// UtopIR has no notion of a source file, so this travels beside the <see cref="UtopIRProgram"/> for the
/// back ends that need it, such as one that groups functions into classes.
/// </remarks>
public sealed record TransformResult(UtopIRProgram Program, IReadOnlyDictionary<string, string> FunctionSourceFiles);
