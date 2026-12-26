package ua.minicast;

import android.content.ContentResolver;
import android.graphics.*;
import android.net.Uri;
import java.io.IOException;

/** One content URI granted by Android. No storage permission and no persisted URI. */
final class Gallery {
    static Bitmap decode(ContentResolver resolver,Uri uri) throws IOException {
        if (uri==null || !"content".equals(uri.getScheme())) throw new IOException();
        ImageDecoder.Source input=ImageDecoder.createSource(resolver,uri);
        return ImageDecoder.decodeBitmap(input,new ImageDecoder.OnHeaderDecodedListener() {
            @Override public void onHeaderDecoded(ImageDecoder d,ImageDecoder.ImageInfo info,ImageDecoder.Source s) {
                int w=info.getSize().getWidth(),h=info.getSize().getHeight();
                if (w<=0||h<=0||(long)w*h>150000000L) throw new IllegalArgumentException();
                int n=Math.max(w,h);
                if(n>960) d.setTargetSize(Math.max(1,(int)(960L*w/n)),Math.max(1,(int)(960L*h/n)));
                d.setAllocator(ImageDecoder.ALLOCATOR_SOFTWARE);
                d.setTargetColorSpace(ColorSpace.get(ColorSpace.Named.SRGB));
            }
        });
    }
    static Bitmap preview(Bitmap source,boolean crop) {
        Bitmap out=Bitmap.createBitmap(240,240,Bitmap.Config.ARGB_8888);
        Canvas c=new Canvas(out);
        c.drawColor(Color.BLACK);
        float w=source.getWidth(),h=source.getHeight();
        float scale=240/(crop?Math.min(w,h):Math.max(w,h));
        float x=(240-w*scale)/2,y=(240-h*scale)/2;
        c.drawBitmap(source,null,new RectF(x,y,240-x,240-y),new Paint(Paint.FILTER_BITMAP_FLAG));
        return out;
    }
    static byte[] encode(Bitmap displayed) {
        int[] pixels=new int[240*240];
        displayed.getPixels(pixels,0,240,0,0,240,240);
        byte[] frame=new byte[ScreenPixels.SIZE];
        ScreenPixels.packArgb(pixels,frame);
        return frame;
    }
}
