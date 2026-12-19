<p align="center">
  <img src="src/Sohbet/Assets/sohbet-banner.png" alt="Sohbet" width="420">
</p>

# Sohbet – Lokales Offline-Diktat für Windows 11

**Sohbet** ist eine schlanke, kostenlose, vollständig offline nutzbare Windows-11-Desktop-Anwendung für schnelles Sprache-zu-Text-Diktieren – inspiriert vom Grundprinzip von Kevin Chromiks *Whisper Bar*.

**Grundprinzip:** Globale Tastenkombination drücken → sprechen (Deutsch, Türkisch oder Englisch) → der erkannte Text wird lokal transkribiert und automatisch an der aktuellen Cursorposition in **Outlook, Word, Discord, WhatsApp, Browser, VS Code** oder jede andere Windows-App eingefügt.

---

## Hauptfunktionen

- **100 % Offline & kostenlos:** Lokale Spracherkennung über `whisper.cpp` (`Whisper.net`) – keine Cloud, kein Abo, keine API-Schlüssel, keine Übertragung von Audioaufnahmen.
- **Automatische Mehrsprachigkeit (DE / TR / EN / …):** Erkennt Deutsch, Türkisch und Englisch automatisch und transkribiert **immer in der gesprochenen Originalsprache** (keine ungefragte Übersetzung).
- **Optimiert für RTX 4080 + CPU-Fallback:** Nutzt GPU-Beschleunigung über **Vulkan** (läuft sofort mit dem normalen NVIDIA-Treiber, ohne 3-GB-CUDA-Toolkit!) und fällt auf PCs ohne GPU automatisch auf optimierte **CPU-Ausführung** zurück.
- **Gaming-freundlich:** Nahezu 0 % CPU im Hintergrund; optionales automatisches Entladen des Modells aus dem VRAM/RAM nach Inaktivität (Standard: 5 Minuten).
- **Globale Tastenkombination:** Frei konfigurierbar (Standard: `Strg + Umschalt + Leertaste`), unterstützt **Push-to-Talk** (gedrückt halten) und **Start/Stopp** (umschalten) sowie jederzeitigen Abbruch mit `ESC`.
- **Fokusloses Aufnahme-Overlay:** Zeigt Live-Mikrofonpegel, Aufnahmedauer und Status, ohne dem aktiven Fenster den Fokus zu stehlen.
- **Sauberes Einfügen am Cursor:** Nutzt standardmäßig Zwischenablage + `Strg+V` und **stellt den vorherigen Inhalt der Zwischenablage automatisch wieder her** (ohne den Windows-11-Zwischenablageverlauf `Win+V` zuzumüllen). Alternativ steht direkte Unicode-Tastatureingabe bereit.
- **Echte installierbare Windows-EXE:** Professioneller Inno-Setup-6-Installer inkl. .NET-Laufzeit, Startmenü-Eintrag, optionalem Desktop-Symbol, System-Tray-Integration und sauberer Windows-Deinstallation.

---

## Installation (Windows 11)

