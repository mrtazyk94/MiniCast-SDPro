#pragma once
#include "FaceData.h"
#include "Panel.h"

// All five views are drawn directly to Panel's one-scanline buffer.
// Coordinates are physical pixels, colors are logical (host-endian) RGB565.
namespace Faces {
namespace art {
using Color = uint16_t;

constexpr Color rgb(uint32_t c) {
    return Color(((c >> 8) & 0xf800) | ((c >> 5) & 0x07e0) | ((c >> 3) & 31));
}
struct Theme {Color bg, card, text, muted, accent, sun;};
inline Theme theme(int n) {
    switch(n) {
        case 1:return {rgb(0x091730),rgb(0x152B50),rgb(0xF2F8FF),rgb(0x90B5DE),rgb(0x67C9FF),rgb(0xFFD084)};
        case 2:return {rgb(0x21110E),rgb(0x402420),rgb(0xFFF7E9),rgb(0xD4AA96),rgb(0xFF934D),rgb(0xFFDE80)};
        case 3:return {rgb(0xF2F4F0),rgb(0xE3EAE6),rgb(0x152627),rgb(0x57706C),rgb(0x007660),rgb(0xCA6000)};
        default:return {rgb(0x061917),rgb(0x103431),rgb(0xF3FFF9),rgb(0x9CBDB7),rgb(0x50F1BC),rgb(0xFFD17C)};
    }
}
inline int bound(int v,int a,int b){return v<a?a:v>b?b:v;}
inline Color mix(Color a,Color b,unsigned w) {
    const unsigned z=16-w;
    return Color(((((a&0xf81f)*z+(b&0xf81f)*w)>>4)&0xf81f) |
                 ((((a&0x07e0)*z+(b&0x07e0)*w)>>4)&0x07e0));
}
inline int root(int n) {
    int x=0;
    for(int bit=1024;bit>0;bit>>=1)if((x+bit)*(x+bit)<=n)x+=bit;
    return x;
}
// 6 degrees per tick. A quarter circle and integer interpolation suffice for all hands.
static const uint16_t quarter[] PROGMEM = {0,107,213,316,417,512,602,685,761,828,887,935,974,1002,1018,1024};
inline int trig(int ticks) {
    ticks%=60;
    if(ticks<0)ticks+=60;
    int a=ticks%30;
    if(a>15)a=30-a;
    int k=pgm_read_word(&quarter[a]);
    return ticks>=30?-k:k;
}
inline int radial(int radius,int t) {
    return (radius*trig(t)+512) >> 10;
}
// These 5x7 uppercase Ukrainian glyphs share the ASCII metrics of the setup font.
static const uint8_t uk[][7] PROGMEM = {
    {14,17,17,31,17,17,17}, {31,16,16,30,17,17,30}, // АБ
    {30,17,17,30,17,17,30}, {31,16,16,16,16,16,16}, // ВГ
    { 7, 9, 9, 9, 9,31,17}, {31,16,16,30,16,16,31}, // ДЕ
    {21,21,21,14,21,21,21}, {14,17, 1, 6, 1,17,14}, // ЖЗ
    {17,17,19,21,25,17,17}, {10, 4,17,19,21,25,17}, // ИЙ
    {17,18,20,24,20,18,17}, { 7, 9, 9, 9, 9, 9,17}, // КЛ
    {17,27,21,21,17,17,17}, {17,17,17,31,17,17,17}, // МН
    {14,17,17,17,17,17,14}, {31,17,17,17,17,17,17}, // ОП
    {30,17,17,30,16,16,16}, {14,17,16,16,16,17,14}, // РС
    {31, 4, 4, 4, 4, 4, 4}, {17,17,17,15, 1, 1,14}, // ТУ
    { 4,14,21,21,21,14, 4}, {17,17,10, 4,10,17,17}, // ФХ
    {18,18,18,18,18,31, 1}, {17,17,17,15, 1, 1, 1}, // ЦЧ
    {21,21,21,21,21,21,31}, {21,21,21,21,21,31, 1}, // ШЩ
    {0}, {0},
    {16,16,16,30,17,17,30}, {0}, // Ь
    {18,21,21,29,21,21,18}, {15,17,17,15, 5, 9,17}, // ЮЯ
    {14, 4, 4, 4, 4, 4,14}, {14,17,16,28,16,17,14}, // ІЄ
    {10,0,14, 4, 4, 4,14} // Ї
};
inline int widthOf(const char* s,int scale=1) {
    int n=0;
    while(*s) if((uint8_t(*s++) & 0xc0)!=0x80) ++n;
    return n?(6*n-1)*scale:0;
}
inline int glyphRow(const char*& s,int row) {
    const unsigned char c=*s++;
    if (c>=32 && c<127) return pgm_read_byte(&Panel::detail::glyphs[c-32][row]);
    if(c==0xd0 && *s) {
        const unsigned char d=*s++;
        const int idx=d==0x86?32:d==0x84?33:d==0x87?34:int(d)-0x90;
        if(idx>=0 && idx<35)return pgm_read_byte(&uk[idx][row]);
    }
    return 0;
}

// Original contour digits. Two [left,right) intervals per row, coordinates in 255ths of a cell.
static const uint32_t nums[10][80] PROGMEM = {
    { // 0
        0x00009d62,0x0000b04f,0x0000bc43,0x0000c53a,0x0000cd32,0x0000d32c,0x0000d827,0x0000dd22,
        0x0000e11e,0x0000e41b,0xe7936c18,0xea9e6115,0xeda55a12,0xefaa5510,0xf1ad520e,0xf2b04f0d,
        0xf4b34c0b,0xf5b44b0a,0xf6b64909,0xf7b74808,0xf8b84707,0xf8b94607,0xf9b94606,0xf9ba4506,
        0xfaba4505,0xfaba4505,0xfaba4505,0xfaba4505,0xfaba4505,0xfaba4505,0xfaba4505,0xfaba4505,
        0xfaba4505,0xfaba4505,0xfaba4505,0xfaba4505,0xfaba4505,0xfaba4505,0xfaba4505,0xfaba4505,
        0xfaba4505,0xfaba4505,0xfaba4505,0xfaba4505,0xfaba4505,0xfaba4505,0xfaba4505,0xfaba4505,
        0xfaba4505,0xfaba4505,0xfaba4505,0xfaba4505,0xfaba4505,0xfaba4505,0xfaba4505,0xfaba4505,
        0xf9ba4506,0xf9b94606,0xf8b94607,0xf8b84707,0xf7b74808,0xf6b64909,0xf5b44b0a,0xf4b34c0b,
        0xf2b04f0d,0xf1ad520e,0xefaa5510,0xeda55a12,0xea9e6115,0xe7936c18,0x0000e41b,0x0000e11e,
        0x0000dd22,0x0000d827,0x0000d32c,0x0000cd32,0x0000c53a,0x0000bc43,0x0000b04f,0x00009d62,
    },
    { // 1
        0x00000000,0x0000b57c,0x0000b575,0x0000b56f,0x0000b568,0x0000b561,0x0000b55a,0x0000b554,
        0x0000b54d,0x0000b546,0x0000b53f,0x0000b539,0x0000b535,0x0000b535,0x0000b535,0xb5757135,
        0xb5756a35,0xb5756335,0xb5755c35,0xb5755535,0xb5754e35,0xb5754735,0xb5754035,0xb5753935,
        0x0000b575,0x0000b575,0x0000b575,0x0000b575,0x0000b575,0x0000b575,0x0000b575,0x0000b575,
        0x0000b575,0x0000b575,0x0000b575,0x0000b575,0x0000b575,0x0000b575,0x0000b575,0x0000b575,
        0x0000b575,0x0000b575,0x0000b575,0x0000b575,0x0000b575,0x0000b575,0x0000b575,0x0000b575,
        0x0000b575,0x0000b575,0x0000b575,0x0000b575,0x0000b575,0x0000b575,0x0000b575,0x0000b575,
        0x0000b575,0x0000b575,0x0000b575,0x0000b575,0x0000b575,0x0000b575,0x0000b575,0x0000b575,
        0x0000b575,0x0000b575,0x0000b575,0x0000b575,0x0000b575,0x0000b575,0x0000b575,0x0000b575,
        0x0000b575,0x0000b575,0x0000b575,0x0000b575,0x0000b575,0x0000b575,0x0000b575,0x00000000,
    },
    { // 2
        0x00009e64,0x0000b252,0x0000bf46,0x0000c83d,0x0000d035,0x0000d62f,0x0000dc2a,0x0000e025,
        0x0000e421,0x0000e81e,0xeb926d1a,0xed9e6118,0xf0a65915,0xf2ab5413,0xf4af5011,0xf5b24d10,
        0xf6b44b0e,0xf7b6490d,0xf8b7480c,0xf9b8470c,0xf9b9460b,0xfaba450b,0xfaba450b,0x0000faba,
        0x0000f9ba,0x0000f9b9,0x0000f8b8,0x0000f8b7,0x0000f6b5,0x0000f5b3,0x0000f4b1,0x0000f2ae,
        0x0000f0ab,0x0000eea8,0x0000eba4,0x0000e9a0,0x0000e69c,0x0000e398,0x0000df94,0x0000dc90,
        0x0000d88b,0x0000d486,0x0000d082,0x0000cc7d,0x0000c878,0x0000c374,0x0000bf6f,0x0000ba6a,
        0x0000b666,0x0000b161,0x0000ac5c,0x0000a858,0x0000a253,0x00009e4e,0x00009849,0x00009445,
        0x00008e40,0x00008a3b,0x00008437,0x00008032,0x00007a2d,0x00007629,0x00007024,0x00006c1f,
        0x0000671a,0x00006216,0x00005d11,0x0000580c,0x0000fa08,0x0000fa05,0x0000fa05,0x0000fa05,
        0x0000fa05,0x0000fa05,0x0000fa05,0x0000fa05,0x0000fa05,0x0000fa05,0x0000fa05,0x00000000,
    },
    { // 3
        0x00009e63,0x0000b24f,0x0000be43,0x0000c83a,0x0000cf32,0x0000d52c,0x0000da27,0x0000df22,
        0x0000e31e,0x0000e61a,0xe9926d17,0xeb9d6215,0xeda35a13,0xefa85511,0xf0ac510f,0xf2ae4e0e,
        0xf3b04c0d,0xf3b2490c,0xf4b3480b,0xf4b4470b,0xf4b4450b,0x0000f4b5,0x0000f4b5,0x0000f4b4,
        0x0000f3b4,0x0000f2b3,0x0000f1b2,0x0000efb0,0x0000eeae,0x0000ecab,0x0000e9a7,0x0000e7a2,
        0x0000e49a,0x0000e08c,0x0000dc50,0x0000d850,0x0000d250,0x0000cc50,0x0000c450,0x0000c550,
        0x0000ce50,0x0000d650,0x0000dc50,0x0000e150,0x0000e68a,0x0000ea9a,0x0000eda3,0x0000efa9,
        0x0000f2ad,0x0000f4b1,0x0000f5b4,0x0000f7b6,0x0000f8b7,0x0000f9b8,0x0000f9b9,0x0000f9ba,
        0x0000faba,0x0000faba,0xf9ba4505,0xf9b94506,0xf9b84606,0xf8b74706,0xf7b64807,0xf6b44a08,
        0xf5b24d09,0xf3af500b,0xf1ab540c,0xefa6590e,0xec9e6011,0xea926c13,0x0000e616,0x0000e31a,
        0x0000df1e,0x0000da23,0x0000d428,0x0000ce2e,0x0000c636,0x0000bd40,0x0000b04d,0x00009d61,
    },
    { // 4
        0x00000000,0x0000d47e,0x0000d47c,0x0000d479,0x0000d476,0x0000d474,0x0000d471,0x0000d46f,
        0x0000d46c,0x0000d469,0x0000d467,0x0000d464,0xd49a9962,0xd49a965f,0xd49a945c,0xd49a915a,
        0xd49a8e57,0xd49a8c55,0xd49a8952,0xd49a874f,0xd49a844d,0xd49a824a,0xd49a7f48,0xd49a7c45,
        0xd49a7a42,0xd49a7740,0xd49a753d,0xd49a723b,0xd49a6f38,0xd49a6d35,0xd49a6a33,0xd49a6830,
        0xd49a652e,0xd49a622b,0xd49a6028,0xd49a5d26,0xd49a5b23,0xd49a5821,0xd49a561e,0xd49a531b,
        0xd49a5019,0xd49a4e16,0xd49a4b14,0xd49a4911,0xd49a460e,0xd49a430c,0xd49a4109,0xd49a3e07,
        0xd49a3c04,0x0000ff01,0x0000ff00,0x0000ff00,0x0000ff00,0x0000ff00,0x0000ff00,0x0000ff00,
        0x0000ff00,0x0000ff00,0x0000ff00,0x0000ff00,0x0000d49a,0x0000d49a,0x0000d49a,0x0000d49a,
        0x0000d49a,0x0000d49a,0x0000d49a,0x0000d49a,0x0000d49a,0x0000d49a,0x0000d49a,0x0000d49a,
        0x0000d49a,0x0000d49a,0x0000d49a,0x0000d49a,0x0000d49a,0x0000d49a,0x0000d49a,0x00000000,
    },
    { // 5
        0x00000000,0x0000ea15,0x0000ea15,0x0000ea15,0x0000ea15,0x0000ea15,0x0000ea15,0x0000ea14,
        0x0000ea14,0x0000ea14,0x0000ea14,0x0000ea14,0x00005014,0x00004f14,0x00004f14,0x00004f13,
        0x00004f13,0x00004e13,0x00004e13,0x00004e13,0x00004e13,0x00004d13,0x00004d13,0x00004d13,
        0x00004d12,0x00004c12,0x00004c12,0x00004c12,0xa5744c12,0xb7654b12,0xc25b4b12,0xcb534b12,
        0xd24d4b11,0x0000d711,0x0000dc11,0x0000e011,0x0000e411,0x0000e711,0xea946e11,0xeca06311,
        0xefa65c10,0xf1ab5710,0xf2af5210,0xf4b14f10,0xf5b44c10,0x0000f6b5,0x0000f7b7,0x0000f8b8,
        0x0000f8b9,0x0000f9b9,0x0000f9ba,0x0000faba,0x0000faba,0x0000faba,0x0000faba,0x0000f9ba,
        0x0000f9b9,0x0000f9b9,0xf8b84506,0xf7b84606,0xf7b74707,0xf6b54807,0xf4b44a08,0xf3b24c09,
        0xf2b04e0b,0xf0ad510c,0xeea9540e,0xeca55910,0xe99e6012,0xe7936b14,0x0000e417,0x0000e01b,
        0x0000dc1e,0x0000d823,0x0000d228,0x0000cc2e,0x0000c535,0x0000bc3f,0x0000b04b,0x00009d60,
    },
    { // 6
        0x00009e62,0x0000b14f,0x0000bd43,0x0000c73a,0x0000ce33,0x0000d42d,0x0000d928,0x0000dd23,
        0x0000e120,0x0000e51c,0xe7926c19,0xea9e6116,0xeca55b14,0xeeab5612,0xefaf5210,0xf1b2500e,
        0xf2b54d0d,0xf3b74c0b,0xf4b84a0a,0xf4b94909,0x00004808,0x00004707,0x00004607,0x00004606,
        0x00004606,0x00004506,0x00004505,0x00004505,0x00004505,0xa5714505,0xb7624505,0xc2584505,
        0xca514505,0xd14c4505,0xd7474505,0x0000dc05,0x0000e005,0x0000e405,0x0000e705,0xea936c05,
        0xec9e6105,0xefa55a05,0xf0aa5505,0xf2ad5205,0xf4b04f05,0xf5b34c05,0xf6b44b05,0xf7b64905,
        0xf8b74805,0xf8b84705,0xf9b94605,0xf9b94605,0xfaba4505,0xfaba4505,0xfaba4505,0xfaba4506,
        0xf9ba4506,0xf9ba4506,0xf8b94607,0xf8b94607,0xf7b84708,0xf6b74809,0xf5b6490a,0xf4b44b0b,
        0xf2b24d0d,0xf1af500e,0xefac5310,0xeda75812,0xeaa05f14,0xe7946b17,0x0000e41a,0x0000e11d,
        0x0000dd21,0x0000d826,0x0000d32b,0x0000cd31,0x0000c538,0x0000bc41,0x0000b04d,0x00009d61,
    },
    { // 7
        0x00000000,0x0000fa05,0x0000fa05,0x0000fa05,0x0000fa05,0x0000fa05,0x0000fa05,0x0000fa05,
        0x0000fa05,0x0000fa05,0x0000fa05,0x0000f905,0x0000f7b9,0x0000f4b7,0x0000f2b4,0x0000f0b2,
        0x0000eeb0,0x0000ecae,0x0000eaac,0x0000e8a9,0x0000e6a7,0x0000e4a5,0x0000e1a3,0x0000dfa0,
        0x0000dd9e,0x0000db9c,0x0000d99a,0x0000d798,0x0000d595,0x0000d393,0x0000d191,0x0000ce8f,
        0x0000cc8c,0x0000ca8a,0x0000c888,0x0000c686,0x0000c484,0x0000c281,0x0000c07f,0x0000be7d,
        0x0000bb7b,0x0000b978,0x0000b776,0x0000b574,0x0000b372,0x0000b170,0x0000af6d,0x0000ad6b,
        0x0000ab69,0x0000a867,0x0000a664,0x0000a462,0x0000a260,0x0000a05e,0x00009e5c,0x00009c59,
        0x00009a57,0x00009855,0x00009553,0x00009350,0x0000914e,0x00008f4c,0x00008d4a,0x00008b48,
        0x00008945,0x00008743,0x00008541,0x0000833f,0x0000803c,0x00007e3a,0x00007c38,0x00007a36,
        0x00007834,0x00007631,0x0000742f,0x0000722d,0x0000702b,0x00006d29,0x00006b26,0x00000000,
    },
    { // 8
        0x00009e61,0x0000b24d,0x0000be41,0x0000c837,0x0000cf30,0x0000d52a,0x0000da25,0x0000df20,
        0x0000e31c,0x0000e619,0xe9926d16,0xeb9d6214,0xeda35c12,0xefa85710,0xf0ac530f,0xf2ae510d,
        0xf3b04f0c,0xf3b24d0c,0xf4b34c0b,0xf4b44b0b,0xf4b44b0b,0xf4b54a0b,0xf4b54a0b,0xf4b44b0b,
        0xf3b44b0c,0xf2b34c0d,0xf1b24d0e,0xf0b04f0f,0xeeae5111,0xecac5313,0xeaa85715,0xe8a35c17,
        0xe49d621b,0xe1926d1e,0x0000dd22,0x0000d926,0x0000d42b,0x0000ce31,0x0000c837,0x0000ca35,
        0x0000d22d,0x0000d827,0x0000de21,0x0000e31c,0xe7926d18,0xea9e6115,0xeda65912,0xf0ab540f,
        0xf2af500d,0xf4b24d0b,0xf5b44b0a,0xf7b64908,0xf8b74807,0xf9b84706,0xf9b94606,0xf9ba4506,
        0xfaba4505,0xfaba4505,0xf9ba4506,0xf9b94606,0xf9b84706,0xf8b74807,0xf7b64908,0xf6b44b09,
        0xf5b24d0a,0xf3af500c,0xf1ab540e,0xefa65910,0xec9e6113,0xea926d15,0x0000e619,0x0000e31c,
        0x0000df20,0x0000da25,0x0000d42b,0x0000ce31,0x0000c639,0x0000bd42,0x0000b04f,0x00009d62,
    },
    { // 9
        0x00009e62,0x0000b24f,0x0000be43,0x0000c73a,0x0000ce32,0x0000d42c,0x0000d927,0x0000de22,
        0x0000e21e,0x0000e51b,0xe8946b18,0xeba05f15,0xeda75812,0xefac5310,0xf1af500e,0xf2b24d0d,
        0xf4b44b0b,0xf5b6490a,0xf6b74809,0xf7b84708,0xf8b94607,0xf8b94607,0xf9ba4506,0xf9ba4506,
        0xf9ba4505,0xfaba4505,0xfaba4505,0xfaba4505,0xfab94606,0xfab94606,0xfab84707,0xfab74807,
        0xfab64908,0xfab44b09,0xfab34c0a,0xfab04f0b,0xfaad520d,0xfaaa550f,0xfaa55a10,0xfa9e6113,
        0xfa936c15,0x0000fa18,0x0000fa1b,0x0000fa1f,0x0000fa23,0xfabab828,0xfabab32e,0xfabaae35,
        0xfabaa73d,0xfaba9d48,0xfaba8e5a,0x0000faba,0x0000faba,0x0000faba,0x0000f9ba,0x0000f9b9,
        0x0000f9b9,0x0000f8b9,0x0000f8b8,0x0000f7b7,0xf6b6460b,0xf5b5470b,0xf4b3480c,0xf2b24a0d,
        0xf1af4d0e,0xefad5010,0xeda95411,0xeba45a13,0xe99e6115,0xe6936d18,0x0000e31a,0x0000df1e,
        0x0000dc22,0x0000d726,0x0000d22b,0x0000cc31,0x0000c538,0x0000bc42,0x0000b04e,0x00009d61,
    },
};


enum Sky { Clear, Partly, Cloud, Fog, Rain, Snow, Storm };
inline Sky skyFor(int code) {
    if(code==0||code==1)return Clear;
    if(code==2)return Partly;
    if(code==3)return Cloud;
    if(code==45||code==48)return Fog;
    if(code>=95)return Storm;
    if((code>=71 && code<=77)||code==85||code==86)return Snow;
    return Rain;
}
inline const char* skyLabel(Sky k) {
    switch(k) {
        case Clear: return "ЯСНО";
        case Partly:return "МІНЛИВО";
        case Cloud: return "ХМАРНО";
        case Fog: return "ТУМАН";
        case Rain:return "ДОЩ";
        case Snow:return "СНІГ";
        default:return "ГРОЗА";
    }
}
inline const char* dayName(int k) {
    static const char* const names[]={"НД","ПН","ВТ","СР","ЧТ","ПТ","СБ"};
    return names[bound(k,0,6)];
}
inline const char* monthName(int k) {
    static const char* const names[]={"СІЧ","ЛЮТ","БЕР","КВІ","ТРА","ЧЕР","ЛИП","СЕР","ВЕР","ЖОВ","ЛИС","ГРУ"};
    return names[bound(k,1,12)-1];
}
struct View {
    const FaceData& f;
    Theme p;
    Panel::detail::Line* l;
    int y;
    int mins, daylight;
    bool night;
    Sky sky;
    char date[24]={}, wind[8]={}, humidity[8]={};
    explicit View(const FaceData& data):f(data),p(theme(f.palette)),l(nullptr),y(0),
        mins(f.hour*60+f.minute),daylight(f.weather&&f.sunrise>=0&&f.sunset<1440&&f.sunset>f.sunrise?f.sunset-f.sunrise:0),
        night(f.validTime&&daylight&&(mins<f.sunrise||mins>=f.sunset)),sky(skyFor(f.code)) {
        if(f.validTime) {
            snprintf(date,sizeof date,"%s  %02d %s",dayName(f.weekday),bound(f.day,1,31),monthName(f.month));
        }else{
            strcpy(date,"НЕМАЄ ЧАСУ");
        }
        if(f.weather){
            snprintf(wind,sizeof wind,"%d",bound(f.wind,0,999));
            snprintf(humidity,sizeof humidity,"%d%%",bound(f.humidity,0,100));
        }
    }

