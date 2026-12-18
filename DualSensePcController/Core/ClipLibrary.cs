using System.IO;

namespace DualSensePcController.Core;

public static class ClipLibrary
{
    public static string? Find()
    {
        var roots = new List<string>();
        if (!string.IsNullOrEmpty(AppContext.BaseDirectory))
            roots.Add(AppContext.BaseDirectory);
        var settingsDir = Path.GetDirectoryName(SettingsStore.Path);
        if (!string.IsNullOrEmpty(settingsDir))
            roots.Add(settingsDir);
        var music = Environment.GetFolderPath(Environment.SpecialFolder.MyMusic);
        if (!string.IsNullOrEmpty(music))
            roots.Add(music);
        var downloads = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads");
        roots.Add(downloads);
        return Find(roots, depth: 3);
    }

    public static string? Find(IEnumerable<string> roots, int depth)
    {
        foreach (var root in roots.Where(root => !string.IsNullOrWhiteSpace(root)).Distinct(StringComparer.OrdinalIgnoreCase))
        {
            var found = Walk(root, depth);
            if (found is not null)
                return found;
        }

        return null;
    }

    public static bool IsTestClip(string path)
    {
        var name = Path.GetFileNameWithoutExtension(path);
        return name.Contains("Extreme Ways", StringComparison.OrdinalIgnoreCase)
            || name.Contains("ExtremeWays", StringComparison.OrdinalIgnoreCase);
    }

    static string? Walk(string directory, int depth)
    {
        if (depth < 0 || !Directory.Exists(directory))
            return null;

        string[] files;
        try
        {
            files = Directory.GetFiles(directory);
        }
        catch (IOException)
        {
            return null;
        }
        catch (UnauthorizedAccessException)
        {
            return null;
        }

        foreach (var file in files)
        {
            var extension = Path.GetExtension(file);
            if (extension is not (".mp3" or ".wav" or ".m4a" or ".aac" or ".wma" or ".flac"))
                continue;
            if (IsTestClip(file))
                return file;
        }

        if (depth == 0)
            return null;

        string[] children;
        try
        {
            children = Directory.GetDirectories(directory);
        }
        catch (IOException)
        {
            return null;
        }
        catch (UnauthorizedAccessException)
        {
            return null;
        }

        foreach (var child in children)
        {
            var found = Walk(child, depth - 1);
            if (found is not null)
                return found;
        }

        return null;
    }
}
