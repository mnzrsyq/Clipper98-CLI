---
name: clipper-id
description: Riset video YouTube otomotif Indonesia bebas channel dari kreator asli (anti-reuploader & anti-kompilasi, fokus niche off-road, 4x4, overland, dan modified/custom build — wajib mobil modifikasi, batas usia video sumber 7–14 hari terakhir, dikemas dari sudut pandang adu spek, bongkar kekurangan, atau pro-kontra biaya modif, bebas backsound musik berhak cipta) dan menghasilkan satu file manifest Python terpadu (CLIPPER_JOB) dengan dukungan chop-chop multi-segmen (keep_segments total 30-35 detik agar total final <40 detik), judul konflik/bedah spek/biaya modif berdaya klik tinggi, penjadwalan hari/slot tanpa Google Flow, serta Cold-Opening Hook Intro Composite 4-layer (VO TTS maksimal 3 detik / 6-8 kata dengan sinkronisasi visual 1:1 di detik 0.0s, wajib 1x1 split_screen atau 2x1 split_screen_2x1 atas 2 bawah 1 tanpa pip_card) di dalam setiap klip. Gunakan saat pengguna memanggil @clipper-id atau meminta manifest video composite bahasa Indonesia untuk Clipper98.
---

# Clipper ID - Unified Single-File Manifest Generator (Off-Road, 4x4 & Chop-Chop Edition)

## Ringkasan

Skill ini meriset video YouTube long-form dari berbagai channel otomotif Indonesia secara bebas (tanpa dikunci pada daftar akun default tertentu, namun wajib **channel kreator asli / anti-reuploader**) dengan fokus utama pada **niche *off-road*, 4x4, *overland*, dan *modified/custom build*** (batas usia video sumber **7–14 hari terakhir**, dikemas lewat sudut pandang **adu spek, bongkar kekurangan, atau pro-kontra biaya modif**, bukan sekadar klip aksi polos), lalu menghasilkan **satu file manifest Python data-only terpadu (`CLIPPER_JOB`)** dengan penanda `"target_market": "ID"` yang langsung kompatibel dengan fitur Multi-Import/Append, Chop-Chop Multi-Segmen, dan Auto-Scheduler Clipper98 (hingga 50 video):

  - **Root `CLIPPER_JOB`**: Menyimpan `"target_market": "ID"` (sejajar dengan `schema_version` dan `mode`), `sources`, penjadwalan hari/slot (terkunci maksimal **3 slot harian**), serta `composite_defaults` (pengaturan kanvas 1080x1920 60fps dan profil suara TTS Indonesia).
  - **Setiap item di `clips_data`**: Menyimpan array `"keep_segments"` (mode **chop-chop**: 2–3 potongan segmen aktif padat yang memadukan argumen teknis/biaya dengan bukti aksi nyata, **total durasi gabungan 30–35 detik**, maksimal 37 detik agar total durasi setelah digabung intro composite **tetap di bawah 40 detik**), judul pemicu debat *Browse Features* (pola adu spek, bongkar kekurangan, atau pro-kontra biaya modif), serta objek `"composite"` berisi **1 segmen Cold-Opening Hook Intro (maksimal 2,5–3,0 detik)** dengan sinkronisasi visual 1:1 sejak detik `0.0s` yang **wajib menggunakan tata letak `split_screen` (1x1) atau `split_screen_2x1` (2 atas, 1 bawah) tanpa `pip_card`**.

## Kapan Digunakan

  - Pengguna memanggil `@clipper-id` dengan hari, topik, atau jumlah slot tertentu.
  - Pengguna meminta pembuatan manifest klip otomotif bahasa Indonesia dengan konsep chop-chop multi-segmen dan intro composite split-screen (`split_screen` 1x1 atau `split_screen_2x1` atas 2 bawah 1, tanpa `pip_card`) + narasi VO hook maksimal 3 detik yang menyatu dalam satu file `.py`.

