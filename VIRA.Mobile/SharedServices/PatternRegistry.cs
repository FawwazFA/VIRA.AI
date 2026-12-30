using System.Text.RegularExpressions;
using VIRA.Mobile.SharedModels;
using VIRA.Mobile.SharedServices.Handlers;

namespace VIRA.Mobile.SharedServices;

/// <summary>
/// Registry semua voice command pattern VIRA.
/// Urutan prioritas: semakin tinggi angka, semakin dulu dicek.
/// </summary>
public class PatternRegistry
{
    private readonly List<CommandPattern> _patterns;
    private readonly TaskManager _taskManager;
    private readonly WeatherApiService _weatherService;
    private readonly NewsApiService _newsService;

    public PatternRegistry(
        TaskManager taskManager,
        WeatherApiService weatherService,
        NewsApiService newsService)
    {
        _patterns = new List<CommandPattern>();
        _taskManager = taskManager;
        _weatherService = weatherService;
        _newsService = newsService;
        RegisterAllPatterns();
    }

    private void RegisterAllPatterns()
    {
        RegisterAppLaunchPatterns();
        RegisterGreetingPatterns();
        RegisterInformationPatterns();
        RegisterTaskPatterns();
        RegisterSystemControlPatterns();
        RegisterMediaPatterns();
        RegisterCommunicationPatterns();
        RegisterAlarmTimerPatterns();
        RegisterProductivityPatterns();
        RegisterHealthPatterns();
        RegisterEntertainmentPatterns();
        RegisterSmartAlertPatterns();
        RegisterDroneEcosystemPatterns();
        RegisterUserAutomationPatterns();
        RegisterDeviceControlPatterns();
    }

    // ─── 1. App Launch ────────────────────────────────────────────────────────

    private void RegisterAppLaunchPatterns()
    {
        Add("open_whatsapp",
            @"\b(buka|open|launch|jalankan|nyalakan)\s+(whatsapp|wa|whats\s*app)\b",
            CommandCategory.ANDROID_INTEGRATION, 100,
            new OpenAppHandler(OpenAppHandler.AppTarget.WhatsApp));

        Add("open_instagram",
            @"\b(buka|open|launch|jalankan)\s+(instagram|ig|insta)\b",
            CommandCategory.ANDROID_INTEGRATION, 100,
            new OpenAppHandler(OpenAppHandler.AppTarget.Instagram));

        Add("open_chrome",
            @"\b(buka|open|launch|jalankan)\s+(chrome|browser|google\s*chrome|internet)\b",
            CommandCategory.ANDROID_INTEGRATION, 100,
            new OpenAppHandler(OpenAppHandler.AppTarget.Chrome));

        Add("open_firefox",
            @"\b(buka|open|launch|jalankan)\s+(firefox|mozilla\s*firefox|mozila\s*firefox)\b",
            CommandCategory.ANDROID_INTEGRATION, 100,
            new OpenAppHandler(OpenAppHandler.AppTarget.Firefox));

        Add("open_camera",
            @"\b(buka|open|launch|jalankan|ambil|nyalakan)\s+(kamera|camera|foto|selfie)\b",
            CommandCategory.ANDROID_INTEGRATION, 100,
            new OpenAppHandler(OpenAppHandler.AppTarget.Camera));
    }

    // ─── 2. Greeting ──────────────────────────────────────────────────────────

    private void RegisterGreetingPatterns()
    {
        Add("greeting_hello",
            @"\b(halo\s*vira|hai\s*vira|hey\s*vira|hi\s*vira|halo|hello|hai|hi|hey|selamat\s+(pagi|siang|sore|malam)(\s+vira)?|sapa\s*(saya|aku)?)\b",
            CommandCategory.GREETING, 80,
            new InlineHandler(async (match, ctx) =>
            {
                var hour = DateTime.Now.Hour;
                string timeStr = hour >= 5 && hour < 11 ? "Selamat Pagi" :
                                 hour >= 11 && hour < 15 ? "Selamat Siang" :
                                 hour >= 15 && hour < 18 ? "Selamat Sore" : "Selamat Malam";
                string emoji = hour >= 5 && hour < 11 ? "🌅" :
                               hour >= 11 && hour < 15 ? "☀️" :
                               hour >= 15 && hour < 18 ? "🌆" : "🌙";

                var text = $"{emoji} Halo! {timeStr}.\n\n" +
                           "Saya VIRA, asisten kecerdasan pribadi Anda. Senang sekali bisa menyapa Anda kembali!\n\n" +
                           "Hari ini saya siap mendampingi Anda untuk berbagai kebutuhan:\n" +
                           "• ☀️ Cek ramalan cuaca, lalu lintas, & berita terbaru\n" +
                           "• 📅 Kelola agenda kalender, alarm, & daftar tugas\n" +
                           "• 📊 Pantau analisis intelijen & skor produktivitas harian PIA\n" +
                           "• 🛸 Kendalikan telemetri drone Eagle GCS & jam tangan LilyGO\n" +
                           "• 💻 Buka remote terminal CLI & file manager PC Anda\n\n" +
                           "Apa yang bisa saya bantu atau ingin kita mulai sekarang? 😊";

                return new CommandResult(text, speak: true);
            }));

        Add("greeting_thanks",
            @"\b(terima\s*kasih|makasih|thanks|thank\s*you)\b",
            CommandCategory.GREETING, 50,
            new InlineHandler(async (match, ctx) =>
                new CommandResult("Sama-sama! Senang bisa membantu 😊", speak: true)));

        Add("greeting_bye",
            @"\b(bye|dadah|sampai\s*jumpa|selamat\s*tinggal|good\s*bye)\b",
            CommandCategory.GREETING, 50,
            new InlineHandler(async (match, ctx) =>
                new CommandResult("Sampai jumpa! Semoga hari Anda menyenangkan 👋", speak: true)));
    }

    // ─── 3. Information Query ─────────────────────────────────────────────────

    private void RegisterInformationPatterns()
    {
        Add("query_weather",
            @"\b(cuaca|weather|suhu|temperature|hujan|panas|dingin|forecast)\b",
            CommandCategory.INFORMATION_QUERY, 80,
            new InlineHandler(async (match, ctx) =>
            {
                var w = await _weatherService.GetWeatherAsync("Surabaya");
                if (w == null) return CommandResult.Defer(); // tanpa kunci/jaringan: biarkan AI menjawab jujur, bukan data tiruan
                return new CommandResult($"🌤 Cuaca {w.City}: {w.Temp}, {w.Condition}. Terasa {w.FeelsLike}, kelembapan {w.Humidity}, angin {w.WindSpeed}.", speak: true);
            }));

        Add("query_news",
            @"\b(berita|news|headline|kabar|terkini|terbaru)\b",
            CommandCategory.INFORMATION_QUERY, 80,
            new InlineHandler(async (match, ctx) =>
            {
                var news = await _newsService.GetTopHeadlinesAsync("id", 5);
                if (news == null || news.Count == 0) return CommandResult.Defer();
                var text = "📰 Berita terkini:\n" + string.Join("\n", news.Select((n, i) => $"{i + 1}. {n.Title}" + (string.IsNullOrEmpty(n.Source) ? "" : $" ({n.Source})")));
                return new CommandResult(text, speak: true);
            }));

        Add("query_time",
            @"\b(jam\s*berapa|pukul\s*berapa|what\s*time|waktu\s*sekarang)\b",
            CommandCategory.INFORMATION_QUERY, 90,
            new InlineHandler(async (match, ctx) =>
            {
                var now = DateTime.Now;
                return new CommandResult(
                    $"Sekarang pukul {now:HH:mm}, {now:dddd, dd MMMM yyyy}",
                    speak: true);
            }));

        Add("query_date",
            @"\b(tanggal\s*berapa|tanggal\s*hari\s*ini|hari\s*apa(\s*(ini|sekarang))?|hari\s*ini\s*hari\s*apa|what\s*(date|day)(\s*is\s*(it|today))?|today'?s\s*date)\b",
            CommandCategory.INFORMATION_QUERY, 90,
            new InlineHandler(async (match, ctx) =>
            {
                var now = DateTime.Now;
                return new CommandResult(
                    $"Hari ini {now:dddd, dd MMMM yyyy}",
                    speak: true);
            }));

        Add("query_traffic",
            @"\b(lalu\s*lintas|traffic|macet|kemacetan|jalan|rute)\b",
            CommandCategory.INFORMATION_QUERY, 80,
            new InlineHandler(async (match, ctx) =>
                CommandResult.Defer()));
    }

    // ─── 4. Task Management ───────────────────────────────────────────────────

