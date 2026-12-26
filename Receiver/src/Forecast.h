#pragma once
#include <stdint.h>
#include <math.h>
#include <stdlib.h>
#include <string.h>
#include <time.h>

// Only read named numeric fields from the two flat objects requested by the clock.
// Never substitute zero for a missing observation. Accept one day, not a series.
namespace Forecast {
struct Data {
  int temp=0,feels=0,humidity=0,wind=0,low=0,high=0,code=0;
  uint32_t measured=0,dawn=0,dusk=0;
};
inline const char* ws(const char*p){
  while(*p==' '||*p=='\n'||*p=='\t'||*p=='\r')++p;
  return p;
}
struct Object {
  const char* begin=nullptr;
  const char* end=nullptr;
  bool open(const char* p,const char* key){
    p=strstr(p,key);
    if(!p||*(p=ws(p+strlen(key)))!=':')return false;
    if(*(p=ws(p+1))!='{')return false;
    begin=p+1;
    end=strchr(begin,'}');
    return end&&end>begin;
  }
  bool get(const char* key,double lo,double hi,double& out,bool array)const{
    const char*p=strstr(begin,key);
    if(!p||p>=end||*(p=ws(p+strlen(key)))!=':')return false;
    p=ws(p+1);
    if(array){if(*p!='[')return false;p=ws(p+1);}
    if(*p!='-'&&(*p<'0'||*p>'9'))return false;
    char *tail=nullptr;
    double val=strtod(p,&tail);
    if(tail==p||tail>end||!isfinite(val)||val<lo||val>hi)return false;
    p=ws(tail);
    if(array){if(*p!=']')return false;p=ws(p+1);}
    if(p!=end&&*p!=',')return false;
    out=val;
    return true;
  }
  bool number(const char* key,int lo,int hi,int &x,bool array=false)const{
    double n=0;
    if(!get(key,lo,hi,n,array))return false;
    x=int(n+(n>=0?0.5:-0.5));return true;
  }
  bool stamp(const char* key,uint32_t& t,bool array=true)const{
    double val=0;
    if(!get(key,1609459200.,4102444800.,val,array))return false;
    t=uint32_t(val);return true;
  }
};
inline bool decode(const char* json,uint32_t now,Data& dest){
  if(!json||*ws(json)!='{')return false;
  const char*tail=json+strlen(json);
  while(tail>json&&strchr(" \n\r\t",tail[-1]))--tail;
  if(tail-json<4||tail[-1]!='}')return false;
  Object c,d;
  Data n;
  if(!c.open(json,"\"current\"")||!d.open(json,"\"daily\"")||c.end>=tail-1||d.end>=tail-1||
    !c.stamp("\"time\"",n.measured,false)||n.measured>now+1800||now>n.measured+7200||
    !c.number("\"temperature_2m\"",-95,65,n.temp)||
    !c.number("\"apparent_temperature\"",-120,99,n.feels)||
    !c.number("\"relative_humidity_2m\"",0,100,n.humidity)||
    !c.number("\"wind_speed_10m\"",0,500,n.wind)||
    !c.number("\"weather_code\"",0,99,n.code)||
    !d.number("\"temperature_2m_min\"",-95,65,n.low,true)||
    !d.number("\"temperature_2m_max\"",-95,65,n.high,true)||n.low>n.high)return false;
  if(!d.stamp("\"sunrise\"",n.dawn)||!d.stamp("\"sunset\"",n.dusk)||
     n.dusk<=n.dawn||n.dusk-n.dawn>86400||now>n.dusk+86400||n.dawn>now+86400){
    n.dawn=n.dusk=0;
  }
  dest=n;
  return true;
}
}
