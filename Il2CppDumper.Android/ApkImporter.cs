using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;

namespace Il2CppDumper.Droid
{
    public class ApkImportResult
    {
        public string SoPath;
        public string MetadataPath;
        public string SoAbi;
    }

    /// <summary>
    /// Scans one or more APK files (including split APKs and nested APKs inside
    /// XAPK/APKS/ZIP bundles) for libil2cpp.so and global-metadata.dat.
    /// </summary>
    public static class ApkImporter
    {
        private static readonly string[] AbiPriority = { "arm64-v8a", "armeabi-v7a", "x86_64", "x86" };

        public static ApkImportResult Extract(IEnumerable<string> apkPaths, string cacheDir, Action<string> log)
        {
            var soOut = Path.Combine(cacheDir, "il2cpp.bin");
            var mdOut = Path.Combine(cacheDir, "global-metadata.dat");
            var bestRank = int.MaxValue;
            string bestAbi = null;
            var foundMetadata = false;
            var tempFiles = new List<string>();
            var queue = new Queue<string>(apkPaths);
            try
            {
                while (queue.Count > 0)
                {
                    var apk = queue.Dequeue();
                    log?.Invoke($"Scanning {Path.GetFileName(apk)}...\n");
                    ZipArchive zip;
                    try
                    {
                        zip = ZipFile.OpenRead(apk);
                    }
                    catch (Exception ex)
                    {
                        log?.Invoke($"  Cannot open {Path.GetFileName(apk)}: {ex.Message}\n");
                        continue;
                    }
                    using (zip)
                    {
                        foreach (var entry in zip.Entries)
                        {
                            var name = entry.FullName.Replace('\\', '/');
                            if (name.EndsWith("libil2cpp.so", StringComparison.OrdinalIgnoreCase))
                            {
                                var abi = GetAbi(name, apk);
                                var rank = Rank(abi);
                                if (rank < bestRank)
                                {
                                    entry.ExtractToFile(soOut, true);
                                    bestRank = rank;
                                    bestAbi = abi;
                                    log?.Invoke($"  Found libil2cpp.so ({abi}, {entry.Length} bytes)\n");
                                }
                            }
                            else if (name.EndsWith("global-metadata.dat", StringComparison.OrdinalIgnoreCase))
                            {
                                if (!foundMetadata)
                                {
                                    entry.ExtractToFile(mdOut, true);
                                    foundMetadata = true;
                                    log?.Invoke($"  Found global-metadata.dat ({entry.Length} bytes)\n");
                                }
                            }
                            else if (name.EndsWith(".apk", StringComparison.OrdinalIgnoreCase))
                            {
                                // Nested APK (XAPK / .apks bundle) - extract and scan it too.
                                var tmp = Path.Combine(cacheDir, $"nested_{tempFiles.Count}.apk");
                                entry.ExtractToFile(tmp, true);
                                tempFiles.Add(tmp);
                                queue.Enqueue(tmp);
                            }
                        }
                    }
                }
            }
            finally
            {
                foreach (var tmp in tempFiles)
                {
                    try { File.Delete(tmp); } catch { /* ignore */ }
                }
            }

            if (bestAbi == null || !foundMetadata)
            {
                if (bestAbi == null)
                {
                    log?.Invoke("ERROR: libil2cpp.so not found. This app may not use IL2CPP, or its native libraries are not in the selected file.\n");
                }
                if (!foundMetadata)
                {
                    log?.Invoke("ERROR: global-metadata.dat not found. It may be encrypted, renamed or stored outside the APK (e.g. OBB).\n");
                }
                return null;
            }
            return new ApkImportResult
            {
                SoPath = soOut,
                MetadataPath = mdOut,
                SoAbi = bestAbi
            };
        }

        private static string GetAbi(string entryName, string apkPath)
        {
            // Standard layout: lib/<abi>/libil2cpp.so
            var parts = entryName.Split('/');
            if (parts.Length >= 2)
            {
                var dir = parts[parts.Length - 2];
                foreach (var abi in AbiPriority)
                {
                    if (string.Equals(dir, abi, StringComparison.OrdinalIgnoreCase))
                    {
                        return abi;
                    }
                }
            }
            // Split APK naming: split_config.arm64_v8a.apk etc.
            var file = Path.GetFileName(apkPath).ToLowerInvariant();
            foreach (var abi in AbiPriority)
            {
                if (file.Contains(abi.Replace('-', '_')) || file.Contains(abi))
                {
                    return abi;
                }
            }
            return "unknown";
        }

        private static int Rank(string abi)
        {
            var index = Array.IndexOf(AbiPriority, abi);
            return index < 0 ? AbiPriority.Length : index;
        }
    }
}