    private void RegisterTaskPatterns()
    {
        Add("task_add",
            @"\b(tambah|buat|add|create|catat)\s+(task|tugas|reminder|pengingat|catatan)\s+(?<title>.+)",
            CommandCategory.TASK_MANAGEMENT, 85,
            new InlineHandler(async (match, ctx) =>
            {
                var title = match.Groups["title"].Value.Trim();
                if (string.IsNullOrEmpty(title))
                    return new CommandResult("Sebutkan nama task yang ingin ditambahkan.", speak: true);
                var parsedDue = ReminderParser.Parse(title, DateTime.Now);
                if (parsedDue != null)
                {
                    _taskManager.AddTask(parsedDue.Title, TaskPriority.MEDIUM, parsedDue.Due);
                    return new CommandResult($"Tugas \"{parsedDue.Title}\" dicatat, pengingat {LocalAnswers.FormatDue(parsedDue.Due, DateTime.Now)} ✅", speak: true);
                }
                _taskManager.AddTask(title);
                return new CommandResult($"Task \"{title}\" berhasil ditambahkan ✅", speak: true);
            }));

        Add("remind_me",
            @"\b(ingatkan|ingetin|remind)\s+(saya|aku|gue|me)?\s*(?<t>.+)",
            CommandCategory.TASK_MANAGEMENT, 91,
            new InlineHandler((match, ctx) =>
            {
                var r = ReminderParser.Parse(match.Groups["t"].Value, DateTime.Now);
                if (r == null)
                    return Task.FromResult(new CommandResult("Kapan harus saya ingatkan? Contoh: “ingatkan saya minum obat jam 8 malam” atau “ingatkan saya dalam 30 menit untuk telepon ibu”.", speak: true));
                _taskManager.AddTask(r.Title, TaskPriority.MEDIUM, r.Due);
                return Task.FromResult(new CommandResult($"Baik, saya ingatkan “{r.Title}” {LocalAnswers.FormatDue(r.Due, DateTime.Now)} ⏰", speak: true));
            }));

        Add("task_list",
            @"\b(daftar|list|tampilkan|show)\s+(task|tugas|reminder|catatan)\b",
            CommandCategory.TASK_MANAGEMENT, 85,
            new InlineHandler(async (match, ctx) =>
            {
                var tasks = _taskManager.GetActiveTasks();
                if (!tasks.Any())
                    return new CommandResult("Tidak ada task aktif saat ini.", speak: true);
                var list = string.Join("\n", tasks.Select((t, i) => $"{i + 1}. {t.Title}"));
                return new CommandResult($"Task aktif Anda:\n{list}", speak: true);
            }));

        Add("task_complete",
            @"\b(selesai|done|complete|tandai)\s+(task|tugas)\s+(?<title>.+)",
            CommandCategory.TASK_MANAGEMENT, 85,
            new InlineHandler(async (match, ctx) =>
            {
                var title = match.Groups["title"].Value.Trim();
                var task = _taskManager.CompleteTaskByTitle(title);
                return task != null
                    ? new CommandResult($"Task \"{task.Title}\" ditandai selesai ✅", speak: true)
                    : new CommandResult($"Task \"{title}\" tidak ditemukan.", speak: true);
            }));
    }

    // ─── 5. System Control ────────────────────────────────────────────────────

    private void RegisterSystemControlPatterns()
    {
        Add("system_volume_up",
            @"\b(volume|suara)\s+(naik|up|keras|louder|tinggi)\b",
            CommandCategory.SYSTEM_CONTROL, 90,
            new InlineHandler(async (match, ctx) =>
                new CommandResult("Menaikkan volume...", action: "volume_up", speak: true)));

        Add("system_volume_down",
            @"\b(volume|suara)\s+(turun|down|kecil|lower|pelan)\b",
            CommandCategory.SYSTEM_CONTROL, 90,
            new InlineHandler(async (match, ctx) =>
                new CommandResult("Menurunkan volume...", action: "volume_down", speak: true)));

        Add("system_volume_mute",
            @"\b(mute|bisukan|silent|diam|senyap)\b",
            CommandCategory.SYSTEM_CONTROL, 90,
            new InlineHandler(async (match, ctx) =>
                new CommandResult("Mode senyap diaktifkan 🔇", action: "volume_mute", speak: false)));

        Add("system_flashlight_on",
            @"\b(nyalakan|aktifkan|on)\s+(senter|flashlight|lampu\s*senter|torch)\b",
            CommandCategory.SYSTEM_CONTROL, 90,
            new InlineHandler(async (match, ctx) =>
                new CommandResult("Senter dinyalakan 🔦", action: "flashlight_on", speak: true)));

        Add("system_flashlight_off",
            @"\b(matikan|nonaktifkan|off)\s+(senter|flashlight|lampu\s*senter|torch)\b",
            CommandCategory.SYSTEM_CONTROL, 90,
            new InlineHandler(async (match, ctx) =>
                new CommandResult("Senter dimatikan", action: "flashlight_off", speak: true)));

        Add("system_wifi_on",
            @"\b(nyalakan|aktifkan|on)\s+(wifi|wi-fi|internet\s*wifi)\b",
            CommandCategory.SYSTEM_CONTROL, 90,
            new InlineHandler(async (match, ctx) =>
                new CommandResult("Mengaktifkan WiFi...", action: "wifi_on", speak: true)));

        Add("system_wifi_off",
            @"\b(matikan|nonaktifkan|off)\s+(wifi|wi-fi)\b",
            CommandCategory.SYSTEM_CONTROL, 90,
            new InlineHandler(async (match, ctx) =>
                new CommandResult("Mematikan WiFi...", action: "wifi_off", speak: true)));

        Add("system_bluetooth_on",
            @"\b(nyalakan|aktifkan|on)\s+(bluetooth|bt)\b",
            CommandCategory.SYSTEM_CONTROL, 90,
            new InlineHandler(async (match, ctx) =>
                new CommandResult("Mengaktifkan Bluetooth...", action: "bluetooth_on", speak: true)));

        Add("system_bluetooth_off",
            @"\b(matikan|nonaktifkan|off)\s+(bluetooth|bt)\b",
            CommandCategory.SYSTEM_CONTROL, 90,
            new InlineHandler(async (match, ctx) =>
                new CommandResult("Mematikan Bluetooth...", action: "bluetooth_off", speak: true)));

        Add("system_brightness_up",
            @"\b(layar|brightness|kecerahan)\s+(terang|naik|up|tinggi|brighter)\b",
            CommandCategory.SYSTEM_CONTROL, 90,
            new InlineHandler(async (match, ctx) =>
                new CommandResult("Menaikkan kecerahan layar...", action: "brightness_up", speak: true)));

        Add("system_brightness_down",
            @"\b(layar|brightness|kecerahan)\s+(redup|turun|down|rendah|dimmer)\b",
            CommandCategory.SYSTEM_CONTROL, 90,
            new InlineHandler(async (match, ctx) =>
                new CommandResult("Menurunkan kecerahan layar...", action: "brightness_down", speak: true)));
    }

    // ─── 6. Media Control ─────────────────────────────────────────────────────

    private void RegisterMediaPatterns()
    {
        Add("media_play",
            @"\b(putar|play|mainkan)\s+(musik|music|lagu|song|audio)\b",
            CommandCategory.MEDIA_CONTROL, 85,
            new InlineHandler(async (match, ctx) =>
                new CommandResult("Memutar musik...", action: "media_play", speak: true)));

        Add("media_pause",
            @"\b(pause|jeda|stop|hentikan)\s+(musik|music|lagu)\b",
            CommandCategory.MEDIA_CONTROL, 85,
            new InlineHandler(async (match, ctx) =>
                new CommandResult("Musik dijeda.", action: "media_pause", speak: true)));

        Add("media_next",
            @"\b(lagu\s*berikutnya|next\s*song|skip|lewati)\b",
            CommandCategory.MEDIA_CONTROL, 85,
            new InlineHandler(async (match, ctx) =>
                new CommandResult("Lagu berikutnya...", action: "media_next", speak: true)));

        Add("media_previous",
            @"\b(lagu\s*sebelumnya|previous\s*song|back|kembali)\b",
            CommandCategory.MEDIA_CONTROL, 85,
            new InlineHandler(async (match, ctx) =>
                new CommandResult("Lagu sebelumnya...", action: "media_previous", speak: true)));
    }

    // ─── 7. Communication ─────────────────────────────────────────────────────

    private void RegisterCommunicationPatterns()
    {
        Add("call_contact",
            @"\b(telepon|hubungi|call|panggil)\s+(?<name>.+)",
            CommandCategory.CONTACT_MANAGEMENT, 95,
            new InlineHandler(async (match, ctx) =>
            {
                var name = match.Groups["name"].Value.Trim();
                return new CommandResult(
                    $"Menghubungi {name}...",
                    action: $"call:{name}",
                    speak: true);
            }));

        Add("message_whatsapp",
            @"\b(kirim\s*(pesan|chat|wa)|whatsapp)\s+(ke\s+)?(?<name>.+)",
            CommandCategory.CONTACT_MANAGEMENT, 95,
            new InlineHandler(async (match, ctx) =>
            {
                var name = match.Groups["name"].Value.Trim();
                return new CommandResult(
                    $"Membuka WhatsApp untuk {name}...",
                    action: $"whatsapp:{name}",
                    speak: true);
            }));
    }

    // ─── 8. Alarm & Timer ─────────────────────────────────────────────────────

