#pragma once
#include <Arduino.h>
#include <time.h>
#include <sys/time.h>
#include <coredecls.h>
#include <TZ.h>
#include "DialSettings.h"
#include "Online.h"
#include "Faces.h"
#include "MixFace.h"

namespace ClockApp {
inline bool due(uint32_t when) {return int32_t(millis()-when)>=0;}
constexpr uint32_t WEATHER_INTERVAL=20u*60*1000;
constexpr uint32_t LOST_FRAME_MS=15000;
enum class Screen { Address, Dial, Frame };
static Screen screen=Screen::Address;
static Memory::Store store;
static bool ntp=false, tried=false, hasForecast=false, online=false, dirty=true;
static uint32_t lastNtp=0, nextWeather=0, lastNetwork=0, lastFrame=0, revealUntil=0;
static uint32_t rotationStart=0, draws=0, lastDrawAt=0;
static time_t painted=0;
static int activeFace=0;
static Forecast::Data forecast;
static Online::Error error=Online::Error::None;
static int legacyMinutes=-1;
static uint32_t legacyStart=0;
inline bool validTime(time_t t){return t>=1704067200&&uint64_t(t)<4102444800ULL;}
inline const char* boolean(bool v){return v?"true":"false";}
inline int offset(const tm& local){return local.tm_isdst>0?10800:7200;}
inline void init(){
  store.load();
  activeFace=store.data.face;
  setTZ(TZ_Europe_Kiev);
  settimeofday_cb([](bool synced){
    if(synced&&validTime(time(nullptr))){
      ntp=true;lastNtp=millis();dirty=true;
    }
  });
  Panel::brightness(store.data.brightness);
}
inline void localNetwork(bool connected){
  online=connected;
  if(connected){
    configTime(TZ_Europe_Kiev,"time.cloudflare.com","time.google.com","pool.ntp.org");
    if(!hasForecast)nextWeather=millis()+3500;
  }
}
inline void address(bool lan,bool requested=false){
  screen=Screen::Address;dirty=true;revealUntil=millis()+(requested?60000:20000);
  if(!lan)online=false;
}
inline void show(){
  screen=Screen::Dial;dirty=true;
  rotationStart=millis();activeFace=store.data.face;
}
inline void received(){screen=Screen::Frame;lastFrame=millis();dirty=true;}
inline void legacy(int minutes) {
  legacyMinutes=minutes;legacyStart=millis();show();
}
inline bool setFromPhone(uint32_t epoch){
  if(!validTime(time_t(epoch)))return false;
  if(ntp&&millis()-lastNtp<6u*3600*1000&&validTime(time(nullptr)))return true;
  timeval tv={};tv.tv_sec=time_t(epoch);
  if(settimeofday(&tv,nullptr)!=0)return false;
  ntp=false;dirty=true;return true;
}
inline bool configure(const Style& next){
  const Style &old=store.data;
  bool reset=old.enabled!=next.enabled||old.lat!=next.lat||old.lon!=next.lon;
  if(!store.save(next))return false;
  if(reset){
    forecast=Forecast::Data{};hasForecast=false;tried=false;
    nextWeather=millis()+2500;error=Online::Error::None;
    // Changing a setting in a tight loop must not cause a burst of network calls.
    if(lastNetwork&&millis()-lastNetwork<30000)nextWeather=lastNetwork+30000;
  }
  show();return true;
}
inline void updated(){
  tried=true;hasForecast=true;dirty=true;error=Online::Error::None;
  nextWeather=millis()+WEATHER_INTERVAL;
}
inline bool fromPhone(const char* json){
  const time_t t=time(nullptr);
  if(!store.data.enabled||!validTime(t)||!Forecast::decode(json,uint32_t(t),forecast))return false;
  updated();return true;
}
inline int localMinute(uint32_t stamp,const tm& today){
  if(!stamp)return 0;
  time_t instant=stamp;tm t={};
  if(!localtime_r(&instant,&t)||t.tm_year!=today.tm_year||t.tm_yday!=today.tm_yday)return 0;
  return t.tm_hour*60+t.tm_min;
}
inline uint32_t age(time_t t){
  return hasForecast&&validTime(t)&&uint32_t(t)>forecast.measured?uint32_t(t)-forecast.measured:0;
}
inline void populate(FaceData& f,time_t t,tm& local){
  f.face=activeFace;f.palette=store.data.palette;f.seconds=store.data.seconds;
  f.validTime=validTime(t)&&localtime_r(&t,&local);
  if(f.validTime){
    f.hour=local.tm_hour;f.minute=local.tm_min;f.second=local.tm_sec;f.weekday=local.tm_wday;
    f.day=local.tm_mday;f.month=local.tm_mon+1;f.year=local.tm_year+1900;
  }
  f.weather=f.validTime&&store.data.enabled&&hasForecast&&age(t)<6*3600&&forecast.measured<=uint32_t(t)+1800;
  f.stale=f.weather&&(age(t)>3600||error!=Online::Error::None);
  if(f.weather){
    f.temp=forecast.temp;f.feels=forecast.feels;f.humidity=forecast.humidity;
    f.wind=forecast.wind;f.low=forecast.low;f.high=forecast.high;f.code=forecast.code;
    f.sunrise=localMinute(forecast.dawn,local);f.sunset=localMinute(forecast.dusk,local);
    if(!f.sunrise||f.sunset<=f.sunrise)f.sunrise=f.sunset=0;
  }
}
inline void describe(char* out,size_t cap,const char* mode,int brightness){
  const Style &s=store.data;time_t t=time(nullptr);
  FaceData f;tm local={};populate(f,t,local);
  char lat[16],lon[16];Online::coord(lat,sizeof lat,s.lat);Online::coord(lon,sizeof lon,s.lon);
  const char* status=!s.enabled?"off":error!=Online::Error::None?"error":f.weather?"ok":tried&&online?"updating":"waiting";
  const char* page=screen==Screen::Address?"address":screen==Screen::Frame?"frame":"dial";
  snprintf_P(out,cap,PSTR(
    "{\"face\":%d,\"palette\":%d,\"seconds\":%s,\"rotation\":%d,\"brightness\":%d,"
    "\"enabled\":%s,\"lat\":%s,\"lon\":%s,\"mode\":\"%s\",\"time\":%lu,\"offset\":%d,"
    "\"weather\":%s,\"stale\":%s,\"age\":%lu,\"temp\":%d,\"feels\":%d,\"humidity\":%d,\"wind\":%d,"
    "\"low\":%d,\"high\":%d,\"code\":%d,\"sunrise\":%d,\"sunset\":%d,"
    "\"sync\":\"%s\",\"status\":\"%s\",\"activeFace\":%d,\"screen\":\"%s\",\"draws\":%lu,"
    "\"weatherError\":%u,\"storage\":%s,\"custom\":%s}"),
    int(s.face),int(s.palette),boolean(s.seconds),int(s.rotation),brightness,boolean(s.enabled),lat,lon,mode,
    f.validTime?(unsigned long)t:0UL,offset(local),boolean(f.weather),boolean(f.stale),(unsigned long)age(t),
    f.temp,f.feels,f.humidity,f.wind,f.low,f.high,f.code,f.sunrise,f.sunset,
    !f.validTime?"waiting":ntp?"ntp":"phone",status,activeFace,page,(unsigned long)draws,
    unsigned(error),boolean(store.safe),boolean(store.board.enabled));
}
// Only called between completed HTTP requests. The frame buffer is reused
// for the bounded forecast document. Never start TLS while streaming frames.
inline void tick(bool lan,bool joining,bool canFetch,char* scratch,size_t capacity){
  if(joining)return;
  const uint32_t ms=millis();
  if(ntp&&ms-lastNtp>24u*3600*1000)ntp=false;
  if(screen==Screen::Frame){
    if(ms-lastFrame<LOST_FRAME_MS)return;
    show();
  }
  if(screen==Screen::Address){
    if(!lan||!due(revealUntil))return;
    if(!store.board.enabled&&!validTime(time(nullptr))&&legacyMinutes<0)return;
    show();
  }
  if(!store.board.enabled&&store.data.rotation&&ms-rotationStart>=uint32_t(store.data.rotation)*1000){
    activeFace=(activeFace+1)%5;
    if((activeFace==2||activeFace==3)&&(!store.data.enabled||!hasForecast||age(time(nullptr))>=21600))activeFace=4;
    rotationStart=ms;dirty=true;
  }
  const time_t t=time(nullptr);
  bool seconds=store.board.enabled?store.board.seconds():store.data.seconds;
  if(dirty||((seconds?t!=painted:t/60!=painted/60)&&ms-lastDrawAt>=150)){
    FaceData f;tm local={};populate(f,t,local);
    if(store.board.enabled)MixFace::draw(store.board,f);
    else if(!f.validTime&&legacyMinutes>=0){
      int clock=(legacyMinutes+(ms-legacyStart)/60000)%1440;
      Panel::clockFace(clock/60,clock%60);
    }else Faces::draw(f);
    painted=t;dirty=false;lastDrawAt=ms;draws++;
  }
  if(canFetch&&lan&&online&&store.data.enabled&&validTime(t)&&due(nextWeather)){
    lastNetwork=millis();
    error=Online::fetch(store.data.lat,store.data.lon,scratch,capacity,forecast);
    if(error==Online::Error::None)updated();
    else{nextWeather=millis()+(tried?300000:60000);tried=true;dirty=true;}
  }
}
} // namespace ClockApp
