using System;
using System.Collections.Generic;
using System.IO;
using BWHazel.TopsyTurvy.Bindings;
using BWHazel.TopsyTurvy.UtopIR.Ast;
using BWHazel.TopsyTurvy.UtopIR.Emitters.Cil;
using BWHazel.TopsyTurvy.UtopIR.Transformer.VariableNameFormatters;

namespace BWHazel.TopsyTurvy.Cli.OptionsResolvers;

/// <summary>
/// Resolves and executes:
/// * <c>--emit dotnet-cil</c> emit format to write .NET CIL to STDOUT.
/// * <c>--target dotnet</c> target to compile to a .NET assembly at the requested output path.
/// </summary>
/// <remarks>
/// ### Command-Line Configuration
/// <c>varFormat</c>: Specifies how temporary variables are named during transformation and displayed in emitted CIL.
/// * <c>verbose</c>: Descriptive variable names comprising instruction and operand information; implemented by <see cref="InstructionDetailVariableFormatter"/>.
/// * <c>numeric</c> (default). Short incrementing integer variable names; implemented by <see cref="IncrementingIntVariableFormatter"/>.
/// 
/// Ignored for <c>.utopir</c> input, which has no transformation step.
///
/// <c>type</c>: Specifies the kind of assembly built by <c>--target dotnet</c>, which is ignored by <c>--emit dotnet-cil</c>.
/// * <c>executable</c> or <c>exe</c> (default): An assembly with <c>Opera.Main</c> as its entry point and a <c>runtimeconfig.json</c> configuration file alongside it.
/// * <c>library</c> or <c>lib</c>: An assembly with no entry point that can be referenced from other .NET projects.
///
/// <c>rootNamespace</c>: Specifies the .NET namespace that holds every emitted type, in .NET form such as <c>Mikado.Titipu</c>.
/// When omitted the assembly name is used, unless the programme declares namespaces usig <c>TOWN</c> statements, in which case the
/// namespace hierarchy is emitted at the top level. The <c>Opera</c> class, its <c>Main</c> method and the <c>PointerHandle</c> class
/// always remain in the root namespace, which is the global namespace when no root is given and namespaces are used.
///
/// ### Additional Configuration
/// A <see cref="CilEmitOptions"/> instance is populated directly from the dedicated <c>--output</c> flag,
/// plus the Standard Library projected into <see cref="CilEmitOptions.ExternalFunctions"/>/
/// <see cref="CilEmitOptions.HostInjectedServices"/> via <see cref="ExternalFunctionCilProjection"/>, so
/// <c>summon</c>/<c>summon.find</c> calls resolve the same way regardless of input format. When the
/// emitted executable made at least one such call, every path in
/// <see cref="ExternalFunctionCilProjection.DeploymentAssemblyPaths"/> is copied alongside the output
/// so it can run standalone.
/// </remarks>
public sealed class DotNetCilOptionsResolver : IEmitterOptionsResolver<CilTargetOptions>
{
    private const string TypeKey = "type";
    private const string RootNamespaceKey = "rootNamespace";

    /// <inheritdoc/>
    public IReadOnlyCollection<string> GetAllowedExtensions() => [FileManager.TopsyTurvyFileExtension, FileManager.UtopirFileExtension];

    /// <inheritdoc/>
    /// <exception cref="ToolchainConfigException">Thrown when <c>type</c> or <c>rootNamespace</c> is given an unsupported value.</exception>
    public CilTargetOptions Apply(CilTargetOptions baseOptions, IReadOnlyDictionary<string, string> config, bool tiptoe)
    {
        VariableNameFormat format = VariableFormatConfig.Resolve(config, tiptoe, "The .NET CIL emitter/target", baseOptions.Format, [TypeKey, RootNamespaceKey]);
        CilEmitOptions emitOptions = baseOptions.EmitOptions;

        foreach (KeyValuePair<string, string> entry in config)
        {
            if (string.Equals(entry.Key, TypeKey, StringComparison.OrdinalIgnoreCase))
            {
                CilOutputKind outputKind = entry.Value.ToLowerInvariant() switch
                {
                    "executable" or "exe" => CilOutputKind.Executable,
                    "library" or "lib" => CilOutputKind.Library,
                    _ => throw new ToolchainConfigException($"Invalid value '{entry.Value}' for --config {TypeKey}. Expected 'executable', 'exe', 'library' or 'lib'.")
                };

                if (emitOptions.OutputKind == CilOutputKind.IlSourceOnly)
                {
                    PanelHelper.ReportUserWarning(tiptoe, $"--config {TypeKey} has no effect with --emit, which only writes IL text.");
                }
                else
                {
                    emitOptions = emitOptions with
                    {
                        OutputKind = outputKind
                    };
                }
            }
            else if (string.Equals(entry.Key, RootNamespaceKey, StringComparison.OrdinalIgnoreCase))
            {
                if (entry.Value.Length > 0 && !CilNaming.IsValidNamespace(entry.Value))
                {
                    throw new ToolchainConfigException($"Invalid value '{entry.Value}' for --config {RootNamespaceKey}. Expected a .NET namespace such as 'Mikado.Titipu'.");
                }

                emitOptions = emitOptions with
                {
                    RootNamespace = entry.Value 
                };
            }
        }

        return baseOptions with
        {
            EmitOptions = emitOptions,
            Format = format
        };
    }

