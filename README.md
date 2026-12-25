# Dare Media Downloader 4.1

**Autor:** Darko Tadić (`dare.tadija@gmail.com` | https://t.me/Dare988)  
**Verzija:** 4.1  
**Platforma:** Windows 10 i Windows 11, 64-bit  
**Izdanja:** Windows Setup EXE (`Dare Media Downloader 4.1 Setup.exe`) i Portable ZIP (`Dare Media Downloader 4.1 Portable.zip`)  
**Licenca:** GNU GPL-3.0-only  
**GitHub repozitorijum:** https://github.com/daretadija-code/Dare-Media-Downloader

---

## O programu i autoru

**Dare Media Downloader 4.1** je besplatan, otvorenog koda (`GNU GPL-3.0-only`), višejezičan i potpuno pristupačan program za pretraživanje, preuzimanje i reprodukciju audio i video sadržaja. Posebno je prilagođen korisnicima koji rade pomoću tastature i čitača ekrana (**NVDA**, **JAWS**, **Windows Narrator**), uz potpunu podršku za rad mišem.

Autor programa, **Darko Tadić**, nije profesionalni programer, već ljubitelj računara, telefona i razvoja korisnih, jednostavnih i pristupačnih aplikacija.

---

## Novosti u verziji 4.1

- **Ugrađeni multimedijalni plejer (kartica `7. Plejer` / `Ctrl+P`):**
  - Reprodukcija lokalnih audio i video datoteka, kao i direktno strimovanje iz pretrage, plejlista, omiljenih i istorije.
  - **Podrazumevana jačina zvuka je 50%** (nikada 75% ili 100%), sa automatskim pamćenjem korisničkog podešavanja jačine zvuka u lokalnoj SQLite bazi.
  - Kontrole: Pusti/Pauziraj (`Ctrl+Space`), Zaustavi, Premotaj `-10s` / `+10s`, klizač napretka, utišavanje (`Ctrl+M`), podešavanje jačine (`Ctrl+Gore` / `Ctrl+Dole`).
- **Automatsko ažuriranje i samooporavak YouTube komponenti (`yt-dlp`):**
  - Bezbedna provera najnovije zvanične verzije `yt-dlp.exe` sa SHA-256 proverom integriteta, sigurnosnim testom pokretanja (`--version`), backup-om i automatskim rollback-om.
  - Automatsko prepoznavanje grešaka zastarele YouTube komponente pri preuzimanju ili reprodukciji — aplikacija sama bezbedno ažurira `yt-dlp.exe` u upisivi folder (radi i kada je program instaliran u `Program Files`) i automatski ponovo pokreće preuzimanje.
- **Omiljeni sadržaji (kartica `8. Omiljeni` / `Ctrl+8`):**
  - Čuvanje, pretraga, direktna reprodukcija i preuzimanje omiljenih audio/video zapisa i plejlista u SQLite bazi.
- **Potpuna podrška za miš i tastaturu + pouzdan kontekstni meni:**
  - `Shift+F10`, aplikacioni taster i desni klik miša otvaraju kontekstni meni sa opcijama za preuzimanje, reprodukciju, dodavanje u omiljene, kopiranje linka i prikaz informacija.
  - Dvoklik mišem pokreće reprodukciju u ugrađenom plejeru.
- **Informacije o sadržaju pre preuzimanja:**
  - Prikaz naziva videa, izvođača, trajanja, tipa, izvora i procenjene veličine pre početka preuzimanja.
- **Unapređeno upravljanje istovremenim preuzimanjima:**
  - Prikaz broja aktivnih, na čekanju i završenih preuzimanja, uz opcije *Pauziraj sve*, *Nastavi sve* i *Pokušaj sve ponovo*.
- **Dva zvanična Windows 64-bit izdanja:**
  - **`Dare Media Downloader 4.1 Setup.exe`** — standardna Windows instalacija (Inno Setup 6) sa pristupačnim prozorom licence (`I Agree` / `Alt+A`).
  - **`Dare Media Downloader 4.1 Portable.zip`** — potpuno portabilno izdanje bez instalacije, sa uključenim `.NET 10` runtime-om, `yt-dlp.exe`, `ffmpeg.exe` i `ffprobe.exe`.

---

## Prečice na tastaturi (NVDA / JAWS / Windows Narrator)

| Prečica | Radnja |
|---|---|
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
| `Shift+F10` / Aplikacioni taster | Kontekstualni meni u svim listama |
| `Razmak (Space)` | Označavanje / poništavanje stavke u listama |
| `Alt+A` | Prihvatanje licence (`I Agree`) u prozoru licence i instalaciji |

---

## Licenca

Ovaj projekat je objavljen pod licencom **GNU GPL-3.0-only**. Pogledajte [LICENSE](LICENSE).
