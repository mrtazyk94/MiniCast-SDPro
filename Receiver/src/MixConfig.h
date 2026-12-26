#pragma once
#include <stdint.h>
#include <string.h>
#include <stdio.h>

// One standalone page. The wire order is stable across the firmware and both
// native clients. 0..13 and 16 are PC readings, never stored sensor values.
struct MixCell {
  uint32_t color=0;
  uint8_t key=0,x=0,y=0,w=0,h=0,style=0;
  uint8_t reserved[2]={};
};
struct MixConfig {
  uint32_t background=0;
  uint8_t count=0,enabled=0;
  uint8_t reserved[2]={};
  MixCell tiles[16];
  static constexpr size_t MaxBytes=8+16*14;
  bool valid() const {
    if(enabled>1||count>16||(!count&&enabled)||background>0xffffff)return false;
    uint16_t occupied=0;
    for(unsigned i=0;i<count;i++){
      const auto& t=tiles[i];
      if(t.key>=28||t.x>=4||t.y>=4||!t.w||!t.h||t.x+t.w>4||t.y+t.h>4||
        t.color>0xffffff||t.style>2)return false;
      for(int r=t.y;r<t.y+t.h;r++){
        uint16_t bits=uint16_t(((1u<<t.w)-1u)<<(4*r+t.x));
        if(bits&occupied)return false;
        occupied|=bits;
      }
    }
    return true;
  }
  static bool hex6(const char* p,uint32_t& n){
    n=0;
    for(unsigned i=0;i<6;i++){
      char c=p[i];
      if(c>='0'&&c<='9') n=(n<<4)|(c-'0');
      else if(c>='A'&&c<='F') n=(n<<4)|(c-'A'+10);
      else return false;
    }
    return true;
  }
  // 1,RRGGBB,kkxywhsRRGGBB,...  (kk = decimal key index).
  bool parse(const char* s){
    if(!s)return false;
    const size_t n=strlen(s);
    if(n<22||n>MaxBytes||(n-8)%14||s[0]!='1'||s[1]!=',')return false;
    MixConfig next{};
    if(!hex6(s+2,next.background))return false;
    next.enabled=1;
    for(size_t i=8;i<n;i+=14){
      const char* p=s+i;
      if(*p!=',')return false;
      for(int j=1;j<=7;j++)if(p[j]<'0'||p[j]>'9')return false;
      auto& cell=next.tiles[next.count++];
      cell.key=(p[1]-'0')*10+p[2]-'0';
      cell.x=p[3]-'0';cell.y=p[4]-'0';cell.w=p[5]-'0';cell.h=p[6]-'0';cell.style=p[7]-'0';
      if(!hex6(p+8,cell.color))return false;
    }
    if(!next.valid())return false;
    *this=next;return true;
  }
  // An empty device returns "none". Turning a page off retains the last draft.
  bool encode(char* dst,size_t cap) const {
    if(!valid()||cap<(count ? 9u+14u*count : 5u))return false;
    if(!count){memcpy(dst,"none",5);return true;}
    if(snprintf(dst,cap,"1,%06lX",(unsigned long)background)!=8)return false;
    for(unsigned i=0;i<count;i++){
      const auto& t=tiles[i];
      size_t off=8u+14u*i;
      if(snprintf(dst+off,cap-off,",%02d%d%d%d%d%d%06lX",int(t.key),int(t.x),int(t.y),
          int(t.w),int(t.h),int(t.style),(unsigned long)t.color)!=14)return false;
    }
    return true;
  }
  bool seconds() const {
    for(unsigned i=0;i<count;i++)if(tiles[i].key==14||tiles[i].key==18)return true;
    return false;
  }
};
static_assert(sizeof(MixConfig)==200,"Fixed flash record size");