    private void RegisterAlarmTimerPatterns()
    {
        Add("alarm_set",
            @"\b(set|buat|pasang|tambah)\s+alarm\s+(jam\s+)?(?<time>[\d:]+(\s*(pagi|siang|sore|malam))?)\b",
            CommandCategory.TASK_MANAGEMENT, 92,
            new InlineHandler(async (match, ctx) =>
            {
                var time = match.Groups["time"].Value.Trim();
                return new CommandResult($"Alarm jam {time} berhasil diset ⏰", action: $"alarm_set:{time}", speak: true);
            }));

        Add("timer_start",
            @"\b(timer|hitung\s*mundur|countdown)\s+(?<duration>\d+)\s*(menit|detik|jam|minutes?|seconds?|hours?)\b",
            CommandCategory.TASK_MANAGEMENT, 92,
            new InlineHandler(async (match, ctx) =>
            {
                var duration = match.Groups["duration"].Value;
                var unit = match.Value.Contains("detik") || match.Value.Contains("second") ? "detik" :
                           match.Value.Contains("jam") || match.Value.Contains("hour") ? "jam" : "menit";
                return new CommandResult($"Timer {duration} {unit} dimulai ⏱️", action: $"timer:{duration}:{unit}", speak: true);
            }));

        Add("reminder_set",
            @"\b(ingatkan|remind|reminder|pengingat)\s+(saya\s+)?(?<task>.+?)\s+(jam\s+)?(?<time>[\d:]+(\s*(pagi|siang|sore|malam))?)\b",
            CommandCategory.TASK_MANAGEMENT, 91,
            new InlineHandler(async (match, ctx) =>
            {
                var task = match.Groups["task"].Value.Trim();
                var time = match.Groups["time"].Value.Trim();
                return new CommandResult($"Pengingat \"{task}\" jam {time} berhasil dibuat 🔔", action: $"reminder:{task}:{time}", speak: true);
            }));

        Add("dnd_on",
            @"\b(mode\s*senyap|jangan\s*ganggu|do\s*not\s*disturb|dnd|silent\s*mode)\b",
            CommandCategory.SYSTEM_CONTROL, 90,
            new InlineHandler(async (match, ctx) =>
                new CommandResult("Mode Jangan Ganggu diaktifkan 🔕", action: "dnd_on", speak: false)));

        Add("dnd_off",
            @"\b(matikan\s*mode\s*senyap|nonaktifkan\s*dnd|normal\s*mode)\b",
            CommandCategory.SYSTEM_CONTROL, 90,
            new InlineHandler(async (match, ctx) =>
                new CommandResult("Mode normal diaktifkan 🔔", action: "dnd_off", speak: true)));
    }

    // ─── 9. Productivity ──────────────────────────────────────────────────────

    private void RegisterProductivityPatterns()
    {
        Add("schedule_today",
            @"\b(jadwal|agenda|schedule)\s+(hari\s*ini|today|sekarang)\b",
            CommandCategory.INFORMATION_QUERY, 88,
            new InlineHandler(async (match, ctx) =>
                new CommandResult(LocalAnswers.Schedule(DateTime.Now, _taskManager), speak: false)));

        Add("event_add",
            @"\b(tambah|buat|add)\s+(event|meeting|acara|rapat|jadwal)\s+(?<title>.+?)\s+(jam\s+)?(?<time>[\d:]+(\s*(pagi|siang|sore|malam))?)\b",
            CommandCategory.TASK_MANAGEMENT, 88,
            new InlineHandler(async (match, ctx) =>
            {
                var title = match.Groups["title"].Value.Trim();
                var time = match.Groups["time"].Value.Trim();
                var when = ReminderParser.Parse($"{title} jam {time}", DateTime.Now);
                if (when == null) return new CommandResult("Waktu acara tidak jelas. Contoh: “tambah event rapat jam 10:00”.", speak: true);
                var ms = new DateTimeOffset(when.Due).ToUnixTimeMilliseconds();
                return new CommandResult($"Membuka kalender untuk menyimpan “{title}” pukul {when.Due:HH:mm} — tekan Simpan di sana 📅", action: $"event_add:{ms}:{title}", speak: true);
            }));

        Add("note_add",
            @"\b(catat|note|tulis|simpan)\s*:\s*(?<content>.+)",
            CommandCategory.TASK_MANAGEMENT, 87,
            new InlineHandler(async (match, ctx) =>
            {
                var content = match.Groups["content"].Value.Trim();
                _taskManager.AddTask("Catatan: " + content);
                return new CommandResult($"Catatan disimpan di daftar tugas: “{content}” 📝", speak: true);
            }));

        Add("focus_mode",
            @"\b(mode\s*fokus|focus\s*mode|pomodoro)\s*(?<duration>\d+)?\s*(menit|minutes?)?\b",
            CommandCategory.SYSTEM_CONTROL, 87,
            new InlineHandler(async (match, ctx) =>
            {
                var duration = match.Groups["duration"].Success ? match.Groups["duration"].Value : "25";
                return new CommandResult($"Membuka pengaturan Mode Fokus. Setel timer {duration} menit di sana 🎯", action: "focus_mode", speak: true);
            }));

        Add("daily_summary",
            @"\b(ringkas|summary|rangkum|rekap)\s+(hari\s*ini|today|harian)\b",
            CommandCategory.INFORMATION_QUERY, 87,
            new InlineHandler(async (match, ctx) =>
                new CommandResult(LocalAnswers.DailySummary(DateTime.Now, _taskManager), speak: false)));

        Add("screenshot",
            @"\b(screenshot|tangkap\s*layar|capture\s*screen|foto\s*layar)\b",
            CommandCategory.SYSTEM_CONTROL, 90,
            new InlineHandler(async (match, ctx) =>
                new CommandResult("Mengambil screenshot...", action: "screenshot", speak: true)));
    }

    // ─── 10. Health & Wellness ────────────────────────────────────────────────

