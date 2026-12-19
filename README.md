# Interrupt-Monitor

Welche CPU reagiert, wenn du die Maus bewegst? Der Interrupt-Monitor zeigt **Interrupts, DPCs und Threadwechsel** für jede logische CPU in einem Fenster. So kannst du kurze Spitzen mit der Aktivität auf anderen Kernen vergleichen.

**[Windows-Version herunterladen](https://github.com/dontXknow/Interrupt-Monitor/releases/latest)** · [Beispiel mit einer Gaming-Maus](#maustest) · [Selbst kompilieren](#selbst-kompilieren)

![Interrupt-Monitor mit Beispieldaten für 16 logische CPUs und einem Messfenster von 100 ms](docs/monitor.png)

*Die Vorschau verwendet frei gewählte Beispieldaten.*

## Schnellstart

1. Du brauchst Windows x64, eine Prozessorgruppe mit maximal 64 logischen CPUs und die [.NET 10 Desktop Runtime für Windows x64](https://dotnet.microsoft.com/en-us/download/dotnet/10.0).
2. Lade die Datei **Interrupt-Monitor.exe** aus den [Releases](https://github.com/dontXknow/Interrupt-Monitor/releases/latest) und starte sie direkt. Die EXE ist unsigniert. Im Release findest du auch die SHA-256-Prüfsumme.
3. Starte mit **100 ms**. Für kurze Spitzen kannst du 50 ms wählen. Für einen ruhigeren Verlauf stehen 200 ms, 500 ms und 1 s zur Auswahl. **Pause** hält die Werte fest, **Weiter** beginnt mit einer neuen Messung.

Die App benötigt keine Administratorrechte. Sie liest Windows-Zähler und die beim Start verfügbaren IRQ-Einstellungen. Sie ändert weder Treiber noch CPU-Affinität oder RSS. Die App erfasst keine Mauspositionen und speichert oder überträgt keine Messdaten.

## Maustest

Lass die Maus fünf Sekunden liegen. Bewege sie dann fünf Sekunden im Kreis und halte wieder still. Wiederhole den Versuch im gleichen Fenster. Wechsle bei einem Vergleich immer nur eine Einstellung, etwa die Abfragerate der Maus.

In der Vorschau oben liegt das gesetzte USB-Ziel auf **CPU 6**. Auf **CPU 2** sind trotzdem mehr Interrupts und Threadwechsel zu sehen. Wie passt das zusammen?

Ein USB-Controller kann eine Eingabe auf CPU 6 melden. Danach kann Windows einen Thread auf CPU 2 aufwecken, der die Eingabe weiterverarbeitet. Dadurch kann auch der Interrupt-Zähler auf CPU 2 steigen. Ob bei einer bestimmten Spitze genau das passiert ist, lässt sich aus den Balken allein nicht bestimmen.

## Was die Anzeige misst

| Spalte | Bedeutung |
| --- | --- |
| CPU und Kern | Die erste Zahl ist die logische CPU. Gleiche Kernnummern gehören zusammen. SMT kennzeichnet weitere Hardware-Threads desselben Kerns. |
| Interrupts / s | Änderung des Interrupt-Zählers der CPU. Auch Timer und Aufwecksignale zwischen Kernen können dazu beitragen. |
| DPCs / s | Windows-Zähler für aufgeschobene Kernelarbeit (*Deferred Procedure Calls*). Ein hoher Wert sagt für sich genommen wenig über die Dauer eines Aufrufs aus. |
| Threadwechsel / s | Wie häufig Windows auf dieser CPU den laufenden Thread wechselt. |
| IRQ-Ziel (gesetzt) | Beim Start gelesene, explizite Affinitätsmasken aktiver PCI-Geräte für Grafik, USB, Ethernet und HD-Audio. Bei USB bezeichnet die Zahl den PCI-Bus des Hostcontrollers. |

Jede Messspalte hat eine eigene Skala. Die hervorgehobene Zahl markiert das jeweilige Maximum. Vergleiche innerhalb einer Spalte die Balken und zwischen Spalten die Zahlen.

Das tatsächliche Messfenster steht oben links. Bei 80 Ereignissen in 100 ms zeigt die App 800 Ereignisse pro Sekunde an. Verzögert Windows das nächste Update, verwendet die App die wirklich verstrichene Zeit. Kurze Fenster machen einzelne Spitzen sichtbarer und die Werte unruhiger.

## Grenzen der Messung

- Ein leeres IRQ-Feld bedeutet, dass der Monitor für die CPU keine passende explizite Gerätemaske gelesen hat. Windows kann ihr weiterhin Interrupts zuweisen.
- Die angezeigte Maske beschreibt die Konfiguration. Aktive Interrupt-Vektoren und die Quelle eines einzelnen Ereignisses lassen sich daraus nicht ableiten. Nach einer Änderung musst du die App für eine neue Abfrage öffnen.
- Der Monitor zeigt Häufigkeiten. Für Laufzeiten und die Zuordnung zu Treibern helfen ETW-Aufzeichnungen mit der [DPC/ISR-Ansicht im Windows Performance Analyzer](https://learn.microsoft.com/en-us/windows-hardware/test/wpt/cpu-analysis).
- Die Oberfläche erzeugt selbst etwas CPU-Last. Vergleiche Messungen möglichst bei gleichem Intervall und gleicher Fensteranordnung.

## Selbst kompilieren

Installiere das [.NET 10 SDK für Windows x64](https://dotnet.microsoft.com/en-us/download/dotnet/10.0). Öffne PowerShell im Projektverzeichnis.

```powershell
dotnet build .\src\Monitor.csproj -c Release
dotnet .\src\bin\Release\net10.0-windows\Interrupt-Monitor.dll --test
dotnet run --project .\src\Monitor.csproj -c Release
```

Der Selbsttest prüft die Timerintervalle, Pause und Fortsetzen, den Zählerüberlauf, die IRQ-Masken und den Fensteraufbau. Der Exitcode 0 bedeutet Erfolg.

Mit diesem Befehl erzeugst du die einzelne EXE für Windows x64. Die Desktop Runtime bleibt Voraussetzung.

```powershell
dotnet publish .\src\Monitor.csproj -c Release -r win-x64 -p:SelfContained=false -p:PublishSingleFile=true -o .\out\portable
```

## Technischer Hintergrund

[In Counters.cs](src/Counters.cs) liest die App zwei Zählersätze mit [NtQuerySystemInformation](https://learn.microsoft.com/en-us/windows/win32/api/winternl/nf-winternl-ntquerysysteminformation). Sie berechnet pro CPU die Differenz zweier Messungen und teilt sie durch die verstrichene Zeit. Die verwendeten nativen Datenstrukturen können sich in zukünftigen Windows-Versionen ändern. Bei unerwarteten Puffergrößen hält die Messung an.

[DeviceLabels.cs](src/DeviceLabels.cs) wertet [DevicePolicy und AssignmentSetOverride](https://learn.microsoft.com/en-us/windows-hardware/drivers/kernel/interrupt-affinity-and-priority) für gestartete PCI-Geräte aus. Die Anzeige liest ausschließlich ausdrücklich gesetzte Prozessormasken mit `DevicePolicy = 4`.

Die Idee zum direkten Vergleich der Zähler entstand beim Arbeiten mit der Live-Anzeige von [ZeroHook](https://github.com/GS-ZeroHook/ZeroHook). Der Interrupt-Monitor läuft eigenständig.
