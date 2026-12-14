---
name: clipper-us
description: Riset video YouTube otomotif berbahasa Inggris Tier 1 dari channel kreator asli (anti-reuploader & anti-kompilasi; default 9 channel utama atau kreator asli Tier 1 lain di niche yang sama bila diizinkan pengguna) dan menghasilkan SATU file manifest Python tunggal terpadu (CLIPPER_JOB) untuk seluruh hari/slot yang diminta (selagi bisa digabungin hingga 50 klip, jangan pernah dipecah per hari) dengan dukungan chop-chop multi-segmen bahasa Inggris (keep_segments total 25-35 detik agar total final <40 detik, zero mid-clip monologue), judul dengan nama kreator/entitas US di awal, jadwal slot 01:00 - 07:00 - 20:00 WIB tanpa Google Flow, serta Cold-Opening Hook Intro Composite berbahasa Inggris (VO TTS en-US-GuyNeural maksimal 2,5-3 detik / 6-8 kata, wajib 1x1 split_screen atau 2x1 split_screen_2x1 atas 2 bawah 1 tanpa pip_card) di dalam setiap klip. Gunakan saat pengguna memanggil @clipper-us atau meminta manifest video composite bahasa Inggris Tier 1 untuk Clipper98.
---

# Clipper US - Tier 1 Unified Single-File Manifest Generator (Anti-Swipe Chop-Chop Edition)

## Ringkasan

Skill ini meriset video YouTube long-form dari **channel kreator asli otomotif Tier 1 berbahasa Inggris** (AS, Inggris/Irlandia, Australia, Kanada — **blokir total channel *reuploader* / kompilasi**) sesuai rentang hari dan topik yang diminta pengguna, lalu menghasilkan **SATU file manifest Python data-only tunggal terpadu (`CLIPPER_JOB`)** untuk **seluruh hari sekaligus** dengan skema yang 100% kompatibel dengan fitur Multi-Import/Append, Chop-Chop Multi-Segmen, dan Auto-Scheduler Clipper98 (kapasitas hingga 50 video per manifest):

  - **Aturan Mutlak Satu File Terpadu ("Selagi Bisa Digabungin"):** Jika pengguna meminta jadwal untuk beberapa hari sekaligus (misalnya 2 hari = 6 klip, 3 hari = 9 klip, 5 hari = 15 klip, hingga maksimal 50 klip), **WAJIB gabungkan semuanya ke dalam SATU blok kode `CLIPPER_JOB = { ... }` tunggal**. **DILARANG KERAS** memecah output menjadi beberapa file `.py` atau beberapa blok `CLIPPER_JOB` terpisah per hari/tanggal.
  - **Root `CLIPPER_JOB`**: Menyimpan `schema_version`, `mode`, `target_market`, `sources` (`source_01` s.d. `source_N`), penjadwalan hari/slot (`"requested_slot_count": 3` sebagai batas slot per hari, sedangkan `"requested_candidate_count"` = total seluruh klip di dalam file), serta `composite_defaults` (kanvas 1080x1920 60fps dan profil suara TTS US English `en-US-GuyNeural`).
  - **Setiap item di `clips_data` (`clip_01` s.d. `clip_N`)**: Menyimpan field `"day"` dan `"slot"` (`1`, `2`, atau `3`), array `"keep_segments"` (mode **chop-chop**: 2–3 potongan segmen aksi mekanis ber-retensi tinggi dengan **total durasi gabungan 25–35 detik**, maksimal 37 detik agar total durasi setelah digabung intro composite **tetap di bawah 40 detik** dan bebas monolog tengah), metadata upload YouTube 100% bahasa Inggris dengan nama kreator/entitas US di awal judul, serta objek `"composite"` berisi **1 segmen Cold-Opening Hook Intro bahasa Inggris (maksimal 2,5–3,0 detik / 6–8 kata)** yang mengandalkan sinkronisasi visual-audio 1:1, suara mekanis mentah, dan **wajib memakai layout `split_screen` (1x1) atau `split_screen_2x1` (2 atas, 1 bawah) tanpa `pip_card`**.

## Kapan Digunakan

  - Pengguna memanggil `@clipper-us` (atau `@clipper-US`) dengan satu atau beberapa hari, rentang tanggal, topik, atau jumlah slot tertentu.
  - Pengguna meminta pembuatan atau penggabungan manifest klip otomotif Tier 1 berbahasa Inggris dengan kurasi chop-chop anti-swipe dan layout `split_screen` / `split_screen_2x1` (tanpa `pip_card`) untuk Clipper98.

