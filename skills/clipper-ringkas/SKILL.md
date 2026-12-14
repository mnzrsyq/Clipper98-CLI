---
name: clipper-ringkas
description: Memilih bagian penting dari video YouTube panjang untuk membuat satu versi lebih pendek, dengan opsi narasi VO, lalu menyusun manifest Clipper98. Gunakan saat ingin meringkas satu video tanpa mempercepatnya.
---

# Clipper Ringkas Video

## Tujuan

Buat satu manifest untuk satu video ringkas. Aplikasi Clipper98 mengunduh bagian yang dipertahankan, menyambungkannya dalam urutan asli pada kecepatan normal, lalu dapat menambahkan subtitle dan narasi TTS lokal/online sesuai opsi pengguna. Skill ini berbeda dari `clipper`, yang memilih beberapa klip pendek mandiri.

## Alur kerja

1.  **Pengecekan Spreadsheet Riwayat / Blacklist via URL Langsung — Tab `RINGKAS` (Wajib, Non-Blocking):** Sebelum menyusun manifest, akses langsung Google Spreadsheet riwayat pada URL berikut tanpa perlu mencari berdasarkan judul file: `https://docs.google.com/spreadsheets/d/1PH4NNxgstavot2zDIVBPgL36MfKjjpSRhRyzlZU2VOU/edit` Baca isi spreadsheet tersebut dan fokus pada **sheet/tab `RINGKAS`**. Periksa apakah URL / `video_id` sumber atau rentang detik (`keep_segments`) yang diminta sudah pernah tercatat di tab **`RINGKAS`**:
      * Jika `video_id` sumber sudah tercatat atau rentang detiknya tumpang tindih pada tab `RINGKAS`, beri tahu pengguna bahwa video/segmen tersebut sudah pernah masuk daftar riwayat agar tidak terjadi duplikasi (kecuali pengguna secara eksplisit meminta tetap diproses).
      * Bila pengguna meminta pencatatan riwayat baru ke spreadsheet, tambahkan baris baru hanya ke dalam **sheet/tab `RINGKAS`** (jangan mencampur ke tab `US` atau `ID`).
      * Jika spreadsheet tidak dapat diakses sementara atau tab `RINGKAS` masih kosong, tetap lanjutkan proses pembuatan manifest seperti biasa tanpa memblokir eksekusi.
2.  Ambil URL, `target_duration_seconds`, `narration=on|off`, dan target channel/audiens (`US` atau `ID`) dari prompt. Nilai target `0` berarti otomatis; narasi default `off` bila parameternya tidak diberikan.
3.  **Penanda `target_market` Wajib:** Tentukan nilai `"target_market": "US"` atau `"target_market": "ID"` dari target channel/audiens yang dinyatakan pengguna. Jangan menebak dari bahasa atau topik video. Jika target channel/audiens belum jelas, tanyakan `US` atau `ID` terlebih dahulu sebelum membuat manifest.
4.  Analisis isi visual dan audio video yang sebenarnya. Gunakan adegan, urutan, ucapan, suara, dan aksi yang relevan. Jangan menentukan cut hanya dari judul/deskripsi. Jika video atau timestamp tak dapat diperiksa, jangan mengarang; jelaskan hambatannya.
5.  Pahami alur video dari pembukaan hingga hasil akhir, kesimpulan, atau payoff. Untuk video proses, perhatikan tahapan visual walaupun narasi sumber sedikit.
6.  Pilih bagian yang perlu dipertahankan. Buang jeda, pengulangan, bagian menunggu, penyimpangan, dan bagian yang tidak menambah konteks. Jangan membuang setup atau tahap yang diperlukan untuk memahami langkah berikutnya.
7.  Pertahankan rentang sesedikit mungkin sambil menjaga alur. Awali dan akhiri pada batas ucapan, aksi, atau adegan yang wajar. Jangan mempercepat video dan jangan memotong tindakan atau kalimat yang masih berlangsung.
8.  Tulis alasan spesifik untuk setiap rentang. Urutkan berdasarkan waktu sumber; waktu adalah detik bulat absolut dan rentang tidak boleh tumpang tindih.
9.  Jika `narration=on`, tulis satu bagian VO yang ringkas untuk tiap rentang. Narasi harus terdengar seperti pencerita yang menjelaskan jalannya proses secara alami, dengan alur dan transisi antarpotongan yang enak didengar seperti video contoh pengguna. Jangan membuatnya kaku seperti daftar aksi atau laporan per frame. Sedikit jembatan narasi yang bertumpang tindih dengan perpindahan gambar boleh jika terdengar wajar.
10. Narasi harus tetap berpijak pada audio dan visual yang benar-benar tersedia. Jelaskan aksi, perubahan, atau hasil yang dapat dilihat/didengar; jangan menambahkan sebab, niat, dialog, identitas, atau fakta yang tidak didukung. Jika detailnya kurang jelas, gunakan kalimat netral atau hilangkan detail itu. Jangan menyebut hasil yang baru terlihat pada bagian yang tidak dipertahankan.
11. Jika `narration=off`, isi `narration` setiap bagian dengan string kosong. Jangan membuat teks VO.
12. Selalu buat judul dan deskripsi siap tempel untuk unggahan YouTube berdasarkan keseluruhan video ringkas. Judul maksimal 100 karakter. Deskripsi boleh lebih panjang, maksimal 5.000 karakter, dan menempatkan minimal 5 hashtag relevan potensi viral pada baris terakhir.
13. Target durasi adalah perkiraan, bukan batas keras. Jangan memaksa target yang merusak alur atau menghilangkan tahap penting. Nyatakan durasi yang lebih sesuai di `condensed_summary` bila perlu.
14. **Format Output Wajib:**
      - Output harus satu assignment dengan format persis: `CLIPPER_JOB = { ... }`
      - Isi setelah `CLIPPER_JOB =` harus satu object JSON yang valid: gunakan tanda kutip ganda, `true`/`false`/`null`, tanpa trailing comma, komentar, atau sintaks Python lain.
      - Jangan beri label fence seperti `json`, `swift`, atau `objectivec` di dalam isi yang harus disalin. Jika memakai Markdown fence untuk menampilkan manifest, gunakan `python`.
      - Laporkan jumlah bagian, perkiraan durasi akhir, dan judul di luar blok kode. Minta pengguna menyalin mulai dari `CLIPPER_JOB =` sampai kurung penutup terakhir `}` saja, menyimpannya sebagai file berakhiran `.py` (bukan JSON mentah tanpa pembungkus `CLIPPER_JOB =`), lalu mengimpornya ke Clipper98. Jangan mengklaim file sudah disimpan atau video telah dirender.

