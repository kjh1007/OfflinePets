using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;

namespace OfflinePets.Core;

public sealed class PetConfig
{
    public string InstanceId { get; set; } = Guid.NewGuid().ToString("N");
    public string PackageId { get; set; } = "retriever";
    public string Name { get; set; } = "리트리버";
    public int Size { get; set; } = 112;
    public int? X { get; set; }
    public int? Y { get; set; }
    public bool Paused { get; set; }
}

public sealed class Settings
{
    public bool UseRetrieverIcon { get; set; }
    public bool CrossDisplayRoaming { get; set; }
    public bool WindowPlatforms { get; set; } = true;
    public bool PetGreetings { get; set; } = true;
    public bool AlwaysOnTop { get; set; } = true;
    public bool Hidden { get; set; }
    public int Speed { get; set; } = 100;
    public List<PetConfig> Pets { get; set; } = new() { new PetConfig() };
    public const int MaxPets = 12;
    public static string Root => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "OfflinePets");
    public static string Packages => Path.Combine(Root, "Pets");
    private static string FilePath => Path.Combine(Root, "settings.json");
    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true, MaxDepth = 12 };

    public static Settings Load(out string? warning)
    {
        warning = null;
        try
        {
            if (!File.Exists(FilePath)) return new Settings();
            if (new FileInfo(FilePath).Length > 128 * 1024) throw new InvalidDataException("설정 파일 크기 초과");
            var s = JsonSerializer.Deserialize<Settings>(File.ReadAllBytes(FilePath), Json) ?? throw new InvalidDataException("설정이 비어 있습니다.");
            s.Speed = Math.Clamp(s.Speed, 50, 200);
            s.Pets ??= new();
            var seen = new HashSet<string>(StringComparer.Ordinal);
            s.Pets.RemoveAll(p => p is null || !PetPackage.ValidId(p.PackageId) || !Guid.TryParseExact(p.InstanceId, "N", out _) || !seen.Add(p.InstanceId));
            if (s.Pets.Count > MaxPets) s.Pets.RemoveRange(MaxPets, s.Pets.Count - MaxPets);
            foreach (var p in s.Pets) { p.Size = Math.Clamp(p.Size, 64, 240); p.Name = string.IsNullOrWhiteSpace(p.Name) ? p.PackageId : p.Name[..Math.Min(40, p.Name.Length)]; }
            return s;
        }
        catch (Exception ex) { warning = "설정을 읽지 못해 기본 설정으로 시작합니다: " + ex.Message; return new Settings(); }
    }

    public void Save()
    {
        Directory.CreateDirectory(Root);
        string temp = FilePath + ".tmp";
        File.WriteAllBytes(temp, JsonSerializer.SerializeToUtf8Bytes(this, Json));
        File.Move(temp, FilePath, true);
    }
}
