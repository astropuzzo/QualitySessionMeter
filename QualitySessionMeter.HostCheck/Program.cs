using System;
using System.Collections.Generic;
using System.ComponentModel.Composition.Hosting;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Windows;

internal static class Program {
    [STAThread]
    private static int Main() {
        string folder = AppDomain.CurrentDomain.BaseDirectory;
        var plugin = Assembly.LoadFrom(Path.Combine(folder, "QualitySessionMeter.dll"));
        string host = typeof(NINA.Plugin.PluginBase).Assembly.GetName().Version.ToString();
        var problems = new List<string>();
        int methods = 0;

        // Compiling a method resolves every N.I.N.A. type and member it uses, so a changed or missing one shows up here.
        const BindingFlags all = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly;
        Type[] types;
        try { types = plugin.GetTypes(); }
        catch (ReflectionTypeLoadException ex) {
            types = ex.Types.Where(t => t != null).ToArray();
            problems.AddRange(ex.LoaderExceptions.Select(e => "type: " + e.Message).Distinct());
        }
        foreach (var type in types.Where(t => !t.ContainsGenericParameters)) {
            foreach (var method in type.GetMethods(all).Cast<MethodBase>().Concat(type.GetConstructors(all))) {
                if (method.IsAbstract || method.ContainsGenericParameters || method.GetMethodBody() == null) continue;
                try { RuntimeHelpers.PrepareMethod(method.MethodHandle); methods++; }
                catch (Exception ex) { problems.Add($"{type.Name}.{method.Name}: {ex.GetBaseException().Message} {ex.GetBaseException().StackTrace?.Split((char)10).FirstOrDefault()}"); }
            }
        }

        var exports = new AssemblyCatalog(plugin).Parts.SelectMany(p => p.ExportDefinitions).Select(e => e.ContractName.Split('.').Last()).OrderBy(n => n).ToArray();
        foreach (string expected in new[] { "IPluginManifest", "IDockableVM", "ResourceDictionary", "ISequenceCondition" })
            if (!exports.Contains(expected)) problems.Add("not exported: " + expected);

        // N.I.N.A.'s own drag and drop behaviour expects a main window.
        var application = Application.Current ?? new Application();
        application.MainWindow = new Window { Content = new System.Windows.Controls.Grid() };
        foreach (var type in types.Where(t => typeof(ResourceDictionary).IsAssignableFrom(t) && !t.IsAbstract)) {
            try {
                var resources = (ResourceDictionary)Activator.CreateInstance(type);
                // The sequencer template wraps a N.I.N.A. control that needs the running application around it.
                if (type.Name == "SequencerResources") continue;
                foreach (var key in resources.Keys.Cast<object>().ToArray())
                    if (resources[key] is DataTemplate template) _ = template.LoadContent();
            } catch (Exception ex) { problems.Add($"{type.Name}: {ex.GetBaseException().Message} {ex.GetBaseException().StackTrace?.Split((char)10).FirstOrDefault()}"); }
        }

        Console.WriteLine($"N.I.N.A. {host} on {System.Runtime.InteropServices.RuntimeInformation.FrameworkDescription}: {methods} methods compiled, exports {string.Join(", ", exports)}.");
        foreach (string problem in problems.Distinct()) Console.WriteLine("PROBLEM " + problem);
        Console.WriteLine(problems.Count == 0 ? "COMPATIBLE" : $"NOT COMPATIBLE: {problems.Count} problems");
        Environment.Exit(problems.Count == 0 ? 0 : 1);
        return 0;
    }
}
