#pragma once
#include <stdio.h>
#include <string.h>
#include <stdint.h>

namespace SetupIdentity {
// Device ID is public. The 8-digit Wi-Fi password is independently generated.
inline void make(char (&name)[16],char (&password)[9],uint32_t chip,
                 const uint8_t *ssid,uint8_t length,const uint8_t *old,uint32_t randomWord) {
  snprintf(name,sizeof name,"MiniCast-%06lX",static_cast<unsigned long>(chip & 0xffffffu));
  bool reuse=length==15 && memcmp(ssid,name,15)==0 && old[8]==0;
  for(unsigned i=0;reuse && i<8;i++)reuse=old[i]>='0' && old[i]<='9';
  if(reuse)memcpy(password,old,9);
  else snprintf(password,sizeof password,"%08lu",static_cast<unsigned long>(randomWord%100000000u));
}
}
