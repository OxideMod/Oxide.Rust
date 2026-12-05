using System;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using Oxide.Plugins;

namespace Oxide.Game.Rust
{
    /// <summary>
    /// Prepares plugin sources and references before they are compiled for the Ferrite server
    /// </summary>
    internal static class RustPreCompiler
    {
        internal static void Configure()
        {
            string bin = Path.GetDirectoryName(typeof(BasePlayer).Assembly.Location)!;
            string runtime = Path.GetDirectoryName(typeof(object).Assembly.Location)!;
            string otherSteamworks = RuntimeInformation.IsOSPlatform(OSPlatform.Windows) ? "Facepunch.Steamworks.Posix" : "Facepunch.Steamworks.Win64";
            CSharpPluginLoader.ExcludedReferences.UnionWith(new[]
            {
                "Mono.Cecil", "Mono.Cecil.Mdb", "Mono.Cecil.Pdb", "Mono.Cecil.Rocks", "Newtonsoft.Json", "ZString", "Microsoft.Bcl.AsyncInterfaces", otherSteamworks
            });
            CSharpPluginLoader.ReferenceDirectories.Add(bin);
            CSharpPluginLoader.ReferenceDirectories.Add(runtime);

            foreach (string directory in new[] { bin, runtime })
            {
                foreach (string file in Directory.EnumerateFiles(directory, "*.dll"))
                {
                    string? name = GetManagedAssemblyName(file);
                    if (name == null)
                    {
                        continue;
                    }

                    CSharpPluginLoader.PluginReferences.Add(name);
                }
            }

            CSharpPluginLoader.PluginReferences.Add("JetBrains.Annotations");
            CSharpPluginLoader.IgnoreAccessChecks = true;
            CSharpPluginLoader.IgnoredReferencePrefixes.Add("UnityEngine");
        }

        private static string? GetManagedAssemblyName(string file)
        {
            try
            {
                return AssemblyName.GetAssemblyName(file).Name;
            }
            catch (Exception ex) when (ex is BadImageFormatException || ex is IOException)
            {
                return null;
            }
        }
    }
}
