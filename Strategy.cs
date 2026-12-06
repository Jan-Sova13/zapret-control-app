using System.Text;
using System.Text.RegularExpressions;

namespace ZapretControlApp;

/// <summary>Стратегия = bat-файл из папки zapret. Аргументы winws.exe / winws2.exe берём прямо из него.</summary>
public class Strategy
{
    public const string ExeV1 = "winws.exe", ExeV2 = "winws2.exe";

    public string Name;      // имя без .bat
    public string FilePath;  // полный путь к bat
    public string Exe;       // исполняемый файл из bat: winws.exe или winws2.exe
    public string RawArgs;   // всё, что идёт после exe (с переменными %BIN% и т.п.)

    public bool IsV2 => Exe == ExeV2;

    public override string ToString() => Name;

    static readonly Regex VarRx = new Regex("%[A-Za-z_~][A-Za-z0-9_~]*%", RegexOptions.Compiled);
    static readonly Regex ExeRx = new Regex(@"winws2?\.exe", RegexOptions.IgnoreCase | RegexOptions.Compiled);

    public static List<Strategy> LoadAll(string zapretDir)
    {
        var list = new List<Strategy>();
        if (string.IsNullOrWhiteSpace(zapretDir) || !Directory.Exists(zapretDir)) return list;

        foreach (var f in Directory.GetFiles(zapretDir, "*.bat"))
        {
            string fn = Path.GetFileName(f);
            if (fn.StartsWith("service", StringComparison.OrdinalIgnoreCase)) continue;
            var st = Parse(f);
            if (st != null) list.Add(st);
        }
        list.Sort((a, b) => NaturalCompare(a.Name, b.Name));
        return list;
    }

    static Strategy Parse(string file)
    {
        string text;
        try { text = File.ReadAllText(file, Encoding.UTF8); } catch { return null; }

        // Склеиваем строки, оканчивающиеся на ^ (продолжение в bat); пустые строки внутри продолжения cmd пропускает
        var logical = new List<string>();
        var cur = new StringBuilder();
        foreach (var raw in text.Replace("\r", "").Split('\n'))
        {
            string l = raw.TrimEnd();
            if (l.Length == 0 && cur.Length > 0) continue;
            if (l.EndsWith("^"))
            {
                cur.Append(l, 0, l.Length - 1).Append(' ');
            }
            else
            {
                cur.Append(l);
                logical.Add(cur.ToString());
                cur.Clear();
            }
        }
        if (cur.Length > 0) logical.Add(cur.ToString());

        string line = null;
        Match exe = null;
        foreach (var l in logical)
        {
            string t = l.TrimStart();
            if (t.StartsWith("::") || t.StartsWith("rem ", StringComparison.OrdinalIgnoreCase)) continue;
            var m = ExeRx.Match(l);
            if (m.Success) { line = l; exe = m; break; }
        }
        if (line == null) return null;

        string args = line.Substring(exe.Index + exe.Length).TrimStart();
        if (args.StartsWith("\"")) args = args.Substring(1);
        args = Regex.Replace(args, @"\^(.)", "$1");   // ^! -> !, ^^ -> ^ и т.д.
        args = Regex.Replace(args, @"\s+", " ").Trim();
        if (!args.Contains("--")) return null;

        return new Strategy
        {
            Name = Path.GetFileNameWithoutExtension(file), FilePath = file, RawArgs = args,
            Exe = exe.Value.Equals(ExeV2, StringComparison.OrdinalIgnoreCase) ? ExeV2 : ExeV1,
        };
    }

