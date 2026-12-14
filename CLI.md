# Clipper98 CLI

Clipper98 sekarang punya command-line interface penuh. Tanpa argumen aplikasi tetap
membuka GUI seperti biasa; **dengan argumen apa pun aplikasi berjalan sebagai CLI**
(progress ke stdout, error ke stderr, exit code `0` sukses / `1` gagal render /
`2` salah argumen). Pipeline render-nya sama persis dengan GUI (download yt-dlp →
Whisper → smart crop → render FFmpeg → composite intro bila ada), jadi hasil MP4
dari CLI identik dengan hasil dari tombol Render di GUI.

## Persiapan (sekali saja)

```powershell
.\Clipper98.exe doctor     # cek ffmpeg, yt-dlp, whisper-cli, model
.\Clipper98.exe setup      # unduh yang kurang ke folder tools\ di samping exe
```

`setup` mengunduh yt-dlp, ffmpeg, whisper-cli, dan model Whisper large-v3-turbo
(~1,5 GiB). Tambahan: `setup --tools-only` (tanpa model), `setup --all`
(+ Node.js dan model smart-crop), `setup --animated` (Python + Playwright untuk
tab Animated). Tools boleh juga diletakkan manual di `tools\` atau lewat `PATH`
(ffmpeg/node terdeteksi dari PATH).

## Render satu klip

```powershell
.\Clipper98.exe render https://youtu.be/AndroidSAR... --start 1:20 --end 1:55
.\Clipper98.exe render C:\Video\source.mp4 --segments 10-30,45-70 --preset word --lang en
.\Clipper98.exe render <url> --start 10 --end 40 --dry-run     # lihat rencana, tanpa render
```

Waktu boleh detik (`--start 80`) atau `mm:ss` / `hh:mm:ss`. Untuk URL, `--end`
wajib. File lokal tidak perlu yt-dlp: file dipotong langsung dengan FFmpeg.

## Render manifest CLIPPER_JOB (alur utama)

```powershell
.\Clipper98.exe render --manifest job.py
.\Clipper98.exe manifest job.py --only clip_01,clip_03 --output-dir C:\Clips
.\Clipper98.exe manifest job.py --dry-run
```

Manifest `.py` yang sama dengan yang diimpor di GUI. Secara default hanya klip
yang `selected: true` yang dirender (di GUI sama); `--only` memilih manual,
`--include-unselected` merender semuanya. Mode `condense` (keep_segments +
narration) dan composite intro (`composite.segments`) ikut didukung persis
seperti alur GUI, termasuk Whisper ulang setelah intro digabung bila subtitle
intro aktif.

## Animated

```powershell
.\Clipper98.exe animated job_animated.py --list
.\Clipper98.exe animated job_animated.py --outdir C:\Clips\Animated --only 1,2
```

## Multi-account & auto-upload (pack v2)

Token YouTube disimpan **terpisah per akun** di `accounts\<alias>\` (di samping
exe), metadata-nya di `accounts\profiles.json`:

```powershell
# Sekali per akun: buka consent OAuth di browser, channel dibaca otomatis
.\Clipper98.exe --add-account --market US --alias us_main
.\Clipper98.exe --add-account --market ID --alias id_main --client-secrets C:\path\client_secret.json
.\Clipper98.exe accounts            # lihat daftar akun
```

Di GUI (tab Publisher) ada combo market + tombol **ADD ACCOUNT** dan **switcher
akun aktif** — hasil yang sama.

Render + upload terjadwal tanpa GUI:

```powershell
.\Clipper98.exe --headless --manifest job.py --account us_main --auto-upload
.\Clipper98.exe --headless --manifest job.py --dry-run     # routing akun ikut dicek & ditampilkan
```

Routing akun: `--account` CLI > field `"account"` di manifest > satu-satunya
profil aktif untuk market manifest. Sebelum upload, login disimpan dipakai
ulang **tanpa browser** (silent refresh) dan `channel_id` diverifikasi —
kalau beda channel dari profil, proses berhenti dan tidak upload. Jadwal
tayang diambil dari `day`/`slot` manifest + jam slot di setting GUI (WIB).

## Riset & produksi otomatis harian

Script ada di folder release (dan di root repo):

```powershell
# 1) Isi dulu .env (salin dari .env.example): GEMINI_API_KEY=...
python auto_research.py --account us_main --dry-run   # lihat kandidat video dulu
python auto_research.py --account us_main             # transkrip Whisper lokal -> Gemini -> jobs\job_us_main_<tanggal>.py
python auto_research.py --account ringkas_main --source-url https://youtu.be/xxxx

