using VIRA.Mobile.SharedModels;
using VIRA.Mobile.SharedServices;
using Xunit;

namespace VIRA.Mobile.Tests.Health;

public class ReminderParserTests
{
    private static readonly DateTime Now = new(2026, 12, 29, 14, 30, 0); // Selasa 14:30

    [Theory]
    [InlineData("minum obat jam 8 malam", 20, 0, 0, "Minum obat")]
    [InlineData("rapat jam 10:30 pagi", 10, 30, 1, "Rapat")]         // 10:30 pagi sudah lewat → besok
    [InlineData("telepon ibu pukul 17.45", 17, 45, 0, "Telepon ibu")]
    [InlineData("makan siang jam 1 siang", 13, 0, 1, "Makan siang")]   // 13:00 sudah lewat → besok
    [InlineData("olahraga besok jam 6 pagi", 6, 0, 1, "Olahraga")]
    [InlineData("kirim laporan jam 5 sore", 17, 0, 0, "Kirim laporan")]
    [InlineData("tidur jam 12 malam", 0, 0, 1, "Tidur")]              // 12 malam = tengah malam berikutnya
    [InlineData("sahur jam 12 pagi", 0, 0, 1, "Sahur")]
    public void ParsesClockTimes(string text, int h, int m, int dayOffset, string title)
    {
        var r = ReminderParser.Parse(text, Now);
        Assert.NotNull(r);
        Assert.Equal(Now.Date.AddDays(dayOffset).AddHours(h).AddMinutes(m), r!.Due);
        Assert.Equal(title, r.Title);
        Assert.True(r.Due > Now, "pengingat tidak boleh di masa lalu");
    }

    [Fact] public void BareHour_AssumesNextOccurrence_NotPast()
    {
        var r = ReminderParser.Parse("cek server jam 5", Now)!;   // 14:30 sekarang → jam 5 = 17:00 hari ini
        Assert.Equal(Now.Date.AddHours(17), r.Due);
    }

    [Theory]
    [InlineData("telepon ibu dalam 30 menit", 30 * 60)]
    [InlineData("cek oven dalam 2 jam", 2 * 3600)]
    [InlineData("bayar tagihan dalam 3 hari", 3 * 86400)]
    public void ParsesRelative(string text, int seconds)
        => Assert.Equal(Now.AddSeconds(seconds), ReminderParser.Parse(text, Now)!.Due);

    [Theory] [InlineData("")] [InlineData("   ")] [InlineData(null)] [InlineData("beli susu")] [InlineData("rapat jam 25")] [InlineData("rapat jam 9:75")]
    public void ReturnsNull_WhenNoUsableTime(string? text) => Assert.Null(ReminderParser.Parse(text, Now));

    [Fact] public void StripsFillerWords()
        => Assert.Equal("Telepon ibu", ReminderParser.Parse("untuk telepon ibu dalam 10 menit", Now)!.Title);

    [Fact] public void TitleOnlyTime_GetsDefaultTitle()
        => Assert.Equal("Pengingat", ReminderParser.Parse("dalam 5 menit", Now)!.Title);

    [Fact] public void VeryLongTitle_IsTruncated()
        => Assert.True(ReminderParser.Parse(new string('x', 500) + " dalam 5 menit", Now)!.Title.Length <= 120);
}

public class TaskManagerTests
{
    [Fact] public void PersistsAcrossInstances_AndReloads()
    {
        var path = Path.Combine(Path.GetTempPath(), $"vira-tasks-{Guid.NewGuid():N}.json");
        try
        {
            var a = new TaskManager(); a.UsePath(path);
            a.AddTask("A", TaskPriority.HIGH, new DateTime(2026, 12, 30, 9, 0, 0)); a.AddTask("B");
            var b = new TaskManager(); b.UsePath(path);
            Assert.Equal(2, b.GetTaskCount());
            Assert.Equal(new DateTime(2026, 12, 30, 9, 0, 0), b.GetAllTasks().First(t => t.Title == "A").DueDate);
        }
        finally { File.Delete(path); }
    }

