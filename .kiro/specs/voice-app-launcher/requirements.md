# Requirements Document

## Pendahuluan

Fitur **Voice Command App Launcher** memungkinkan pengguna VIRA membuka aplikasi Android (WhatsApp, Instagram, Chrome, Kamera) menggunakan perintah suara dalam Bahasa Indonesia maupun campuran Indonesia-Inggris. Fitur ini memanfaatkan arsitektur yang sudah ada: `PatternRegistry` untuk pencocokan pola, `OpenAppHandler` untuk menghasilkan `CommandResult`, dan `MainActivity.ExecuteOpenAppAction()` untuk mengeksekusi Android Intent.

Fokus requirements ini adalah:
1. Memastikan cakupan variasi ucapan Bahasa Indonesia sudah lengkap
2. Mendefinisikan behavior saat app terinstall vs tidak terinstall
3. Mendefinisikan feedback TTS yang diberikan ke pengguna
4. Mendefinisikan error handling yang tepat
5. Mendefinisikan correctness properties untuk property-based testing

---

## Glosarium

- **PatternRegistry**: Komponen yang menyimpan semua `CommandPattern` dan menyediakan method `FindMatch(input)` untuk mencocokkan input teks dengan pola regex.
- **CommandPattern**: Satu entri dalam `PatternRegistry`, berisi ID, regex, kategori, prioritas, dan handler.
- **OpenAppHandler**: `ICommandHandler` yang menerima `AppTarget` dan menghasilkan `CommandResult` berisi `OpenAppAction`.
- **OpenAppAction**: Data payload yang membawa informasi target app (package name, label, fallback URL).
- **AppTarget**: Enum dengan nilai `WhatsApp`, `Instagram`, `Chrome`, `Camera`.
- **CommandResult**: Objek hasil pemrosesan perintah, berisi `response` (teks TTS), `action` (payload), `confidence`, dan flag `speak`.
- **ExecuteOpenAppAction**: Method di `MainActivity` yang mengeksekusi Android Intent berdasarkan `OpenAppAction`.
- **Android Intent**: Mekanisme Android untuk meluncurkan aplikasi atau komponen lain.
- **PackageManager**: Layanan Android untuk mengecek apakah suatu aplikasi terinstall berdasarkan package name.
- **Fallback URL**: URL yang dibuka di browser jika aplikasi target tidak terinstall.
- **TTS**: Text-to-Speech — layanan yang mengubah teks menjadi suara yang diucapkan VIRA.
- **MediaStore Intent**: Android Intent khusus untuk membuka kamera (`ACTION_IMAGE_CAPTURE`), tidak bergantung pada package name.
- **HybridMessageProcessor**: Komponen yang mengatur alur pemrosesan: rule-based dulu, lalu AI jika confidence < 0.8.

---

## Requirements

### Requirement 1: Pengenalan Perintah Buka WhatsApp

**User Story:** Sebagai pengguna VIRA, saya ingin membuka WhatsApp dengan perintah suara menggunakan berbagai variasi ucapan Bahasa Indonesia, agar saya tidak perlu mengingat satu frasa spesifik.

#### Acceptance Criteria

1. WHEN pengguna mengucapkan salah satu dari frasa berikut: `"buka whatsapp"`, `"buka wa"`, `"open whatsapp"`, `"launch whatsapp"`, `"jalankan whatsapp"`, `"nyalakan whatsapp"`, `"buka whats app"`, THEN THE PatternRegistry SHALL mencocokkan input tersebut dengan pattern `open_whatsapp`.

2. WHEN THE PatternRegistry mencocokkan pattern `open_whatsapp`, THE OpenAppHandler SHALL menghasilkan `CommandResult` dengan `action` bertipe `OpenAppAction` dan `Target` bernilai `AppTarget.WhatsApp`.

3. THE OpenAppAction untuk WhatsApp SHALL memiliki `Package` bernilai `"com.whatsapp"` dan `FallbackUrl` bernilai `"https://wa.me"`.

4. WHEN THE PatternRegistry menerima input yang tidak mengandung kata kerja pembuka (`buka`, `open`, `launch`, `jalankan`, `nyalakan`) diikuti nama WhatsApp, THEN THE PatternRegistry SHALL tidak mencocokkan pattern `open_whatsapp`.