# 2) Semua profil enabled sekaligus: riset -> render -> upload
python run_autonomous.py
run_autonomous.bat --account id_main --dry-run

# 3) Jadwalkan harian (Windows Task Scheduler, default 06:00)
powershell -ExecutionPolicy Bypass -File .\Register-AutonomousTask.ps1
powershell -ExecutionPolicy Bypass -File .\Register-AutonomousTask.ps1 -Unregister
```

`auto_research.py` membaca `skills\<skill>/SKILL.md` milik profil sebagai
system instruction Gemini, mengambil video terbaru dari
`channels_config.json`, menyaringnya dengan blacklist spreadsheet per tab
profil (ID/US/RINGKAS, non-blocking kalau tidak terbaca), mentranskrip audio
**lokal pakai Whisper** (tidak pernah download caption YouTube), lalu
memvalidasi manifest: pola composite hanya `split_screen` /
`split_screen_2x1` (2x1 wajib `overlay_2`), semua timestamp di dalam durasi
sumber dan tidak menabrak blacklist. Daftar channel bisa diubah di
`channels_config.json`.

Catatan: mode autonomous ini memang jalan tanpa wizard/approval per klip —
itu inti mode harian. Untuk produksi interaktif tetap pakai wizard
`/clipper98` di Hermes seperti biasa.

## Opsi penting

| Opsi | Arti |
| --- | --- |
| `--output-dir <folder>` | Folder hasil (default: setting GUI) |
| `--lang id\|en` | Bahasa subtitle/TTS |
| `--no-subtitles` | Render tanpa subtitle bakar |
| `--subtitle-source whisper\|auto` | Default **whisper** (transkrip lokal; tidak pernah unduh caption YouTube) |
| `--preset box\|word\|pink\|builtin:0-7\|none` | Gaya subtitle (box = Highlight Active Box, word = Highlight Active Word hijau, pink = Highlight Box Pink) |
| `--ratio 9:16\|16:9\|4:5\|source` | Kanvas output |
| `--content-ratio 9:16\|4:5\|16:9` | Batas smart crop |
| `--no-smart-crop` | Seluruh frame dipertahankan |
| `--narration` + `--tts-provider edge\|fish` | Voice-over condense (default edge, gratis tanpa API key) |
| `--intro-mode auto\|composite\|none` | Composite intro (default auto bila manifest punya composite) |
| `--parallel <n>` | Jumlah klip dirender bersamaan |
| `--json` | Progress + hasil sebagai JSON lines (untuk script/CI) |
| `--quiet` | Tanpa progress |

Flag lengkap: `.\Clipper98.exe help` atau `.\Clipper98.exe help render`.

Semua default (folder output, preset subtitle tersimpan, rasio, TTS, sensitivitas
smart crop) diambil dari setting GUI yang sama di `%APPDATA%\Clipper98`, jadi
perilaku CLI mengikuti yang sudah diatur di GUI — tidak ada setting terpisah.

## Exit code

- `0` — semua klip berhasil dirender
- `1` — satu klip/komponen gagal (klip lain tetap dilanjutkan, daftar gagal dicetak di akhir)
- `2` — argumen salah (pesan error + petunjuk `help`)
- `130` — dibatalkan dengan Ctrl+C

## Catatan

- Upload YouTube terjadwal: lewat GUI **atau** CLI `--headless --auto-upload`
  dengan profil akun (`--add-account` sekali per akun; lihat bagian
  Multi-account. Tanpa profil, upload tidak jalan dari CLI).
- `--render-cli <job.json>` tetap bekerja persis seperti sebelumnya (dipakai GUI).
- Build: `Build-Clipper98.bat` / `scripts\Build-Clipper98.ps1` — exe sekarang
  console-subsystem supaya output CLI bisa di-pipe; mode GUI melepas console
  saat jalan sehingga tidak ada jendela terminal yang menggantung.
