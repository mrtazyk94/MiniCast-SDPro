#pragma once
#include <stdint.h>
#include <string.h>

// Fixed RAM, no flash writes. A session is identified by its id AND sender address.
// Manual selection never fails over to somebody else.
class Sources {
 public:
  enum { Limit=10, Lifetime=15000 };
  struct Entry {
    char id[17], kind[8], name[49];
    uint32_t addr, last;
  };
 private:
  Entry items[Limit]={};
  char activeId[17]={};
  enum Policy { Automatic, Manual, Paused } policy=Automatic;
  Entry *locate(const char *id) {
    if (!id[0]) return nullptr;
    for(auto &p:items) if (!strcmp(p.id,id))return &p;
    return nullptr;
  }
  static bool labelOk(const char *s) {
    size_t n=strlen(s);
    if(!n||n>48)return false;
    bool visible=false;
    for(size_t i=0;i<n;){
      unsigned char a=s[i++];
      if(a<32||a==127)return false;
      if(a!=' ')visible=true;
      if(a<128)continue;
      if(a<194||a>244)return false;
      size_t tails=a<=223?1:a<=239?2:3;
      if(i+tails>n)return false;
      unsigned char b=s[i];
      if((a==224&&b<160)||(a==237&&b>=160)||(a==240&&b<144)||(a==244&&b>=144))return false;
      for(size_t j=0;j<tails;j++)if((s[i++]&192)!=128)return false;
    }
    return visible;
  }
 public:
  static bool validId(const char *s) {
    if(!s||strlen(s)!=16)return false;
    for(int i=0;i<16;i++)if(!((s[i]>='a'&&s[i]<='f')||(s[i]>='0'&&s[i]<='9')))return false;
    return true;
  }
  const Entry& at(int i) const {return items[i];}
  const char *mode() const {return policy==Automatic?"auto":policy==Manual?"manual":"pause";}
  const char *active() const {return activeId;}
  void reset(){
    memset(items,0,sizeof items);
    policy=Automatic;
    activeId[0]=0;
  }
  void sweep(uint32_t now){
    for(auto &p:items)if(p.id[0] && uint32_t(now-p.last)>=Lifetime) p.id[0]=0;
    if(policy==Automatic&&!locate(activeId)){
      activeId[0]=0;
      for(const auto &p:items)if(p.id[0]){strcpy(activeId,p.id);break;}
    }
  }
  int announce(char* text,uint32_t ip,uint32_t now) {
    sweep(now);
    char *type=strchr(text,'\n'); if(!type)return 400;
    *type++=0;
    char *name=strchr(type,'\n');if(!name)return 400;
    *name++=0;
    if(!validId(text)||!labelOk(name)||
       (strcmp(type,"pc")&&strcmp(type,"web")&&strcmp(type,"android")))return 400;
    Entry *e=locate(text);
    if(e && (e->addr!=ip||strcmp(e->kind,type)))return 409;
    if(!e)for(auto &p:items)if(!p.id[0]){e=&p;break;}
    if(!e)return 503;
    strcpy(e->id,text);
    strcpy(e->kind,type);
    strcpy(e->name,name);
    e->addr=ip;e->last=now;
    if(policy==Automatic&&!activeId[0])strcpy(activeId,e->id);
    return 200;
  }
  bool choose(const char *id,uint32_t now) {
    sweep(now);
    if(!strcmp(id,"pause")){policy=Paused;activeId[0]=0;return true;}
    if(!strcmp(id,"auto")){
      policy=Automatic;sweep(now);return true;
    }
    if(!validId(id)||!locate(id))return false;
    policy=Manual;strcpy(activeId,id);return true;
  }
  bool allowed(const char *id, uint32_t ip,uint32_t now) {
    sweep(now);
    Entry *p=locate(id);
    return p&&p->addr==ip&&policy!=Paused&&!strcmp(id,activeId);
  }
  bool frame(const char*id,uint32_t ip,uint32_t now){
    if(!allowed(id,ip,now))return false;
    locate(id)->last=now; return true;
  }
  void leave(const char *id,uint32_t ip,uint32_t now){
    Entry *p=locate(id);
    if(p&&p->addr==ip)p->id[0]=0;
    sweep(now);
  }
};
