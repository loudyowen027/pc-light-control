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
- Effects under "Runs without the app" keep going on the motherboard after you close the app. RAM, other OpenRGB devices and devices added by hand need the app running.
- Turning the lights back on restores each part's last effect.

## Build

Run `build.cmd`. It uses the C# compiler that ships with Windows, so there is nothing to install. `build.cmd test` also runs the tests, which use a fake motherboard and a fake OpenRGB server.

## Set up parts

A motherboard header cannot tell what is plugged into it, so it starts as **Unassigned**. Open **Set up parts**, press **Flash**, see what lights up in white, and pick that part. Devices sharing one header cannot be controlled separately.

## RAM and other brands

Install OpenRGB and keep it running with its SDK server on. The app connects to it on this PC only (`127.0.0.1:6742`).

RAM control goes through the memory bus and needs the PawnIO driver. There are reports of DDR5 modules having their SPD data damaged by RGB software, so check that OpenRGB supports your RAM first.

## Add a device by hand

Open **Set up parts > Add device**.

**Run a command** starts a program when the color changes, at most twice a second. `{r}`, `{g}`, `{b}` and `{hex}` in the arguments are replaced with the color. Example for a light with an HTTP API:

    Program:   curl.exe
    Arguments: -s "http://192.168.1.50/color?hex={hex}"

**Send a USB packet** writes raw HID reports. Enter one packet per line in hex, starting with the report ID. `RR GG BB` is the color and `LEDS` is replaced by the R, G, B values of every light:

    00 10 01 RR GG BB

Only send packets you know are right for the device. A wrong packet can change its settings.

## Files

Settings are stored in `%LOCALAPPDATA%\PC Light Control`. The app sends nothing to the internet, apart from what your own commands do.
