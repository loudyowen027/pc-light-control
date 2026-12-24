# PC Light Control

A small Windows app that controls the RGB lights in a PC, part by part: case fans, CPU fan, RAM, motherboard, GPU and more.

![Home screen](docs/screenshot.png)

## What it controls

| Device | How |
| --- | --- |
| ASRock Polychrome USB motherboards (`26CE:01A2`) and what is plugged into their RGB headers | Directly |
| RAM, graphics cards, keyboards, mice and other brands | Through [OpenRGB](https://openrgb.org/), if OpenRGB supports the device |
| Anything else | Added by hand: run a command, or send a USB packet |

Developed on an ASRock B760M Pro RS with Team Group DDR5 RAM. Other devices should work through OpenRGB but have not been tried.

## Features

- Home screen with a live preview of every part. Click a part to change only that part.
- Solid colors, animations, and effects that follow the colors on your screen.
- Turning the lights back on restores each part's last effect.
- Devices that are not detected can be added by hand.

## Getting started

1. Download or clone this repository and run `build.cmd`. It uses the C# compiler that ships with Windows, so there is nothing to install.
2. Close other lighting apps such as SignalRGB or ASRock Polychrome. Two apps writing to the same lights will fight.
3. Start `PCLightControl.exe`. Your motherboard lights show up right away.
4. For RAM and other brands, see [RAM and other brands](#ram-and-other-brands).
5. Open **Set up parts** to name what is plugged into each header.

The app is not code-signed, so antivirus software may stop it the first time. The full source is here if you want to read it before you allow it.

`build.cmd test` also runs the tests, which use a fake motherboard and a fake OpenRGB server.

## Using it

Pick **All lights** or a part at the top, then click an effect on the left. It is applied right away.

| Group | What it does |
| --- | --- |
| Match screen: one color | Every light shows the same color: the main color of the whole screen |
| Match screen: left to right | Along each device, the lights take their colors from different parts of the screen, going from left to right and back |
| Animations | Moving effects such as Aurora, Fire and Comet. The app has to keep running |
| Runs without the app | Effects stored in the motherboard controller. They keep going after you close the app. RAM, other OpenRGB devices and devices added by hand still need the app |

Closing the window hides the app in the tray while it is needed. Right-click the tray icon to exit.

## Set up parts

A motherboard header cannot tell what is plugged into it, so it starts as **Unassigned**. Open **Set up parts**, press **Flash**, see what lights up in white, and pick that part. Devices sharing one header cannot be controlled separately.

![Set up parts](docs/setup-parts.png)

## RAM and other brands

Install OpenRGB and keep it running with its SDK server on. The app connects to it on this PC only (`127.0.0.1:6742`).

RAM control goes through the memory bus and needs the PawnIO driver. There are reports of DDR5 modules having their SPD data damaged by RGB software, so check that OpenRGB supports your RAM first.

## Add a device by hand

Open **Set up parts > Add device**.

**Run a command** starts a program when the color changes, at most twice a second. `{r}`, `{g}`, `{b}` and `{hex}` in the arguments are replaced with the color. Example for a light with an HTTP API:

    Program:   curl.exe
    Arguments: -s "http://192.168.1.50/color?hex={hex}"

![Add device](docs/add-device.png)

**Send a USB packet** writes raw HID reports. Enter one packet per line in hex, starting with the report ID. `RR GG BB` is the color and `LEDS` is replaced by the R, G, B values of every light:

    00 10 01 RR GG BB

Only send packets you know are right for the device. A wrong packet can change its settings.

## Privacy and security

- Settings are plain text files in `%LOCALAPPDATA%\PC Light Control`.
- The app itself never connects to the internet. It only talks to OpenRGB on the same PC. Commands you add yourself can do anything you could do.
- For Match screen, the app shrinks the screen to 96x54 pixels in memory to pick colors. The picture is never saved or sent.
- It runs without administrator rights and opens no ports.
- Only copy `custom-devices.txt` from people you trust, because it can contain commands to run.

The screenshots use simulated devices.
