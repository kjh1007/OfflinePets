using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Media.Imaging;

namespace OfflinePets.Core;

public enum Pose { Idle, Right, Left, Wave, Jump, Failed, Waiting, Busy, Review }
public readonly record struct AnimationSpec(int Row, int Frames, int DurationMs);

public sealed class PetPackage
{
    public const int FrameWidth = 192, FrameHeight = 208, Columns = 8;
    private const int MaxImage = 24 * 1024 * 1024;
    private static readonly Regex IdPattern = new(@"\A[a-z0-9][a-z0-9_-]{0,63}\z", RegexOptions.CultureInvariant);
    private static readonly AnimationSpec[] Specs = { new(0,6,5500),new(1,8,1060),new(2,8,1060),new(3,4,700),new(4,5,840),new(5,8,1220),new(6,6,1010),new(7,6,820),new(8,6,1030) };
    public static AnimationSpec Spec(Pose pose) => Specs[(int)pose];
    public static bool ValidId(string? id) => id != null && IdPattern.IsMatch(id) && id != "builtin";
    public string Id { get; }
    public string DisplayName { get; }
    public int Version { get; }
    private readonly BitmapSource[][] _frames = new BitmapSource[9][];
    public BitmapSource Frame(Pose pose, int index) => _frames[(int)pose][index];
    private PetPackage(string id, string name, int version, BitmapSource atlas)
    {
        Id = id; DisplayName = name; Version = version;
        foreach (Pose pose in Enum.GetValues<Pose>())
        {
            var a = Spec(pose);
            _frames[(int)pose] = new BitmapSource[a.Frames];
            for (int i = 0; i < a.Frames; i++)
            {
                var crop = new CroppedBitmap(atlas, new Int32Rect(i*FrameWidth, a.Row*FrameHeight, FrameWidth, FrameHeight));
                crop.Freeze(); _frames[(int)pose][i] = crop;
            }
        }
        Preview = Frame(Pose.Idle, 0);
    }
    private static (string Id, string Name, int Version) Metadata(byte[] data)
    {
        using var doc = JsonDocument.Parse(data, new JsonDocumentOptions { MaxDepth = 16 });
        var e = doc.RootElement;
        if (e.ValueKind != JsonValueKind.Object) throw new InvalidDataException("pet.json 형식 오류");
        string id = e.GetProperty("id").GetString() ?? "";
        string name = e.GetProperty("displayName").GetString() ?? "";
        if (!ValidId(id) || string.IsNullOrWhiteSpace(name) || name.Length > 80) throw new InvalidDataException("펫 ID 또는 이름이 올바르지 않습니다.");
        if (e.GetProperty("spritesheetPath").GetString() != "spritesheet.webp") throw new InvalidDataException("WebP 기반 OpenPets 패키지만 지원합니다. SVG는 지원하지 않습니다.");
        int version = 1;
        if (e.TryGetProperty("spriteVersionNumber", out var v)) { if (!v.TryGetInt32(out version) || version != 2) throw new InvalidDataException("지원하지 않는 spriteVersionNumber입니다."); }
        return (id,name,version);
    }
    private static byte[] ReadBounded(string path, int max)
    {
        if ((File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0) throw new InvalidDataException("심볼릭 링크 파일은 허용하지 않습니다.");
        using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        if (fs.Length <= 0 || fs.Length > max) throw new InvalidDataException("파일 크기 제한 초과: " + Path.GetFileName(path));
        var bytes = new byte[(int)fs.Length]; fs.ReadExactly(bytes); return bytes;
    }
    private static void ValidateLocal(string path)
    {
        var full = Path.GetFullPath(path);
        if (full.StartsWith(@"\\", StringComparison.Ordinal) || new DriveInfo(Path.GetPathRoot(full)!).DriveType == DriveType.Network) throw new InvalidDataException("로컬 디스크의 파일만 선택하세요.");
        for (var d = new DirectoryInfo(full); d != null; d = d.Parent)
            if (d.Exists && (d.Attributes & FileAttributes.ReparsePoint) != 0) throw new InvalidDataException("연결된 폴더는 허용하지 않습니다.");
    }
    private static BitmapSource Decode(byte[] bytes, int height, bool png)
    {
        if (png)
        {
            if (bytes.Length < 24 || !bytes.AsSpan(0,8).SequenceEqual(new byte[]{137,80,78,71,13,10,26,10}) || !bytes.AsSpan(12,4).SequenceEqual("IHDR"u8) || BinaryPrimitives.ReadUInt32BigEndian(bytes.AsSpan(16,4)) != 1536 || BinaryPrimitives.ReadUInt32BigEndian(bytes.AsSpan(20,4)) != height) throw new InvalidDataException("PNG 스프라이트 크기가 올바르지 않습니다.");
        }
        else ValidateWebP(bytes, height);
        using var stream = new MemoryStream(bytes, false);
        var decoder = BitmapDecoder.Create(stream, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
        if (decoder.Frames.Count != 1) throw new InvalidDataException("정적 스프라이트만 지원합니다.");
        var bitmap = decoder.Frames[0];
        if (bitmap.PixelWidth != 1536 || bitmap.PixelHeight != height) throw new InvalidDataException($"스프라이트 크기는 1536×{height}이어야 합니다.");
        bitmap.Freeze(); return bitmap;
    }
    private static void ValidateWebP(byte[] b, int height)
    {
        if (b.Length < 20 || !b.AsSpan(0,4).SequenceEqual("RIFF"u8) || !b.AsSpan(8,4).SequenceEqual("WEBP"u8) || BinaryPrimitives.ReadUInt32LittleEndian(b.AsSpan(4,4)) != b.Length-8) throw new InvalidDataException("WebP 헤더 오류");
        bool found = false;
        for (int p = 12; p <= b.Length-8;)
        {
            var tag = b.AsSpan(p,4); uint len = BinaryPrimitives.ReadUInt32LittleEndian(b.AsSpan(p+4,4));
            if (len > b.Length-p-8) throw new InvalidDataException("WebP 청크 오류");
            var c = b.AsSpan(p+8,(int)len); int w=0,h=0;
            if (tag.SequenceEqual("ANIM"u8) || tag.SequenceEqual("ANMF"u8)) throw new InvalidDataException("애니메이션 WebP 파일은 지원하지 않습니다.");
            if (tag.SequenceEqual("VP8X"u8)) { if (c.Length < 10 || (c[0]&2)!=0) throw new InvalidDataException("WebP 확장 헤더 오류"); w=1+c[4]+(c[5]<<8)+(c[6]<<16); h=1+c[7]+(c[8]<<8)+(c[9]<<16); }
            else if (tag.SequenceEqual("VP8 "u8)) { if(c.Length<10 || c[3]!=0x9d || c[4]!=1 || c[5]!=0x2a) throw new InvalidDataException("VP8 헤더 오류"); w=BinaryPrimitives.ReadUInt16LittleEndian(c[6..])&0x3fff; h=BinaryPrimitives.ReadUInt16LittleEndian(c[8..])&0x3fff; found=true; }
            else if (tag.SequenceEqual("VP8L"u8)) { if(c.Length<5 || c[0]!=0x2f) throw new InvalidDataException("VP8L 헤더 오류"); uint bits=BinaryPrimitives.ReadUInt32LittleEndian(c[1..]); w=1+(int)(bits&0x3fff); h=1+(int)((bits>>14)&0x3fff); found=true; }
            if (w!=0 && (w!=1536 || h!=height)) throw new InvalidDataException($"WebP 크기는 1536×{height}이어야 합니다.");
            p += 8+(int)len+((int)len&1);
        }
        if (!found) throw new InvalidDataException("WebP 이미지 데이터 없음");
    }
    internal SpriteLibrary? Library { get; }
    internal BitmapSource Preview { get; }
    internal double Aspect => Library?.Aspect ?? (double)FrameHeight / FrameWidth;
    private PetPackage(SpriteLibrary library, string? packageId = null)
    {
        Library = library;
        Id = packageId ?? library.Id;
        DisplayName = library.Name;
        Version = 1;
        foreach (var clip in library.Actions["neutral"])
        {
            try { Preview = clip.Frames()[0]; return; }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            { Diagnostics.Write($"preview pet={Id} clip={clip.Id}",ex); }
        }
        throw new InvalidDataException("사용 가능한 대기 동작이 없습니다.");
    }
    public static PetPackage BuiltIn(string id = "retriever") => new(new SpriteLibrary(id));
    internal static PetPackage LegacySample()
    {
        static byte[] Resource(string name) { using var s = Application.GetResourceStream(new Uri("pack://application:,,,/Assets/"+name))!.Stream; using var m=new MemoryStream(); s.CopyTo(m); return m.ToArray(); }
        var meta=Metadata(Resource("pet.json"));
        ValidateWebP(Resource("spritesheet.webp"),1872);
        return new PetPackage(meta.Id,meta.Name,meta.Version,Decode(Resource("spritesheet.png"),1872,true));
    }
    public static PetPackage Load(string folder)
    {
        ValidateLocal(folder);
        var m=Metadata(ReadBounded(Path.Combine(folder,"pet.json"),128*1024)); int height=m.Version==2?2288:1872;
        var webp=ReadBounded(Path.Combine(folder,"spritesheet.webp"),MaxImage); ValidateWebP(webp,height);
        BitmapSource atlas;
        string png=Path.Combine(folder,"spritesheet.png");
        if(File.Exists(png))
        {
            var bytes = ReadBounded(png,MaxImage);
            // Upgrade the two previously distributed sampled atlases. Keep custom artwork with the same ID.
            string? fingerprint = m.Id switch {
                "maltese-actions" => "D38AD02924656A292E9A4159DA885CA38C4F3F3ED1BE6ADE38674DF503C1EE2D",
                "retriever-actions" => "3BDA0475C4AA5042D1C23B75331F4F5A83FE049E7C1276FC933857348122F4C4",
                _ => null };
            if (fingerprint != null && Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(bytes)) == fingerprint)
                return new PetPackage(new SpriteLibrary(m.Id.Split('-')[0]), m.Id);
            atlas=Decode(bytes,height,true);
        }
        else
        {
            try { atlas=Decode(webp,height,false); }
            catch (Exception ex) when(ex is NotSupportedException || ex is FileFormatException || ex is System.Runtime.InteropServices.COMException)
            { throw new InvalidDataException("Windows WebP 디코더가 없거나 파일을 읽을 수 없습니다. tools/Convert-WebP.html로 PNG를 생성한 뒤 같은 폴더에 넣으세요.",ex); }
        }
        return new PetPackage(m.Id,m.Name,m.Version,atlas);
    }
    public static PetPackage Import(string jsonPath)
    {
        string folder=Path.GetDirectoryName(Path.GetFullPath(jsonPath))!;
        ValidateLocal(folder);
        if(!Path.GetFileName(jsonPath).Equals("pet.json",StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException("pet.json을 선택하세요.");
        var pack=Load(folder);
        if(pack.Id is "retriever" or "maltese") throw new InvalidDataException("기본 펫 ID는 예약되어 있습니다. 복제는 관리 화면에서 하세요.");
        Directory.CreateDirectory(Settings.Packages); ValidateLocal(Settings.Packages);
        string target=Path.Combine(Settings.Packages,pack.Id);
        if(Directory.Exists(target) || File.Exists(target)) throw new InvalidDataException("이미 같은 ID의 패키지가 있습니다.");
        string temp=Path.Combine(Settings.Packages,".import-"+Guid.NewGuid().ToString("N")); Directory.CreateDirectory(temp);
        try
        {
            foreach(string f in new[]{"pet.json","spritesheet.webp","spritesheet.png"}) { string src=Path.Combine(folder,f); if(File.Exists(src)) File.WriteAllBytes(Path.Combine(temp,f),ReadBounded(src,f=="pet.json"?128*1024:MaxImage)); }
            var copy=Load(temp); if(copy.Id!=pack.Id) throw new InvalidDataException("가져오는 중 패키지가 변경되었습니다."); Directory.Move(temp,target); return copy;
        }
        finally { if(Directory.Exists(temp)) Directory.Delete(temp,true); }
    }
}
