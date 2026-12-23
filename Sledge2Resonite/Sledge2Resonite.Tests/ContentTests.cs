using Sledge2Resonite.Content;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace Sledge2Resonite.Tests;

internal static class ContentTests
{
    private const string MaterialsModelsLampVtf = "materials/models/lamp.vtf";
    private const string MaterialsModelsPropsLampVtf = "materials/models/props/lamp.vtf";
    private const string MaterialsModelsAVmt = "materials/models/a.vmt";
    private const string Pak01DirVpk = "pak01_dir.vpk";
    private const string MaterialsAVtf = "materials/a.vtf";
    private const string MaterialsBVtf = "materials/b.vtf";
    private const string GameInfoPathHere = "|gameinfo_path|.";
    private const string EmptyVertexLitVmt = "\"vertexlitgeneric\" { }";
    private const string MaterialsModelsBothVtf = "materials/models/both.vtf";
    private const string LooseText = "LOOSE";
    private const string GameinfoTxt = "gameinfo.txt";
    private const string Materials = "materials";
    private const string AVmtName = "a.vmt";
    private const string Exports = "Exports";
    private const string MaterialsGlassAVmt = "materials/glass/a.vmt";
    private const string BmsTexturesDirVpk = "bms_textures_dir.vpk";
    private const string MaterialsGlassPaneVtf = "materials/glass/pane.vtf";
    private const string Glass = "glass";
    private const string Install = "Install";
    private const string BlackMesa = "Black Mesa";

    private static byte[] Bytes(string text) => Encoding.ASCII.GetBytes(text);

    /// <summary>Assert.Equal compares arrays by reference, so lists are compared as text.</summary>
    private static void Sequence(IEnumerable<string> expected, IEnumerable<string> actual, string what = "") =>
        Assert.Equal(string.Join(" | ", expected), string.Join(" | ", actual), what);

    private static string ReadText(Stream stream)
    {
        using (stream)
        {
            return new StreamReader(stream, Encoding.ASCII).ReadToEnd();
        }
    }

    /// <summary>Runs a test body in a fresh temporary folder that is removed afterwards.</summary>
    private static void WithTempFolder(Action<string> body)
    {
        string root = Path.Combine(Path.GetTempPath(), "s2r_content_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            body(root);
        }
        finally
        {
            ContentManager.ClearCache();
            Directory.Delete(root, true);
        }
    }

    private static void WriteFile(string root, string relative, string text)
    {
        string path = Path.Combine(root, relative);
        Directory.CreateDirectory(Path.GetDirectoryName(path));
        File.WriteAllText(path, text);
    }

    /// <summary>Writes VPK files the way Valve's tool lays them out, so the reader is tested against the format and not against itself.</summary>
    private sealed class VpkBuilder
    {
        private readonly List<(string Ext, string Folder, string Name, byte[] Preload, ushort Archive, uint Offset, uint Length)> files = new();
        private readonly MemoryStream embedded = new();
        private readonly Dictionary<int, MemoryStream> archives = new();

        /// <summary>The first <paramref name="preload"/> bytes go in the directory tree, the rest in the data of the given archive (0x7FFF = the directory file).</summary>
        public VpkBuilder Add(string path, string content, int preload = 0, int archive = 0x7FFF)
        {
            byte[] data = Bytes(content);
            int slash = path.LastIndexOf('/');
            string folder = slash < 0 ? " " : path[..slash];
            string file = slash < 0 ? path : path[(slash + 1)..];
            int dot = file.LastIndexOf('.');
            string ext = dot < 0 ? " " : file[(dot + 1)..];
            string name = dot < 0 ? file : file[..dot];
            if (name.Length == 0)
            {
                name = " ";
            }

            MemoryStream target;
            if (archive == 0x7FFF)
            {
                target = embedded;
            }
            else if (!archives.TryGetValue(archive, out MemoryStream existing))
            {
                target = archives[archive] = new MemoryStream();
            }
            else
            {
                target = existing;
            }

            uint offset = (uint)target.Position;
            target.Write(data, preload, data.Length - preload);
            files.Add((ext, folder, name, data[..preload], (ushort)archive, offset, (uint)(data.Length - preload)));
            return this;
        }

