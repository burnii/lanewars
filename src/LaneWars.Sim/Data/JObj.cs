using System.Text.Json;

namespace LaneWars.Sim;

/// <summary>Collects problems while the data files are read.</summary>
internal sealed class DataLoadContext
{
    public readonly List<DataProblem> Problems = new();

    public void Add(string file, string field, string message) => Problems.Add(new DataProblem(file, field, message));
}

/// <summary>
/// A JSON object being read with validation. Every accessor records a problem instead of throwing, and
/// <see cref="Done"/> reports fields that nobody asked for, which catches typos in the data files.
/// </summary>
internal sealed class JObj
{
    private readonly DataLoadContext _ctx;
    private readonly JsonElement _el;
    private readonly HashSet<string> _read = new(StringComparer.Ordinal);

    public string File { get; }
    public string Path { get; }

    public JObj(DataLoadContext ctx, string file, string path, JsonElement el)
    {
        _ctx = ctx;
        File = file;
        Path = path;
        _el = el;
    }

    private string FieldPath(string name) => Path.Length == 0 ? name : Path + "." + name;

    public void Problem(string name, string message) => _ctx.Add(File, FieldPath(name), message);

    public void ProblemHere(string message) => _ctx.Add(File, Path.Length == 0 ? "(root)" : Path, message);

    public bool Has(string name) => _el.TryGetProperty(name, out _);

    private bool TryGet(string name, bool required, out JsonElement value)
    {
        _read.Add(name);
        if (_el.TryGetProperty(name, out value) && value.ValueKind != JsonValueKind.Null) return true;
        if (required) Problem(name, "is required");
        return false;
    }

    public int Int(string name, int min = int.MinValue, int max = int.MaxValue)
        => ReadInt(name, true, 0, min, max);

    public int IntOr(string name, int fallback, int min = int.MinValue, int max = int.MaxValue)
        => ReadInt(name, false, fallback, min, max);

    private int ReadInt(string name, bool required, int fallback, int min, int max)
    {
        if (!TryGet(name, required, out var v)) return required ? Math.Max(min, 0) : fallback;
        if (v.ValueKind != JsonValueKind.Number || !v.TryGetInt32(out int result))
        {
            Problem(name, "must be an integer (no decimals)");
            return required ? Math.Max(min, 0) : fallback;
        }
        if (result < min)
        {
            Problem(name, $"must be at least {min}, is {result}");
            return min;
        }
        if (result > max)
        {
            Problem(name, $"must be at most {max}, is {result}");
            return max;
        }
        return result;
    }

    /// <summary>A duration in milliseconds, converted to ticks. Must be a multiple of the tick length.</summary>
    public int Ticks(string name, int minTicks = 0)
        => MsToTicks(name, ReadInt(name, true, 0, 0, int.MaxValue), minTicks);

    public int TicksOr(string name, int fallbackMs, int minTicks = 0)
        => MsToTicks(name, ReadInt(name, false, fallbackMs, 0, int.MaxValue), minTicks);

    private int MsToTicks(string name, int ms, int minTicks)
    {
        if (ms % SimTime.MsPerTick != 0)
            Problem(name, $"must be a multiple of {SimTime.MsPerTick} ms (one simulation tick), is {ms}");
        int ticks = ms / SimTime.MsPerTick;
        if (ticks < minTicks)
        {
            Problem(name, $"must be at least {minTicks * SimTime.MsPerTick} ms, is {ms}");
            ticks = minTicks;
        }
        return ticks;
    }

    /// <summary>A speed in millimetres per second, converted to millimetres per tick.</summary>
    public int Speed(string name, int minPerSec = 0)
    {
        int perSec = ReadInt(name, true, 0, minPerSec, int.MaxValue);
        if (perSec % SimTime.TicksPerSecond != 0)
            Problem(name, $"must be a multiple of {SimTime.TicksPerSecond} mm/s so it is a whole number of mm per tick, is {perSec}");
        return perSec / SimTime.TicksPerSecond;
    }

    public string Str(string name)
    {
        if (!TryGet(name, true, out var v)) return "";
        if (v.ValueKind != JsonValueKind.String)
        {
            Problem(name, "must be a string");
            return "";
        }
        string s = v.GetString() ?? "";
        if (s.Length == 0) Problem(name, "must not be empty");
        return s;
    }

