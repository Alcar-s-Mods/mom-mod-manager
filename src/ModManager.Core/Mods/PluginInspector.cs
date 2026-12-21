using System.Collections.Immutable;
using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;

namespace ModManager.Core.Mods;

/// <summary>
/// Reads BepInEx plugin attributes straight from a DLL's metadata. The DLL is never loaded,
/// so a broken or hostile mod can't run code in the manager.
/// </summary>
public static class PluginInspector
{
    private const string BepInExNamespace = "BepInEx";

    /// <summary>Every plugin class in the DLL. Empty for libraries and for files that aren't .NET assemblies.</summary>
    public static IReadOnlyList<PluginInfo> Read(string dllPath)
    {
        try
        {
            using FileStream stream = File.OpenRead(dllPath);
            using var pe = new PEReader(stream);
            if (!pe.HasMetadata)
                return [];
            return Read(pe.GetMetadataReader(), dllPath);
        }
        catch (Exception e) when (e is BadImageFormatException or IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            return [];
        }
    }

    private static List<PluginInfo> Read(MetadataReader md, string dllPath)
    {
        var provider = new AttributeTypeProvider();
        var assemblyMetadata = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (CustomAttributeHandle h in md.GetAssemblyDefinition().GetCustomAttributes())
        {
            CustomAttribute a = md.GetCustomAttribute(h);
            if (AttributeName(md, a) is ("System.Reflection", "AssemblyMetadataAttribute") &&
                TryDecode(a, provider, out var args) && args.Length == 2 &&
                args[0].Value is string key && args[1].Value is string value)
                assemblyMetadata[key] = value;
        }

        var plugins = new List<PluginInfo>();
        foreach (TypeDefinitionHandle th in md.TypeDefinitions)
        {
            TypeDefinition type = md.GetTypeDefinition(th);
            string? guid = null, name = null, version = null;
            var deps = new List<PluginDependency>();
            var processes = new List<string>();

            foreach (CustomAttributeHandle h in type.GetCustomAttributes())
            {
                CustomAttribute a = md.GetCustomAttribute(h);
                (string ns, string attr) = AttributeName(md, a);
                if (ns != BepInExNamespace || !TryDecode(a, provider, out var args))
                    continue;
                switch (attr)
                {
                    case "BepInPlugin" when args.Length >= 3:
                        guid = args[0].Value as string;
                        name = args[1].Value as string;
                        version = args[2].Value as string;
                        break;
                    case "BepInDependency" when args.Length >= 1 && args[0].Value is string depGuid:
                        // (guid), (guid, flags) with flags 1 = Hard, 2 = Soft, or (guid, "minVersion").
                        bool soft = args.Length >= 2 && args[1].Value is int flags && flags == 2;
                        string? min = args.Length >= 2 ? args[1].Value as string : null;
                        deps.Add(new PluginDependency(depGuid, soft, min));
                        break;
                    case "BepInProcess" when args.Length >= 1 && args[0].Value is string process:
                        processes.Add(process);
                        break;
                }
            }

            if (!string.IsNullOrWhiteSpace(guid))
                plugins.Add(new PluginInfo(guid!, name ?? guid!, version ?? "0.0.0", dllPath, deps, processes, assemblyMetadata));
        }
        return plugins;
    }

    private static bool TryDecode(CustomAttribute a, AttributeTypeProvider provider,
        out ImmutableArray<CustomAttributeTypedArgument<string>> args)
    {
        try
        {
            args = a.DecodeValue(provider).FixedArguments;
            return true;
        }
        catch (Exception e) when (e is BadImageFormatException or InvalidOperationException or NotSupportedException)
        {
            args = default;
            return false;
        }
    }

    /// <summary>Namespace and name of the attribute's type, whether defined here or referenced.</summary>
    private static (string Namespace, string Name) AttributeName(MetadataReader md, CustomAttribute a)
    {
        EntityHandle owner = a.Constructor.Kind switch
        {
            HandleKind.MemberReference => md.GetMemberReference((MemberReferenceHandle)a.Constructor).Parent,
            HandleKind.MethodDefinition => md.GetMethodDefinition((MethodDefinitionHandle)a.Constructor).GetDeclaringType(),
            _ => default,
        };
        switch (owner.Kind)
        {
            case HandleKind.TypeReference:
                TypeReference r = md.GetTypeReference((TypeReferenceHandle)owner);
                return (md.GetString(r.Namespace), md.GetString(r.Name));
            case HandleKind.TypeDefinition:
                TypeDefinition d = md.GetTypeDefinition((TypeDefinitionHandle)owner);
                return (md.GetString(d.Namespace), md.GetString(d.Name));
            default:
                return ("", "");
        }
    }

    /// <summary>Decodes attribute arguments with types as plain names; any enum is read as its usual Int32.</summary>
    private sealed class AttributeTypeProvider : ICustomAttributeTypeProvider<string>
    {
        public string GetPrimitiveType(PrimitiveTypeCode typeCode) => typeCode.ToString();
        public string GetSystemType() => "System.Type";
        public string GetSZArrayType(string elementType) => elementType + "[]";
        public string GetTypeFromDefinition(MetadataReader reader, TypeDefinitionHandle handle, byte rawTypeKind) =>
            reader.GetString(reader.GetTypeDefinition(handle).Name);
        public string GetTypeFromReference(MetadataReader reader, TypeReferenceHandle handle, byte rawTypeKind) =>
            reader.GetString(reader.GetTypeReference(handle).Name);
        public string GetTypeFromSerializedName(string name) => name;
        public PrimitiveTypeCode GetUnderlyingEnumType(string type) => PrimitiveTypeCode.Int32;
        public bool IsSystemType(string type) => type is "System.Type" or "Type";
    }
}