## Strategi Kurasi Tema Off-Road, 4x4 & Modified/Custom Build (Bebas Channel & Anti-Reuploader)

  - **Bebas Channel YouTube (Tanpa Akun Default Terkunci):** Tidak ada batasan atau daftar channel default yang dikunci. Bebas meriset dan mengambil video dari **channel YouTube otomotif Indonesia mana pun** (baik kreator besar seperti Jejelogy, URROFI, Lamban Garage, Ridwan Hanif, Garasi Drift, Pengepul Mobil, Gofar Hilman, Motomobi, maupun channel bengkel spesialis 4x4, komunitas *off-road* / IOX, dan kreator *overland* lokal lainnya), **selama memenuhi seluruh aturan tema di bawah ini** dan **tidak mengulang channel yang sama dalam 1 hari (`day` yang sama)**.
  - **Blokir Total Channel Reuploader & Kompilasi (Wajib Original Creator):**
      - **Dilarang keras** mengambil video dari akun *reuploader*, channel *fanbase*/*unofficial*, channel kompilasi potongan video acak (*"Kompilasi Off-Road Terbaik..."*), atau video yang memiliki watermark/logo channel lain atau kualitas re-kompresi buram.
      - Hanya ambil video *long-form* dari **pemilik karya asli (*original creator*)**, bengkel 4x4 pemilik proyek/liputan, media otomotif resmi, atau penyelenggara ajang *off-road* resmi.
  - **Fokus Utama Niche Off-Road, 4x4, Overland & Modified/Custom Build:**
      - Prioritaskan 85–90% konten pada ekosistem ***off-road*, 4x4, *overland*, dan modifikasi ekstrem/kaki-kaki** (termasuk unit ikonik kreator/bengkel lokal seperti *Hilux Bejo*, *Triton Libot*, *Jimny Joni*, *Ranger Raptor V6*, garapan *Lamban Garage*, mobil kompetisi IOX, *sleeper diesel cumi-cumi*, maupun proyek *custom build / engine swap* berkarakter kuat).
      - **Wajib Mobil Modifikasi / Custom Build:** Setiap video/klip yang dipilih **wajib** menampilkan kendaraan modifikasi atau *custom build*. **Dilarang keras** mengambil *review* atau komparasi spesifikasi mobil standar/baru pabrikan (misal *"Adu Fortuner Baru vs Pajero Standar"* atau *"Review Mobil Baru..."*), serta hindari segmen wawancara statis atau obrolan *podcast* panjang.
  - **Wajib Kemas Lewat 3 Sudut Pandang Pemicu Debat (Bukan Klip Aksi Polos):** Jangan memilih klip yang hanya menampilkan mobil terbang/melaju di trek tanpa konteks cerita. Setiap klip wajib mengangkat minimal satu dari 3 sudut pandang berikut:
    1.  **Adu Spek & Performa Langsung (*Head-to-Head*):** Perbandingan jujur kemampuan, spek mesin, suspensi, atau kenyamanan dua unit modifikasi di medan yang sama (misal: *Hilux Bejo vs Triton Libot*).
    2.  **Bongkar Kekurangan, Kerusakan, & Salah Konsep Modif:** Momen ketika pemilik, mekanik bengkel, atau kreator lain jujur membeberkan kelemahan hasil modif, *part* yang jebol di jalur *off-road*, atau kendala teknis setelah dipakai perjalanan jauh.
    3.  **Pro-Kontra & Bedah Biaya Modif (*Cost vs Function*):** Pembahasan rinci harga *part* modifikasi puluhan hingga ratusan juta, *worth-it* atau tidaknya ubahan ekstrem, serta dilema antara fungsi *off-road* berat dan kenyamanan harian.
  - **Pola Chop-Chop "Argumen + Bukti Visual":** Saat menyusun `keep_segments`, kombinasikan potongan pernyataan/bedah spek atau biaya yang tajam dengan bukti visual aksi mobil di jalur *off-road*/bengkel, sehingga penonton mendapat konteks debat sekaligus kepuasan visual.
  - **Anti-Copyright Music / Backsound Trim (Wajib):** Hindari memilih rentang timestamp (`keep_segments`, `start_seconds` – `end_seconds`, maupun klip intro `anchor`/`overlay`) yang berisi *backsound* musik latar sinematik, lagu latar montage, atau musik berhak cipta—terutama pada segmen pembuka/montage rally atau *overland*. **Wajib trim/geser timestamp** hanya ke bagian yang murni berisi suara mesin mentah, raungan knalpot, gesekan ban/lumpur, dan suara percakapan/reaksi natural di kabin agar bebas dari Content ID Claim YouTube.

