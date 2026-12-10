using System.IO;
using System.Text;

namespace GTWLevelEditor
{
    /// <summary>
    /// Writes files so a crash or a full disk part way through never leaves a broken one: the text goes to a
    /// temporary file first, which then takes the old file's place in one step. The old version is kept as
    /// a .bak beside it.
    /// </summary>
    public static class SafeFile
    {
        public static void WriteAllText(string path, string text, bool keepBackup = true)
        {
            var dir = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
            string tmp = path + ".tmp";
            File.WriteAllText(tmp, text, new UTF8Encoding(false));
            if (File.Exists(path))
            {
                string bak = path + ".bak";
                if (keepBackup) File.Replace(tmp, path, bak, true);
                else { File.Delete(path); File.Move(tmp, path); }
            }
            else File.Move(tmp, path);
        }
    }
}
