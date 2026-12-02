using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;

namespace OfflinePets.Core;

internal enum ScheduleMode { General, Priority, Fixed }
internal enum AlertStrength { Normal, Emphasis, Focus }
internal enum AlertTarget { Random, Selected, All }

internal sealed class ScheduleAlert
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public bool AtEnd { get; set; }
    public int MinutesBefore { get; set; }
    public string Action { get; set; } = "happy";
    public string Message { get; set; } = "{name}";
    public AlertStrength Strength { get; set; }
    public bool Sound { get; set; }
}
internal sealed class ScheduleSession
{
    public int Start { get; set; } = 720;
    public int End { get; set; } = 780;
}
internal sealed class PetSchedule
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string Name { get; set; } = "새 스케줄";
    public bool Enabled { get; set; } = true;
    public bool Range { get; set; }
    public int Start { get; set; } = 720;
    public int End { get; set; } = 780;
    public bool Rotation { get; set; }
    public DateTime? RotationStart { get; set; }
    public List<ScheduleSession> Sessions { get; set; } = new();
    public int Days { get; set; } = 62;
    public bool AllPets { get; set; } = true;
    public List<string> PetIds { get; set; } = new();
    public ScheduleMode Mode { get; set; }
    public string Action { get; set; } = "work";
    public AlertTarget Target { get; set; }
    public string? AlertPetId { get; set; }
    public List<ScheduleAlert> Alerts { get; set; } = new();
    public int SessionIndex(DateTime day)
    {
        if(!Rotation || RotationStart is not DateTime anchor || day.Date<anchor.Date || Sessions==null || Sessions.Count<2)return -1;
        return ((day.Date-anchor.Date).Days/7)%Sessions.Count;
    }
    public bool OccursOn(DateTime day) => (Days & (1 << (int)day.DayOfWeek)) != 0 && (!Rotation || SessionIndex(day)>=0);
    public int StartMinutes(DateTime day) { int i=SessionIndex(day);return i<0?Start:Sessions[i].Start; }
    public int EndMinutes(DateTime day) { int i=SessionIndex(day);return i<0?End:Sessions[i].End; }
    public DateTime StartAt(DateTime day)=>day.Date.AddMinutes(StartMinutes(day));
    public bool AppliesTo(string id) => AllPets || PetIds.Contains(id);
    public DateTime EndAt(DateTime day) => day.Date.AddMinutes(EndMinutes(day) + (EndMinutes(day) <= StartMinutes(day) ? 1440 : 0));
    public DateTime? ActiveStart(DateTime now)
    {
        if (!Enabled || !Range || Mode == ScheduleMode.General) return null;
        foreach (var day in new[]{now.Date,now.Date.AddDays(-1)})
        {
            var start=StartAt(day);
            if(OccursOn(day) && now>=start && now<EndAt(day))return start;
        }
        return null;
    }
}
internal sealed record DueAlert(PetSchedule Schedule, ScheduleAlert Alert, DateTime At, DateTime EventAt)
{
    public string Key => Schedule.Id + "/" + Alert.Id + "/" + EventAt.Ticks;
    public string Text => (string.IsNullOrWhiteSpace(Alert.Message)?Schedule.Name:Alert.Message).Replace("{name}",Schedule.Name)
        .Replace("{remaining}",Alert.MinutesBefore.ToString()).Replace("{time}",EventAt.ToString("HH:mm"));
}
internal static class ScheduleRules
{
    internal static readonly string[] Actions = new[]{"neutral"}.Concat(PetInstance.IdleEmotions).ToArray();
    public static PetSchedule? Active(IEnumerable<PetSchedule> list,string id,DateTime now)
        => list.Where(s=>s.AppliesTo(id)).Select(s=>(s,at:s.ActiveStart(now)))
            .Where(x=>x.at.HasValue).OrderByDescending(x=>x.at).ThenBy(x=>x.s.Id,StringComparer.Ordinal).Select(x=>x.s).FirstOrDefault();
    public static IEnumerable<DueAlert> Due(IEnumerable<PetSchedule> list,DateTime from,DateTime to)
    {
        if(to<=from)yield break;
        foreach(var s in list.Where(s=>s.Enabled))
        foreach(var a in s.Alerts)
        // Seven-day advance maximum, plus overnight end and a previous start day.
        for(var day=from.Date.AddDays(-1);day<=to.Date.AddDays(8);day=day.AddDays(1))
        {
            if(!s.OccursOn(day))continue;
            var evt=s.Range && a.AtEnd?s.EndAt(day):s.StartAt(day);
            var at=evt.AddMinutes(-a.MinutesBefore);
            if(at>from && at<=to)yield return new(s,a,at,evt);
        }
    }
    public static bool Overlaps(PetSchedule a,PetSchedule b)
    {
        if(!a.Enabled || !b.Enabled || !a.Range || !b.Range || a.Mode==ScheduleMode.General || b.Mode==ScheduleMode.General)return false;
        if(!a.AllPets && !b.AllPets && !a.PetIds.Intersect(b.PetIds).Any())return false;
        // Compare one complete joint cycle, including the preceding overnight interval.
        var week=a.Rotation?a.RotationStart!.Value:b.Rotation?b.RotationStart!.Value:new DateTime(2026,1,5);
        if(b.Rotation && b.RotationStart!.Value>week)week=b.RotationStart.Value;
        int p=a.Rotation?a.Sessions.Count:1,q=b.Rotation?b.Sessions.Count:1;
        int xg=p,yg=q;while(yg!=0){int r=xg%yg;xg=yg;yg=r;}
        int days=7*(p/xg)*q;
        for(int i=-1;i<days;i++)
        {
            var x=week.AddDays(i);
            if(!a.OccursOn(x))continue;
            for(int j=-1;j<=1;j++)
            {
                var y=x.AddDays(j);
                if(b.OccursOn(y) && a.StartAt(x)<b.EndAt(y) && b.StartAt(y)<a.EndAt(x))return true;
            }
        }
        return false;
    }
    public static void Validate(PetSchedule s)
    {
        if(!Guid.TryParseExact(s.Id,"N",out _) || string.IsNullOrWhiteSpace(s.Name) || s.Name.Length>80 ||
            s.Start<0 || s.Start>=1440 || s.End<0 || s.End>=1440 || (s.Range && !s.Rotation && s.Start==s.End) ||
            s.Days<1 || s.Days>127 || !Enum.IsDefined(s.Mode) || !Enum.IsDefined(s.Target) ||
            s.PetIds==null || s.PetIds.Count>Settings.MaxPets || s.PetIds.Any(id=>!Guid.TryParseExact(id,"N",out _)) ||
            (!s.AllPets && s.Range && s.Mode!=ScheduleMode.General && s.PetIds.Count==0) ||
            (s.Target==AlertTarget.Selected && !Guid.TryParseExact(s.AlertPetId,"N",out _)) ||
            !Actions.Contains(s.Action) || s.Alerts==null || s.Alerts.Count>12)
            throw new InvalidDataException("스케줄 설정값을 확인하세요.");
        if(s.Sessions==null || s.Sessions.Count>52 || s.Sessions.Any(x=>x==null || x.Start<0 || x.Start>=1440 || x.End<0 || x.End>=1440) ||
            (s.Rotation && (s.RotationStart is not DateTime anchor || anchor!=anchor.Date || anchor.DayOfWeek!=DayOfWeek.Monday ||
                anchor.Year<1900 || anchor.Year>9990 || s.Sessions.Count<2 || (s.Range && s.Sessions.Any(x=>x.Start==x.End)))))
            throw new InvalidDataException("주간 순환 기준일과 세션 시간(2~52개)을 확인하세요.");
        var ids=new HashSet<string>();
        foreach(var a in s.Alerts)
            if(a==null || !Guid.TryParseExact(a.Id,"N",out _) || !ids.Add(a.Id) || a.MinutesBefore<0 || a.MinutesBefore>10080 ||
                a.Message==null || a.Message.Length>240 || !Actions.Contains(a.Action) || !Enum.IsDefined(a.Strength) || (!s.Range && a.AtEnd))
                throw new InvalidDataException("알림 설정값을 확인하세요.");
    }
}
internal static class ScheduleStore
{
    private static string PathName => Path.Combine(Settings.Root,"schedules.json");
    private static readonly JsonSerializerOptions Json=new(){WriteIndented=true,MaxDepth=16};
    public static List<PetSchedule> Load(out string? warning)
    {
        warning=null;
        try
        {
            if(!File.Exists(PathName))return new();
            if(new FileInfo(PathName).Length>4*1024*1024)throw new InvalidDataException("스케줄 파일 크기 초과");
            var list=JsonSerializer.Deserialize<List<PetSchedule>>(File.ReadAllBytes(PathName),Json)??throw new InvalidDataException();
            if(list.Count>100 || list.Any(s=>s==null) || list.Select(s=>s.Id).Distinct().Count()!=list.Count)throw new InvalidDataException();
            foreach(var s in list)ScheduleRules.Validate(s);
            return list;
        }
        catch(Exception ex){warning="스케줄을 읽지 못했습니다. 기존 펫 설정은 유지됩니다. "+ex.Message;return new();}
    }
    public static void Save(List<PetSchedule> list)
    {
        if(list.Count>100)throw new InvalidDataException("스케줄은 최대 100개까지 등록할 수 있습니다.");
        foreach(var s in list)ScheduleRules.Validate(s);
        Directory.CreateDirectory(Settings.Root);
        var tmp=PathName+".tmp";
        var bytes=JsonSerializer.SerializeToUtf8Bytes(list,Json);
        if(bytes.Length>4*1024*1024)throw new InvalidDataException("스케줄 파일 크기 초과");
        File.WriteAllBytes(tmp,bytes);
        File.Move(tmp,PathName,true);
    }
}
