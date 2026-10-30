using System;
using System.IO;
using System.Linq;
using AsmResolver.DotNet;

namespace BWHazel.TopsyTurvy.UtopIR.Emitters.Cil;

/// <summary>
/// Rewrites the core library reference of an emitted assembly so that .NET projects can reference it.
/// </summary>
/// <remarks>
/// <see cref="System.Reflection.Emit.PersistedAssemblyBuilder"/> names the assembly that defines
/// <c>object</c> as its core library. At runtime that is <c>System.Private.CoreLib</c>, an
/// implementation assembly that compilers do not reference, whereas they do resolve the reference
/// assembly <c>System.Runtime</c>. The runtime forwards <c>System.Runtime</c> to the real
/// implementation, so the retargeted assembly still runs unchanged.
/// </remarks>
internal static class CilReferenceAssemblyRetargeter
{
    private const string ImplementationCoreLibraryName = "System.Private.CoreLib";
    private const string ReferenceCoreLibraryName = "System.Runtime";
    private static readonly byte[] ReferenceCoreLibraryPublicKeyToken = [0xb0, 0x3f, 0x5f, 0x7f, 0x11, 0xd5, 0x0a, 0x3a];

    /// <summary>
    /// Returns a copy of the assembly in which the <c>System.Private.CoreLib</c> reference points at <c>System.Runtime</c>.
    /// </summary>
    /// <param name="assemblyBytes">The bytes of the emitted assembly.</param>
    /// <returns>The retargeted assembly bytes, or <paramref name="assemblyBytes"/> unchanged when it has no such reference.</returns>
    internal static byte[] Retarget(byte[] assemblyBytes)
    {
        ModuleDefinition module = ModuleDefinition.FromBytes(assemblyBytes);
        AssemblyReference? coreLibrary = module.AssemblyReferences
            .FirstOrDefault(reference => reference.Name == ImplementationCoreLibraryName);

        if (coreLibrary is null)
        {
            return assemblyBytes;
        }

        coreLibrary.Name = ReferenceCoreLibraryName;
        coreLibrary.Version = new(coreLibrary.Version.Major, 0, 0, 0);
        coreLibrary.HasPublicKey = false;
        coreLibrary.PublicKeyOrToken = ReferenceCoreLibraryPublicKeyToken;

        using MemoryStream stream = new();
        module.Write(stream);
        return stream.ToArray();
    }
}
