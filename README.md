# DualSense PC

A Windows 10/11 tray program. It opens a DualSense through user-mode HID (USB or Bluetooth, `VID 0x054C`, `PID 0x0CE6`), without Steam, without installing a driver, and without emulating an Xbox controller. The release build is a single `.exe`.

## Goal

These are the behaviors to keep:

- The program can sit in the tray from startup, and it begins responding only after one press of PS. Pressing PS again only opens the settings window.
- The left stick moves the pointer. The right stick scrolls. The D-pad is reserved for shortcuts and does not move the pointer.
- The touchpad is used as a touchpad: one finger moves and taps, holding drags, two fingers scroll, spreading zooms in, pinching zooms out, and a two-finger tap closes the tab.
- A gray label appears at the lower-right of a link or button only while the pointer is on that control. With no target, nothing is shown, and there is no always-on hint.
- Buttons, keyboard shortcuts, light-bar color, volume, motors, and trigger strength can all be changed, and are stored in `%AppData%\DualSensePcController\settings.json`.
- Sound comes from the controller's own speaker, not the PC speakers. Preview prefers the first 10 seconds of the user's own copy of *Extreme Ways*; if that file is missing, it plays a test tone.
- The controller operates the whole computer, not only a browser. Browser actions stay the default shortcuts and are sent to whichever window is in front.

## Default actions

| Action | Default |
| --- | --- |
| Left stick | Move the pointer |
| Right stick | Scroll up and down |
| Touchpad, one finger | Move; tap for left click; hold to drag |
| Touchpad, two fingers | Scroll; spread / pinch to zoom; two-finger tap closes the tab |
| Options | Open and focus the default browser |
| □ / ○ / △ / × | Ctrl+T / Ctrl+W / F5 / left click |
| L1, ↑ / R1, ↓ | Previous tab / next tab |
| ←, L2 / →, R2 | Back / forward |
| PS | Start responding; once started, open the window |

Click a button name, then press the controller, to change that controller button. Click the shortcut on the right, then press the keyboard, to change the chord that is sent. Open Browser has no chord by default. Restore Defaults restores both the controller buttons and the shortcuts.

The light bar can use a preset, or any color from the red, green, and blue sliders or the color picker. Brightness, the player LEDs, and the mute LED remain on the light page.

## Limits

No gamepad emulation and no kernel driver. The input service runs as LocalSystem. Install and start ask for administrator confirmation once, and the service accepts only the DualSense PC on this computer. Typing on the lock screen, the sign-in screen, and UAC is done by that service on that desktop. It does not call Steam. It does not read the clipboard, web page content, or text already in the focused program. The English candidate word list stays on this machine. Other languages and speech are off by default. It does not go online and does not download a model. While a full-screen game is in front, the pointer, shortcuts, and keyboard injection stop; press PS to resume. A temporary binding applies only to the current screen. The on-screen keyboard opens after the pointer clicks a text field. No macOS or Linux, and no DualSense Edge. The gyroscope is unused in this version.

Known browsers: Chrome, Edge, Firefox, Brave, Opera, Vivaldi. Zoom and tab gestures go to the front window. The pointer and clicks work on any window.
