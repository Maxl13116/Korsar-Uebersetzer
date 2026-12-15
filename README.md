# Korsar · Regattaberichte

Windows-Programm für die [Regattaberichte der polnischen Korsar-Flotte](https://korsar.pl/sprawozdania-z-regat/). Es übersetzt polnische Beiträge ins Deutsche und speichert für jeden Beitrag eine bearbeitbare ODT-Datei mit eingebetteten Fotos.

## Download und Installation

**[Aktuelles Windows-Setup herunterladen](https://github.com/Maxl13116/Korsar-Uebersetzer/releases/latest/download/Korsar-Regattaberichte-Setup.exe)** und die Datei **Korsar-Regattaberichte-Setup.exe** ausführen. Das Setup installiert das Programm für dein Windows-Konto ohne Administratorrechte. Es erstellt einen Eintrag im Startmenü. Die Option für das Desktop-Symbol ist vorausgewählt. Das Fenster lässt sich am Rand vergrößern oder maximieren.

**Umstieg von der portablen Version** – Schließe das Programm und starte das Setup einmal. Deine ODTs bleiben an ihrem Speicherort. Starte die App danach über das neue Symbol. Die [portable EXE](https://github.com/Maxl13116/Korsar-Uebersetzer/releases/latest/download/Korsar-Regattaberichte.exe) und ihr Update-Knopf installieren keine Verknüpfungen.

Zum Entfernen unter **Einstellungen → Apps → Installierte Apps** nach **Korsar-Regattaberichte** suchen und **Deinstallieren** wählen. Eigene Berichte und die separat eingerichtete Codex CLI bleiben erhalten.

## Updates

Für Downloads und Updates brauchst du kein GitHub-Konto. Die Anmeldung mit dem eigenen ChatGPT-Konto ist nur für die Übersetzung über Codex nötig.

**Updates prüfen** oben rechts vergleicht deine Version mit der aktuellen öffentlichen Veröffentlichung. Bei einer neueren Version **Update installieren** wählen. Die App startet danach neu. Über **GitHub öffnen** erreichst du alternativ die [Downloadseite](https://github.com/Maxl13116/Korsar-Uebersetzer/releases/latest).

Vor einem Austausch prüft die App die SHA-256-Prüfsumme und Versionsnummer. Die bisherige EXE bleibt als Sicherung mit Endung .bak im Programmordner. Während ein Bericht erstellt wird, ist der Updatebutton gesperrt.

## Einmal verbinden

1. **Korsar-Regattaberichte.exe** starten. Windows x64, .NET Framework 4.8 und Internetzugang sind erforderlich.
2. **ChatGPT verbinden** anklicken. Die EXE sucht eine bereits vorhandene Codex CLI. Falls sie fehlt, bietet das Programm die Installation des offiziellen Pakets `@openai/codex` über Node.js und npm unter `%LOCALAPPDATA%\Korsar-Regattaberichte\CLI` an. Die Installation beginnt erst nach deiner Bestätigung.
3. Bei Bedarf im Browser mit dem eigenen ChatGPT-Konto anmelden. Das Fenster der ChatGPT-Desktop-App kann geschlossen bleiben. Bei erfolgreicher Verbindung erscheint im Programm »Mit ChatGPT angemeldet«.

Falls Node.js oder npm fehlen, kannst du die [offizielle Codex CLI](https://developers.openai.com/codex/cli/) direkt über die Windows-Anleitung installieren. Anschließend die EXE erneut öffnen. Wenn der Browser zur Anmeldung nicht startet, in PowerShell `codex login` ausführen, sofern die CLI systemweit im Suchpfad verfügbar ist. Für eine lokal durch die EXE installierte Version funktioniert in PowerShell auch `& "$env:LOCALAPPDATA\Korsar-Regattaberichte\CLI\node_modules\.bin\codex.cmd" login`.

## Berichte erstellen

1. Jahr und Speicherort wählen. Standardmäßig wird unter »Dokumente → Korsar-Berichte ChatGPT« ein Jahresordner mit dem Unterordner **Fertige Berichte** angelegt. Dort landen die neuen Fassungen. Vorhandene Übersetzungen aus **Redigiert** werden anhand der Artikelkennung übernommen, neu angeordnet und unter dem deutschen Titel gespeichert. Die bisherigen ODTs bleiben erhalten.
2. **Jahr übersetzen und speichern** anklicken. Nach dem Lauf führt **Berichte öffnen** zu den ODTs und zum Protokoll.
3. Namen, Segelnummern, Ergebnisse, Datumsangaben und Fachbegriffe redaktionell prüfen. Das Original ist in jedem Dokument verlinkt.

## Fotos unter dem Bericht

Zuerst steht der vollständige Bericht einschließlich Autor und Ergebnissen, sofern vorhanden. Der Quellenlink schließt den Text ab. Darunter folgen die Fotos in ihrer ursprünglichen Reihenfolge mit den erkannten Bildunterschriften.

Für ältere, unveränderte Exporte die Schaltfläche **Vorhandene ODTs chronologisch nummerieren und Bilder ans Ende verschieben** verwenden. Wähle die ODTs einer Saison gemeinsam aus. Die Nummerierung beginnt bei der ältesten Regatta der Auswahl mit 01. Im Unterordner **Bilder am Ende** entstehen Kopien. Die Originaldateien und bestehende Kopien bleiben erhalten. Dieser Vorgang läuft lokal ohne ChatGPT und ohne erneuten Download.

## Übersetzung und Konto

Texte und Überschriften werden online über [Codex mit deinem ChatGPT-Konto](https://help.openai.com/en/articles/11369540-using-codex-with-your-chatgpt-plan) übersetzt. Ein separater API-Schlüssel ist nicht vorgesehen. Die Nutzung zählt zum Codex-Kontingent deines Kontos. Bei Erreichen des Limits später erneut starten. Die EXE liest keine Anmeldedateien oder Browser-Cookies. Codex verwaltet die Anmeldung selbst. Lediglich der Anmeldestatus wird abgefragt.

Jeder Textabschnitt durchläuft zwei Schritte. Zuerst übersetzt Codex mit dem Fachwortschatz der Korsar-Segler. Anschließend redigiert Codex die deutsche Fassung im Zusammenhang und gleicht sie mit dem polnischen Original ab. Die Redaktion orientiert sich am Ton deutscher Korsar-Berichte. Sie soll Selbstironie und persönliche Erlebnisse bewahren, im richtigen Zusammenhang vertraute Segelbegriffe verwenden und Ergebnisse knapp wiedergeben. Bei auffälligen Bootsbezeichnungen oder Wochentagen in Schrägstrichen lässt das Programm die Passage einmal nachbearbeiten. Bleibt die Formulierung auffällig, erscheint ein Hinweis im Protokoll. Das beansprucht zusätzliches Codex-Kontingent. Das Programm prüft nach beiden Durchgängen die Anzahl und Reihenfolge der Absätze und weist leere Antworten zurück. Die Übersetzung wird mit `codex exec` in einem temporären Verzeichnis gestartet. Fotos lädt die EXE direkt von korsar.pl und bettet sie selbst ein. Texte, die nur als Bild vorliegen, bleiben im Original. Externe Galerien und verlinkte PDFs werden nicht importiert.

## Auswahl und Dateien

Die Übersicht und die paginierte Kategorie »Sprawozdanie« werden zusammengeführt. Auch Auslandsregatten im polnischen Archiv zählen. Vorrang hat das Jahr im Titel. Bei fehlender Jahreszahl dienen ein Datum am Textanfang, das Veröffentlichungsjahr und weitere Jahresangaben als Anhaltspunkte. Unklare Artikel stehen im Protokoll. Die Zuordnung ohne Titeljahr ist eine Schätzung.

Die Dateien werden pro Jahr ab dem ersten Regattatag nummeriert, zum Beispiel **01_Frühjahrsregatta.odt**, **02_Maipokal.odt**. Die älteste Regatta kommt zuerst. Ausschlaggebend ist das Datum im Titel, danach ein Datum am Anfang des Berichts. Bei gleichem Datum entscheidet der Artikellink. Fehlt der Regattatag, verwendet das Programm das Veröffentlichungsdatum und vermerkt das im Protokoll. Ohne beide Daten kommt der Bericht ans Ende.

Ein erneuter Jahreslauf erkennt bestehende Exporte in **Fertige Berichte** am enthaltenen Quellenlink und passt bei Bedarf die Dateinummer an. Der Inhalt bleibt unverändert. Die Nummer einer fehlgeschlagenen Übersetzung bleibt bis zum nächsten Lauf frei. Für eine neue Übersetzung einen anderen Zielordner wählen oder die alte Datei umbenennen. Bei fehlenden Bildern bleibt eine eigene Fassung mit der Endung **.unvollständig.odt** erhalten. Ein neuer Lauf probiert diese Beiträge erneut. Bei einem Abbruch bleiben abgeschlossene Dokumente erhalten.

## Entwicklung

Nach dem Build erstellt Inno Setup 6 die Installationsdatei in `dist`. Der [Windows-Workflow](https://github.com/Maxl13116/Korsar-Uebersetzer/actions/workflows/windows.yml) setzt dafür die aktuelle Buildnummer ein und prüft Erstinstallation, erneute Installation, Verknüpfungen und Deinstallation. Er prüft auch den öffentlichen Setup-Download und den Update-Download ohne GitHub-Anmeldung.

Unter Windows x64 im Projektordner mit PowerShell `./build.ps1` ausführen. Die Datei entsteht in `dist`. Der Build verwendet den mit .NET Framework gelieferten C#-Compiler und benötigt keine NuGet-Pakete. Die Tests simulieren die externen Dienste und prüfen unter anderem Bilder und XML im ODT, die Jahresauswahl und wiederholte Läufe.

Hinzufügen von `-Live` prüft zusätzlich den Zugriff auf das Archiv 2026 und ein Foto. GitHub Actions stellt die EXE nach den lokalen Tests bereit. Die Online-Stichprobe ruft ausschließlich korsar.pl auf. Der Test der Codex-Anbindung verwendet einen simulierten Prozess. Persönliche Anmeldedaten werden für den Build nicht benötigt und gehören nicht in das Repository. Für eine echte Übersetzungsprobe die EXE mit dem eigenen Konto starten.
