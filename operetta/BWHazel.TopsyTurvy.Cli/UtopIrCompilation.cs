using System.Collections.Generic;
using BWHazel.TopsyTurvy.UtopIR.Ast;

namespace BWHazel.TopsyTurvy.Cli;

/// <summary>
/// A UtopIR programme together with the class each of its functions belongs to on a class-based target.
/// </summary>
/// <param name="Program">The UtopIR programme.</param>
/// <param name="FunctionClasses">The class name for each function, keyed by its full UtopIR name, or <c>null</c> when the programme came from <c>.utopir</c> source and so has no file information.</param>
public sealed record UtopIrCompilation(UtopIRProgram Program, IReadOnlyDictionary<string, string>? FunctionClasses);
