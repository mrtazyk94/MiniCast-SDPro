package ua.minicast;

/** LCD coordinates and color treatment mirrored from Windows/DashboardArt.cs. */
final class PcArt {
    static final int SIDE=240;
    static final int[][][] AREAS={
            {{5,2,230,37},{5,40,114,63},{121,40,114,63},{5,104,230,44},{5,148,230,44},{5,192,230,44}},
            {{5,5,112,74},{123,5,112,74},{5,83,112,74},{123,83,112,74},{5,161,112,74},{123,161,112,74}},
            {{5,5,230,98},{5,108,112,60},{123,108,112,60},{5,173,74,62},{83,173,74,62},{161,173,74,62}},
            {{3,4,78,114},{81,4,78,114},{159,4,78,114},{3,122,78,114},{81,122,78,114},{159,122,78,114}},
            {{6,5,228,71},{6,81,111,59},{123,81,111,59},{6,144,228,30},{6,175,228,30},{6,206,228,30}}
    };
    static int hit(int style,float x,float y) {
        int[][] areas=AREAS[style];
        for(int i=0;i<areas.length;i++){
            int[] box=areas[i];
            if(x>=box[0]&&y>=box[1]&&x<box[0]+box[2]&&y<box[1]+box[3])return i;
        }
        return -1;
    }
    static int opaque(int rgb){return rgb|0xff000000;}
    static int mix(int a,int b,int percent){
        int rgb=0;
        for(int shift=0;shift<=16;shift+=8){
            int l=(a>>>shift)&255,r=(b>>>shift)&255;
            rgb|=(l+(r-l)*percent/100)<<shift;
        }
        return rgb;
    }
    private static double linear(int value){
        int c=value&255;
        return c<11?c/3294.6:Math.pow((c/255.0+.055)/1.055,2.4);
    }
    static double luma(int rgb){
        return .2126*linear(rgb>>>16)+.7152*linear(rgb>>>8)+.0722*linear(rgb);
    }
    static int ink(int rgb){return luma(rgb)<.179?0xffffff:0;}
    static int accent(int surface,int chosen){
        int contrast=ink(surface);
        double base=luma(surface)+.05;
        for(int i=0;i<100;i+=5){
            int c=mix(chosen,contrast,i);
            double level=luma(c)+.05;
            if(Math.max(level,base)/Math.min(level,base)>=4.4)return c;
        }
        return contrast;
    }
}