    private void RegisterHealthPatterns()
    {
        // Semua jawaban kesehatan berasal dari HealthService (data band/catatan manual nyata) — tidak ada angka rekaan.
        var health = HealthService.Instance;

        Add("health_report_daily",
            @"\b((laporan|rangkuman|ringkasan|rekap)\s+kesehatan(\s+(hari\s*ini|harian))?|cek\s+kesehatan|kesehatan\s*(saya|tubuh|hari\s*ini)|kondisi\s*(fisik|tubuh|badan)(\s+saya)?|bagaimana\s+kesehatan)\b",
            CommandCategory.INFORMATION_QUERY, 92,
            new InlineHandler((match, ctx) => Task.FromResult(new CommandResult(health.DailyReport(), action: "health_report", speak: false))));

        Add("health_report_weekly",
            @"\b((laporan|rangkuman|ringkasan|rekap)\s+(kesehatan\s+)?(mingguan|seminggu|7\s*hari|minggu\s*ini)|kesehatan\s+(minggu\s*ini|seminggu))\b",
            CommandCategory.INFORMATION_QUERY, 93,
            new InlineHandler((match, ctx) => Task.FromResult(new CommandResult(health.WeeklyReport(), action: "health_report", speak: false))));

        Add("health_log_steps",
            @"\b(catat|set|isi|update)\s+langkah(\s+(saya|hari\s*ini))?\s*(jadi|ke|=)?\s*(?<n>\d[\d\.,]*)\b",
            CommandCategory.TASK_MANAGEMENT, 94,
            new InlineHandler((match, ctx) =>
            {
                var digits = new string(match.Groups["n"].Value.Where(char.IsDigit).ToArray());
                if (!int.TryParse(digits, out var n) || n > 200_000)
                    return Task.FromResult(new CommandResult("Jumlah langkah tidak valid. Contoh: “catat langkah 5000”.", speak: true));
                health.SetStepsToday(n);
                return Task.FromResult(new CommandResult($"Langkah hari ini dicatat: {n:N0} ✅", action: "health_log", speak: true));
            }));

        Add("health_log_sleep",
            @"\b(catat\s+tidur|tidur\s+semalam|tadi\s+malam\s+tidur|semalam\s+tidur)\s*(saya\s*)?(?<h>\d+(?:[\.,]\d+)?)\s*(jam|j)\b(\s*(?<m>\d{1,2})\s*menit)?",
            CommandCategory.TASK_MANAGEMENT, 94,
            new InlineHandler((match, ctx) =>
            {
                var okH = double.TryParse(match.Groups["h"].Value.Replace(',', '.'),
                    System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var h);
                double m = match.Groups["m"].Success ? double.Parse(match.Groups["m"].Value) : 0;
                var d = TimeSpan.FromHours(h) + TimeSpan.FromMinutes(m);
                if (!okH || d <= TimeSpan.Zero || d > TimeSpan.FromHours(20))
                    return Task.FromResult(new CommandResult("Durasi tidur tidak valid. Contoh: “catat tidur 7 jam”.", speak: true));
                health.SetSleep(d);
                return Task.FromResult(new CommandResult($"Tidur dicatat: {(int)d.TotalHours} jam {d.Minutes} menit ✅", action: "health_log", speak: true));
            }));

        Add("health_connect_band",
            @"\b(hubungkan|sambungkan|pasangkan|pair|connect|putuskan|lepas|disconnect)\s+(smart\s*)?(band|gelang|jam|watch)\b",
            CommandCategory.SYSTEM_CONTROL, 94,
            new InlineHandler((match, ctx) =>
            {
                var off = Regex.IsMatch(match.Value, "putuskan|lepas|disconnect", RegexOptions.IgnoreCase);
                return Task.FromResult(new CommandResult(
                    off ? "Memutuskan koneksi band…" : "Membuka pemindaian band. Aktifkan “siarkan detak jantung” di band Anda…",
                    action: off ? "health_disconnect_band" : "health_connect_band", speak: true));
            }));

        Add("health_steps",
            @"\b(berapa\s+langkah|steps|langkah\s+hari\s*ini|step\s*count|cek\s+langkah)\b",
            CommandCategory.INFORMATION_QUERY, 91,
            new InlineHandler((match, ctx) => Task.FromResult(new CommandResult(health.StepsReport(), action: "health_steps", speak: true))));

        Add("health_heart_rate",
            @"\b(detak\s*jantung|heart\s*rate|denyut\s*nadi|bpm|spo2|oksigen|cek\s*(jantung|nadi))\b",
            CommandCategory.INFORMATION_QUERY, 91,
            new InlineHandler((match, ctx) => Task.FromResult(new CommandResult(health.HeartRateReport(), action: "health_heart_rate", speak: true))));

        Add("health_sleep",
            @"\b(kualitas\s*tidur|waktu\s*tidur|sleep\s*(score|quality)?|berapa\s+jam\s+(saya\s+)?tidur|tidur\s+(saya|semalam))\b",
            CommandCategory.INFORMATION_QUERY, 91,
            new InlineHandler((match, ctx) => Task.FromResult(new CommandResult(health.SleepReport(), action: "health_sleep", speak: true))));

        Add("smartband_status",
            @"\b(status\s*(smart\s*)?band|baterai\s*(smart\s*)?band|koneksi\s*(smart\s*)?band|info\s*(smart\s*)?band|cek\s*(smart\s*)?band|smartband)\b",
            CommandCategory.INFORMATION_QUERY, 91,
            new InlineHandler((match, ctx) => Task.FromResult(new CommandResult(health.BandStatus(), action: "smartband_status", speak: true))));

        Add("vira_set_mode",
            @"\b(masuk|aktifkan|pindah|ganti|ubah|beralih|switch|set)?\s*(ke\s+)?mode\s+(?<m>sehat|kesehatan|olahraga|gcs|drone|uav|harian|biasa|normal)\b(?!\s*(terbang\s+)?ke\s+(auto|loiter|rtl|stabilize|land|guided|fbwa|cruise|manual|poshold|brake|alt_hold|circle)\b)",
            CommandCategory.SYSTEM_CONTROL, 125,
            new InlineHandler((match, ctx) =>
            {
                ViraModeService.TryParse(match.Groups["m"].Value, out var mode);
                ViraModeService.Instance.Set(mode);
                return Task.FromResult(new CommandResult(ViraModeService.Describe(mode), action: "set_mode:" + mode, speak: true));
            }));

        Add("vira_current_mode",
            @"\b(mode\s+apa|sedang\s+mode|mode\s+(saat\s+ini|sekarang))\b",
            CommandCategory.INFORMATION_QUERY, 124,
            new InlineHandler((match, ctx) => Task.FromResult(new CommandResult(ViraModeService.Describe(ViraModeService.Instance.Mode), speak: true))));

        // ── Strava (olahraga). Data Huawei Health ikut masuk bila disinkronkan ke Strava ──
        var strava = StravaService.Instance;

        Add("strava_connect",
            @"\b(hubungkan|sambungkan|connect|pasangkan|atur|setting|setel)\s+strava\b",
            CommandCategory.SYSTEM_CONTROL, 126,
            new InlineHandler((match, ctx) =>
            {
                if (strava.IsConnected) return Task.FromResult(new CommandResult("Strava sudah terhubung ✅", speak: true));
                return Task.FromResult(strava.IsConfigured
                    ? new CommandResult("Membuka Strava untuk memberi izin…", action: "strava_connect", speak: true)
                    : new CommandResult(strava.NotConnectedMessage(), action: "health_connect_band", speak: true));
            }));

        Add("strava_disconnect",
            @"\b(putuskan|lepas|cabut|disconnect)\s+strava\b",
            CommandCategory.SYSTEM_CONTROL, 126,
            new InlineHandler(async (match, ctx) =>
            {
                await strava.DisconnectAsync();
                return new CommandResult("Strava diputuskan dan token dihapus dari perangkat ini.", speak: true);
            }));

        Add("workout_last",
            @"\b((olahraga|latihan|aktivitas|workout|lari|gowes|sepeda|renang)\s+(terakhir|tadi|kemarin)|strava\s+terakhir)\b",
            CommandCategory.INFORMATION_QUERY, 95,
            new InlineHandler(async (match, ctx) =>
            {
                if (!strava.IsConnected) return new CommandResult(strava.NotConnectedMessage(), speak: true);
                var (ok, msg) = await strava.SyncAsync();
                return new CommandResult(ok ? strava.LastActivityReport() : msg, speak: true);
            }));

        Add("workout_week",
            @"\b((laporan|rangkuman|ringkasan|rekap)\s+(olahraga|latihan|workout)|(olahraga|latihan|workout)\s+(minggu\s*ini|seminggu|mingguan|7\s*hari)|strava\s+(minggu\s*ini|mingguan))\b",
            CommandCategory.INFORMATION_QUERY, 96,
            new InlineHandler(async (match, ctx) =>
            {
                if (!strava.IsConnected) return new CommandResult(strava.NotConnectedMessage(), speak: true);
                var (ok, msg) = await strava.SyncAsync();
                return new CommandResult(ok ? strava.WeeklyReport() : msg, speak: false);
            }));

        Add("health_water",
            @"\b(catat\s+minum|minum\s+air|water\s+intake|log\s+water)\b",
            CommandCategory.TASK_MANAGEMENT, 85,
            new InlineHandler(async (match, ctx) =>
                new CommandResult("Konsumsi air dicatat ✅ Tetap terhidrasi! 💧", action: "health_water", speak: true)));

        Add("health_breathe",
            @"\b(latihan\s+napas|breathing\s+exercise|tarik\s+napas|relaksasi\s+napas)\b",
            CommandCategory.SYSTEM_CONTROL, 85,
            new InlineHandler(async (match, ctx) =>
                new CommandResult("Memulai latihan pernapasan... Tarik napas dalam-dalam 🧘", action: "health_breathe", speak: true)));
    }

    // ─── 11. Entertainment ────────────────────────────────────────────────────

    private void RegisterEntertainmentPatterns()
    {
        Add("entertainment_joke",
            @"\b(ceritakan\s+lelucon|joke|humor|lucu|bercanda)\b",
            CommandCategory.MEDIA_CONTROL, 80,
            new InlineHandler(async (match, ctx) =>
                CommandResult.Defer()));

        Add("entertainment_story",
            @"\b(ceritakan\s+cerita|story|dongeng|cerita\s+pendek)\b",
            CommandCategory.MEDIA_CONTROL, 80,
            new InlineHandler(async (match, ctx) =>
                CommandResult.Defer()));

        Add("entertainment_trivia",
            @"\b(trivia|kuis|quiz|fakta\s+menarik|tanya\s+trivia)\b",
            CommandCategory.MEDIA_CONTROL, 80,
            new InlineHandler(async (match, ctx) =>
                CommandResult.Defer()));

        Add("media_podcast",
            @"\b(putar|play)\s+(podcast)\s*(?<topic>.+)?",
            CommandCategory.MEDIA_CONTROL, 85,
            new InlineHandler(async (match, ctx) =>
            {
                var topic = match.Groups["topic"].Success ? match.Groups["topic"].Value.Trim() : "";
                var msg = string.IsNullOrEmpty(topic) ? "Memutar podcast..." : $"Mencari podcast tentang {topic}...";
                return new CommandResult(msg, action: $"podcast:{topic}", speak: true);
            }));
    }

    // ─── 12. Smart Alert Queries ──────────────────────────────────────────────

    private void RegisterSmartAlertPatterns()
    {
        Add("alert_battery",
            @"\b(baterai|battery|daya)\s+(berapa|status|cek|check)\b",
            CommandCategory.INFORMATION_QUERY, 88,
            new InlineHandler(async (match, ctx) =>
                new CommandResult(LocalAnswers.Battery(), speak: false)));

        Add("info_calculate",
            @"\b(hitung|berapa|calculate|kalkulasi)\s+(?<expr>.+)",
            CommandCategory.INFORMATION_QUERY, 82,
            new InlineHandler(async (match, ctx) =>
            {
                var expr = match.Groups["expr"].Value.Trim();
                return new CommandResult($"Menghitung: {expr}...", action: $"calculate:{expr}", speak: true);
            }));

        Add("info_translate",
            @"\b(terjemahkan|translate|alihbahasakan)\s+(?<text>.+?)\s+(ke|to)\s+(?<lang>\w+)\b",
            CommandCategory.INFORMATION_QUERY, 82,
            new InlineHandler(async (match, ctx) =>
            {
                var text = match.Groups["text"].Value.Trim();
                var lang = match.Groups["lang"].Value.Trim();
                return new CommandResult($"Menerjemahkan \"{text}\" ke {lang}...", action: $"translate:{text}:{lang}", speak: true);
            }));

        Add("info_search",
            @"\b(cari|search|temukan|find)\s+(?<query>.+)",
            CommandCategory.INFORMATION_QUERY, 78,
            new InlineHandler(async (match, ctx) =>
            {
                var query = match.Groups["query"].Value.Trim();
                return new CommandResult($"Mencari \"{query}\"...", action: $"search:{query}", speak: true);
            }));

        Add("share_location",
            @"\b(kirim|share|bagikan)\s+(lokasi|location)\s*(ke\s+(?<target>.+))?\b",
            CommandCategory.CONTACT_MANAGEMENT, 88,
            new InlineHandler(async (match, ctx) =>
            {
                var target = match.Groups["target"].Success ? match.Groups["target"].Value.Trim() : "keluarga";
                return new CommandResult($"Mengirim lokasi ke {target}...", action: $"share_location:{target}", speak: true);
            }));
    }