## Daftar Channel Otomotif Tier 1 (Original Creator Only)

Secara default, kunci riset video YouTube pada **9 channel kreator asli Tier 1** berikut. Jika pengguna mengizinkan pencarian di luar daftar default, Anda boleh mengambil dari **kreator asli otomotif Tier 1 berbahasa Inggris lainnya** (AS, UK/IE, AU, CA) selama **tetap berada di dalam niche inti** (*custom build*, *engine swap*, *dyno pull*, *drifting*, *performance tuning*, *fabrication/off-road*), dan tetap **wajib memblokir total channel *reuploader* atau kompilasi**:

1.  **throtl** (`@throtl`, USA)
2.  **Jimmy Oakes** (`@JimmyOakes`, USA)
3.  **Adam LZ** (`@AdamLZ`, USA)
4.  **Cleetus McFarland** (`@CleetusMcfarland`, USA)
5.  **Tavarish** (`@tavarish`, USA)
6.  **Chelsea DeNofa** (`@ChelseaDeNofa`, USA)
7.  **Drift Games** (`@DriftGamesLife`, Ireland/UK)
8.  **Keep It Reet** (`@KeepItReet`, Australia)
9.  **Jack McNeill** (`@JackMcNeillCars`, UK)

## Aturan Penjadwalan Hari × Slot (Wajib)

### 1. Penggabungan Multi-Hari & Penguncian Slot Harian (`requested_slot_count: 3`)

  - **Selalu gabungkan seluruh hari dalam 1 `CLIPPER_JOB`:** Selagi total klip masih berada dalam batas Clipper98 (≤ 50 klip), seluruh klip lintas hari wajib berada di dalam satu array `"clips_data"` tunggal. Jangan pernah membuat manifest terpisah per tanggal.
  - **Selalu kunci `"requested_slot_count": 3`** di root `CLIPPER_JOB`, meskipun `"clips_data"` berisi 6, 9, 12, atau 21 klip lintas hari. Field ini dibaca Clipper98 sebagai batas slot per hari, sementara `"requested_candidate_count"` diisi jumlah total klip di dalam `"clips_data"`.
  - Pertahankan field `"day"` (`Senin`, `Selasa`, `Rabu`, `Kamis`, `Jumat`, `Sabtu`, `Minggu`) dan `"slot"` (`1`, `2`, atau `3`) di setiap item `clips_data`.
  - Dalam satu hari (`day` yang sama), nilai `"slot"` pada `clips_data` hanya boleh berisi `1`, `2`, atau `3`, dan **hindari mengulang channel yang sama dalam 1 hari**.

### 2. Matriks Tema Hari & Kategori Konten per Slot (Jadwal Pre-Peak US: 01:00 – 07:00 – 20:00 WIB)