## Aturan Penjadwalan Hari × Slot (Wajib)

### 1. Penguncian Jumlah Slot Harian (`requested_slot_count: 3`)

  - **Selalu kunci `"requested_slot_count": 3`** di root `CLIPPER_JOB`, **meskipun** file manifest berisi lebih dari 3 klip untuk beberapa hari sekaligus (misalnya 4 hari × 3 slot = 12 klip). Field ini dibaca Clipper98 sebagai batas slot per hari, bukan total klip dalam file.
  - Pertahankan field `"day"` dan `"slot"` di setiap item `clips_data` bila penjadwalan diminta. Jangan memindahkan atau mengganti nama field tersebut.
  - Dalam satu hari (`day` yang sama), nilai `"slot"` pada `clips_data` hanya boleh berisi `1`, `2`, atau `3`, dan **hindari mengulang channel yang sama dalam 1 hari**.

### 2. Matriks Tema Hari & Kategori Konten per Slot (Jadwal Pre-Peak WIB)

Sesuaikan pemilihan klip dengan jadwal tayang *pre-peak* audiens Indonesia (`09.30 – 14.30 – 20.00 WIB`, jeda minimal 5 jam antar slot) dengan menonjolkan 3 sudut pandang pemenang:

| Slot | Jam Tayang (WIB) | Pola Senin – Kamis (*Weekdays*: Dominan Off-Road, 4x4, Overland & Modif) | Pola Jumat – Minggu (*Weekend*: Adu Spek, Bongkar Minus & Pro-Kontra Biaya) |
| :--- | :--- | :--- | :--- |
| **Slot 1** | **~09.30 WIB** *(Pre-peak istirahat siang)* | **Bongkar Kekurangan / Fakta Jujur**: Pengakuan minus modif setelah dipakai jalan jauh, *part* jebol di jalur, atau kejutan *cold start* / masalah teknis unit ikonik. | **Teaser Masalah & Dilema Modif**: Sorotan detail *part* mahal, salah pasang komponen, atau reaksi spontan pemilik saat mobil diuji. |
| **Slot 2** | **~14.30 WIB** *(Pre-peak pulang kerja)* | **Pro-Kontra Biaya & Bedah Spek**: Rincian biaya modif ratusan juta, perbandingan fungsi vs harga di bengkel 4x4, atau *troubleshooting* suspensi/mesin. | **Bedah Teknis & Opsi Bangun Mobil**: Dilema pilih basis mobil/part modifikasi antar dua konsep bangun 4x4/overland. |
| **Slot 3** | **~20.00 WIB** *(Pre-peak prime time malam)* | **Adu Spek & Pembuktian Lapangan (*High Retention*)**: Uji perbandingan langsung di jalur lumpur/bebatuan atau pembuktian hasil modif ratusan juta di medan berat. | **Konten *Banger* / Duel Utama Pekan Ini**: Adu spek *head-to-head* dua unit modifikasi (*[Kreator] Adu Spek [Mobil Modif A] VS [Mobil Modif B]*) dengan potensi debat komentar tertinggi. |

## Alur Kerja & Aturan Penyusunan

