# Dare Media Downloader V3.0.3.1

**Autor:** Darko Tadić  
**Verzija:** V3.0.3.1  
**Platforma:** Windows 10 i Windows 11 (64-bit)  
**Tip distribucije:** Potpuno portabilna aplikacija (Portable, self-contained x64)  
**Licenca:** GNU GPL-3.0-only  
**Repozitorijum:** https://github.com/daretadija-code/Dare-Media-Downloader

---

## O programu i autoru

**Dare Media Downloader** je besplatan, otvorenog koda (`GNU GPL-3.0-only`) i potpuno pristupačan program za pretraživanje i preuzimanje audio i video sadržaja sa interneta. Posebno je prilagođen korisnicima koji rade pomoću tastature i čitača ekrana (**NVDA**, **JAWS**, **Windows Narrator**).

Autor programa, **Darko Tadić**, nije profesionalni programer, već ljubitelj računara, telefona i razvoja korisnih, jednostavnih i pristupačnih aplikacija.

---

## Glavne mogućnosti (V3.0.3.1)

- **9 glavnih kartica + odeljak Statistika:** Početna, Pretraživanje, Audio, Video, Plejliste, Preuzimanja, Istorija, Podešavanja, Pomoć i informacije, kao i Statistika preuzimanja aplikacije sa GitHub Releases.
- **Direktno pretraživanje iz programa:** Pretražite YouTube (pesme, video i cele plejliste) i SoundCloud po imenu pevača, nazivu pesme, albuma, grupe, plejliste ili emisije.
- **Kontekstualni meni (`Shift+F10` ili aplikacioni taster):** Brzo preuzimanje (Audio/Video), dodavanje u red preuzimanja, kopiranje linka, otvaranje plejliste i prikaz detaljnih informacija o stavci.
- **Audio formati:** MP3 (128, 192, 320 kbps), M4A, AAC, WAV i FLAC (kada izvor podržava).
- **Video formati i rezolucije:** MP4, MKV, WebM u rezolucijama 360p, 480p, 720p HD, 1080p Full HD, 1440p i 2160p 4K (kada izvor podržava), uz mogućnost izdvajanja zvuka iz videa.
- **Automatsko ažuriranje (GitHub Releases):** Automatska ili ručna provera novih verzija uz obaveznu potvrdu korisnika i bezbedno portabilno ažuriranje preko pomoćnog procesa koje čuva folder `data` (podešavanja i istoriju).
- **Statistika (GitHub Releases API):** Prikaz stvarnog broja preuzimanja EXE i Portable ZIP paketa direktno sa javnog GitHub API-ja (bez tokena/prijave), sa lokalnim keširanjem za prikaz bez interneta. *Napomena: GitHub statistika preuzimanja datoteka ne predstavlja evidenciju jedinstvenih korisnika.*
- **Dvojezični interfejs:** Srpski (podrazumevano) i Engleski (`sr` / `en`).
- **Lokalna SQLite baza:** Čuvanje podešavanja, istorije preuzimanja i keširane statistike u portabilnom `data` folderu (sa automatskim rezervnim folderom u `%LocalAppData%` ako folder programa nema dozvolu za pisanje).

---

## Pokretanje portabilne verzije

1. Preuzmite **`Dare-Media-Downloader-V3.0.3.1-Portable-x64.zip`** sa [GitHub Releases](https://github.com/daretadija-code/Dare-Media-Downloader/releases) stranice i raspakujte arhivu u željeni folder (podržava i putanje sa razmacima).
2. Pokrenite **`Dare Media Downloader.exe`**.
3. Nije potrebna instalacija niti naknadno instaliranje .NET Runtime okruženja — sve zavisnosti (`.NET 10`, `yt-dlp.exe`, `ffmpeg.exe`, `ffprobe.exe`) su već uključene u Portable ZIP paket.

---

## Prečice na tastaturi i pristupačnost (NVDA / JAWS / Narrator)

| Prečica | Radnja |
|---|---|
| `Ctrl+1` – `Ctrl+9` | Brzi prelazak na kartice 1 do 9 |
| `Ctrl+0` | Prelazak na odeljak Statistika |
| `Ctrl+F` | Direktan fokus na polje za pretraživanje sadržaja |
| `Enter` | Pokretanje pretrage ili učitavanje plejliste |
| `Razmak (Space)` | Označavanje / poništavanje stavke u listama |
| `Shift+F10` / Aplikacioni taster | Otvaranje kontekstualnog menija za označenu stavku |
| `Alt` | Otvaranje glavnog menija |
| `F1` | Pomoć i informacije o programu |

---

## Licenca

Ovaj projekat je objavljen pod licencom **GNU GPL-3.0-only**. Pogledajte datoteku [LICENSE](LICENSE) za detalje.
