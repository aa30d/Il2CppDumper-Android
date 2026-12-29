using System;
using System.IO;
using System.Linq;
using Il2CppDumper;

namespace Il2CppDumper.Droid
{
    /// <summary>
    /// Non-interactive port of the console Program.cs Init/Dump pipeline.
    /// </summary>
    public static class DumpRunner
    {
        /// <param name="il2cppPath">Path to the il2cpp binary (e.g. libil2cpp.so).</param>
        /// <param name="metadataPath">Path to global-metadata.dat.</param>
        /// <param name="outputDir">Output directory, must end with a directory separator.</param>
        /// <param name="config">Dumper configuration.</param>
        /// <param name="codeRegistration">Optional manual CodeRegistration address (0 = auto).</param>
        /// <param name="metadataRegistration">Optional manual MetadataRegistration address (0 = auto).</param>
        public static bool Run(string il2cppPath, string metadataPath, string outputDir, Config config,
            ulong codeRegistration = 0, ulong metadataRegistration = 0)
        {
            if (!Init(il2cppPath, metadataPath, config, codeRegistration, metadataRegistration,
                    out var metadata, out var il2Cpp))
            {
                return false;
            }
            Dump(metadata, il2Cpp, outputDir, config);
            return true;
        }

        private static bool Init(string il2cppPath, string metadataPath, Config config,
            ulong codeRegistration, ulong metadataRegistration,
            out Metadata metadata, out Il2Cpp il2Cpp)
        {
            Console.WriteLine("Initializing metadata...");
            var metadataBytes = File.ReadAllBytes(metadataPath);
            metadata = new Metadata(new MemoryStream(metadataBytes));
            Console.WriteLine($"Metadata Version: {metadata.Version}");

            Console.WriteLine("Initializing il2cpp file...");
            var il2cppBytes = File.ReadAllBytes(il2cppPath);
            var il2cppMagic = BitConverter.ToUInt32(il2cppBytes, 0);
            var il2CppMemory = new MemoryStream(il2cppBytes);
            switch (il2cppMagic)
            {
                default:
                    throw new NotSupportedException("ERROR: il2cpp file not supported.");
                case 0x6D736100:
                    var web = new WebAssembly(il2CppMemory);
                    il2Cpp = web.CreateMemory();
                    break;
                case 0x304F534E:
                    var nso = new NSO(il2CppMemory);
                    il2Cpp = nso.UnCompress();
                    break;
                case 0x905A4D: //PE
                    il2Cpp = new PE(il2CppMemory);
                    break;
                case 0x464c457f: //ELF
                    if (il2cppBytes[4] == 2) //ELF64
                    {
                        il2Cpp = new Elf64(il2CppMemory);
                    }
                    else
                    {
                        il2Cpp = new Elf(il2CppMemory);
                    }
                    break;
                case 0xCAFEBABE: //FAT Mach-O
                case 0xBEBAFECA:
                    var machofat = new MachoFat(new MemoryStream(il2cppBytes));
                    // Non-interactive: prefer the 64bit slice, fall back to the first one.
                    var index = 0;
                    for (var i = 0; i < machofat.fats.Length; i++)
                    {
                        if (machofat.fats[i].magic == 0xFEEDFACF)
                        {
                            index = i;
                            break;
                        }
                    }
                    var magic = machofat.fats[index % 2].magic;
                    Console.WriteLine(magic == 0xFEEDFACF
                        ? "FAT Mach-O detected, using 64bit slice."
                        : "FAT Mach-O detected, using 32bit slice.");
                    il2cppBytes = machofat.GetMacho(index % 2);
                    il2CppMemory = new MemoryStream(il2cppBytes);
                    if (magic == 0xFEEDFACF)
                        goto case 0xFEEDFACF;
                    else
                        goto case 0xFEEDFACE;
                case 0xFEEDFACF: // 64bit Mach-O
                    il2Cpp = new Macho64(il2CppMemory);
                    break;
                case 0xFEEDFACE: // 32bit Mach-O
                    il2Cpp = new Macho(il2CppMemory);
                    break;
            }
            var version = config.ForceIl2CppVersion ? config.ForceVersion : metadata.Version;
            il2Cpp.SetProperties(version, metadata.metadataUsagesCount);
            Console.WriteLine($"Il2Cpp Version: {il2Cpp.Version}");
            if (config.ForceDump || il2Cpp.CheckDump())
            {
                if (il2Cpp is ElfBase)
                {
                    Console.WriteLine("Detected this may be a dump file.");
                    Console.WriteLine("Proceeding without a dump base address (auto mode).");
                }
                else
                {
                    il2Cpp.IsDumped = true;
                }
            }

            Console.WriteLine("Searching...");
            try
            {
                var flag = il2Cpp.PlusSearch(metadata.methodDefs.Count(x => x.methodIndex >= 0), metadata.typeDefs.Length, metadata.imageDefs.Length);
                if (!flag)
                {
                    flag = il2Cpp.Search();
                }
                if (!flag)
                {
                    flag = il2Cpp.SymbolSearch();
                }
                if (!flag && codeRegistration != 0 && metadataRegistration != 0)
                {
                    Console.WriteLine("Auto mode failed, using manual addresses.");
                    Console.WriteLine($"CodeRegistration: 0x{codeRegistration:X}");
                    Console.WriteLine($"MetadataRegistration: 0x{metadataRegistration:X}");
                    il2Cpp.Init(codeRegistration, metadataRegistration);
                    flag = true;
                }
                if (!flag)
                {
                    Console.WriteLine("ERROR: Can't use auto mode to process file.");
                    Console.WriteLine("Enter CodeRegistration and MetadataRegistration addresses (hex) in the fields above, then try again.");
                    return false;
                }
                if (il2Cpp.Version >= 27 && il2Cpp.IsDumped)
                {
                    var typeDef = metadata.typeDefs[0];
                    var il2CppType = il2Cpp.types[typeDef.byvalTypeIndex];
                    metadata.ImageBase = il2CppType.data.typeHandle - metadata.header.typeDefinitionsOffset;
                }
            }
            catch (Exception e)
            {
                Console.WriteLine(e);
                Console.WriteLine("ERROR: An error occurred while processing.");
                return false;
            }
            return true;
        }

        private static void Dump(Metadata metadata, Il2Cpp il2Cpp, string outputDir, Config config)
        {
            Console.WriteLine("Dumping...");
            var executor = new Il2CppExecutor(metadata, il2Cpp);
            var decompiler = new Il2CppDecompiler(executor);
            decompiler.Decompile(config, outputDir);
            Console.WriteLine("Done!");
            if (config.GenerateStruct)
            {
                Console.WriteLine("Generate struct...");
                var scriptGenerator = new StructGenerator(executor);
                scriptGenerator.WriteScript(outputDir);
                Console.WriteLine("Done!");
            }
            if (config.GenerateDummyDll)
            {
                Console.WriteLine("Generate dummy dll...");
                DummyAssemblyExporter.Export(executor, outputDir, config.DummyDllAddToken);
                Console.WriteLine("Done!");
            }
        }
    }
}
