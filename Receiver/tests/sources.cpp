// With a native C++ compiler, build this file as a normal program. Returns the line of the first failed check.
#include "../src/Sources.h"
#define VERIFY(expr) do { if(!(expr)) return __LINE__; } while(false)
int sendHello(Sources &s, const char *msg, uint32_t ip, uint32_t now) {
  char tmp[110]={};
  strcpy(tmp,msg);
  return s.announce(tmp,ip,now);
}
int test() {
  Sources s{};
  const char *a="123456789abcdef1", *b="123456789abcdef2";
  const char *pc="123456789abcdef1\npc\nNOTEBOOK";
  const char *phone="123456789abcdef2\nandroid\nТелефон";
  VERIFY(!s.choose(b,0));
  VERIFY(sendHello(s,pc,1,0)==200);
  VERIFY(sendHello(s,phone,2,1)==200);
  VERIFY(s.frame(a,1,2)&&!s.frame(b,2,3));
  VERIFY(!s.frame(a,2,4)&&sendHello(s,pc,2,5)==409);
  VERIFY(!strcmp(s.at(1).name,"Телефон"));
  VERIFY(sendHello(s,"123456789abcdef2\nweb\nPhone",2,6)==409);
  VERIFY(sendHello(s,"123456789abcdef3\npc\n\xc0\x81",3,6)==400);
  VERIFY(sendHello(s,"123456789abcdef3\npc\n   ",3,6)==400);
  VERIFY(sendHello(s,"123456789abcdef3\npc\nline\nbreak",3,6)==400);
  VERIFY(s.choose(b,7)&&!s.frame(a,1,8)&&s.frame(b,2,9));
  s.leave(b,1,10);
  VERIFY(s.frame(b,2,11));
  s.leave(b,2,12);
  VERIFY(!s.frame(a,1,13)&&!s.frame(b,2,14));
  VERIFY(!strcmp(b,s.active())&&!strcmp("manual",s.mode()));
  VERIFY(sendHello(s,phone,5,15)==200&&s.frame(b,5,16));
  VERIFY(s.choose("pause",17)&&!s.frame(b,5,18));
  VERIFY(s.choose("auto",19)&&s.frame(a,1,20));
  VERIFY(sendHello(s,phone,5,10000)==200);
  VERIFY(!s.frame(b,5,15019)&&s.frame(b,5,15020));
  s.reset();
  VERIFY(!*s.active()&&!s.frame(a,1,15024));
  VERIFY(sendHello(s,pc,1,0xfffffff0u)==200);
  VERIFY(sendHello(s,phone,2,0xfffffff1u)==200);
  VERIFY(s.allowed(a,1,14983)&&s.allowed(b,2,14984));
  s.reset();
  char reg[]="0000000000000000\npc\nTest";
  for(int i=0;i<10;i++){
    reg[15]=char('0'+i);
    VERIFY(sendHello(s,reg,1+i,i)==200);
  }
  VERIFY(sendHello(s,pc,30,55)==503);
  VERIFY(sendHello(s,pc,30,15000)==200);
  VERIFY(!strcmp(s.active(),"0000000000000001"));
  VERIFY(s.choose(a,15001)&&s.frame(a,30,15002));
  return 0;
}
int main() {return test();}