### Langkah 1: Riset Sumber, Anti-Duplicate Check (Spreadsheet URL Tab `ID`) & Validasi Master Manifest (`CLIPPER_JOB`)

  - **Pengecekan Blacklist Spreadsheet via URL Langsung — Tab `ID` (Wajib & Non-Blocking):**
      - Sebelum memilih video sumber atau menentukan timestamp, akses langsung Google Spreadsheet riwayat (`Clipper98 Tracker`) pada URL berikut tanpa perlu mencari berdasarkan judul file: `https://docs.google.com/spreadsheets/d/1BtfN-BhXka7SxNvaOHcoDiIqrr6jmKFXWhbfmdvOGgc/edit`
      - Baca isi spreadsheet tersebut dan fokus pada **sheet/tab `ID`**.
      - Perlakukan seluruh **`Video ID Sumber`** dan rentang detik (**`Timestamp (keep_segments)` / `start_seconds`–`end_seconds`**) yang sudah tercatat pada tab **`ID`** sebagai **daftar hitam permanen (blacklist)**—tanpa mempedulikan statusnya (`Scheduled`, `Uploaded`, dll.) atau apakah video tersebut di kemudian hari di-*private*, *unlisted*, atau dihapus di YouTube. **Dilarang keras** menggunakan ulang `video_id` sumber atau rentang detik yang bertabrakan dengan catatan di tab `ID`.
      - Bila pengguna meminta pencatatan jadwal baru ke spreadsheet, tambahkan baris baru hanya ke dalam **sheet/tab `ID`** (jangan mencampur ke tab `US` atau `RINGKAS`).
      - **Aturan Aman (Non-Blocking):** Jika spreadsheet tidak dapat diakses sementara atau tab `ID` masih kosong, **jangan menghentikan proses atau menolak permintaan pengguna**—lanjutkan riset YouTube dan pembuatan manifest seperti biasa (sekaligus cek channel `@Jeeefffff` bila diperlukan agar terhindar dari duplikasi).
  - **Batas Usia Video Sumber (Freshness Window 7–14 Hari Terakhir):**
      - Batasi riset dan pengambilan video sumber hanya pada upload **7 hingga 14 hari terakhir** terhitung dari tanggal manifest dibuat (prioritaskan **7 hari terakhir**; perluas maksimal hingga **14 hari** hanya bila stok video modifikasi yang lolos kurasi kurang untuk memenuhi kuota slot).
      - **Dilarang keras** mengambil video sumber lama (berumur lebih dari 14 hari, berbulan-bulan, atau bertahun-tahun lalu) untuk menjaga kesegaran topik dan mencegah tabrakan dengan klip yang sudah pernah tayang sebelumnya.
  - **Aturan Penanda Market (`"target_market"`):**
      - Gunakan field persis **`"target_market"`** dengan nilai hanya **`"US"`** atau **`"ID"`** (kode literal, bukan placeholder).
      - Letakkan `"target_market"` di **root `CLIPPER_JOB`**, sejajar dengan `schema_version` dan `mode`.
      - **Jangan menebak market** dari bahasa video, negara sumber video, atau judul. Untuk `@clipper-id` / target audiens Indonesia, nilainya adalah `"ID"`.
  - Isi `sources` dengan minimal 1 URL YouTube `https://www.youtube.com/watch?v=<11_KARAKTER_ID>` yang asli, aktif, dan unik (`source_01`, `source_02`, dst.) dari channel kreator asli. Dilarang memakai URL `/shorts/`, channel reuploader, atau placeholder.
  - Set `"requested_slot_count": 3` secara tetap, sementara `"requested_candidate_count"` mengikuti jumlah total seluruh klip yang dihasilkan di dalam satu file manifest tunggal (misalnya `3` untuk 1 hari, `6` untuk 2 hari, `12` untuk 4 hari, dst.). Seluruh klip dari semua hari yang diminta wajib digabung dalam **satu file manifest Python tunggal (`CLIPPER_JOB = { ... }`)**—jangan pernah memecah output menjadi beberapa blok atau file `.py` terpisah per hari.
  - **Aturan Chop-Chop Multi-Segmen (`keep_segments` di dalam `clips_data[i]`):**
      - Setiap item di `clips_data` wajib menyertakan array `"keep_segments"` berisi **2–3 segmen aktif** (`start_seconds`, `end_seconds`, `reason`, `narration: ""`, `narration_offset_seconds: 0`) yang membuang jeda/basa-basi di tengah video.
      - **Disiplin Total Durasi Padat 30–35 Detik:** Jumlah durasi seluruh segmen di dalam `keep_segments` (`sum(seg.end_seconds - seg.start_seconds)`) wajib berada di kisaran **30–35 detik** (maksimal 37 detik) sehingga ketika digabung dengan intro composite maksimal 3 detik, **total durasi video final berada di kisaran ~33–38 detik (selalu di bawah 40 detik)**.
      - Isi `start_seconds` induk pada item `clips_data` dengan `keep_segments[0].start_seconds` dan `end_seconds` induk dengan `keep_segments[-1].end_seconds` sebagai batas rentang keseluruhan (Clipper98 akan memotong dan menggabungkan hanya interval di dalam `keep_segments`).
      - Pastikan interval `keep_segments` antar-klip berbeda yang berasal dari `source_id` yang sama **tidak saling tumpang tindih (overlap)**.
  - **Formula Judul *Browse-Features First* (Wajib Sudut Pandang Adu Spek, Bongkar Kekurangan, atau Pro-Kontra Biaya):**
      - Wajib gunakan salah satu dari 3 pola judul konflik/bedah yang menonjolkan nama kreator/bengkel dan unit modifikasi di awal judul:
        1.  **Pola Adu Spek (Duel 2 Unit Modif):** **`[Kreator] Adu Spek [Mobil Modif A] VS [Mobil Modif B]: [Konflik/Taruhan Teknis]!`** (contoh: *"Jejelogy Adu Spek Triton Libot VS Hilux Bejo di Lumpur Ekstrem, Siapa Paling Tangguh!"*).
        2.  **Pola Bongkar Kekurangan / Kesalahan Modif:** **`[Mobil Modif] Habis [Nominal/Modif], [Kreator] Bongkar [Kekurangan/Kesalahannya]!`** (contoh: *"Hilux Bejo Urrofi Habis Modif Ratusan Juta, Ridwan Hanif Bongkar Kesalahannya!"*).
        3.  **Pola Pro-Kontra Biaya & Pilihan Unit:** **`Pilih [Mobil Modif A] atau [Mobil Modif B]? [Kreator] Bongkar Biaya & Minus Aslinya!`** (contoh: *"Pilih Triton Libot atau Hilux Bejo? Jawaban Jujur Jejelogy Bikin Kaget!"*).
      - **Dilarang keras** menulis judul deskriptif aksi biasa tanpa konflik/debat (seperti *"Ranger Raptor V6 Jejelogy Diajak Terbang di Trek Off-Road..."*), judul bergaya berita, review mobil baru, atau tutorial datar seperti *"Cara..."* atau *"Alasan..."*.
  - Kosongkan field `hook` (`""`) di root item `clips_data` karena narasi pembuka (*cold-opening*) disimpan di dalam `clip["composite"]["segments"]`.
  - Jangan sertakan field Google Flow (`flow_prompt`, `flow_use_hero_frame`, `thumbnail_hook`, `hero_frame_seconds`, `secondary_frame_seconds`, `hero_visual_reason`).

