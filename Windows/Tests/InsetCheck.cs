using System;
using System.Drawing;
using System.Collections.Generic;
class InsetCheck {
 static int tests;
 static void Diff(Bitmap a, Bitmap b, Rectangle r) {
    bool any=false;
    for(int y=0;y<240;y++)
        for(int x=0;x<240;x++) {
            if(a.GetPixel(x,y).Equals(b.GetPixel(x,y))) continue;
            if(!r.Contains(x,y)) throw new Exception("Difference outside allowed bounds");
            any=true;
        }
    if(!any && !r.IsEmpty) throw new Exception("No expected difference");
    tests++;
 }
 static DateTime time=new DateTime(2026,12,26,23,59,59);
 static Bitmap Picture(DeskDesign d, double? gpuTemp,int seconds=0) {
    var vals=new Dictionary<string,object> {{"fps",127},{"cpu",32},{"ram",60},{"gpu",93},{"gpuTemp",gpuTemp}};
    return DashboardArt.Render(d,vals,time.AddSeconds(seconds));
 }
 static void Main() {
    var areas=DashboardArt.Areas(4);
    for(int i=0;i<6;i++) {
        var d=DeskDesign.Default(4); d.Swap(4,i);
        using(var warm=Picture(d,80))
        using(var hot=Picture(d,104))
        using(var midnight=Picture(d,80,1))
        using(var absent=Picture(d,null))
        using(var invalid=Picture(d,151)) {
            Diff(warm,hot,areas[i]); Diff(absent,invalid,Rectangle.Empty);
            Diff(warm,absent,areas[i]); Diff(warm,midnight,new Rectangle(145,39,88,32));
        }
        int other=(i+1)%6;
        d.Keys[other]="gpuTemp";
        using(var warm=Picture(d,80))
        using(var hot=Picture(d,104)) Diff(warm,hot,areas[other]);
    }
    for(int i=0;i<4;i++) {
       var d=DeskDesign.Default(i);
       using(var warm=Picture(d,80))
       using(var hot=Picture(d,104)) Diff(warm,hot,DashboardArt.Areas(i)[Array.IndexOf(d.Keys,"gpu")]);
    }
    Console.WriteLine("PASS "+tests+" clock, GPU inset and other layout checks");
 }
}
