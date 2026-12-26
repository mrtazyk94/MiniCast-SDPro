[Українська](README.md) · **English**

# MiniCast · Turn an SD Pro Wi-Fi clock into a display for Windows and Android

Keep an eye on game FPS and temperatures without switching windows. When you leave the game, your regular system dashboard returns. Turn off your laptop and, after about 15 seconds, the clock shows the time, weather or sunset again. All it takes is the clock’s 240 × 240 screen and your home Wi-Fi.

[View the clock on AliExpress](https://s.click.aliexpress.com/e/_bMX1YUC4) · Check the [hardware revision](#firmware) before flashing. Identical cases can contain different boards.

![Five PC layouts with the same sample readings](docs/en/PC-Designs.png)

[Release 0.11.0](https://github.com/mrtazyk94/MiniCast-SDPro/releases/tag/v0.11.0) · [Downloads](#download) · [First connection](#wifi) · [Builder](#builder) · [Windows](#pc) · [Android](#android) · [Edit PC layouts on Android](#layouts) · [Install firmware](#firmware) · [Troubleshooting](#help) · [Build from source](#build)

<a id="download"></a>
## Downloads

| Platform | File | Getting started |
|---|---|---|
| Windows 10 or 11 | [MiniCast Live 0.11.0](https://github.com/mrtazyk94/MiniCast-SDPro/releases/download/v0.11.0/MiniCastLive.exe) | Save the EXE in its own folder and run it. The app is portable and has no Windows code signature. |
| Android 10 or later | [MiniCast Mirror 0.9.0](https://github.com/mrtazyk94/MiniCast-SDPro/releases/download/v0.11.0/MiniCast-Mirror-0.9.apk) | Open the APK on your phone. You can update an earlier installation in place if both APKs have the same signing key. |
| Compatible SD Pro only | [MiniCast 0.4.0 for ESP8266](https://github.com/mrtazyk94/MiniCast-SDPro/releases/download/v0.11.0/SDPro_MiniCast_0.4.0.bin) | Check the board and read the [flashing precautions](#firmware) first. |

[SHA-256 checksums](https://github.com/mrtazyk94/MiniCast-SDPro/releases/download/v0.11.0/SHA256SUMS.txt) · [Complete project and guide](https://github.com/mrtazyk94/MiniCast-SDPro/releases/download/v0.11.0/MiniCast-0.11.zip)

**If the download does not start**, open the [release page](https://github.com/mrtazyk94/MiniCast-SDPro/releases/tag/v0.11.0) in a browser and expand **Assets**. You can also [download the main branch as a ZIP](https://github.com/mrtazyk94/MiniCast-SDPro/archive/refs/heads/main.zip), extract it and open the `downloads` folder.

**Already running MiniCast 0.3.2?** Update Live to use [Builder](#builder) with live PC data. Install Mirror to edit from your phone. Saving a standalone face on the clock or editing it in a browser requires MiniCast 0.4.0. [Upgrading from 0.3.2](#ota-restore) involves two separate writes through factory SD Pro 1.0.6.

**Switch to English.** Both apps start in Ukrainian and remember your choice independently. In Windows, open **УКР ▾** in Live or **УКР / English ▾** in the clock panel and choose **English**. On Android, tap **English** at the top of the main screen. You can switch back to **Українська** at any time. The language setting affects the app and leaves the clock firmware unchanged.

**First installation on a factory clock** · [Check model and files](#firmware) → [browser](#ota-browser) or [Windows from Initial Setup](#ota-direct) → [verify startup](#ota-check). [Restore SD Pro](#ota-restore).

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

> **Privacy.** Anyone on the network can access the 0.4.0 panel without a PIN. Commands and frames travel over unencrypted local HTTP. Enter the router password only after verifying the clock’s hotspot. Keep the clock’s ports off the public internet. Sharing your entire screen can expose notifications and private windows.

## Clock faces, daylight and weather without a computer

![Digital, Analog, Weather, Sun and Flip clock faces](docs/images/Faces.png)

Under **Clock face**, choose one of five styles and a palette. Adjust brightness, seconds and the rotation interval. To keep one face, choose **Selected face only** in Live or turn rotation **Off** in Mirror. **Save and show** pauses streaming and displays the face. To resume metrics, open **Sources** and choose a PC or automatic selection.

The clock syncs time over NTP and uses the Kyiv time zone. Changing the city changes the forecast. Enable weather, then select a city or enter coordinates. While showing a clock face, the clock sends those coordinates to [Open-Meteo](https://open-meteo.com/) about every 20 minutes to update the forecast. Weather data © Open-Meteo, [CC BY 4.0](https://creativecommons.org/licenses/by/4.0/).

<details>
<summary>See all 20 combinations of clock faces and palettes</summary>

![Mint, Ocean, Amber and Light palettes](docs/images/Palettes.png)

</details>

<a id="builder"></a>
## Builder · Time, weather, FPS and temperatures on one screen

For a quick start, open **Builder** in MiniCast Live and choose **Preset → Mix**. You get time and date across the top, weather and FPS in the middle, and CPU and GPU temperatures and loads along the bottom. Try **Analog** on a bedside table or **Game** for a larger FPS display.

![Mix, Analog and Game, shown with sample readings](docs/en/mix.png)

**Where is the screen saved?** The PC and phone each store three pages. Live draws the selected page with readings from that PC while streaming. A clock running MiniCast 0.4.0 separately stores **one** standalone face. For example, use Mix on the PC and save Analog to the clock so you see time and weather after shutting down the PC.

### On Windows

![Live Builder with the time tile selected and its size, color and style controls](docs/en/builder.png)

1. Pick **Screen 1**, **2** or **3**. A preset replaces only the selected page. Click **Undo** or press Ctrl+Z to reverse a change. Use **Sample** to preview the layout without a game running. Switch to **Live** to check real readings.
2. Click a tile and choose its **Metric**, style and color. There are 28 choices, including time with or without seconds, an analog clock, weekday, outdoor temperature, humidity, wind, sunrise, sunset and [PC readings](#pc). **Palette** recolors the whole page.
3. Drag a tile to move it or swap it with another. Drag its lower right corner to resize. You can also adjust column, row, width and height with **− / +**. The 4 × 4 grid holds 1 to 16 rectangular tiles without overlaps. Click an empty cell to add a tile. On a full grid, select a large tile and click **+ Split**.
4. Check **Use instead of PC layouts** and click **Save and enable**. If Live is idle, connect it and select this PC under **Sources**. The custom page takes priority over the five PC layouts and automatic Game mode. Use the dropdown beside **Builder** to switch pages or choose **Standard layouts** to restore automatic Game mode. Your pages stay saved.

**Where does the forecast come from?** Select a city and enable weather in **Weather & time**. Live reads the clock’s last forecast. During extended streams, click **Weather** next to Builder to allow Live to refresh it about every 20 minutes. This sends the selected city’s coordinates to Open-Meteo. Permission lasts until you close Live. Unavailable readings appear as dashes.

### On Android

In Mirror, open **Builder & PC layouts → Builder**. Tap a tile to select it, then tap again to change the reading. Drag a tile or tap **+** in an empty cell. Use **Position and size** for precise adjustments. The preview uses sample data. **Save on phone** stores a local copy.

To display this page from a computer, [connect the PC](#layouts), enable the custom page in Live and tap **Apply to PC**. To save directly to the clock, open the editor through **Set up clock and Wi-Fi → PC & game → Builder & PC layouts**. You can do this without sharing the phone screen.

### Standalone face on MiniCast 0.4.0

1. In Live or Mirror, select a page in Builder and choose **On clock**. Check the device name. To edit the face already on the device, first load it from the clock into the editor.
2. **Save for idle** replaces the single standalone face and leaves the current stream running. To see the result right away, choose **Save and show**. This pauses the stream. To resume, open **Sources** and select the PC or automatic selection.
3. To work without either app, open the clock’s local address in a browser and choose **Конструктор ↓** (Builder). Select a tile in the preview or try the **Погода** (Weather) preset. Edit the face and click **Зберегти** (save for idle). **Вимкнути власний** disables the custom face and restores the standard faces and rotation settings. **Увімкнути збережений** turns your saved face back on.

> **What works independently?** The clock updates time, date and weather. It needs internet access for time synchronization and fresh forecasts. It cannot measure PC temperatures or game FPS by itself. Those tiles show dashes or a NO PC label. Select a computer running Live for real readings. The clock’s fonts and icons may differ from the preview.

![Three presets rendered by the firmware using sample data. NO PC marks unavailable computer readings.](docs/images/standalone.png)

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

### Customize the five standard PC layouts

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

If [Builder](#builder) is active, first choose **Standard layouts** in the dropdown beside it.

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

**Without a PC**, tap **Builder & PC layouts** on Mirror’s main screen. The preview uses sample readings. Open **5 PC layouts**, choose a layout, tap a metric to change it and drag it onto another slot to swap positions. Set colors per slot, choose a palette or background, and adjust automatic game mode. **Save on phone** saves all five layouts and your custom pages together. Use **Export JSON** or **Import JSON** to move a set between devices. Live’s **Android** window also supports JSON files.

**To edit a connected PC**, use MiniCast Live 0.11.0, Mirror 0.9.0 and a clock running MiniCast 0.3.2 or 0.4.0 on the same trusted local network. The layout session uses unencrypted TCP and UDP on port **44391**. The digits help you check the connection. They do not encrypt the data. Keep that port off the public internet.

1. **On Windows**, start sending PC metrics to this clock. Close the local layout editor and click **Android** in Live.
2. **On your phone**, go through **Set up clock and Wi-Fi** and connect to the same clock. Open **PC & game → Builder & PC layouts → Connect PC**. Choose the PC you recognize from the list of visible sources.
3. **In Live**, click **Search**. If discovery fails, type the **phone’s IP address** from Mirror’s connection dialog into Live. Click **Connect**, compare all six digits on both screens, and approve on the PC only if they match. Keep the Windows dialog open while editing.
4. If the sets differ, choose **Load from PC** to edit that PC’s layouts, or **Keep mine** to work with what is already in the phone editor. Loading from the PC leaves your saved phone copy intact.
5. Tap **Apply to PC** and review the confirmation. This replaces **all five layouts and custom pages** on the selected PC. **PC only** leaves the clock’s source and overrides unchanged. **PC + display** also selects this PC on the clock and changes both layout and automatic game mode to **As on PC**. Those two settings apply to all PCs using this clock.
6. Close the Windows **Android** window or disconnect in Mirror when you finish. If the PC saved the layouts but the display did not change, check **Sources** and **PC & game** on the clock.

### Test screen mirroring

1. Tap **‹ Screen**. Under **Frame rate limit (FPS)**, choose **1, 2, 4, 8 or 12**. The default is **2 FPS**. For video, try **8** or **12**. The selected value is a ceiling. Mirror keeps the newest image while one upload is in progress, so slower connections skip intermediate frames.
2. Tap **Start mirroring** and allow Android to share a single app or the entire screen. If the PC remains active, tap **Show this phone**. Use **Color test · 4 s** to check whether frames reach the display.
3. For full-screen sharing, tap **Go to home screen** and open an ordinary photo in Gallery. Mirror hides its own settings window during capture. [Protected Android content](https://developer.android.com/security/fraud-prevention/activities#flag_secure) can also appear black.
4. To measure speed, play an unprotected video or scroll in the shared app. If notifications are enabled, Mirror reports the rate of fresh frames accepted by the clock over roughly two seconds. Repeated static images and diagnostic cards do not count. This measures delivery to the clock, independently of the video’s original frame rate.
5. Stop mirroring in Mirror or from the Android notification. Switching to another source on the clock leaves Android’s capture permission active.

<a id="firmware"></a>
## Flash an SD Pro over Wi-Fi and start MiniCast 0.4.0

**Identify the current firmware first.** At a normal power-up, record the first 10–15 seconds on your phone. Pause on `Connecting to WiFi` and read the model and version at the bottom. If an update is already in progress, let it finish.

| What the display shows | Next step |
|---|---|
| `MiniCast 0.4.0` | You’re ready. [Connect to your router](#wifi) or update just Live or Mirror. |
| `MiniCast 0.3.2` | Keep this firmware for pages streamed from the PC. For standalone Builder, [restore SD Pro 1.0.6](#ota-restore), then install 0.4.0. |
| Factory `SD Pro V1.0.6` on a confirmed compatible board | [Prepare the files](#ota-files), then choose one installation method. |
| `Initial Setup` and a QR code, with the model independently confirmed | After preparation, [open the full control panel](#ota-browser). If the router is unavailable, there is a [Windows alternative](#ota-direct). |
| An earlier MiniCast version | Check the [factory restore procedure](#ota-restore). |
| `SD EN V1.1.8`, a different version, an unknown board or only a QR code | Stop. Ask the seller to identify the hardware revision and confirm a compatible upgrade path. |

> **Flashing replaces the factory software.** You lose access to the original themes, weather and album in MiniCast. Save your photos and settings separately. A failed boot may require opening the clock, a full flash backup and a USB-to-UART adapter. This Wi-Fi procedure does not create a backup. Keep USB-C power connected throughout the update and restart.

This build targets **SD Pro V1.0.6, ESP8266 / ESP-12, 4 MB flash, DIO at 40 MHz, 4M3M, ST7789 240 × 240**. [Check the board and display wiring](https://github.com/michaeldale/smartclock-oss/blob/main/docs/specifications/hardware.md) against GPIO 14, 13, 15, 0, 2 and 5. Different models can share a case, Wi-Fi name and QR code. Our unit originally showed `SD EN V1.1.8`. We switched to factory `SD Pro V1.0.6` after checking that particular board. Compatibility with other units showing that version is unknown.

<a id="ota-files"></a>
### 1. Get the files while you have internet access

1. Download [SDPro_MiniCast_0.4.0.bin](https://github.com/mrtazyk94/MiniCast-SDPro/releases/download/v0.11.0/SDPro_MiniCast_0.4.0.bin) and [SHA256SUMS.txt](https://github.com/mrtazyk94/MiniCast-SDPro/releases/download/v0.11.0/SHA256SUMS.txt). If you downloaded the [ZIP with this guide](https://github.com/mrtazyk94/MiniCast-SDPro/releases/download/v0.11.0/MiniCast-0.11.zip), extract it, open `MiniCast.en.html` and locate both files in `downloads`.
2. Check the exact name and extension. You need **one BIN file** without a `(1)` suffix or a second extension. Never upload a ZIP, EXE, APK or checksums file to the clock. Obtain the [separate original recovery file](#ota-restore) from your seller in advance.
3. In Windows File Explorer, open the folder containing the BIN, type `powershell` into the address bar and press Enter. These commands only inspect the file. On Android, check the file size in its properties and use a local SHA-256 utility or verify on a PC.

```powershell
(Get-Item -LiteralPath .\SDPro_MiniCast_0.4.0.bin).Length
(Get-FileHash -LiteralPath .\SDPro_MiniCast_0.4.0.bin -Algorithm SHA256).Hash
```

Expected size for the public 0.4.0 build is **486,064 bytes**. The entire SHA-256 value must match, ignoring letter case.

```text
28fd4570ea6ae091180582986eae7e22b140c0f848fae7521e545031cba75e34
```

If the size or hash differs, stop and check the download. Stop any screen sharing before flashing, plug in your laptop and keep it awake. The upload only needs local Wi-Fi. Losing internet access while connected to the clock is normal.

<a id="ota-browser"></a>
### 2A. Use a browser on your phone or PC

Use the clock’s own factory web page. You can do this step without Live or Mirror. If you have multiple clocks, confirm the address of the one you plan to update.

**If the clock has a local IP address**, join the same home network. Enter `http://` followed by **the clock’s address** shown on its display or in your router’s list of connected devices. For example, if the display says `192.168.1.42`, open `http://192.168.1.42/`. Your address will likely differ.

**If the clock shows a QR code**, join the Wi-Fi network named on the display. Our factory unit used `Smart weather clock Pro`. Stay connected without internet access. Open [http://192.168.4.1/](http://192.168.4.1/) in a regular browser tab. If you see only **Initial Setup**, tap **Refresh List**, select a 2.4 GHz network, enter the router’s password and tap **Connect**. Rejoin that network on your phone or PC and open the new address assigned to the clock. If the QR code keeps coming back, see [method 2B](#ota-direct).

1. Find **Firmware Update (OTA)** in the full factory panel. Verify that the page specifies **SD PRO**. Stop if it names another model or you cannot confirm compatibility.
2. Use the file picker to open **Downloads** or the extracted `downloads` folder and select `SDPro_MiniCast_0.4.0.bin`. Check the filename next to the button.
3. Click **Start Update** once and confirm. Leave the tab open. Watch for **Update Success** on the [factory update page](https://github.com/michaeldale/smartclock-oss#install) or an automatic reboot. Wi-Fi can disconnect during restart.
4. **Go straight to [step 3](#ota-check).** If the reply is lost, check the display first. Do not send a second upload through PowerShell.

<a id="ota-direct"></a>
### 2B. Use Windows when you can only see Initial Setup

This alternative is for a **confirmed factory SD Pro V1.0.6** without access to the full control panel. We used this route for the personalized build on our test clock. The **Connect** button and Wi-Fi network name alone cannot establish board compatibility.

1. Connect your laptop directly to `Smart weather clock Pro` and verify that [http://192.168.4.1/](http://192.168.4.1/) displays **Initial Setup**. If several clocks use that name, power only the intended clock before starting. Keep just one active connection to the `192.168.4.x` subnet. The `/update_ota` endpoint receives uploads. You do not open it in a browser.
2. In the PowerShell window from [step 1](#ota-files), paste the entire block, including its opening and closing braces. It checks the BIN, network name, local address and setup page. It cannot identify the physical board.
3. At the prompt, type `FLASH` in capital letters and press Enter **only if you verified SD Pro V1.0.6**. Pressing Enter with no text cancels. Confirmation sends the file once.

```powershell
& {
    $ErrorActionPreference = 'Stop'
    $file = 'SDPro_MiniCast_0.4.0.bin'
    $hash = '28fd4570ea6ae091180582986eae7e22b140c0f848fae7521e545031cba75e34'
    $bin = Get-Item -LiteralPath $file
    if ($bin.Length -ne 486064 -or (Get-FileHash -LiteralPath $file -Algorithm SHA256).Hash -ne $hash) {
        throw 'Wrong BIN or checksum. Nothing sent.'
    }
    $wifi = @(netsh.exe wlan show interfaces |
        Where-Object { $_ -cmatch '^\s*SSID\s*:\s*Smart weather clock Pro\s*$' })
    $ip = @(Get-NetIPAddress -AddressFamily IPv4 -AddressState Preferred |
        Where-Object { $_.IPAddress -match '^192\.168\.4\.\d+$' -and $_.IPAddress -ne '192.168.4.1' })
    if ($wifi.Count -ne 1 -or $ip.Count -ne 1) {
        throw 'Check the clock Wi-Fi and the PC address. Nothing sent.'
    }
    $target = 'http://192.168.4.1'
    $opts = @('--disable','--noproxy','*','-4','--http1.0','--interface',$ip[0].IPAddress,
              '--silent','--show-error','--fail','--connect-timeout','5')
    $page = curl.exe @opts --max-time 10 --max-filesize 180000 "$target/"
    if ($LASTEXITCODE -ne 0 -or ($page -join ' ') -cnotmatch 'Initial Setup') {
        throw 'Factory setup page not confirmed. Nothing sent.'
    }
    if ((Read-Host 'Verified SD Pro 1.0.6 and stable power? Type FLASH to install') -cne 'FLASH') {
        return
    }
    $reply = curl.exe @opts --max-time 120 -H 'Expect:' -H 'Connection: close' -F "update=@$file;type=application/octet-stream" "$target/update_ota"
    if ($LASTEXITCODE -ne 0 -or ($reply -join '').Trim() -cne 'OK') {
        throw 'Upload unconfirmed. Keep power on. Check the display before doing anything else.'
    }
    'OK. Leave the clock powered and wait for MiniCast.'
}
```

`Nothing sent` means a check stopped the upload. Review the file and connection. `OK` confirms receipt of the file. `Upload unconfirmed` means the result is unknown. In either of the last two cases, keep the clock powered and verify that MiniCast starts.

<a id="ota-check"></a>
### 3. Verify the first boot

![Example displays after flashing. MiniCast hotspot, joining Wi-Fi and the new LAN address](docs/images/setup.png)

*The illustration uses sample data. Read the eight digits and address from your own display. The built-in web controls below are labeled in Ukrainian.*

1. Wait for an automatic restart. Check the screen after about 30–60 seconds. This is a first check, not a deadline for removing power.
2. If you see **MiniCast-XXXXXX**, join this new network using all eight digits of the **WI-FI PASSWORD** shown on the clock, including leading zeros. Open [http://192.168.4.1/](http://192.168.4.1/) in a fresh tab. Public version 0.4.0 has no separate PIN. If you already see **Wi-Fi connected**, go to item 4.
3. Under **Вибрати мережу Wi-Fi** (choose Wi-Fi), tap **Знайти мережі** (find networks). Select your 2.4 GHz home network, enter the **router password** and tap **Підключити** (connect). Allow up to 25 seconds. If the MiniCast hotspot returns at this point, check your network settings. There is no need to flash again.
4. Rejoin your home network on the PC or phone. Open the new address shown by the clock. If you missed it, use discovery in Live or Mirror or check your router’s client list. For a precise check, append `/api/info` to the clock’s address, for example `http://192.168.1.42/api/info`. Look for `"device":"MiniCast"`, `"version":"0.4.0"`, `"boards":true`, `"mode":"lan"` and `"saved":true`.
5. Open the [Windows panel](#pc) or [Android panel](#android) and change the brightness. If the display responds, controls are working. Choose a clock face or a source.

| Symptom | What to do |
|---|---|
| `192.168.4.1` does not open | Verify which network you joined. Use `http://` for a direct connection. On your router’s Wi-Fi, use the address the router assigned to the clock. |
| The old tab still shows the factory form, but the display says MiniCast | Check the Wi-Fi name, join MiniCast and open a fresh tab. Both hotspots can use `192.168.4.1`. |
| No reply, blank screen or the factory QR code returns after an upload | Avoid another upload and do not interrupt power while flashing. Check nearby networks and the router’s client list. If startup remains unconfirmed, record the message, model and version and seek recovery assistance. |

<a id="ota-restore"></a>
### Restore SD Pro or upgrade an older MiniCast

This route requires a working MiniCast with the recovery option. Upgrading an older build through the factory firmware involves **two separate writes and restarts**. To return to factory firmware only, stop after the first one.

1. Obtain the original `SDPro_V1.0.6_20260525_174828.bin`, **488,304 bytes**, from the seller. Use the commands in step 1 with the factory filename. Expected SHA-256 is `058e2ebcb9a35bc6a8c4e18a5441a26a88fae74d0e7684053a3bdea496cf529b`. The public ZIP excludes this file. It restores the application only. Keep a separate full flash backup.
2. Stop sharing. On the clock’s built-in page on your home network, expand **Wi-Fi та дані підключення** (connection details), choose **Перейти у режим налаштування Wi-Fi** (switch to Wi-Fi setup) and confirm. If the clock is already showing its hotspot, continue. If an older version lacks this option, consult the instructions for that version.
3. Join `MiniCast-XXXXXX`, open [http://192.168.4.1/](http://192.168.4.1/) and enter the older build’s PIN if required. Expand **Повернення до SD Pro V1.0.6** (restore SD Pro). On 0.3.2 and 0.4.0 this section only appears on the embedded page in hotspot mode on a device with 4 MB of flash.
4. Choose the original factory BIN with its exact name. This form only accepts the specified SD Pro image. Press **Перевірити файл і повернути SD Pro** (verify file and restore SD Pro), confirm once and wait for the automatic restart. Keep power connected throughout **Restoring / Keep power on**.
5. Check for **SD Pro V1.0.6** on startup. To install MiniCast 0.4.0, reconnect to the factory clock, repeat [step 1](#ota-files) and choose **one** of methods 2A or 2B. You may need to set up Wi-Fi again.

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
- [Receiver](Receiver) contains the ESP8266 source, embedded web page and [component licenses](Receiver/licenses). Run `pio run -d Receiver`, then `python Receiver/tests/verify.py --image Receiver/.pio/build/sdpro/firmware.bin`. To check a factory image independently, add `--stock path_to_file`. For panel tests, run `node Receiver/tests/clock.cjs`, `node Receiver/tests/hub.cjs`, `node Receiver/tests/web.cjs` and `node Receiver/tests/board.cjs`. You can build and run `logic.cpp` and `sources.cpp` on a PC with a C++17 compiler.

### What has been tested

We upgraded a physical SD Pro from a personalized build of 0.3.2 through factory 1.0.6 to a personalized 0.4.0. We saved a seven-tile analog face, confirmed NTP synchronization and received a weather forecast. The clock redrew the face five times in five seconds without receiving any frames. Live 0.11 read back the exact page configuration from the clock.

On a physical SD Pro running a personalized build of MiniCast 0.3.2, we verified router connections, weather, NTP, layout switching and frame reception. The native Windows 0.9 panel read data from the physical receiver. We used synthetic images to test window and monitor sharing. An earlier version of Live was tested with World of Tanks for automatic Game mode and FPS readings. Screenshots and network names in this guide use sample data.

The public 0.4.0 build generates its hotspot credentials on the device. It was built and checked in software. This exact public BIN has not been flashed to the physical clock. On one PC we verified the transfer of all 48 tiles across three Builder pages between Mirror 0.9.0’s Java code and Live 0.11.0 for Windows. Android checks include compilation and local tests for language choice, frame conversion, pacing and protocol behavior. The new editor and sustained video throughput still need testing on a physical Android phone.
