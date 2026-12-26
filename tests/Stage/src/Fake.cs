using System.Reflection;

namespace Stage;

/// <summary>Stands in for one of the game's interfaces: does what it was told for some names, and nothing for all others.</summary>
public class Fake : DispatchProxy
{
    public readonly Dictionary<string, Func<object?[], object?>> Does = new(); public static readonly SortedSet<string> Unknown = new(); string name = "";
    public static (T It, Fake Fake) Of<T>() where T : class { var it = Create<T, Fake>(); var f = (Fake)(object)it; f.name = typeof(T).Name; return (it, f); }
    public static T Any<T>() where T : class => Of<T>().It;
    protected override object? Invoke(MethodInfo? m, object?[]? a)
    {
        a ??= []; if (Does.TryGetValue(m!.Name, out var f)) { var r = f(a); if (r != null && m.ReturnType == typeof(float) && r is double d) return (float)d; return r; }
        if (m.Name.StartsWith("get_") && Does.TryGetValue(m.Name[4..], out f)) return f(a);
        Unknown.Add(name + "." + m.Name); return m.ReturnType == typeof(void) || !m.ReturnType.IsValueType ? null : Activator.CreateInstance(m.ReturnType);
    }
}