---

### Requirement 2: Pengenalan Perintah Buka Instagram

**User Story:** Sebagai pengguna VIRA, saya ingin membuka Instagram dengan berbagai variasi ucapan termasuk singkatan populer, agar perintah terasa natural.

#### Acceptance Criteria

1. WHEN pengguna mengucapkan salah satu dari frasa berikut: `"buka instagram"`, `"buka ig"`, `"buka insta"`, `"open instagram"`, `"launch instagram"`, `"jalankan instagram"`, THEN THE PatternRegistry SHALL mencocokkan input tersebut dengan pattern `open_instagram`.

2. WHEN THE PatternRegistry mencocokkan pattern `open_instagram`, THE OpenAppHandler SHALL menghasilkan `CommandResult` dengan `action` bertipe `OpenAppAction` dan `Target` bernilai `AppTarget.Instagram`.

3. THE OpenAppAction untuk Instagram SHALL memiliki `Package` bernilai `"com.instagram.android"` dan `FallbackUrl` bernilai `"https://instagram.com"`.

---

### Requirement 3: Pengenalan Perintah Buka Chrome / Browser

**User Story:** Sebagai pengguna VIRA, saya ingin membuka browser dengan menyebutkan nama Chrome atau kata "browser" atau "internet", agar perintah terasa intuitif.

#### Acceptance Criteria

1. WHEN pengguna mengucapkan salah satu dari frasa berikut: `"buka chrome"`, `"buka browser"`, `"buka internet"`, `"buka google chrome"`, `"open chrome"`, `"launch browser"`, `"jalankan chrome"`, THEN THE PatternRegistry SHALL mencocokkan input tersebut dengan pattern `open_chrome`.

2. WHEN THE PatternRegistry mencocokkan pattern `open_chrome`, THE OpenAppHandler SHALL menghasilkan `CommandResult` dengan `action` bertipe `OpenAppAction` dan `Target` bernilai `AppTarget.Chrome`.

3. THE OpenAppAction untuk Chrome SHALL memiliki `Package` bernilai `"com.android.chrome"` dan `FallbackUrl` bernilai `"https://google.com"`.

---

### Requirement 4: Pengenalan Perintah Buka Kamera

**User Story:** Sebagai pengguna VIRA, saya ingin membuka kamera dengan berbagai variasi ucapan termasuk kata "foto" dan "selfie", agar perintah terasa natural saat ingin mengambil gambar.

#### Acceptance Criteria

1. WHEN pengguna mengucapkan salah satu dari frasa berikut: `"buka kamera"`, `"buka camera"`, `"ambil foto"`, `"ambil selfie"`, `"nyalakan kamera"`, `"open camera"`, `"launch camera"`, `"jalankan kamera"`, THEN THE PatternRegistry SHALL mencocokkan input tersebut dengan pattern `open_camera`.

2. WHEN THE PatternRegistry mencocokkan pattern `open_camera`, THE OpenAppHandler SHALL menghasilkan `CommandResult` dengan `action` bertipe `OpenAppAction` dan `Target` bernilai `AppTarget.Camera`.

3. THE OpenAppAction untuk Camera SHALL memiliki `Package` bernilai string kosong (`""`), karena kamera menggunakan MediaStore Intent, bukan package name.

---

### Requirement 5: Eksekusi Android Intent saat App Terinstall

**User Story:** Sebagai pengguna VIRA, saya ingin aplikasi yang saya minta langsung terbuka jika sudah terinstall di HP saya, tanpa langkah tambahan.

#### Acceptance Criteria

1. WHEN `ExecuteOpenAppAction` dipanggil dengan `OpenAppAction` yang memiliki `Package` tidak kosong, AND THE PackageManager menemukan aplikasi dengan package tersebut, THEN THE MainActivity SHALL memanggil `StartActivity` dengan intent yang diperoleh dari `PackageManager.GetLaunchIntentForPackage(package)`.