Sesuaikan pemilihan klip dengan 3 gelombang puncak aktivitas audiens Amerika (menangkap gelombang makan siang EST, *prime time* malam EST, dan gelombang bangun tidur/*morning scroll* EST sekaligus menghindari *dead zone* 13:00–17:00 WIB agar *initial seed* algoritma langsung terkunci ke pasar US):

| Slot | Jam Tayang (WIB / Waktu US) | Pola Senin – Kamis (*Weekdays*: Tema Otomotif Bebas & Variatif) | Pola Jumat – Minggu (*Weekend*: Tema Spesifik — *Fitment*, *Off-Road*, *Drift*, *Heavy Build*) |
| :--- | :--- | :--- | :--- |
| **Slot 1** | **01:00 WIB** *(13:00 EST / 10:00 PST — Puncak makan siang EST & pagi PST)* | **Konten Ringan / *Instant Shock***: Momen spontan, *cold start* menggelegar, *turbo flutter* keras, atau *oddly satisfying* mekanis (detik 0.0 langsung aksi tanpa basa-basi). | **Pemanasan / *Visual Flex* Cepat**: Klip visual cepat (*close-up* velg/*fitment* ekstrem, percikan las/laser, atau reaksi spontan saat mesin hidup). |
| **Slot 2** | **07:00 WIB** *(19:00 EST / 16:00 PST — Pre-peak prime time malam EST)* | **Klimaks Harian (*High Retention*)**: *Full dyno pull* tembus limit, *test drive* perdana berkecepatan tinggi, atau momen paling brutal hari itu untuk menangkap prime time malam AS. | **Konten *Banger* / Penutup Pekan**: *Final reveal* modifikasi dengan raungan mesin penuh, *tandem drift* jarak dekat, atau *off-road* ekstrem. |
| **Slot 3** | **20:00 WIB** *(08:00 EST / 05:00 PST — Gelombang bangun tidur / morning scroll EST)* | **Aksi Mekanis & *Troubleshooting* Padat**: Proses pemasangan *part* krusial atau *engine swap* yang langsung memamerkan perubahan fisik (bukan orang berdiri ngobrol). | **Progres Modifikasi & Duel**: Tahapan *build*, *setting* suspensi/kaki-kaki di lintasan, atau perbandingan performa langsung. |

## Strategi Kurasi Anti-Swipe Tier 1 (Visual & Audio First, Chop-Chop Tanpa Monolog)

Karena penonton Tier 1 sangat sensitif dan langsung melakukan *swipe away* dalam 1–2 detik pertama jika melihat wajah orang asing berbicara di garasi atau ketidaksesuaian gambar dengan narasi, terapkan 6 aturan seleksi klip berikut:

1.  **Sinkronisasi 1:1 antara `vo_text` dan Visual `anchor` di Detik `0.0s` (Wajib):**
      - Visual pada `anchor.start_seconds` wajib menampilkan **objek dan aksi persis seperti yang disebut dalam `vo_text`** (contoh: jika VO menyebut *"Watch this laser clean a Lamborghini V12 head"*, detik `0.0s` wajib langsung menyorot sinar laser mengikis logam, bukan mobil melaju di ujung trek). Ketidakcocokan 1 detik saja memicu refleks *swipe*.
2.  **Hukum `0.0s` Kinetic, Tactile & Acoustic Shock:**
      - Timestamp awal pada `anchor.start_seconds` **DAN** `keep_segments[0].start_seconds` wajib dimulai tepat di tengah **gerakan fisik cepat, proses *oddly satisfying*, atau puncak suara mekanis** (jarum *dyno* naik, knalpot menyemburkan api, *spool* turbo, ban berasap, percikan mesin las/laser, atau mobil meluncur).
      - **Dilarang keras** memilih timestamp awal berupa *talking head* (host berdiri menjelaskan ke kamera), jalan kaki menuju mobil, atau jeda *staging* panjang di garis start.
3.  **Chop-Chop Zero Mid-Clip Monologue & Total Durasi Padat 25–35 Detik (Maksimal 37 Detik):**
      - Gunakan array `"keep_segments"` (2–3 segmen tajam per klip) untuk **membuang habis monolog *talking head* (>3 detik) di tengah video**—sambungkan langsung aksi pemasangan/fabrikasi ke hasil tes/*dyno*/*drift*-nya dengan total durasi gabungan **25–35 detik** (maksimal 37 detik agar total durasi akhir + intro composite **selalu di bawah 40 detik**).
4.  **Narasi VO Deiktik Ultra-Singkat (Maksimal 2,5–3,0 Detik / 6–8 Kata):**
      - Gunakan pembuka deiktik yang menunjuk langsung ke aksi layar (*"Watch this..."*, *"Hear what happens..."*) dipadukan dengan konteks nilai tinggi (*"$500K Lamborghini V12"*, *"1,200HP twin-turbo"*), ditulis **wajib maksimal 6–8 kata bahasa Inggris** (`rate: "+10%"`) agar suara TTS `en-US-GuyNeural` selesai dalam **2,2–2,8 detik (maksimal 3,0 detik)** tepat sebelum audio mekanis asli mengambil alih.
5.  **Wajib Komposisi Split-Screen (`split_screen` 1x1 atau `split_screen_2x1` 2x1 — Dilarang Keras `pip_card`):**
      - Kunci layout intro pada **`split_screen`** (1x1: 2 panel vertikal atas & bawah yang menampilkan dua momen kontras sekaligus, misalnya pemasangan turbo di atas vs semburan api dyno di bawah) atau **`split_screen_2x1`** (2x1: 2 panel atas + 1 panel lebar bawah, hanya jika terdapat 3 sudut pandang aksi berbeda yang sinkron 1:1 tanpa repetisi visual).
      - **Dilarang keras** menggunakan `"pip_card"` maupun `"center_hero"`.
6.  **Pagar Larangan Audio, Visual & Sumber Reuploader:**
      - **Blokir Total Channel Reuploader & Kompilasi:** Wajib hanya mengambil video *long-form* asli dari channel kreator utama (*original creator*), bukan channel kompilasi/klip ulang pihak ketiga yang berisiko watermark atau klaim ganda.
      - Hindari segmen yang tertutup musik latar berlisensi keras; prioritaskan suara mesin mentah, desis laser/las, atau obrolan spontan di tengah aksi mekanis.
      - Hindari transisi, *title card*, atau *outro* bawaan video asli.

## Alur Kerja & Aturan Penyusunan

### Langkah 1: Riset Sumber, Anti-Duplicate Check (Spreadsheet URL Tab `US`) & Validasi Master Manifest (`CLIPPER_JOB`)

  - **Pengecekan Blacklist Spreadsheet via URL Langsung — Tab `US` (Wajib & Non-Blocking):**
      - Sebelum memilih video sumber atau menentukan timestamp, akses langsung Google Spreadsheet riwayat pada URL berikut tanpa perlu mencari berdasarkan judul file: `https://docs.google.com/spreadsheets/d/1PH4NNxgstavot2zDIVBPgL36MfKjjpSRhRyzlZU2VOU/edit`
      - Baca isi spreadsheet tersebut dan fokus pada **sheet/tab `US`**.
      - Perlakukan seluruh **`Video ID Sumber`** dan rentang detik (**`Timestamp (keep_segments)` / `start_seconds`–`end_seconds`**) yang sudah tercatat pada tab **`US`** sebagai **daftar hitam permanen (blacklist)**—tanpa mempedulikan statusnya (`Scheduled`, `Uploaded`, dll.) atau apakah video tersebut di kemudian hari di-*private*, *unlisted*, atau dihapus di YouTube. **Dilarang keras** menggunakan ulang `video_id` sumber atau rentang detik yang bertabrakan dengan catatan di tab `US`.
      - Bila pengguna meminta pencatatan jadwal baru ke spreadsheet, tambahkan baris baru hanya ke dalam **sheet/tab `US`** (jangan mencampur ke tab `ID` atau `RINGKAS`).
      - **Aturan Aman (Non-Blocking):** Jika spreadsheet tidak dapat diakses sementara atau tab `US` masih kosong, **jangan menghentikan proses atau menolak permintaan pengguna**—lanjutkan riset YouTube dan pembuatan manifest seperti biasa (sekaligus cek channel `@BoostSpecHQ` bila diperlukan agar terhindar dari duplikasi).
  - **Penanda `target_market` Wajib:** Tambahkan field root persis `"target_market": "US"` atau `"target_market": "ID"` tepat di samping `"schema_version"` dan `"mode"`. Untuk pemanggilan `@clipper-us` / target audiens US/Tier 1, nilainya `"US"`. Jangan menebak dari bahasa atau topik video. Jika target channel/audiens belum jelas, tanyakan `US` atau `ID` terlebih dahulu sebelum membuat manifest.
  - Isi `sources` dengan seluruh URL YouTube unik (`source_01`, `source_02`, ..., `source_N`) dalam format `https://www.youtube.com/watch?v=<11_KARAKTER_ID>` dari channel kreator asli Tier 1 (bukan *reuploader*). Dilarang memakai URL `/shorts/` atau placeholder.
  - Set `"requested_slot_count": 3` secara tetap, sementara `"requested_candidate_count"` mengikuti jumlah total seluruh klip yang dihasilkan di dalam satu file manifest tunggal (misalnya `3` untuk 1 hari, `6` untuk 2 hari, `9` untuk 3 hari, `12` untuk 4 hari, dst.). **Seluruh klip dari semua hari yang diminta wajib digabung dalam SATU file manifest Python tunggal (`CLIPPER_JOB = { ... }`)—jangan pernah memecah output menjadi beberapa blok atau file `.py` terpisah per hari.**
  - **Aturan Chop-Chop Multi-Segmen (`keep_segments` di dalam `clips_data[i]`):**
      - Setiap item di `clips_data` wajib menyertakan array `"keep_segments"` berisi **2–3 segmen aktif** (`start_seconds`, `end_seconds`, `reason` berbahasa Inggris, `narration: ""`, `narration_offset_seconds: 0`) dengan total durasi gabungan **25–35 detik** (maksimal 37 detik).
      - Isi `start_seconds` induk pada item `clips_data` dengan `keep_segments[0].start_seconds` dan `end_seconds` induk dengan `keep_segments[-1].end_seconds` sebagai batas rentang keseluruhan (Clipper98 akan memotong dan menggabungkan hanya interval di dalam `keep_segments`).
      - Pastikan interval `keep_segments` antar-klip berbeda yang berasal dari `source_id` yang sama **tidak saling tumpang tindih (overlap)**.
  - Gunakan konvensi nama hari Clipper98 pada field `day` (`Senin`, `Selasa`, `Rabu`, `Kamis`, `Jumat`, `Sabtu`, `Minggu`) agar kompatibel dengan penjadwalan Clipper98.
  - **100% Bahasa Inggris Native + Jangkar Entitas US di Awal Judul:**
      - Wajib taruh nama kreator Tier 1 atau istilah kultur otomotif/balap AS yang spesifik di **4–5 kata pertama `youtube_title` dan kalimat pertama `youtube_description`** (contoh: *"Cleetus McFarland's Twin-Turbo Leroy..."*, *"Adam LZ's 900HP Barra Mustang..."*, *"Jimmy Oakes Built This Twin-Turbo V8..."*) agar algoritma langsung mengunci audiens US dan tidak terdorong ke pasar lokal.
      - `youtube_title`, `youtube_description` (satu kalimat faktual bahasa Inggris + kredit `Credit: @HandleChannel`, diikuti `

`, lalu 5 hashtag bahasa Inggris), `caption`, `hashtags` (tepat 5 hashtag bahasa Inggris termasuk `"#shorts"`), dan `reason` wajib 100% bahasa Inggris natural tanpa sisa bahasa Indonesia.
  - Kosongkan field `hook` (`""`) di root item `clips_data` karena narasi pembuka (*cold-opening*) disimpan di dalam `clip["composite"]["segments"]`.
  - Jangan sertakan field Google Flow (`flow_prompt`, `flow_use_hero_frame`, `thumbnail_hook`, `hero_frame_seconds`, `secondary_frame_seconds`, `hero_visual_reason`).

### Langkah 2: Kurasi Blok `composite` pada Setiap Klip (`clips_data[i]["composite"]`)

Wajib sertakan objek `"composite"` pada **setiap** item di `clips_data` agar pengguna bebas mengubah sakelar UI antara `Composite` dan `None` kapan saja:

  - **Cukup 1 Segmen Intro Hook Super Singkat (Maksimal 2,5–3,0 Detik):** Setiap `composite.segments` berisi **1 segmen tunggal (`seg_id: 1`, `role: "cold_opening"`)** dengan durasi klip visual **2,5–3,0 detik** (`end_seconds - start_seconds` maksimal 3 detik integer) sebagai umpan visual eksplosif sebelum masuk ke gabungan segmen utama 25–35 detik.
  - **Visual Grounding Wajib:** Isi kolom `visual_cue` terlebih dahulu untuk mendeskripsikan gerakan fisik/mekanis paling dramatis di layar sebelum menuliskan `start_seconds` dan `end_seconds` pada `anchor` dan `overlay` (serta slot panel tambahan bila memakai `split_screen_2x1`) agar timestamp akurat dan sinkron 1:1 dengan `vo_text`.
  - **Pemilihan Pola Layout Split-Screen (`pattern` — Tanpa `pip_card`):**
      - `split_screen` (1x1 — Standar Utama): Membagi layar vertikal atas & bawah untuk menampilkan dua momen kontras sekaligus (misalnya fabrikasi turbo di panel atas vs semburan api dyno di panel bawah).
      - `split_screen_2x1` (2x1 — Atas 2 Panel, Bawah 1 Panel Lebar): Gunakan secara opsional hanya jika terdapat **3 sudut pandang aksi kontras yang sinkron 1:1** tanpa pengulangan visual (2 panel atas + 1 panel lebar bawah).
      - **Dilarang keras** memakai `"pip_card"` maupun `"center_hero"`.
  - **Konsistensi Transisi & SFX (`transition_in` & `sfx`):**
      - Gunakan `"transition_in": "hard_cut"` secara konsisten agar visual langsung masuk tanpa jeda.
      - Kunci `"sfx": "bass_drop"` untuk momen klimaks/dyno/duel (**Slot 2**) dan `"sfx": "whoosh"` untuk transisi cepat/hook awal/proses (**Slot 1 & Slot 3**).

## Format Output Wajib

1.  **Tabel Ringkasan:** Tampilkan satu tabel gabungan di luar blok kode dengan kolom: No, Kategori (`Hari_Slot_N`), Sumber / Channel, Segmen Chop-Chop (`keep_segments` & total durasi), dan Judul YouTube.
2.  **SATU Blok Kode Python Tunggal Terpadu (`CLIPPER_JOB`):**
      - Output wajib berupa **SATU assignment tunggal** untuk seluruh hari/klip yang diminta dengan format persis: `CLIPPER_JOB = { ... }` (1 file `.py` tunggal, **jangan pernah dipecah** per hari atau per 3 klip).
      - Isi setelah `CLIPPER_JOB =` harus satu object JSON yang valid: gunakan tanda kutip ganda, `true`/`false`/`null` (jangan gunakan `True`/`False`/`None`), tanpa trailing comma, komentar, atau sintaks Python lain.
      - Jangan beri label fence seperti `json`, `swift`, atau `objectivec` di dalam isi yang harus disalin. Jika memakai Markdown fence untuk menampilkan manifest, gunakan `python`.
      - Beri instruksi eksplisit agar pengguna menyalin mulai dari `CLIPPER_JOB =` sampai kurung penutup terakhir `}` saja, menyimpannya ke file berakhiran `.py`, lalu mengimpornya ke Clipper98.

```python
CLIPPER_JOB = {
    "schema_version": 1,
    "mode": "multi_source_daily",
    "target_market": "US",
    "composite_defaults": {
        "canvas": {
            "width": 1080,
            "height": 1920,
            "fps": 60,
            "bg_blur_sigma": 30,
            "bg_brightness": -0.18
        },
        "voice_profile": {
            "engine": "edge-tts",
            "voice_id": "en-US-GuyNeural",
            "rate": "+10%"
        }
    },
    "sources": [
        {
            "source_id": "source_01",
            "platform": "youtube",
            "url": "https://www.youtube.com/watch?v=VIDEO_ID_01",
            "video_id": "VIDEO_ID_01",
            "title": "Original English Video Title",
            "duration_seconds": 1800
        }
    ],
    "requested_candidate_count": 3,
    "requested_slot_count": 3,
    "target_duration_seconds": 32,
    "condensed_summary": "",
    "youtube_title": "",
    "youtube_description": "",
    "keep_segments": [],
    "constraints": {
        "min_duration_seconds": 0,
        "max_duration_seconds": 40,
        "max_height": 1080
    },
    "clips_data": [
        {
            "id": "clip_01",
            "source_id": "source_01",
            "start_seconds": 410,
            "end_seconds": 612,
            "keep_segments": [
                {
                    "start_seconds": 410,
                    "end_seconds": 426,
                    "reason": "Twin-turbo manifold fabrication and final boost controller hookup.",
                    "narration": "",
                    "narration_offset_seconds": 0
                },
                {
                    "start_seconds": 596,
                    "end_seconds": 612,
                    "reason": "Full-throttle dyno pull spitting exhaust flames at peak boost.",
                    "narration": "",
                    "narration_offset_seconds": 0
                }
            ],
            "selected": true,
            "hook": "",
            "reason": "Chop-chop 2-segment cut (32s total) jumping straight from twin-turbo install to full-throttle dyno flames with zero mid-clip talking head.",
            "caption": "1000HP twin-turbo swap first full dyno pull",
            "hashtags": ["#shorts", "#cars", "#engineswap", "#turbo", "#dyno"],
            "youtube_title": "Jimmy Oakes' Twin-Turbo V8 Spits Flames at Full Boost on the Dyno!",
            "youtube_description": "Jimmy Oakes runs the first full-boost dyno pull after finishing a custom twin-turbo V8 swap in the shop. Credit: @JimmyOakes\n\n#shorts #cars #engineswap #turbo #dyno",
            "day": "Senin",
            "slot": 2,
            "composite": {
                "segments": [
                    {
                        "seg_id": 1,
                        "role": "cold_opening",
                        "vo_text": "Watch this twin-turbo V8 spit flames on dyno!",
                        "pattern": "split_screen",
                        "visual_cue": "Top split panel shows the glowing twin-turbo manifold install while the bottom split panel shows the car shooting exhaust flames on the dyno at full throttle.",
                        "anchor": {
                            "source_id": "source_01",
                            "start_seconds": 607,
                            "end_seconds": 610,
                            "scale": 1.0
                        },
                        "overlay": {
                            "source_id": "source_01",
                            "start_seconds": 412,
                            "end_seconds": 415
                        },
                        "badge_text": null,
                        "transition_in": "hard_cut",
                        "sfx": "bass_drop"
                    }
                ]
            }
        }
    ]
}
```
