using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using Ferrite.Mods;
using Oxide.Core;
using Oxide.Plugins;

namespace Oxide.Game.Rust
{
    /// <summary>
    /// Prepares plugin sources and references before they are compiled for the Ferrite server
    /// </summary>
    internal static class RustPreCompiler
    {
        private static readonly Regex UnityUsing = new Regex(@"^([ \t]*using[ \t]+UnityEngine[ \t]*;)", RegexOptions.Multiline);
        private static readonly Regex FerriteUsing = new Regex(@"^[ \t]*using[ \t]+Ferrite[ \t]*;", RegexOptions.Multiline);
        private const int MaxRemovedLines = 64;
        private static readonly List<string> FixerReferences = new List<string>();
        private static bool MissingReferenceLogged;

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
                    if (directory == bin && !CSharpPluginLoader.ExcludedReferences.Contains(name))
                    {
                        FixerReferences.Add(file);
                    }
                }
            }

            foreach (string file in Directory.EnumerateFiles(Interface.Oxide.ExtensionDirectory, "*.dll"))
            {
                if (GetManagedAssemblyName(file) != null)
                {
                    FixerReferences.Add(file);
                }
            }

            CSharpPluginLoader.PluginReferences.Add("JetBrains.Annotations");
            CSharpPluginLoader.IgnoreAccessChecks = true;
            CSharpPluginLoader.IgnoredReferencePrefixes.Add("UnityEngine");

            CSharpPluginLoader.SourceFixer = FixSource;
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

        private static string FixSource(string fileName, string text, IReadOnlyCollection<string> symbols)
        {
            if (UnityUsing.IsMatch(text) && !FerriteUsing.IsMatch(text))
            {
                text = UnityUsing.Replace(text, "$1 using Ferrite;", 1);
                Interface.Oxide.LogWarning($"Plugin {fileName} only compiles because Oxide added 'using Ferrite;'. Add it to the plugin to make it natively compatible with Ferrite (wrap it in '#if FERRITE' to keep Unity support)");
            }

            SourceFixOptions options = new SourceFixOptions { ReferencesOnly = true, Defines = symbols.ToList() };
            foreach (string file in FixerReferences)
            {
                options.References.Add(file);
            }

            SourceFixResult result;
            try
            {
                result = ModFix.FixSource(fileName, text, options);
            }
            catch (FileNotFoundException ex)
            {
                if (!MissingReferenceLogged)
                {
                    MissingReferenceLogged = true;
                    Interface.Oxide.LogWarning($"Plugins are compiled without the Ferrite source fixer because {ex.FileName} no longer exists");
                }

                return text;
            }

            SourceFinding? failure = result.Left.FirstOrDefault(finding => finding.Rule == "ModFix");
            if (failure != null)
            {
                Interface.Oxide.LogWarning($"Ferrite source fixer, plugin {fileName}: {failure.Message}");
            }

            string mapped = MapLines(text, result.Text);
            if (result.Changed && ReferenceEquals(mapped, text))
            {
                Interface.Oxide.LogWarning($"Plugin {fileName} was not fixed by the Ferrite source fixer because the fix would move its line numbers");
            }
            else if (result.Changed)
            {
                string rules = string.Join(", ", result.Fixed.Select(rule => $"{rule.Key} x{rule.Value}"));
                Interface.Oxide.LogWarning($"Plugin {fileName} only compiles because of the Ferrite compatibility fixer ({rules}). Update it to make it natively compatible with Ferrite");
            }

            return mapped;
        }

        private static string MapLines(string original, string fixedText)
        {
            string[] a = original.Split('\n');
            string[] b = fixedText.Split('\n');
            if (a.Length == b.Length)
            {
                return fixedText;
            }

            List<string> output = new List<string>();
            int i = 0, j = 0;
            while (j < b.Length)
            {
                if (i < a.Length && a[i] == b[j])
                {
                    output.Add(b[j++]);
                    i++;
                    continue;
                }

                int delete = 1;
                while (delete < MaxRemovedLines && i + delete < a.Length && a[i + delete] != b[j])
                {
                    delete++;
                }

                if (i + delete < a.Length && a[i + delete] == b[j])
                {
                    for (int k = 0; k < delete; k++)
                    {
                        output.Add(string.Empty);
                    }

                    i += delete;
                }
                else
                {
                    output.Add(b[j++]);
                    i++;
                }
            }

            while (output.Count < a.Length)
            {
                output.Add(string.Empty);
            }

            return output.Count == a.Length ? string.Join("\n", output) : original;
        }
    }
}