2. WHEN `ExecuteOpenAppAction` dipanggil dengan `OpenAppAction` yang memiliki `Target` bernilai `AppTarget.Camera`, THEN THE MainActivity SHALL memanggil `StartActivity` dengan intent `MediaStore.ActionImageCapture`, tanpa menggunakan package name.

3. WHEN THE MainActivity memanggil `StartActivity` untuk membuka aplikasi target, THE OpenAppHandler SHALL telah menghasilkan `CommandResult` dengan `response` berupa teks konfirmasi dalam format `"Oke, membuka {Label}..."` dan flag `speak` bernilai `true`.

---

### Requirement 6: Fallback saat App Tidak Terinstall

**User Story:** Sebagai pengguna VIRA, saya ingin mendapat respons yang berguna ketika aplikasi yang saya minta tidak terinstall, agar saya tidak bingung kenapa tidak ada yang terjadi.

#### Acceptance Criteria

1. WHEN `ExecuteOpenAppAction` dipanggil dengan `OpenAppAction` yang memiliki `Package` tidak kosong, AND THE PackageManager tidak menemukan aplikasi dengan package tersebut, AND `FallbackUrl` tidak kosong, THEN THE MainActivity SHALL membuka `FallbackUrl` menggunakan `Intent.ActionView`.

2. WHEN `ExecuteOpenAppAction` dipanggil dengan `OpenAppAction` yang memiliki `Package` tidak kosong, AND THE PackageManager tidak menemukan aplikasi dengan package tersebut, AND `FallbackUrl` kosong, THEN THE MainActivity SHALL menampilkan pesan Toast `"{Label} tidak terinstall"`.

3. WHEN `ExecuteOpenAppAction` dipanggil dengan `OpenAppAction` yang memiliki `Target` bernilai `AppTarget.Camera`, AND tidak ada aplikasi yang dapat menangani intent `MediaStore.ActionImageCapture`, THEN THE MainActivity SHALL menampilkan pesan Toast `"Aplikasi kamera tidak ditemukan"`.

---

### Requirement 7: Feedback TTS ke Pengguna

**User Story:** Sebagai pengguna VIRA, saya ingin mendengar konfirmasi suara ketika VIRA memproses perintah saya, agar saya tahu perintah berhasil dikenali.

#### Acceptance Criteria

1. WHEN THE OpenAppHandler memproses perintah buka WhatsApp, THE OpenAppHandler SHALL menghasilkan `CommandResult` dengan `response` bernilai `"Oke, membuka WhatsApp..."` dan `speak` bernilai `true`.

2. WHEN THE OpenAppHandler memproses perintah buka Instagram, THE OpenAppHandler SHALL menghasilkan `CommandResult` dengan `response` bernilai `"Oke, membuka Instagram..."` dan `speak` bernilai `true`.

3. WHEN THE OpenAppHandler memproses perintah buka Chrome, THE OpenAppHandler SHALL menghasilkan `CommandResult` dengan `response` bernilai `"Oke, membuka Chrome..."` dan `speak` bernilai `true`.

4. WHEN THE OpenAppHandler memproses perintah buka Kamera, THE OpenAppHandler SHALL menghasilkan `CommandResult` dengan `response` bernilai `"Oke, membuka Kamera..."` dan `speak` bernilai `true`.

5. THE OpenAppHandler SHALL menghasilkan `CommandResult` dengan `confidence` bernilai `1.0` untuk semua perintah buka aplikasi, karena pattern matching bersifat deterministik.

---

### Requirement 8: Error Handling saat Intent Gagal

**User Story:** Sebagai pengguna VIRA, saya ingin mendapat pesan error yang jelas jika terjadi kegagalan teknis saat membuka aplikasi, agar saya tahu ada masalah dan tidak menunggu tanpa respons.

#### Acceptance Criteria

1. IF `ExecuteOpenAppAction` melempar exception saat memanggil `StartActivity`, THEN THE MainActivity SHALL menampilkan pesan Toast `"Gagal membuka {Label}"`.

2. IF `ExecuteOpenAppAction` melempar exception saat memanggil `StartActivity`, THEN THE MainActivity SHALL mencatat error ke Android log dengan tag `"VIRA_MainActivity"` dan level `Error`.

