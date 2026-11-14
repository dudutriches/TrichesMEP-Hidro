using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Web.Script.Serialization;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;

internal static class QaCommon
{
    // Raiz fixa de execucao: vem de local.json pela classe Local, que compilar.ps1 gera a cada compilacao.
    internal const string Root = Local.Execucao;
    internal const string Template = @"C:\ProgramData\Autodesk\RVT 2023\Templates\Default_M_PTB.rte";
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
    internal static string Sha(string path) { using (var s = File.OpenRead(path)) using (var h = SHA256.Create()) return Hex(h.ComputeHash(s)); }
    internal static string Hex(byte[] bytes) { return BitConverter.ToString(bytes).Replace("-", "").ToLowerInvariant(); }
    internal static void Require(bool value, string message) { if (!value) throw new InvalidOperationException(message); }

    internal static string DocumentKey(Document doc)
    {
        if (doc == null) return null;
        Require(doc.IsValidObject, "Cannot identify an invalid document wrapper.");
        string path = (doc.PathName ?? "").Replace('/', '\\').ToUpperInvariant();
        return Json.Serialize(new { path, isFamily = doc.IsFamilyDocument,
            identity = doc.IsFamilyDocument ? doc.Title : doc.ProjectInformation.UniqueId });
    }

    internal static object Describe(Document doc)
    {
        string[] ids = new FilteredElementCollector(doc)
            .WherePasses(new LogicalOrFilter(new ElementIsElementTypeFilter(false), new ElementIsElementTypeFilter(true)))
            .Select(e => e.Id.IntegerValue + ":" + e.UniqueId).OrderBy(s => s, StringComparer.Ordinal).ToArray();
        string digest;
        using (var h = SHA256.Create()) digest = Hex(h.ComputeHash(Encoding.UTF8.GetBytes(String.Join("\n", ids))));
        var version = Document.GetDocumentVersion(doc);
        return new { key = DocumentKey(doc), title = doc.Title, path = doc.PathName, isModified = doc.IsModified,
            isFamily = doc.IsFamilyDocument, isLinked = doc.IsLinked, isReadOnly = doc.IsReadOnly,
            projectId = doc.IsFamilyDocument ? null : doc.ProjectInformation.UniqueId,
            elementCount = ids.Length, elementIdentitySha256 = digest,
            documentVersion = version.VersionGUID.ToString("D") + ":" + version.NumberOfSaves };
    }

    internal static object Inventory(UIApplication app)
    {
        return new { utc = DateTime.UtcNow.ToString("o"), processId = Process.GetCurrentProcess().Id,
            revit = app.Application.VersionNumber, activePath = app.ActiveUIDocument == null ? null : app.ActiveUIDocument.Document.PathName,
            activeKey = DocumentKey(app.ActiveUIDocument == null ? null : app.ActiveUIDocument.Document),
            documents = app.Application.Documents.Cast<Document>().Select(Describe).ToArray(),
            hidroAssemblies = AppDomain.CurrentDomain.GetAssemblies().Where(a => a.GetName().Name.StartsWith("TrichesMEP.Hidro", StringComparison.Ordinal))
                .Select(a => new { fullName = a.FullName, location = a.Location, mvid = a.ManifestModule.ModuleVersionId.ToString("D") }).ToArray(),
            project_saved = false };
    }

    internal sealed class ProtectedDocuments
    {
        private readonly UIApplication app;
        private readonly string activeKey;
        private readonly Dictionary<string, string> snapshots;
        internal ProtectedDocuments(UIApplication application)
        {
            app = application;
            activeKey = DocumentKey(app.ActiveUIDocument == null ? null : app.ActiveUIDocument.Document);
            Document[] documents = app.Application.Documents.Cast<Document>().ToArray();
            Require(documents.Select(DocumentKey).Distinct(StringComparer.Ordinal).Count() == documents.Length,
                "Original document keys are not unique: " + Json.Serialize(documents.Select(DocumentKey).ToArray()));
            snapshots = documents.ToDictionary(DocumentKey, d => Json.Serialize(Describe(d)), StringComparer.Ordinal);
        }
        internal object Before()
        {
            return new { activeKey, documents = snapshots.OrderBy(p => p.Key, StringComparer.Ordinal)
                .Select(p => Json.DeserializeObject(p.Value)).ToArray() };
        }
        internal object Verify()
        {
            string actualActiveKey = DocumentKey(app.ActiveUIDocument == null ? null : app.ActiveUIDocument.Document);
            Require(String.Equals(actualActiveKey, activeKey, StringComparison.Ordinal),
                "Original active document changed: " + Json.Serialize(new { expectedKey = activeKey, actualKey = actualActiveKey }));
            Document[] after = app.Application.Documents.Cast<Document>().ToArray();
            string[] actualKeys = after.Select(DocumentKey).OrderBy(s => s, StringComparer.Ordinal).ToArray();
            string[] expectedKeys = snapshots.Keys.OrderBy(s => s, StringComparer.Ordinal).ToArray();
            Require(actualKeys.SequenceEqual(expectedKeys, StringComparer.Ordinal),
                "Original document set changed: " + Json.Serialize(new { expectedKeys, actualKeys }));
            foreach (Document current in after)
            {
                string key = DocumentKey(current), actual = Json.Serialize(Describe(current));
                Require(actual == snapshots[key], "Protected document changed: " + Json.Serialize(new {
                    expectedKey = key, actualKey = DocumentKey(current), expected = Json.DeserializeObject(snapshots[key]), actual = Json.DeserializeObject(actual) }));
            }
            return new { preserved = true, originalCount = snapshots.Count, activePreserved = true,
                expectedActiveKey = activeKey, actualActiveKey, originalProjectSaved = false,
                documents = snapshots.OrderBy(p => p.Key, StringComparer.Ordinal).Select(p => Json.DeserializeObject(p.Value)).ToArray() };
        }
    }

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