    // ─── 13. Drone Ecosystem (Eagle GCS & Moonharvest) ───────────────────────

    /// <summary>Kirim perintah Eagle; perintah berbahaya ditahan sampai pilot mengonfirmasi.</summary>
    private static async Task<CommandResult> DispatchEagleAsync(
        VIRA.Mobile.Services.RemoteDeviceManagerService rm, string deviceId, string cmd, Func<string, string> fmt)
    {
        var err = DangerousCommandGate.Validate(cmd);
        if (err != null) return new CommandResult(err, speak: true);
        if (DangerousCommandGate.RequiresConfirmation(cmd))
            return new CommandResult(DangerousCommandGate.Request(deviceId, cmd, HealthService.Instance.PilotReadinessNote()), speak: true);
        var res = await rm.SendEagleCommandAsync(deviceId, cmd);
        return new CommandResult(fmt(res), speak: true);
    }

    private void RegisterDroneEcosystemPatterns()
    {
        var droneService = new DroneEcosystemService();
        var remoteManager = new VIRA.Mobile.Services.RemoteDeviceManagerService();

        // Konfirmasi / batal perintah berbahaya (hanya kalimat utuh agar tidak bentrok dengan percakapan lain)
        Add("eagle_confirm",
            @"^\s*(ya\s*,?\s*)?konfirmasi(\s+(perintah|drone))?\s*[.!]?\s*$",
            CommandCategory.SYSTEM_CONTROL, 130,
            new InlineHandler(async (match, ctx) =>
                new CommandResult(await DangerousCommandGate.ConfirmAsync((dev, cmd) => remoteManager.SendEagleCommandAsync(dev, cmd)), speak: true)));

        Add("eagle_cancel",
            @"^\s*(batal|batalkan)(\s+(perintah|drone))?\s*[.!]?\s*$",
            CommandCategory.SYSTEM_CONTROL, 130,
            new InlineHandler((match, ctx) => Task.FromResult(new CommandResult(DangerousCommandGate.Cancel(), speak: true))));

        Add("pilot_readiness",
            @"\b(kesiapan|kondisi)\s+pilot|pilot\s+(siap|fit|ready)\b",
            CommandCategory.INFORMATION_QUERY, 119,
            new InlineHandler((match, ctx) => Task.FromResult(new CommandResult(HealthService.Instance.PilotReadinessReport(), speak: true))));

        // Eagle GCS HUD Live Dashboard
        Add("eagle_gcs_hud",
            @"\b(buka|tampilkan|lihat|show|open)\s+(dashboard|hud|layar\s*telemetri|telemetri\s*live|telemetry)\s*(eagle|egle|drone)?(\s+(di|pada|untuk)\s+(?<device>[a-zA-Z0-9_\-]+))?\b",
            CommandCategory.SYSTEM_CONTROL, 115,
            new InlineHandler(async (match, ctx) =>
            {
                var targetDevice = match.Groups["device"].Success ? match.Groups["device"].Value.Trim() : "";
                return new CommandResult("Membuka Eagle GCS Telemetry HUD...", action: $"open_eagle_hud:{targetDevice}", speak: true);
            }));

        // Eagle GCS Start (Lokal & Remote VIRA Lite)
        Add("eagle_gcs_start",
            @"\b(buka|jalankan|start|nyalakan|aktifkan|hidupkan)\s+(aplikasi\s+)?(eagle\s*gcs|eagle|egle|gcs\s*eagle)(\s+(di|pada|untuk)\s+(?<device>semua(\s+device|\s+node)?|[a-zA-Z0-9_\-]+))?\b",
            CommandCategory.SYSTEM_CONTROL, 110,
            new InlineHandler(async (match, ctx) =>
            {
                var targetDevice = match.Groups["device"].Success ? match.Groups["device"].Value.Trim() : null;
                var result = await remoteManager.LaunchRemoteEagleAsync(targetDevice);
                return new CommandResult(result, speak: true);
            }));

        // Eagle GCS Stop (Lokal & Remote VIRA Lite)
        Add("eagle_gcs_stop",
            @"\b(tutup|matikan|stop|hentikan)\s+(aplikasi\s+)?(eagle\s*gcs|eagle|egle|gcs\s*eagle)(\s+(di|pada|untuk)\s+(?<device>semua(\s+device|\s+node)?|[a-zA-Z0-9_\-]+))?\b",
            CommandCategory.SYSTEM_CONTROL, 110,
            new InlineHandler(async (match, ctx) =>
            {
                var targetDevice = match.Groups["device"].Success ? match.Groups["device"].Value.Trim() : null;
                var result = await remoteManager.StopRemoteEagleAsync(targetDevice);
                return new CommandResult(result, speak: true);
            }));

        // Eagle Drone ARM
        Add("eagle_drone_arm",
            @"\b(arm|aktifkan\s+motor|nyalakan\s+propeller)\s+(drone|wahana|eagle|egle)(\s+(di|pada|untuk)\s+(?<device>[a-zA-Z0-9_\-]+))?\b",
            CommandCategory.SYSTEM_CONTROL, 112,
            new InlineHandler(async (match, ctx) =>
            {
                var targetDevice = match.Groups["device"].Success ? match.Groups["device"].Value.Trim() : "";
                var devices = await remoteManager.GetConnectedDevicesAsync();
                var dev = devices.Find(d => d.IsOnline && (string.IsNullOrEmpty(targetDevice) || d.Alias.Contains(targetDevice) || d.DeviceId == targetDevice));
                if (dev != null)
                {
                    return await DispatchEagleAsync(remoteManager, dev.DeviceId, "arm", res => $"Perintah ARM dikirim: {res}");
                }
                return new CommandResult("Tidak ada perangkat Eagle yang online.", speak: true);
            }));

        // Eagle Drone DISARM
        Add("eagle_drone_disarm",
            @"\b(disarm|matikan\s+motor|stop\s+propeller)\s+(drone|wahana|eagle|egle)(\s+(di|pada|untuk)\s+(?<device>[a-zA-Z0-9_\-]+))?\b",
            CommandCategory.SYSTEM_CONTROL, 112,
            new InlineHandler(async (match, ctx) =>
            {
                var targetDevice = match.Groups["device"].Success ? match.Groups["device"].Value.Trim() : "";
                var devices = await remoteManager.GetConnectedDevicesAsync();
                var dev = devices.Find(d => d.IsOnline && (string.IsNullOrEmpty(targetDevice) || d.Alias.Contains(targetDevice) || d.DeviceId == targetDevice));
                if (dev != null)
                {
                    return await DispatchEagleAsync(remoteManager, dev.DeviceId, "disarm", res => $"Perintah DISARM dikirim: {res}");
                }
                return new CommandResult("Tidak ada perangkat Eagle yang online.", speak: true);
            }));

        // Eagle Drone RTL (Return to Launch)
        Add("eagle_drone_rtl",
            @"\b(rtl|return\s+to\s+launch|pulang\s+ke\s+home|kembali\s+ke\s+titik\s+awal)\s*(drone|wahana|eagle|egle)?(\s+(di|pada|untuk)\s+(?<device>[a-zA-Z0-9_\-]+))?\b",
            CommandCategory.SYSTEM_CONTROL, 112,
            new InlineHandler(async (match, ctx) =>
            {
                var targetDevice = match.Groups["device"].Success ? match.Groups["device"].Value.Trim() : "";
                var devices = await remoteManager.GetConnectedDevicesAsync();
                var dev = devices.Find(d => d.IsOnline && (string.IsNullOrEmpty(targetDevice) || d.Alias.Contains(targetDevice) || d.DeviceId == targetDevice));
                if (dev != null)
                {
                    var res = await remoteManager.SendEagleCommandAsync(dev.DeviceId, "rtl");
                    return new CommandResult($"Mode RTL diaktifkan pada drone: {res}", speak: true);
                }
                return new CommandResult("Tidak ada perangkat Eagle yang online.", speak: true);
            }));

        // Eagle Quick Actions Panel Dialog
        Add("eagle_quick_actions",
            @"\b(buka|tampilkan|lihat|show|open)?\s*(quick\s*action(s)?|aksi\s*cepat)\s*(eagle|drone)?(\s+(di|pada|untuk)\s+(?<device>[a-zA-Z0-9_\-]+))?\b",
            CommandCategory.SYSTEM_CONTROL, 118,
            new InlineHandler(async (match, ctx) =>
            {
                var targetDevice = match.Groups["device"].Success ? match.Groups["device"].Value.Trim() : "";
                return new CommandResult("Membuka Eagle Quick Actions...", action: $"open_eagle_quick:{targetDevice}", speak: true);
            }));

        // Eagle Ubah Flight Mode (AUTO, LOITER, RTL, STABILIZE, LAND, GUIDED, FBWA)
        Add("eagle_set_flight_mode",
            @"\b(ubah|ganti|setel|set)\s+(mode\s+terbang|mode|flight\s*mode)\s*(drone|wahana|eagle|egle|uav)?\s+(ke\s+)?(?<mode>auto|loiter|rtl|stabilize|land|guided|fbwa|cruise|manual|poshold|brake|alt_hold|circle)(\s+(di|pada|untuk)\s+(?<device>[a-zA-Z0-9_\-]+))?\b",
            CommandCategory.SYSTEM_CONTROL, 126,
            new InlineHandler(async (match, ctx) =>
            {
                var targetDevice = match.Groups["device"].Success ? match.Groups["device"].Value.Trim() : "";
                var mode = match.Groups["mode"].Value.ToUpperInvariant();
                var devices = await remoteManager.GetConnectedDevicesAsync();
                var dev = devices.Find(d => d.IsOnline && (string.IsNullOrEmpty(targetDevice) || d.Alias.Contains(targetDevice) || d.DeviceId == targetDevice));
                if (dev != null)
                {
                    return await DispatchEagleAsync(remoteManager, dev.DeviceId, $"mode:{mode}", res => $"Flight mode wahana diubah ke {mode}: {res}");
                }
                return new CommandResult("Tidak ada perangkat Eagle yang online.", speak: true);
            }));

        // Eagle Start Mission
        Add("eagle_start_mission",
            @"\b(mulai|start|jalankan)\s+(misi|mission)\s*(drone|wahana|eagle)?(\s+(di|pada|untuk)\s+(?<device>[a-zA-Z0-9_\-]+))?\b",
            CommandCategory.SYSTEM_CONTROL, 114,
            new InlineHandler(async (match, ctx) =>
            {
                var targetDevice = match.Groups["device"].Success ? match.Groups["device"].Value.Trim() : "";
                var devices = await remoteManager.GetConnectedDevicesAsync();
                var dev = devices.Find(d => d.IsOnline && (string.IsNullOrEmpty(targetDevice) || d.Alias.Contains(targetDevice) || d.DeviceId == targetDevice));
                if (dev != null)
                {
                    return await DispatchEagleAsync(remoteManager, dev.DeviceId, "start_mission", res => $"Memulai misi drone: {res}");
                }
                return new CommandResult("Tidak ada perangkat Eagle yang online.", speak: true);
            }));

        // Eagle Pause / Hold Mission
        Add("eagle_pause_mission",
            @"\b(pause|jeda|tahan|hold)\s+(misi|mission|drone|wahana|eagle|egle|uav)\b(\s+(di|pada|untuk)\s+(?<device>[a-zA-Z0-9_\-]+))?",
            CommandCategory.SYSTEM_CONTROL, 114,
            new InlineHandler(async (match, ctx) =>
            {
                var targetDevice = match.Groups["device"].Success ? match.Groups["device"].Value.Trim() : "";
                var devices = await remoteManager.GetConnectedDevicesAsync();
                var dev = devices.Find(d => d.IsOnline && (string.IsNullOrEmpty(targetDevice) || d.Alias.Contains(targetDevice) || d.DeviceId == targetDevice));
                if (dev != null)
                {
                    var res = await remoteManager.SendEagleCommandAsync(dev.DeviceId, "pause_mission");
                    return new CommandResult($"Misi dijeda, wahana hold posisi di tempat: {res}", speak: true);
                }
                return new CommandResult("Tidak ada perangkat Eagle yang online.", speak: true);
            }));

        // Eagle Continue / Resume Mission
        Add("eagle_continue_mission",
            @"\b(lanjutkan|resume|continue)\s+(misi|mission|penerbangan)\b(\s+(drone|wahana|eagle|egle|uav))?(\s+(di|pada|untuk)\s+(?<device>[a-zA-Z0-9_\-]+))?",
            CommandCategory.SYSTEM_CONTROL, 114,
            new InlineHandler(async (match, ctx) =>
            {
                var targetDevice = match.Groups["device"].Success ? match.Groups["device"].Value.Trim() : "";
                var devices = await remoteManager.GetConnectedDevicesAsync();
                var dev = devices.Find(d => d.IsOnline && (string.IsNullOrEmpty(targetDevice) || d.Alias.Contains(targetDevice) || d.DeviceId == targetDevice));
                if (dev != null)
                {
                    var res = await remoteManager.SendEagleCommandAsync(dev.DeviceId, "continue_mission");
                    return new CommandResult($"Melanjutkan misi waypoint: {res}", speak: true);
                }
                return new CommandResult("Tidak ada perangkat Eagle yang online.", speak: true);
            }));

        // Eagle Takeoff
        Add("eagle_takeoff",
            @"\b((take\s*off|lepas\s+landas)(\s+(drone|wahana|eagle|egle|uav))?|(terbangkan|terbang)\s+(drone|wahana|eagle|egle|uav))(\s+(ketinggian\s+)?(?<alt>\d+)\s*(meter|m)?)?(\s+(di|pada|untuk)\s+(?<device>[a-zA-Z0-9_\-]+))?\b",
            CommandCategory.SYSTEM_CONTROL, 113,
            new InlineHandler(async (match, ctx) =>
            {
                var targetDevice = match.Groups["device"].Success ? match.Groups["device"].Value.Trim() : "";
                var alt = match.Groups["alt"].Success ? match.Groups["alt"].Value : "15";
                var altErr = DangerousCommandGate.Validate($"takeoff:{alt}");
                if (altErr != null) return new CommandResult(altErr, speak: true);
                var devices = await remoteManager.GetConnectedDevicesAsync();
                var dev = devices.Find(d => d.IsOnline && (string.IsNullOrEmpty(targetDevice) || d.Alias.Contains(targetDevice) || d.DeviceId == targetDevice));
                if (dev != null)
                {
                    return await DispatchEagleAsync(remoteManager, dev.DeviceId, $"takeoff:{alt}", res => $"Perintah takeoff {alt}m dikirim: {res}");
                }
                return new CommandResult("Tidak ada perangkat Eagle yang online.", speak: true);
            }));

        // Eagle Land
        Add("eagle_land",
            @"\b(mendarat|land|landing|daratkan|turunkan)\s+(drone|wahana|eagle|egle|uav)\b(\s+(di|pada|untuk)\s+(?<device>[a-zA-Z0-9_\-]+))?",
            CommandCategory.SYSTEM_CONTROL, 113,
            new InlineHandler(async (match, ctx) =>
            {
                var targetDevice = match.Groups["device"].Success ? match.Groups["device"].Value.Trim() : "";
                var devices = await remoteManager.GetConnectedDevicesAsync();
                var dev = devices.Find(d => d.IsOnline && (string.IsNullOrEmpty(targetDevice) || d.Alias.Contains(targetDevice) || d.DeviceId == targetDevice));
                if (dev != null)
                {
                    var res = await remoteManager.SendEagleCommandAsync(dev.DeviceId, "land");
                    return new CommandResult($"Perintah pendaratan otomatis dikirim: {res}", speak: true);
                }
                return new CommandResult("Tidak ada perangkat Eagle yang online.", speak: true);
            }));

        // Eagle GCS Status & Telemetry
        Add("eagle_gcs_status",
            @"\b(status|cek|kondisi|telemetri|baterai|ketinggian|kecepatan|pantau|monitor|monitoring|awasi|lihat)\s+(aplikasi\s+)?(?=eagle|egle|gcs\s*eagle|drone|wahana|uav)(eagle\s*gcs|eagle|egle|gcs\s*eagle|drone|wahana)?(\s+(di|pada|untuk)\s+(?<device>semua(\s+device|\s+node)?|[a-zA-Z0-9_\-]+))?\b|^(monitoring|monitor|pantau|cek)\s+(eagle|drone|wahana)$|\b(apakah\s+drone\s+aman|drone\s+aman)\b",
            CommandCategory.SYSTEM_CONTROL, 110,
            new InlineHandler(async (match, ctx) =>
            {
                var targetDevice = match.Groups["device"].Success ? match.Groups["device"].Value.Trim() : null;
                var devices = await remoteManager.GetConnectedDevicesAsync();
                var dev = devices.Find(d => d.IsOnline && (string.IsNullOrEmpty(targetDevice) || d.Alias.Contains(targetDevice) || d.DeviceId == targetDevice));
                if (dev != null)
                {
                    var telem = await remoteManager.GetEagleTelemetryAsync(dev.DeviceId);
                    if (telem.Success && telem.IsConnected)
                    {
                        var armStr = telem.Armed ? "Armed" : "Disarmed";
                        var msg = $"Eagle Drone Online ({armStr}, Mode {telem.FlightMode}). Baterai: {telem.BatteryPercent}%, Ketinggian: {telem.AltitudeRelative:F1} meter, Kecepatan: {telem.GroundSpeed:F1} meter per detik, GPS: {telem.GpsFixType} ({telem.SatellitesVisible} satelit).";
                        return new CommandResult(msg, speak: true);
                    }
                }

                var result = await remoteManager.GetRemoteEagleStatusAsync(targetDevice);
                return new CommandResult(result, speak: true);
            }));

        // Moonharvest Start (Lokal & Remote VIRA Lite)
        Add("moonharvest_start",
            @"\b(buka|jalankan|start|nyalakan|aktifkan|hidupkan)\s+(aplikasi\s+)?(moonharvest|moon\s*harvest|panen\s*padi|deteksi\s*padi)(\s+(di|pada|untuk)\s+(?<device>semua(\s+device|\s+node)?|[a-zA-Z0-9_\-]+))?\b",
            CommandCategory.SYSTEM_CONTROL, 110,
            new InlineHandler(async (match, ctx) =>
            {
                var targetDevice = match.Groups["device"].Success ? match.Groups["device"].Value.Trim() : null;
                var result = await remoteManager.LaunchRemoteMoonharvestAsync(targetDevice);
                return new CommandResult(result, speak: true);
            }));

        // Moonharvest Stop (Lokal & Remote VIRA Lite)
        Add("moonharvest_stop",
            @"\b(tutup|matikan|stop|hentikan)\s+(aplikasi\s+)?(moonharvest|moon\s*harvest|panen\s*padi)(\s+(di|pada|untuk)\s+(?<device>semua(\s+device|\s+node)?|[a-zA-Z0-9_\-]+))?\b",
            CommandCategory.SYSTEM_CONTROL, 110,
            new InlineHandler(async (match, ctx) =>
            {
                var targetDevice = match.Groups["device"].Success ? match.Groups["device"].Value.Trim() : null;
                var result = await remoteManager.StopRemoteMoonharvestAsync(targetDevice);
                return new CommandResult(result, speak: true);
            }));

        // Moonharvest Status
        Add("moonharvest_status",
            @"\b(status|cek|kondisi|kesehatan\s*tanaman|deteksi\s*padi)\s+(aplikasi\s+)?(moonharvest|moon\s*harvest|sawah|padi)(\s+(di|pada|untuk)\s+(?<device>semua(\s+device|\s+node)?|[a-zA-Z0-9_\-]+))?\b",
            CommandCategory.SYSTEM_CONTROL, 110,
            new InlineHandler(async (match, ctx) =>
            {
                var targetDevice = match.Groups["device"].Success ? match.Groups["device"].Value.Trim() : null;
                var result = await remoteManager.GetRemoteMoonharvestStatusAsync(targetDevice);
                return new CommandResult(result, speak: true);
            }));

        // Device / Node Status Check
        Add("node_status_check",
            @"\b(status|cek|daftar|list|kondisi|apakah)\s+(semua\s+)?(device|node|perangkat|pc|komputer|linux)(\s+(terhubung|online|aktif|koneksi))?\b",
            CommandCategory.SYSTEM_CONTROL, 125,
            new InlineHandler(async (match, ctx) =>
            {
                var devices = await remoteManager.GetConnectedDevicesAsync();
                if (devices.Count == 0)
                {
                    return new CommandResult("Saat ini belum ada device VIRA Lite yang terdeteksi di relay server.", speak: true);
                }
                var online = devices.FindAll(d => d.IsOnline);
                var sb = new System.Text.StringBuilder();
                sb.AppendLine($"Terdeteksi {devices.Count} device ({online.Count} online):");
                foreach (var d in devices)
                {
                    var status = d.IsOnline ? "ONLINE 🟢" : "OFFLINE 🔴";
                    sb.AppendLine($"• {d.Alias} ({d.OS}) - {status}");
                }
                return new CommandResult(sb.ToString().TrimEnd(), speak: true);
            }));

        // Open Node Center / Command Center
        Add("open_command_center",
            @"\b(buka|tampilkan|open)\s+(node\s*center|command\s*center|pusat\s*kontrol|panel\s*pc)\b",
            CommandCategory.SYSTEM_CONTROL, 125,
            new InlineHandler(async (match, ctx) =>
            {
                return new CommandResult("Membuka VIRA Node Center.", action: "open_command_center", speak: true);
            }));

        // Open Remote File Manager
        Add("open_remote_file_manager",
            @"\b(buka|tampilkan|open|jelajahi)\s+(file\s*manager|berkas|dokumen|folder|explorer)(\s+(di|pada|untuk)\s+(?<device>[a-zA-Z0-9_\-]+))?(\s+(folder\s+)?(?<path>[a-zA-Z0-9_\-\.\/\\~]+))?\b",
            CommandCategory.SYSTEM_CONTROL, 120,
            new InlineHandler(async (match, ctx) =>
            {
                var target = match.Groups["device"].Success ? match.Groups["device"].Value.Trim() : "";
                var path = match.Groups["path"].Success ? match.Groups["path"].Value.Trim() : "~";
                var label = !string.IsNullOrEmpty(target) ? target : "perangkat aktif";
                return new CommandResult($"Membuka File Manager untuk {label}...", action: $"open_file_manager:{target}:{path}", speak: true);
            }));

        // List Remote Files via Voice/Chat
        Add("list_remote_files",
            @"\b(daftar|list|isi\s+folder|apa\s+saja\s+file(\s+di)?)\s+(folder\s+)?(?!aplikasi\b|app\b|tugas\b|task\b|reminder\b|catatan\b)(?<path>[a-zA-Z0-9_\-\.\/\\~]+)(\s+(di|pada|untuk)\s+(?<device>[a-zA-Z0-9_\-]+))?\b",
            CommandCategory.SYSTEM_CONTROL, 115,
            new InlineHandler(async (match, ctx) =>
            {
                var target = match.Groups["device"].Success ? match.Groups["device"].Value.Trim() : null;
                var path = match.Groups["path"].Success ? match.Groups["path"].Value.Trim() : "~";
                var res = await remoteManager.GetRemoteDirectoryListingAsync(target, path);
                if (res.Success && res.Items.Count > 0)
                {
                    var sb = new System.Text.StringBuilder();
                    sb.AppendLine($"📁 Berkas di `{res.CurrentPath}` ({res.Items.Count} item):");
                    foreach (var itm in res.Items.Take(10))
                    {
                        var icon = itm.IsDirectory ? "📁" : "📄";
                        sb.AppendLine($"• {icon} {itm.Name}");
                    }
                    if (res.Items.Count > 10)
                        sb.AppendLine($"... dan {res.Items.Count - 10} item lainnya.");
                    return new CommandResult(sb.ToString().TrimEnd(), action: $"open_file_manager:{target}:{path}", speak: true);
                }
                return new CommandResult($"Tidak dapat membaca folder '{path}': {res.Error}", speak: true);
            }));
    }

