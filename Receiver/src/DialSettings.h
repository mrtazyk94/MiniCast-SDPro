#pragma once
#include <stdint.h>
#include <stddef.h>
#include <string.h>
#include <stdlib.h>
#include "MixConfig.h"

struct Style {
  int32_t face=0, palette=0, seconds=1, rotation=30, brightness=65, enabled=1;
  int32_t lat=4942298,lon=2698713;
  bool valid() const {
    return face>=0&&face<5&&palette>=0&&palette<4&&seconds>=0&&seconds<=1&&
      (rotation==0||rotation==10||rotation==15||rotation==30||rotation==60||rotation==300)&&
      brightness>=5&&brightness<=100&&enabled>=0&&enabled<=1&&
      lat>=-9000000&&lat<=9000000&&lon>=-18000000&&lon<=18000000;
  }
  bool parse(const char* csv) {
    Style next;
    int32_t* ptrs[]={&next.face,&next.palette,&next.seconds,&next.rotation,&next.brightness,&next.enabled,&next.lat,&next.lon};
    for(size_t i=0;i<8;i++){
      const char* p=csv;
      if(*p=='-')++p;
      if(*p<'0'||*p>'9')return false;
      const char *begin=p;
      while(*p>='0'&&*p<='9')++p;
      if(p-begin>8||*p!=(i==7?'\0':','))return false;
      *ptrs[i]=strtol(csv,nullptr,10);
      csv=p+1;
    }
    if(!next.valid())return false;
    *this=next;
    return true;
  }
};
static_assert(sizeof(Style)==32,"Unexpected settings layout");
struct PcStyle {
  int32_t layout=-1,game=-1;
  bool valid() const {return layout>=-1&&layout<=4&&game>=-1&&game<=1;}
  bool parse(const char* csv){
    const char* p=csv;
    auto field=[&p]()->int {
      if(p[0]=='-'&&p[1]=='1'){p+=2;return -1;}
      if(*p>='0'&&*p<='9')return *p++-'0';
      return -2;
    };
    PcStyle next;
    next.layout=field();
    if(*p!=',')return false;
    ++p;
    next.game=field();
    if(*p||!next.valid())return false;
    *this=next;
    return true;
  }
};
namespace Memory {
  // Only for the eboot 4M3M layout. App ends below sector 133. The only
  // supported restore payload occupies sectors 136..255 while staged.
  // Two alternating copies, no filesystem, EEPROM or SDK sectors touched.
  static constexpr uint32_t Base=0x85000, Sector=4096;
  static_assert(Base+2*Sector <= 0x100000-((488304+4095)&~4095u),"OTA overlap");
  struct LegacyRecord { uint32_t magic, generation; Style data; uint32_t check; };
  struct PcRecord { uint32_t magic, generation; Style data; PcStyle pc; uint32_t check; };
  struct Record { uint32_t magic, generation; Style data; PcStyle pc; MixConfig board; uint32_t check; };
  static_assert(sizeof(Record)==252&&sizeof(PcRecord)==52&&sizeof(LegacyRecord)==44,"Unexpected record size");
  constexpr uint32_t Magic=0x3544434D,PcMagic=0x3444434D,LegacyMagic=0x3344434D;
  template<class T> inline uint32_t checksum(const T& r){
    uint32_t v=0xffffffff;
    auto bytes=reinterpret_cast<const uint8_t*>(&r);
    for(size_t i=0;i<offsetof(T,check);i++){
      v^=bytes[i];
      for(int j=0;j<8;j++)v=(v>>1)^((v&1)?0xedb88320u:0);
    }
    return ~v;
  }
  inline bool valid(const Record& r){return r.magic==Magic&&r.data.valid()&&r.pc.valid()&&r.board.valid()&&checksum(r)==r.check;}
  struct Store {
    uint32_t generation=0;
    int slot=-1;
    bool safe=false;
    Style data;
    PcStyle pc;
    MixConfig board;
    bool read(int i,Record& r){
      if(!ESP.flashRead(Base+Sector*i,reinterpret_cast<uint32_t*>(&r),sizeof r))return false;
      if(r.magic==LegacyMagic){
        LegacyRecord old;
        if(!ESP.flashRead(Base+Sector*i,reinterpret_cast<uint32_t*>(&old),sizeof old)||old.magic!=LegacyMagic)return false;
        if(!old.data.valid()||checksum(old)!=old.check)return false;
        r.magic=Magic;r.generation=old.generation;r.data=old.data;r.pc=PcStyle{};r.board=MixConfig{};r.check=checksum(r);
      }else if(r.magic==PcMagic){
        PcRecord old{};
        if(!ESP.flashRead(Base+Sector*i,reinterpret_cast<uint32_t*>(&old),sizeof old)||
           old.magic!=PcMagic||checksum(old)!=old.check)return false;
        r.magic=Magic;r.generation=old.generation;r.data=old.data;r.pc=old.pc;r.board=MixConfig{};r.check=checksum(r);
      }
      return valid(r);
    }
    void load(){
      const uint32_t size=ESP.getSketchSize();
      safe=size>=0x1000&&size<=Base&&ESP.getFlashChipRealSize()==4194304;
      if(!safe)return;
      for(int i=0;i<2;i++){
        Record r{};
        if(read(i,r)&&(slot<0||int32_t(r.generation-generation)>0)){
          generation=r.generation;slot=i;data=r.data;pc=r.pc;board=r.board;
        }
      }
    }
    bool save(const Style& style){return save(style,pc);}
    bool save(const Style& style,const PcStyle& next){return save(style,next,board);}
    bool save(const Style& style,const PcStyle& next,const MixConfig& page){
      if(!safe||!style.valid()||!next.valid()||!page.valid())return false;
      if(memcmp(&data,&style,sizeof data)==0&&next.game==pc.game&&next.layout==pc.layout&&
         !memcmp(&board,&page,sizeof board))return true;
      const int i=slot==0?1:0;
      Record n{},test{};
      n.magic=Magic;n.generation=generation+1;n.data=style;n.pc=next;n.board=page;n.check=checksum(n);
      if(!ESP.flashEraseSector(Base/Sector+i)||
         !ESP.flashWrite(Base+Sector*i,reinterpret_cast<uint32_t*>(&n),sizeof n)||
         !read(i,test)||memcmp(&test,&n,sizeof n))return false;
      generation=n.generation;slot=i;data=n.data;pc=n.pc;board=n.board;
      return true;
    }
  };
}