        public byte[] BuildDirectory(int version)
        {
            var tree = new MemoryStream();
            var writer = new BinaryWriter(tree, Encoding.ASCII);
            foreach (var extension in files.GroupBy(f => f.Ext))
            {
                WriteString(writer, extension.Key);
                foreach (var folder in extension.GroupBy(f => f.Folder))
                {
                    WriteString(writer, folder.Key);
                    foreach (var file in folder)
                    {
                        WriteString(writer, file.Name);
                        writer.Write(0u); // CRC, not checked
                        writer.Write((ushort)file.Preload.Length);
                        writer.Write(file.Archive);
                        writer.Write(file.Offset);
                        writer.Write(file.Length);
                        writer.Write((ushort)0xFFFF);
                        writer.Write(file.Preload);
                    }

                    WriteString(writer, string.Empty);
                }

                WriteString(writer, string.Empty);
            }

            WriteString(writer, string.Empty);

            var result = new MemoryStream();
            var header = new BinaryWriter(result);
            header.Write(0x55AA1234u);
            header.Write((uint)version);
            header.Write((uint)tree.Length);
            if (version == 2)
            {
                header.Write((uint)embedded.Length);
                header.Write(0u);
                header.Write(0u);
                header.Write(0u);
            }

            header.Write(tree.ToArray());
            header.Write(embedded.ToArray());
            return result.ToArray();
        }

        public byte[] Archive(int index) => archives[index].ToArray();

        private static void WriteString(BinaryWriter writer, string text)
        {
            writer.Write(Bytes(text));
            writer.Write((byte)0);
        }
    }

