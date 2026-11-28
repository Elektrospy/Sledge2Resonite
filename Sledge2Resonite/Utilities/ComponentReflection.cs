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
    private const BindingFlags Flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

    /// <summary>Returns the value of the field or property called <paramref name="name"/>, or throws with the member list.</summary>
    public static object Get(object component, string name)
    {
        Type type = component.GetType();
        string wanted = Normalize(name);

        foreach (MemberInfo member in type.GetMembers(Flags))
        {
            if (member is not (FieldInfo or PropertyInfo) || Normalize(member.Name) != wanted)
            {
                continue;
            }

            object value = member is FieldInfo field ? field.GetValue(component) : ((PropertyInfo)member).GetValue(component);
            if (value != null)
            {
                return value;
            }
        }

        string available = string.Join(", ", type.GetMembers(Flags)
            .Where(m => m is FieldInfo or PropertyInfo).Select(m => m.Name).Distinct());
        throw new MissingMemberException($"{type.Name} has no member '{name}'. Members: {available}");
    }

    /// <summary>Sets <c>Value</c> of a sync member (<c>Sync&lt;T&gt;</c>), converting plain numbers to its type.</summary>
    public static void SetValue(object component, string name, object value)
    {
        object sync = Get(component, name);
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
        object drive = Get(component, name);
        PropertyInfo targetProperty = drive.GetType().GetProperty("Target")
            ?? throw new MissingMemberException($"{name} of {component.GetType().Name} has no Target");
        targetProperty.SetValue(drive, target);
    }

    private static string Normalize(string name) => name.TrimStart('_').ToLowerInvariant();
}
