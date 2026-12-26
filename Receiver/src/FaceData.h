#pragma once
struct FaceData {
  int face=0,palette=0,hour=0,minute=0,second=0,day=1,month=1,year=2026,weekday=0;
  int temp=0,feels=0,humidity=0,wind=0,low=0,high=0,code=0,sunrise=0,sunset=0;
  bool validTime=false,weather=false,stale=false,seconds=true;
};
