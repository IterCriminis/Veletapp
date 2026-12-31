# Veletapp

[Español](README.md)

One program for your keyboard, mouse and headset instead of one per brand. It started with the Mountain Everest Max, whose maker stopped looking after its own software, and now also handles Logitech and Corsair devices.

![Veletapp's home page](docs/inicio.jpg)

## What it does

- **Lights that follow the screen** in any game, plus twelve other effects. It recognizes over a thousand games and suits the pace and darkness to each kind; optionally, the game's own keys stay lit.
- **Room lights** (Philips Hue, Yeelight, Govee) that know where they are around the monitor. LED strips are placed on a drawing of the screen and, where the model allows it, show a different color in each section.
- **Headphones corrected by model:** thousands of them, with the measurements of the [AutoEq](https://github.com/jaakkopasanen/AutoEq) project (MIT).
- **New firmware notices** for Logitech, from its own release notes; for Corsair it shows your version and opens its official tool. Veletapp never installs firmware itself.
- **Profiles for a game** (Counter-Strike 2, League of Legends, Dota 2, VALORANT, Fortnite and more) **or a kind of game** in one click, and others from a link.
- **Remapped keys:** programs, shortcuts, macros, text, OBS, Discord or Spotify, with one job for a tap and another for a long press.
- **Mouse sensitivity and polling rate**, with steps and a setting for each game. The polling rate can go up by itself while you play and down afterwards.
- **An equalizer that changes with the game**, on any headphones, through [Equalizer APO](https://sourceforge.net/projects/equalizerapo/).
- **Every battery in one place**, Bluetooth devices and controllers included, with tray icons.
- **Lights that follow the match** in Counter-Strike 2, Dota 2, League of Legends, Rocket League and War Thunder: health, ammo or mana, the bomb, the score and goals, or fuel and throttle. It only uses the data each game offers and never touches its memory.
- **Figures on F1 to F12** over any effect: temperature, mouse battery, volume and more.
- **A Stream Deck plugin**, which also shows the Spotify song.

No account, nothing about you is sent, no administrator rights. Once a day it reads the Logitech and Corsair pages and Veletapp's GitHub page in case there is something new, and it downloads the measurement of your headphones from AutoEq. Turn it off in Settings, "Check the internet".

The window is in Spanish and English and follows Windows' language. To add another one, translate [`Idiomas/en.txt`](Idiomas/en.txt): it is a text file, no programming needed.

## Install

1. Download `Veletapp.zip` from the latest release and unzip it into a folder of yours.
2. Close the maker's own program: two at once fight over the same device.
3. Open `Veletapp.exe`.

The program isn't signed, so Windows may warn you the first time. Every release is built in the open in the Actions tab and comes with its SHA-256.

It needs 64-bit Windows 10 or 11.

## Which devices it controls

| Device | Status |
| --- | --- |
| Mountain Everest Max (European shape, Spanish layout) | Tested daily |
| Logitech PRO X 2 (Superlight 2) with Lightspeed receiver | Tested daily |
| Corsair Virtuoso RGB Wireless | Tested daily |
| Bluetooth batteries and Xbox controller | Tested |
| Other Logitech HID++ 2.0 mice, keyboards and headsets | Written, untested |
| Over a hundred Corsair mouse, keyboard and headset IDs | Written, untested |
| Over a hundred Razer mice and keyboards | Written, untested |
| Screen keys of the Corsair Galleon 100 SD and the Vanguard screen | Written, untested |
| Over seventy ASUS ROG and TUF mice and keyboards | Written, untested |
| Battery of the wireless SteelSeries Arctis, Aerox and Prime | Written, untested |
| Fractal Scape headset: battery, lights and its own equalizer | Written, untested |
| PlayStation and Switch controllers | Written, untested |
| Philips Hue, Yeelight and Govee | Written, untested with real lamps |

The [full list](docs/DEVICES.md) says what can be done with each. If you own one of the untested ones, [tell us how it goes](../../issues/new/choose): the report it asks for is copied from Settings and holds no personal data.

## How it is made

It is written from scratch in C# with .NET 8 and WPF, with no external libraries. It is a single `.exe` that talks straight to the devices over USB, with no drivers of its own and no administrator rights.

- **Keyboard, mouse and headset:** HID messages, the same language each brand's own program uses. For Logitech that is HID++ 2.0; for Corsair, its Bragi protocol and the older one.
- **Lights that follow the screen:** the graphics card hands over a tiny copy of the picture (Desktop Duplication), it is averaged in linear light and each key gets the color of its area. The picture is never saved and never leaves the PC.
- **Sound by game:** Veletapp sees which program is in front and writes the configuration of Equalizer APO. Each headphone's correction comes from AutoEq.
- **Lamps:** orders over the home network, without going through the maker's cloud.
- **Keyboard displays:** pictures are converted and sent to the keyboard itself.

**Made with artificial intelligence.** The code was written by Claude, from Anthropic, out of the ideas, testing and corrections of [IterCriminis](https://github.com/IterCriminis) on real devices. It is said here so that everyone can judge: whatever is marked "untested" needs human eyes, and reviews are welcome.

| Folder | What is in it |
| --- | --- |
| `Devices` | Mice, keyboards, headsets, controllers, lamps and firmware |
| `Keyboard` | The Everest Max |
| `Lighting` | Effects and screen capture |
| `Sound` | Equalizer and correction |
| `Core` | Settings, actions and profiles |
| `UI` | The window |
| `StreamDeck` | The plugin |
| `tests` | Automatic tests, no devices needed |

## Limits

- While Veletapp runs a Corsair device's lights, a special key may not respond. That is why it comes switched off.
- The legends in the drawing come from your Windows, but the US shape of the Everest Max has not been tried on a real one.
- The display keys can't show live figures: each picture takes about 20 seconds to store and wears the keyboard's memory.
- Veletapp never updates the firmware of anything.

## Build

With the [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0) on Windows:

```
dotnet publish Veletapp.csproj -c Release -o app
dotnet run --project tests/tests.csproj
```

## License

[GPL 3.0](LICENSE). Protocol knowledge comes from [K2](https://github.com/FrankieDedo/k2), the Base Camp projects for Linux, [Solaar](https://github.com/pwr-Solaar/Solaar), [OpenLinkHub](https://github.com/jurkovic-nikola/OpenLinkHub), [OpenRazer](https://github.com/openrazer/openrazer), [G-Helper](https://github.com/seerge/g-helper), [ajuste](https://github.com/kddlb/ajuste), [Scape Local](https://github.com/S0LT4U/scape-local), [fractal-scape-protocol](https://github.com/rhys-saldanha/fractal-scape-protocol), [node-elgato-stream-deck](https://github.com/Julusian/node-elgato-stream-deck), [KeychronNapeBatteryWidget](https://github.com/gtun/KeychronNapeBatteryWidget), [rivalcfg](https://github.com/flozz/rivalcfg), [HeadsetControl](https://github.com/Sapd/HeadsetControl) and [OpenRGB](https://gitlab.com/CalcProgrammer1/OpenRGB). Independent project, not affiliated with any of the brands named. Use it at your own risk.
