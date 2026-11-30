using System;
using System.IO;
using System.Text;
using System.Web.Script.Serialization;

namespace DeskOrganizer
{
    public static class JsonFile
    {
        public static T Load<T>(string path, Func<T> fallback) where T : class
        {
            if (!File.Exists(path)) return fallback();
            try
            {
                var value = new JavaScriptSerializer().Deserialize<T>(File.ReadAllText(path, Encoding.UTF8));
                if (value != null) return value;
            }
            catch (Exception) { }
            try { File.Copy(path, path + ".bak", true); } catch (Exception) { }
            return fallback();
        }

        public static void Save(string path, object value)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            var tmp = path + ".tmp";
            File.WriteAllText(tmp, new JavaScriptSerializer().Serialize(value), new UTF8Encoding(false));
            if (File.Exists(path)) File.Replace(tmp, path, null);
            else File.Move(tmp, path);
        }
    }
}
