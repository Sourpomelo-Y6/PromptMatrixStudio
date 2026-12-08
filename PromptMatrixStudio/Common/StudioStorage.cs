using System;
using System.IO;

namespace PromptMatrixStudio.Common
{
    public static class StudioStorage
    {
#if DEBUG
        public const string Configuration = "Debug";
#else
        public const string Configuration = "Release";
#endif
        public static string DataDirectory => Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "PromptMatrixStudio", Configuration);

        public static string ResolveDataFile(string path)
        {
            var fullPath = Path.GetFullPath(path);
#if DEBUG
            var releaseDirectory = Path.GetFullPath(Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "PromptMatrixStudio", "Release"));
            if (string.Equals(fullPath, releaseDirectory, StringComparison.OrdinalIgnoreCase)
                || fullPath.StartsWith(releaseDirectory + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("Debug版からReleaseデータにはアクセスできません。");
#endif
            return fullPath;
        }
    }
}
