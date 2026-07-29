using System;
using System.Collections.Generic;
using System.IO;
using Autodesk.Revit.ApplicationServices;
using Autodesk.Revit.DB;

namespace CableTrayColoring.Core
{
    /// <summary>
    /// Bind shared parameter (IfcSingleMaterialOverride, CT_Service) sebagai
    /// parameter INSTANCE. Instance itu wajib: kalau ke type, mewarnai satu run
    /// akan mengubah semua tray bertipe sama di seluruh proyek.
    /// </summary>
    public static class SharedParameterService
    {
        public enum BindResult
        {
            AlreadyBound,
            Bound,
            BoundAsTypeParameter,
            Failed
        }

        public static bool IsBoundToInstance(Document doc, string parameterName)
        {
            Binding binding = FindBinding(doc, parameterName);
            return binding is InstanceBinding;
        }

        public static bool IsBoundAtAll(Document doc, string parameterName)
        {
            return FindBinding(doc, parameterName) != null;
        }

        private static Binding FindBinding(Document doc, string parameterName)
        {
            if (doc == null || string.IsNullOrWhiteSpace(parameterName)) return null;

            BindingMap map = doc.ParameterBindings;
            DefinitionBindingMapIterator it = map.ForwardIterator();
            while (it.MoveNext())
            {
                Definition def = it.Key;
                if (def != null && string.Equals(def.Name, parameterName, StringComparison.OrdinalIgnoreCase))
                    return it.Current as Binding;
            }
            return null;
        }

        /// <summary>Kategori yang sudah tercakup binding parameter tersebut.</summary>
        public static List<BuiltInCategory> MissingCategories(
            Document doc, string parameterName, IEnumerable<BuiltInCategory> wanted)
        {
            List<BuiltInCategory> missing = new List<BuiltInCategory>();
            Binding binding = FindBinding(doc, parameterName);
            ElementBinding eb = binding as ElementBinding;

            foreach (BuiltInCategory bic in wanted)
            {
                if (eb == null) { missing.Add(bic); continue; }

                bool found = false;
                foreach (Category c in eb.Categories)
                {
                    if (c != null && c.Id.Value == (long)bic) { found = true; break; }
                }
                if (!found) missing.Add(bic);
            }
            return missing;
        }

        /// <summary>
        /// Pastikan parameter ada dan ter-bind instance ke semua kategori target.
        /// Butuh transaction terbuka. Shared parameter file aplikasi akan diganti
        /// sementara kalau perlu, lalu dikembalikan.
        /// </summary>
        public static BindResult EnsureInstanceBinding(
            Document doc,
            Application app,
            string parameterName,
            string groupName,
            IEnumerable<BuiltInCategory> categories,
            string sharedParameterFilePath,
            out string message)
        {
            message = string.Empty;
            if (doc == null || app == null) { message = "Document/Application null."; return BindResult.Failed; }
            if (string.IsNullOrWhiteSpace(parameterName)) { message = "Nama parameter kosong."; return BindResult.Failed; }

            CategorySet categorySet = app.Create.NewCategorySet();
            foreach (BuiltInCategory bic in categories)
            {
                Category c = GetCategory(doc, bic);
                if (c != null && c.AllowsBoundParameters) categorySet.Insert(c);
            }

            if (categorySet.IsEmpty)
            {
                message = "Tidak ada kategori valid untuk di-bind.";
                return BindResult.Failed;
            }

            Binding existing = FindBinding(doc, parameterName);
            if (existing is TypeBinding)
            {
                message = "'" + parameterName + "' sudah ter-bind sebagai TYPE parameter. " +
                          "Hapus binding-nya dulu (Manage > Shared Parameters / Project Parameters), " +
                          "lalu jalankan ulang - kalau tidak, satu perubahan akan mengenai semua elemen bertipe sama.";
                return BindResult.BoundAsTypeParameter;
            }

            string originalSharedFile = null;
            try
            {
                ExternalDefinition definition = GetOrCreateDefinition(
                    app, parameterName, groupName, sharedParameterFilePath, out originalSharedFile, out message);

                if (definition == null)
                    return BindResult.Failed;

                if (existing is InstanceBinding)
                {
                    // Sudah ada: re-insert supaya kategori baru ikut tercakup.
                    InstanceBinding merged = app.Create.NewInstanceBinding(
                        MergeCategories(app, (ElementBinding)existing, categorySet));

                    bool reinserted = doc.ParameterBindings.ReInsert(definition, merged);
                    message = reinserted
                        ? "Binding '" + parameterName + "' diperbarui."
                        : "Binding '" + parameterName + "' sudah ada.";
                    return reinserted ? BindResult.Bound : BindResult.AlreadyBound;
                }

                InstanceBinding instanceBinding = app.Create.NewInstanceBinding(categorySet);
                if (doc.ParameterBindings.Insert(definition, instanceBinding))
                {
                    message = "Parameter '" + parameterName + "' ter-bind sebagai instance parameter.";
                    return BindResult.Bound;
                }

                message = "Revit menolak binding '" + parameterName + "'.";
                return BindResult.Failed;
            }
            catch (Exception ex)
            {
                message = "Gagal bind '" + parameterName + "': " + ex.Message;
                return BindResult.Failed;
            }
            finally
            {
                if (originalSharedFile != null)
                {
                    try { app.SharedParametersFilename = originalSharedFile; }
                    catch (Exception) { /* file lama mungkin sudah tidak ada */ }
                }
            }
        }

