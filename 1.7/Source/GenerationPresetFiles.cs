using System;
using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;
using System.Xml;
using Verse;

namespace Worldbuilder;

internal static class GenerationPresetFiles
{
    internal const string FolderName = "Presets";
    private const string Extension = ".worldgen.xml";
    private const string RootElement = "generationPreset";
    private static string Folder => Path.GetFullPath(Path.Combine(GenFilePaths.SaveDataFolderPath, "Worldbuilder", FolderName));

    internal static bool IsProtectedFromPlanetWrites(string path)
    {
        if (string.IsNullOrEmpty(path))
            return false;
        string fullPath = Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
        if (OperatingSystem.IsWindows())
            fullPath = fullPath.TrimEnd(' ', '.');
        if (!string.Equals(fullPath, Folder, StringComparison.OrdinalIgnoreCase))
            return false;

        // An older planet may already own this directory.
        if (!File.Exists(Path.Combine(fullPath, WorldPreset.PresetFileName)))
            return true;
        return Directory.GetFiles(fullPath, "*" + Extension).Length != 0;
    }

    internal static bool IsValidName(string name)
    {
        return !string.IsNullOrWhiteSpace(name) && name == name.Trim() && !name.EndsWith('.') &&
            GenText.IsValidFilename(name) &&
            !Regex.IsMatch(name, @"^(CON|PRN|AUX|NUL|(COM|LPT)[1-9¹²³]) *(\.|$)",
                RegexOptions.CultureInvariant | RegexOptions.IgnoreCase);
    }

    internal static bool TryList(out List<string> names, out string error)
    {
        names = new List<string>();
        if (!CheckFolder(out error))
            return false;
        try
        {
            foreach (string path in Directory.EnumerateFiles(Folder, "*" + Extension))
            {
                string name = Path.GetFileName(path)[..^Extension.Length];
                if (IsValidName(name))
                    names.Add(name);
            }
            names.Sort(StringComparer.OrdinalIgnoreCase);
            return true;
        }
        catch (DirectoryNotFoundException)
        {
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            names.Clear();
            error = FileError(ex);
            return false;
        }
    }

    internal static bool TrySave(string name, GenerationPreset preset, out string error)
    {
        if (!CheckName(name, out error) || !TryList(out var names, out error))
            return false;
        if (names.Exists(existing => string.Equals(existing, name, StringComparison.OrdinalIgnoreCase)))
        {
            error = "WB_GenerationPresetDuplicate".Translate(name);
            return false;
        }
        if (Scribe.mode != LoadSaveMode.Inactive)
        {
            error = "WB_GenerationPresetBusy".Translate();
            return false;
        }

        string target = Path.Combine(Folder, name + Extension);
        string pending = Path.Combine(Folder, Guid.NewGuid().ToString("N") + ".tmp");
        try
        {
            Directory.CreateDirectory(Folder);
            try
            {
                SafeSaver.Save(pending, RootElement, preset.ExposeData);
                File.Move(pending, target);
            }
            finally
            {
                File.Delete(pending);
            }
            return true;
        }
        catch (IOException) when (File.Exists(target))
        {
            error = "WB_GenerationPresetDuplicate".Translate(name);
            return false;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or XmlException)
        {
            error = FileError(ex);
            return false;
        }
    }

    internal static bool TryLoad(string name, out GenerationPreset preset, out string error)
    {
        preset = null;
        if (!CheckName(name, out error) || !CheckFolder(out error))
            return false;
        if (Scribe.mode != LoadSaveMode.Inactive)
        {
            error = "WB_GenerationPresetBusy".Translate();
            return false;
        }

        try
        {
            Scribe.loader.InitLoading(Path.Combine(Folder, name + Extension));
            if (Scribe.loader.curXmlParent?.Name != RootElement)
            {
                error = "WB_GenerationPresetInvalidFile".Translate();
                return false;
            }
            var loaded = new GenerationPreset();
            loaded.ExposeData();
            Scribe.loader.FinalizeLoading();
            preset = loaded;
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or XmlException or FormatException or OverflowException or ArgumentException)
        {
            error = FileError(ex);
            return false;
        }
        finally
        {
            if (Scribe.mode != LoadSaveMode.Inactive)
                Scribe.loader.ForceStop();
        }
    }

    internal static bool TryDelete(string name, out string error)
    {
        if (!CheckName(name, out error) || !CheckFolder(out error))
            return false;
        try
        {
            File.Delete(Path.Combine(Folder, name + Extension));
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            error = FileError(ex);
            return false;
        }
    }

    private static bool CheckName(string name, out string error)
    {
        error = IsValidName(name) ? null : "WB_GenerationPresetInvalidName".Translate().ToString();
        return error == null;
    }

    private static bool CheckFolder(out string error)
    {
        error = File.Exists(Path.Combine(Folder, WorldPreset.PresetFileName))
            ? "WB_GenerationPresetFolderConflict".Translate().ToString()
            : null;
        return error == null;
    }

    private static string FileError(Exception ex)
    {
        Log.Warning($"Worldbuilder: Could not access generation presets in {Folder}. {ex}");
        return "WB_GenerationPresetFileError".Translate(ex.Message);
    }
}
