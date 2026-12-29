# Veletapp

[Español](README.md)

One program for your keyboard, mouse and headset instead of one per brand. It started with the Mountain Everest Max, whose maker stopped looking after its own software, and now also handles Logitech and Corsair devices.

![Veletapp's home page](docs/inicio.jpg)

## What it does

- **Lights that follow the screen** in any game, plus twelve other effects.
- **Room lights** (Philips Hue, Yeelight, Govee) that know where they are around the monitor. LED strips are placed on a drawing of the screen and, where the model allows it, show a different color in each section.
- **Headphones corrected by model:** thousands of them, with the measurements of the [AutoEq](https://github.com/jaakkopasanen/AutoEq) project (MIT).
- **New firmware notices** for Logitech, from its own release notes; for Corsair it shows your version and opens its official tool. Veletapp never installs firmware itself.
- **Profiles by kind of game** in one click, and others from a link.
- **Remapped keys:** programs, shortcuts, macros, text, OBS, Discord or Spotify, with one job for a tap and another for a long press.
- **Mouse sensitivity and polling rate**, with steps and a setting for each game.
- **An equalizer that changes with the game**, on any headphones, through [Equalizer APO](https://sourceforge.net/projects/equalizerapo/).
- **Every battery in one place**, Bluetooth devices and controllers included, with tray icons.
- **A Stream Deck plugin.**

No account, nothing about you is sent, no administrator rights. Once a day it reads the Logitech and Corsair pages in case there is new firmware, and it downloads the measurement of your headphones from AutoEq. Turn it off in Settings, "Check the internet".

The window is in Spanish and English and follows Windows' language. To add another one, translate [`Idiomas/en.txt`](Idiomas/en.txt): it is a text file, no programming needed.

## Install

1. Download `Veletapp.zip` from the latest release and unzip it into a folder of yours.
2. Close the maker's own program: two at once fight over the same device.
3. Open `Veletapp.exe`.

The program isn't signed, so Windows may warn you the first time. Every release is built in the open in the Actions tab and comes with its SHA-256.

It needs 64-bit Windows 10 or 11.

## What has been tested

In daily use: Mountain Everest Max (Spanish layout), Logitech PRO X 2 and Corsair Virtuoso RGB Wireless. Other Logitech HID++ 2.0 devices, other Corsair mice, keyboards and headsets, and PlayStation and Switch controllers are written from public documentation but untested. If you own one, [tell us how it goes](../../issues/new/choose).

## License

[GPL 3.0](LICENSE). Protocol knowledge comes from [K2](https://github.com/FrankieDedo/k2), the Base Camp projects for Linux, [Solaar](https://github.com/pwr-Solaar/Solaar), [OpenLinkHub](https://github.com/jurkovic-nikola/OpenLinkHub), [HeadsetControl](https://github.com/Sapd/HeadsetControl) and [OpenRGB](https://gitlab.com/CalcProgrammer1/OpenRGB). Independent project, not affiliated with any of the brands named. Use it at your own risk.
