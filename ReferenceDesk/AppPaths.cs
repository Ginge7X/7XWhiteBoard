using System.IO;
namespace ReferenceDesk;
internal static class AppPaths
{
    // Remain beside the distributed EXE even when the WPF runtime is extracted.
    public static string BaseDirectory => Path.GetDirectoryName(Environment.ProcessPath) ?? AppContext.BaseDirectory;
}