    /// <summary>Режимы YouTube WS из service.bat Zapret 2: действия для ClientHello и дополнительный глобальный аргумент.</summary>
    public static readonly (string Value, string Text, string Actions, string Extra)[] YoutubeWsModes =
    {
        ("disabled", "Выключен", null, null),
        ("ws-fake", "ws-fake", "--lua-desync=fake:blob=gz:tcp_seq=-10000:tcp_ack=-66000:ip_id=zero:repeats=5 --lua-desync=multidisorder:pos=1,midsld:ip_id=zero", "--blob=gz:0x00000000"),
        ("ws-disorder", "ws-disorder (по умолчанию)", "--lua-desync=multidisorder:pos=1,midsld-1:ip_id=zero", null),
        ("ws-disorder2", "ws-disorder2", "--lua-desync=multidisorder:pos=1,sld+2,midsld+2,endhost-3:ip_id=zero", null),
    };

    public const string DefaultYoutubeWs = "ws-disorder";
    public const string DefaultGamePorts = "1024-65535";

    /// <summary>Порты и диапазоны через запятую (80,443,1024-65535), как принимает service.bat. null — формат неверный.</summary>
    public static string NormalizePorts(string text)
    {
        string s = (text ?? "").Replace(" ", "");
        if (s.Length == 0) return null;
        foreach (var item in s.Split(','))
        {
            var m = PortRx.Match(item);
            if (!m.Success) return null;
            int a = int.Parse(m.Groups[1].Value);
            int b = m.Groups[2].Success ? int.Parse(m.Groups[2].Value) : a;
            if (a > 65535 || b > 65535 || a > b) return null;
        }
        return s;
    }

    static readonly Regex PortRx = new Regex(@"^([1-9][0-9]{0,4})(?:-([1-9][0-9]{0,4}))?$", RegexOptions.Compiled);

    /// <summary>Подставляет переменные, как это делает bat. Возвращает готовую командную строку.</summary>
    public string BuildArgs(string zapretDir, string gameMode, string youtubeWs, string tcpPorts, string udpPorts, out string problem)
    {
        string bin = Path.Combine(zapretDir, "bin") + "\\";
        string lists = Path.Combine(zapretDir, "lists") + "\\";
        string lua = Path.Combine(zapretDir, "lua") + "\\";

        // как в service.bat: при выключенном фильтре порт-заглушка 12, общий %GameFilter% берёт диапазон TCP (для udp — UDP)
        string tcp = "12", udp = "12", any = "12";
        tcpPorts = NormalizePorts(tcpPorts) ?? DefaultGamePorts;
        udpPorts = NormalizePorts(udpPorts) ?? DefaultGamePorts;
        switch (gameMode)
        {
            case "all": tcp = tcpPorts; udp = udpPorts; any = tcpPorts; break;
            case "tcp": tcp = tcpPorts; any = tcpPorts; break;
            case "udp": udp = udpPorts; any = udpPorts; break;
        }

        string a = RawArgs;
        if (IsV2)
        {
            var (options, profile) = YoutubeWsArgs(youtubeWs, lua);
            a = a.Replace("%YoutubeWSOptions%", options, StringComparison.OrdinalIgnoreCase);
            a = a.Replace("%YoutubeWSProfile%", profile, StringComparison.OrdinalIgnoreCase);
        }
        a = a.Replace("%BIN%", bin, StringComparison.OrdinalIgnoreCase);
        a = a.Replace("%LISTS%", lists, StringComparison.OrdinalIgnoreCase);
        a = a.Replace("%LUA%", lua, StringComparison.OrdinalIgnoreCase);
        a = a.Replace("%GameFilterTCP%", tcp, StringComparison.OrdinalIgnoreCase);
        a = a.Replace("%GameFilterUDP%", udp, StringComparison.OrdinalIgnoreCase);
        a = a.Replace("%GameFilter%", any, StringComparison.OrdinalIgnoreCase);

        var left = VarRx.Matches(a).Select(m => m.Value).Distinct().ToList();
        problem = left.Count > 0
            ? "В стратегии «" + Name + "» остались неподдерживаемые переменные: " + string.Join(", ", left)
            : null;
        return a;
    }

