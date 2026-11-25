using System.Collections.Generic;

namespace BWHazel.TopsyTurvy.UtopIR.Emitters.Cil;

/// <summary>
/// Options controlling how the <see cref="CilEmitter"/> produces a .NET assembly.
/// </summary>
/// <param name="AssemblyName">The name of the assembly used as the CLR assembly identity and the module name.</param>
/// <param name="OutputPath">The absolute or relative file path where the emitted assembly will be written. Ignored when <paramref name="OutputKind"/> is <see cref="CilOutputKind.IlSourceOnly"/>.</param>
/// <param name="OutputKind">The kind of output to produce.</param>
/// <param name="ExternalFunctions">The functions callable via <c>summon</c> or <c>summon.find</c>, or <c>null</c> for none.</param>
/// <param name="HostInjectedServices">The services available to satisfy an external function trailing host-injected parameters, or <c>null</c> for none.</param>
/// <param name="RootNamespace">The .NET root namespace for every emitted type, or <c>null</c> or empty to use the assembly name when the programme uses no namespaces.</param>
/// <param name="FunctionClasses">The class name for each function, keyed by its full UtopIR name, or <c>null</c> to place every function on the <c>Opera</c> class.</param>
public sealed record CilEmitOptions(
    string AssemblyName,
    string OutputPath,
    CilOutputKind OutputKind,
    IReadOnlyList<CilExternalFunction>? ExternalFunctions = null,
    IReadOnlyList<CilHostInjectedService>? HostInjectedServices = null,
    string? RootNamespace = null,
    IReadOnlyDictionary<string, string>? FunctionClasses = null);