    // ─── 14. User Automation (Auto-Login WiFi & Presensi Absen) ───────────────

    private void RegisterUserAutomationPatterns()
    {
        var autoService = new UserAutomationService();

        // 1. WiFi Auto-Login
        Add("wifi_auto_login",
            @"\b(login|masuk|koneksi|hubungkan|auto\s*login)\s+(ke\s+)?(wifi|hotspot|jaringan)(\s+(?<ssid>[a-zA-Z0-9_\-]+))?\b",
            CommandCategory.SYSTEM_CONTROL, 115,
            new InlineHandler(async (match, ctx) =>
            {
                var ssid = match.Groups["ssid"].Success ? match.Groups["ssid"].Value.Trim() : null;
                var res = await autoService.LoginWifiAsync(ssid);
                return new CommandResult(res.Message, action: $"wifi_login:{(res.Success ? "ok" : "fail")}", speak: true);
            }));

        // 2. Set Akun WiFi via Voice: "setel akun wifi user <user> password <pw>"
        Add("wifi_set_credentials",
            @"\b(setel|atur|ganti|ubah|simpan)\s+(akun|user|login)\s+wifi\s+(user|nama)?\s*(?<user>[a-zA-Z0-9_.\-]+)\s+(password|sandi|pass)\s*(?<pass>[^\s]+)\b",
            CommandCategory.SYSTEM_CONTROL, 120,
            new InlineHandler(async (match, ctx) =>
            {
                var user = match.Groups["user"].Value.Trim();
                var pass = match.Groups["pass"].Value.Trim();
                await autoService.ConfigureWifiAsync(user, pass);
                return new CommandResult($"Akun WiFi untuk user {user} berhasil disimpan.", action: "wifi_config:saved", speak: true);
            }));

        // 3. Auto Absen Masuk: "absen sekarang", "absen masuk", "catat absen"
        Add("absen_checkin",
            @"\b(absen|presensi|check\s*in|catat\s+kehadiran)(\s+(masuk|datang|pagi|kantor|sekarang))?\b",
            CommandCategory.TASK_MANAGEMENT, 115,
            new InlineHandler(async (match, ctx) =>
            {
                var res = await autoService.CheckInAttendanceAsync("Masuk");
                return new CommandResult(res.Message, action: $"absen_in:{(res.Success ? "ok" : "fail")}", speak: true);
            }));

        // 4. Auto Absen Pulang: "absen pulang", "absen keluar", "check out"
        Add("absen_checkout",
            @"\b(absen|presensi|check\s*out)\s+(pulang|keluar|sore)\b",
            CommandCategory.TASK_MANAGEMENT, 118,
            new InlineHandler(async (match, ctx) =>
            {
                var res = await autoService.CheckInAttendanceAsync("Pulang");
                return new CommandResult(res.Message, action: $"absen_out:{(res.Success ? "ok" : "fail")}", speak: true);
            }));

        // 5. Set Akun Absen via Voice: "setel akun absen user <user> password <pw>"
        Add("absen_set_credentials",
            @"\b(setel|atur|ganti|ubah|simpan)\s+(akun|user|nip|nim)?\s*(absen|presensi)\s+(user|nip|nim|id)?\s*(?<user>[a-zA-Z0-9_.\-]+)\s+(password|sandi|token|pass)\s*(?<pass>[^\s]+)\b",
            CommandCategory.TASK_MANAGEMENT, 120,
            new InlineHandler(async (match, ctx) =>
            {
                var user = match.Groups["user"].Value.Trim();
                var pass = match.Groups["pass"].Value.Trim();
                await autoService.ConfigureAttendanceAsync(user, pass);
                return new CommandResult($"Akun absensi untuk NIP/User {user} berhasil disimpan.", action: "absen_config:saved", speak: true);
            }));

        // 6. Cek Status Otomatisasi: "status otomatisasi", "status absen", "status login wifi"
        Add("automation_status_check",
            @"\b(status|cek|lihat)\s+(otomatisasi|absen|presensi|wifi\s*login)\b",
            CommandCategory.TASK_MANAGEMENT, 125,
            new InlineHandler(async (match, ctx) =>
            {
                var summary = await autoService.GetStatusSummaryAsync();
                return new CommandResult(summary, action: "automation_status", speak: true);
            }));
    }

