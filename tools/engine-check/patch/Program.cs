using System; using System.IO; using System.Reflection.Metadata; using System.Reflection.Metadata.Ecma335; using System.Reflection.PortableExecutable;
// Rewrites AssemblyRef versions of System.*/netstandard/mscorlib from 11.x to 8.0.0.0 in a copy.
string src = args[0], dst = args[1]; Directory.CreateDirectory(dst);
foreach (var f in Directory.GetFiles(src, "*.dll")) {
  var bytes = File.ReadAllBytes(f); int n = 0;
  try {
    using (var pe = new PEReader(new MemoryStream(bytes))) {
      var md = pe.GetMetadataReader();
      int tableOff = md.GetTableMetadataOffset(TableIndex.AssemblyRef); int rowSize = md.GetTableRowSize(TableIndex.AssemblyRef);
      int mdStart = pe.PEHeaders.MetadataStartOffset;
      int i = 0;
      foreach (var h in md.AssemblyReferences) {
        var r = md.GetAssemblyReference(h); string name = md.GetString(r.Name); i++;
        if ((name.StartsWith("System") || name == "netstandard" || name == "mscorlib" || name.StartsWith("Microsoft.")) && r.Version.Major >= 9) {
          int off = mdStart + tableOff + (i - 1) * rowSize;
          bytes[off] = 8; bytes[off+1] = 0; bytes[off+2] = 0; bytes[off+3] = 0; bytes[off+4] = 0; bytes[off+5] = 0; bytes[off+6] = 0; bytes[off+7] = 0; n++;
        }
      }
    }
  } catch (Exception e) { Console.WriteLine($"{Path.GetFileName(f)}: skipped ({e.GetType().Name})"); }
  File.WriteAllBytes(Path.Combine(dst, Path.GetFileName(f)), bytes);
  Console.WriteLine($"{Path.GetFileName(f)}: {n} refs");
}