    [Fact] public void CorruptFile_StartsEmpty_NoCrash()
    {
        var path = Path.Combine(Path.GetTempPath(), $"vira-tasks-{Guid.NewGuid():N}.json");
        File.WriteAllText(path, "][ bukan json");
        try { var t = new TaskManager(); t.UsePath(path); Assert.Equal(0, t.GetTaskCount()); t.AddTask("ok"); Assert.Equal(1, t.GetTaskCount()); }
        finally { File.Delete(path); }
    }

    [Fact] public void Events_FireOnAdd_Complete_Delete()
    {
        var t = new TaskManager(); var added = new List<string>(); var removed = new List<string>();
        t.Added += x => added.Add(x.Title); t.Removed += x => removed.Add(x.Title);
        t.AddTask("satu"); t.AddTask("dua"); t.AddTask("tiga");
        t.CompleteTaskByTitle("satu"); t.DeleteTaskByTitle("dua");
        Assert.Equal(new[] { "satu", "dua", "tiga" }, added);
        Assert.Equal(new[] { "satu", "dua" }, removed);
        Assert.False(t.CompleteTaskByTitle("satu") != null); // sudah selesai → tidak memicu lagi
        Assert.Equal(2, removed.Count);
    }

    [Fact] public void FaultyEventHandler_DoesNotBreakOperation()
    {
        var t = new TaskManager(); t.Added += _ => throw new InvalidOperationException("boom");
        var task = t.AddTask("tetap tersimpan");
        Assert.Equal(1, t.GetTaskCount()); Assert.NotNull(task);
    }

    [Fact] public async Task ConcurrentAdds_AreSafe()
    {
        var t = new TaskManager();
        await Task.WhenAll(Enumerable.Range(0, 50).Select(i => Task.Run(() => { t.AddTask("t" + i); t.GetActiveTasks(); })));
        Assert.Equal(50, t.GetTaskCount());
    }
}

[Collection("global-state")]
public class LocalAnswersTests : IDisposable
{
    private static readonly DateTime Now = new(2026, 12, 29, 9, 0, 0);
    public LocalAnswersTests() { LocalAnswers.BatteryProvider = () => null; LocalAnswers.CalendarProvider = (_, _) => null; }
    public void Dispose() { LocalAnswers.BatteryProvider = () => null; LocalAnswers.CalendarProvider = (_, _) => null; }

    [Fact] public void Battery_Unavailable_IsHonest() => Assert.Contains("tidak bisa membaca", LocalAnswers.Battery());
    [Fact] public void Battery_Reports_RealValue()
    {
        LocalAnswers.BatteryProvider = () => (42, false);
        Assert.Contains("42%", LocalAnswers.Battery());
        LocalAnswers.BatteryProvider = () => (10, false); Assert.Contains("rendah", LocalAnswers.Battery());
        LocalAnswers.BatteryProvider = () => (80, true); Assert.Contains("mengisi", LocalAnswers.Battery());
    }

    [Fact] public void Schedule_NoPermission_SaysSo_NotInventedEvents()
    {
        var r = LocalAnswers.Schedule(Now, new TaskManager());
        Assert.Contains("tidak dapat dibaca", r); Assert.DoesNotContain("Meeting", r);
    }

    [Fact] public void Schedule_ListsRealEvents_AndDueTasks()
    {
        LocalAnswers.CalendarProvider = (_, _) => new() {
            new(Now.AddHours(3), Now.AddHours(4), "Sidang proyek", "Ruang 2", false),
            new(Now.Date, Now.Date.AddDays(1), "Libur", null, true) };
        var tm = new TaskManager(); tm.AddTask("Kumpulkan laporan", TaskPriority.HIGH, Now.AddHours(5));
        var r = LocalAnswers.Schedule(Now, tm);
        Assert.Contains("12:00 — Sidang proyek (Ruang 2)", r); Assert.Contains("Seharian — Libur", r); Assert.Contains("Kumpulkan laporan", r);
    }

