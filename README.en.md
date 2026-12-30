# HA Taskbar

[Deutsch](README.md) | **English** | [Українська](README.uk.md)

Shows live Home Assistant values in the Windows 11 taskbar and controls lights, heating, blinds, music and more. A single EXE, nothing to install. Interface in English, German and Ukrainian. ("Taskleiste" is German for taskbar.)

<a href="https://buymeacoffee.com/x1marc"><img src="https://cdn.buymeacoffee.com/buttons/v2/default-yellow.png" alt="Buy Me A Coffee" height="36"></a>

![Display in the taskbar](bilder/en/bar.png)

| Panel | Camera and alarm |
|---|---|
| ![Panel with groups, charts, heating, light color, blinds, radio and lock](bilder/en/panel.png) | ![Camera image](bilder/en/camera.png)<br><br>![Alarm for a high CO₂ value](bilder/en/alarm.png) |

![Quick search for "kitchen"](bilder/en/search.png)

![Large history chart](bilder/en/chart.png)

![Settings](bilder/en/settings.png)

All values and the camera image in these pictures are made up.

## Download

You need Windows 11 (64-bit) and a Home Assistant that the PC can reach.

1. Download `HATaskbar.exe` from the [latest release](../../releases/latest).
2. Put it in a folder of its own, for example inside your user folder. The app stores its settings next to the EXE, which it is not allowed to do under `C:\Program Files`.