    void box(int x,int top,int w,int h,Color c) { l->box(x,top,w,h,c); }
    void disk(int x,int cy,int r,Color c) {
        const int dy=y-cy;
        if(dy < -r || dy > r)return;
        const int d=root(r*r+r/2-dy*dy);
        l->run(x-d,2*d+1,c);
    }
    void rect(int x,int top,int w,int h,int r,Color c) {
        if(y<top || y>=top+h || w<=0)return;
        if(2*r>w)r=w/2;
        const int dy=(y-top<h/2?top+r-1-y:y-(top+h-r));
        const int pad=dy>0?r-root(r*r-dy*dy):0;
        l->run(x+pad,w-pad-pad,c);
    }
    void edge(int x,Color color,int opacity) {
        if(unsigned(x)<240 && opacity>0) {
            const Color back=__builtin_bswap16(l->row[x]);
            l->row[x]=__builtin_bswap16(mix(back,color,unsigned(opacity)));
        }
    }
    void span(int a,int b,Color c) { // interval in sixteenths of a pixel
        if(a>=b)return;
        if((a>>4)==(b>>4)){edge(a>>4,c,b-a);return;}
        if(a&15)edge(a>>4,c,16-(a&15));
        const int x=(a+15)>>4;
        l->run(x,(b>>4)-x,c);
        if(b&15)edge(b>>4,c,b&15);
    }
    void stroke(int x0,int y0,int x1,int y1,int r,Color c) {
        int a=x1-x0,b=y1-y0;
        int lo=b>0?y0:y1,hi=b>0?y1:y0;
        if(y<lo-r||y>hi+r)return;
        if(!b){l->run((a>0?x0:x1)-r,(a>0?a:-a)+2*r+1,c);return;}
        const int len=root(a*a+b*b);
        const int px=(2*r+1)*8*b/len, py=-(2*r+1)*8*a/len;
        int vx[4]={16*x0+px,16*x1+px,16*x1-px,16*x0-px};
        int vy[4]={16*y0+py,16*y1+py,16*y1-py,16*y0-py};
        int left=8192,right=-8192,scan=16*y;
        for(int i=0,j=3;i<4;j=i++)if((vy[i]>scan)!=(vy[j]>scan)) {
            int xx=vx[i]+(vx[j]-vx[i])*(scan-vy[i])/(vy[j]-vy[i])+8;
            if(xx<left)left=xx;
            if(xx>right)right=xx;
        }
        span(left,right,c);
        disk(x0,y0,r,c);
        disk(x1,y1,r,c);
    }
    void text(int x,int top,const char *s,int scale,Color c) {
        if(y<top||y>=top+7*scale)return;
        const int row=(y-top)/scale;
        while(*s) {
            const int bits=glyphRow(s,row);
            for(int k=0;k<5;k++)if(bits&(16>>k))l->run(x+scale*k,scale,c);
            x+=6*scale;
        }
    }
    void center(int x,int top,const char* s,int scale,Color c) {
        if(y>=top&&y<top+7*scale)text(x-widthOf(s,scale)/2,top,s,scale,c);
    }
    void right(int end,int top,const char* s,int scale,Color c) {
        if(y>=top&&y<top+7*scale)text(end-widthOf(s,scale),top,s,scale,c);
    }
    void digit(int x,int top,int w,int h,int n,Color c) {
        if(y<top||y>=top+h)return;
        if(n<0||n>9){rect(x+w/6,top+h*9/20,w*2/3,h/10,1,c);return;}
        const int id=((2*(y-top)+1)*40)/h;
        unsigned v=pgm_read_dword(&nums[n][id]);
        for(;v;v>>=16) {
            const int a=16*x+((v&255)*w*16+127)/255;
            const int b=16*x+(((v>>8)&255)*w*16+127)/255;
            span(a,b,c);
        }
    }
    void pair(int x,int top,int w,int h,int gap,int n,Color c) {
        digit(x,top,w,h,n>=0?n/10:-1,c);
        digit(x+w+gap,top,w,h,n>=0?n%10:-1,c);
    }
    void temp(int cx,int top,int h,int value,Color c,Color back) {
        if(y<top||y>=top+h)return;
        const int n=bound(value,-99,99),mag=n<0?-n:n;
        const int w=(h*3+2)/5,g=1+h/21,r=(h+4)/8;
        const int sign=n==0?0:w*3/4+g;
        const int total=sign+(mag>9?w+g:0)+w+g+2*r;
        int x=cx-total/2;
        if(sign){
            const int m=sign-g, cy=top+h/2,th=h/20;
            box(x,cy-th,m,2*th+1,c);
            if(n>0)box(x+(m/2)-th,cy-m/2,2*th+1,m,c);
            x+=sign;
        }
        if(mag>9){digit(x,top,w,h,mag/10,c);x+=w+g;}
        digit(x,top,w,h,mag%10,c);
        disk(x+w+g+r,top+r,r,c);
        disk(x+w+g+r,top+r,r-1-h/28,back);
    }

