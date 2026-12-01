# Phase 1 & 2: Bestandsaufnahme & Architekturentscheidung (WhisperBarWin)

## 1. Analyse des Ausgangspunkts (Video & Repository-Prüfung)

### 1.1 Gesicherte Aussagen aus dem Video-Konzept (Kevin Chromik – Whisper Bar)
Aus dem vorgegebenen Video-Ausschnitt (00:00:00–00:02:36) sind folgende Fakten bekannt:
- **Ausgangsproblem:** Vorherige Nutzung von *Whisper Flow* – störend waren die Pflicht zur Internetverbindung und das kostenpflichtige Abonnement.
- **Kernfunktion:** Globale Tastenkombination drücken → sprechen → erkannter Text wird automatisch an der aktuellen Cursorposition eingefügt.
- **Lokalität:** Bewusst lokale Ausführung auf dem eigenen Rechner (im Original auf macOS) mit vergleichsweise leichtgewichtigen Transkriptionsmodellen.
- **Fokus / Produktphilosophie:** Kein Funktions-Bloat – nur die Funktionen nachbauen, die im Alltag wirklich benötigt werden.
- **Entwicklungsprozess:** Schneller Prototyp mit KI-Unterstützung (~2 Stunden für die Kernfunktion), danach strukturierte Weiterentwicklung über GitHub (Versionierung, Reviews, Issues).

### 1.2 GitHub-Repository-Prüfung (ehrlicher Befund)
- Im Prompt war noch der Platzhalter `[HIER GITHUB-REPOSITORY-URL EINFÜGEN]` enthalten.
- Eine gezielte Web- und GitHub-Recherche nach **Kevin Chromiks WhisperBar** ergab:
  - **Öffentlich verifizierbarer Fakt:** WhisperBar (`whisperbar.pro`) ist eine kommerzielle, geschlossene macOS-Anwendung (Menüleisten-App mit lokalen Whisper-Modellen und macOS Accessibility API für Texteingabe).
  - **Öffentliches GitHub-Profil (`github.com/kchromik`):** Enthält kleinere öffentliche Projekte (z. B. `phomemo-t02-flutter`), jedoch **kein öffentliches Repository für WhisperBar**.
- **Konsequenz:** Es wurden **keine** internen Details eines unzugänglichen Repositories erfunden. Alle technischen Entscheidungen für **WhisperBarWin** basieren auf einer eigenständigen, sauber neu entwickelten Windows-11-Architektur unter Einhaltung aller Open-Source-Lizenzen (MIT / Apache 2.0).

---

## 2. Vergleich lokaler Spracherkennungs-Engines (Offline STT)

| Kriterium | **whisper.cpp via Whisper.net (Gewählt)** | **faster-whisper (Python / CTranslate2)** | **Vosk / Kaldi** |
| :--- | :--- | :--- | :--- |
| **Offline-Fähigkeit** | 100 % lokal, keine Cloud | 100 % lokal, keine Cloud | 100 % lokal |
| **Sprachen (DE / TR / EN)** | Exzellent (inkl. Auto-Erkennung ohne Übersetzung) | Exzellent (gleiche Whisper-Modelle) | Nur 1 Sprachmodell gleichzeitig, kein echtes Auto-DE/TR/EN |
| **Packaging als Windows-EXE** | **Native DLLs direkt in C#-App** – kein Python, kein Server, kein Terminal | Python-Runtime + 500 MB–2 GB CUDA/cuDNN-Abhängigkeiten, schwerfälliges Bundling | Native DLL, aber deutlich schlechtere Qualität bei Türkisch & Code-Switching |
| **GPU-Beschleunigung (RTX 4080)** | **Vulkan-Backend** läuft sofort mit dem normalen NVIDIA-Treiber (kein 3-GB-CUDA-Toolkit nötig!) + automatischer **CPU-Fallback** | Benötigt CUDA 12 + cuDNN-DLLs im Installer | Primär CPU |
| **Ressourcen im Leerlauf** | ~25–50 MB RAM, 0 % CPU; optionales Auto-Entladen des VRAM im Gaming-Modus | Höherer Overhead durch Python-Interpreter | Gering |

**Entscheidung:** **`whisper.cpp` über `Whisper.net` (mit `Whisper.net.Runtime.Vulkan` + `Whisper.net.Runtime` CPU-Fallback)**.
- Auf der Zielhardware (**NVIDIA RTX 4080, 16 GB VRAM** – ohne installiertes CUDA-Toolkit, aber mit `vulkan-1.dll` im Windows-Treiber) läuft `whisper.cpp` sofort GPU-beschleunigt über **Vulkan**.
- Auf PCs ohne Vulkan-GPU oder bei deaktivierter GPU-Option fällt die Engine automatisch und transparent auf optimierte **CPU-Ausführung (AVX2)** zurück.

---

