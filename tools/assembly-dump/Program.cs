using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;

if (args.Length == 0)
{
    Console.Error.WriteLine("Usage: assembly-dump <assembly.dll> [filter] [--methods]");
    return 2;
}

bool methods = args.Contains("--methods");
args = args.Where(a => a != "--methods").ToArray();
string filter = args.Length > 1 ? args[1] : null;
using var stream = File.OpenRead(args[0]);
using var pe = new PEReader(stream);
MetadataReader md = pe.GetMetadataReader();
var names = new Names(md);

var types = md.TypeDefinitions.Select(md.GetTypeDefinition)
    .Where(t => t.GetDeclaringType().IsNil)
    .OrderBy(t => md.GetString(t.Namespace), StringComparer.Ordinal).ThenBy(t => md.GetString(t.Name), StringComparer.Ordinal);

foreach (TypeDefinition type in types)
{
    string full = names.Full(type);
    if (filter != null && !full.Contains(filter, StringComparison.OrdinalIgnoreCase))
    {
        continue;
    }

    Dump(type, 0);
}

return 0;

void Dump(TypeDefinition type, int depth)
{
    string indent = new string(' ', depth * 2);
    string kind = (type.Attributes & TypeAttributes.Interface) != 0 ? "interface"
        : IsEnum(type) ? "enum"
        : (type.Attributes & TypeAttributes.Abstract) != 0 ? "abstract class" : "class";
    string baseName = type.BaseType.IsNil ? null : names.Of(type.BaseType);
    string generic = type.GetGenericParameters().Count > 0 ? "<" + string.Join(",", type.GetGenericParameters().Select(h => md.GetString(md.GetGenericParameter(h).Name))) + ">" : string.Empty;
    Console.WriteLine($"{indent}{kind} {names.Full(type)}{generic}{(baseName != null && baseName != "System.Object" ? " : " + baseName : string.Empty)}");
    foreach (CustomAttributeHandle ah in type.GetCustomAttributes())
    {
        string a = names.Attribute(md.GetCustomAttribute(ah));
        if (!a.StartsWith("CompilerGenerated") && !a.StartsWith("Nullable")) Console.WriteLine($"{indent}  [{a}]");
    }

    foreach (FieldDefinitionHandle fh in type.GetFields())
    {
        FieldDefinition field = md.GetFieldDefinition(fh);
        string name = md.GetString(field.Name);
        if (name.StartsWith("<") || name == "value__")
        {
            continue;
        }

        bool isStatic = (field.Attributes & FieldAttributes.Static) != 0;
        var access = field.Attributes & FieldAttributes.FieldAccessMask;
        string acc = access == FieldAttributes.Public ? "public" : access == FieldAttributes.Family || access == FieldAttributes.FamORAssem ? "protected" : "private";
        if (acc == "private" && kind != "enum")
        {
            continue;
        }

        string attrs = string.Join(" ", field.GetCustomAttributes().Select(h => names.Attribute(md.GetCustomAttribute(h))).Where(a => !a.StartsWith("CompilerGenerated") && !a.StartsWith("Nullable")).Select(a => $"[{a}]"));
        string typeName = field.DecodeSignature(names.Provider, null);
        Console.WriteLine($"{indent}  {(attrs.Length > 0 ? attrs + " " : string.Empty)}{acc} {(isStatic ? "static " : string.Empty)}{typeName} {name}");
    }

    foreach (PropertyDefinitionHandle ph in type.GetProperties())
    {
        PropertyDefinition property = md.GetPropertyDefinition(ph);
        string name = md.GetString(property.Name);
        if (name.Contains('.'))
        {
            continue;
        }

        PropertyAccessors accessors = property.GetAccessors();
        bool canGet = !accessors.Getter.IsNil, canSet = !accessors.Setter.IsNil;
        MethodDefinitionHandle accessor = canGet ? accessors.Getter : accessors.Setter;
        if (accessor.IsNil)
        {
            continue;
        }

        MethodAttributes access = md.GetMethodDefinition(accessor).Attributes & MethodAttributes.MemberAccessMask;
        if (access != MethodAttributes.Public && access != MethodAttributes.Family && access != MethodAttributes.FamORAssem)
        {
            continue;
        }

        string typeName = property.DecodeSignature(names.Provider, null).ReturnType;
        Console.WriteLine($"{indent}  property {typeName} {name} {{{(canGet ? " get;" : string.Empty)}{(canSet ? " set;" : string.Empty)} }}");
    }

    if (methods)
    {
        foreach (MethodDefinitionHandle mh in type.GetMethods())
        {
            MethodDefinition method = md.GetMethodDefinition(mh);
            string name = md.GetString(method.Name);
            var access = method.Attributes & MethodAttributes.MemberAccessMask;
            if (name.StartsWith("get_") || name.StartsWith("set_") || name.StartsWith("<") || name.StartsWith("add_") || name.StartsWith("remove_")
                || (access != MethodAttributes.Public && access != MethodAttributes.Family && access != MethodAttributes.FamORAssem))
            {
                continue;
            }

            MethodSignature<string> sig = method.DecodeSignature(names.Provider, null);
            var parameterNames = method.GetParameters().Select(h => md.GetParameter(h)).Where(p => p.SequenceNumber > 0).OrderBy(p => p.SequenceNumber).Select(p => md.GetString(p.Name)).ToList();
            string parameters = string.Join(", ", sig.ParameterTypes.Select((t, i) => i < parameterNames.Count ? $"{t} {parameterNames[i]}" : t));
            Console.WriteLine($"{indent}  {(access == MethodAttributes.Public ? "public" : "protected")}{((method.Attributes & MethodAttributes.Static) != 0 ? " static" : string.Empty)} {sig.ReturnType} {name}({parameters})");
        }
    }

    foreach (TypeDefinitionHandle nh in type.GetNestedTypes())
    {
        Dump(md.GetTypeDefinition(nh), depth + 1);
    }
}

