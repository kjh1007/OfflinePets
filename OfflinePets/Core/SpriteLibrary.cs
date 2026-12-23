using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Windows;
using System.Windows.Media.Imaging;

namespace OfflinePets.Core;

internal sealed class SpriteClip
{
    public string Id { get; }
    public string Action { get; }
    public int[] FrameEnds { get; }
    private const double FallPlaybackRate = 2;
    private readonly int? _airborneLoopStart;
    private readonly bool[] _stationary;
    internal double MovingMilliseconds(double from,double to)
    {
        if(to<=from)return 0;
        if(!_stationary.Contains(true))return to-from;
        return MovingBefore(Math.Max(0,to))-MovingBefore(Math.Max(0,from));
    }
    private double MovingBefore(double elapsed)
    {
        double cycleMoving=0,partial=0,previous=0;
        double t=elapsed%Duration;
        for(int i=0;i<FrameEnds.Length;i++)
        {
            double end=FrameEnds[i];
            if(!_stationary[i]){cycleMoving+=end-previous;partial+=Math.Clamp(t-previous,0,end-previous);}
            previous=end;
        }
        return Math.Floor(elapsed/Duration)*cycleMoving+partial;
    }
    internal int? AirborneLoopStartMs => _airborneLoopStart;
    internal double AirborneOffsetMs => (_airborneLoopStart ?? 0) / FallPlaybackRate;
    public int Duration => FrameEnds[^1];
    public int LoopCount { get; }
    internal (double X,double Y)[]? JumpAnchors { get; }
    private readonly string _path;
    private readonly int _width, _height, _columns;
    private WeakReference<BitmapSource[]>? _cached;

    public SpriteClip(JsonElement entry, string folder, int width, int height, int columns)
    {
        Id = entry.GetProperty("id").GetString()!;
        Action = entry.GetProperty("action").GetString()!;
        if (!PetPackage.ValidId(Id) || entry.GetProperty("sheet").GetString() != Id + ".png")
            throw new InvalidDataException("잘못된 시트 이름");
        _path = folder + "/" + Id + ".png";
        (_width, _height, _columns) = (width, height, columns);
        int total = 0;
        FrameEnds = entry.GetProperty("durationsMs").EnumerateArray().Select(v =>
        {
            int duration = v.GetInt32();
            if (duration <= 0) throw new InvalidDataException("잘못된 프레임 시간");
            return total = checked(total + duration);
        }).ToArray();
        if (FrameEnds.Length == 0 || FrameEnds.Length != entry.GetProperty("frameCount").GetInt32())
            throw new InvalidDataException("프레임 개수 불일치");
        _stationary=new bool[FrameEnds.Length];
        if(entry.TryGetProperty("stationaryFrames",out var stationary))
            foreach(var item in stationary.EnumerateArray())
            {
                int i=item.GetInt32();
                if(i<0 || i>=FrameEnds.Length)throw new InvalidDataException("잘못된 정지 프레임");
                _stationary[i]=true;
            }
        if(entry.TryGetProperty("frameHoldsMs",out var holds))
        {
            var extra=holds.EnumerateArray().Select(v=>v.GetInt32()).ToArray();
            if(extra.Length!=FrameEnds.Length || extra.Where((v,i)=>v<0 || v>5000 || (v>0 && !_stationary[i])).Any())
                throw new InvalidDataException("잘못된 정지 시간");
            int added=0;
            for(int i=0;i<FrameEnds.Length;i++)FrameEnds[i]=checked(FrameEnds[i]+(added=checked(added+extra[i])));
        }
        if (entry.TryGetProperty("airborneLoopStart", out var loop))
        {
            int start = loop.GetInt32();
            if (start < 0 || start >= FrameEnds.Length) throw new InvalidDataException("잘못된 낙하 반복 구간");
            _airborneLoopStart = start == 0 ? 0 : FrameEnds[start - 1];
        }
        LoopCount = entry.GetProperty("loopCount").GetInt32();
        if(entry.TryGetProperty("jumpAnchors",out var anchors))
        {
            JumpAnchors=anchors.EnumerateArray().Select(a=>(X:a[0].GetDouble(),Y:a[1].GetDouble())).ToArray();
            if(JumpAnchors.Length!=FrameEnds.Length || JumpAnchors.Any(a=>!double.IsFinite(a.X)||!double.IsFinite(a.Y)||a.X<0||a.X>1||a.Y<0||a.Y>1))
                throw new InvalidDataException("잘못된 점프 앵커");
        }
    }