    /// <summary>Глобальные аргументы и профиль GooglevideoWS по режиму; для выключенного режима обе строки пустые.</summary>
    static (string Options, string Profile) YoutubeWsArgs(string mode, string lua)
    {
        var m = YoutubeWsModes.FirstOrDefault(x => x.Value == mode);
        if (m.Value == null) m = YoutubeWsModes.First(x => x.Value == DefaultYoutubeWs);
        if (m.Actions == null) return ("", "");

        string options = "--wf-tcp-empty=1 --ipcache-hostname=1 --lua-init=@\"" + lua + "wssize-compensate.lua\" --lua-init=@\"" + lua + "wssize-retry.lua\"";
        if (m.Extra != null) options += " " + m.Extra;
        string profile = "--name=GooglevideoWS --filter-tcp=443 --hostlist-domains=googlevideo.com --payload=all --in-range=-s1 " +
                         "--lua-desync=wssize_first_retry --lua-desync=wssize_compensate --in-range=x --lua-desync=wssize:wsize=1:scale=1 " +
                         "--payload=tls_client_hello " + m.Actions + " --new";
        return (options, profile);
    }

    /// <summary>Создаёт пользовательские списки, если их нет (так же, как service.bat) — иначе winws не стартует.</summary>
    public static void EnsureUserLists(string zapretDir)
    {
        try
        {
            string lists = Path.Combine(zapretDir, "lists");
            Directory.CreateDirectory(lists);
            var utf8 = new UTF8Encoding(false);

            string p1 = Path.Combine(lists, "ipset-exclude-user.txt");
            if (!File.Exists(p1)) File.WriteAllText(p1, "203.0.113.113/32\r\n", utf8);

            string p2 = Path.Combine(lists, "list-general-user.txt");
            if (!File.Exists(p2)) File.WriteAllText(p2, "# Never leave this file empty\r\ndomain.example.abc\r\n", utf8);

            string p3 = Path.Combine(lists, "list-exclude-user.txt");
            if (!File.Exists(p3)) File.WriteAllText(p3, "domain.example.abc\r\n", utf8);
        }
        catch { }
    }

    public static bool IsValidZapretDir(string dir)
        => !string.IsNullOrWhiteSpace(dir)
           && (File.Exists(Path.Combine(dir, "bin", ExeV1)) || File.Exists(Path.Combine(dir, "bin", ExeV2)))
           && Directory.Exists(Path.Combine(dir, "lists"));

    public static string ReadVersion(string dir)
    {
        try
        {
            string f = Path.Combine(dir, "service.bat");
            if (!File.Exists(f)) return null;
            var m = Regex.Match(File.ReadAllText(f), "LOCAL_VERSION=([^\"\\r\\n]+)");
            return m.Success ? m.Groups[1].Value.Trim() : null;
        }
        catch { return null; }
    }

    static readonly Regex TokenRx = new Regex(@"\d+|[^\W\d_]+", RegexOptions.Compiled);

    /// <summary>Сравнение по словам и числам: «general (ALT)» идёт перед «general (ALT2)», числа сравниваются как числа.</summary>
    static int NaturalCompare(string a, string b)
    {
        var ta = TokenRx.Matches(a);
        var tb = TokenRx.Matches(b);
        int n = Math.Min(ta.Count, tb.Count);
        for (int i = 0; i < n; i++)
        {
            string x = ta[i].Value, y = tb[i].Value;
            bool nx = char.IsDigit(x[0]), ny = char.IsDigit(y[0]);
            int c;
            if (nx && ny) c = long.TryParse(x, out long lx) && long.TryParse(y, out long ly) ? lx.CompareTo(ly) : string.CompareOrdinal(x, y);
            else if (nx != ny) c = nx ? -1 : 1;
            else c = string.Compare(x, y, StringComparison.OrdinalIgnoreCase);
            if (c != 0) return c;
        }
        int d = ta.Count.CompareTo(tb.Count);
        return d != 0 ? d : string.Compare(a, b, StringComparison.OrdinalIgnoreCase);
    }
}
