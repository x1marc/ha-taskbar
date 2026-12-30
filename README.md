# HA Taskbar

**Deutsch** | [English](README.en.md) | [Українська](README.uk.md)

Zeigt Werte aus Home Assistant live in der Windows-11-Taskleiste und steuert Lichter, Heizung, Rollläden, Musik und mehr. Eine einzelne EXE, nichts zu installieren. Oberfläche auf Deutsch, Englisch und Ukrainisch.

<a href="https://buymeacoffee.com/x1marc"><img src="https://cdn.buymeacoffee.com/buttons/v2/default-yellow.png" alt="Buy Me A Coffee" height="36"></a>

![Anzeige in der Taskleiste](bilder/leiste.png)

| Aufklappfenster | Kamera und Alarm |
|---|---|
| ![Aufklappfenster mit Gruppen, Kurven, Heizung, Lichtfarbe, Rollladen, Radio und Schloss](bilder/aufklappfenster.png) | ![Kamerabild](bilder/kamera.png)<br><br>![Alarm bei hohem CO₂-Wert](bilder/alarm.png) |

![Schnellsuche nach „küche“](bilder/suche.png)

![Große Verlaufskurve](bilder/kurve.png)

![Einstellungen](bilder/einstellungen.png)

Alle Werte und das Kamerabild auf diesen Bildern sind erfunden.

## Herunterladen

Du brauchst Windows 11 (64 Bit) und ein Home Assistant, das der PC erreicht.

1. `HATaskbar.exe` von der [neuesten Version](../../releases/latest) laden.
2. Die Datei in einen eigenen Ordner legen, zum Beispiel in deinem Benutzerordner. Die App speichert ihre Einstellungen daneben, unter `C:\Programme` darf sie das nicht.

