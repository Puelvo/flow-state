using System.IO;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace FlowState;

// Bu cihazın senkron durumu (data.json'dan ayrı; cihaza özel).
public class SyncConfig
{
    public string Email { get; set; } = "";
    public string UserId { get; set; } = "";
    public string RefreshTokenProtected { get; set; } = ""; // DPAPI ile şifreli, base64
    public string PullCoursesAt { get; set; } = "1970-01-01T00:00:00+00:00"; // sunucunun synced_at değeri
    public string PullSessionsAt { get; set; } = "1970-01-01T00:00:00+00:00";
    public string PullAnimalsAt { get; set; } = "1970-01-01T00:00:00+00:00";
    public string PullNamesAt { get; set; } = "1970-01-01T00:00:00+00:00";
    public DateTime LastPushedUtc { get; set; } = DateTime.MinValue;
}

/// <summary>Oturum anahtarını platforma uygun korur (Windows: DPAPI, Android: uygulamaya özel alan).</summary>
public interface ISecretCodec
{
    string Protect(string plain);
    string Unprotect(string stored);
}

/// <summary>Sosyal RPC hatası; Message sunucudaki hata kodudur (örn. "username_taken").</summary>
public sealed class SocialException : Exception
{
    public SocialException(string code) : base(code) { }
}

/// <summary>
/// Yerel-öncelikli senkron: uygulama her zaman yerel veriyle çalışır; bu servis arka planda
/// (çek → birleştir → gönder) yapar. Çakışmada kayıt başına "son yazan kazanır" (UpdatedAt).
/// </summary>
public sealed class SyncService
{
    const string BaseUrl = "https://lopwfjomaycoitgwwrwt.supabase.co";
    const string ApiKey = "sb_publishable_VmAehDrlNceCNp-P8QptVQ_Q-qkEZ1P"; // herkese açık anahtar; koruma RLS ile

