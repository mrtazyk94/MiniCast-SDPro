#pragma once
#include <ESP8266WiFi.h>
#include <WiFiUdp.h>

// Local MiniCast service discovery. Neither access code nor any frame data
// is sent through UDP. The web API is intended for a trusted LAN only.
namespace Discovery {
  static WiFiUDP socket;
  static bool bound=false;
  static uint32_t lastReply=0,lastBeacon=0,lastBind=0;
  static const char query[]="MINICAST/1 FIND";
  static char replyText[sizeof("MINICAST/1 HERE ")+15]={};
  inline void setUnit(const char* unit){
    snprintf(replyText,sizeof replyText,"MINICAST/1 HERE %s",unit);
  }
  inline void stop(){
    if(bound)socket.stop();
    bound=false;lastBind=0;
  }
  inline void announce(IPAddress destination,uint16_t port){
    if(!socket.beginPacket(destination,port))return;
    socket.write(reinterpret_cast<const uint8_t*>(replyText),strlen(replyText));
    socket.endPacket();
  }
  inline void poll(bool lan,bool idle){
    if(!lan){stop();return;}
    uint32_t now=millis();
    if(!bound){
      if(lastBind&&now-lastBind<10000)return;
      lastBind=now;bound=socket.begin(4217)!=0;
      if(!bound)return;
    }
    int len=socket.parsePacket();
    if(!len&&(!idle||now-lastBeacon<15000))return;
    uint32_t ip=uint32_t(WiFi.localIP()),mask=uint32_t(WiFi.subnetMask());
    if(!ip||!mask)return;
    uint32_t broadcast=ip|~mask;
    if(len==int(sizeof(query)-1)&&now-lastReply>=140){
      IPAddress peer=socket.remoteIP();
      uint32_t src=uint32_t(peer);
      uint16_t port=socket.remotePort();
      char input[sizeof(query)]={};
      if(src!=ip&&src!=broadcast&&src!=(ip&mask)&&(src&mask)==(ip&mask)&&port>=1024&&
         socket.read(input,sizeof(query)-1)==len&&!memcmp(input,query,sizeof(query)-1)){
        announce(peer,port);lastReply=now;
      }
    }
    if(idle&&now-lastBeacon>=15000){
      lastBeacon=now;
      if(broadcast!=ip)announce(IPAddress(broadcast),4218);
    }
  }
}