    public string? StrOrNull(string name)
    {
        if (!TryGet(name, false, out var v)) return null;
        if (v.ValueKind != JsonValueKind.String)
        {
            Problem(name, "must be a string");
            return null;
        }
        return v.GetString();
    }

    public string StrOr(string name, string fallback) => StrOrNull(name) ?? fallback;

    /// <summary>A snake_case identifier.</summary>
    public string Id(string name = "id")
    {
        string s = Str(name);
        if (s.Length > 0 && !IsSnakeCase(s)) Problem(name, $"'{s}' must be snake_case (a–z, 0–9, _)");
        return s;
    }

    public static bool IsSnakeCase(string s)
    {
        if (s.Length == 0 || s[0] < 'a' || s[0] > 'z') return false;
        foreach (char c in s)
        {
            bool ok = (c >= 'a' && c <= 'z') || (c >= '0' && c <= '9') || c == '_';
            if (!ok) return false;
        }
        return true;
    }

    public bool BoolOr(string name, bool fallback)
    {
        if (!TryGet(name, false, out var v)) return fallback;
        if (v.ValueKind == JsonValueKind.True) return true;
        if (v.ValueKind == JsonValueKind.False) return false;
        Problem(name, "must be true or false");
        return fallback;
    }

    public JObj? Obj(string name, bool required = false)
    {
        if (!TryGet(name, required, out var v)) return null;
        if (v.ValueKind != JsonValueKind.Object)
        {
            Problem(name, "must be an object");
            return null;
        }
        return new JObj(_ctx, File, FieldPath(name), v);
    }

    public List<JObj> Objs(string name, bool required = true)
    {
        var list = new List<JObj>();
        if (!TryGet(name, required, out var v)) return list;
        if (v.ValueKind != JsonValueKind.Array)
        {
            Problem(name, "must be an array");
            return list;
        }
        int i = 0;
        foreach (var item in v.EnumerateArray())
        {
            string label = i.ToString();
            if (item.ValueKind == JsonValueKind.Object && item.TryGetProperty("id", out var idEl) && idEl.ValueKind == JsonValueKind.String)
                label = idEl.GetString() ?? label;
            string path = $"{FieldPath(name)}[{label}]";
            if (item.ValueKind != JsonValueKind.Object) _ctx.Add(File, path, "must be an object");
            else list.Add(new JObj(_ctx, File, path, item));
            i++;
        }
        return list;
    }

    public List<string> Strs(string name, bool required = true)
    {
        var list = new List<string>();
        if (!TryGet(name, required, out var v)) return list;
        if (v.ValueKind != JsonValueKind.Array)
        {
            Problem(name, "must be an array of strings");
            return list;
        }
        int i = 0;
        foreach (var item in v.EnumerateArray())
        {
            if (item.ValueKind != JsonValueKind.String) _ctx.Add(File, $"{FieldPath(name)}[{i}]", "must be a string");
            else list.Add(item.GetString() ?? "");
            i++;
        }
        return list;
    }

    public List<int> Ints(string name, bool required = true, int min = int.MinValue)
    {
        var list = new List<int>();
        if (!TryGet(name, required, out var v)) return list;
        if (v.ValueKind != JsonValueKind.Array)
        {
            Problem(name, "must be an array of integers");
            return list;
        }
        int i = 0;
        foreach (var item in v.EnumerateArray())
        {
            if (item.ValueKind != JsonValueKind.Number || !item.TryGetInt32(out int n))
                _ctx.Add(File, $"{FieldPath(name)}[{i}]", "must be an integer");
            else if (n < min) _ctx.Add(File, $"{FieldPath(name)}[{i}]", $"must be at least {min}, is {n}");
            else list.Add(n);
            i++;
        }
        return list;
    }

    /// <summary>Names of all properties, in file order (for map-like objects).</summary>
    public List<string> Keys()
    {
        var keys = new List<string>();
        foreach (var p in _el.EnumerateObject()) keys.Add(p.Name);
        return keys;
    }

    /// <summary>Reports every property that was never read.</summary>
    public void Done()
    {
        foreach (var p in _el.EnumerateObject())
        {
            if (!_read.Contains(p.Name)) Problem(p.Name, "unknown field (typo?)");
        }
    }
}
