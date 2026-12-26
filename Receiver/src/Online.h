#pragma once
#include <ESP8266WiFi.h>
#include <WiFiClientSecureBearSSL.h>
#include <time.h>
#include "Roots.h"
#include "Forecast.h"

namespace Online {
enum class Error : uint8_t { None, Heap, Connect, Http, Read, Format };
static const char serverName[]="api.open-meteo.com";
static const char requestSuffix[] PROGMEM =
  "&current=temperature_2m,relative_humidity_2m,apparent_temperature,weather_code,wind_speed_10m"
  "&daily=temperature_2m_max,temperature_2m_min,sunrise,sunset&timezone=Europe%2FKyiv"
  "&forecast_days=1&timeformat=unixtime HTTP/1.0\r\nHost: api.open-meteo.com\r\n"
  "Accept: application/json\r\nUser-Agent: MiniCast/0.3\r\nConnection: close\r\n\r\n";
inline void coord(char* dst,size_t size,int32_t scaled){
  long magnitude=labs(long(scaled));
  snprintf(dst,size,"%s%ld.%05ld",scaled<0?"-":"",magnitude/100000,magnitude%100000);
}
inline bool receive(BearSSL::WiFiClientSecure& net,char* body,size_t cap) {
  // HTTP/1.0: the remote endpoint closes the connection. No gzip, no redirects.
  uint32_t start=millis(),last=start;
  char line[160];size_t at=0,used=0,total=0;int bytes=-1;
  bool status=true,headers=true;
  while(millis()-start<7500&&millis()-last<3200){
    const int available=net.available();
    if(available<=0){
      if(!net.connected())break;
      delay(2);continue;
    }
    if(!headers){
      if(used+1>=cap)return false;
      int n=net.read((uint8_t*)body+used,cap-1-used);
      if(n<0)return false;
      if(n)last=millis();
      used+=n;
      if(bytes>=0&&int(used)>=bytes)break;
      yield();continue;
    }
    const int c=net.read();
    if(c<0)continue;
    if(++total>4096)return false;
    last=millis();
    if(c=='\r')continue;
    if(c!='\n'){
      if(!c)return false;
      if(at<sizeof(line)-1)line[at++]=char(c);
      continue;
    }
    line[at]=0;
    if(status){
      if(strncmp(line,"HTTP/1.",7)||at<12||strncmp(line+8," 200",4))return false;
      status=false;
    }else if(!at)headers=false;
    else if(!strncasecmp(line,"Content-Length:",15)){
      bytes=atoi(line+15);
      if(bytes<=0||bytes>=int(cap))return false;
    }else if(!strncasecmp(line,"Transfer-Encoding:",18)||!strncasecmp(line,"Content-Encoding:",17))return false;
    at=0;
  }
  body[used]=0;
  return !headers&&used>0&&(bytes<0||used==size_t(bytes));
}
inline Error fetch(int32_t lat,int32_t lon,char* scratch,size_t cap,Forecast::Data& data) {
  if(ESP.getFreeHeap()<33280||ESP.getMaxFreeBlockSize()<18500)return Error::Heap;
  BearSSL::X509List trust(kRoots);
  if(!trust.getCount())return Error::Heap;
  BearSSL::WiFiClientSecure net;
  if(ESP.getFreeHeap()<23552||ESP.getMaxFreeBlockSize()<17300)return Error::Heap;
  net.setTrustAnchors(&trust);
  net.setX509Time(time(nullptr));
  net.setBufferSizes(16384,512);
  net.setTimeout(7000);
  if(!net.connect(serverName,443))return Error::Connect;
  char a[16],b[16];
  coord(a,sizeof a,lat);coord(b,sizeof b,lon);
  net.printf("GET /v1/forecast?latitude=%s&longitude=%s",a,b);
  net.print(FPSTR(requestSuffix));
  if(!receive(net,scratch,cap)){net.stop();return Error::Read;}
  net.stop();
  return Forecast::decode(scratch,uint32_t(time(nullptr)),data)?Error::None:Error::Format;
}
}
