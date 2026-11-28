using Sledge2Resonite.Importing;
using Sledge2Resonite.Utilities;
using Sledge2Resonite.Valve;
using System;
using System.IO;

namespace Sledge2Resonite.Tests;

internal static class PathTests
{
    public static void Register()
    {
        TestRunner.Add("texture name: strips folders, extension and handles both separators", () =>
        {
            Assert.Equal("lamp", TexturePathResolver.GetTextureName("models/props/lamp"));
            Assert.Equal("lamp", TexturePathResolver.GetTextureName("models\\props\\lamp.vtf"));
            Assert.Equal("Lamp", TexturePathResolver.GetTextureName("Lamp.VTF"));
        });

        TestRunner.Add("game root is found with windows and posix paths", () =>
        {
            Assert.True(TexturePathResolver.TryGetGameRoot("C:\\Steam\\bms\\materials\\models\\a.vmt", out string windows));
            Assert.Equal("C:/Steam/bms", windows);

            Assert.True(TexturePathResolver.TryGetGameRoot("/home/u/bms/Materials/models/a.vmt", out string posix));
            Assert.Equal("/home/u/bms", posix);

            Assert.False(TexturePathResolver.TryGetGameRoot("/home/u/downloads/a.vmt", out _));
        });

        TestRunner.Add("resolve builds the texture path from the material path", () =>
        {
            Assert.Equal("/g/bms/materials/models/lamp.vtf",
                TexturePathResolver.Resolve("models\\lamp", "/g/bms/materials/models/a.vmt"));
            Assert.Equal("/g/bms/materials/models/lamp.vtf",
                TexturePathResolver.Resolve("/models/lamp.vtf", "/g/bms/materials/models/a.vmt"));
            Assert.Equal(string.Empty, TexturePathResolver.Resolve("x", "/nowhere/a.vmt"));
            Assert.Equal(string.Empty, TexturePathResolver.Resolve(null, "/g/materials/a.vmt"));
        });

        TestRunner.Add("include loader finds the base of a patch material on disk", () =>
        {
            string root = Path.Combine(Path.GetTempPath(), "s2r_test_" + Guid.NewGuid().ToString("N"));
            string materials = Path.Combine(root, "materials", "models");
            Directory.CreateDirectory(materials);
            try
            {
                File.WriteAllText(Path.Combine(materials, "base.vmt"),
                    "\"vertexlitgeneric\" { \"$basetexture\" \"models/base\" \"$alpha\" \"1\" }");
                string patchPath = Path.Combine(materials, "patched.vmt");
                File.WriteAllText(patchPath,
                    "\"patch\" { \"include\" \"materials/models/base.vmt\" \"insert\" { \"$alpha\" \"0.5\" } }");

                var loader = new LooseVmtIncludeLoader(patchPath);
                Vmt vmt = Vmt.Parse(File.ReadAllText(patchPath), "patched", loader.Load);

                Assert.Equal("vertexlitgeneric", vmt.Shader);
                Assert.Equal("models/base", vmt.GetString("$basetexture"));
                Assert.Equal("0.5", vmt.GetString("$alpha"));

                // Also works without the "materials/" prefix and the extension.
                Assert.True(loader.Load("models/base") != null, "short include path");
                Assert.Null(loader.Load("models/missing"), "missing file");
            }
            finally
            {
                Directory.Delete(root, true);
            }
        });
    }
}
