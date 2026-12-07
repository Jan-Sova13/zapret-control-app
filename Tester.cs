using System.Net;
using System.Net.Security;
using System.Security.Authentication;

namespace ZapretControlApp;

/// <summary>Результат проверки адреса. OnlyTls — «1.2» или «1.3», если адрес открылся только по одной версии TLS.</summary>
public readonly record struct CheckItem(Target Target, bool Ok, string OnlyTls = null);

public class TestResult
{
    public string Name;
    public int Ok;
    public int Total;
    public string Note;
    public Strategy Strategy;   // null для строки «без обхода»
    public int Order;
    public List<string> FailedGroups = new List<string>();   // короткие имена сервисов (YT, Disc…)
    public List<string> FailedCustom = new List<string>();   // свои домены, которые не открылись
    public List<string> OnlyTls12 = new List<string>();      // сервисы и домены, открывшиеся только по TLS 1.2
    public List<string> OnlyTls13 = new List<string>();      // и только по TLS 1.3
}

/// <summary>Один адрес для проверки. Group — короткое имя сервиса или null для своего домена.</summary>
public class Target
{
    public string Domain;
    public string Group;
}

public static class TestTargets
{
    public class Service
    {
        public string Name, Short;
        public string[] Domains;
    }

    public static readonly Service[] Services =
    {
        new Service { Name = "YouTube",   Short = "YT",   Domains = new[] { "www.youtube.com", "youtubei.googleapis.com" } },
        new Service { Name = "Discord",   Short = "Disc", Domains = new[] { "discord.com", "gateway.discord.gg", "cdn.discordapp.com", "media.discordapp.net" } },
        new Service { Name = "Cloudflare", Short = "CF", Domains = new[] { "cloudflare-ech.com", "cloudflareinsights.com", "cloudflarestream.com" } },
    };

    public static string[] ServiceNames => Services.Select(s => s.Name).ToArray();

    const string YoutubeShort = "YT", YoutubeVideoHost = "redirector.googlevideo.com";

    /// <summary>Адреса сервиса для проверки. При активном YouTube WS к YouTube добавляется узел googlevideo: видеопоток идёт через него, а не через сайт.</summary>
    public static IEnumerable<string> DomainsFor(Service svc, bool youtubeWs)
        => youtubeWs && svc.Short == YoutubeShort ? svc.Domains.Append(YoutubeVideoHost) : svc.Domains;
}

public static class Tester
{
    /// <summary>SChannel поддерживает TLS 1.3 только в Windows 11 и новее; раньше раздельная проверка версий бессмысленна.</summary>
    static readonly bool Tls13Supported = Environment.OSVersion.Version.Build >= 22000;

    static HttpClient NewClient(SslProtocols protocols)
    {
        var handler = new SocketsHttpHandler
        {
            UseProxy = false,
            ConnectTimeout = TimeSpan.FromSeconds(4),
            AutomaticDecompression = DecompressionMethods.All,
            PooledConnectionLifetime = TimeSpan.FromSeconds(1),
        };
        if (protocols != SslProtocols.None) handler.SslOptions = new SslClientAuthenticationOptions { EnabledSslProtocols = protocols };
        var http = new HttpClient(handler) { Timeout = TimeSpan.FromSeconds(7) };
        http.DefaultRequestHeaders.UserAgent.ParseAdd("Mozilla/5.0 (Windows NT 10.0; Win64; x64) ZapretControlApp/1.1");
        return http;
    }

    /// <summary>Пробует открыть https://домен/ и прочитать до 32 КБ ответа. Любой HTTP-ответ считается успехом:
    /// важно, что соединение не оборвано и данные идут (именно так DPI обычно «душит» сайты).
    /// При splitTls адрес проверяется отдельно по TLS 1.2 и 1.3: достаточно любой из версий, а если открылась только одна — это отмечается в OnlyTls.</summary>
    public static async Task<List<CheckItem>> Check(IEnumerable<Target> targets, CancellationToken ct, bool splitTls = false)
    {
        var list = targets.ToList();
        var res = new List<CheckItem>(list.Count);

        if (!splitTls || !Tls13Supported)
        {
            using var http = NewClient(SslProtocols.None);
            var oks = await Task.WhenAll(list.Select(t => CheckOne(http, t.Domain, ct)));
            for (int i = 0; i < list.Count; i++) res.Add(new CheckItem(list[i], oks[i]));
            return res;
        }

        using var h12 = NewClient(SslProtocols.Tls12);
        using var h13 = NewClient(SslProtocols.Tls13);
        var t12 = Task.WhenAll(list.Select(t => CheckOne(h12, t.Domain, ct)));
        var t13 = Task.WhenAll(list.Select(t => CheckOne(h13, t.Domain, ct)));
        await Task.WhenAll(t12, t13);
        for (int i = 0; i < list.Count; i++)
        {
            bool a = t12.Result[i], b = t13.Result[i];
            res.Add(new CheckItem(list[i], a || b, a && b ? null : (a ? "1.2" : (b ? "1.3" : null))));
        }
        return res;
    }

    static async Task<bool> CheckOne(HttpClient http, string domain, CancellationToken ct)
    {
        try
        {
            using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            cts.CancelAfter(TimeSpan.FromSeconds(6));
            using var resp = await http.GetAsync("https://" + domain + "/", HttpCompletionOption.ResponseHeadersRead, cts.Token);
            using var stream = await resp.Content.ReadAsStreamAsync(cts.Token);
            var buf = new byte[8192];
            int total = 0, n;
            while (total < 32768 && (n = await stream.ReadAsync(buf, 0, buf.Length, cts.Token)) > 0) total += n;
            return true;
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch
        {
            return false;
        }
    }
}
