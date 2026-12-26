[Українська](README.md) · **English**

# MiniCast · Turn an SD Pro Wi-Fi clock into a display for Windows and Android

Keep an eye on game FPS and temperatures without switching windows. When you leave the game, your regular system dashboard returns. Turn off your laptop and, after about 15 seconds, the clock shows the time, weather or sunset again. All it takes is the clock’s 240 × 240 screen and your home Wi-Fi.

[View the clock on AliExpress](https://s.click.aliexpress.com/e/_bMX1YUC4) · Check the [hardware revision](#firmware) before flashing. Identical cases can contain different boards.

![Five PC layouts with the same sample readings](docs/en/PC-Designs.png)

[Release 0.10.0](https://github.com/mrtazyk94/MiniCast-SDPro/releases/tag/v0.10.0) · [Downloads](#download) · [First connection](#wifi) · [Windows](#pc) · [Android](#android) · [Edit PC layouts on Android](#layouts) · [Install firmware](#firmware) · [Troubleshooting](#help) · [Build from source](#build)

<a id="download"></a>
## Downloads

| Platform | File | Getting started |
|---|---|---|
| Windows 10 or 11 | [MiniCast Live 0.10.0](https://github.com/mrtazyk94/MiniCast-SDPro/releases/download/v0.10.0/MiniCastLive.exe) | Save the EXE in its own folder and run it. The app is portable and has no Windows code signature. |
| Android 10 or later | [MiniCast Mirror 0.8.0](https://github.com/mrtazyk94/MiniCast-SDPro/releases/download/v0.10.0/MiniCast-Mirror-0.8.apk) | Open the APK on your phone. You can update an earlier installation in place if both APKs have the same signing key. |
| Compatible SD Pro only | [MiniCast 0.3.2 for ESP8266](https://github.com/mrtazyk94/MiniCast-SDPro/releases/download/v0.10.0/SDPro_MiniCast_0.3.2.bin) | Check the board and read the [flashing precautions](#firmware) first. |

[SHA-256 checksums](https://github.com/mrtazyk94/MiniCast-SDPro/releases/download/v0.10.0/SHA256SUMS.txt) · [Complete project and guide](https://github.com/mrtazyk94/MiniCast-SDPro/releases/download/v0.10.0/MiniCast-0.10.zip)

**If the download does not start**, open the [release page](https://github.com/mrtazyk94/MiniCast-SDPro/releases/tag/v0.10.0) in a browser and expand **Assets**. You can also [download the main branch as a ZIP](https://github.com/mrtazyk94/MiniCast-SDPro/archive/refs/heads/main.zip), extract it and open the `downloads` folder.

**Already running MiniCast 0.3.2?** Download just the app you need. Both apps let you choose a clock face, change Wi-Fi, check the weather and switch sources. You can control the clock and edit PC layouts from Android without sharing your phone screen.

**Switch to English.** Both apps start in Ukrainian and remember your choice independently. In Windows, open **УКР ▾** in Live or **УКР / English ▾** in the clock panel and choose **English**. On Android, tap **English** at the top of the main screen. You can switch back to **Українська** at any time. The language setting affects the app and leaves the clock firmware unchanged.

**Still seeing the factory Smart weather clock QR code?** Start with [compatibility and installation](#firmware). The `MiniCast-XXXXXX` network appears after installing MiniCast.

## Why we built MiniCast

The stock firmware accepted a picture of a performance graph. Seconds ticked by and the lines stayed put. We had uploaded a single JPEG to the photo album. Once the other themes were disabled, the clock kept showing that one image.

For live readings, the PC or phone prepares a square image and the clock draws it immediately. Frames never go into the album. When the stream ends, the clock draws the time and weather itself.

A single RGB565 frame takes **115,200 bytes**. The receiver sends four rows at a time over SPI, so the display buffer needs only 1,920 bytes. This works well for metrics, clock faces and previews. Windows does not recognize the clock as an extended desktop. You cannot drag a window onto it, and the game stays on your main screen.

<a id="wifi"></a>
## Connect for the first time or switch networks

![MiniCast hotspot, router connection and local IP address](docs/images/setup.png)

*These screens were rendered from the firmware using sample data. Use the network name, password and address on your own clock.*

1. **Power on the clock.** If it knows the network, use the app’s search and select the clock. If the previous router is out of range, wait about 25 seconds. The display will show `MiniCast-XXXXXX` and an eight-digit password.
2. **Connect your phone or laptop to the clock.** Open system Wi-Fi settings from the setup wizard. Choose the exact network shown on the clock and enter the eight digits. Stay connected even if the system warns that there is no internet access.
3. **Return to the app and verify the clock.** The clock’s address on its own hotspot is `192.168.4.1`. Check the device name. Ask the clock to scan for networks and select your **2.4 GHz** home Wi-Fi, or enter the name manually. WPA2-Personal is a good choice for the first test.
4. **Enter the router’s Wi-Fi password.** This is separate from the eight digits on the clock. Confirm and wait. The MiniCast hotspot may disappear immediately after the clock joins the router. Avoid sending the command again while it connects.
5. **Reconnect the phone or PC to your home Wi-Fi.** Search again and choose the clock, or enter the IP address it displayed after connecting. If you missed the address, use discovery or check the router’s connected devices.

A laptop on **5 GHz** can talk to the clock on **2.4 GHz**. We tested this with one router. Both devices need to be able to reach each other. Guest Wi-Fi and client isolation can block local traffic.

> **Privacy.** Anyone on the network can access the 0.3.2 panel without a PIN. Commands and frames travel over unencrypted local HTTP. Enter the router password only after verifying the clock’s hotspot. Keep the clock’s ports off the public internet. Sharing your entire screen can expose notifications and private windows.

## Clock faces, daylight and weather without a computer

![Digital, Analog, Weather, Sun and Flip clock faces](docs/images/Faces.png)

Under **Clock face**, choose one of five styles and a palette. Adjust brightness, seconds and the rotation interval. To keep one face, choose **Selected face only** in Live or turn rotation **Off** in Mirror. **Save and show** pauses streaming and displays the face. To resume metrics, open **Sources** and choose a PC or automatic selection.

The clock syncs time over NTP and uses the Kyiv time zone. Changing the city changes the forecast. Enable weather, then select a city or enter coordinates. While showing a clock face, the clock sends those coordinates to [Open-Meteo](https://open-meteo.com/) about every 20 minutes to update the forecast. Weather data © Open-Meteo, [CC BY 4.0](https://creativecommons.org/licenses/by/4.0/).

<details>
<summary>See all 20 combinations of clock faces and palettes</summary>

![Mint, Ocean, Amber and Light palettes](docs/images/Palettes.png)

</details>

<a id="pc"></a>
## Windows · System metrics and gaming

Launch **MiniCast Live**. The setup wizard opens on first launch. Click **Clock panel** to return to it later. If you move Live to another computer, reconnect to the clock. Pairing files belong to the Windows account that created them.

![MiniCast Live main window with PC readings and source controls](docs/en/windows-main.png)

For a new clock, open **Connection** and click **Windows Wi-Fi**. Once you join the MiniCast hotspot, click **Check direct connection**. The wizard walks you through choosing a router and reconnecting. If the clock is already on your home network, use **Find** at the bottom of the page or enter the IP address.

![First connection wizard in MiniCast Live](docs/en/windows-wifi.png)

Choose a clock face and palette, then preview the result before saving.

![Clock face selection and preview in Windows](docs/en/windows-dial.png)

In **Weather & time**, sync the clock with your PC, change the city or send a forecast from the computer.

![City, coordinates and time settings](docs/en/windows-city.png)

**Sources** lists active devices. If several PCs share the same Wi-Fi, give each one a recognizable name in Live.

![Available computers and phones in the source picker](docs/en/windows-sources.png)

### Customize a PC layout

Click **Layout editor**. Pick a style and assign metrics to six slots. Drag them in the preview or use the arrows to rearrange them. You can change each slot’s color, the background and the palette. Click **Apply** to save the layout on this PC.

![Windows layout editor with metric choices, positions and colors](docs/en/windows-editor.png)

| Reading | Data source |
|---|---|
| CPU temperature | Run [Core Temp](https://www.alcpu.com/CoreTemp/). Live reads the available sensor data in the background. |
| GPU temperature | Live queries [Windows display driver data](https://learn.microsoft.com/en-us/windows-hardware/drivers/ddi/d3dkmthk/ns-d3dkmthk-_d3dkmt_adapter_perfdata). When several adapters report temperatures, an active discrete GPU takes priority. |
| SSD temperature | Live polls a supported drive about every 15 seconds. |
| FPS | Run RivaTuner Statistics Server (RTSS) and keep a supported game in the foreground. FPS measures the game’s frame rate. The dashboard itself refreshes about once a second. |

Even an integrated Radeon can report its own temperature. During testing the GPU sensor returned a different reading from Core Temp. All five default layouts show temperature next to GPU load. Giving GPU temperature a separate slot removes the duplicate label. Live never substitutes a CPU reading for a missing GPU temperature.

### Automatically switch to Game

In **PC metrics**, choose a regular layout such as **Tiles**. Set **Switch to Game with FPS** to **On** and click **Save on clock**. Launch a game and keep it in the foreground. When RTSS reports FPS, the frame rate and a small clock with seconds appear at the top. Return to the desktop to restore the regular layout.

![Choose the layout and automatic Game mode in the clock panel](docs/en/windows-game.png)

*The screenshot uses Game as the main layout to show FPS, time and all three temperatures together.*

- **Off** keeps the chosen layout. To show Game all the time, make it the main layout.
- **Use each PC’s settings** (**As on PC** on Android) lets the local app control that setting. Layout selection and automatic switching can be delegated independently.
- If the current layout already shows FPS, Live keeps it on screen. In Game, the clock occupies the first slot. Hiding that slot also hides the time.

### Show a monitor, window, region or photo

Click **Screen & photo**, select the source and preview the framing. **Fit entire image** preserves the edges of a portrait photo. **Fill square** crops around the center.

![Native photo picker and framing controls in Live](docs/en/cast.png)

For a moving image, choose **Display**, **Area** or **Window**. Set **Target FPS** to **1, 2, 3, 6** or **MAX · 10**. These limits apply to the screen preview. Actual delivery depends on Wi-Fi and the receiver. The game FPS reading comes from RTSS and stays independent of this limit. Click **Start sharing** to begin. Stop sharing in Live to return to system metrics.

![Windows screen sharing with the highest frame rate selected](docs/en/windows-speed.png)

**Measured on an SD Pro running 0.3.2.** The display acknowledged 27 synthetic frames in about 12 seconds. A moving counter sent from a PC averaged 1.93 FPS with Live’s standard checks. A separate test with fewer control requests averaged 2.56 FPS. Both measurements came from the same PC and Wi-Fi network. Expect a low-rate preview at those speeds. Check the app’s measured rate on your own network.

<a id="android"></a>
## Android · Set up the clock from your phone

Open **MiniCast Mirror** and tap **Set up clock and Wi-Fi**. If the clock is offline, follow the connection wizard. Tap **Open phone Wi-Fi settings**, select the hotspot shown on the display and return to Mirror. If the app does not recognize it automatically, tap **Connected to MiniCast · Check**. Tap **Find 2.4 GHz networks**, choose your router and enter its password. Check the MiniCast hotspot name and tap **Connect clock to router**. Rejoin your usual Wi-Fi on the phone and reopen Mirror.

| Tab | What you can do |
|---|---|
| Wi-Fi | Find the clock, enter an IP address or switch the clock to setup mode for a different router. |
| Clock face | Adjust the face, time, brightness, city, weather and rotation. A separate button applies brightness temporarily. |
| Sources | Choose a PC or Android device, use automatic selection, or pause. In manual mode, the clock waits for the chosen device if it disconnects. |
| PC & game | Choose a layout and automatic game mode for all connected PCs, or [edit one PC’s layouts](#layouts) on the phone. |
| Photo | Choose an image from the gallery, preview the crop and show it on the clock. |

<a id="layouts"></a>
### Edit PC layouts on Android

**Without a PC**, tap **Edit PC layouts on phone** on Mirror’s main screen. The preview uses sample readings. Choose one of the five layouts, tap a metric to change it and drag it onto another slot to swap positions. Set colors per slot, choose a palette or background, and adjust automatic game mode. **Save on phone** saves all five layouts together. Use **Export JSON** or **Import JSON** to move a set between devices. Live’s **Android** window also supports JSON files.

**To edit a connected PC**, use MiniCast Live 0.10.0, Mirror 0.8.0 and a clock running MiniCast 0.3.2 on the same trusted local network. The layout session uses unencrypted TCP and UDP on port **44391**. The digits help you check the connection. They do not encrypt the data. Keep that port off the public internet.

1. **On Windows**, start sending PC metrics to this clock. Close the local layout editor and click **Android** in Live.
2. **On your phone**, go through **Set up clock and Wi-Fi** and connect to the same clock. Open **PC & game → Edit PC layouts on phone → Connect PC**. Choose the PC you recognize from the list of visible sources.
3. **In Live**, click **Search**. If discovery fails, type the **phone’s IP address** from Mirror’s connection dialog into Live. Click **Connect**, compare all six digits on both screens, and approve on the PC only if they match. Keep the Windows dialog open while editing.
4. If the sets differ, choose **Load from PC** to edit that PC’s layouts, or **Keep mine** to work with what is already in the phone editor. Loading from the PC leaves your saved phone copy intact.
5. Tap **Apply to PC** and review the confirmation. This replaces **all five layouts** on the selected PC. **PC only** leaves the clock’s source and overrides unchanged. **PC + display** also selects this PC on the clock and changes both layout and automatic game mode to **As on PC**. Those two settings apply to all PCs using this clock.
6. Close the Windows **Android** window or disconnect in Mirror when you finish. If the PC saved the layouts but the display did not change, check **Sources** and **PC & game** on the clock.

### Test screen mirroring

1. Tap **‹ Screen**. Under **Frame rate limit (FPS)**, choose **1, 2, 4, 8 or 12**. The default is **2 FPS**. For video, try **8** or **12**. The selected value is a ceiling. Mirror keeps the newest image while one upload is in progress, so slower connections skip intermediate frames.
2. Tap **Start mirroring** and allow Android to share a single app or the entire screen. If the PC remains active, tap **Show this phone**. Use **Color test · 4 s** to check whether frames reach the display.
3. For full-screen sharing, tap **Go to home screen** and open an ordinary photo in Gallery. Mirror hides its own settings window during capture. [Protected Android content](https://developer.android.com/security/fraud-prevention/activities#flag_secure) can also appear black.
4. To measure speed, play an unprotected video or scroll in the shared app. If notifications are enabled, Mirror reports the rate of fresh frames accepted by the clock over roughly two seconds. Repeated static images and diagnostic cards do not count. This measures delivery to the clock, independently of the video’s original frame rate.
5. Stop mirroring in Mirror or from the Android notification. Switching to another source on the clock leaves Android’s capture permission active.

<a id="firmware"></a>
## Install MiniCast on a factory SD Pro

> **Flashing can leave the clock unable to boot.** Skip this section if you already have MiniCast 0.3.2. MiniCast replaces the stock firmware. Recovery after a failed write or boot may require opening the device and using a USB-to-UART adapter. Before flashing, make a backup, obtain the exact factory recovery image and ensure stable power.

This project targets **SD Pro V1.0.6, ESP8266 / ESP-12, 4 MB flash, DIO 40 MHz, 4M3M memory layout, ST7789 240 × 240**. The display uses GPIO 14, 13, 15, 0, 2 and 5. Compare your board with the [SD Pro hardware reference](https://github.com/michaeldale/smartclock-oss/blob/main/docs/specifications/hardware.md). The case and QR code alone cannot identify the revision. MiniCast uses USB-C for power and Wi-Fi for data.

Our test unit initially displayed SD EN V1.1.8. After checking the model, we were able to install stock SD Pro 1.0.6 and connect it to a 2.4 GHz phone hotspot. That result applies to one unit. **If your board or firmware differs, verify compatibility before using this BIN.**

1. Download `SDPro_MiniCast_0.3.2.bin` and compare its SHA-256 hash with the [checksums file](https://github.com/mrtazyk94/MiniCast-SDPro/releases/download/v0.10.0/SHA256SUMS.txt). In PowerShell, run `Get-FileHash .\SDPro_MiniCast_0.3.2.bin -Algorithm SHA256`.
2. On a compatible factory version, open the clock’s IP address in a browser and locate **Firmware Update (OTA)**. Verify that it calls for **SD PRO** firmware. Stop if the model is missing, the page looks different or the update option is unavailable. Keep the `SDPro` filename prefix for the [factory updater](https://github.com/michaeldale/smartclock-oss#install).
3. Select only that BIN, confirm once and wait for the clock to restart. Keep power connected. Wi-Fi may drop during the restart. If the reply gets lost, check the display and available Wi-Fi networks before taking any further action.
4. When MiniCast appears, follow the [connection steps](#wifi). Live or Mirror handles everyday controls from then on.

**Restore factory firmware.** Connect directly to the clock’s Wi-Fi and use the recovery section at [192.168.4.1](http://192.168.4.1/). The receiver accepts only the original `SDPro_V1.0.6_20260525_174828.bin` image, 488,304 bytes, SHA-256 `058e2ebcb9a35bc6a8c4e18a5441a26a88fae74d0e7684053a3bdea496cf529b`. Obtain it from the seller. The public package excludes factory firmware, vendor archives and personal flash images. Restoring the program does not restore the entire flash memory.

<a id="help"></a>
## Troubleshooting

| Symptom | What to check |
|---|---|
| The MiniCast hotspot returns after setup | Check the router’s network name, password, 2.4 GHz band and WPA2-Personal mode. Try a phone hotspot, using another device for setup. |
| Discovery finds no clock | Move from guest Wi-Fi to the main network. Check whether the router allows devices to reach each other. Try the clock’s IP manually. Clock discovery uses UDP 4217. Commands and frames use TCP 80. |
| The PC is missing in the layout editor | Start Live and send metrics to that same clock. Open the editor from **PC & game** in the clock panel. For phone discovery, check UDP 44391 or enter the phone IP in Live. The session requires TCP 44391. |
| Metrics disappear after saving a clock face | Open **Sources** and select the PC or automatic selection. Make sure Live is running. |
| FPS is blank | Keep the game in the foreground and check RTSS support for that game. Switching to the desktop can clear the reading. |
| A video preview runs below the selected limit | Watch the delivery rate while the image is moving. Each frame is 115,200 bytes. Wi-Fi, the time to draw a frame and the receiver’s reply all affect throughput. A higher cap cannot guarantee a particular rate. |
| The color bars appear, then the display goes dark | Open a regular photo outside Mirror’s protected window. If the color bars are also missing, check the selected source. |
| Weather stops updating during a game | The receiver fetches forecasts while displaying a clock face. Switch to a face and check the time, or update the forecast manually from the phone or PC. |

<a id="build"></a>
## Source, builds and tests

- [Windows](Windows) contains Live and the editor. On Windows with .NET Framework 4.x, run `.\tools\windows.ps1 -Test` from the project root. The output is `out\MiniCastLive.exe`. The optional `Start.cmd` launches the older browser-based Studio for compatibility. Live runs independently.
- [Android](Android) uses JDK 17, Android SDK Platform 35 and Build Tools 35.0.0. Set `JAVA_HOME` and `ANDROID_HOME`, run `python tools/android-tests.py`, then `python Android/build.py`. Without `MC_KEYSTORE` and `MC_PASSWORD`, the build creates a temporary test signing key. Keep your own key outside the repository. The private key for the distributed APK is not included.
- [Receiver](Receiver) contains the ESP8266 source, embedded web page and [component licenses](Receiver/licenses). Run `pio run -d Receiver`, then `python Receiver/tests/verify.py --image Receiver/.pio/build/sdpro/firmware.bin`. To check a factory image independently, add `--stock path_to_file`. For panel tests, run `node Receiver/tests/clock.cjs`, `node Receiver/tests/hub.cjs` and `node Receiver/tests/web.cjs`. You can build and run `logic.cpp` and `sources.cpp` on a PC with a C++17 compiler.

### What has been tested

On a physical SD Pro running a personalized build of MiniCast 0.3.2, we verified router connections, weather, NTP, layout switching and frame reception. The native Windows 0.9 panel read data from the physical receiver. We used synthetic images to test window and monitor sharing. An earlier version of Live was tested with World of Tanks for automatic Game mode and FPS readings. Screenshots and network names in this guide use sample data.

The public receiver build generates its Wi-Fi hotspot credentials on the device. It was built and checked in software. This exact public BIN has not been flashed to the physical clock. Android checks include compilation and local tests for language choice, frame conversion, pacing and protocol behavior. Testing the new app on a physical Android phone, including sustained video throughput, remains a separate step.