3. IF exception terjadi di dalam `ExecuteOpenAppAction`, THEN THE MainActivity SHALL tetap berjalan normal dan tidak crash, sehingga pengguna dapat mencoba perintah lain.

---

### Requirement 9: Integrasi dengan HybridMessageProcessor

**User Story:** Sebagai developer VIRA, saya ingin perintah buka aplikasi diproses oleh rule-based processor dengan confidence tinggi, agar tidak membuang quota AI API untuk perintah sederhana.

#### Acceptance Criteria

1. WHEN THE HybridMessageProcessor menerima input yang cocok dengan salah satu pattern app launcher, THE RuleBasedProcessor SHALL menghasilkan `RuleBasedResult` dengan `Confidence` bernilai `1.0`.

2. WHEN THE HybridMessageProcessor menerima `RuleBasedResult` dengan `Confidence` >= `0.8`, THE HybridMessageProcessor SHALL langsung mengembalikan hasil tersebut tanpa memanggil AI service.

3. THE PatternRegistry SHALL mendaftarkan semua pattern app launcher dengan prioritas `100`, sehingga pattern ini dievaluasi sebelum pattern dengan prioritas lebih rendah.

---

## Correctness Properties untuk Property-Based Testing

Bagian ini mendefinisikan properti yang dapat diverifikasi menggunakan property-based testing (misalnya dengan library seperti FsCheck untuk C#).

### Property 1: Setiap valid command selalu menghasilkan match (Completeness)

Untuk setiap string input yang merupakan variasi valid dari perintah buka aplikasi (dihasilkan dari kombinasi kata kerja dan nama app yang terdaftar), `PatternRegistry.FindMatch(input)` SHALL selalu mengembalikan `PatternMatch` yang tidak null.

```
// Contoh generator:
// kata_kerja ∈ {"buka", "open", "launch", "jalankan", "nyalakan"}
// nama_app ∈ {"whatsapp", "wa", "instagram", "ig", "chrome", "browser", "kamera", "camera"}
// input = $"{kata_kerja} {nama_app}"
// PROPERTY: FindMatch(input) != null
```

### Property 2: Tidak ada false positive untuk input non-perintah (Precision)

Untuk setiap string input yang tidak mengandung kombinasi kata kerja pembuka diikuti nama aplikasi yang terdaftar, `PatternRegistry.FindMatch(input)` SHALL mengembalikan `null` atau match dengan pattern selain app launcher.

```
// PROPERTY: input yang tidak mengandung pola app launcher
//           → FindMatch(input)?.Pattern.Id tidak mengandung "open_"
```

### Property 3: Konsistensi AppTarget → Package → Label (Invariant)

Untuk setiap nilai `AppTarget`, `OpenAppAction.Package` dan `OpenAppAction.Label` SHALL selalu mengembalikan nilai yang sama dan tidak null/kosong (kecuali Camera yang Package-nya memang kosong by design).

```
// PROPERTY: ∀ target ∈ AppTarget:
//   new OpenAppAction { Target = target }.Label != null
//   new OpenAppAction { Target = target }.Label != ""
//   target != Camera → new OpenAppAction { Target = target }.Package != ""
```

### Property 4: CommandResult selalu memiliki speak=true dan confidence=1.0 (Invariant)

Untuk setiap `AppTarget`, `OpenAppHandler.HandleAsync()` SHALL selalu menghasilkan `CommandResult` dengan `speak = true` dan `confidence = 1.0`.

```
// PROPERTY: ∀ target ∈ AppTarget:
//   handler.HandleAsync(match, ctx).Result.Speak == true
//   handler.HandleAsync(match, ctx).Result.Confidence == 1.0f
```

### Property 5: Response TTS selalu mengandung Label app (Metamorphic)

Untuk setiap `AppTarget`, teks `response` dalam `CommandResult` SHALL selalu mengandung `Label` dari `OpenAppAction` yang bersangkutan.

```
// PROPERTY: ∀ target ∈ AppTarget:
//   let action = new OpenAppAction { Target = target }
//   let result = handler.HandleAsync(match, ctx).Result
//   result.Response.Contains(action.Label) == true
```
