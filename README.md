# Vault3Converter

## Deutsch

Tool zum Konvertieren von Vault3 `.vl3` Dateien in eine Markdown-Ordnerstruktur fuer Joplin.

### Funktionen

- Unterstuetzt Vault `DocumentVersion` `1.3`, `1.2`, `1.1`
- Verschluesselte und unverschluesselte Dateien
- Optionales Erzwingen von "unverschluesselt" (bei inkonsistenten Metadaten)
- Joplin-freundlicher Export: Blattknoten als `.md` im Elternordner
- Numerische `000_` Praefixe standardmaessig aus
- Bilder aus `PhotoPath` nach `_resources` kopieren und verlinken
- Optionales YAML-Frontmatter (`created`/`updated` + `vault3_*` Metadaten)
- Windows-GUI mit Dateiauswahl, Optionen, Status und Live-Log

`1.0` ist absichtlich nicht implementiert.

### Voraussetzungen

- Windows
- .NET SDK (getestet mit `10.0.101`)

### GUI starten

Variante 1:

```cmd
start-vault3-gui.cmd
```

Variante 2:

```powershell
dotnet run -- --gui
```

### CLI Nutzung

```powershell
dotnet run -- "C:\Pfad\deineDatei.vl3" "C:\Export\JoplinMarkdown" "DEIN_PASSWORT"
```

Bei unverschluesselten Dateien Passwort weglassen:

```powershell
dotnet run -- "C:\Pfad\deineDatei.vl3" "C:\Export\JoplinMarkdown"
```

### CLI Optionen

```text
--force-unencrypted  Datei als unverschluesselt behandeln
--clear-output       Zielordner-Inhalt vor Export loeschen
--include-root       Root-Knoten ebenfalls exportieren
--prefix-siblings    Dateinamen mit 000_ Praefix versehen
--leaf-folders       Blattknoten als Ordner + Datei exportieren (Legacy)
--no-metadata        YAML-Frontmatter nicht schreiben
--no-images          Bilder nicht kopieren/verlinken
--gui                GUI starten
```

### Joplin Import

1. `Datei -> Importieren -> MD - Markdown + Front Matter (Verzeichnis)`
2. Export-Ordner auswaehlen
3. In Joplin nach `Erstelldatum` oder `Aenderungsdatum` sortieren (neueste oben)

### Hinweise zur Reihenfolge

- Joplin sortiert nicht nach `vault3_sort_order`, sondern nach `created`/`updated`/`title`.
- Das Tool mappt die Geschwister-Reihenfolge (SortOrder asc, dann ID asc) auf Datumswerte.
- Der erste Eintrag (`index 0`) wird als neuester Eintrag geschrieben.
- Datumswerte bleiben bewusst in der Vergangenheit (Basisjahr 2001).

---

## English

Tool to convert Vault3 `.vl3` files into a Markdown folder structure for Joplin.

### Features

- Supports Vault `DocumentVersion` `1.3`, `1.2`, `1.1`
- Handles encrypted and unencrypted files
- Optional "force unencrypted" mode (for inconsistent metadata)
- Joplin-friendly export: leaf nodes become `.md` files in the parent folder
- Numeric `000_` prefixes are off by default
- Copies and links images from `PhotoPath` into `_resources`
- Optional YAML front matter (`created`/`updated` + `vault3_*` metadata)
- Windows GUI with file pickers, options, status, and live log

`1.0` is intentionally not implemented.

### Requirements

- Windows
- .NET SDK (tested with `10.0.101`)

### Start GUI

Option 1:

```cmd
start-vault3-gui.cmd
```

Option 2:

```powershell
dotnet run -- --gui
```

### CLI Usage

```powershell
dotnet run -- "C:\Path\yourFile.vl3" "C:\Export\JoplinMarkdown" "YOUR_PASSWORD"
```

For unencrypted files, omit the password:

```powershell
dotnet run -- "C:\Path\yourFile.vl3" "C:\Export\JoplinMarkdown"
```

### CLI Options

```text
--force-unencrypted  Treat file as unencrypted
--clear-output       Clear output folder before export
--include-root       Export root node as well
--prefix-siblings    Add 000_ sibling prefix to names
--leaf-folders       Export leaf nodes as folder + file (legacy)
--no-metadata        Disable YAML front matter
--no-images          Disable image copy/linking
--gui                Start GUI
```

### Joplin Import

1. `File -> Import -> MD - Markdown + Front Matter (directory)`
2. Select the export folder
3. Sort by `Created date` or `Updated date` (newest first)

### Ordering Notes

- Joplin does not sort by `vault3_sort_order`; it sorts by `created`/`updated`/`title`.
- The tool maps sibling order (SortOrder asc, then ID asc) to timestamps.
- The first entry (`index 0`) is written as the newest entry.
- Generated timestamps intentionally stay in the past (base year 2001).