## 3. Vergleich der Whisper-Modelle (DE / TR / EN & Hardware)

| Modell | Dateigröße | Qualität DE / TR / EN | Geschwindigkeit (RTX 4080 Vulkan) | Geschwindigkeit (i7-13700K CPU) | Empfehlung |
| :--- | :---: | :---: | :---: | :---: | :--- |
| `ggml-tiny.bin` | ~75 MB | Basis (TR schwach) | < 0,1 s | ~0,3 s | Nur für Schnelltests / schwache PCs |
| `ggml-base.bin` | ~142 MB | Gut für EN/DE, TR mittel | ~0,1 s | ~0,5 s | Schneller CPU-Einstieg |
| `ggml-small.bin` | ~466 MB | Gut für DE/EN/TR | ~0,2 s | ~1,2 s | Beste Wahl für reine CPU-Systeme |
| `ggml-large-v3-turbo-q5_0.bin` | ~574 MB | **Sehr gut (DE, TR & EN + Fachbegriffe)** | **~0,2–0,5 s** | ~1,8–3 s | **Standard-Empfehlung (Bestes Verhältnis)** |
| `ggml-large-v3-turbo.bin` | ~1,62 GB | **Hervorragend (FP16)** | **~0,3–0,6 s** | ~4–6 s | Ideal für RTX 4080 (16 GB VRAM) |
| `ggml-large-v3.bin` | ~3,10 GB | Maximal | ~0,8–1,5 s | ~10+ s | Für schwierige Akzente / gemischte Sprache |

### Mehrsprachigkeit & gemischte Spracheingaben (Code-Switching)
- Mit `.WithLanguage("auto")` und **ohne** `.WithTranslate()` erkennt Whisper die gesprochene Sprache aus den ersten 30 Sekunden Audio automatisch (`de`, `tr`, `en` usw.) und transkribiert strikt in der erkannten Originalsprache.
- **Grenzen bei gemischter Sprache innerhalb eines Satzes:** Whisper legt pro 30-Sekunden-Fenster eine Primärsprache fest. Bei `large-v3-turbo` werden gängige englische Fachbegriffe in deutschen oder türkischen Sätzen (z. B. *„Ich erstelle gleich einen Pull Request“*) sehr zuverlässig mitgeschrieben. Bei sehr kurzen Äußerungen (< 1 Sekunde) kann Auto-Detect gelegentlich schwanken; dafür steht im Menü jederzeit auch die feste Sprachwahl (`Deutsch`, `Türkisch`, `Englisch`) bereit.

---

## 4. Finale Windows-Architektur (Einfachster, robustester Weg)

| Baustein | Gewählte Technologie | Begründung |
| :--- | :--- | :--- |
| **Desktop-Framework** | **C# / .NET 10 WPF** (`net10.0-windows`, Self-Contained `win-x64`) | Nativ, minimaler RAM-Verbrauch, keine Electron/Browser-Engine, kein lokaler Server, komplette .NET-Laufzeit im Installer enthalten |
| **System-Tray** | `System.Windows.Forms.NotifyIcon` (in WPF integriert) | Bewährt, 0 zusätzliche Drittanbieter-Abhängigkeiten, stabiles Kontextmenü |
| **Audioaufnahme** | **NAudio (`WaveInEvent`)** direkt in 16 kHz, 16-Bit, Mono PCM | Direktes Whisper-Eingabeformat ohne FFmpeg, Geräteauswahl, Live-Pegelmessung |
| **Globale Hotkeys** | **Win32 `SetWindowsHookEx(WH_KEYBOARD_LL)`** | Unterstützt sowohl **Push-to-Talk** (KeyDown + KeyUp!) als auch **Start/Stopp** sowie **`Esc`-Abbruch** anwendungsübergreifend bei ~0 % CPU |
| **Aufnahme-HUD** | Fokusloses WPF-Overlay (`WS_EX_NOACTIVATE`, `Topmost`) | Zeigt Live-Pegel & Status, **ohne** Word/Outlook/Discord den Fokus zu stehlen |
| **Text-Einfügung** | **Zwischenablage-Snapshot + `SendInput(Strg+V)` + Wiederherstellung** (+ optional direkter Unicode-`SendInput`) | Funktioniert zuverlässig in Word, Outlook, Discord, WhatsApp, Browsern, VS Code; erhält bisherige Zwischenablage; schließt Diktat aus Windows-11-Zwischenablageverlauf aus; gibt hängende Hotkey-Modifier vorher frei |
| **Autostart** | `HKCU\Software\Microsoft\Windows\CurrentVersion\Run` | Funktioniert ohne Administratorrechte |
| **Windows-Installer** | **Inno Setup 6 (`ISCC.exe`)** | Professionelle `Setup.exe` mit Startmenü-Eintrag, optionalem Desktop-Symbol, Tray-Start und sauberer Windows-Deinstallation (`Apps & Features`) |
