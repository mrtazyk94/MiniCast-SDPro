#pragma once

#include <Arduino.h>
#include <SPI.h>
#include <initializer_list>
#include <string.h>

// SDPro / ESP-12 only. HSPI is dedicated to this 240 x 240 ST7789.
// Board reference: github.com/michaeldale/smartclock-oss/blob/main/docs/specifications/hardware.md
namespace Panel {
namespace detail {
constexpr uint8_t chipSelect = 15, dataCommand = 0, resetPin = 2, backlight = 5;
constexpr int side = 240;

inline void selectPanel() {
    SPI.beginTransaction(SPISettings(40000000, MSBFIRST, SPI_MODE3));
    digitalWrite(chipSelect, LOW);
}

inline void command(uint8_t code) {
    digitalWrite(dataCommand, LOW);
    SPI.write(code);
    digitalWrite(dataCommand, HIGH);
}
}  // namespace detail

inline void endFrame() {
    digitalWrite(detail::chipSelect, HIGH);
    SPI.endTransaction();
}

inline void startFrame() {
    detail::selectPanel();
    detail::command(0x2A);  // CASET: columns 0..239
    SPI.write16(0);
    SPI.write16(detail::side - 1);
    detail::command(0x2B);  // RASET: rows 0..239
    SPI.write16(0);
    SPI.write16(detail::side - 1);
    detail::command(0x2C);  // RAMWR, DC remains high for the entire frame
}

// Big-endian RGB565, row-major. SPI.writeBytes on ESP8266 reads complete
// aligned words, so send the two edges separately even for short TCP reads.
inline void pixels(uint8_t *bytes, size_t count) {
    while (count && (reinterpret_cast<uintptr_t>(bytes) & 3u)) {
        SPI.write(*bytes++);
        --count;
    }
    const size_t bulk = count & ~size_t(3);
    if (bulk) SPI.writeBytes(bytes, bulk);
    for (size_t i = bulk; i < count; ++i) SPI.write(bytes[i]);
}

inline void brightness(uint8_t percent) {
    if (percent > 100) percent = 100;
    analogWrite(detail::backlight, 1023 - (1023 * percent + 50) / 100);
}

namespace detail {
// A 5 x 7 bitmap alphabet for the setup screen, with distinct lower case,
// slashed zero and serifed I. Each row uses bits 4..0, left to right.
static const uint8_t glyphs[][7] PROGMEM = {
    { 0, 0, 0, 0, 0, 0, 0}, // space
    { 4, 4, 4, 4, 4, 0, 4}, // !
    {10,10,10, 0, 0, 0, 0}, // "
    {10,10,31,10,31,10,10}, // #
    { 4,15,20,14, 5,30, 4}, // $
    {25,25, 2, 4, 8,19,19}, // %
    {12,18,20, 8,21,18,13}, // &
    { 4, 4, 8, 0, 0, 0, 0}, // '
    { 2, 4, 8, 8, 8, 4, 2}, // (
    { 8, 4, 2, 2, 2, 4, 8}, // )
    { 0, 4,21,14,21, 4, 0}, // *
    { 0, 4, 4,31, 4, 4, 0}, // +
    { 0, 0, 0, 0, 0, 4, 8}, // ,
    { 0, 0, 0,31, 0, 0, 0}, // -
    { 0, 0, 0, 0, 0, 6, 6}, // .
    { 1, 1, 2, 4, 8,16,16}, // /
    {14,17,19,21,25,17,14}, // 0
    { 4,12,20, 4, 4, 4,31}, // 1
    {14,17, 1, 2, 4, 8,31}, // 2
    {30, 1, 1,14, 1, 1,30}, // 3
    { 2, 6,10,18,31, 2, 2}, // 4
    {31,16,16,30, 1, 1,30}, // 5
    { 6, 8,16,30,17,17,14}, // 6
    {31, 1, 2, 4, 8, 8, 8}, // 7
    {14,17,17,14,17,17,14}, // 8
    {14,17,17,15, 1, 2,12}, // 9
    { 0, 6, 6, 0, 6, 6, 0}, // :
    { 0, 4, 4, 0, 0, 4, 8}, // ;
    { 2, 4, 8,16, 8, 4, 2}, // <
    { 0, 0,31, 0,31, 0, 0}, // =
    { 8, 4, 2, 1, 2, 4, 8}, // >
    {14,17, 1, 2, 4, 0, 4}, // ?
    {14,17,23,21,23,16,14}, // @
    {14,17,17,31,17,17,17}, // A
    {30,17,17,30,17,17,30}, // B
    {15,16,16,16,16,16,15}, // C
    {30,17,17,17,17,17,30}, // D
    {31,16,16,30,16,16,31}, // E
    {31,16,16,30,16,16,16}, // F
    {15,16,16,23,17,17,15}, // G
    {17,17,17,31,17,17,17}, // H
    {31, 4, 4, 4, 4, 4,31}, // I
    { 7, 2, 2, 2, 2,18,12}, // J
    {17,18,20,24,20,18,17}, // K
    {16,16,16,16,16,16,31}, // L
    {17,27,21,21,17,17,17}, // M
    {17,25,25,21,19,19,17}, // N
    {14,17,17,17,17,17,14}, // O
    {30,17,17,30,16,16,16}, // P
    {14,17,17,17,21,18,13}, // Q
    {30,17,17,30,20,18,17}, // R
    {15,16,16,14, 1, 1,30}, // S
    {31, 4, 4, 4, 4, 4, 4}, // T
    {17,17,17,17,17,17,14}, // U
    {17,17,17,17,17,10, 4}, // V
    {17,17,17,21,21,27,17}, // W
    {17,17,10, 4,10,17,17}, // X
    {17,17,10, 4, 4, 4, 4}, // Y
    {31, 1, 2, 4, 8,16,31}, // Z
    {14, 8, 8, 8, 8, 8,14}, // [
    {16,16, 8, 4, 2, 1, 1}, // backslash
    {14, 2, 2, 2, 2, 2,14}, // ]
    { 4,10,17, 0, 0, 0, 0}, // ^
    { 0, 0, 0, 0, 0, 0,31}, // _
    { 8, 4, 2, 0, 0, 0, 0}, // grave
    { 0, 0,14, 1,15,17,15}, // a
    {16,16,30,17,17,17,30}, // b
    { 0, 0,15,16,16,16,15}, // c
    { 1, 1,15,17,17,17,15}, // d
    { 0, 0,14,17,31,16,15}, // e
    { 3, 4, 4,15, 4, 4, 4}, // f
    { 0, 0,15,17,15, 1,14}, // g
    {16,16,30,17,17,17,17}, // h
    { 4, 0,12, 4, 4, 4,14}, // i
    { 2, 0, 6, 2, 2,18,12}, // j
    {16,16,18,20,24,20,18}, // k
    {12, 4, 4, 4, 4, 4, 3}, // l
    { 0, 0,26,21,21,21,21}, // m
    { 0, 0,30,17,17,17,17}, // n
    { 0, 0,14,17,17,17,14}, // o
    { 0, 0,30,17,30,16,16}, // p
    { 0, 0,15,17,15, 1, 1}, // q
    { 0, 0,22,25,16,16,16}, // r
    { 0, 0,15,16,14, 1,30}, // s
    { 8, 8,30, 8, 8, 8, 6}, // t
    { 0, 0,17,17,17,19,13}, // u
    { 0, 0,17,17,17,10, 4}, // v
    { 0, 0,17,17,21,21,10}, // w
    { 0, 0,17,10, 4,10,17}, // x
    { 0, 0,17,17,15, 1,14}, // y
    { 0, 0,31, 2, 4, 8,31}, // z
    { 3, 4, 4, 8, 4, 4, 3}, // {
    { 4, 4, 4, 4, 4, 4, 4}, // |
    {24, 4, 4, 2, 4, 4,24}, // }
    { 0, 0, 8,21, 2, 0, 0}  // ~
};
static_assert(sizeof(glyphs) == 95 * 7, "Missing ASCII glyph");

constexpr uint16_t ink = 0x08E3, slate = 0x11E6, aqua = 0x46FA;
constexpr uint16_t paper = 0xF7FF, amber = 0xFE89, muted = 0x9D98;

// Draw status screens in one pass with a single 480-byte scanline.
struct Line {
    int y;
    alignas(4) uint16_t row[side];