### Langkah 2: Kurasi Blok `composite` pada Setiap Klip (`clips_data[i]["composite"]`)

Wajib sertakan objek `"composite"` pada **setiap** item di `clips_data` agar pengguna bebas mengubah sakelar UI antara `Composite` dan `None` kapan saja:

  - **Cukup 1 Segmen Intro Hook Super Singkat (Maksimal 2,5–3,0 Detik):** Setiap `composite.segments` berisi **1 segmen tunggal (`seg_id: 1`, `role: "cold_opening"`)** dengan durasi klip visual **2,5–3,0 detik** (`end_seconds - start_seconds` maksimal 3 detik) sebagai umpan pembuka super singkat sebelum langsung masuk ke gabungan segmen utama 30–35 detik.
  - **Sinkronisasi Visual 1:1 di Detik `0.0s` (Wajib):**
      - Visual tepat pada detik pertama (`anchor.start_seconds` dan `overlay.start_seconds`, sekaligus `keep_segments[0].start_seconds`) **wajib langsung menampilkan objek, mobil modifikasi, komponen rusak/mahal, atau duel aksi yang persis disebut dalam `vo_text`**.
      - Contoh: jika `vo_text` berbunyi *"Triton Libot lawan Hilux Bejo, unggul mana?"*, detik `0.0s` wajib langsung menyorot wujud Triton Libot dan Hilux Bejo saat beraksi di jalur; jika `vo_text` berbunyi *"Modif ratusan juta, ternyata ini minus fatalnya!"*, detik `0.0s` wajib langsung menyorot *close-up* komponen bermasalah atau momen kendala di lapangan.
      - **Dilarang keras** memulai `anchor.start_seconds` dari *wide shot* mobil diam/parkir, transisi kamera kosong, atau muka host yang baru mulai berbicara.
  - **Audio-First Pacing (Maksimal 3 Detik / 6–8 Kata):** Tulis `vo_text` clickbait bahasa Indonesia yang ultra-singkat, padat, dan memancing debat (**wajib maksimal 6–8 kata** agar durasi audio TTS `id-ID-ArdiNeural` dengan `rate: "+8%"` selesai dalam **2,2–3,0 detik** dan tidak pernah melebihi 3 detik, bebas emoji dan bebas hashtag), fokus pada pertanyaan adu spek, bongkar kekurangan, atau biaya modif (misal: *"Modif ratusan juta, tapi ini minus fatalnya!"* atau *"Triton Libot lawan Hilux Bejo, unggul mana?"*), lalu langsung menyambung mulus ke klip utama tanpa *dead air*.
  - **Visual Grounding Wajib:** Isi kolom `visual_cue` terlebih dahulu untuk mendeskripsikan gerakan fisik/mekanis paling dramatis di layar tepat pada detik `0.0s` sebelum menuliskan `start_seconds` dan `end_seconds` pada `anchor` (dan `overlay` / `overlay_2`) agar timestamp akurat dan sinkron 1:1 dengan `vo_text`.
  - **Wajib Tata Letak Split-Screen (`split_screen` 1x1 atau `split_screen_2x1` 2x1 — Dilarang Keras `pip_card` & `center_hero`):**
      - **`split_screen` (1x1 — Standar Utama):** Membagi layar vertikal menjadi 2 panel besar (atas dan bawah) untuk menampilkan dua momen kontras sekaligus (misal: Unit Modif A di atas vs Unit Modif B di bawah, atau kondisi *part* jebol di atas vs pembuktian jalur lumpur di bawah). Wajib mengisi `anchor` dan `overlay`.
      - **`split_screen_2x1` (2x1 — Atas 2 Panel, Bawah 1 Panel Lebar):** Digunakan secara opsional **hanya jika terdapat 3 sudut pandang atau momen aksi berbeda yang kontras dan sinkron 1:1 tanpa repetisi visual** (2 panel berdampingan di bagian atas + 1 panel lebar utama di bagian bawah).
      - **Dilarang keras** menggunakan pola `"pip_card"` maupun `"center_hero"` pada segmen `composite`.
  - **Konsistensi Transisi & SFX (`transition_in` & `sfx`):**
      - Gunakan `"transition_in": "hard_cut"` secara konsisten agar intro langsung masuk tanpa jeda.
      - Kunci `"sfx": "bass_drop"` untuk momen klimaks/duel/banger (**Slot 3**) dan `"sfx": "whoosh"` untuk transisi cepat/teaser/proses (**Slot 1 & Slot 2**).
  - **Pagar Larangan Kurasi:** Hindari adegan statis orang berbicara ke kamera (*talking head*) untuk visual intro, hindari transisi/intro/outro bawaan video asli, dan **hindari potongan yang mengandung musik/lagu latar**.

