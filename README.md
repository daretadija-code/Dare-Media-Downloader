# Dare Media Downloader 4.3

**Autor:** Darko Tadić (`dare.tadija@gmail.com` | https://t.me/Dare988)  
**Verzija:** 4.3  
**Platforma:** Windows 10 i Windows 11, 64-bit  
**Izdanja:** Windows Setup EXE (`Dare Media Downloader 4.3 Setup.exe`) i Portable ZIP (`Dare Media Downloader 4.3 Portable.zip`)  
**Android verzija (4.3):** https://github.com/daretadija-code/Dare-Media-Downloader-Android  
**Licenca:** GNU GPL-3.0-only  
**GitHub repozitorijum:** https://github.com/daretadija-code/Dare-Media-Downloader

---

## Novosti u verziji 4.3

- **20 potpuno prevedenih jezika** (usklađeno na Windows-u i Android-u): **English (podrazumevani)**, Srpski (latinica), Српски (ћирилица), Hrvatski, Bosanski, Deutsch, Français, Español, Italiano, Русский, Português, Polski, Türkçe, Nederlands, Українська, Čeština, Română, Български, Ελληνικά, Magyar.
- **Engleski (`en`) je podrazumevani jezik** prilikom prvog pokretanja na obe platforme.
- **Jedinstvena verzija 4.3** za Windows (Setup EXE + Portable ZIP) i Android (potpisani APK).

---

## O programu i autoru

**Dare Media Downloader 4.2** je besplatan, otvorenog koda (`GNU GPL-3.0-only`), višejezičan i potpuno pristupačan program za pretraživanje, reprodukciju i preuzimanje audio i video sadržaja. Posebno je prilagođen korisnicima koji rade pomoću tastature i čitača ekrana (**NVDA**, **JAWS**, **Windows Narrator**), uz potpunu podršku za rad mišem.

Autor programa, **Darko Tadić**, nije profesionalni programer, već ljubitelj računara, telefona i razvoja korisnih, jednostavnih i pristupačnih aplikacija.

---

## Novosti u verziji 4.2

- **Kaskadni kontekstni meni u svim listama (`Aplikacioni taster` / `Shift+F10` / desni klik miša) sa jasnim prečicama:**
  - **`Pusti` (`P`)** — odmah pokreće reprodukciju izabranog sadržaja u ugrađenom plejeru (sa podrazumevanom jačinom zvuka **50%**).
  - **`Preuzmi` (`R`) → `Audio preuzimanje` (`A`) / `Video preuzimanje` (`V`)** — direktan izbor željenog formata jednim potezom bez dodatnih prozora, sa jasnim prečicama `1`–`0` i razdvojenim sekcijama **Dostupni (izvorni)** i **Konvertovani (FFmpeg)**.
- **10 funkcionalnih audio formata (testirano sa FFmpeg/FFprobe):**
  - *Dostupni (izvorni):* **MP3**, **M4A**, **OPUS**, **AAC**
  - *Konvertovani (FFmpeg):* **FLAC**, **WAV**, **OGG (Vorbis)**, **WMA**, **AIFF**, **AC3**
- **10 funkcionalnih video formata (testirano sa FFmpeg/FFprobe):**
  - *Dostupni (izvorni):* **MP4**, **MKV**, **WEBM**, **MOV**
  - *Konvertovani (FFmpeg):* **AVI**, **WMV**, **FLV**, **MPEG (MPG)**, **TS**, **3GP**
- **Ugrađeni audio i video plejer (`7. Plejer` / `Ctrl+P`)** sa podrazumevanom jačinom zvuka **50%** i automatskim pamćenjem jačine u SQLite bazi.
- **Automatsko ažuriranje i samooporavak YouTube komponente (`yt-dlp`)** sa SHA-256 proverom, `--version` testom i automatskim backup/rollback mehanizmom.
- **Omiljeni sadržaji (`8. Omiljeni` / `Ctrl+8`)**, **10 jezika**, **GitHub ažuriranja**, **Šta je novo** i **Statistika**.

---

## Prečice na tastaturi (NVDA / JAWS / Windows Narrator)

| Prečica | Radnja |
|---|---|
| `Aplikacioni taster` / `Shift+F10` | Kontekstni meni: `P` (Pusti), `R` → `A`/`V` → `1`–`0` (Preuzmi u izabranom formatu), `D` (Omiljeni), `K` (Kopiraj link), `I` (Informacije) |
| `Ctrl+1` – `Ctrl+9` | Prelazak na glavne kartice (Početna, Pretraživanje, Audio, Video, Plejliste, Preuzimanja, Plejer, Omiljeni, Istorija) |
| `Ctrl+P` | Kartica ugrađenog Plejera |
| `Ctrl+,` | Kartica Podešavanja |
| `Ctrl+U` | Kartica Ažuriranja |
| `Ctrl+Shift+N` | Kartica Šta je novo i izmenjeno |
| `Ctrl+0` | Kartica Statistika preuzimanja |
| `F1` | Pomoć i informacije o programu |
| `Ctrl+F` | Direktan fokus na polje za pretraživanje |
| `Ctrl+Space` | Plejer: Pusti / Pauziraj |
| `Ctrl+Gore` / `Ctrl+Dole` | Plejer: Pojačaj / Smanji jačinu zvuka (±5%) |
| `Ctrl+M` | Plejer: Utišaj / Uključi zvuk |
| `Alt+A` | Prihvatanje licence (`I Agree`) u prozoru licence i instalaciji |

---

## Licenca

Ovaj projekat je objavljen pod licencom **GNU GPL-3.0-only**. Pogledajte [LICENSE](LICENSE).
