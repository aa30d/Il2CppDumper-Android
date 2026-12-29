using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Android.App;
using Android.Content;
using Android.Content.PM;
using Android.OS;
using Android.Views;
using Android.Widget;
using AndroidUri = Android.Net.Uri;
using Typeface = Android.Graphics.Typeface;

namespace Il2CppDumper.Droid
{
    [Activity(Label = "Il2CppDumper", MainLauncher = true, Exported = true)]
    public class MainActivity : Activity
    {
        private const int RequestPickBinary = 1;
        private const int RequestPickMetadata = 2;
        private const int RequestExportZip = 3;
        private const int RequestPickApk = 4;

        private string binaryPath;
        private string metadataPath;
        private string outputDir;

        private Button apkButton;
        private Button installedButton;
        private Button pickBinaryButton;
        private Button pickMetadataButton;
        private Button dumpButton;
        private Button exportButton;
        private EditText codeRegInput;
        private EditText metadataRegInput;
        private CheckBox dummyDllCheck;
        private CheckBox structCheck;
        private TextView logView;
        private ScrollView logScroll;

        protected override void OnCreate(Bundle savedInstanceState)
        {
            base.OnCreate(savedInstanceState);
            BuildUi();
            Console.SetOut(new UiLogWriter(this));
            AppendLog("Il2CppDumper for Android\n");
            AppendLog("Pick an APK / installed app (required files are extracted automatically), or select libil2cpp.so and global-metadata.dat manually, then press Dump.\n\n");
        }

        private void BuildUi()
        {
            var root = new LinearLayout(this) { Orientation = Orientation.Vertical };
            root.SetPadding(Dp(12), Dp(12), Dp(12), Dp(12));

            var sourceRow = new LinearLayout(this) { Orientation = Orientation.Horizontal };
            apkButton = new Button(this) { Text = "APK / XAPK file" };
            apkButton.Click += (s, e) => PickFile(RequestPickApk);
            installedButton = new Button(this) { Text = "Installed app" };
            installedButton.Click += (s, e) => ShowInstalledApps();
            sourceRow.AddView(apkButton, new LinearLayout.LayoutParams(0, ViewGroup.LayoutParams.WrapContent, 1f));
            sourceRow.AddView(installedButton, new LinearLayout.LayoutParams(0, ViewGroup.LayoutParams.WrapContent, 1f));
            root.AddView(sourceRow, MatchWrap());

            pickBinaryButton = new Button(this) { Text = "il2cpp binary (manual)" };
            pickBinaryButton.Click += (s, e) => PickFile(RequestPickBinary);
            root.AddView(pickBinaryButton, MatchWrap());

            pickMetadataButton = new Button(this) { Text = "global-metadata.dat (manual)" };
            pickMetadataButton.Click += (s, e) => PickFile(RequestPickMetadata);
            root.AddView(pickMetadataButton, MatchWrap());

            var advanced = new LinearLayout(this) { Orientation = Orientation.Horizontal };
            codeRegInput = new EditText(this) { Hint = "CodeRegistration (hex, optional)" };
            codeRegInput.SetTextSize(Android.Util.ComplexUnitType.Sp, 12f);
            metadataRegInput = new EditText(this) { Hint = "MetadataRegistration (hex, optional)" };
            metadataRegInput.SetTextSize(Android.Util.ComplexUnitType.Sp, 12f);
            advanced.AddView(codeRegInput, new LinearLayout.LayoutParams(0, ViewGroup.LayoutParams.WrapContent, 1f));
            advanced.AddView(metadataRegInput, new LinearLayout.LayoutParams(0, ViewGroup.LayoutParams.WrapContent, 1f));
            root.AddView(advanced, MatchWrap());

            var options = new LinearLayout(this) { Orientation = Orientation.Horizontal };
            dummyDllCheck = new CheckBox(this) { Text = "Dummy DLLs", Checked = true };
            structCheck = new CheckBox(this) { Text = "Struct scripts", Checked = true };
            options.AddView(dummyDllCheck, new LinearLayout.LayoutParams(0, ViewGroup.LayoutParams.WrapContent, 1f));
            options.AddView(structCheck, new LinearLayout.LayoutParams(0, ViewGroup.LayoutParams.WrapContent, 1f));
            root.AddView(options, MatchWrap());

            dumpButton = new Button(this) { Text = "Dump", Enabled = false };
            dumpButton.Click += async (s, e) => await RunDumpAsync();
            root.AddView(dumpButton, MatchWrap());

            exportButton = new Button(this) { Text = "Export output (.zip)", Enabled = false };
            exportButton.Click += (s, e) => ExportZip();
            root.AddView(exportButton, MatchWrap());

            logView = new TextView(this) { Typeface = Typeface.Monospace };
            logView.SetTextSize(Android.Util.ComplexUnitType.Sp, 12f);
            logView.SetTextIsSelectable(true);
            logScroll = new ScrollView(this);
            logScroll.AddView(logView);
            root.AddView(logScroll, new LinearLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, 0, 1f));