## Format Output Wajib

1.  **Tabel Ringkasan:** Tampilkan tabel di luar blok kode dengan kolom: No, Kategori (`Hari_Slot_N`), Sumber / Channel, Segmen Chop-Chop (`keep_segments` & total durasi), dan Judul YouTube.
2.  **Blok Kode Python Terpadu (`CLIPPER_JOB`):**
      - Output wajib berupa satu assignment tunggal untuk seluruh hari/klip yang diminta dengan format persis: `CLIPPER_JOB = { ... }` (1 file `.py` tunggal, jangan dipecah per hari atau per 3 klip).
      - Isi setelah `CLIPPER_JOB =` harus satu object JSON yang valid: gunakan tanda kutip ganda, `true`/`false`/`null`, tanpa trailing comma, komentar, atau sintaks Python lain.
      - Jangan beri label fence seperti `json`, `swift`, atau `objectivec` di dalam isi yang harus disalin. Jika memakai Markdown fence untuk menampilkan manifest, gunakan `python`.
      - Beri instruksi eksplisit agar pengguna menyalin mulai dari `CLIPPER_JOB =` sampai kurung penutup terakhir `}` saja, menyimpannya ke file berakhiran `.py`, lalu mengimpornya ke Clipper98.

```python
CLIPPER_JOB = {
    "schema_version": 1,
    "mode": "multi_source_daily",
    "target_market": "ID",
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
            "voice_id": "id-ID-ArdiNeural",
            "rate": "+8%"
        }
    },
    "sources": [
        {
            "source_id": "source_01",
            "platform": "youtube",
            "url": "https://www.youtube.com/watch?v=VIDEO_ID_01",
            "video_id": "VIDEO_ID_01",
            "title": "Judul Video Sumber Asli",
            "duration_seconds": 1800
        }
    ],
    "requested_candidate_count": 3,
    "requested_slot_count": 3,
    "target_duration_seconds": 34,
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
            "start_seconds": 420,
            "end_seconds": 608,
            "keep_segments": [
                {
                    "start_seconds": 420,
                    "end_seconds": 437,
                    "reason": "Bedah perbedaan spek suspensi dan bobot overland Triton Libot vs Hilux Bejo.",
                    "narration": "",
                    "narration_offset_seconds": 0
                },
                {
                    "start_seconds": 591,
                    "end_seconds": 608,
                    "reason": "Pembuktian langsung kelemahan dan keunggulan keduanya di tanjakan lumpur ekstrem.",
                    "narration": "",
                    "narration_offset_seconds": 0
                }
            ],
            "selected": true,
            "hook": "",
            "reason": "Chop-chop 2 segmen padat (34 detik) adu spek dan bongkar minus Triton Libot vs Hilux Bejo di jalur berlumpur tanpa musik latar.",
            "caption": "Adu spek Triton Libot vs Hilux Bejo di jalur ekstrem",
            "hashtags": ["#shorts", "#otomotif", "#offroad", "#hilux", "#triton"],
            "youtube_title": "Jejelogy Adu Spek Triton Libot VS Hilux Bejo di Lumpur Ekstrem, Siapa Paling Tangguh!",
            "youtube_description": "Adu spek dan pembuktian langsung modifikasi Triton Libot melawan Hilux Bejo di jalur off-road berat.\n\n#shorts #otomotif #offroad #hilux #triton",
            "day": "Senin",
            "slot": 3,
            "composite": {
                "segments": [
                    {
                        "seg_id": 1,
                        "role": "cold_opening",
                        "vo_text": "Triton Libot lawan Hilux Bejo, unggul mana?",
                        "pattern": "split_screen",
                        "visual_cue": "Detik 0.0s langsung menampilkan Triton Libot di panel atas menghantam kubangan dalam dan Hilux Bejo di panel bawah menanjak jalur berlumpur.",
                        "anchor": {
                            "source_id": "source_01",
                            "start_seconds": 605,
                            "end_seconds": 608,
                            "scale": 1.0
                        },
                        "overlay": {
                            "source_id": "source_01",
                            "start_seconds": 420,
                            "end_seconds": 423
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