    /// <inheritdoc/>
    public int Emit(string filename, CilTargetOptions options, bool tiptoe)
    {
        VariableFormatConfig.WarnIfIgnoredForUtopIrInput(filename, options.Format, tiptoe);

        ITemporaryVariableNameFormatter formatter = VariableFormatConfig.CreateFormatter(options.Format);
        UtopIrCompilation? compilation = ToolchainOperations.GetUtopIrCompilation(filename, tiptoe, formatter, options.ExternalFunctions);
        if (compilation is null)
        {
            return 1;
        }

        CilEmitOptions emitOptions = options.EmitOptions with
        {
            FunctionClasses = compilation.FunctionClasses
        };

        CilEmitResult emitResult = new CilEmitter().Emit(compilation.Program, emitOptions);
        switch (emitOptions.OutputKind)
        {
            case CilOutputKind.IlSourceOnly:
                Console.WriteLine(emitResult.IlSource);
                break;
            case CilOutputKind.Executable:
            case CilOutputKind.Library:
                if (emitResult.HasExternalCalls)
                {
                    string outputDirectory = Path.GetDirectoryName(emitOptions.OutputPath) ?? string.Empty;
                    foreach (string dependencyPath in ExternalFunctionCilProjection.GetDeploymentAssemblyPaths(options.ExternalLibraryAssemblyPaths))
                    {
                        string deploymentPath = Path.Combine(outputDirectory, Path.GetFileName(dependencyPath));
                        File.Copy(dependencyPath, deploymentPath, overwrite: true);
                    }
                }

                if (!tiptoe)
                {
                    string message = emitOptions.OutputKind == CilOutputKind.Executable
                        ? $"Run it with [lightgreen_1]dotnet {emitOptions.OutputPath}[/]"
                        : $"Reference [lightgreen_1]{emitOptions.OutputPath}[/] from your .NET project.";

                    PanelHelper.WriteSuccess("Poured!", message);
                }

                break;
        }

        return 0;
    }

    /// <summary>
    /// Builds the base <see cref="CilTargetOptions"/> for <c>--emit dotnet-cil</c>, before any <c>--config</c> values are applied.
    /// </summary>
    /// <param name="filename">The filename of the file to compile.</param>
    /// <param name="externalFunctions">The catalogue of external functions available to <c>SUMMON</c>, or <c>null</c> to use only the Standard Library.</param>
    /// <param name="externalLibraryAssemblyPaths">The resolved paths of admitted external library assemblies, or <c>null</c> for none.</param>
    /// <returns>The base options.</returns>
    public static CilTargetOptions BuildEmitOptions(string filename, BindingCatalogue? externalFunctions = null, IReadOnlyList<string>? externalLibraryAssemblyPaths = null)
    {
        string assemblyName = Path.GetFileNameWithoutExtension(filename);
        return new CilTargetOptions(
            new CilEmitOptions(
                assemblyName,
                string.Empty,
                CilOutputKind.IlSourceOnly,
                ExternalFunctionCilProjection.ProjectExternalFunctions(externalFunctions ?? BindingCatalogue.Default),
                ExternalFunctionCilProjection.HostInjectedServices),
            ExternalFunctions: externalFunctions,
            ExternalLibraryAssemblyPaths: externalLibraryAssemblyPaths);
    }

    /// <summary>
    /// Builds the base <see cref="CilTargetOptions"/> for <c>--target dotnet</c>, before any <c>--config</c> values are applied.
    /// </summary>
    /// <param name="filename">The filename of the file to compile.</param>
    /// <param name="output">The requested output path, or <c>null</c> for the default.</param>
    /// <param name="externalFunctions">The catalogue of external functions available to <c>SUMMON</c>, or <c>null</c> to use only the Standard Library.</param>
    /// <param name="externalLibraryAssemblyPaths">The resolved paths of admitted external library assemblies, or <c>null</c> for none.</param>
    /// <returns>The base options.</returns>
    public static CilTargetOptions BuildTargetOptions(string filename, string? output, BindingCatalogue? externalFunctions = null, IReadOnlyList<string>? externalLibraryAssemblyPaths = null)
    {
        string outputPath = output ?? Path.ChangeExtension(filename, ".dll");
        string assemblyName = Path.GetFileNameWithoutExtension(outputPath);
        return new CilTargetOptions(
            new CilEmitOptions(
                assemblyName,
                outputPath,
                CilOutputKind.Executable,
                ExternalFunctionCilProjection.ProjectExternalFunctions(externalFunctions ?? BindingCatalogue.Default),
                ExternalFunctionCilProjection.HostInjectedServices),
            ExternalFunctions: externalFunctions,
            ExternalLibraryAssemblyPaths: externalLibraryAssemblyPaths);
    }
}
