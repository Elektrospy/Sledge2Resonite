using System;
using System.Linq;
using System.Reflection;

namespace Sledge2Resonite.Utilities;

/// <summary>
/// Reads and sets members of Resonite components by name. The member names of the built-in components differ
/// between Resonite versions ("_speed" or "Speed"), so they are matched ignoring a leading underscore and case.
/// </summary>
internal static class ComponentReflection
{
    private const BindingFlags Flags = BindingFlags.Instance | BindingFlags.Public;

    /// <summary>
    /// Returns the value of the field or property called <paramref name="name"/>, or throws with the member list.
    /// </summary>
    /// <param name="accept">Optional filter for the member value, to skip look-alike members.</param>
    /// <remarks>
    /// Newer Resonite versions expose both the sync member (<c>_speed</c>, a <c>Sync&lt;float2&gt;</c>) and a plain
    /// convenience property (<c>Speed</c>, a <c>float2</c>) that normalize to the same name. Fields are searched first,
    /// and <paramref name="accept"/> rejects values that are not the kind of member the caller needs.
    /// </remarks>
    public static object Get(object component, string name, Func<object, bool> accept = null)
    {
        Type type = component.GetType();
        string wanted = Normalize(name);

        // Fields first (the sync members), then properties.
        foreach (MemberInfo member in type.GetMembers(Flags).OrderBy(m => m is FieldInfo ? 0 : 1))
        {
            if (!TryGetMemberValue(component, member, wanted, accept, out object value))
            {
                continue;
            }

            return value;
        }

        string available = string.Join(", ", type.GetMembers(Flags)
            .Where(m => m is FieldInfo or PropertyInfo).Select(m => m.Name).Distinct());
        throw new MissingMemberException($"{type.Name} has no usable member '{name}'. Members: {available}");
    }

    private static bool TryGetMemberValue(object component, MemberInfo member, string wanted,
        Func<object, bool> accept, out object value)
    {
        value = null;

        if (member is not (FieldInfo or PropertyInfo) || Normalize(member.Name) != wanted)
        {
            return false;
        }

        if (member is PropertyInfo property && property.GetIndexParameters().Length > 0)
        {
            return false;
        }

        try
        {
            value = member is FieldInfo field
                ? field.GetValue(component)
                : ((PropertyInfo)member).GetValue(component);
        }
        catch (Exception)
        {
            return false;
        }

        return value != null && (accept == null || accept(value));
    }

    /// <summary>Sets <c>Value</c> of a sync member (<c>Sync&lt;T&gt;</c>), converting plain numbers to its type.</summary>
    public static void SetValue(object component, string name, object value)
    {
        object sync = Get(component, name, v => HasWritable(v, "Value"));
        PropertyInfo valueProperty = sync.GetType().GetProperty("Value")
            ?? throw new MissingMemberException($"{name} of {component.GetType().Name} has no Value");

        Type target = valueProperty.PropertyType;
        object converted = value != null && !target.IsInstanceOfType(value) && value is IConvertible
            ? Convert.ChangeType(value, target)
            : value;
        valueProperty.SetValue(sync, converted);
    }

    /// <summary>Sets <c>Target</c> of a drive or reference member (<c>FieldDrive&lt;T&gt;</c> / <c>SyncRef&lt;T&gt;</c>).</summary>
    public static void SetTarget(object component, string name, object target)
    {
        object drive = Get(component, name, v => HasWritable(v, "Target"));
        PropertyInfo targetProperty = drive.GetType().GetProperty("Target")
            ?? throw new MissingMemberException($"{name} of {component.GetType().Name} has no Target");
        targetProperty.SetValue(drive, target);
    }

    private static bool HasWritable(object value, string property) =>
        value.GetType().GetProperty(property) is { CanWrite: true };

    private static string Normalize(string name) => name.TrimStart('_').ToLowerInvariant();
}
