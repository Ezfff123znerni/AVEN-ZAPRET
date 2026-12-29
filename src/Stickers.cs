using System;
using System.IO;
using System.IO.Compression;
using System.Text;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Win32;

namespace Aven {
static class StickerPack {
    const int Size=320, Frames=16;
    static readonly byte[] Png={137,80,78,71,13,10,26,10};
    static readonly string[] Emotions={"wink","love","star","sleep","cool","shock","think","party"};
    static void Number(Stream stream,int n) {
        stream.WriteByte((byte)(n>>24));stream.WriteByte((byte)(n>>16));stream.WriteByte((byte)(n>>8));stream.WriteByte((byte)n);
    }
    static int ReadInt(byte[] png,int p){return (png[p]<<24)|(png[p+1]<<16)|(png[p+2]<<8)|png[p+3];}
    static byte[] Numbers(params int[] values){
        using(var m=new MemoryStream()){foreach(var n in values)Number(m,n);return m.ToArray();}
    }
    static readonly uint[] Table=Enumerable.Range(0,256).Select(i=>{
        uint value=(uint)i;
        for(int k=0;k<8;k++)value=(value>>1)^((value&1)==1?0xEDB88320u:0);
        return value;
    }).ToArray();
    // APNG uses the standard PNG chunk length and CRC for each frame.
    static void Block(Stream stream,string type,params byte[][] data){
        Number(stream,data.Sum(x=>x.Length));uint crc=0xFFFFFFFFu;
        foreach(byte[] part in new[]{Encoding.ASCII.GetBytes(type)}.Concat(data)){
            stream.Write(part,0,part.Length);
            foreach(byte b in part)crc=Table[(crc^b)&255]^(crc>>8);
        }
        Number(stream,unchecked((int)(crc^0xFFFFFFFFu)));
    }
    static byte[] Render(int hat,int hue,bool on,string mood,int i){
        var f=new Flame{Hat=hat,Hue=hue,Green=on?1:0,Happy=1};
        double t=i/(double)Frames,theta=t*2*Math.PI;
        f.React(mood);f.Time=t*1.6;
        f.Lean=.51*Math.Sin(theta);
        f.GazeX=.45*Math.Cos(theta);f.GazeY=-.28*Math.Sin(theta);
        if(mood=="sleep"){f.Time=t/.46;f.Rest=1;}
        if(mood=="love"||mood=="party"||mood=="wink"||mood=="star")f.Hop=.7*Math.Pow(Math.Sin(theta),2);
        if(mood=="think")f.Happy=0;
        var scene=new DrawingVisual();
        using(var dc=scene.RenderOpen()){
            dc.PushTransform(new TranslateTransform(Size*.5,Size*.5));
            dc.PushTransform(new ScaleTransform(.93,.93));
            dc.PushTransform(new TranslateTransform(-Size*.5,-Size*.5));
            f.Paint(dc,Size,Size,false,true);
            dc.Pop();dc.Pop();dc.Pop();
        }
        var bmp=new RenderTargetBitmap(Size,Size,96,96,PixelFormats.Pbgra32);
        bmp.Render(scene);
        var encoder=new PngBitmapEncoder();encoder.Frames.Add(BitmapFrame.Create(bmp));
        using(var m=new MemoryStream()){encoder.Save(m);return m.ToArray();}
    }
    internal static void Animated(Stream dst,byte[][] frames,byte fps=10) {
        dst.Write(Png,0,Png.Length);int seq=0;
        for(int f=0;f<frames.Length;f++){
            var frame=frames[f];
            if(f==0){
                var header=new byte[13];Buffer.BlockCopy(frame,16,header,0,13);
                Data.Check(header[9]==6&&header[8]==8,"Ожидался PNG с альфа-каналом.");
                Block(dst,"IHDR",header);Block(dst,"acTL",Numbers(frames.Length,0));
            }
            Block(dst,"fcTL",Numbers(seq++,Size,Size,0,0),new byte[]{0,1,0,fps,0,0});
            for(int p=8;p<frame.Length;){
                int len=ReadInt(frame,p);
                if(Encoding.ASCII.GetString(frame,p+4,4)=="IDAT"){
                    var compressed=new byte[len];Buffer.BlockCopy(frame,p+8,compressed,0,len);
                    if(f==0)Block(dst,"IDAT",compressed);
                    else Block(dst,"fdAT",Numbers(seq++),compressed);
                }
                p+=len+12;
            }
        }
        Block(dst,"IEND");
    }
    static byte[] Create(int hat,int hue,bool on){
        using(var m=new MemoryStream()){
            using(var zip=new ZipArchive(m,ZipArchiveMode.Create,true)){
                foreach(string mood in Emotions){
                    var frames=Enumerable.Range(0,Frames).Select(i=>Render(hat,hue,on,mood,i)).ToArray();
                    var pic=frames[3];
                    using(var s=zip.CreateEntry("PNG/aven-"+mood+".png").Open())s.Write(pic,0,pic.Length);
                    using(var s=zip.CreateEntry("APNG/aven-"+mood+".png").Open())Animated(s,frames);
                }
            }
            return m.ToArray();
        }
    }
    public static Task<byte[]> Make(int hat,int hue,bool on){
        var result=new TaskCompletionSource<byte[]>(TaskCreationOptions.RunContinuationsAsynchronously);
        var worker=new Thread(()=>{
            try{result.SetResult(Create(hat,hue,on));}
            catch(Exception e){result.SetException(e);}
            finally{Dispatcher.CurrentDispatcher.InvokeShutdown();}
        }){IsBackground=true,Name="AVEN Stickers"};
        worker.SetApartmentState(ApartmentState.STA);worker.Start();return result.Task;
    }
}
partial class Main {
    bool savingStickers;
    async void ExportStickers(){
        if(savingStickers)return;
        var dialog=new SaveFileDialog{Title="Сохранить стикеры",DefaultExt=".zip",Filter="ZIP (*.zip)|*.zip",FileName="AVEN-Stickers.zip",OverwritePrompt=true,AddExtension=true};
        if(dialog.ShowDialog(this)!=true)return;
        savingStickers=true;
        try{
            Data.Check(Path.GetExtension(dialog.FileName).Equals(".zip",StringComparison.OrdinalIgnoreCase),"Выберите файл .zip.");
            Notify("Собираю восемь реакций в PNG и APNG…");
            var pack=await StickerPack.Make(prefs.Hat,prefs.Hue,Running);
            Data.Write(dialog.FileName,pack);
            Notify("Стикеры сохранены. В архиве 8 картинок и 8 анимаций.");Celebrate();
        }catch(Exception e){Notify("Не удалось сохранить стикеры. "+e.Message,true);}
        finally{savingStickers=false;}
    }
}
}