    void run(int x, int width, uint16_t rgb) {
        const int stop = x + width;
        if (x < 0) x = 0;
        while (x < stop && x < side) row[x++] = __builtin_bswap16(rgb);
    }

    void box(int x, int top, int w, int h, uint16_t rgb) {
        if (y >= top && y < top + h) run(x, w, rgb);
    }

    void text(int x, int top, const char *s, int scale, uint16_t color) {
        if (!s || y < top || y >= top + 7 * scale) return;
        const int glyphRow = (y - top) / scale;
        for (; *s && x < side; ++s, x += 6 * scale) {
            const char ch = (*s >= ' ' && *s <= '~') ? *s : '?';
            const uint8_t bits = pgm_read_byte(&glyphs[ch - ' '][glyphRow]);
            for (int k = 0; k < 5; ++k) {
                if (bits & (16 >> k)) run(x + k * scale, scale, color);
            }
        }
    }

    void center(int top, const char *s, int scale, uint16_t color) {
        if (!s || !*s || y < top || y >= top + 7 * scale) return;
        int width = 6 * int(strnlen(s, 36)) - 1;
        while (scale > 1 && scale * width > 216) --scale;
        text((side - scale * width) / 2, top, s, scale, color);
    }

    void header(const char *label) {
        for (int i = 0; i < 3; ++i) box(15 + i * 7, 25 - i * 5, 5, 5 + i * 5, aqua);
        text(44, 16, "MiniCast", 2, paper);
        text(191, 16, label, 2, aqua);
        box(14, 41, 212, 2, slate);
    }
};

template<class Draw>
inline void paint(Draw draw) {
    Line line;
    startFrame();
    for (line.y = 0; line.y < side; ++line.y) {
        line.run(0, side, ink);
        draw(line);
        pixels(reinterpret_cast<uint8_t *>(line.row), sizeof(line.row));
        if ((line.y & 31) == 31) yield();
    }
    endFrame();
}

// Release CS while waiting for the controller to settle. Payloads are short,
// and the largest one here (14 gamma settings) is needed only during setup.
inline void setupCommand(uint8_t code, std::initializer_list<uint8_t> values,
                         uint16_t waitMs = 0) {
    selectPanel();
    command(code);
    for (uint8_t value : values) SPI.write(value);
    endFrame();
    if (waitMs) delay(waitMs);
}
}  // namespace detail

inline void begin() {
    using namespace detail;
    pinMode(backlight, OUTPUT);
    digitalWrite(backlight, HIGH);
    analogWriteRange(1023);
    analogWriteFreq(1000);
    pinMode(chipSelect, OUTPUT);
    digitalWrite(chipSelect, HIGH);
    pinMode(dataCommand, OUTPUT);
    digitalWrite(dataCommand, HIGH);
    pinMode(resetPin, OUTPUT);
    digitalWrite(resetPin, HIGH);
    SPI.begin();  // GPIO14 SCK, GPIO13 MOSI
    // Establish idle-high SCK before resetting the panel, even if its
    // physical CS line is tied low on a compatible board revision.
    SPI.setDataMode(SPI_MODE3);
    delay(10);
    digitalWrite(resetPin, LOW);
    delay(20);
    digitalWrite(resetPin, HIGH);
    delay(150);

    // SDPro 1.0.6 panel settings. Leave the backlight off until the first
    // complete frame. Use conservative waits for the two long transitions.
    setupCommand(0x11, {}, 500);       // SLPOUT
    setupCommand(0x3A, {0x55}, 10);    // COLMOD: RGB565
    setupCommand(0x36, {0x00});        // MADCTL: RGB, no rotation or offset
    // The controller uses inclusive ends, matching startFrame() below.
    setupCommand(0x2A, {0, 0, 0, side - 1});
    setupCommand(0x2B, {0, 0, 0, side - 1});

    setupCommand(0xB2, {0x0C, 0x0C, 0x00, 0x33, 0x33}); // PORCTRL
    setupCommand(0xB7, {0x35});       // GCTRL
    setupCommand(0xBB, {0x1F});       // VCOMS
    setupCommand(0xC0, {0x2C});       // LCMCTRL
    setupCommand(0xC2, {0x01});       // VDVVRHEN
    setupCommand(0xC3, {0x12});       // VRHS
    setupCommand(0xC4, {0x20});       // VDVS
    setupCommand(0xC6, {0x0F});       // FRCTRL2
    setupCommand(0xD0, {0xA4, 0xA1}); // PWCTRL1
    setupCommand(0xE0, {0xD0, 0x08, 0x11, 0x08, 0x0C, 0x15, 0x39,
                        0x33, 0x50, 0x36, 0x13, 0x14, 0x29, 0x2D}); // positive gamma
    setupCommand(0xE1, {0xD0, 0x08, 0x10, 0x08, 0x06, 0x06, 0x39,
                        0x44, 0x51, 0x0B, 0x16, 0x14, 0x2F, 0x31}); // negative gamma
    setupCommand(0xE4, {0x1D, 0x00, 0x00}); // panel gate timing
    setupCommand(0x21, {}, 10);       // INVON
    setupCommand(0x13, {}, 10);       // NORON
    setupCommand(0x29, {}, 500);      // DISPON
    paint([](Line &l) { l.center(106, "MiniCast", 4, aqua); });
    brightness(65);
}

inline void welcome(const char *ssid, const char *password, const char *ip) {
    using namespace detail;
    const bool ap = ssid && *ssid;
    paint([&](Line &l) {
        l.header(ap ? " AP" : "LAN");
        if (ap) {
            l.text(15, 58, "1. JOIN THIS WI-FI", 1, muted);
            l.center(78, ssid, 2, paper);
            l.box(14, 106, 212, 54, slate);
            l.center(114, "WI-FI PASSWORD", 1, muted);
            l.center(130, password, 3, amber);
            l.center(175, "2. OPEN MINICAST  /  IP", 1, muted);
            l.center(195, ip, 3, aqua);
        } else {
            l.center(64, "Wi-Fi connected", 2, paper);
            l.center(101, "OPEN MINICAST  /  IP", 1, muted);
            l.center(121, ip, 3, aqua);
            l.box(14, 174, 212, 39, slate);
            l.center(186, "MiniCast 0.3.2", 2, paper);
        }
    });
}

inline void message(const char *title, const char *detailText) {
    using namespace detail;
    paint([&](Line &l) {
        l.header("");
        l.center(94, title, 3, aqua);
        l.center(137, detailText, 2, paper);
    });
}

inline void clockFace(int hour, int minute) {
    using namespace detail;
    if (hour < 0 || hour > 23 || minute < 0 || minute > 59) {
        message("Set time", "Open MiniCast");
        return;
    }
    const char hh[] = {char('0' + hour / 10), char('0' + hour % 10), 0};
    const char mm[] = {char('0' + minute / 10), char('0' + minute % 10), 0};
    paint([&](Line &l) {
        l.header("24H");
        l.text(12, 88, hh, 9, paper);
        l.text(129, 88, mm, 9, aqua);
        l.box(116, 102, 8, 8, amber);
        l.box(116, 129, 8, 8, amber);
        if (l.y >= 194 && l.y < 205) {
            for (int i = 0; i < 60; ++i) {
                const int height = (i % 5 == 0) ? 11 : 5;
                l.box(31 + 3 * i, 205 - height, 2, height, i <= minute ? amber : slate);
            }
        }
    });
}
}  // namespace Panel