    public static void Register()
    {
        TestRunner.Add("content path: normalised to lower case with / and no dot segments", () =>
        {
            Assert.Equal(MaterialsModelsLampVtf, ContentPath.Normalize("\\Materials\\Models/./Lamp.VTF"));
            Assert.Equal("a/c", ContentPath.Normalize("a/b/../c"));
            Assert.Equal("c", ContentPath.Normalize("../../c"));
            Assert.Equal(string.Empty, ContentPath.Normalize(null));
        });

        TestRunner.Add("content path: a texture reference becomes a materials path", () =>
        {
            Assert.Equal(MaterialsModelsPropsLampVtf, ContentPath.Texture("Models\\Props\\Lamp"));
            Assert.Equal(MaterialsModelsPropsLampVtf, ContentPath.Texture("/models/props/lamp.vtf"));
            Assert.Equal("models/props/lamp", ContentPath.TextureId("Models\\Props\\Lamp.VTF"));
        });

        TestRunner.Add("content path: material includes are tried with and without the materials folder", () =>
        {
            Sequence(new[] { MaterialsModelsAVmt }, ContentPath.MaterialCandidates(MaterialsModelsAVmt));
            Sequence(new[] { "models/a.vmt", MaterialsModelsAVmt }, ContentPath.MaterialCandidates("Models\\A"));
            Assert.Equal(0, ContentPath.MaterialCandidates("").Count());
        });

        TestRunner.Add("loose content: lookup ignores case in every segment", () =>
        {
            WithTempFolder(root =>
            {
                WriteFile(root, "Materials/Models/Props/Lamp.VTF", "texture");
                var provider = new LooseContentProvider(root);

                Assert.True(provider.Exists(MaterialsModelsPropsLampVtf), "lower case");
                Assert.True(provider.Exists("MATERIALS\\Models\\props\\LAMP.vtf"), "mixed case and separators");
                Assert.Equal("texture", ReadText(provider.Open(MaterialsModelsPropsLampVtf)));
            });
        });

        TestRunner.Add("loose content: missing files and folders are not files", () =>
        {
            WithTempFolder(root =>
            {
                WriteFile(root, MaterialsModelsLampVtf, "x");
                var provider = new LooseContentProvider(root);

                Assert.False(provider.Exists("materials/models/other.vtf"), "missing file");
                Assert.False(provider.Exists("materials/models"), "a folder");
                Assert.False(provider.Exists("nowhere/at/all.vtf"), "missing folder");
                Assert.Null(provider.Open("materials/models/other.vtf"), "open missing");
                Assert.False(provider.Exists(""), "empty path");
            });
        });

        TestRunner.Add("vpk: reads files stored in the directory file, version 1 and 2", () =>
        {
            foreach (int version in new[] { 1, 2 })
            {
                WithTempFolder(root =>
                {
                    byte[] directory = new VpkBuilder()
                        .Add(MaterialsModelsLampVtf, "LAMP-DATA")
                        .Add("materials/models/lamp.vmt", "LAMP-MATERIAL")
                        .Add("scripts/readme", "NO-EXTENSION")
                        .Add("top.txt", "ROOT-FILE")
                        .BuildDirectory(version);
                    string file = Path.Combine(root, Pak01DirVpk);
                    File.WriteAllBytes(file, directory);

                    VpkArchive vpk = VpkArchive.TryOpen(file);
                    Assert.True(vpk != null, "opens v" + version);
                    Assert.Equal(4, vpk.Count, "file count");
                    Assert.Equal("LAMP-DATA", ReadText(vpk.Open("Materials/Models/LAMP.vtf")));
                    Assert.Equal("LAMP-MATERIAL", ReadText(vpk.Open("materials/models/lamp.vmt")));
                    Assert.Equal("NO-EXTENSION", ReadText(vpk.Open("scripts/readme")));
                    Assert.Equal("ROOT-FILE", ReadText(vpk.Open("top.txt")));
                    Assert.Null(vpk.Open("materials/models/missing.vtf"), "missing");
                });
            }
        });

        TestRunner.Add("vpk: joins preload bytes and data from numbered archives", () =>
        {
            WithTempFolder(root =>
            {
                var builder = new VpkBuilder()
                    .Add(MaterialsAVtf, "HEADER-and-BODY", preload: 6, archive: 0)
                    .Add(MaterialsBVtf, "SECOND", archive: 0)
                    .Add("materials/c.vtf", "IN-ARCHIVE-TWO", archive: 2)
                    .Add("materials/d.vtf", "ALL-PRELOADED", preload: 13, archive: 0)
                    .Add("materials/e.vtf", "EMBEDDED");
                File.WriteAllBytes(Path.Combine(root, Pak01DirVpk), builder.BuildDirectory(2));
                File.WriteAllBytes(Path.Combine(root, "pak01_000.vpk"), builder.Archive(0));
                File.WriteAllBytes(Path.Combine(root, "PAK01_002.VPK"), builder.Archive(2)); // upper case on disk

                VpkArchive vpk = VpkArchive.TryOpen(Path.Combine(root, Pak01DirVpk));
                Assert.Equal("HEADER-and-BODY", ReadText(vpk.Open(MaterialsAVtf)), "preload + data");
                Assert.Equal("SECOND", ReadText(vpk.Open(MaterialsBVtf)), "second file in archive 0");
                Assert.Equal("IN-ARCHIVE-TWO", ReadText(vpk.Open("materials/c.vtf")), "archive 2, found ignoring case");
                Assert.Equal("ALL-PRELOADED", ReadText(vpk.Open("materials/d.vtf")), "preload only");
                Assert.Equal("EMBEDDED", ReadText(vpk.Open("materials/e.vtf")), "embedded data");
            });
        });

        TestRunner.Add("vpk: a missing data file fails that file only", () =>
        {
            WithTempFolder(root =>
            {
                var builder = new VpkBuilder().Add(MaterialsAVtf, "DATA", archive: 0).Add(MaterialsBVtf, "HERE");
                File.WriteAllBytes(Path.Combine(root, Pak01DirVpk), builder.BuildDirectory(2));

                VpkArchive vpk = VpkArchive.TryOpen(Path.Combine(root, Pak01DirVpk));
                Assert.Null(vpk.Open(MaterialsAVtf), "archive 0 is missing");
                Assert.Equal("HERE", ReadText(vpk.Open(MaterialsBVtf)), "others still work");
            });
        });

        TestRunner.Add("vpk: damaged and foreign files are rejected without throwing", () =>
        {
            WithTempFolder(root =>
            {
                string notVpk = Path.Combine(root, "a_dir.vpk");
                File.WriteAllBytes(notVpk, Bytes("this is not a package at all"));
                Assert.Null(VpkArchive.TryOpen(notVpk), "wrong signature");

                byte[] good = new VpkBuilder().Add(MaterialsAVtf, "DATA").BuildDirectory(1);
                string truncated = Path.Combine(root, "b_dir.vpk");
                File.WriteAllBytes(truncated, good[..(good.Length - 20)]);
                Assert.Null(VpkArchive.TryOpen(truncated), "truncated tree");

                Assert.Null(VpkArchive.TryOpen(Path.Combine(root, "missing_dir.vpk")), "no such file");
            });
        });

        const string SampleGameInfo = @"
""GameInfo""
{
    game ""Test Game""
    FileSystem
    {
        SteamAppId 123
        SearchPaths
        {
            game+mod+mod_write+default_write_path |gameinfo_path|.
            game+game_write |gameinfo_path|.
            gamebin |gameinfo_path|bin
            game ""|all_source_engine_paths|hl2/hl2_textures.vpk""
            platform |all_source_engine_paths|platform/platform_misc.vpk
            game |all_source_engine_paths|hl2
            default_write_path |gameinfo_path|save
        }
    }
}";

        TestRunner.Add("gameinfo: reads the content search paths in order and skips the others", () =>
        {
            Sequence(new[]
            {
                GameInfoPathHere,
                GameInfoPathHere,
                "|all_source_engine_paths|hl2/hl2_textures.vpk",
                "|all_source_engine_paths|platform/platform_misc.vpk",
                "|all_source_engine_paths|hl2",
            }, GameInfo.ReadSearchPaths(SampleGameInfo));
        });

        TestRunner.Add("gameinfo: no search paths gives an empty list", () =>
        {
            Assert.Equal(0, GameInfo.ReadSearchPaths("\"GameInfo\" { game \"x\" }").Count);
            Assert.Equal(0, GameInfo.ReadSearchPaths("").Count);
            Assert.Equal(0, GameInfo.ReadSearchPaths(null).Count);
        });

        TestRunner.Add("gameinfo: tokens and relative paths expand to absolute locations", () =>
        {
            string[] roots = { "/lib/common/Game", "/lib/common/Other" };
            const string game = "/lib/common/Game/bms";

            Sequence(new[] { game }, GameInfo.Expand(GameInfoPathHere, game, roots));
            Sequence(new[] { game + "/custom" }, GameInfo.Expand("|gameinfo_path|custom", game, roots));
            Sequence(new[] { "/lib/common/Game/hl2/a.vpk", "/lib/common/Other/hl2/a.vpk" },
                GameInfo.Expand("|all_source_engine_paths|hl2/a.vpk", game, roots));
            Sequence(new[] { "/lib/common/Game/hl2", "/lib/common/Other/hl2" }, GameInfo.Expand("hl2", game, roots));
            Sequence(new[] { "/abs/folder" }, GameInfo.Expand("/abs/folder", game, roots));
            Sequence(Array.Empty<string>(), GameInfo.Expand("|unknown_token|x", game, roots));
            Assert.Equal("/g/y", GameInfo.Combine("/g/bms", "../y"));
            Assert.Equal("/", GameInfo.Combine("/", "../.."));
        });

        TestRunner.Add("content manager: finds loose files, loose files win over archives", () =>
        {
            WithTempFolder(root =>
            {
                string game = Path.Combine(root, "Game");
                WriteFile(game, MaterialsModelsAVmt, EmptyVertexLitVmt);
                WriteFile(game, MaterialsModelsBothVtf, LooseText);
                byte[] pak = new VpkBuilder()
                    .Add(MaterialsModelsBothVtf, "PACKED")
                    .Add("materials/models/only_packed.vtf", "FROM-VPK")
                    .BuildDirectory(2);
                File.WriteAllBytes(Path.Combine(game, Pak01DirVpk), pak);
                WriteFile(game, GameinfoTxt,
                    "\"GameInfo\" { FileSystem { SearchPaths { game |gameinfo_path|pak01.vpk game |gameinfo_path|. } } }");

                ContentManager content = ContentManager.ForImportedFile(Path.Combine(game, MaterialsModelsAVmt));

                Assert.Equal(LooseText, ReadText(content.Open(MaterialsModelsBothVtf)), "loose first");
                Assert.Equal("FROM-VPK", ReadText(content.Open(ContentPath.Texture("Models/Only_Packed"))), "falls through to the vpk");
                Assert.False(content.Exists("materials/models/nothing.vtf"), "missing everywhere");
                Assert.Equal(2, content.Providers.Count, "the game folder is listed once");
            });
        });

        TestRunner.Add("content manager: follows a gameinfo above the material folder to archives of another game folder", () =>
        {
            WithTempFolder(root =>
            {
                string library = Path.Combine(root, "common");
                string game = Path.Combine(library, "Mod", "mymod");
                WriteFile(game, "materials/x/a.vmt", "\"unlitgeneric\" { }");
                WriteFile(game, GameinfoTxt,
                    "\"GameInfo\" { FileSystem { SearchPaths { game+mod |gameinfo_path|. game \"|all_source_engine_paths|HL2/hl2_textures.vpk\" game hl2/* } } }");

                Directory.CreateDirectory(Path.Combine(library, "Base", "hl2"));
                File.WriteAllBytes(Path.Combine(library, "Base", "hl2", "hl2_textures_dir.vpk"),
                    new VpkBuilder().Add("materials/brick/wall.vtf", "WALL").BuildDirectory(2));
                File.WriteAllBytes(Path.Combine(library, "Base", "hl2", "hl2_misc_dir.vpk"),
                    new VpkBuilder().Add("materials/misc/dot.vtf", "DOT").BuildDirectory(1));

                ContentManager content = ContentManager.ForImportedFile(Path.Combine(game, Materials, "x", AVmtName));

                Assert.Equal("WALL", ReadText(content.Open("materials/brick/wall.vtf")), "named archive, wrong case in gameinfo");
                Assert.Equal("DOT", ReadText(content.Open("materials/misc/dot.vtf")), "wildcard archive");
            });
        });

        TestRunner.Add("content manager: a gameinfo.txt in a folder below the dropped folder is used (an export with the mod folder inside)", () =>
        {
            WithTempFolder(root =>
            {
                string export = Path.Combine(root, Exports, "root");
                WriteFile(export, MaterialsGlassAVmt, EmptyVertexLitVmt);
                WriteFile(export, "bms/gameinfo.txt",
                    "\"GameInfo\" { FileSystem { SearchPaths { game |gameinfo_path|bms_textures.vpk } } }");
                File.WriteAllBytes(Path.Combine(export, "bms", BmsTexturesDirVpk),
                    new VpkBuilder().Add(MaterialsGlassPaneVtf, "PANE").BuildDirectory(2));

                ContentManager content = ContentManager.ForImportedFile(Path.Combine(export, Materials, Glass, AVmtName));
                Assert.Equal("PANE", ReadText(content.Open(MaterialsGlassPaneVtf)), "found in the archive of the gameinfo below");
            });
        });

        TestRunner.Add("content manager: contentSearchPaths adds a folder with its archives, an archive file and a relative path", () =>
        {
            WithTempFolder(root =>
            {
                string export = Path.Combine(root, Exports, "root");
                WriteFile(export, MaterialsGlassAVmt, EmptyVertexLitVmt);
                string install = Path.Combine(root, Install, "bms");
                Directory.CreateDirectory(install);
                File.WriteAllBytes(Path.Combine(install, BmsTexturesDirVpk),
                    new VpkBuilder().Add(MaterialsGlassPaneVtf, "PANE").BuildDirectory(2));
                File.WriteAllBytes(Path.Combine(root, Install, "extra_dir.vpk"),
                    new VpkBuilder().Add("materials/glass/extra.vtf", "EXTRA").BuildDirectory(1));
                WriteFile(export, "more/materials/glass/relative.vtf", "REL");
                string vmt = Path.Combine(export, Materials, Glass, AVmtName);

                ContentManager none = ContentManager.ForImportedFile(vmt);
                Assert.False(none.Exists(MaterialsGlassPaneVtf), "nothing is found without the setting");

                string setting = install + ";\"" + Path.Combine(root, Install, "extra_dir.vpk") + "\"\n more ";
                ContentManager content = ContentManager.ForImportedFile(vmt, setting);
                Assert.Equal("PANE", ReadText(content.Open(MaterialsGlassPaneVtf)), "archive in a plain folder");
                Assert.Equal("EXTRA", ReadText(content.Open("materials/glass/extra.vtf")), "archive file with _dir in its name");
                Assert.Equal("REL", ReadText(content.Open("materials/glass/relative.vtf")), "relative to the dropped game folder");

                Assert.False(ContentManager.ForImportedFile(vmt).Exists(MaterialsGlassPaneVtf), "the cache does not mix settings");
            });
        });

        TestRunner.Add("content manager: a contentSearchPaths entry that does not exist is skipped", () =>
        {
            WithTempFolder(root =>
            {
                WriteFile(root, "materials/a.vmt", "\"x\" { }");
                ContentManager content = ContentManager.ForImportedFile(Path.Combine(root, Materials, AVmtName), "/no/such/place;nothing.vpk");
                Assert.Equal(1, content.Providers.Count, "only the dropped folder");
            });
        });

        TestRunner.Add("game info: the contentSearchPaths setting is split into clean locations", () =>
        {
            Assert.Equal(0, GameInfo.SplitLocations(null).Count, "null");
            Assert.Equal(0, GameInfo.SplitLocations("  ;; \n").Count, "blank");
            Assert.Equal(
                "/a/b|C:/x y/z.vpk|rel/dir",
                string.Join("|", GameInfo.SplitLocations(" /a/b ; \"C:\\x y\\z.vpk\" \r\n 'rel/dir' ")));
        });

        TestRunner.Add("steam: libraries come from libraryfolders.vdf, the Steam folder counts too, duplicates and missing ones are dropped", () =>
        {
            WithTempFolder(root =>
            {
                string steam = Path.Combine(root, "Steam");
                string second = Path.Combine(root, "mnt", "SteamLibrary");
                Directory.CreateDirectory(second);
                WriteFile(steam, "steamapps/libraryfolders.vdf",
                    "\"libraryfolders\"\n{\n\t\"0\"\n\t{\n\t\t\"path\"\t\t\"" + steam + "\"\n\t}\n\t\"1\"\n\t{\n\t\t\"path\"\t\t\""
                    + second + "\"\n\t}\n\t\"2\"\n\t{\n\t\t\"path\"\t\t\"" + Path.Combine(root, "gone") + "\"\n\t}\n}\n");

                var libraries = SteamLibraries.FindLibraries(new[] { steam });
                Assert.Equal(2, libraries.Count, "steam folder once, the second library, not the missing one");
                Assert.Equal(second, libraries[1]);
            });
        });

        TestRunner.Add("steam: games are the folders with a gameinfo.txt, directly or one level down", () =>
        {
            WithTempFolder(root =>
            {
                WriteFile(root, "steamapps/common/Black Mesa/bms/gameinfo.txt", "x");
                WriteFile(root, "steamapps/common/Half-Life 2/hl2/gameinfo.txt", "x");
                WriteFile(root, "steamapps/common/Half-Life 2/episodic/gameinfo.txt", "x");
                WriteFile(root, "steamapps/common/Some Tool/readme.txt", "x");
                WriteFile(root, "steamapps/common/Direct Game/gameinfo.txt", "x");

                var games = SteamLibraries.FindGames(new[] { root });
                Assert.Equal(4, games.Count, "tool without gameinfo is skipped, a game with two mod folders counts twice");
                Assert.Equal(BlackMesa, games[0].Name);
                Assert.Equal(2, games.Count(g => g.Name == "Half-Life 2"), "two mod folders");
            });
        });

        TestRunner.Add("steam: games named in the dropped path come first, the rest keeps its order", () =>
        {
            var games = new[] { new SteamGame("Alien Swarm", "a"), new SteamGame(BlackMesa, "b"), new SteamGame("Portal 2", "c"), new SteamGame("TF", "d") };
            var ordered = SteamLibraries.OrderByRelevance(games, "/mnt/sda/Exports/black-mesa/root/materials/x.vmt");
            Assert.Equal(BlackMesa, ordered[0].Name);
            Assert.Equal("Alien Swarm", ordered[1].Name);
            Assert.Equal("Portal 2", ordered[2].Name);
            Assert.Equal(BlackMesa, SteamLibraries.OrderByRelevance(games, "C:\\Games\\BlackMesa\\root\\a.vmt")[0].Name, "spaces and separators do not matter");
        });

        TestRunner.Add("content manager: the Steam games are the last place, found through another library, off by default", () =>
        {
            WithTempFolder(root =>
            {
                string steam = Path.Combine(root, "Steam");
                string library = Path.Combine(root, "mnt", "SteamLibrary");
                WriteFile(steam, "steamapps/libraryfolders.vdf", "\"libraryfolders\" { \"1\" { \"path\" \"" + library + "\" } }");
                WriteFile(library, "steamapps/common/Black Mesa/bms/gameinfo.txt",
                    "\"GameInfo\" { FileSystem { SearchPaths { game |gameinfo_path|bms_textures.vpk } } }");
                File.WriteAllBytes(Path.Combine(library, "steamapps", "common", BlackMesa, "bms", BmsTexturesDirVpk),
                    new VpkBuilder().Add(MaterialsGlassPaneVtf, "PANE").BuildDirectory(2));
                WriteFile(library, "steamapps/common/Other Game/og/gameinfo.txt", "\"GameInfo\" { FileSystem { SearchPaths { game |gameinfo_path|. } } }");

                string export = Path.Combine(root, Exports, BlackMesa, "root");
                WriteFile(export, MaterialsGlassAVmt, EmptyVertexLitVmt);
                string vmt = Path.Combine(export, Materials, Glass, AVmtName);

                Assert.False(ContentManager.ForImportedFile(vmt).Exists(MaterialsGlassPaneVtf), "off unless asked for");
                ContentManager content = ContentManager.ForImportedFile(vmt, null, true, steam);
                Assert.Equal("PANE", ReadText(content.Open(MaterialsGlassPaneVtf)), "found in the archive of an installed game");
                Assert.False(content.Exists("materials/glass/nothing.vtf"), "a missing file stays missing, twice");
                Assert.False(content.Exists("materials/glass/nothing.vtf"));

                // The dropped folder wins over the games.
                WriteFile(export, MaterialsGlassPaneVtf, LooseText);
                ContentManager.ClearCache();
                Assert.Equal(LooseText, ReadText(ContentManager.ForImportedFile(vmt, null, true, steam).Open(MaterialsGlassPaneVtf)));
            });
        });

        TestRunner.Add("content manager: a file outside a materials folder has no content to search", () =>
        {
            WithTempFolder(root =>
            {
                WriteFile(root, "stuff/a.vmt", "\"x\" { }");
                WriteFile(root, GameinfoTxt, "\"GameInfo\" { FileSystem { SearchPaths { game |gameinfo_path|. } } }");
                ContentManager content = ContentManager.ForImportedFile(Path.Combine(root, "stuff", AVmtName));

                Assert.Equal(0, content.Providers.Count, "nothing to search");
                Assert.False(content.Exists(MaterialsAVtf), "nothing found");
                Assert.Null(content.LoadVmtInclude("a"), "no include");
            });
        });
    }
}