    static string Dir => Store.Dir;
    static string CfgPath => Path.Combine(Dir, "sync.json");
    static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(20) };

    readonly AppData data;
    readonly SynchronizationContext ui;
    readonly ISecretCodec codec;
    readonly Action onDataChanged;            // UI thread: yerel veri senkronla değişti
    readonly Func<string, bool> courseInUse;  // UI thread: çalışan seans bu dersi kullanıyor mu
    readonly Func<LiveState, bool>? onRemoteLive; // UI thread: başka cihazın canlı seansı geldi; uygulandıysa true
    readonly SemaphoreSlim gate = new(1, 1);
    readonly Timer debounce;
    readonly Timer poll;

    SyncConfig cfg = new();
    string accessToken = "";
    DateTime accessExpiresUtc = DateTime.MinValue;

    public string Status { get; private set; } = "Giriş yapılmadı";
    public bool SignedIn => cfg.RefreshTokenProtected.Length > 0;
    public string Email => cfg.Email;
    public event Action? StatusChanged;

    public SyncService(AppData data, SynchronizationContext ui, ISecretCodec codec,
                       Action onDataChanged, Func<string, bool> courseInUse, Func<LiveState, bool>? onRemoteLive = null)
    {
        this.onRemoteLive = onRemoteLive;
        this.data = data; this.ui = ui; this.codec = codec;
        this.onDataChanged = onDataChanged; this.courseInUse = courseInUse;
        LoadConfig();
        debounce = new Timer(_ => _ = SyncAsync(), null, Timeout.Infinite, Timeout.Infinite);
        poll = new Timer(_ => _ = SyncAsync(), null, Timeout.Infinite, Timeout.Infinite);
        if (SignedIn)
        {
            SetStatus("Senkron bekleniyor…");
            StartPolling();
            _ = SyncAsync();
        }
    }

    void StartPolling()
    {
        poll.Change(TimeSpan.FromSeconds(30), TimeSpan.FromSeconds(30));
        livePoll ??= new Timer(_ => _ = RunLiveAsync(), null, Timeout.Infinite, Timeout.Infinite);
        livePoll.Change(TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(5)); // canlı seans: hafif tek satırlık sorgu
    }

    Task<T> OnUi<T>(Func<T> f)
    {
        var tcs = new TaskCompletionSource<T>();
        ui.Post(_ => { try { tcs.SetResult(f()); } catch (Exception e) { tcs.SetException(e); } }, null);
        return tcs.Task;
    }
    Task OnUi(Action a) => OnUi<object?>(() => { a(); return null; });

    /// <summary>Yerel veri değişti: kısa bir bekleme sonrası (kullanımı bölmeden) gönder.</summary>
    public void MarkDirty()
    {
        if (!SignedIn) return;
        debounce.Change(TimeSpan.FromSeconds(3), Timeout.InfiniteTimeSpan);
    }

    // ---------- hesap ----------

    public Task<string?> SignInAsync(string email, string password) => AuthAsync("token?grant_type=password", email, password);
    public Task<string?> SignUpAsync(string email, string password) => AuthAsync("signup", email, password);

    async Task<string?> AuthAsync(string path, string email, string password)
    {
        try
        {
            var body = new JsonObject { ["email"] = email.Trim(), ["password"] = password };
            using var req = new HttpRequestMessage(HttpMethod.Post, $"{BaseUrl}/auth/v1/{path}")
            { Content = new StringContent(body.ToJsonString(), Encoding.UTF8, "application/json") };
            req.Headers.Add("apikey", ApiKey);
            using var res = await Http.SendAsync(req);
            var json = await res.Content.ReadAsStringAsync();
            var node = JsonNode.Parse(json) as JsonObject;
            if (!res.IsSuccessStatusCode)
                return TranslateAuthError(node?["msg"]?.ToString() ?? node?["error_description"]?.ToString() ?? node?["message"]?.ToString() ?? json);
            if (node?["access_token"] is null)
                return "Kayıt oluşturuldu ama e-posta doğrulaması gerekiyor. Mailini onaylayıp giriş yap.";

            var newUser = node["user"]?["id"]?.ToString() ?? "";
            if (cfg.UserId != newUser) cfg = new SyncConfig(); // farklı hesap: senkron izlerini sıfırla
            cfg.Email = email.Trim();
            cfg.UserId = newUser;
            ApplyTokens(node);
            SaveConfig();
            StartPolling();
            SetStatus("Giriş yapıldı, senkronlanıyor…");
            _ = SyncAsync();
            return null;
        }
        catch (Exception ex) { return "Bağlanılamadı: " + ex.Message; }
    }

    /// <summary>
    /// Açık oturumun şifresini değiştirir. Hata yoksa Error null. Supabase ek doğrulama isterse NeedsCode true döner ve
    /// e-postaya kod gönderilir; kodla yeniden çağrılır.
    /// </summary>
    public async Task<(string? Error, bool NeedsCode)> ChangePasswordAsync(string password, string code = "")
    {
        try
        {
            if (!SignedIn) return ("Önce giriş yap.", false);
            if (!await EnsureTokenAsync()) return (SignedIn ? "Bağlantı yok, sonra tekrar dene." : "Oturum süresi dolmuş, yeniden giriş yapman gerekiyor.", false);
            var body = new JsonObject { ["password"] = password };
            if (code.Length > 0) body["nonce"] = code;
            var (ok, err, kind) = await AuthCallAsync(HttpMethod.Put, "user", body);
            if (ok) return (null, false);
            if (kind == "reauthentication_needed")
            {
                var (sent, sendErr, _) = await AuthCallAsync(HttpMethod.Get, "reauthenticate", null);
                return sent ? ("Güvenlik için e-postana bir kod gönderdik. Kodu yazıp yeniden kaydet.", true) : (TranslateAuthError(sendErr), false);
            }
            if (kind is "reauthentication_not_valid" or "otp_expired") return ("Kod hatalı ya da süresi dolmuş.", true);
            return (TranslateAuthError(err), false);
        }
        catch (Exception ex) { return ("Bağlanılamadı: " + ex.Message, false); }
    }

    /// <summary>Oturumla bir kimlik isteği yapar; gövde ve yanıt kaydedilmez.</summary>
    async Task<(bool Ok, string Error, string Kind)> AuthCallAsync(HttpMethod method, string path, JsonObject? body)
    {
        using var req = new HttpRequestMessage(method, $"{BaseUrl}/auth/v1/{path}");
        if (body != null) req.Content = new StringContent(body.ToJsonString(), Encoding.UTF8, "application/json");
        req.Headers.Add("apikey", ApiKey);
        req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        using var res = await Http.SendAsync(req);
        if (res.IsSuccessStatusCode) return (true, "", "");
        JsonObject? o = null;
        try { o = JsonNode.Parse(await res.Content.ReadAsStringAsync()) as JsonObject; } catch { }
        return (false, o?["msg"]?.ToString() ?? o?["message"]?.ToString() ?? $"Sunucu hatası ({(int)res.StatusCode}).", o?["error_code"]?.ToString() ?? "");
    }

    static string TranslateAuthError(string m)
    {
        if (m.Contains("different from the old", StringComparison.OrdinalIgnoreCase)) return "Yeni şifre eskisiyle aynı olamaz.";
        if (m.Contains("weak", StringComparison.OrdinalIgnoreCase)) return "Şifre çok zayıf. Daha uzun ya da daha karışık bir şifre seç.";
        if (m.Contains("Invalid login", StringComparison.OrdinalIgnoreCase)) return "E-posta veya şifre hatalı.";
        if (m.Contains("already", StringComparison.OrdinalIgnoreCase)) return "Bu e-posta zaten kayıtlı. Giriş yapmayı dene.";
        if (m.Contains("at least", StringComparison.OrdinalIgnoreCase)) return "Şifre en az 6 karakter olmalı.";
        if (m.Contains("valid email", StringComparison.OrdinalIgnoreCase) || m.Contains("invalid format", StringComparison.OrdinalIgnoreCase)) return "Geçerli bir e-posta gir.";
        if (m.Contains("rate limit", StringComparison.OrdinalIgnoreCase)) return "Çok fazla deneme. Biraz bekleyip tekrar dene.";
        return m;
    }

    public void SignOut()
    {
        poll.Change(Timeout.Infinite, Timeout.Infinite); debounce.Change(Timeout.Infinite, Timeout.Infinite); livePoll?.Change(Timeout.Infinite, Timeout.Infinite);
        cfg = new SyncConfig(); accessToken = ""; accessExpiresUtc = DateTime.MinValue;
        try { File.Delete(CfgPath); } catch { }
        SetStatus("Giriş yapılmadı");
    }

    void ApplyTokens(JsonObject node)
    {
        accessToken = node["access_token"]!.ToString();
        int exp = node["expires_in"]?.GetValue<int>() ?? 3600;
        accessExpiresUtc = DateTime.UtcNow.AddSeconds(exp - 60);
        if (node["refresh_token"]?.ToString() is { Length: > 0 } rt)
            cfg.RefreshTokenProtected = codec.Protect(rt);
    }

    async Task<bool> EnsureTokenAsync()
    {
        if (accessToken.Length > 0 && DateTime.UtcNow < accessExpiresUtc) return true;
        string rt;
        try { rt = codec.Unprotect(cfg.RefreshTokenProtected); }
        catch { SignOut(); return false; }

        var body = new JsonObject { ["refresh_token"] = rt };
        using var req = new HttpRequestMessage(HttpMethod.Post, $"{BaseUrl}/auth/v1/token?grant_type=refresh_token")
        { Content = new StringContent(body.ToJsonString(), Encoding.UTF8, "application/json") };
        req.Headers.Add("apikey", ApiKey);
        using var res = await Http.SendAsync(req);
        if (!res.IsSuccessStatusCode)
        {
            if ((int)res.StatusCode is 400 or 401 or 403) { SignOut(); SetStatus("Oturum süresi doldu, yeniden giriş yap."); }
            return false;
        }
        ApplyTokens((JsonObject)JsonNode.Parse(await res.Content.ReadAsStringAsync())!);
        SaveConfig();
        return true;
    }

    // ---------- senkron ----------

    public async Task SyncAsync()
    {
        if (!SignedIn || !await gate.WaitAsync(0)) return;
        try
        {
            SetStatus("Senkronlanıyor…");
            if (!await EnsureTokenAsync()) { if (SignedIn) SetStatus("Bağlantı yok, sonra tekrar denenecek"); return; }

            // 1) çek ve birleştir
            bool changed = false;
            var rows = await PullAsync("courses", cfg.PullCoursesAt);
            if (rows.items.Count > 0) { changed |= await OnUi(() => ApplyCourses(rows.items)); cfg.PullCoursesAt = rows.last; }
            var srows = await PullAsync("sessions", cfg.PullSessionsAt);
            if (srows.items.Count > 0) { changed |= await OnUi(() => ApplySessions(srows.items)); cfg.PullSessionsAt = srows.last; }
            var arows = await PullAsync("owned_animals", cfg.PullAnimalsAt);
            if (arows.items.Count > 0) { changed |= await OnUi(() => ApplyAnimals(arows.items)); cfg.PullAnimalsAt = arows.last; }
            changed |= await OnUi(MergeDuplicateCourses); // aynı adlı dersleri tek derse indir
            changed |= await PullNamesAsync();
            if (changed) await OnUi(onDataChanged);

            // 2) gönder (yerelde değişenler)
            var startedUtc = DateTime.UtcNow;
            var (courses, sessions, tombC, tombS) = await OnUi(() => Snapshot(cfg.LastPushedUtc));
            var animals = await OnUi(() => SnapshotAnimals(cfg.LastPushedUtc));
            await PushUpsertAsync("courses", courses);
            await PushUpsertAsync("sessions", sessions);
            await PushUpsertAsync("owned_animals", animals, "user_id,animal_id");
            await PushDeletesAsync("courses", tombC);
            await PushDeletesAsync("sessions", tombS);
            await PushNamesAsync(cfg.LastPushedUtc);
            cfg.LastPushedUtc = startedUtc;
            SaveConfig();
            SetStatus($"Senkron tamam · {DateTime.Now:HH:mm:ss}");
            await RunLiveAsync();
        }
        catch (Exception ex) { SetStatus("Çevrimdışı / hata: " + ex.Message); }
        finally { gate.Release(); }
    }

    static DateTime U(DateTime d) => d.ToUniversalTime();
    static string Iso(DateTime d) => U(d).ToString("o");

    (List<JsonObject>, List<JsonObject>, List<string>, List<string>) Snapshot(DateTime since)
    {
        var uid = cfg.UserId;
        var c = data.Courses.Where(x => U(x.UpdatedAt) > since).Select(x => new JsonObject
        {
            ["user_id"] = uid, ["id"] = x.Id, ["name"] = x.Name, ["color"] = x.Color,
            ["updated_at"] = Iso(x.UpdatedAt), ["deleted"] = false
        }).ToList();
        var s = data.Sessions.Where(x => U(x.UpdatedAt) > since).Select(x => new JsonObject
        {
            ["user_id"] = uid, ["id"] = x.Id, ["course_id"] = x.CourseId, ["started_at"] = Iso(x.Start),
            ["seconds"] = x.Seconds, ["updated_at"] = Iso(x.UpdatedAt), ["deleted"] = false
        }).ToList();
        var tc = data.Tombstones.Where(t => t.Kind == "course" && U(t.DeletedAt) > since).Select(t => t.Id).ToList();
        var ts = data.Tombstones.Where(t => t.Kind == "session" && U(t.DeletedAt) > since).Select(t => t.Id).ToList();
        return (c, s, tc, ts);
    }

    List<JsonObject> SnapshotAnimals(DateTime since) =>
        data.OwnedAnimals.Where(x => U(x.UpdatedAt) > since).Select(x => new JsonObject
        {
            ["user_id"] = cfg.UserId, ["animal_id"] = x.AnimalId, ["price"] = x.Price,
            ["bought_at"] = Iso(x.BoughtAt), ["updated_at"] = Iso(x.UpdatedAt), ["deleted"] = false
        }).ToList();

    /// <summary>
    /// Satın alımlar kalıcıdır: uzakta olup yerelde olmayan eklenir. Aynı hayvan iki cihazda ayrı
    /// alındıysa önce alınan (fiyatıyla) kalır; böylece her cihaz aynı bakiyeyi hesaplar.
    /// </summary>
    bool ApplyAnimals(List<JsonObject> rows)
    {
        bool changed = false;
        foreach (var r in rows)
        {
            if (r["deleted"]!.GetValue<bool>()) continue;
            var id = r["animal_id"]!.ToString();
            var bought = ParseUtc(r["bought_at"]!.ToString());
            int price = r["price"]!.GetValue<int>();
            var local = data.OwnedAnimals.FirstOrDefault(o => o.AnimalId == id);
            if (local == null)
            {
                data.OwnedAnimals.Add(new OwnedAnimal { AnimalId = id, Price = price, BoughtAt = bought, UpdatedAt = ParseUtc(r["updated_at"]!.ToString()) });
                changed = true;
            }
            else if (bought < U(local.BoughtAt))
            {
                local.Price = price; local.BoughtAt = bought; local.UpdatedAt = DateTime.UtcNow;
                changed = true;
            }
            else if (U(local.BoughtAt) < bought)
                local.UpdatedAt = DateTime.UtcNow; // yerel daha önce alınmış: buluttakini düzeltmek için yeniden gönder
        }
        return changed;
    }

    // ---------- hayvan isimleri ----------
    // Kayıt başına "son yazan kazanır". Boş ad = ilk ada dönüldü (bu da diğer cihazlara yansır).
    // animal_names tablosu henüz kurulmadıysa isim senkronu sessizce atlanır, ana senkron etkilenmez.

    bool namesMissing;

    async Task<bool> PullNamesAsync()
    {
        if (namesMissing) return false;
        try
        {
            var rows = await PullAsync("animal_names", cfg.PullNamesAt);
            if (rows.items.Count == 0) return false;
            bool changed = await OnUi(() => ApplyNames(rows.items));
            cfg.PullNamesAt = rows.last;
            if (changed) await OnUi(() => Store.Save(data));
            return changed;
        }
        catch (HttpRequestException ex) when (IsMissingTable(ex)) { namesMissing = true; return false; }
    }

    async Task PushNamesAsync(DateTime since)
    {
        if (namesMissing) return;
        var names = await OnUi(() => SnapshotNames(since));
        try { await PushUpsertAsync("animal_names", names, "user_id,animal_key"); }
        catch (HttpRequestException ex) when (IsMissingTable(ex)) { namesMissing = true; }
    }

    static bool IsMissingTable(HttpRequestException ex) =>
        ex.Message.StartsWith("404") || ex.Message.Contains("PGRST205") || ex.Message.Contains("42P01");

    List<JsonObject> SnapshotNames(DateTime since)
    {
        // Eski sürümden kalan isimlerin zaman damgası yok: bir kez damgalayıp gönder.
        bool stamped = false;
        foreach (var key in data.AnimalNames.Keys.Where(k => !data.AnimalNamesUpdated.ContainsKey(k)).ToList())
        { data.AnimalNamesUpdated[key] = DateTime.UtcNow; stamped = true; }
        if (stamped) Store.Save(data);

        return data.AnimalNamesUpdated.Where(x => U(x.Value) > since).Select(x => new JsonObject
        {
            ["user_id"] = cfg.UserId, ["animal_key"] = x.Key, ["name"] = data.AnimalNames.GetValueOrDefault(x.Key) ?? "",
            ["updated_at"] = Iso(x.Value)
        }).ToList();
    }

    bool ApplyNames(List<JsonObject> rows)
    {
        bool changed = false;
        foreach (var r in rows)
        {
            var key = r["animal_key"]!.ToString();
            var upd = ParseUtc(r["updated_at"]!.ToString());
            if (data.AnimalNamesUpdated.TryGetValue(key, out var mine) && U(mine) >= upd) continue; // yerel daha yeni
            var name = r["name"]?.ToString().Trim() ?? "";
            if (name.Length == 0) data.AnimalNames.Remove(key); else data.AnimalNames[key] = name;
            data.AnimalNamesUpdated[key] = upd;
            changed = true;
        }
        return changed;
    }

    async Task<(List<JsonObject> items, string last)> PullAsync(string table, string since)
    {
        var all = new List<JsonObject>();
        string last = since;
        while (true)
        {
            var url = $"{BaseUrl}/rest/v1/{table}?select=*&synced_at=gt.{Uri.EscapeDataString(last)}&order=synced_at.asc&limit=1000";
            var arr = JsonNode.Parse(await SendAsync(HttpMethod.Get, url, null))!.AsArray();
            foreach (var n in arr) all.Add((JsonObject)n!);
            if (arr.Count > 0) last = arr[^1]!["synced_at"]!.ToString();
            if (arr.Count < 1000) break;
        }
        return (all, last);
    }

    async Task PushUpsertAsync(string table, List<JsonObject> items, string conflict = "user_id,id")
    {
        for (int i = 0; i < items.Count; i += 500)
        {
            var chunk = new JsonArray(items.Skip(i).Take(500).Select(x => (JsonNode)JsonNode.Parse(x.ToJsonString())!).ToArray());
            await SendAsync(HttpMethod.Post, $"{BaseUrl}/rest/v1/{table}?on_conflict={conflict}", chunk.ToJsonString(),
                "resolution=merge-duplicates,return=minimal");
        }
    }

    async Task PushDeletesAsync(string table, List<string> ids)
    {
        for (int i = 0; i < ids.Count; i += 100)
        {
            var list = string.Join(",", ids.Skip(i).Take(100));
            var body = new JsonObject { ["deleted"] = true, ["updated_at"] = Iso(DateTime.UtcNow) };
            await SendAsync(new HttpMethod("PATCH"), $"{BaseUrl}/rest/v1/{table}?id=in.({list})", body.ToJsonString(), "return=minimal");
        }
    }

    async Task<string> SendAsync(HttpMethod method, string url, string? body, string? prefer = null)
    {
        using var req = new HttpRequestMessage(method, url);
        req.Headers.Add("apikey", ApiKey);
        req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        if (prefer != null) req.Headers.Add("Prefer", prefer);
        if (body != null) req.Content = new StringContent(body, Encoding.UTF8, "application/json");
        using var res = await Http.SendAsync(req);
        var text = await res.Content.ReadAsStringAsync();
        if (!res.IsSuccessStatusCode) throw new HttpRequestException($"{(int)res.StatusCode}: {text}");
        return text;
    }

    // ---------- birleştirme (UI thread) ----------

    static DateTime ParseUtc(string s) => DateTimeOffset.Parse(s, System.Globalization.CultureInfo.InvariantCulture).UtcDateTime;

    bool ApplyCourses(List<JsonObject> rows)
    {
        bool changed = false;
        foreach (var r in rows)
        {
            var id = r["id"]!.ToString();
            var upd = ParseUtc(r["updated_at"]!.ToString());
            var local = data.Courses.FirstOrDefault(c => c.Id == id);
            var tomb = data.Tombstones.FirstOrDefault(t => t.Kind == "course" && t.Id == id);
            if (tomb != null)
            {
                if (U(tomb.DeletedAt) >= upd) continue; // yerel silme daha yeni; gönderimde buluta yansır
                data.Tombstones.Remove(tomb);          // uzak güncelleme daha yeni: geri getir
            }
            if (r["deleted"]!.GetValue<bool>())
            {
                if (local != null && !courseInUse(id))
                {
                    // Başka cihaz bunu aynı adlı derse birleştirdiyse yerel seanslar kaybolmasın, taşınsın.
                    var twin = data.Courses.FirstOrDefault(c => c.Id != id && SameName(c, local));
                    if (twin != null)
                        foreach (var s in data.Sessions.Where(s => s.CourseId == id))
                        { s.CourseId = twin.Id; s.UpdatedAt = DateTime.UtcNow; }
                    data.Sessions.RemoveAll(s => s.CourseId == id);
                    data.Courses.Remove(local);
                    changed = true;
                }
            }
            else if (local == null)
            {
                data.Courses.Add(new Course { Id = id, Name = r["name"]!.ToString(), Color = r["color"]!.ToString(), UpdatedAt = upd });
                changed = true;
            }
            else if (upd > U(local.UpdatedAt))
            {
                local.Name = r["name"]!.ToString(); local.Color = r["color"]!.ToString(); local.UpdatedAt = upd;
                changed = true;
            }
        }
        return changed;
    }

    static bool SameName(Course a, Course b) =>
        string.Equals(a.Name.Trim(), b.Name.Trim(), StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// İki cihazda aynı adla ayrı eklenen dersleri birleştirir. Kazanan deterministik (en küçük Id),
    /// böylece iki cihaz da aynı sonuca varır. Kaybedenin seansları kazanana taşınır, kaybeden silinir.
    /// Çalışan seansın kullandığı ders şimdilik atlanır; seans bitince sonraki senkronda birleşir.
    /// </summary>
    bool MergeDuplicateCourses()
    {
        bool changed = false;
        foreach (var group in data.Courses.Where(c => c.Name.Trim().Length > 0)
                     .GroupBy(c => c.Name.Trim(), StringComparer.OrdinalIgnoreCase).Where(g => g.Count() > 1).ToList())
        {
            var winner = group.OrderBy(c => c.Id, StringComparer.Ordinal).First();
            foreach (var loser in group.Where(c => c != winner).ToList())
            {
                if (courseInUse(loser.Id)) continue;
                foreach (var s in data.Sessions.Where(s => s.CourseId == loser.Id))
                { s.CourseId = winner.Id; s.UpdatedAt = DateTime.UtcNow; }
                data.DeleteCourse(loser); // seansları zaten taşındı; ders için silme izi bırakır
                changed = true;
            }
        }
        if (changed) Store.Save(data);
        return changed;
    }

    bool ApplySessions(List<JsonObject> rows)
    {
        bool changed = false;
        foreach (var r in rows)
        {
            var id = r["id"]!.ToString();
            var upd = ParseUtc(r["updated_at"]!.ToString());
            var local = data.Sessions.FirstOrDefault(s => s.Id == id);
            var tomb = data.Tombstones.FirstOrDefault(t => t.Kind == "session" && t.Id == id);
            if (tomb != null)
            {
                if (U(tomb.DeletedAt) >= upd) continue;
                data.Tombstones.Remove(tomb);
            }
            if (r["deleted"]!.GetValue<bool>())
            {
                if (local != null) { data.Sessions.Remove(local); changed = true; }
            }
            else
            {
                var courseId = r["course_id"]!.ToString();
                if (!data.Courses.Any(c => c.Id == courseId)) continue; // ders (henüz) yok/silinmiş: yetim kayıt ekleme
                var start = ParseUtc(r["started_at"]!.ToString()).ToLocalTime();
                int secs = r["seconds"]!.GetValue<int>();
                if (local == null)
                {
                    data.Sessions.Add(new Session { Id = id, CourseId = courseId, Start = start, Seconds = secs, UpdatedAt = upd });
                    changed = true;
                }
                else if (upd > U(local.UpdatedAt))
                {
                    local.CourseId = courseId; local.Start = start; local.Seconds = secs; local.UpdatedAt = upd;
                    changed = true;
                }
            }
        }
        return changed;
    }


    // ---------- canlı seans (şu an çalışılan) ----------

    readonly SemaphoreSlim liveGate = new(1, 1);
    Timer? livePoll;
    DateTime liveSentAt = DateTime.MinValue;
    volatile bool livePending;

    /// <summary>Yerel canlı durum değişti (başlat/duraklat/bitir): hemen gönder.</summary>
    public void RequestLive()
    {
        if (!SignedIn) return;
        livePending = true;
        _ = RunLiveAsync();
    }

    async Task RunLiveAsync()
    {
        if (!SignedIn || !await liveGate.WaitAsync(0)) return;
        try
        {
            do { livePending = false; await LiveOnceAsync(); } while (livePending);
            await HeartbeatAsync();
        }
        catch { /* live_session tablosu yoksa ya da bağlantı yoksa sessizce atla; ana senkronu etkilemez */ }
        finally { liveGate.Release(); }
    }

    async Task LiveOnceAsync()
    {
        if (!await EnsureTokenAsync()) return;
        var arr = JsonNode.Parse(await SendAsync(HttpMethod.Get, $"{BaseUrl}/rest/v1/live_session?select=*&limit=1", null))!.AsArray();
        JsonObject? row = arr.Count > 0 ? (JsonObject)arr[0]! : null;
        var remoteUpd = row != null ? ParseUtc(row["updated_at"]!.ToString()) : DateTime.MinValue;
        var local = await OnUi(() => data.Live);

        if (row != null && remoteUpd > U(local.UpdatedAt))
        {
            var remote = new LiveState
            {
                Active = row["active"]!.GetValue<bool>(),
                RunId = row["run_id"]?.ToString() ?? "",
                CourseId = row["course_id"]?.ToString() ?? "",
                Start = row["started_at"] is { } sa ? ParseUtc(sa.ToString()).ToLocalTime() : DateTime.Now,
                Accumulated = row["accumulated"]?.GetValue<double>() ?? 0,
                RunningSince = row["running_since"] is { } rs ? ParseUtc(rs.ToString()) : null,
                UpdatedAt = remoteUpd
            };
            bool applied = onRemoteLive == null || await OnUi(() => onRemoteLive(remote));
            if (applied) { liveSentAt = remoteUpd; return; }
            local = await OnUi(() => data.Live); // uygulama kendi çalışan seansını korudu ve durumu yeniledi olabilir
        }

        if (U(local.UpdatedAt) > liveSentAt && U(local.UpdatedAt) > remoteUpd)
        {
            var body = new JsonObject
            {
                ["user_id"] = cfg.UserId, ["active"] = local.Active, ["run_id"] = local.RunId, ["course_id"] = local.CourseId,
                ["started_at"] = Iso(local.Start), ["accumulated"] = local.Accumulated,
                ["running_since"] = local.RunningSince is { } r ? Iso(r) : null, ["updated_at"] = Iso(local.UpdatedAt)
            };
            await SendAsync(HttpMethod.Post, $"{BaseUrl}/rest/v1/live_session?on_conflict=user_id", body.ToJsonString(),
                "resolution=merge-duplicates,return=minimal");
            liveSentAt = U(local.UpdatedAt);
        }
    }

    // Seans sürerken "cihaz açık" sinyali: arkadaşlar/odalar çevrimiçi durumunu buna bakarak gösterir.
    DateTime lastBeat = DateTime.MinValue, lastBeatSent = DateTime.MinValue;

    async Task HeartbeatAsync()
    {
        if (!await OnUi(() => data.Live.Active)) return;
        if (DateTime.UtcNow - lastBeat < TimeSpan.FromSeconds(40) && lastBeatSent == liveSentAt) return;
        lastBeat = DateTime.UtcNow; lastBeatSent = liveSentAt;
        try { await RpcAsync("social_heartbeat"); } catch { /* sosyal şema kurulu değilse sessizce atla */ }
    }

    // ---------- sosyal (arkadaş / oda) RPC ----------

    /// <summary>Supabase'deki bir "social_*" fonksiyonunu çağırır. Hata kodunu SocialException olarak fırlatır.</summary>
    public async Task<JsonNode?> RpcAsync(string fn, JsonObject? args = null)
    {
        if (!SignedIn) throw new SocialException("not_signed_in");
        if (!await EnsureTokenAsync()) throw new SocialException("offline");
        using var req = new HttpRequestMessage(HttpMethod.Post, $"{BaseUrl}/rest/v1/rpc/{fn}")
        { Content = new StringContent((args ?? new JsonObject()).ToJsonString(), Encoding.UTF8, "application/json") };
        req.Headers.Add("apikey", ApiKey);
        req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        string text; System.Net.HttpStatusCode code;
        try
        {
            using var res = await Http.SendAsync(req);
            text = await res.Content.ReadAsStringAsync();
            code = res.StatusCode;
            if (res.IsSuccessStatusCode) return text.Trim().Length == 0 ? null : JsonNode.Parse(text);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException) { throw new SocialException("offline"); }

        string msg = text;
        try
        {
            var o = JsonNode.Parse(text) as JsonObject;
            msg = o?["message"]?.ToString() ?? text;
            if (o?["code"]?.ToString() is "PGRST202" or "42883") msg = "schema_missing";
        }
        catch { }
        if (code == System.Net.HttpStatusCode.NotFound) msg = "schema_missing";
        throw new SocialException(msg);
    }

    // ---------- yardımcılar ----------

    void SetStatus(string s)
    {
        Status = s;
        ui.Post(_ => StatusChanged?.Invoke(), null);
    }

    void LoadConfig()
    {
        try { if (File.Exists(CfgPath)) cfg = JsonSerializer.Deserialize<SyncConfig>(File.ReadAllText(CfgPath)) ?? new(); }
        catch { cfg = new(); }
    }

    void SaveConfig()
    {
        try
        {
            Directory.CreateDirectory(Dir);
            var tmp = CfgPath + ".tmp";
            File.WriteAllText(tmp, JsonSerializer.Serialize(cfg));
            File.Move(tmp, CfgPath, true);
        }
        catch { }
    }
}