bool IsEnum(TypeDefinition t) => !t.BaseType.IsNil && names.Of(t.BaseType) == "System.Enum";

internal sealed class Names
{
    private readonly MetadataReader md;

    public Names(MetadataReader md)
    {
        this.md = md;
        Provider = new Provider(this);
    }

    public Provider Provider { get; }

    public string Full(TypeDefinition t)
    {
        string name = md.GetString(t.Name);
        if (!t.GetDeclaringType().IsNil)
        {
            return Full(md.GetTypeDefinition(t.GetDeclaringType())) + "+" + name;
        }

        string ns = md.GetString(t.Namespace);
        return ns.Length == 0 ? name : ns + "." + name;
    }

    public string Full(TypeReference r)
    {
        string name = md.GetString(r.Name);
        if (r.ResolutionScope.Kind == HandleKind.TypeReference)
        {
            return Full(md.GetTypeReference((TypeReferenceHandle)r.ResolutionScope)) + "+" + name;
        }

        string ns = md.GetString(r.Namespace);
        return ns.Length == 0 ? name : ns + "." + name;
    }

    public string Of(EntityHandle h) => h.Kind switch
    {
        HandleKind.TypeDefinition => Full(md.GetTypeDefinition((TypeDefinitionHandle)h)),
        HandleKind.TypeReference => Full(md.GetTypeReference((TypeReferenceHandle)h)),
        HandleKind.TypeSpecification => md.GetTypeSpecification((TypeSpecificationHandle)h).DecodeSignature(Provider, null),
        _ => h.Kind.ToString(),
    };

    public string Attribute(CustomAttribute a)
    {
        string type = a.Constructor.Kind switch
        {
            HandleKind.MemberReference => Of(md.GetMemberReference((MemberReferenceHandle)a.Constructor).Parent),
            HandleKind.MethodDefinition => Full(md.GetTypeDefinition(md.GetMethodDefinition((MethodDefinitionHandle)a.Constructor).GetDeclaringType())),
            _ => "?",
        };
        type = type.Replace("Attribute", string.Empty);
        int dot = type.LastIndexOf('.');
        return dot >= 0 ? type[(dot + 1)..] : type;
    }
}

internal sealed class Provider : ISignatureTypeProvider<string, object>
{
    private readonly Names names;

    public Provider(Names names) => this.names = names;

    public string GetPrimitiveType(PrimitiveTypeCode code) => code switch
    {
        PrimitiveTypeCode.Boolean => "bool", PrimitiveTypeCode.Byte => "byte", PrimitiveTypeCode.SByte => "sbyte",
        PrimitiveTypeCode.Char => "char", PrimitiveTypeCode.Int16 => "short", PrimitiveTypeCode.UInt16 => "ushort",
        PrimitiveTypeCode.Int32 => "int", PrimitiveTypeCode.UInt32 => "uint", PrimitiveTypeCode.Int64 => "long",
        PrimitiveTypeCode.UInt64 => "ulong", PrimitiveTypeCode.Single => "float", PrimitiveTypeCode.Double => "double",
        PrimitiveTypeCode.String => "string", PrimitiveTypeCode.Object => "object", PrimitiveTypeCode.Void => "void",
        _ => code.ToString(),
    };

    public string GetTypeFromDefinition(MetadataReader reader, TypeDefinitionHandle handle, byte rawTypeKind) => names.Of(handle);

    public string GetTypeFromReference(MetadataReader reader, TypeReferenceHandle handle, byte rawTypeKind) => names.Of(handle);

    public string GetTypeFromSpecification(MetadataReader reader, object context, TypeSpecificationHandle handle, byte rawTypeKind) => names.Of(handle);

    public string GetGenericInstantiation(string generic, ImmutableArray<string> args)
    {
        int tick = generic.IndexOf('`');
        return (tick >= 0 ? generic[..tick] : generic) + "<" + string.Join(", ", args) + ">";
    }

    public string GetSZArrayType(string element) => element + "[]";

    public string GetArrayType(string element, ArrayShape shape) => element + "[" + new string(',', shape.Rank - 1) + "]";

    public string GetByReferenceType(string element) => "ref " + element;

    public string GetPointerType(string element) => element + "*";

    public string GetFunctionPointerType(MethodSignature<string> signature) => "fnptr";

    public string GetGenericMethodParameter(object context, int index) => "!!" + index;

    public string GetGenericTypeParameter(object context, int index) => "T" + index;

    public string GetModifiedType(string modifier, string unmodified, bool isRequired) => unmodified;

    public string GetPinnedType(string element) => element;
}
