#include <stdio.h>
#include <stdint.h>
#include <string.h>
#include <stdlib.h>
#define require(x) do { if (!(x)) { fprintf(stderr,"Failed at line %d: %s\n",__LINE__,#x); exit(1); } } while(0)
struct Flash {
  uint8_t contents[8192]={};
  bool cut=false;
  unsigned writes=0,size=470000;
  uint32_t getSketchSize(){return size;}
  uint32_t getFlashChipRealSize(){return 4194304;}
  bool flashRead(unsigned address,uint32_t* data,size_t n){
    require(address==0x85000||address==0x86000);
    // Convert the flash address to an offset before forming the array pointer.
    memcpy(data,contents+(address-0x85000),n);return true;
  }
  bool flashEraseSector(unsigned sector){
    require(sector==133||sector==134);
    memset(contents+(sector-133)*4096,0xff,4096);writes++;return true;
  }
  bool flashWrite(unsigned address,uint32_t* data,size_t n){
    require(address==0x85000||address==0x86000);
    memcpy(contents+(address-0x85000),data,cut?n/2:n);return !cut;
  }
} ESP;
#include "../src/DialSettings.h"
#include "../src/SetupIdentity.h"
#include "../src/Forecast.h"
#include "../src/Sources.h"
int main(int argc,char** argv){
  char ap[16]={},pass[9]={};
  uint8_t saved[32]="MiniCast-00A0FE",key[64]="12345678";
  SetupIdentity::make(ap,pass,0xA0FE,saved,15,key,123);
  require(!strcmp(ap,"MiniCast-00A0FE")&&!strcmp(pass,"12345678"));
  SetupIdentity::make(ap,pass,0xA0FE,saved,0,key,123);
  require(!strcmp(pass,"00000123"));
  SetupIdentity::make(ap,pass,0xA0FD,saved,15,key,34567891);
  require(!strcmp(ap,"MiniCast-00A0FD")&&!strcmp(pass,"34567891"));
  key[3]='x';
  SetupIdentity::make(ap,pass,0xA0FE,saved,15,key,87654321);
  require(!strcmp(pass,"87654321"));
  puts("PASS setup identity, Wi-Fi password generation and saved profile isolation");
  Memory::Store store;store.load();
  require(store.safe&&store.slot==-1&&store.data.lat==4942298);
  Style s;
  require(!s.parse("5,0,0,0,50,1,4990000,2550000"));
  require(!s.parse("1,0,0,0,50,1,9999999,2550000"));
  require(!s.parse("1,0,1,0,50,1,4990000,0,0"));
  require(!s.parse("1,0,1,0,50,1,4990000,"));
  require(s.parse("3,1,1,30,70,1,4942298,2698713")&&store.save(s));
  require(store.save(s)&&ESP.writes==1);
  ESP.cut=true;
  s.face=4;require(!store.save(s));
  Memory::Store after;after.load();require(after.data.face==3);
  ESP.cut=false;require(after.save(s));
  Memory::Store reboot;reboot.load();require(reboot.data.face==4);
  PcStyle pc;
  for(int l=-1;l<=4;l++)for(int a=-1;a<=1;a++){
    char csv[16];snprintf(csv,sizeof csv,"%d,%d",l,a);
    require(pc.parse(csv)&&pc.layout==l&&pc.game==a);
  }
  const char* badPc[]={"",",","1","1,","0,2","-2,0","5,1","4,01","-0,0","1,1,0"," 1,1","0,1\n"};
  for(const char* csv:badPc)require(!pc.parse(csv)&&pc.layout==4&&pc.game==1);
  require(reboot.save(reboot.data,pc));
  unsigned before=ESP.writes;
  require(reboot.save(reboot.data,pc)&&ESP.writes==before);
  s.face=2;require(reboot.save(s));Memory::Store loadPc;loadPc.load();
  require(loadPc.pc.layout==4&&loadPc.pc.game==1&&loadPc.data.face==2);
  ESP.cut=true;require(pc.parse("0,0")&&!loadPc.save(s,pc));
  Memory::Store powerLoss;powerLoss.load();ESP.cut=false;
  require(powerLoss.pc.layout==4&&powerLoss.pc.game==1&&powerLoss.data.face==2);
  Memory::LegacyRecord old{};old.magic=Memory::LegacyMagic;old.data=s;old.generation=99;
  old.check=Memory::checksum(old);memcpy(ESP.contents,&old,sizeof old);
  Memory::Store upgraded;upgraded.load();
  require(upgraded.generation==99&&upgraded.data.face==2&&upgraded.pc.layout==-1&&upgraded.pc.game==-1);
  require(upgraded.save(upgraded.data,pc));
  Memory::Store latest;latest.load();
  require(latest.generation==100&&latest.pc.layout==0&&latest.pc.game==0&&latest.data.face==2);
  puts("PASS PC layouts, input validation, deduplication, interrupted writes and legacy migration");
  Memory::PcRecord previous{};
  previous.magic=Memory::PcMagic;previous.generation=101;previous.data=s;previous.pc.layout=3;
  previous.check=Memory::checksum(previous);memcpy(ESP.contents,&previous,sizeof previous);
  Memory::Store current;current.load();
  require(current.generation==101&&current.pc.layout==3&&!current.board.enabled&&!current.board.count);
  MixConfig grid{};
  char wire[MixConfig::MaxBytes+1];
  require(grid.encode(wire,sizeof wire)&&!strcmp(wire,"none"));
  const char* first="1,0A1521,1400311BAFFEA,15301108ED3FF,200122078CEFF,162122281F4C3";
  require(grid.parse(first)&&grid.enabled&&grid.count==4&&grid.seconds());
  require(grid.tiles[3].key==16&&grid.tiles[3].x==2&&grid.tiles[3].y==1&&grid.tiles[3].style==2);
  require(grid.encode(wire,sizeof wire)&&!strcmp(wire,first));
  const char* invalidBoards[]={"","1,AAAABB","1,00g000,1400311BAFFEA","1,000000,2800311BAFFEA",
       "1,000000,1430311BAFFEA","1,000000,1400319BAFFEA","1,000000,1400011BAFFEA",
       "1,000000,1400311BAFFEA,1600110FFFFFF","1,000000,1400311BAFFEA,"};
  for(auto input:invalidBoards){
    require(!grid.parse(input)&&grid.encode(wire,sizeof wire)&&!strcmp(wire,first));
  }
  require(current.save(current.data,current.pc,grid));
  unsigned once=ESP.writes;
  require(current.save(current.data,current.pc,grid)&&ESP.writes==once);
  grid.enabled=0;
  ESP.cut=true;require(!current.save(current.data,current.pc,grid));ESP.cut=false;
  Memory::Store recovered;recovered.load();
  require(recovered.pc.layout==3&&recovered.board.enabled&&recovered.board.count==4);
  require(recovered.save(recovered.data,recovered.pc,grid));
  Memory::Store disabled;disabled.load();
  require(!disabled.board.enabled&&disabled.board.encode(wire,sizeof wire)&&!strcmp(wire,first));
  strcpy(wire,"1,000000");
  for(int i=0;i<16;i++)sprintf(wire+8+14*i,",%02d%d%d110FFFFFF",i,i%4,i/4);
  require(grid.parse(wire)&&grid.valid()&&grid.count==16&&strlen(wire)==MixConfig::MaxBytes);
  require(!grid.encode(wire,MixConfig::MaxBytes)&&grid.encode(wire,sizeof wire));
  puts("PASS 0.3.2 migration, 16 cells, exact lengths, overlap, save, disable and interrupted writes");
  ESP.size=0x86000;Memory::Store bad;bad.load();require(!bad.safe&&!bad.save(s));
  puts("PASS settings validation, simulated power cut, reload, wear and flash bounds");
  Forecast::Data data;
  char sample[]="{\"current\":{\"time\":1798014600,\"temperature_2m\":-4.8,\"relative_humidity_2m\":95,\"apparent_temperature\":-6.7,\"weather_code\":71,\"wind_speed_10m\":1.5},\"daily\":{\"temperature_2m_max\":[2.5],\"temperature_2m_min\":[-7.3],\"sunrise\":[1798005957],\"sunset\":[1798035367]}}";
  require(Forecast::decode(sample,1798014650,data));
  require(data.wind==2&&data.temp==-5&&data.feels==-7&&data.dawn==1798005957&&data.code==71&&data.low==-7);
  require(!Forecast::decode(sample,1798090000,data));
  require(!Forecast::decode("{}",1798014650,data));
  char* v=strstr(sample,"-4.8");memcpy(v,"null",4);
  require(!Forecast::decode(sample,1798014650,data)&&data.temp==-5);
  if(argc>1){
    FILE* file=fopen(argv[1],"rb");require(file);
    char buf[1920]={};size_t n=fread(buf,1,sizeof(buf)-1,file);fclose(file);require(n>0&&n<sizeof(buf)-1);
    Forecast::Object current;require(current.open(buf,"\"current\""));
    uint32_t now;require(current.stamp("\"time\"",now,false));
    require(Forecast::decode(buf,now,data));
    printf("PASS live forecast fixture: t=%d RH=%d wind=%d low=%d high=%d\n",data.temp,data.humidity,data.wind,data.low,data.high);
  }
  puts("PASS temperature rounding, invalid records, stale observations and forecast retention");
  return 0;
}