    [Fact] public void Schedule_EmptyCalendar_SaysNoEvents()
    {
        LocalAnswers.CalendarProvider = (_, _) => new();
        Assert.Contains("tidak ada acara", LocalAnswers.Schedule(Now, new TaskManager()));
    }

    [Fact] public void Tasks_And_Summary()
    {
        var tm = new TaskManager(); tm.AddTask("Beli tinta", TaskPriority.MEDIUM, Now.AddDays(-1)); tm.AddTask("Lunas", TaskPriority.LOW); tm.CompleteTaskByTitle("Lunas");
        Assert.Contains("lewat tenggat", LocalAnswers.Tasks(tm, Now));
        Assert.Equal("Tidak ada tugas aktif. 🎉", LocalAnswers.Tasks(new TaskManager(), Now));
        var sum = LocalAnswers.DailySummary(Now, tm);
        Assert.Contains("1 aktif", sum);
    }

    [Theory]
    [InlineData(0, "hari ini")] [InlineData(1, "besok")]
    public void FormatDue(int dayOffset, string word) => Assert.Contains(word, LocalAnswers.FormatDue(Now.Date.AddDays(dayOffset).AddHours(15), Now));
}

[Collection("global-state")]
public class DailyPatternTests
{
    private static PatternRegistry Reg(TaskManager tm) => new(tm, new WeatherApiService(new HttpClient()), new NewsApiService(new HttpClient()));
    private static async Task<CommandResult> Run(PatternRegistry r, string input)
    { var m = r.FindMatch(input); Assert.NotNull(m); return await m!.Pattern.Handler.HandleAsync(m.Match, new ConversationContext()); }

    [Fact] public async Task RemindMe_CreatesTaskWithDue()
    {
        var tm = new TaskManager(); var r = await Run(Reg(tm), "ingatkan saya minum obat dalam 20 menit");
        Assert.Contains("ingatkan", r.Response.ToLower()); Assert.True(r.Final);
        var t = tm.GetActiveTasks().Single(); Assert.Equal("Minum obat", t.Title);
        Assert.InRange((t.DueDate!.Value - DateTime.Now).TotalMinutes, 19, 21);
    }

    [Fact] public async Task RemindMe_WithoutTime_AsksWhen_NoTaskCreated()
    {
        var tm = new TaskManager(); var r = await Run(Reg(tm), "ingatkan saya beli susu");
        Assert.Contains("Kapan", r.Response); Assert.Equal(0, tm.GetTaskCount());
    }

    [Fact] public async Task TaskAdd_WithTime_SetsDue()
    {
        var tm = new TaskManager(); await Run(Reg(tm), "tambah tugas kirim email dalam 1 jam");
        Assert.NotNull(tm.GetActiveTasks().Single().DueDate);
    }

    [Fact] public async Task NoteAdd_ReallySaves()
    {
        var tm = new TaskManager(); var r = await Run(Reg(tm), "catat: password wifi tamu 1234");
        Assert.Contains("Catatan: password wifi tamu 1234", tm.GetActiveTasks().Single().Title);
        Assert.True(r.Final);
    }

    [Fact] public async Task EventAdd_BuildsCalendarAction_NotFalseClaim()
    {
        var r = await Run(Reg(new TaskManager()), "tambah event rapat tim jam 10:00");
        Assert.StartsWith("event_add:", r.Action as string); Assert.DoesNotContain("ditambahkan ke kalender", r.Response); Assert.False(r.Final);
    }

    [Theory] [InlineData("jadwal hari ini")] [InlineData("ringkas hari ini")] [InlineData("cek baterai berapa")]
    public async Task LocalAnswers_AreFinal_NotDeferred(string input)
    { var r = await Run(Reg(new TaskManager()), input); Assert.False(r.DeferToAi); Assert.True(r.Final); Assert.NotEmpty(r.Response); }
}