        private static CategorySet MergeCategories(Application app, ElementBinding existing, CategorySet extra)
        {
            CategorySet merged = app.Create.NewCategorySet();
            if (existing != null && existing.Categories != null)
                foreach (Category c in existing.Categories) merged.Insert(c);
            foreach (Category c in extra) merged.Insert(c);
            return merged;
        }

        private static Category GetCategory(Document doc, BuiltInCategory bic)
        {
            try
            {
                return Category.GetCategory(doc, bic);
            }
            catch (Exception)
            {
                return null;
            }
        }

        private static ExternalDefinition GetOrCreateDefinition(
            Application app,
            string parameterName,
            string groupName,
            string configuredFilePath,
            out string originalSharedFile,
            out string message)
        {
            originalSharedFile = null;
            message = string.Empty;

            string path = string.IsNullOrWhiteSpace(configuredFilePath)
                ? DefaultSharedParameterFile()
                : configuredFilePath.Trim();

            string currentFile = null;
            try { currentFile = app.SharedParametersFilename; } catch (Exception) { }

            if (!string.Equals(currentFile ?? string.Empty, path, StringComparison.OrdinalIgnoreCase))
            {
                if (!File.Exists(path))
                {
                    string dir = Path.GetDirectoryName(path);
                    if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
                    WriteEmptySharedParameterFile(path);
                }

                originalSharedFile = currentFile;
                app.SharedParametersFilename = path;
            }

            DefinitionFile file = app.OpenSharedParameterFile();
            if (file == null)
            {
                message = "Tidak bisa membuka shared parameter file: " + path;
                return null;
            }

            string group = string.IsNullOrWhiteSpace(groupName) ? "CT_Coloring" : groupName.Trim();
            DefinitionGroup definitionGroup = file.Groups.get_Item(group) ?? file.Groups.Create(group);

            ExternalDefinition definition = definitionGroup.Definitions.get_Item(parameterName) as ExternalDefinition;
            if (definition == null)
            {
                ExternalDefinitionCreationOptions options =
                    new ExternalDefinitionCreationOptions(parameterName, SpecTypeId.String.Text);
                options.Visible = true;
                options.UserModifiable = true;
                definition = definitionGroup.Definitions.Create(options) as ExternalDefinition;
            }

            if (definition == null)
                message = "Gagal membuat definisi shared parameter '" + parameterName + "'.";

            return definition;
        }

        /// <summary>
        /// Shared parameter file kosong tapi valid. Revit menolak file tanpa header
        /// META/GROUP/PARAM, jadi tidak bisa sekadar File.Create.
        /// </summary>
        private static void WriteEmptySharedParameterFile(string path)
        {
            const char t = '\t';
            string[] lines =
            {
                "# This is a Revit shared parameter file.",
                "# Do not edit manually.",
                "*META" + t + "VERSION" + t + "MINVERSION",
                "META" + t + "2" + t + "1",
                "*GROUP" + t + "ID" + t + "NAME",
                "*PARAM" + t + "GUID" + t + "NAME" + t + "DATATYPE" + t + "DATACATEGORY" + t +
                    "GROUP" + t + "VISIBLE" + t + "DESCRIPTION" + t + "USERMODIFIABLE" + t + "HIDEWHENNOVALUE"
            };
            File.WriteAllLines(path, lines);
        }

        public static string DefaultSharedParameterFile()
        {
            return Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                "CableTrayColoring",
                "CT_SharedParameters.txt");
        }
    }
}
