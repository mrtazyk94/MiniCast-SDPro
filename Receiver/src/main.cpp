// MiniCast for the ESP8266 SD Pro only. No LittleFS/SPIFFS access.
#include <Arduino.h>
#include <ESP8266WiFi.h>
#include <SPI.h>
#include <Updater.h>
#include <bearssl/bearssl_hash.h>
extern "C" {
#include <user_interface.h>
#include <osapi.h>
}
#include "Panel.h"
#include "Page.h"
#include "SetupIdentity.h"
#include "Sources.h"
#include "ClockApp.h"
#include "Discovery.h"

namespace {
constexpr size_t FRAME = 240U * 240U * 2U;
constexpr uint32_t STOCK_SIZE = 488304;
constexpr uint8_t STOCK_SHA[] = {
  0x05,0x8e,0x2e,0xbc,0xb9,0xa3,0x5b,0xc6,0xa8,0xc4,0xe1,0x8a,0x54,0x41,0xa2,0x6a,
  0x88,0xfa,0xe7,0x4d,0x0e,0x76,0x84,0x05,0x3a,0x3b,0xde,0xa4,0x96,0xcf,0x52,0x9b
};
WiFiServer server(80);
Sources sources;
char ap[16], pass[9];
alignas(4) uint8_t buf[1920];  // 4 scanlines
uint8_t level = 65;
bool joining = false, lan = false, reboot = false;
bool newNetwork = false, remembered = false;
uint32_t startedJoin = 0, frames = 0;
bool retrySaved = false;
uint32_t retryAt = 0;

void showAddress(bool requested=false) {
  ClockApp::address(lan,requested);
  const String ip = (lan ? WiFi.localIP() : WiFi.softAPIP()).toString();
  Panel::welcome(lan ? "" : ap, pass, ip.c_str());
}
void accessPoint(bool retry=false) {
  Discovery::stop();
  retrySaved=retry;
  retryAt=millis()+60000;
  sources.reset();
  lan = joining = newNetwork = false;
  if (WiFi.mode(WIFI_AP) && WiFi.softAP(ap, pass)) showAddress();
  else Panel::message("Wi-Fi error", "Restart power");
}

// Use the SDK's own Wi-Fi settings area, leaving the factory album
// and application EEPROM untouched. Only commit after a successful DHCP lease.
bool savedConnection() {
  softap_config marker = {};
  station_config station = {};
  return wifi_softap_get_config_default(&marker) &&
    marker.ssid_len == strlen(ap) &&
    !memcmp(marker.ssid, ap, marker.ssid_len) &&
    wifi_station_get_config_default(&station) && station.ssid[0] && station.password[0];
}
bool saveNetwork() {
  station_config conf = {};
  softap_config local = {};
  if (!wifi_station_get_config(&conf) || !conf.ssid[0] ||
      !wifi_softap_get_config(&local) ||
      local.ssid_len != strlen(ap) ||
      memcmp(local.ssid, ap, local.ssid_len)) return false;
  bool stored = wifi_station_set_config(&conf) && wifi_softap_set_config(&local);
  return stored && savedConnection();
}
void trySaved(){
  station_config last = {};
  if (!wifi_station_get_config_default(&last) || !last.ssid[0] || !last.password[0]) return;
  char name[33]={}, password[65]={};
  memcpy(name,last.ssid,32);
  memcpy(password,last.password,64);
  WiFi.mode(WIFI_AP_STA);
  WiFi.hostname(ap);
  WiFi.begin(name,password);
  memset(password,0,sizeof(password));
  memset(&last,0,sizeof(last));
  joining=true;retrySaved=true;
  startedJoin=millis();
  Panel::message("Joining Wi-Fi", "Setup in 25 s if lost");
}
void wifiTick() {
  if(!lan&&!joining&&retrySaved&&int32_t(millis()-retryAt)>=0){
    retryAt=millis()+60000;
    if(!WiFi.softAPgetStationNum()&&ClockApp::screen==ClockApp::Screen::Address)trySaved();
  }
  if (joining && WiFi.status() == WL_CONNECTED && WiFi.localIP() != IPAddress(0,0,0,0)) {
    if (newNetwork) {
      newNetwork = false;
      remembered = saveNetwork();
      if (WiFi.status() != WL_CONNECTED) { startedJoin = millis(); WiFi.reconnect(); return; }
    }
    if (!WiFi.mode(WIFI_STA)) { WiFi.disconnect(); accessPoint(); return; }
    joining = false;
    lan = true;
    retrySaved = false;
    sources.reset();
    ClockApp::localNetwork(true);
    showAddress();
  } else if (joining && millis() - startedJoin >= 25000) {
    WiFi.disconnect();
    accessPoint(!newNetwork&&remembered);
  } else if (lan && WiFi.status() != WL_CONNECTED) {
    joining = true;
    lan = false;
    startedJoin = millis();
    ClockApp::localNetwork(false);
    Panel::message("Wi-Fi lost", "Reconnecting...");
    WiFi.reconnect();
  }
}

// A single request per connection. Reject ambiguous lengths and chunked bodies.
// Parsing is bounded and does not allocate per line or buffer the image.
struct Request {
  char path[40] = {};
  char source[17] = {};
  bool post = false, control = false, restore = false;
  long length = -1;
};
bool decimal(const char* s) {
  if (!*s) return false;
  for (; *s; ++s) if (*s < '0' || *s > '9') return false;
  return true;
}
bool parse(WiFiClient &client, Request &r) {
  char *line = reinterpret_cast<char*>(buf);
  const uint32_t start = millis();
  size_t used = 0;
  bool first = true;
  for (int n = 0; n < 6144 && millis() - start < 3000;) {
    int c = client.read();
    if (c < 0) {
      if (!client.connected()) return false;
      delay(1);
      continue;
    }
    ++n;
    if (c == '\r') continue;
    if (c != '\n') {
      if (used >= sizeof(buf)-1 || c == 0) return false;
      line[used++] = char(c);
      continue;
    }
    line[used] = 0;
    if (first) {
      first = false;
      r.post = !strncmp(line, "POST ", 5);
      if (!r.post && strncmp(line, "GET ", 4)) return false;
      char *p = line + (r.post ? 5 : 4);
      char *end = strchr(p, ' ');
      if (!end || *p != '/' || size_t(end-p) >= sizeof(r.path)) return false;
      *end = 0;
      strcpy(r.path, p);
    } else if (!used) return true;
    else {
      char *p = strchr(line, ':');
      if (!p) return false;
      *p++ = 0;
      while (*p == ' ' || *p == '\t') ++p;
      if (!strcasecmp(line, "Content-Length")) {
        if (r.length >= 0 || strlen(p) > 7 || !decimal(p)) return false;
        r.length = atol(p);
      } else if (!strcasecmp(line, "Transfer-Encoding")) return false;
      // Only same-origin browser scripts may set a custom header without
      // preflight. It prevents plain web forms from executing commands.
      // This is not authentication. Local clients are trusted by design.
      else if (!strcasecmp(line, "X-MiniCast")) r.control |= !strcmp(p,"1");
      else if (!strcasecmp(line, "X-Pin")) r.control |= strlen(p)==8 && decimal(p);
      else if (!strcasecmp(line,"Origin") && r.post) {
        const String expected=String("http://")+client.localIP().toString();
        if (expected!=p && expected+":80"!=p)return false;
      }
      else if (!strcasecmp(line, "X-Source")) {
        if (r.source[0] || !Sources::validId(p)) return false;
        strcpy(r.source,p);
      }
      else if (!strcasecmp(line, "X-Restore")) r.restore = !strcmp(p, "SDPro-1.0.6");
    }
    used = 0;
  }
  return false;
}

void reply(WiFiClient &client, int code, const char *json = "{}") {
  client.printf("HTTP/1.1 %d %s\r\nConnection: close\r\nCache-Control: no-store\r\n"
                "Content-Type: application/json\r\nContent-Length: %u\r\n\r\n%s",
                code, code == 200 ? "OK" : "Error", unsigned(strlen(json)), json);
}
bool block(WiFiClient &client, size_t len, uint32_t start, uint32_t budget) {
  size_t got = 0;
  uint32_t stamp = millis();
  while (got < len) {
    if (millis()-start > budget || millis()-stamp > 3000) return false;
    int n = client.read(buf + got, len - got);
    if (n <= 0) {
      if (!client.connected() && !client.available()) return false;
      delay(1);
    } else {
      got += n;
      stamp = millis();
    }
  }
  return true;
}
void frame(WiFiClient &client) {
  uint32_t start = millis();
  Panel::startFrame();
  for (size_t pos = 0; pos < FRAME; pos += sizeof(buf)) {
    static_assert(FRAME % sizeof(buf) == 0, "frame must end at a strip boundary");
    if (!block(client, sizeof(buf), start, 12000)) {
      Panel::endFrame();
      ClockApp::received();
      Panel::message("Frame lost", "Retry or restart");
      return reply(client, 408);
    }
    Panel::pixels(buf, sizeof(buf));
    yield();
  }
  Panel::endFrame();
  ++frames;
  ClockApp::received();
  reply(client, 200);
}

// Only the precise stock update supplied with this device profile is allowed.
// Verify SHA-256 BEFORE writing the final chunk and committing via Update.end().
// A failed read or checksum leaves the staging slot incomplete and unbootable.
void restoreStock(WiFiClient &client) {
  if (ESP.getFlashChipRealSize() != 4194304 || ESP.getFreeSketchSpace() < STOCK_SIZE)
    return reply(client, 409);
  if (!Update.begin(STOCK_SIZE, U_FLASH)) return reply(client, 500);
  Panel::message("Restoring", "Keep power on");
  br_sha256_context ctx;
  br_sha256_init(&ctx);
  const uint32_t start = millis();
  size_t left = STOCK_SIZE;
  while (left) {
    size_t n = left < sizeof(buf) ? left : sizeof(buf);
    if (!block(client, n, start, 100000)) break;
    br_sha256_update(&ctx, buf, n);
    if (n == left) {
      uint8_t actual[32];
      br_sha256_out(&ctx, actual);
      if (memcmp(actual, STOCK_SHA, 32) != 0) break;
    }
    if (Update.write(buf, n) != n) break;
    left -= n;
    yield();
  }
  bool committed = Update.end(false);
  if (left || !committed) {
    showAddress();
    return reply(client, 422);
  }
  reboot = true;
  reply(client, 200, "{\"reboot\":true}");
}

void scanWifi(WiFiClient &client) {
  WiFi.mode(WIFI_AP_STA);
  WiFi.disconnect(false);
  int count = WiFi.scanNetworks(false, false);
  if (count < 0) { WiFi.scanDelete(); return reply(client,503); }
  String list;
  if (!list.reserve(3400)) {WiFi.scanDelete();return reply(client,503);}
  list = "{\"networks\":[";
  int included=0;
  for (int i=0; i<count && included<32; ++i) {
    String name=WiFi.SSID(i);
    if (!name.length() || name==ap || name.length()>32) continue;
    bool duplicate=false;
    for (int j=0;j<i;++j) if(WiFi.SSID(j)==name){duplicate=true;break;}
    if(duplicate) continue;
    bool valid=true;
    for(unsigned j=0;j<name.length();++j) if(uint8_t(name[j])<32) valid=false;
    if(!valid) continue;
    if(included++) list+=',';
    list+="{\"ssid\":\"";
    for(unsigned j=0;j<name.length();++j){
      if(name[j]=='\\'||name[j]=='"') list+='\\';
      list+=name[j];
    }
    list+="\",\"rssi\":"; list+=String(WiFi.RSSI(i));list+='}';
  }
  list+="]}";
  WiFi.scanDelete();
  reply(client,200,list.c_str());
}
void reportSources(WiFiClient &client) {
  sources.sweep(millis());
  String out;
  if (!out.reserve(1984)) return reply(client,503);
  out="{\"mode\":\"";out+=sources.mode();out+="\",\"active\":\"";out+=sources.active();
  out+="\",\"sources\":[";
  bool first=true;
  for(int i=0;i<Sources::Limit;i++){
    const auto &p=sources.at(i);
    if(!p.id[0])continue;
    if(!first)out+=',';
    first=false;
    out+="{\"id\":\"";out+=p.id;out+="\",\"kind\":\"";out+=p.kind;out+="\",\"name\":\"";
    for(const char* t=p.name;*t;t++){
      if(*t=='"'||*t=='\\')out+='\\';
      out+=*t;
    }
    out+="\"}";
  }
  out+="]}";
  reply(client,200,out.c_str());
}
void serve(WiFiClient &client) {
  Request r;
  if (!parse(client, r)) return reply(client, 400);
  const char *path = r.path;
  if (!r.post) {
    if (!strcmp(path, "/")) {
      client.printf("HTTP/1.1 200 OK\r\nConnection: close\r\nCache-Control: no-store\r\n"
                    "Content-Type: text/html; charset=utf-8\r\nContent-Encoding: gzip\r\n"
                    "X-Frame-Options: DENY\r\nContent-Length: %u\r\n\r\n", unsigned(sizeof(PAGE)));
      client.write_P(reinterpret_cast<PGM_P>(PAGE), sizeof(PAGE));
      return;
    }
    if (strcmp(path, "/api/info")) return reply(client, 404);
    char info[320];
    snprintf(info, sizeof(info),
      "{\"device\":\"MiniCast\",\"version\":\"0.4.0\",\"pcLayouts\":true,\"boards\":true,\"pinRequired\":false,\"sources\":true,\"faces\":true,\"side\":240,\"mode\":\"%s\","
      "\"brightness\":%u,\"frames\":%lu,\"flash\":%lu,\"saved\":%s,\"unit\":\"%s\"}",
      joining ? "joining" : lan ? "lan" : "ap", unsigned(level),
      (unsigned long)frames, (unsigned long)ESP.getFlashChipRealSize(),remembered?"true":"false",ap);
    return reply(client, 200, info);
  }
  if (!r.control) return reply(client, 403);
  if (joining) return reply(client, 409);
  uint32_t peer = uint32_t(client.remoteIP());
  if (!strcmp(path, "/api/frame")) {
    if (r.length != long(FRAME)) return reply(client, 400);
    if (!sources.frame(r.source,peer,millis())) {
      // A switch can race a frame in flight. Drain it without touching the panel.
      const uint32_t start=millis();
      for(size_t pos=0;pos<FRAME;pos+=sizeof(buf)){
        if(!block(client,sizeof(buf),start,3000))break;
        yield();
      }
      return reply(client,409);
    }
    return frame(client);
  }
  if (!strcmp(path, "/api/restore")) {
    if (lan || !r.restore || r.length != long(STOCK_SIZE)) return reply(client, 403);
    return restoreStock(client);
  }
  const long bound=!strcmp(path,"/api/forecast")?1450:!strcmp(path,"/api/board")?MixConfig::MaxBytes:96;
  if (r.length < 1 || r.length > bound) return reply(client, 400);
  if (!block(client, r.length, millis(), 4000)) return reply(client, 408);
  char *arg = reinterpret_cast<char*>(buf);
  arg[r.length] = 0;
  if (strlen(arg) != size_t(r.length)) return reply(client, 400);
  if(!strcmp(path,"/api/board")){
    auto &settings=ClockApp::store;
    if(strcmp(arg,"get")){
      MixConfig next=settings.board;
      if(!strcmp(arg,"off"))next.enabled=0;
      else if(!strcmp(arg,"on")){
        if(!next.count)return reply(client,409);
        next.enabled=1;
      }else if(!next.parse(arg))return reply(client,400);
      if(!settings.save(settings.data,settings.pc,next))return reply(client,500);
      // Saving a fallback does not interrupt a stream. A separate explicit
      // /api/select pause is used to display this page immediately.
      if(ClockApp::screen==ClockApp::Screen::Dial)ClockApp::show();
    }
    char wire[MixConfig::MaxBytes+1];
    if(!settings.board.encode(wire,sizeof wire))return reply(client,500);
    snprintf(arg,sizeof(buf),"{\"board\":\"%s\",\"enabled\":%s}",wire,settings.board.enabled?"true":"false");
    return reply(client,200,arg);
  }
  if (!strcmp(path,"/api/time")){
    if(r.length!=10||!decimal(arg)||!ClockApp::setFromPhone(strtoul(arg,nullptr,10)))return reply(client,400);
    return reply(client,200);
  }
  if (!strcmp(path,"/api/style")||!strcmp(path,"/api/dial")||!strcmp(path,"/api/forecast")){
    if(!strcmp(path,"/api/style")){
      Style s;
      if(!s.parse(arg))return reply(client,400);
      if(!ClockApp::configure(s))return reply(client,500);
      sources.choose("pause",millis());
      level=s.brightness;
      Panel::brightness(level);
    }else if(!strcmp(path,"/api/forecast")){
      if(!ClockApp::fromPhone(arg))return reply(client,422);
    }else if(strcmp(arg,"1"))return reply(client,400);
    ClockApp::describe(arg,sizeof(buf),sources.mode(),level);
    return reply(client,200,arg);
  }
  const PcStyle& pc=ClockApp::store.pc;
  if (!strcmp(path,"/api/pc")) {
    if(strcmp(arg,"get")){
      PcStyle next;
      if(!next.parse(arg))return reply(client,400);
      if(!ClockApp::store.save(ClockApp::store.data,next))return reply(client,500);
    }
    char json[48];
    snprintf(json,sizeof json,"{\"layout\":%d,\"game\":%d}",int(pc.layout),int(pc.game));
    return reply(client,200,json);
  }
  if (!strcmp(path,"/api/source")) {
    int status=sources.announce(arg,peer,millis());
    if(status!=200)return reply(client,status);
    bool allowed=sources.allowed(arg,peer,millis());
    char json[160];
    snprintf(json,sizeof json,"{\"allowed\":%s,\"mode\":\"%s\",\"active\":\"%s\",\"layout\":%d,\"game\":%d}",allowed?"true":"false",sources.mode(),sources.active(),int(pc.layout),int(pc.game));
    return reply(client,200,json);
  }
  if (!strcmp(path,"/api/sources") && !strcmp(arg,"1"))return reportSources(client);
  if (!strcmp(path,"/api/select")){
    if(!sources.choose(arg,millis()))return reply(client,409);
    if(!strcmp(arg,"pause"))ClockApp::show();
    return reportSources(client);
  }
  if (!strcmp(path,"/api/leave") && Sources::validId(arg)) {
    sources.leave(arg,peer,millis());
    return reply(client,200);
  }
  if (!strcmp(path, "/api/networks") && !lan && !strcmp(arg, "1")) return scanWifi(client);
  if (!strcmp(path, "/api/direct") && lan && !strcmp(arg, "1")) {
    reply(client,200);
    client.flush(500);
    WiFi.disconnect(false);
    accessPoint();
    return;
  }
  if (!strcmp(path, "/api/wifi") && !lan) {
    char *key = strchr(arg, '\n');
    if (!key) return reply(client, 400);
    *key++ = 0;
    if (!*arg || strlen(arg)>32 || strlen(key)<8 || strlen(key)>63 ||
        strchr(key,'\n') || strchr(key,'\r') || strchr(arg,'\r')) return reply(client, 400);
    reply(client, 200);
    client.flush(500);
    Panel::message("Joining Wi-Fi", "Wait up to 25 s");
    WiFi.mode(WIFI_AP_STA);
    WiFi.hostname(ap);
    WiFi.begin(arg, key);
    memset(buf, 0, sizeof(buf));
    startedJoin = millis();
    newNetwork = true;
    joining = true;
    return;
  }
  if (!decimal(arg)) return reply(client, 400);
  if (!strcmp(path, "/api/home") && !strcmp(arg, "1")) {
    sources.choose("pause",millis());
    showAddress(true);
  } else if (!strcmp(path, "/api/brightness") && r.length<=3 && atoi(arg)>=5 && atoi(arg)<=100) {
    level = atoi(arg);
    Panel::brightness(level);
  } else if (!strcmp(path, "/api/clock") && r.length == 4 && atoi(arg)/100 < 24 && atoi(arg)%100 < 60) {
    sources.choose("pause",millis());
    ClockApp::legacy((atoi(arg)/100)*60+atoi(arg)%100);
  } else return reply(client, 400);
  reply(client, 200);
}
} // namespace

void setup() {
  WiFi.persistent(false);
  Panel::begin();
  ClockApp::init();
  level=ClockApp::store.data.brightness;
  WiFi.mode(WIFI_AP);
  // The release image has no compiled-in SSID or password. The ESP8266 SDK
  // persists this AP profile together with the router after a successful join.
  softap_config previous={};
  wifi_softap_get_config_default(&previous);
  SetupIdentity::make(ap,pass,ESP.getChipId(),previous.ssid,previous.ssid_len,
                      previous.password,os_random());
  Discovery::setUnit(ap);
  accessPoint();
  remembered = savedConnection();
  if(remembered)trySaved();
  server.begin();
  server.setNoDelay(true);
}
void loop() {
  wifiTick();
  sources.sweep(millis());
  Discovery::poll(lan,ClockApp::screen!=ClockApp::Screen::Frame);
  WiFiClient client = server.accept();
  if (client) {
    client.setTimeout(4000);
    serve(client);
    client.stop(500);
    if (reboot) { delay(1000); ESP.restart(); }
  }
  ClockApp::tick(lan,joining,!server.hasClient(),reinterpret_cast<char*>(buf),sizeof buf);
  delay(1);
}
