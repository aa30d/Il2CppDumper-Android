using System.IO;

namespace Il2CppDumper
{
    /// <summary>
    /// Android replacement for the WinForms-style Resource1.Designer.cs.
    /// Loads the embedded Il2CppDummyDll.dll used by DummyAssemblyGenerator.
    /// </summary>
    internal static class Resource1
    {
        internal static byte[] Il2CppDummyDll
        {
            get
            {
                using (var stream = typeof(Resource1).Assembly.GetManifestResourceStream("Il2CppDummyDll.dll"))
                using (var ms = new MemoryStream())
                {
                    stream.CopyTo(ms);
                    return ms.ToArray();
                }
            }
        }
    }
}