1. Starte die Installationsdatei **`Sohbet-Setup-1.1.0.exe`** (aus `installer\Output\` oder dem GitHub-Release).
2. Folge dem deutschen Installationsassistenten (optional: Desktop-Symbol und Windows-Autostart auswählen).
3. Starte **Sohbet** über das Startmenü (es erscheint zusätzlich ein Mikrofon-Symbol im Windows-Infobereich rechts unten).
4. **Einmalige Modell-Einrichtung:** Beim ersten Start öffnet sich der Tab **„Sprache & Modelle“**.
   - Empfehlung für Deutsch, Türkisch & Englisch (besonders mit RTX 4080): **`Large v3 Turbo (Q5 – Empfohlen)`** (~574 MB) oder **`Large v3 Turbo (FP16)`** (~1,62 GB).
   - Empfehlung für reine CPU-Systeme: **`Small`** (~466 MB) oder **`Base`** (~142 MB).
   - Klicke auf **„Herunterladen“** (oder importiere offline eine bereits vorhandene `.bin`-Datei über **„.bin importieren (Offline)“**).
5. Nach Abschluss dieses einmaligen Schritts arbeitet Sohbet **dauerhaft und vollständig ohne Internetverbindung**.

---

## Bedienung im Alltag

1. Klicke in ein beliebiges Textfeld (z. B. Outlook-E-Mail, Word-Dokument, Discord-Chat, WhatsApp, Browser).
2. Drücke deine globale Tastenkombination (Standard: **`Strg + Umschalt + Leertaste`**):
   - **Push-to-Talk (Standard):** Gedrückt halten, sprechen, loslassen → Text wird lokal erkannt und direkt eingefügt.
   - **Start / Stopp:** Einmal drücken zum Starten, sprechen, erneut drücken zum Beenden & Einfügen.
3. **Aufnahme abbrechen:** Drücke während der Aufnahme jederzeit **`ESC`** – die Aufnahme wird sofort verworfen und es wird nichts eingefügt.
4. **System-Tray:** Rechtsklick auf das Mikrofon-Symbol im Infobereich erlaubt Schnellzugriff auf Aufnahme, Moduswechsel, Kopieren des letzten Diktats, Einstellungen und Beenden.

---

## Wichtige Einstellungen

- **Aufnahme & Hotkey:**
  - Mikrofon auswählen und über **„Mikrofon testen“** den Live-Pegel prüfen.
  - Tastenkombination per Klick auf **„Tastenkombination aufnehmen“** frei neu belegen (oder Presets `Strg+Umschalt+Space`, `Alt+Leertaste`, `F9` nutzen).
  - Zwischen **Push-to-Talk** und **Start/Stopp** wechseln.
  - Dezente Start-/Stopp-Töne sowie Position des Aufnahme-HUDs konfigurieren.
- **Sprache & Modelle:**
  - **Automatisch erkennen (DE/TR/EN)** (Standard) oder feste Sprache (`Deutsch`, `Türkisch`, `Englisch`).
  - Optionales Feld **Initial Prompt** für häufige Fachbegriffe, Namen oder gemischte Spracheingaben.
  - **GPU-Beschleunigung (Vulkan)** ein-/ausschalten.
  - **Gaming-Modus (Auto-Entladen):** Entlädt das Modell nach Inaktivität automatisch aus VRAM/RAM (0 MB VRAM-Belegung beim Spielen).
- **Einfügen & System:**
  - Zwischenablage-Wiederherstellung und Verzögerung (Standard: 220 ms – optimal für Electron-Apps wie Discord/WhatsApp).
  - **Direkte Unicode-Tastatureingabe** als Alternative für Programme, die `Strg+V` blockieren.
  - Optional: **Erkannten Text vor dem Einfügen anzeigen** (mit Bearbeitungs- und Bestätigungsdialog).
  - **Autostart mit Windows** und **Minimiert im Infobereich starten**.

---

## Fehlerbehebung

| Problem | Lösung |
| :--- | :--- |
| **Kein Text erscheint nach dem Diktieren** | Prüfe im Tab *Aufnahme & Hotkey* mit **„Mikrofon testen“**, ob ein Pegel ausschlägt. Prüfe außerdem in Windows unter *Einstellungen → Datenschutz & Sicherheit → Mikrofon*, ob Desktop-Apps Mikrofonzugriff haben. |
| **Text wird in einer bestimmten App nicht eingefügt** | Erhöhe unter *Einfügen & System* die Wiederherstellungs-Verzögerung auf `300–400 ms` oder schalte testweise auf **„Direkte Unicode-Tastatureingabe“** um. Falls die Ziel-App als Administrator läuft (z. B. bestimmte Spiele/Tools), starte Sohbet bei Bedarf ebenfalls mit erhöhten Rechten (Windows UIPI). |
| **Sprache wird bei sehr kurzen Wörtern verwechselt** | Nutze mindestens das Modell **`Large v3 Turbo (Q5)`** statt `tiny`/`base` oder stelle bei längeren einsprachigen Texten vorübergehend die feste Sprache ein. |
| **Zwischenablage wird nicht wiederhergestellt** | Prüfe, ob die Option *„Vorherigen Inhalt der Zwischenablage wiederherstellen“* aktiv ist. Manche Zwischenablage-Manager sperren die Zwischenablage kurzzeitig – eine Verzögerung von `250 ms` hilft hier zuverlässig. |
| **Offline-Einrichtung auf einem PC ohne Internet** | Lade eine beliebige `ggml-*.bin`-Datei aus `ggerganov/whisper.cpp` auf einem anderen Gerät herunter und importiere sie in *Sprache & Modelle → „.bin importieren (Offline)“* (oder kopiere sie direkt nach `%LocalAppData%\Sohbet\Models\`). |

---

## Entwicklung & eigenen Windows-Installer bauen

Voraussetzungen für Entwickler:
- Windows 10/11 (x64)
- [.NET 10 SDK](https://dotnet.microsoft.com/)
- [Inno Setup 6](https://jrsoftware.org/isinfo.php) (für die Setup-EXE)

```powershell
# Tests ausführen
dotnet test tests\Sohbet.Tests\Sohbet.Tests.csproj -c Release

# Komplette App inkl. Tests + Self-Contained Build + Windows-Installer bauen
powershell -ExecutionPolicy Bypass -File installer\build-installer.ps1 -Version "1.1.0"
```

Der fertige Windows-Installer liegt anschließend unter:
`installer\Output\Sohbet-Setup-1.1.0.exe`

---

## Umbenennung: WhisperBarWin → Sohbet (ab v1.1.0)

Bis Version 1.0.0 hieß die App **WhisperBarWin**. Ab v1.1.0 heißt sie **Sohbet** (Programmdatei `Sohbet.exe`).

- Der Sohbet-Installer erkennt eine vorhandene WhisperBarWin-Installation und bietet an, sie zu entfernen.
- Beim ersten Start übernimmt Sohbet automatisch Einstellungen und bereits heruntergeladene Sprachmodelle aus `%LocalAppData%\WhisperBarWin\` nach `%LocalAppData%\Sohbet\` – nichts muss neu heruntergeladen werden.
- Ein alter Autostart-Eintrag „WhisperBarWin“ wird beim Speichern der Einstellungen entfernt.

---

## Projektstruktur

```text
Sohbet/
├── src/Sohbet/                        # WPF-App (.NET 10, win-x64)
│   ├── App.xaml(.cs)                  # Start, Single-Instance-Mutex, Tray-Start (--minimized)
│   ├── Models/                        # AppSettings (Einstellungen) und Whisper-Modellkatalog
│   ├── Services/
│   │   ├── AudioRecorderService.cs    # Mikrofonaufnahme (NAudio, 16 kHz Mono PCM, RMS-Pegel)
│   │   ├── DictationCoordinator.cs    # Ablaufsteuerung: Aufnahme → Transkription → Einfügen
│   │   ├── GlobalHotkeyService.cs     # Globaler Low-Level-Tastatur-Hook (Push-to-Talk / Toggle / ESC)
│   │   ├── ModelManagerService.cs     # Download/Import/Löschen der GGML-Modelle (HuggingFace)
│   │   ├── SettingsService.cs         # settings.json in %LocalAppData%\Sohbet, Autostart
│   │   ├── SoundFeedbackService.cs    # Start-/Stopp-/Abbruch-Töne
│   │   ├── TextInjectorService.cs     # Einfügen per Zwischenablage + Strg+V oder Unicode-SendInput
│   │   ├── TranscriptPostProcessor.cs # Entfernt Whisper-Artefakte wie [BLANK_AUDIO], (Musik) …
│   │   └── WhisperTranscriptionService.cs # whisper.cpp (Vulkan-GPU / CPU), Auto-Entladen
│   ├── Assets/                        # App-Icon (app.ico), Logo-PNG und Logo-Banner
│   └── UI/                            # Hauptfenster, Aufnahme-Overlay, Vorschaudialog, Tray-Icon
├── tests/Sohbet.Tests/                # xUnit-Tests (Kernlogik + optionale Live-Whisper-Tests)
├── installer/                         # Inno-Setup-6-Skript + Build-Skript für die Setup-EXE
├── docs/                              # Analyse- und Architekturdokument
└── .github/workflows/                 # CI: Build, Tests und Release
```

Laufzeitdaten (Einstellungen und heruntergeladene Modelle) liegen ausschließlich lokal unter `%LocalAppData%\Sohbet\` und werden nicht versioniert.

---

## Architektur & Hintergrund

Die vollständige Phase-1- und Phase-2-Analyse (inkl. ehrlicher Prüfung des Whisper-Bar-Konzepts, Engine-Vergleich und Architekturentscheidung) findest du in [docs/ANALYSE_UND_ARCHITEKTUR.md](docs/ANALYSE_UND_ARCHITEKTUR.md).

## Lizenz

MIT-Lizenz – siehe [LICENSE](LICENSE). Verwendete Open-Source-Komponenten: `whisper.cpp` / `Whisper.net` (MIT), `NAudio` (MIT).
