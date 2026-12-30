using Android.App;
using Android.Widget;
using VIRA.Mobile.SharedServices;

namespace VIRA.Mobile.Activities;

/// <summary>Pintu tunggal untuk tombol UI yang mengirim perintah drone: validasi + dialog konfirmasi untuk perintah berbahaya.</summary>
public static class DangerousUi
{
    /// <summary>Jalankan <paramref name="send"/> langsung bila aman; tampilkan dialog konfirmasi bila berbahaya; tolak bila tidak valid.</summary>
    public static Task RunAsync(Activity act, string target, string cmd, Func<Task> send)
    {
        var err = DangerousCommandGate.Validate(cmd);
        if (err != null)
        {
            act.RunOnUiThread(() => Toast.MakeText(act, err, ToastLength.Long)?.Show());
            return Task.CompletedTask;
        }
        if (!DangerousCommandGate.RequiresConfirmation(cmd)) return send();

        var note = HealthService.Instance.PilotReadinessNote();
        var msg = $"{DangerousCommandGate.Describe(cmd)}\nPerangkat: {target}\n\nPastikan area aman." + (note == null ? "" : $"\n\n⚠️ {note}");
        // Dialog wajib dibangun di UI thread — pemanggil bisa datang dari task latar.
        act.RunOnUiThread(() =>
            new AlertDialog.Builder(act)
                .SetTitle("⚠️ Konfirmasi perintah drone")!
                .SetMessage(msg)!
                .SetPositiveButton("Kirim", async (s, e) => { try { await send(); } catch (Exception ex) { Toast.MakeText(act, ex.Message, ToastLength.Long)?.Show(); } })!
                .SetNegativeButton("Batal", (s, e) => { })!
                .Show());
        return Task.CompletedTask;
    }

    /// <summary>
    /// Dialog konfirmasi umum (bukan drone), mis. untuk menjalankan perintah shell di PC.
    /// Mengembalikan teks hasil, atau pesan pembatalan bila pengguna menolak.
    /// </summary>
    public static Task<string> ConfirmAsync(Activity act, string title, string message, string positive, Func<Task<string>> run)
    {
        var tcs = new TaskCompletionSource<string>();
        act.RunOnUiThread(() =>
        {
            if (act.IsFinishing || act.IsDestroyed)
            {
                tcs.TrySetResult("Dibatalkan — layar sudah ditutup.");
                return;
            }
            new AlertDialog.Builder(act)
                .SetTitle(title)!
                .SetMessage(message)!
                .SetPositiveButton(positive, async (s, e) =>
                {
                    try { tcs.TrySetResult(await run()); }
                    catch (Exception ex) { tcs.TrySetResult($"❌ Gagal: {ex.Message}"); }
                })!
                .SetNegativeButton("Batal", (s, e) => tcs.TrySetResult("Dibatalkan."))!
                .SetCancelable(false)!
                .Show();
        });
        return tcs.Task;
    }
}
