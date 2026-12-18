using System.IO;
using System.Text.Json;

namespace DualSensePcController.Core;

public sealed class SurfaceHit
{
    public static SurfaceHit None { get; } = new("", "", "", "", "", false, false);

    public SurfaceHit(string process, string className, string controlType, string controlName, string displayName, bool onTarget, bool self, bool editable = false)
    {
        Process = process ?? "";
        ClassName = className ?? "";
        ControlType = controlType ?? "";
        ControlName = controlName ?? "";
        DisplayName = displayName ?? "";
        OnTarget = onTarget;
        Self = self;
        Editable = editable;
    }

    public string Process { get; }
    public string ClassName { get; }
    public string ControlType { get; }
    public string ControlName { get; }
    public string DisplayName { get; }
    public bool OnTarget { get; }
    public bool Self { get; }
    public bool Editable { get; }

    public string SurfaceKey => Process.Length == 0
        ? ""
        : Process.ToLowerInvariant() + "|" + ClassName.ToLowerInvariant();

    public string Summary
    {
        get
        {
            if (SurfaceKey.Length == 0)
                return "";
            var control = OnTarget && ControlName.Length > 0 ? ControlName : OnTarget ? ControlType : "";
            if (control.Length > 22)
                control = control[..22];
            return control.Length == 0 ? Process : Process + "  ·  " + control;
        }
    }
}

public sealed record SurfaceBinding(
    string SurfaceKey,
    string ControlType,
    string ControlName,
    PadButton Button,
    ushort[] Keys,
    string Label);

public sealed class SurfaceMap
{
    readonly SurfaceBinding[] entries;

    public static SurfaceMap Empty { get; } = new(Array.Empty<SurfaceBinding>());

    public SurfaceMap(IReadOnlyList<SurfaceBinding> entries) =>
        this.entries = entries.ToArray();

    public IReadOnlyList<SurfaceBinding> Entries => entries;

    public SurfaceMap Set(SurfaceBinding binding)
    {
        var next = entries
            .Where(item => !(item.SurfaceKey == binding.SurfaceKey && item.Button == binding.Button))
            .ToList();
        next.Add(binding);
        return new SurfaceMap(next);
    }

    public SurfaceMap WithoutSurface(string surfaceKey) =>
        new(entries.Where(item => item.SurfaceKey != surfaceKey).ToArray());

    public KeyChord? ChordFor(SurfaceHit hit, PadButton button)
    {
        if (hit.SurfaceKey.Length == 0)
            return null;
        foreach (var item in entries)
        {
            if (item.Button != button || item.SurfaceKey != hit.SurfaceKey || item.Keys.Length == 0)
                continue;
            if (!ControlMatches(item, hit))
                continue;
            return new KeyChord(item.Keys.ToArray());
        }

        return null;
    }

    public IReadOnlyList<SurfaceBinding> Visible(SurfaceHit hit)
    {
        if (!hit.OnTarget || hit.SurfaceKey.Length == 0)
            return Array.Empty<SurfaceBinding>();
        return entries.Where(item => item.SurfaceKey == hit.SurfaceKey && ControlMatches(item, hit)).ToArray();
    }

    static bool ControlMatches(SurfaceBinding item, SurfaceHit hit)
    {
        if (item.ControlType.Length == 0)
            return true;
        if (!hit.OnTarget)
            return false;
        if (!item.ControlType.Equals(hit.ControlType, StringComparison.Ordinal))
            return false;
        if (item.ControlName.Length == 0)
            return true;
        return item.ControlName.Equals(hit.ControlName, StringComparison.OrdinalIgnoreCase);
    }
}

public static class SurfaceMemory
{
    static SurfaceHit current = SurfaceHit.None;
    static SurfaceHit lastTarget = SurfaceHit.None;
    static long lastTargetAt;

    public static SurfaceHit Current => Volatile.Read(ref current);

    public static void Note(SurfaceHit hit)
    {
        if (hit.Self || hit.SurfaceKey.Length == 0)
            return;
        Volatile.Write(ref current, hit);
        if (!hit.OnTarget)
            return;
        Volatile.Write(ref lastTarget, hit);
        Volatile.Write(ref lastTargetAt, Environment.TickCount64);
    }

    public static SurfaceHit ForBinding()
    {
        var recent = Volatile.Read(ref lastTarget);
        var at = Volatile.Read(ref lastTargetAt);
        if (recent.SurfaceKey.Length > 0 && Environment.TickCount64 - at < 8000)
            return recent;
        return Current;
    }
}

public static class SurfaceStore
{
    static readonly JsonSerializerOptions Json = new() { WriteIndented = true };

    public static string Path { get; } = System.IO.Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        "DualSensePcController",
        "surfaces.json");

    public static SurfaceMap Load()
    {
        try
        {
            if (!File.Exists(Path))
                return SurfaceMap.Empty;
            var rows = JsonSerializer.Deserialize<List<Row>>(File.ReadAllText(Path));
            if (rows is null)
                return SurfaceMap.Empty;
            var bindings = new List<SurfaceBinding>();
            foreach (var row in rows)
            {
                if (string.IsNullOrWhiteSpace(row.SurfaceKey) || !Enum.TryParse(row.Button, out PadButton button))
                    continue;
                if (button == PadButton.PS || !KeyChord.TryFromNumbers(row.Keys, out var chord))
                    continue;
                bindings.Add(new SurfaceBinding(
                    row.SurfaceKey,
                    row.ControlType ?? "",
                    row.ControlName ?? "",
                    button,
                    chord.Keys,
                    string.IsNullOrWhiteSpace(row.Label) ? chord.Format() : row.Label));
            }

            return new SurfaceMap(bindings);
        }
        catch
        {
            return SurfaceMap.Empty;
        }
    }

    public static void Save(SurfaceMap map)
    {
        var directory = System.IO.Path.GetDirectoryName(Path)!;
        Directory.CreateDirectory(directory);
        var rows = map.Entries.Select(item => new Row
        {
            SurfaceKey = item.SurfaceKey,
            ControlType = item.ControlType,
            ControlName = item.ControlName,
            Button = item.Button.ToString(),
            Keys = item.Keys.Select(key => (int)key).ToList(),
            Label = item.Label
        }).ToList();
        File.WriteAllText(Path, JsonSerializer.Serialize(rows, Json));
    }

    sealed class Row
    {
        public string SurfaceKey { get; set; } = "";
        public string? ControlType { get; set; }
        public string? ControlName { get; set; }
        public string Button { get; set; } = "";
        public List<int> Keys { get; set; } = new();
        public string Label { get; set; } = "";
    }
}
