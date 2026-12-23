using Elements.Assets;
using FrooxEngine;
using System;
using System.Reflection;

namespace Sledge2Resonite.Importing;

/// <summary>
/// Registers vtf, vmt, raw and pcf as importable file types. Resonite keeps its extension table in
/// private members of <see cref="AssetHelper" />, so this goes through reflection.
/// Approach borrowed from xLinka.
/// </summary>
internal static class ImportExtensionRegistrar
{
    private static readonly string[] SledgeExtensions = { "vtf", "vmt", "raw", "pcf" };

    public static void Register()
    {
        try
        {
            ModLog.Debug("Attempting to add vtf, vmt, raw and pcf support to import system");

            Type assetHelperType = typeof(AssetHelper);
            Type importExtensionType = assetHelperType.GetNestedType(
                "ImportExtension",
                BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly);
            if (importExtensionType == null)
            {
                ModLog.Error("ImportExtension type not found. This mod is toast.");
                return;
            }

            ConstructorInfo importExtensionConstructor = importExtensionType.GetConstructor(
                BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance,
                binder: null,
                new[] { typeof(string), typeof(bool) },
                modifiers: null);
            if (importExtensionConstructor == null)
            {
                ModLog.Error("ImportExtension(string, bool) constructor not found. This mod is toast.");
                return;
            }

            object specialExtensions = GetSpecialExtensionList(assetHelperType);
            if (specialExtensions == null)
            {
                return;
            }

            MethodInfo addMethod = specialExtensions.GetType().GetMethod("Add", new[] { importExtensionType });
            if (addMethod == null)
            {
                ModLog.Error("Could not find the import extension list Add method");
                return;
            }

            foreach (string extension in SledgeExtensions)
            {
                object importExtension = importExtensionConstructor.Invoke(new object[] { extension, true });
                addMethod.Invoke(specialExtensions, new[] { importExtension });
            }

            ModLog.Debug("vtf, vmt, raw and pcf import extensions added successfully");
        }
        catch (Exception ex)
        {
            ModLog.Error($"Failed to add vtf, vmt, raw and pcf to special import formats: {ex}");
        }
    }

    private static object GetSpecialExtensionList(Type assetHelperType)
    {
        FieldInfo extensionsField = assetHelperType.GetField(
            "associatedExtensions", BindingFlags.NonPublic | BindingFlags.Static);
        if (extensionsField == null)
        {
            ModLog.Error("Could not find associatedExtensions field");
            return null;
        }

        object extensionsByClass = extensionsField.GetValue(null);
        object specialList = extensionsByClass.GetType()
            .GetMethod("get_Item")
            .Invoke(extensionsByClass, new object[] { AssetClass.Special });

        if (specialList == null)
        {
            ModLog.Error("Couldn't get Special asset class list");
        }

        return specialList;
    }
}
