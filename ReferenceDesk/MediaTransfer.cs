using System.Collections.Specialized;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
namespace ReferenceDesk;
public static class MediaTransfer
{
    public static BitmapSource? ReadImage(IDataObject data)
    {
        if (data.GetDataPresent("PNG"))
        {
            var value = data.GetData("PNG"); using var stream = value is byte[] bytes ? new MemoryStream(bytes) : value is Stream input ? Copy(input) : null;
            if (stream != null) { var decoder = BitmapDecoder.Create(stream, BitmapCreateOptions.IgnoreColorProfile, BitmapCacheOption.OnLoad); var image = decoder.Frames[0]; image.Freeze(); return image; }
        }
        if (data.GetData(DataFormats.Bitmap) is BitmapSource bitmap) return bitmap;
        if (data.GetData(DataFormats.Dib) is Stream dib)
        {
            using var payload=Copy(dib);using var reader=new BinaryReader(payload,System.Text.Encoding.UTF8,true);
            if(payload.Length<40)return null;int header=reader.ReadInt32();payload.Position=14;ushort bits=reader.ReadUInt16();int compression=reader.ReadInt32();payload.Position=32;int colors=reader.ReadInt32();
            int palette=bits<=8?(colors>0?colors:1<<bits)*4:0, masks=header==40&&compression==3?12:0;
            using var bmp=new MemoryStream();using(var writer=new BinaryWriter(bmp,System.Text.Encoding.UTF8,true)){writer.Write((ushort)0x4D42);writer.Write((int)payload.Length+14);writer.Write(0);writer.Write(14+header+palette+masks);payload.Position=0;payload.CopyTo(bmp);}bmp.Position=0;
            var image=BitmapDecoder.Create(bmp,BitmapCreateOptions.IgnoreColorProfile,BitmapCacheOption.OnLoad).Frames[0];image.Freeze();return image;
        }
        return null;
    }
    static MemoryStream Copy(Stream source) { if (source.CanSeek) source.Position = 0; var result = new MemoryStream(); source.CopyTo(result); result.Position = 0; return result; }
    public static Asset SaveImage(LibraryStore store, BitmapSource bitmap, string label)
    {
        var path = NextImagePath(Path.Combine(store.Root,"Images","Generated"),label); WritePng(bitmap,path);
        using var stream=File.OpenRead(path);
        var asset=new Asset {Generated=true,File=Path.GetRelativePath(store.Root,path),Name=Path.GetFileNameWithoutExtension(path),Linked=false,Size=stream.Length,Hash=Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(stream))};
        ColorIndex.Update(store,asset);store.Data.Assets.Add(asset);store.Save();return asset;
    }
    public static void WritePng(BitmapSource image,string path) { var encoder=new PngBitmapEncoder();encoder.Frames.Add(BitmapFrame.Create(image));using var file=File.Create(path);encoder.Save(file); }
    public static string NextImagePath(string folder,string label)
    {
        Directory.CreateDirectory(folder);int number=1;
        foreach(var file in Directory.EnumerateFiles(folder,"*.png"))if(int.TryParse(Path.GetFileName(file).Split('_')[0],out int n))number=Math.Max(number,n+1);
        return Path.Combine(folder,$"{number:000}_{label}.png");
    }
    public static DataObject FileData(LibraryStore store, IEnumerable<Asset> assets)
    {
        var list=assets.DistinctBy(a=>a.Id).Where(a=>File.Exists(store.PathFor(a))).ToList(); var data=new DataObject();data.SetData("ReferenceDesk.Assets",list.Select(a=>a.Id).ToArray());
        var files=new StringCollection();files.AddRange(list.Select(store.PathFor).ToArray());data.SetFileDropList(files); data.SetData("Preferred DropEffect",new MemoryStream(BitConverter.GetBytes(1)));return data;
    }
    public static void CopyImage(BitmapSource image, string file)
        => Clipboard.SetDataObject(ImageData(image,file),true);
    public static DataObject ImageData(BitmapSource image,string file)
    {
        var data=new DataObject();data.SetImage(image);var png=new MemoryStream();var encoder=new PngBitmapEncoder();encoder.Frames.Add(BitmapFrame.Create(image));encoder.Save(png);png.Position=0;data.SetData("PNG",png);
        // CF_DIB is used by native chat clients that do not consume WPF's Bitmap format.
        var converted=new FormatConvertedBitmap(image,PixelFormats.Bgra32,null,0);int stride=converted.PixelWidth*4;var pixels=new byte[stride*converted.PixelHeight];converted.CopyPixels(pixels,stride,0);
        var dib=new MemoryStream();using(var writer=new BinaryWriter(dib,System.Text.Encoding.UTF8,true)) { writer.Write(40);writer.Write(converted.PixelWidth);writer.Write(converted.PixelHeight);writer.Write((ushort)1);writer.Write((ushort)32);writer.Write(0);writer.Write(pixels.Length);writer.Write(3780);writer.Write(3780);writer.Write(0);writer.Write(0);for(int y=converted.PixelHeight-1;y>=0;y--)writer.Write(pixels,y*stride,stride); }dib.Position=0;data.SetData(DataFormats.Dib,dib);
        var files=new StringCollection {file};data.SetFileDropList(files);return data;
    }
}