    // ─── Helpers ──────────────────────────────────────────────────────────────

    private void Add(string id, string regex, CommandCategory category, int priority, ICommandHandler handler,
        List<string>? permissions = null)
    {
        _patterns.Add(new CommandPattern(id, regex, category, priority, new FinalMarkingHandler(id, handler), permissions));
    }

    public PatternMatch? FindMatch(string input)
    {
        if (string.IsNullOrWhiteSpace(input)) return null;

        foreach (var pattern in _patterns.OrderByDescending(p => p.Priority))
        {
            var match = pattern.Regex.Match(input);
            if (match.Success)
                return new PatternMatch(pattern, match);
        }
        return null;
    }

    public List<PatternMatch> FindAllMatches(string input)
    {
        if (string.IsNullOrWhiteSpace(input)) return new List<PatternMatch>();
        return _patterns
            .OrderByDescending(p => p.Priority)
            .Select(p => new { p, m = p.Regex.Match(input) })
            .Where(x => x.m.Success)
            .Select(x => new PatternMatch(x.p, x.m))
            .ToList();
    }

    public void AddPattern(CommandPattern pattern) => _patterns.Add(pattern);
    public List<CommandPattern> GetPatternsByCategory(CommandCategory category)
        => _patterns.Where(p => p.Category == category).ToList();
    public IReadOnlyList<CommandPattern> GetAllPatterns() => _patterns.AsReadOnly();
    public int GetPatternCount() => _patterns.Count;
    public void ClearPatterns() => _patterns.Clear();