    public int IndexAt(double elapsed, out double next)
    {
        if (LoopCount > 0 && elapsed >= (double)Duration * LoopCount)
        {
            next = double.PositiveInfinity;
            return FrameEnds.Length - 1;
        }
        double t = Math.Max(0, elapsed) % Duration;
        int index = Array.BinarySearch(FrameEnds, (int)t);
        index = index >= 0 ? index + 1 : ~index;
        next = FrameEnds[index] - t;
        return index;
    }

    public int PlaybackIndex(double elapsed, out double next, bool moving = false)
    {
        if (moving) return IndexAt(Math.Max(0, elapsed) % Duration, out next);
        if (_airborneLoopStart is not int start) return IndexAt(elapsed, out next);
        const double rate = FallPlaybackRate;
        double t = Math.Max(0, elapsed) * rate;
        if (t >= Duration) t = start + (t - Duration) % (Duration - start);
        int frame = IndexAt(t, out next);
        next /= rate;
        return frame;
    }

    private BitmapSource[]? _fallback;
    internal BitmapSource[] FramesOrIdle(BitmapSource idle)
    {
        if (_fallback != null) return _fallback;
        try { return Frames(); }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            Diagnostics.Write($"clip={_path} action={Action}", ex);
            // Preserve frame indices used by jump, fall and movement timelines.
            return _fallback = Enumerable.Repeat(idle, FrameEnds.Length).ToArray();
        }
    }

    public BitmapSource[] Frames()
    {
        if (_cached != null && _cached.TryGetTarget(out var frames)) return frames;
        using var stream = SpriteLibrary.Open(_path);
        var sheet = new PngBitmapDecoder(stream, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad).Frames[0];
        if (sheet.PixelWidth != _width * _columns || sheet.PixelHeight != _height * ((FrameEnds.Length + _columns - 1) / _columns))
            throw new InvalidDataException("시트 크기 불일치: " + Id);
        sheet.Freeze();
        frames = new BitmapSource[FrameEnds.Length];
        for (int i = 0; i < frames.Length; ++i)
        {
            var frame = new CroppedBitmap(sheet, new Int32Rect(i % _columns * _width, i / _columns * _height, _width, _height));
            frame.Freeze();
            frames[i] = frame;
        }
        _cached = new(frames);
        return frames;
    }
}

internal sealed class SpriteLibrary
{
    public string Name { get; }
    public string Id { get; }
    public double Aspect { get; }
    public ILookup<string, SpriteClip> Actions { get; }

    internal static Stream Open(string path) =>
        Application.GetResourceStream(new Uri("pack://application:,,,/" + path))?.Stream
        ?? throw new FileNotFoundException("기본 액션 리소스를 찾을 수 없습니다.", path);

    public SpriteLibrary(string id)
    {
        if (!PetPackage.ValidId(id)) throw new InvalidDataException("잘못된 펫 ID");
        string folder = "Assets/Clips/" + id;
        using var stream = Open(folder + "/animations.json");
        using var doc = JsonDocument.Parse(stream);
        var manifest = doc.RootElement;
        if (manifest.GetProperty("formatVersion").GetInt32() != 1 || manifest.GetProperty("order").GetString() != "row-major" ||
            manifest.GetProperty("id").GetString() != id) throw new InvalidDataException("잘못된 애니메이션 목록");
        Id = id;
        Name = manifest.GetProperty("displayName").GetString()!;
        int width = manifest.GetProperty("frameWidth").GetInt32(), height = manifest.GetProperty("frameHeight").GetInt32();
        int columns = manifest.GetProperty("columns").GetInt32();
        Aspect = (double)height / width;
        Actions = manifest.GetProperty("animations").EnumerateArray()
            .Select(e => new SpriteClip(e, folder, width, height, columns)).ToLookup(c => c.Action);
    }

    private readonly Dictionary<string, Queue<SpriteClip>> _remaining = new();

    public SpriteClip Pick(params string[] actions)
    {
        string action=actions[Random.Shared.Next(actions.Length)];
        if (!_remaining.TryGetValue(action,out var queue))
            _remaining[action]=queue=new Queue<SpriteClip>();
        if (queue.Count==0)
        {
            var clips=Actions[action].ToArray();
            Random.Shared.Shuffle(clips);
            foreach (var clip in clips) queue.Enqueue(clip);
        }
        return queue.Dequeue();
    }
}
