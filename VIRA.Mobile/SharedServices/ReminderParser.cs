using System.Globalization;
using System.Text.RegularExpressions;

namespace VIRA.Mobile.SharedServices;

/// <summary>Mengurai kalimat pengingat berbahasa Indonesia menjadi (judul, waktu). Murni, mudah diuji.</summary>
public static class ReminderParser
{
    private static readonly Regex InN = new(@"\bdalam\s+(?<n>\d{1,4})\s*(?<u>menit|jam|hari)\b", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static readonly Regex AtTime = new(@"\b(?:pada\s+)?(?:pukul|jam)\s*(?<h>\d{1,2})(?:[:.](?<m>\d{2}))?\s*(?<p>pagi|siang|sore|malam)?\b", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static readonly Regex Tomorrow = new(@"\b(besok|esok)\b", RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static readonly Regex Lead = new(@"^\s*(untuk\s+|agar\s+supaya\s+|agar\s+|supaya\s+|bahwa\s+)", RegexOptions.IgnoreCase | RegexOptions.Compiled);

    public sealed record Result(string Title, DateTime Due);

    public static Result? Parse(string? text, DateTime now)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;
        DateTime? due = null;
        string rest = text;

        var m = InN.Match(text);
        if (m.Success)
        {
            var n = int.Parse(m.Groups["n"].Value, CultureInfo.InvariantCulture);
            due = m.Groups["u"].Value.ToLowerInvariant() switch
            {
                "menit" => now.AddMinutes(n),
                "jam" => now.AddHours(n),
                _ => now.AddDays(n)
            };
            rest = text.Remove(m.Index, m.Length);
        }
        else
        {
            var t = AtTime.Match(text);
            if (t.Success)
            {
                var h = int.Parse(t.Groups["h"].Value, CultureInfo.InvariantCulture);
                var min = t.Groups["m"].Success ? int.Parse(t.Groups["m"].Value, CultureInfo.InvariantCulture) : 0;
                var part = t.Groups["p"].Success ? t.Groups["p"].Value.ToLowerInvariant() : "";
                if (min > 59 || h > 24) return null;
                var addDays = 0;
                if (part is "sore" or "malam" && h < 12) h += 12;            // 5 sore → 17, 8 malam → 20
                else if (part == "malam" && h == 12) { h = 0; addDays = 1; }  // 12 malam = tengah malam berikutnya
                else if (part == "siang" && h < 11) h += 12;                 // 1 siang → 13
                else if (part == "pagi" && h == 12) h = 0;
                if (h == 24) { h = 0; addDays = 1; }
                var explicitTomorrow = Tomorrow.IsMatch(text);
                var baseDay = (explicitTomorrow ? now.Date.AddDays(1) : now.Date).AddDays(addDays);
                var candidate = baseDay.AddHours(h).AddMinutes(min);
                if (candidate <= now && !explicitTomorrow)
                {
                    // "jam 5" tanpa keterangan: coba sore hari ini dulu, baru besok
                    if (part == "" && h is >= 1 and <= 11 && candidate.AddHours(12) > now) candidate = candidate.AddHours(12);
                    else candidate = candidate.AddDays(1);
                }
                due = candidate;
                rest = text.Remove(t.Index, t.Length);
            }
        }
        if (due == null) return null;

        rest = Tomorrow.Replace(rest, " ");
        rest = Regex.Replace(rest, @"\s+", " ").Trim(' ', ',', '.', '-');
        rest = Lead.Replace(rest, "").Trim();
        rest = Regex.Replace(rest, @"\b(pada|nanti|ya|dong|tolong)\s*$", "", RegexOptions.IgnoreCase).Trim(' ', ',', '.');
        if (rest.Length == 0) rest = "Pengingat";
        if (rest.Length > 120) rest = rest[..120];
        return new Result(char.ToUpper(rest[0], CultureInfo.InvariantCulture) + rest[1..], due.Value);
    }
}