    // ─── 16. Kontrol Perangkat (buka aplikasi apa pun, kirim WA, foto, cari) ──

    private void RegisterDeviceControlPatterns()
    {
        // "buka <aplikasi apa pun>" — fallback setelah pola aplikasi spesifik (prioritas 100).
        Add("device_open_app",
            // Kata benda sehari-hari dikecualikan agar “buka pintu”, “buka puasa”, atau
            // “jalankan misi” tidak dianggap nama aplikasi dan tetap diserahkan ke AI.
            @"^(buka|open|launch|jalankan)\s+(aplikasi\s+)?(?!(pintu|jendela|mata|mulut|puasa|rekening|tabungan|usaha|toko|lahan|jalan|misi|mission|tugas|task|file|folder|dokumen|berkas|link|tautan|situs|website|web|url|halaman|pesan|chat|email|surat|kado|hadiah|bungkus|kotak|tutup|kunci|gembok|lemari|laci|peluang|kesempatan|diskusi|rapat|acara|lowongan|donasi|kelas|kursus|program\s+studi)\b)(?<app>[a-zA-Z0-9 ._\-]{2,30})$",
            CommandCategory.ANDROID_INTEGRATION, 70,
            new InlineHandler((match, ctx) =>
            {
                var app = match.Groups["app"].Value.Trim();
                return Task.FromResult(new CommandResult(
                    $"Mencari aplikasi “{app}” di perangkat…", action: $"open_app:{app}", speak: true));
            }));

        // "kirim wa ke budi bilang aku telat" / "wa budi: aku telat"
        Add("device_whatsapp_text",
            @"\b(kirim\s*(pesan|chat|wa|whatsapp)|wa|whatsapp)\s+(ke\s+)?(?<name>[^:]{2,40}?)\s*(:|\bbilang\b|\bpesan\b|\bisi\b|\bkatakan\b)\s*(?<text>.+)$",
            CommandCategory.CONTACT_MANAGEMENT, 120,
            new InlineHandler((match, ctx) =>
            {
                var name = match.Groups["name"].Value.Trim();
                var text = match.Groups["text"].Value.Trim();
                return Task.FromResult(new CommandResult(
                    $"Menyiapkan WhatsApp ke {name}…", action: $"wa_send:{name}:{text}", speak: true));
            }));

        // "foto" / "ambil foto" / "selfie"
        Add("device_take_photo",
            @"\b(selfie|kamera\s+depan|camera\s+depan|foto\s+depan)\b",
            CommandCategory.ANDROID_INTEGRATION, 105,
            new InlineHandler((match, ctx) =>
            {
                return Task.FromResult(new CommandResult(
                    "Membuka kamera depan…", action: "take_photo:front", speak: true));
            }));

        // "cari kontak budi" / "nomor budi"
        Add("device_find_contact",
            @"\b((cari|cek|lihat|berapa)\s+)?(kontak|nomor\s*(hp|telepon|telpon)?|no\.?\s*hp)\s+(?<name>[a-zA-Z0-9 ._\-]{2,40})$",
            CommandCategory.CONTACT_MANAGEMENT, 110,
            new InlineHandler((match, ctx) =>
            {
                var name = match.Groups["name"].Value.Trim();
                return Task.FromResult(new CommandResult(
                    $"Mencari kontak “{name}”…", action: $"find_contact:{name}", speak: true));
            }));

        // "aplikasi apa saja yang terpasang"
        Add("device_list_apps",
            @"\bdaftar\s+(aplikasi|app)\b|\b(aplikasi|app)\s+apa\s*(saja|aja)?(\s+(yang\s+)?(terpasang|terinstal|ada|di\s*(hp|ponsel|perangkat)))?\b|\b(aplikasi|app)\s+yang\s+(terpasang|terinstal|ada)\b",
            CommandCategory.ANDROID_INTEGRATION, 108,
            new InlineHandler((match, ctx) =>
                Task.FromResult(new CommandResult("Mengambil daftar aplikasi terpasang…", action: "list_apps", speak: true))));

        // "aktifkan bantuan ketuk" → buka pengaturan Aksesibilitas
        Add("device_a11y_setup",
            @"\b(aktifkan|nyalakan|setel|atur|matikan)\s+(bantuan\s+)?(ketuk|aksesibilitas|accessibility|kirim\s*otomatis)\b",
            CommandCategory.SYSTEM_CONTROL, 118,
            new InlineHandler((match, ctx) =>
                Task.FromResult(new CommandResult(
                    "Membuka Pengaturan Aksesibilitas. Nyalakan “VIRA — Bantuan Ketuk & Ketik” di sana agar saya bisa menekan tombol kirim untuk Anda.",
                    action: "a11y_settings", speak: true))));
    }
}

/// <summary>Menandai hasil nyata (kesehatan, drone, mode, Strava, cuaca, berita) sebagai Final agar disampaikan langsung.</summary>
public sealed class FinalMarkingHandler : ICommandHandler
{
    private static readonly string[] Prefixes = { "task_", "remind_", "note_", "event_", "alert_", "schedule_", "daily_", "eagle_", "health_", "pilot_", "vira_", "strava_", "workout_", "smartband_", "query_weather", "query_news" };
    private static readonly HashSet<string> NeedsUi = new() { "event_add", "health_connect_band", "strava_connect", "eagle_gcs_hud", "eagle_quick_actions" };
    private readonly string _id; private readonly ICommandHandler _inner;
    public FinalMarkingHandler(string id, ICommandHandler inner) { _id = id; _inner = inner; }
    public async Task<CommandResult> HandleAsync(System.Text.RegularExpressions.Match match, ConversationContext context)
    {
        var r = await _inner.HandleAsync(match, context);
        if (!r.DeferToAi && !NeedsUi.Contains(_id) && Prefixes.Any(p => _id.StartsWith(p, StringComparison.Ordinal))) r.Final = true;
        return r;
    }
}

/// <summary>
/// Handler inline — untuk pattern sederhana yang tidak butuh class terpisah.
/// </summary>
public class InlineHandler : ICommandHandler
{
    private readonly Func<System.Text.RegularExpressions.Match, ConversationContext, Task<CommandResult>> _func;

    public InlineHandler(Func<System.Text.RegularExpressions.Match, ConversationContext, Task<CommandResult>> func)
    {
        _func = func;
    }

    public Task<CommandResult> HandleAsync(System.Text.RegularExpressions.Match match, ConversationContext context)
        => _func(match, context);
}
