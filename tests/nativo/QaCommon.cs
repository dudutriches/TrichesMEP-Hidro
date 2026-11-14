using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Web.Script.Serialization;
using Autodesk.Revit.UI;

internal static class QaCommon
{
    // Raiz fixa de execucao: vem de local.json pela classe Local, que compilar.ps1 gera a cada compilacao.
    internal const string Root = Local.Execucao;
    internal static readonly string Addins = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), @"Autodesk\Revit\Addins\2023");
    internal static readonly JavaScriptSerializer Json = new JavaScriptSerializer { MaxJsonLength = int.MaxValue, RecursionLimit = 100 };

    internal static void Guard(UIApplication app, string root)
    {
        if (app == null || app.Application.VersionNumber != "2023") throw new InvalidOperationException("Revit 2023 required.");
        if (!String.Equals(Path.GetFullPath(root).TrimEnd('\\'), Root, StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("This harness accepts only its fixed QA root.");
        if (!Directory.Exists(Root) || (new DirectoryInfo(Root).Attributes & FileAttributes.ReparsePoint) != 0)
            throw new InvalidOperationException("QA root must exist and must not be a reparse point.");
    }

    internal static Dictionary<string, object> Object(object value) { return (Dictionary<string, object>)value; }
    internal static object[] Array(object value) { return (object[])value; }
    internal static string Text(object value) { return Convert.ToString(value, System.Globalization.CultureInfo.InvariantCulture); }
    internal static string Hex(byte[] bytes) { return BitConverter.ToString(bytes).Replace("-", "").ToLowerInvariant(); }
    internal static void Require(bool value, string message) { if (!value) throw new InvalidOperationException(message); }

    internal static Assembly InstalledPlugin(out string versionFolder)
    {
        string loaderPath = Path.Combine(Addins, @"TrichesMEP.Hidro\loader\TrichesMEP.Hidro.Loader.dll");
        Assembly loader = AppDomain.CurrentDomain.GetAssemblies().SingleOrDefault(a => a.GetName().Name == "TrichesMEP.Hidro.Loader");
        Require(loader != null && String.Equals(loader.Location, loaderPath, StringComparison.OrdinalIgnoreCase), "Load the exact installed Hidro add-in first.");
        Type dispatcher = loader.GetType("TrichesMEP.Hidro.Loader.Encaminhador", true);
        object version = dispatcher.GetProperty("Versao").GetValue(null, null);
        Assembly plugin = (Assembly)version.GetType().GetMethod("Carregar").Invoke(version, null);
        versionFolder = (string)version.GetType().GetProperty("PastaCarregada").GetValue(version, null);
        string allowed = Path.Combine(Addins, @"TrichesMEP.Hidro\versoes") + "\\";
        Require(Path.GetFullPath(versionFolder).StartsWith(allowed, StringComparison.OrdinalIgnoreCase), "Plugin is outside installed Hidro versions.");
        string pluginPath = Path.Combine(versionFolder, "TrichesMEP.Hidro.dll");
        string fileIdentity = AssemblyName.GetAssemblyName(pluginPath).FullName;
        Require(String.Equals(plugin.FullName, fileIdentity, StringComparison.Ordinal), "Installed plugin assembly identity differs from loaded plugin.");
        Assembly metadata = AppDomain.CurrentDomain.ReflectionOnlyGetAssemblies()
            .SingleOrDefault(a => String.Equals(a.FullName, fileIdentity, StringComparison.Ordinal));
        if (metadata == null) metadata = Assembly.ReflectionOnlyLoad(File.ReadAllBytes(pluginPath));
        Require(plugin.ManifestModule.ModuleVersionId == metadata.ManifestModule.ModuleVersionId,
            "Installed plugin and loaded plugin differ.");
        return plugin;
    }
}