            SetContentView(root);
        }

        private LinearLayout.LayoutParams MatchWrap()
        {
            return new LinearLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.WrapContent);
        }

        private int Dp(int dp)
        {
            return (int)(dp * Resources.DisplayMetrics.Density + 0.5f);
        }

        private void PickFile(int requestCode)
        {
            var intent = new Intent(Intent.ActionOpenDocument);
            intent.AddCategory(Intent.CategoryOpenable);
            intent.SetType("*/*");
            StartActivityForResult(intent, requestCode);
        }

        protected override void OnActivityResult(int requestCode, Result resultCode, Intent data)
        {
            base.OnActivityResult(requestCode, resultCode, data);
            if (resultCode != Result.Ok || data == null || data.Data == null)
            {
                return;
            }
            try
            {
                switch (requestCode)
                {
                    case RequestPickBinary:
                        binaryPath = CopyToCache(data.Data, "il2cpp.bin");
                        pickBinaryButton.Text = "il2cpp binary: " + DisplayName(data.Data);
                        AppendLog($"il2cpp binary selected ({new FileInfo(binaryPath).Length} bytes)\n");
                        break;
                    case RequestPickMetadata:
                        metadataPath = CopyToCache(data.Data, "global-metadata.dat");
                        pickMetadataButton.Text = "metadata: " + DisplayName(data.Data);
                        AppendLog($"global-metadata selected ({new FileInfo(metadataPath).Length} bytes)\n");
                        break;
                    case RequestExportZip:
                        WriteZip(data.Data);
                        break;
                    case RequestPickApk:
                        AppendLog("Copying " + DisplayName(data.Data) + "...\n");
                        var apkPath = CopyToCache(data.Data, "selected.apk");
                        _ = ImportFromApksAsync(new List<string> { apkPath }, DisplayName(data.Data));
                        break;
                }
            }
            catch (Exception ex)
            {
                AppendLog("ERROR: " + ex + "\n");
            }
            dumpButton.Enabled = binaryPath != null && metadataPath != null;
        }

        private string DisplayName(AndroidUri uri)
        {
            var segment = uri.LastPathSegment ?? "file";
            var index = segment.LastIndexOf('/');
            return index >= 0 ? segment.Substring(index + 1) : segment;
        }

        private string CopyToCache(AndroidUri uri, string name)
        {
            var dest = Path.Combine(CacheDir.AbsolutePath, name);
            using (var input = ContentResolver.OpenInputStream(uri))
            using (var output = File.Create(dest))
            {
                input.CopyTo(output);
            }
            return dest;
        }

        private async Task ImportFromApksAsync(List<string> apkPaths, string label)
        {
            apkButton.Enabled = false;
            installedButton.Enabled = false;
            dumpButton.Enabled = false;
            try
            {
                var cacheDir = CacheDir.AbsolutePath;
                var result = await Task.Run(() => ApkImporter.Extract(apkPaths, cacheDir, AppendLog));
                if (result != null)
                {
                    binaryPath = result.SoPath;
                    metadataPath = result.MetadataPath;
                    pickBinaryButton.Text = $"il2cpp binary: libil2cpp.so ({result.SoAbi})";
                    pickMetadataButton.Text = "metadata: global-metadata.dat";
                    AppendLog($"Files extracted from {label}. Ready to dump.\n\n");
                }
                else
                {
                    AppendLog($"Could not auto-extract the required files from {label}.\n\n");
                }
            }
            catch (Exception ex)
            {
                AppendLog("ERROR: " + ex + "\n");
            }
            finally
            {
                apkButton.Enabled = true;
                installedButton.Enabled = true;
                dumpButton.Enabled = binaryPath != null && metadataPath != null;
            }
        }

        private async void ShowInstalledApps()
        {
            installedButton.Enabled = false;
            AppendLog("Loading installed apps...\n");
            try
            {
                var pm = PackageManager;
                var entries = await Task.Run(() =>
                    pm.GetInstalledApplications(PackageInfoFlags.MetaData)
                        .Where(a => (a.Flags & ApplicationInfoFlags.System) == 0 && a.SourceDir != null)
                        .Select(a => new AppEntry
                        {
                            Info = a,
                            Label = a.LoadLabel(pm) ?? a.PackageName
                        })
                        .OrderBy(x => x.Label, StringComparer.OrdinalIgnoreCase)
                        .ToList());
                if (entries.Count == 0)
                {
                    AppendLog("No user apps found (package visibility may be restricted).\n");
                    return;
                }
                var labels = entries.Select(x => $"{x.Label}\n{x.Info.PackageName}").ToArray();
                var builder = new AlertDialog.Builder(this);
                builder.SetTitle("Select installed app");
                builder.SetItems(labels, (s, e) =>
                {
                    var app = entries[e.Which].Info;
                    var paths = new List<string> { app.SourceDir };
                    if (app.SplitSourceDirs != null)
                    {
                        paths.AddRange(app.SplitSourceDirs);
                    }
                    AppendLog($"Selected {entries[e.Which].Label} ({app.PackageName}), {paths.Count} apk file(s).\n");
                    _ = ImportFromApksAsync(paths, entries[e.Which].Label);
                });
                builder.Show();
            }
            catch (Exception ex)
            {
                AppendLog("ERROR: " + ex + "\n");
            }
            finally
            {
                installedButton.Enabled = true;
            }
        }

        private class AppEntry
        {
            public ApplicationInfo Info;
            public string Label;
        }

        private static ulong ParseHex(string text)
        {
            if (string.IsNullOrWhiteSpace(text))
            {
                return 0;
            }
            text = text.Trim();
            if (text.StartsWith("0x", StringComparison.OrdinalIgnoreCase))
            {
                text = text.Substring(2);
            }
            try
            {
                return Convert.ToUInt64(text, 16);
            }
            catch
            {
                return 0;
            }
        }

        private async Task RunDumpAsync()
        {
            dumpButton.Enabled = false;
            exportButton.Enabled = false;
            var config = new Config
            {
                RequireAnyKey = false,
                GenerateDummyDll = dummyDllCheck.Checked,
                GenerateStruct = structCheck.Checked
            };
            var codeReg = ParseHex(codeRegInput.Text);
            var metaReg = ParseHex(metadataRegInput.Text);
            var baseDir = GetExternalFilesDir(null)?.AbsolutePath ?? FilesDir.AbsolutePath;
            var dir = Path.Combine(baseDir, "output_" + DateTime.Now.ToString("yyyyMMdd_HHmmss"));
            Directory.CreateDirectory(dir);
            var il2cppPath = binaryPath;
            var metaPath = metadataPath;

            AppendLog("\n");
            var ok = await Task.Run(() =>
            {
                try
                {
                    return DumpRunner.Run(il2cppPath, metaPath, dir + Path.DirectorySeparatorChar, config, codeReg, metaReg);
                }
                catch (Exception ex)
                {
                    Console.WriteLine(ex);
                    return false;
                }
            });

            if (ok)
            {
                outputDir = dir;
                exportButton.Enabled = true;
                AppendLog("\nOutput saved to:\n" + dir + "\n");
                AppendLog("Use \"Export output\" to save everything as a zip.\n");
            }
            else
            {
                AppendLog("\nDump failed.\n");
            }
            dumpButton.Enabled = true;
        }

        private void ExportZip()
        {
            if (outputDir == null)
            {
                return;
            }
            var intent = new Intent(Intent.ActionCreateDocument);
            intent.AddCategory(Intent.CategoryOpenable);
            intent.SetType("application/zip");
            intent.PutExtra(Intent.ExtraTitle, "il2cppdumper_output.zip");
            StartActivityForResult(intent, RequestExportZip);
        }

        private void WriteZip(AndroidUri target)
        {
            var tmp = Path.Combine(CacheDir.AbsolutePath, "il2cppdumper_output.zip");
            if (File.Exists(tmp))
            {
                File.Delete(tmp);
            }
            ZipFile.CreateFromDirectory(outputDir, tmp);
            using (var src = File.OpenRead(tmp))
            using (var dst = ContentResolver.OpenOutputStream(target))
            {
                src.CopyTo(dst);
            }
            File.Delete(tmp);
            AppendLog("Output zip exported.\n");
            Toast.MakeText(this, "Output exported", ToastLength.Short).Show();
        }

        internal void AppendLog(string text)
        {
            RunOnUiThread(() =>
            {
                logView.Append(text);
                logScroll.Post(() => logScroll.FullScroll(FocusSearchDirection.Down));
            });
        }

        private class UiLogWriter : TextWriter
        {
            private readonly MainActivity activity;
            private readonly StringBuilder buffer = new StringBuilder();

            public UiLogWriter(MainActivity activity)
            {
                this.activity = activity;
            }

            public override Encoding Encoding => Encoding.UTF8;

            public override void Write(char value)
            {
                lock (buffer)
                {
                    buffer.Append(value);
                    if (value == '\n')
                    {
                        activity.AppendLog(buffer.ToString());
                        buffer.Clear();
                    }
                }
            }

            public override void Write(string value)
            {
                if (value == null)
                {
                    return;
                }
                foreach (var c in value)
                {
                    Write(c);
                }
            }
        }
    }
}
