using System.Text;

namespace ZapretControlApp;

/// <summary>Режим списка lists\ipset-all.txt, как в service.bat: none — заглушка, any — пустой файл (все адреса), loaded — полный список.</summary>
public static class Ipset
{
    public const string None = "none", Any = "any", Loaded = "loaded";
    const string Stub = "203.0.113.113/32";

    static string ListPath(string dir) => Path.Combine(dir, "lists", "ipset-all.txt");
    static string BackupPath(string dir) => ListPath(dir) + ".backup";

    public static string Status(string dir)
    {
        try
        {
            string file = ListPath(dir);
            if (!File.Exists(file)) return None;
            string text = File.ReadAllText(file);
            if (string.IsNullOrWhiteSpace(text)) return Any;
            return text.Contains(Stub, StringComparison.Ordinal) ? None : Loaded;
        }
        catch { return None; }
    }

    /// <summary>Полный список можно вернуть, только если он сохранён рядом (ipset-all.txt.backup) или уже загружен.</summary>
    public static bool CanLoad(string dir) => Status(dir) == Loaded || File.Exists(BackupPath(dir));

    /// <summary>Возвращает текст ошибки или null.</summary>
    public static string Set(string dir, string mode)
    {
        try
        {
            string file = ListPath(dir), backup = BackupPath(dir);
            string current = Status(dir);
            if (current == mode) return null;

            if (mode == Loaded)
            {
                if (!File.Exists(backup)) return "Нет сохранённого полного списка (ipset-all.txt.backup). Обновите Zapret.";
                File.Copy(backup, file, true);
                return null;
            }

            // Полный список сохраняем рядом, чтобы к нему можно было вернуться
            if (current == Loaded) File.Copy(file, backup, true);
            File.WriteAllText(file, mode == Any ? "" : Stub + "\r\n", new UTF8Encoding(false));
            return null;
        }
        catch (Exception ex) { return ex.Message; }
    }
}