    void sun(int x,int cy,int r,Color back,bool moon=false) {
        if(y<cy-2*r||y>cy+2*r)return;
        if(moon){
            disk(x,cy,r+r/3,p.sun);
            disk(x+r*2/3,cy-r*2/3,r,back);
            disk(x+r,cy-r,1,p.text);
            disk(x+r/2,cy-r/3,1,p.muted);
            return;
        }
        for(int i=0;i<60;i+=5) {
            const int a=r+4,b=r+r/2+3;
            stroke(x+radial(a,i),cy-radial(a,i+15),x+radial(b,i),cy-radial(b,i+15),r>9?1:0,p.sun);
        }
        disk(x,cy,r,p.sun);
    }
    void icon(int x,int cy,Sky kind,int u,Color back) {
        if(y<cy-21*u||y>cy+21*u)return;
        if(kind==Clear){sun(x,cy,u*10,back,night);return;}
        int base=cy+(kind==Partly?6*u:kind==Cloud?2*u:-4*u);
        if(kind==Partly) sun(x-7*u,base-10*u,7*u,back,night);
        const Color cloud=mix(p.text,p.accent,3);
        disk(x-11*u,base,u*6,cloud);
        disk(x+1*u,base-3*u,9*u,cloud);
        disk(x+11*u,base+u,5*u,cloud);
        box(x-11*u,base-3*u,22*u,9*u+1,cloud);
        if(kind==Fog){
            rect(x-14*u,base+9*u,29*u,2*u,u,p.muted);
            rect(x-9*u,base+14*u,22*u,2*u,u,p.accent);
        }else if(kind==Rain||kind==Snow){
            for(int i=-1;i<=1;i++){
                int at=x+i*10*u;
                if(kind==Rain)stroke(at+u,base+10*u,at-2*u,base+16*u,u,p.accent);
                else{
                    stroke(at,base+10*u,at,base+16*u,u-1,p.accent);
                    stroke(at-3*u,base+11*u,at+3*u,base+15*u,u-1,p.accent);
                    stroke(at+3*u,base+11*u,at-3*u,base+15*u,u-1,p.accent);
                }
            }
        }else if(kind==Storm){
            stroke(x+2*u,base+9*u,x-4*u,base+14*u,u,p.sun);
            stroke(x-4*u,base+14*u,x+3*u,base+14*u,u,p.sun);
            stroke(x+3*u,base+14*u,x-2*u,base+20*u,u,p.sun);
        }
    }
    void header(const char* label) {
        text(14,15,label,2,p.accent);
        if(!f.validTime)right(226,15,"--:--",2,p.text);
        else {
            const int x=f.seconds?140:174;
            pair(x,13,10,18,2,f.hour,p.text);
            disk(x+25,18,1,p.muted);disk(x+25,26,1,p.muted);
            pair(x+30,13,10,18,2,f.minute,p.text);
            if(f.seconds){
                disk(x+55,18,1,p.muted);disk(x+55,26,1,p.muted);
                pair(x+60,13,10,18,2,f.second,p.muted);
            }
        }
        box(14,41,212,1,p.card);
    }
    void unavailable(bool sunFace) {
        if(sunFace)sun(120,98,22,p.bg);
        else icon(120,99,Partly,2,p.bg);
        center(120,157,"НЕМАЄ ДАНИХ",2,p.text);
        center(120,189,"ПЕРЕВІРТЕ ПАНЕЛЬ",1,p.muted);
    }
    void digital() {
        text(15,16,date,2,p.text);
        const bool seconds=f.seconds&&f.validTime;
        if(seconds) {
            pair(191,10,15,25,3,f.second,p.accent);
            disk(182,17,2,p.accent);disk(182,28,2,p.accent);
            rect(15,44,210,4,2,p.card);
            rect(15,44,4+f.second*206/59,4,2,p.accent);
        }else box(15,44,210,2,p.card);
        pair(13,63,45,79,4,f.validTime?f.hour:-1,p.text);
        pair(133,63,45,79,4,f.validTime?f.minute:-1,p.accent);
        disk(120,87,5,p.muted);disk(120,119,5,p.muted);
        if(f.weather){
            rect(11,163,218,66,15,p.card);
            icon(38,196,sky,1,p.card);
            center(101,188-(f.stale?7:0),skyLabel(sky),2,p.text);
            if(f.stale)center(100,203,"ДАВНІ ДАНІ",1,p.sun);
            temp(182,179,33,f.temp,p.accent,p.card);
        }else{
            box(15,195,50,2,p.card);box(175,195,50,2,p.card);
            if(f.validTime){
                pair(77,181,18,30,3,f.year/100,p.muted);
                pair(123,181,18,30,3,f.year%100,p.muted);
            }else center(120,189,"--",2,p.muted);
        }
    }
    void hand(int twelfths,int len,int tail,int thickness,Color color) {
        int k=twelfths/12,w=twelfths%12;
        int dx=trig(k)*(12-w)+trig(k+1)*w;
        int dy=-trig(k+15)*(12-w)-trig(k+16)*w;
        stroke(120-dx*tail/12288,120-dy*tail/12288,120+dx*len/12288,120+dy*len/12288,thickness,color);
    }
    void analog() {
        disk(120,120,116,p.card);
        disk(120,120,114,p.bg);
        for(int i=0;i<60;i++) {
            int cy=120-radial(106,i+15);
            if(y<cy-12||y>cy+12)continue;
            if(i%5==0) {
                const bool key=i%15==0;
                const int r=key?95:99;
                stroke(120+radial(r,i),120-radial(r,i+15),120+radial(107,i),120-radial(107,i+15),
                       key?2:1,key?p.accent:p.text);
            }else disk(120+radial(106,i),cy,1,p.muted);
        }
        pair(106,35,13,21,2,12,p.text);
        digit(189,109,13,21,3,p.text);
        digit(114,185,13,21,6,p.text);
        digit(39,109,13,21,9,p.text);
        if(!f.validTime){
            center(120,115,"--:--",2,p.muted);
            return;
        }
        // Put the date in the opposite half when a hand would cover it.
        const int ht=(f.hour%12)*5+f.minute/12, mt=f.minute;
        const bool south=(ht>=22&&ht<=38)||(mt>=22&&mt<=38);
        const bool north=ht<=8||ht>=52||mt<=8||mt>=52;
        const int top=south&&!north?69:145;
        rect(86,top,68,27,8,p.card);
        text(91,top+6,dayName(f.weekday),2,p.muted);
        pair(121,top+5,11,17,2,f.day,p.text);
        hand((f.hour%12)*60+f.minute,56,10,4,p.text);
        hand(f.minute*12+(f.seconds?f.second/5:0),83,12,3,p.accent);
        if(f.seconds) {
            hand(f.second*12,91,19,0,p.sun);
            disk(120+radial(91,f.second),120-radial(91,f.second+15),3,p.sun);
        }
        disk(120,120,7,p.bg);
        disk(120,120,4,f.seconds?p.sun:p.accent);
    }
    void weather() {
        header("ПОГОДА");
        if(!f.weather){unavailable(false);return;}
        icon(52,81,sky,2,p.bg);
        if(f.stale)center(52,124,"ДАВНІ ДАНІ",1,p.sun);
        else center(52,120,skyLabel(sky),2,p.muted);
        temp(164,50,54,f.temp,p.text,p.bg);
        text(108,119,"ВІДЧУТНО",1,p.muted);
        temp(195,113,19,f.feels,p.accent,p.bg);
        temp(36,143,21,f.low,p.muted,p.bg);
        temp(203,143,21,f.high,p.sun,p.bg);
        if(y>=145&&y<=161) {
            const int d=f.high-f.low;
            const int dx=d>0?(bound(f.temp,f.low,f.high)-f.low)*102/d:51;
            rect(65,151,110,5,2,p.card);
            rect(65,151,5+dx,5,2,p.accent);
            disk(69+dx,153,6,p.bg);
            disk(69+dx,153,4,p.text);
        }
        rect(10,175,105,55,13,p.card);
        rect(125,175,105,55,13,p.card);
        center(63,185,"ВОЛОГІСТЬ",1,p.muted);
        center(178,185,"ВІТЕР",1,p.muted);
        center(64,204,humidity,2,p.accent);
        const int windX=179-(widthOf(wind,2)+35)/2;
        text(windX,204,wind,2,p.text);
        text(windX+widthOf(wind,2)+6,211,"КМ/Г",1,p.muted);
    }
    void hhm(int x,int top,int value,Color c) {
        pair(x-32,top,12,20,2,value/60,c);
        pair(x+6,top,12,20,2,value%60,c);
        disk(x,top+6,1,c);disk(x,top+14,1,c);
    }
    static int altitude(int x) {return 60+(x*x*65+4608)/9216;}
    void sunlight() {
        header("СОНЦЕ");
        if(!daylight){unavailable(true);return;}
        int done=f.validTime?(mins-f.sunrise)*192/daylight:0;
        if(y>=60&&y<125){
            const int row=y-60;
            const int dx=root((row+1)*9216/65);
            l->run(120-dx,dx*2+1,mix(p.bg,p.sun,1+row/27));
        }
        if(y>=58&&y<125){
            for(int x=-96;x<=96;x++){
                const int top=altitude(x);
                if(y<top-1||y>top+1)continue;
                if(x+96<=done)l->run(120+x,1,p.sun);
                else if(((x+96)%7)<3)l->run(120+x,1,p.muted);
            }
        }
        if(night){
            sun(120,86,11,p.bg,true);
            disk(86,81,1,p.text);disk(149,73,1,p.text);disk(151,97,1,p.muted);
        }else if(f.validTime){
            const int dx=bound(done,0,192)-96;
            disk(120+dx,altitude(dx),13,p.bg);
            disk(120+dx,altitude(dx),9,p.sun);
        }
        box(12,125,216,2,p.muted);
        disk(24,126,3,p.sun);disk(216,126,3,p.sun);
        center(52,136,"СХІД",1,p.muted);center(188,136,"ЗАХІД",1,p.muted);
        hhm(52,149,f.sunrise,p.text);
        hhm(188,149,f.sunset,p.text);
        rect(11,182,218,47,12,p.card);
        text(24,202,"ТРИВАЛІСТЬ ДНЯ",1,p.accent);
        hhm(182,195,daylight,p.text);
        if(f.stale)center(120,107,"ДАВНІ ДАНІ",1,p.text);
    }
    void flip() {
        center(120,22,date,2,p.text);
        for(int i=0;i<2;i++){
            const int x=8+i*117;
            const Color back=y<117?mix(p.card,p.text,1):p.card;
            rect(x,55,107,124,14,back);
            pair(x+8,77,44,80,3,f.validTime?(i?f.minute:f.hour):-1,i?p.accent:p.text);
            box(x,116,107,3,p.bg);
            rect(x,110,5,15,2,p.bg);
            rect(x+102,110,5,15,2,p.bg);
        }
        if(f.seconds&&f.validTime) {
            pair(104,194,15,25,2,f.second,p.text);
            rect(18,205,68,4,2,p.card);rect(154,205,68,4,2,p.card);
            const int n=1+f.second*135/59;
            rect(18,205,n<68?n:68,4,2,p.accent);
            if(n>68)rect(154,205,n-68,4,2,p.accent);
        }else if(f.validTime){
            pair(88,198,13,21,3,f.year/100,p.muted);
            pair(123,198,13,21,3,f.year%100,p.muted);
        }
    }
    void render(Panel::detail::Line& line) {
        l=&line; y=line.y;
        l->run(0,240,p.bg);
        switch(f.face) {
            case 1:analog();break;
            case 2:weather();break;
            case 3:sunlight();break;
            case 4:flip();break;
            default:digital();break;
        }
    }
};
} // namespace art

inline void draw(const FaceData& f) {
    art::View view(f);
    Panel::detail::paint([&](Panel::detail::Line& line) { view.render(line); });
}
} // namespace Faces