## Format manifest wajib

File hanya berisi satu assignment `CLIPPER_JOB = { ... }` yang diawali `CLIPPER_JOB =` dan diikuti satu object JSON valid (`true`, `false`, `null`, tanda kutip ganda, tanpa trailing comma). Jangan tambahkan import, fungsi, class, pemanggilan fungsi, komentar, kode jaringan, shell, `subprocess`, `eval`, `exec`, atau blok `__main__`. Pertahankan seluruh skema dan field wajib termasuk `schema_version`, `mode`, `target_market`, `source`, `constraints`, `keep_segments`, dan `clips_data`.

```python
CLIPPER_JOB = {
    "schema_version": 1,
    "mode": "condense",
    "target_market": "ID",
    "source": {
        "platform": "youtube",
        "url": "URL_YOUTUBE_ASLI",
        "video_id": "ID_VIDEO",
        "title": "Judul video sumber",
        "duration_seconds": null
    },
    "requested_candidate_count": 1,
    "target_duration_seconds": 180,
    "hero_frame_seconds": 145.0,
    "thumbnail_hook": "ROASTING SAIFUL GOSONG",
    "condensed_summary": "Ringkasan isi video dan perkiraan durasi hasil yang sesuai.",
    "youtube_title": "Judul video ringkas yang spesifik dan maksimal 100 karakter",
    "youtube_description": "Deskripsi akurat, siap tempel ke YouTube Studio.\n\n#hashtag1 #hashtag2 #Shorts #viral #fyp",
    "keep_segments": [
        {
            "start_seconds": 0,
            "end_seconds": 42,
            "reason": "Pembukaan dan konteks yang diperlukan untuk mengikuti proses.",
            "narration": "NARASI_SINGKAT_YANG_DIDUKUNG_POTONGAN_INI",
            "narration_offset_seconds": 0
        },
        {
            "start_seconds": 125,
            "end_seconds": 214,
            "reason": "Tahap inti yang memperlihatkan perubahan utama.",
            "narration": "NARASI_SINGKAT_YANG_DIDUKUNG_POTONGAN_INI",
            "narration_offset_seconds": 0
        }
    ],
    "constraints": {
        "min_duration_seconds": 0,
        "max_duration_seconds": 0,
        "max_height": 1080
    },
    "clips_data": []
}
```

## Pemeriksaan sebelum menyerahkan

  - Pastikan output diawali `CLIPPER_JOB =` dan isinya merupakan satu object JSON yang valid (`true`/`false`/`null`, tanda kutip ganda, tanpa trailing comma atau komentar).
  - Pastikan `"target_market"` bernilai `"US"` atau `"ID"` sesuai target channel/audiens yang dinyatakan pengguna, terletak di samping `schema_version` dan `mode`.
  - Pastikan `mode` bernilai `condense` dan `clips_data` kosong (`[]`).
  - Isi `keep_segments` dengan 1–100 rentang yang berurutan, punya alasan spesifik, berada dalam durasi sumber bila diketahui, dan tidak saling tumpang tindih.
  - Jumlahkan durasi setiap rentang untuk memperkirakan panjang hasil; jangan menghitung jarak dari rentang pertama sampai terakhir.
  - Pastikan `youtube_title` sesuai isi hasil dan maksimal 100 karakter. `youtube_description` maksimal 5.000 karakter, faktual, siap unggah, dan minimal 5 hashtag relevan potensi viral hanya berada pada baris terakhir.
  - `hero_frame_seconds` adalah detik visual puncak dari salah satu keep_segments (angka float atau integer) di mana visual paling menarik/klimaks untuk dijadikan cover thumbnail 9:16.
  - `thumbnail_hook` adalah teks hook cover thumbnail: WAJIB 2–4 KATA SAJA, HURUF BESAR SEMUA (ALL CAPS), sangat click-worthy / memancing rasa penasaran penonton. Dilarang membuat kalimat panjang atau generik.
  - Saat narasi aktif, isi setiap `narration` dengan VO yang mendukung rentang terkait. Dengarkan alurnya sebagai satu video utuh: kalimat boleh menjembatani cut, tetapi setiap klaim tetap harus didukung bagian video yang dipertahankan.
  - Saat narasi mati, semua nilai `narration` harus berupa string kosong.
  - Ambil `video_id` dari URL dan isi durasi sumber bila diketahui. Bila tidak diketahui, gunakan `null`.
  - Pastikan file yang diinstruksikan untuk diimpor berakhiran `.py` dan dimulai dengan `CLIPPER_JOB =`, bukan JSON mentah.

Balas pengguna dalam bahasa Indonesia.