Die EXE ist nicht signiert. Windows kann deshalb beim ersten Start warnen („Der Computer wurde durch Windows geschützt“). Wer der Datei nicht vertrauen möchte, [baut sie selbst](#selbst-bauen); dafür ist nichts zu installieren.

Versionen nach 1.15.1 baut GitHub selbst aus dem veröffentlichten Code und bestätigt das mit einem [Herkunftsnachweis](../../attestations). Prüfen lässt sich eine geladene Datei mit der [GitHub CLI](https://cli.github.com):

```powershell
gh attestation verify HATaskbar.exe --repo x1marc/ha-taskbar
```

## Einrichten

1. `HATaskbar.exe` starten. Beim ersten Mal öffnen sich die Einstellungen.
2. **Im Browser anmelden** klicken und dich auf der Home-Assistant-Seite anmelden. Alternativ ein langlebiges Zugriffstoken einfügen (HA-Profil → Sicherheit).
3. Die App schlägt passende Geräte vor. Haken setzen und auf **Werte hinzufügen** klicken.
4. Rechtsklick auf die Anzeige → **Mit Windows starten**.
5. Für den Laptop unterwegs, falls dein Home Assistant von außen erreichbar ist: unter **Verbindung → Unterwegs** die zweite Adresse eintragen, zum Beispiel die von Nabu Casa, und **Übernehmen** klicken.

### Umstieg von HA Taskleiste

Bis Version 1.15.1 hieß die App HA Taskleiste. So behältst du deine Einstellungen:

1. Die alte App beenden (Rechtsklick auf die Anzeige → **Beenden**).
2. `HATaskbar.exe` in denselben Ordner legen und starten. Anmeldung, Werte und Autostart übernimmt sie.
3. `HATaskleiste.exe` löschen.

## Bedienen

| Aktion | Wirkung |
|---|---|
| Linksklick | Aufklappfenster mit allen Werten und Schaltern. Je Wert einstellbar: Gerät direkt schalten |
| Rechtsklick | Einstellungen, Schnellsuche, Nachrichten, nicht stören, linke/rechte Seite, Autostart, Beenden |
| Mindestens 3 Sekunden gedrückt halten, dann ziehen | Anzeige in der Taskleiste verschieben |
| Strg+Alt+H | Aufklappfenster auf und zu (änderbar unter **Tasten**) |
| Strg+Alt+S | Schnellsuche (änderbar unter **Tasten**) |
| EXE nochmals starten | Öffnet die Einstellungen |

- Lichter, Steckdosen, Helfer-Schalter und Ventilatoren bekommen im Aufklappfenster einen Schalter, Szenen, Skripte und Taster einen Knopf. Dimmbare Lichter haben zusätzlich einen Regler, farbige auch einen Farbpunkt (Klick öffnet Schnellfarben, Farbe, Sättigung und Weißton), Heizungen − und + für die Solltemperatur. Unter dem Namen einer Heizung oder eines Ventilators steht die Betriebsart oder das Programm, ein Klick darauf öffnet die Auswahl (zum Beispiel Heizen, Automatik, Aus). Ventilatoren mit Stufen haben einen Regler. Messwerte zeigen eine Verlaufskurve.
- **Weitere Geräte** im Aufklappfenster. Es erscheinen nur Knöpfe, die das Gerät auch kann:

  | Gerät | Bedienung |
  |---|---|
  | Rollläden, Tore, Markisen | Öffnen, anhalten, schließen, Regler für die Position |
  | Musik und Fernseher | Ein/Aus, Pause, nächster Titel, Lautstärke, laufender Titel |
  | Schlösser | Abschließen mit einem Klick. Aufschließen fragt nach und braucht einen zweiten Klick. Ein Code lässt sich in der App nicht eingeben. Braucht dein Schloss einen, hinterlege ihn in Home Assistant als Standardcode. |
  | Saugroboter | Starten, Pause, zur Ladestation |
  | Auswahllisten | Liste zum Auswählen |
  | Zahlenfelder | Regler, bei großen Bereichen ein Eingabefeld (mit Enter übernehmen) |
- **Vorschläge**: Der Knopf unter **Werte** zeigt passende Geräte zum Anhaken, nach Art sortiert und höchstens fünf je Art. Alle anderen findest du über die Suche daneben.
- **Gruppen**: Überschriften im Aufklappfenster, die sich mit einem Klick auf- und zuklappen. Die Gruppe eines Werts wählst du unter **Werte → Mehr → Gruppe**. Umbenennen, am Griff ≡ ordnen und auflösen geht unter **Aufklappfenster → Gruppen**, dort übernimmt **Räume übernehmen** auch die Räume aus Home Assistant. Steckt in einer zugeklappten Gruppe eine Warnung, steht sie neben der Überschrift.
- **Schnellsuche**: Strg+Alt+S, Namen oder Raum tippen, Enter. Sie findet alle Geräte aus Home Assistant, auch solche, die nicht in deiner Liste stehen. Rechts steht, was Enter tut. Was sich nicht schalten lässt, öffnet sich im Browser. Benutzt schon ein anderes Programm diese Tasten, wähle unter **Tasten** andere.
- **Klick in der Leiste schaltet** (anfangs aus): unter **Werte → Mehr** für Lichter, Schalter, Ventilatoren, Szenen, Rollläden, Schlösser, Musik und Saugroboter. Werte ohne diese Option öffnen weiter das Aufklappfenster.
- **Rückfrage**: Schlösser öffnen, Garagentore, Tore und Türen öffnen sowie Knöpfe für Neustart und Update brauchen in Leiste und Schnellsuche eine zweite Bestätigung. Ein Doppelklick zählt nicht.
- **Zwei Adressen**: Die App nimmt zu Hause die erste und sonst die zweite und wechselt selbst, zurück nach Hause binnen etwa einer Minute. Vor dem Anmelden prüft sie ohne Zugangsdaten, ob dort überhaupt ein Home Assistant antwortet. Das ist kein Echtheitsnachweis, den gibt nur https. Nutze für unterwegs deshalb https oder ein VPN.
- **Mehrere Home Assistant**: Für ein zweites System, zum Beispiel in der Ferienwohnung, klickst du unter **Verbindung** auf **Weiteres Home Assistant hinzufügen**, gibst Name und Adresse ein und meldest dich dort an. Es muss von deinem PC aus erreichbar sein, zum Beispiel über Nabu Casa oder ein VPN. Danach findet die Suche unter **Werte** die Geräte beider Systeme. Werte des zweiten bekommen im Aufklappfenster eine eigene Überschrift, die Schnellsuche nennt das System dazu. Ist eins nicht erreichbar, läuft das andere weiter. Als Gerät meldet sich der PC nur beim ersten.
- **Kameras**: Im Aufklappfenster mit der Maus über die Zeile fahren zeigt das Bild, ein Klick hält es offen, bis du es mit ✕ schließt. Unter **Aufklappfenster → Kamerabild erneuern** wählst du zwischen Live und einem festen Abstand. Live zeigt echtes Video ohne Ton. Der Start dauert je nach Kamera einige Sekunden, bis dahin stehen einzelne Bilder da; das Video liegt rund 3 bis 4 Sekunden zurück. Kameras ohne Video zeigen Einzelbilder, so schnell sie kommen. Ein offenes Bild lässt sich verschieben und am Rand größer oder kleiner ziehen; Größe und Platz werden gemerkt. Regler, Vorschau und Zurücksetzen stehen unter **Aufklappfenster**. Unter **Werte → Mehr → Einblenden bei** lässt sich ein Auslöser wählen (Klingel, Bewegung), der das Bild von selbst zeigt. Solange die Maus darauf steht, bleibt es stehen.
- **Große Kurve**: Im Aufklappfenster mit der Maus über einen Messwert fahren zeigt den Verlauf groß, mit Uhrzeiten sowie tiefstem und höchstem Wert. Steht die Maus auf der kleinen Kurve, zeigt die große Wert und Uhrzeit genau dieser Stelle. Größe oder Aus unter **Aufklappfenster → Große Kurve**, die Wartezeit unter **Große Kurve öffnen nach**, der Zeitraum unter **Verlaufskurven**. Werte mit ausgeschalteter Kurve haben auch keine große.
- **Kurvenfarbe**: für alle unter **Aufklappfenster → Farbe der Kurven**, einzeln unter **Werte → Mehr → Kurvenfarbe**.
- **Warnung und Alarm**: Unter **Werte → Mehr** hat jeder Wert zwei Stufen, beide freiwillig. Beispiel CO₂: **Warnen ab** 1000, **Alarm ab** 1500. Ein Alarm hat eine eigene Farbe, einen Ton, erscheint auch bei Vollbild und bleibt bis zum Anklicken stehen. Farbe, Ton und Dauer stehen unter **Verhalten**. Besteht ein Alarm schon beim Start der App, wird er gemeldet, eine Warnung nicht.
- **Nachrichten nachlesen**: Die Glocke unten im Aufklappfenster zeigt, wie viele Nachrichten, Warnungen und Alarme du noch nicht gesehen hast. Ein Klick öffnet die Liste der letzten 50. Dort steht auch, was während Vollbild kam. ✕ löscht eine einzelne Nachricht, **Alle löschen** oben leert die Liste. Die Liste bleibt nur im Arbeitsspeicher und ist nach einem Neustart der App leer.
- **Nicht stören**: für 1 Stunde, 3 Stunden oder bis du es beendest, über die Glocke oder per Rechtsklick (1 Stunde). Nachrichten, Warnungen und Kamerabilder nach einem Auslöser stehen dann nur in der Liste, danach nennt ein Hinweis ihre Anzahl. Alarme und Nachrichten mit `importance: high` erscheinen trotzdem. **Verhalten → Nicht stören bei Besprechungen** (anfangs aus) macht das von selbst, solange ein Programm Mikrofon oder Kamera benutzt. Ein Neustart der App beendet „Nicht stören“.
- **Warnfarbe**: für alle unter **Verhalten → Warnfarbe**, einzeln unter **Werte → Mehr → Warnfarbe**. Sie gilt in der Leiste, im Aufklappfenster und für Hinweise.
- **Sicherung**: speichert alle Einstellungen in einer Datei, ohne Zugangsdaten, und stellt sie wieder her. Anmeldungen, PC-Meldung und, solange du angemeldet bist, die Adressen bleiben dabei unverändert. Auf einem anderen PC meldest du dich bei jedem System neu an. Der Stand vor dem Wiederherstellen liegt in `vor-wiederherstellung.json` neben der EXE.
- **Wechselnde Werte**: Werte mit dieser Option (unter **Mehr**) teilen sich einen Platz in der Leiste. Mit der Maus darauf bleibt der Wechsel stehen.
- **PC** (anfangs aus): meldet diesen PC als Gerät an Home Assistant. Immer dabei sind Aktiv, Gesperrt, Akku und Lädt. Dazu wählbar: Auslastung, freier Speicherplatz, Netzwerk, Mikrofon und Kamera in Benutzung, Bildschirm und Vollbild, Lautstärke, letzter Neustart und „Neustart nötig“, aktives Programm (nur der Name, anfangs aus). Messwerte kommen im eingestellten Abstand, alles andere binnen Sekunden. Beim Herunterfahren, im Energiesparmodus und beim Beenden der App gehen Aktiv, Mikrofon, Kamera, Bildschirm und Vollbild auf Aus, Auslastung und Netzwerk auf 0, und aktives Programm, Lautstärke, Stumm, Gesperrt und Lädt werden unbekannt. Abgewählte Sensoren werden in Home Assistant deaktiviert. Löschst du das Gerät dort, schaltet sich die Meldung ab.
- Passt nicht alles in die freie Stelle der Taskleiste, fallen Werte von hinten weg. Die Reihenfolge in den Einstellungen ist also die Wichtigkeit. Zum Umsortieren unter **Werte** den Griff ≡ rechts neben **Mehr** gedrückt halten und ziehen, oder ihn anklicken und die Pfeiltasten ↑ ↓ nehmen. **Mehr** öffnet immer nur einen Wert.
- Jeder Wert hat unter **Werte → Mehr** eigene Optionen: Symbol, Farbe, Attribut statt Zustand, Nachkommastellen, Einheit, Warnung und Alarm (ab, bis oder bei Text), Hinweise dazu, nur bei Warnung oder Alarm in der Leiste, im Aufklappfenster weglassen.
- **Taskleiste**: Position, Schriftgröße, Abstand, Namen, Trennlinien, Hintergrund. **Verhalten**: Autostart, Klick-Aktion, Startseite in Home Assistant, Vollbild.
- Hinweise erscheinen beim Wechsel in Warnung oder Alarm, je Stufe höchstens alle 10 Minuten pro Wert. Sie hängen nicht von den Windows-Benachrichtigungen ab. Wie lange sie stehen bleiben, steht unter **Verhalten** in **Benachrichtigungen anzeigen für** und **Alarm anzeigen für**.
- **Sprache**: Deutsch, Englisch oder Ukrainisch unter **Verhalten → Sprache**. Beim ersten Start gilt die Sprache von Windows. Die Namen deiner Werte bleiben, wie sie sind.
- **Neue Versionen**: Die App fragt kurz nach dem Start und dann einmal am Tag bei GitHub nach und zeigt jede neue Version einmal an. **Jetzt installieren** lädt sie, vergleicht die Datei mit der Prüfsumme von GitHub, ersetzt die alte und startet neu. Deine Einstellungen bleiben. Ohne deinen Klick lädt oder ersetzt die App nichts. Versionen bis 1.15.1 können das noch nicht, siehe [Umstieg von HA Taskleiste](#umstieg-von-ha-taskleiste). Daten aus deinem Home Assistant gehen dabei nicht mit. Abschaltbar unter **Verhalten → Neue Versionen melden**.
- Blasse Werte heißen: keine Verbindung, letzter bekannter Stand.
- Bei Vollbild (Spiel, Video) blendet sich die Anzeige aus (abschaltbar).
- **Anzeige verschieben**: Die Anzeige mit der linken Maustaste mindestens 3 Sekunden gedrückt halten, bis ein Rahmen erscheint, dann ziehen und loslassen. Unter **Taskleiste → Position** steht danach **Frei**, **Links** und **Rechts** kannst du dort jederzeit wieder wählen. Windows-Symbole lassen sich nicht wegschieben: Die Anzeige bleibt, wo in der Taskleiste Platz ist. Brauchen Symbole ihre Stelle, weicht sie aus und kehrt später zurück.
- **Taskleiste oben, links oder rechts** (ab Windows 11 26H2): Die Anzeige folgt ihr an jeden Rand. Links und rechts stehen die Werte untereinander, dort passen meist nur wenige hinein. Mehr Platz gibt es, wenn die Taskleistensymbole in Windows nicht zentriert sind, oder mit wechselnden Werten.
- **Mehrere Bildschirme**: Unter **Taskleiste → Bildschirm** wählst du den Hauptbildschirm, einen anderen oder alle. Dafür muss Windows die Taskleiste auch dort zeigen: Windows-Einstellungen → Personalisierung → Taskleiste → Verhalten der Taskleiste. Ist der gewählte Bildschirm nicht angeschlossen, erscheint die Anzeige auf dem Hauptbildschirm. Hinweise, Kamerabilder nach einem Auslöser und die Schnellsuche erscheinen immer dort.

## Nachrichten und Befehle aus Home Assistant

Voraussetzung: Unter **PC** ist die Meldung an Home Assistant eingeschaltet. Dann gibt es dort die Aktion `notify.mobile_app_<pcname>`, bei einem PC namens „Laptop“ also `notify.mobile_app_laptop`. Ist der PC aus oder im Energiesparmodus, meldet die Aktion einen Fehler und die Nachricht geht verloren. In Automationen hilft dagegen `continue_on_error: true`.

```yaml
action: notify.mobile_app_laptop
continue_on_error: true
data:
  title: Waschküche
  message: Die Waschmaschine ist fertig
```

Mit Knöpfen:

```yaml
action: notify.mobile_app_laptop
data:
  title: Haustür
  message: Die Tür ist seit 10 Minuten offen
  data:
    tag: haustuer
    url: /lovelace/0
    actions:
      - action: FLURLICHT_AN
        title: Licht an
```

Ein Klick auf den Knopf löst in Home Assistant ein Ereignis aus, wie bei der Handy-App:

```yaml
triggers:
  - trigger: event
    event_type: mobile_app_notification_action
    event_data:
      action: FLURLICHT_AN
```

| Angabe unter `data: data:` | Wirkung |
|---|---|
| `tag` | Eine neue Nachricht mit gleichem Tag ersetzt die alte. `message: clear_notification` mit dem Tag entfernt sie. |
| `timeout` | Anzeigedauer in Sekunden. Ohne Angabe gilt die Einstellung unter **Verhalten** (anfangs 15, mit Knöpfen 60). `0` bleibt bis zum Anklicken. |
| `actions` | Bis zu drei Knöpfe mit `action` und `title`. `action: URI` mit `uri` öffnet eine Webseite. |
| `url` | Seite, die sich beim Anklicken öffnet: Pfad in Home Assistant oder Adresse mit http(s) |
| `importance: high` | Auch bei Vollbild und „Nicht stören“ zeigen. Andere Nachrichten warten, bis das Vollbild endet. |
| `sound: none` | Ohne Ton |

Die Anzeigedauer läuft nur, solange jemand am PC ist. Wer zurückkommt, sieht also noch, was inzwischen kam.

### Befehle

Mit Befehlen steuert Home Assistant den PC. Sie müssen unter **PC → Befehle erlauben** eingeschaltet sein (anfangs aus). Der Befehl steht im Feld `message`, weitere Angaben stehen unter `data: data:`.

| `message` | Wirkung | Angaben |
|---|---|---|
| `command_lock` | PC sperren | |
| `command_sleep` | Energiesparmodus. Sitzt jemand am PC, bleiben 10 Sekunden zum Abbrechen. | |
| `command_shutdown` | Herunterfahren, nach 30 Sekunden zum Abbrechen | |
| `command_restart` | Neu starten, nach 30 Sekunden zum Abbrechen | |
| `command_screen_off` | Bildschirm aus bis zur nächsten Eingabe | |
| `command_volume` | Lautstärke einstellen | `level`: `0` bis `100` |
| `command_mute` | Ton aus oder wieder an | `mute`: `true` (auch ohne Angabe) oder `false` |
| `command_media` | Medientaste drücken | `media_command`: `play_pause`, `next`, `previous` oder `stop` |
| `command_open_url` | Webseite im Browser öffnen | `url`: Adresse mit http(s) oder Pfad in Home Assistant |
| `command_launch_app` | Programm starten | `app`: Name aus der Liste unter **PC** |

Ohne weitere Angaben:

```yaml
action: notify.mobile_app_laptop
data:
  message: command_shutdown
```

Mit Angaben:

```yaml
action: notify.mobile_app_laptop
data:
  message: command_volume
  data:
    level: 30
```

```yaml
action: notify.mobile_app_laptop
data:
  message: command_media
  data:
    media_command: play_pause
```

```yaml
action: notify.mobile_app_laptop
data:
  message: command_open_url
  data:
    url: /lovelace/0
```

```yaml
action: notify.mobile_app_laptop
data:
  message: command_launch_app
  data:
    app: Spotify
```

- **Programme**: Home Assistant kann nur starten, was du unter **PC → Programme, die Home Assistant starten darf** hinzugefügt hast. Den Namen kannst du dort ändern, Groß- und Kleinschreibung ist egal. Soll ein Programm mit Parametern starten, füge eine Verknüpfung hinzu, in der sie stehen. Die Liste gilt nur für diesen PC und kommt nicht in die Sicherung.
- **Herunterfahren und neu starten**: Programme werden nicht gewaltsam beendet. Hat eines noch ungespeicherte Arbeit, kann es das Ausschalten aufhalten. Kommt während der Wartezeit ein weiterer Befehl zum Ausschalten oder Energiesparen, gilt der neueste.
- **Einschalten** kann die App den PC nicht, denn sie läuft nur, wenn er an ist. Dafür gibt es in Home Assistant die Integration [Wake on LAN](https://www.home-assistant.io/integrations/wake_on_lan/).
- Klappt ein Befehl nicht, steht der Grund in einem Hinweis auf dem PC.

## Technik

- Windows 11 erlaubt keine Erweiterungen in der Taskleiste. Die Anzeige ist ein eigenes, durchsichtiges Fenster, das sich über eine freie Stelle legt. Die Stelle wird alle 3 Sekunden neu gemessen.
- Die Werte kommen per WebSocket (`subscribe_entities`), abonniert werden nur die ausgewählten Entitäten.
- Live-Video kommt als HLS von Home Assistant (`camera/stream`) und wird vom Video-Player in Windows entschlüsselt. Die App bietet ihm die Teilstücke von je einer Sekunde als eigene Abschnitte an, sonst hielte er bis zu 18 Sekunden Abstand. Das Video läuft nur, solange ein Bild offen ist.
- Kurven kommen aus der Langzeitstatistik, ohne Statistik aus dem Verlauf. Die PC-Meldung nutzt die Schnittstelle der Handy-App (`mobile_app`). Nachrichten kommen über die bestehende WebSocket-Verbindung, nicht über einen Dienst im Internet.
- `config.json` liegt neben der EXE. Die Anmeldung darin ist mit deinem Windows-Konto verschlüsselt (DPAPI) und auf anderen PCs unbrauchbar. Widerrufen: HA-Profil → Sicherheit.

- Die deutschen Texte stehen im Code, die englischen in `src/English.cs`, die ukrainischen in `src/Ukrainian.cs`. Fehlt dort einer, erscheint er auf Deutsch. `py test\uebersetzung.py` nennt die fehlenden.

## Selbst bauen

Das Skript nutzt den C#-Compiler, der in Windows enthalten ist. Eine laufende App vorher beenden.

```powershell
powershell -ExecutionPolicy Bypass -File .\build.ps1
```

Testen ohne echtes Home Assistant: `py test\mock_ha.py`, dann in den Einstellungen die Adresse `http://127.0.0.1:8199` und das Token `test-token` verwenden.

---

Privates Projekt, nicht mit Home Assistant oder der Open Home Foundation verbunden. Fehler und Wünsche gern unter [Issues](../../issues).

Lizenz: [MIT](LICENSE)