The EXE is not signed, so Windows may warn you on first start ("Windows protected your PC"). If you would rather not trust the file, [build it yourself](#build-it-yourself). That needs no installation either.

Releases after 1.15.1 are built by GitHub from the published code, which it confirms with an [attestation](../../attestations). You can check a downloaded file with the [GitHub CLI](https://cli.github.com):

```powershell
gh attestation verify HATaskbar.exe --repo x1marc/ha-taskbar
```

## Set up

1. Start `HATaskbar.exe`. The settings open the first time.
2. Click **Sign in with the browser** and sign in on your Home Assistant page. Or paste a long-lived access token (HA profile → Security).
3. The app suggests suitable devices. Tick what you want and click **Add values**.
4. Right-click the display → **Start with Windows**.
5. For a laptop on the road, if your Home Assistant can be reached from outside: enter the second address under **Connection → When away**, for example the one from Nabu Casa, and click **Apply**.

The app starts in German if Windows is in German, in Ukrainian if Windows is in Ukrainian, otherwise in English. You can change it under **Behavior → Language**.

### Moving from HA Taskleiste

Up to version 1.15.1 the app was called HA Taskleiste. To keep your settings:

1. Quit the old app (right-click the display → **Quit**).
2. Put `HATaskbar.exe` into the same folder and start it. It takes over sign-in, values and autostart.
3. Delete `HATaskleiste.exe`.

## Use

| Action | Effect |
|---|---|
| Left-click | Panel with all values and controls. Can be set per value: switch the device directly |
| Hold for at least 3 seconds, then drag | Move the display in the taskbar |
| Right-click | Settings, quick search, messages, do not disturb, left/right side, autostart, quit |
| Ctrl+Alt+H | Opens and closes the panel (can be changed under **Hotkeys**) |
| Ctrl+Alt+S | Quick search (can be changed under **Hotkeys**) |
| Start the EXE again | Opens the settings |

What you can control in the panel. Only buttons the device supports are shown:

| Device | Controls |
|---|---|
| Lights | Switch, brightness, color, saturation and white tone |
| Switches, helpers | Switch |
| Fans | Switch, speed, preset |
| Scenes, scripts, buttons | Button |
| Heating | − and + for the target temperature, mode (for example heat, auto, off) |
| Blinds, garage doors, awnings | Open, stop, close, position slider |
| Music and TV | On/off, pause, next track, volume, current title |
| Locks | Lock with one click. Unlocking asks first and needs a second click. The app has no field for a code. If your lock needs one, store it in Home Assistant as the default code. |
| Vacuums | Start, pause, return to dock |
| Select lists | Drop-down list |
| Number fields | Slider, or an input box for large ranges (press Enter to apply) |
| Cameras | Hover for the image, click to keep it open |

- **Suggestions**: The button under **Values** lists suitable devices to tick, sorted by type, with up to five per type. Use the search next to it for all others.
- **Groups**: Headings in the panel that expand and collapse with a click. Choose the group of a value under **Values → More → Group**. Rename groups, sort them by the grip ≡ and remove them under **Panel → Groups**, where **Use areas** also takes over the areas from Home Assistant. If a collapsed group contains a warning, it is shown next to the heading.
- **Quick search**: Ctrl+Alt+S, type a name or area, press Enter. It finds every device in Home Assistant, including those not in your list. The right side shows what Enter will do. Anything that cannot be switched opens in the browser. If another program already uses these keys, pick others under **Hotkeys**.
- **Click in the taskbar switches** (off by default): under **Values → More** for lights, switches, fans, scenes, blinds, locks, music and vacuums. Values without this option still open the panel.
- **Confirmation**: In the taskbar and the quick search, unlocking, opening garage doors, gates and doors, and buttons for restart or update need a second confirmation. A double-click does not count.
- **Two addresses**: The app uses the first one at home and the second one elsewhere, and switches by itself, back home within about a minute. Before signing in it checks, without credentials, whether a Home Assistant responds there at all. That does not prove it is yours, only https does. So use https or a VPN when away.
- **Several Home Assistants**: To add a second system, for example in a holiday home, click **Add another Home Assistant** under **Connection**, enter a name and address and sign in there. Your PC must be able to reach it, for example through Nabu Casa or a VPN. The search under **Values** then finds the devices of both systems. Values of the second one get their own heading in the panel, and the quick search names the system. If one cannot be reached, the other keeps working. The PC reports itself as a device to the first one only.
- **Cameras**: Choose between live video and a fixed interval under **Panel → Refresh camera image**. Live video has no sound, takes a few seconds to start and runs about 3 to 4 seconds behind. You can move an open image and resize it by its edge. Under **Values → More → Pop up on** you can pick a trigger (doorbell, motion) that shows the image by itself.
- **Large chart**: Hover over a reading to see its history with times and the lowest and highest value. Move along the small chart to read value and time at any point. Size, delay, time range and colors are under **Panel**.
- **Warning and alarm**: Under **Values → More** every value has two optional levels. Example for CO₂: **Warn from** 1000, **Alarm from** 1500. An alarm has its own color and sound, also appears in full screen and stays until you click it. Notices appear at most every 10 minutes per value and level.
- **Read messages later**: The bell at the bottom of the panel shows how many messages, warnings and alarms you have not seen yet. A click opens the list of the last 50, including those that arrived during full screen. ✕ deletes a single message, **Clear all** at the top empties the list. The list is only kept in memory and is empty after the app restarts.
- **Do not disturb**: for 1 hour, 3 hours or until you end it, via the bell or by right-click (1 hour). Messages, warnings and camera images after a trigger then only go to the list, and afterwards a notice tells you how many there were. Alarms and messages with `importance: high` still appear. **Behavior → Do not disturb during meetings** (off at first) does this by itself while a program uses the microphone or camera. Restarting the app ends do not disturb.
- **Order**: values at the top of **Values** come first when space in the taskbar is tight. To reorder, hold the grip ≡ next to **More** and drag, or click it and use the arrow keys ↑ ↓. **More** opens one value at a time.
- **More options per value** under **Values → More**: icon, color, attribute instead of state, decimals, unit, show only on warning or alarm, hide in the panel, rotate several values in one place.
- **Backup**: Saves all settings in one file, without credentials, and restores them. While you are signed in, your addresses stay as they are. On another PC you sign in to each system again.
- **New versions**: The app asks GitHub shortly after startup and then once a day, and tells you once about each new version. **Install now** downloads it, compares the file with the checksum from GitHub, replaces the old one and restarts. Your settings are kept. Without your click the app never downloads or replaces anything. Versions up to 1.15.1 cannot do this yet, see [Moving from HA Taskleiste](#moving-from-ha-taskleiste). No data from your Home Assistant is sent. Switch it off under **Behavior → Report new versions**.
- If not everything fits into the free part of the taskbar, the values at the end of the list are dropped first.
- Faded values mean there is no connection and you see the last known state.
- The display hides in full screen (can be switched off).
- **Move the display**: Hold the display down with the left mouse button for at least 3 seconds until a frame appears, then drag and release. **Taskbar → Position** then says **Free**; you can switch back to **Left** or **Right** there at any time. Windows icons cannot be pushed aside: the display stays where the taskbar has room. If icons need its place, it moves aside and returns later.
- **Taskbar at the top, left or right** (Windows 11 26H2 and later): The display follows it to every edge. On the left and right the values are stacked, and usually only a few fit. There is more room if the taskbar icons are not centered in Windows, or with rotating values.
- **Several displays**: Under **Taskbar → Display** you choose the main display, another one or all of them. Windows has to show the taskbar there too: Windows Settings → Personalization → Taskbar → Taskbar behaviors. If the chosen display is not connected, the values appear on the main display. Notices, camera images shown by a trigger and the quick search always appear there.

## Report the PC to Home Assistant

Off by default, under **PC**. The PC then appears as a device with Active, Locked, Battery and Charging. You can add load, free disk space, network, microphone and camera in use, screen and full screen, volume, last restart, restart required, and the active program (name only, off by default). When the PC shuts down or goes to sleep, or when you quit the app, Active, microphone, camera, screen and full screen turn off, load and network go to 0, and active program, volume, Muted, Locked and Charging become unknown.

## Messages and commands from Home Assistant

Once the PC is reported, Home Assistant has the action `notify.mobile_app_<pcname>`, for a PC called "Laptop" that is `notify.mobile_app_laptop`. If the PC is off or asleep, the action fails and the message is lost. `continue_on_error: true` keeps your automation running.

```yaml
action: notify.mobile_app_laptop
continue_on_error: true
data:
  title: Front door
  message: The door has been open for 10 minutes
  data:
    tag: front_door
    url: /lovelace/0
    actions:
      - action: HALL_LIGHT_ON
        title: Light on
```

Clicking the button fires an event in Home Assistant, just like the phone app:

```yaml
triggers:
  - trigger: event
    event_type: mobile_app_notification_action
    event_data:
      action: HALL_LIGHT_ON
```

| Field under `data: data:` | Effect |
|---|---|
| `tag` | A new message with the same tag replaces the old one. `message: clear_notification` with the tag removes it. |
| `timeout` | Seconds on screen. Without it, the setting under **Behavior** applies (initially 15, with buttons 60). `0` stays until clicked. |
| `actions` | Up to three buttons with `action` and `title`. `action: URI` with `uri` opens a web page. |
| `url` | Page to open on click: a path in Home Assistant or an http(s) address |
| `importance: high` | Show in full screen and during do not disturb too. Other messages wait until full screen ends. |
| `sound: none` | No sound |

### Commands

With commands, Home Assistant controls the PC. They have to be switched on under **PC → Allow commands** (off by default). The command goes into the `message` field, further fields go under `data: data:`.

| `message` | Effect | Fields |
|---|---|---|
| `command_lock` | Lock the PC | |
| `command_sleep` | Sleep. If someone is using the PC, they have 10 seconds to cancel. | |
| `command_shutdown` | Shut down, after 30 seconds to cancel | |
| `command_restart` | Restart, after 30 seconds to cancel | |
| `command_screen_off` | Screen off until the next input | |
| `command_volume` | Set the volume | `level`: `0` to `100` |
| `command_mute` | Mute or unmute | `mute`: `true` (also if left out) or `false` |
| `command_media` | Press a media key | `media_command`: `play_pause`, `next`, `previous` or `stop` |
| `command_open_url` | Open a web page in the browser | `url`: an http(s) address or a path in Home Assistant |
| `command_launch_app` | Start a program | `app`: name from the list under **PC** |

Without further fields:

```yaml
action: notify.mobile_app_laptop
data:
  message: command_shutdown
```

With fields:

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

- **Programs**: Home Assistant can only start what you added under **PC → Programs Home Assistant may start**. You can change the name there, upper and lower case do not matter. To start a program with parameters, add a shortcut that contains them. The list applies to this PC only and is not part of the backup.
- **Shut down and restart**: Programs are not forced to close. One with unsaved work can hold up the shutdown. If another shutdown, restart or sleep command arrives while the countdown is running, the latest one applies.
- The app cannot **turn the PC on**, because it only runs while the PC is on. Home Assistant has the [Wake on LAN](https://www.home-assistant.io/integrations/wake_on_lan/) integration for that.
- If a command fails, a notice on the PC tells you why.

## How it works

- Windows 11 does not allow taskbar extensions. The display is a transparent window of its own, placed over a free part of the taskbar.
- Values arrive over WebSocket, and only for the entities you selected.
- `config.json` sits next to the EXE. The sign-in inside is encrypted with your Windows account (DPAPI) and useless on other PCs. To revoke it: HA profile → Security.
- The code and its comments are in German. The English texts are in `src/English.cs`, the Ukrainian ones in `src/Ukrainian.cs`, and `py test\uebersetzung.py` lists missing ones.

## Build it yourself

The script uses the C# compiler included in Windows. Quit the app first if it is running.

```powershell
powershell -ExecutionPolicy Bypass -File .\build.ps1
```

To test without a real Home Assistant, run `py test\mock_ha.py`, then enter the address `http://127.0.0.1:8199` and the token `test-token` in the settings.

---

A private project, not affiliated with Home Assistant or the Open Home Foundation. Bugs and wishes are welcome under [Issues](../../issues), in English or German.

License: [MIT](LICENSE)
