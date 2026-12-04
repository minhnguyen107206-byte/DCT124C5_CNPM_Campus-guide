using System.IO.Compression;
using CampusGuide.Web.Data;
using CampusGuide.Web.Models;
using Microsoft.EntityFrameworkCore;

namespace CampusGuide.Web.Services;

public record AudioFileItem(string Name, long SizeBytes, DateTime ModifiedAt, string Url);

public record AudioTransferResult(string SourceFolder, string TargetFolder, bool MoveMode, int CopiedCount, List<string> Files);

/// <summary>Xuất / sao chép / di chuyển file audio từ Folder 1 sang Folder 2 trong wwwroot/media/.</summary>
public class AudioExportService
{
    private static readonly HashSet<string> AllowedExt = new(StringComparer.OrdinalIgnoreCase)
        { ".mp3", ".wav", ".m4a", ".ogg", ".aac" };

    private readonly string _mediaRoot;
    private readonly AppDbContext _db;

    public AudioExportService(IWebHostEnvironment env, AppDbContext db)
    {
        var webRoot = env.WebRootPath ?? Path.Combine(env.ContentRootPath, "wwwroot");
        _mediaRoot = Path.Combine(webRoot, "media");
        Directory.CreateDirectory(_mediaRoot);
        _db = db;
    }

    public static string SanitizeFolder(string? name, string fallback)
    {
        var raw = (name ?? "").Trim();
        var clean = string.Concat(raw.Where(c => char.IsLetterOrDigit(c) || c is '-' or '_'));
        return string.IsNullOrWhiteSpace(clean) ? fallback : clean;
    }

    public string GetFolderPath(string folderName)
    {
        var safe = SanitizeFolder(folderName, "audio_folder1");
        var dir = Path.Combine(_mediaRoot, safe);
        Directory.CreateDirectory(dir);
        return dir;
    }

    public List<AudioFileItem> ListAudioFiles(string folderName)
    {
        var safe = SanitizeFolder(folderName, "audio_folder1");
        var dir = GetFolderPath(safe);
        return Directory.EnumerateFiles(dir)
            .Where(f => AllowedExt.Contains(Path.GetExtension(f)))
            .Select(f => new FileInfo(f))
            .OrderBy(fi => fi.Name)
            .Select(fi => new AudioFileItem(fi.Name, fi.Length, fi.LastWriteTime, $"/media/{safe}/{Uri.EscapeDataString(fi.Name)}"))
            .ToList();
    }

    /// <summary>Tạo các file audio .wav hợp lệ vào Folder 1 dựa trên các điểm đã xuất bản trong CSDL.</summary>
    public async Task<int> SeedSampleAudiosAsync(string sourceFolder = "audio_folder1", int take = 5)
    {
        var dir = GetFolderPath(sourceFolder);
        var points = await _db.Diems.AsNoTracking()
            .Where(d => d.TrangThai == TrangThaiDiem.DaXuatBan)
            .OrderBy(d => d.MaDiem)
            .Take(take)
            .ToListAsync();

        int created = 0;
        double[] freqs = { 440, 494, 523, 587, 659 };
        for (int i = 0; i < points.Count; i++)
        {
            var p = points[i];
            var code = string.IsNullOrWhiteSpace(p.MaQR) ? $"P{p.MaDiem:D2}" : p.MaQR;
            var fileName = $"{code}_diem{p.MaDiem}_vi.wav";
            var path = Path.Combine(dir, fileName);
            if (!File.Exists(path))
            {
                await File.WriteAllBytesAsync(path, BuildToneWav(freqs[i % freqs.Length], 1.2));
                created++;
            }
        }
        return created;
    }

    public async Task SaveUploadedAsync(string folderName, IFormFile file)
    {
        var ext = Path.GetExtension(file.FileName);
        if (!AllowedExt.Contains(ext))
            throw new InvalidOperationException("Chỉ chấp nhận file audio (.mp3, .wav, .m4a, .ogg, .aac).");
        var safeName = string.Concat(Path.GetFileName(file.FileName)
            .Select(c => char.IsLetterOrDigit(c) || c is '.' or '-' or '_' ? c : '_'));
        var dir = GetFolderPath(folderName);
        await using var fs = File.Create(Path.Combine(dir, safeName));
        await file.CopyToAsync(fs);
    }

    /// <summary>Xuất toàn bộ (hoặc các file được chọn) từ Folder 1 sang Folder 2 (Copy hoặc Move).</summary>
    public AudioTransferResult Transfer(string sourceFolder, string targetFolder, bool moveMode = false, IEnumerable<string>? selectedFiles = null)
    {
        var srcName = SanitizeFolder(sourceFolder, "audio_folder1");
        var dstName = SanitizeFolder(targetFolder, "audio_folder2");
        if (srcName.Equals(dstName, StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Folder 1 (nguồn) và Folder 2 (đích) phải khác tên nhau.");

        var srcDir = GetFolderPath(srcName);
        var dstDir = GetFolderPath(dstName);

        var filter = selectedFiles?
            .Where(x => !string.IsNullOrWhiteSpace(x))
            .Select(Path.GetFileName)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        var exported = new List<string>();
        foreach (var srcFile in Directory.EnumerateFiles(srcDir))
        {
            if (!AllowedExt.Contains(Path.GetExtension(srcFile))) continue;
            var fileName = Path.GetFileName(srcFile);
            if (filter != null && filter.Count > 0 && !filter.Contains(fileName)) continue;

            var dstFile = Path.Combine(dstDir, fileName);
            if (moveMode)
                File.Move(srcFile, dstFile, overwrite: true);
            else
                File.Copy(srcFile, dstFile, overwrite: true);

            exported.Add(fileName);
        }
        return new AudioTransferResult(srcName, dstName, moveMode, exported.Count, exported);
    }

    public int ClearFolder(string folderName)
    {
        var dir = GetFolderPath(folderName);
        int count = 0;
        foreach (var f in Directory.EnumerateFiles(dir))
        {
            if (!AllowedExt.Contains(Path.GetExtension(f))) continue;
            File.Delete(f);
            count++;
        }
        return count;
    }

    public byte[] ZipFolder(string folderName)
    {
        var dir = GetFolderPath(folderName);
        using var ms = new MemoryStream();
        using (var zip = new ZipArchive(ms, ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach (var f in Directory.EnumerateFiles(dir).Where(x => AllowedExt.Contains(Path.GetExtension(x))))
                zip.CreateEntryFromFile(f, Path.GetFileName(f), CompressionLevel.Optimal);
        }
        return ms.ToArray();
    }

    /// <summary>Tạo file PCM WAV 16-bit mono hợp lệ phát được trên trình duyệt.</summary>
    private static byte[] BuildToneWav(double freqHz, double seconds)
    {
        const int sampleRate = 16000;
        int numSamples = (int)(sampleRate * seconds);
        int dataBytes = numSamples * 2;
        using var ms = new MemoryStream(44 + dataBytes);
        using var bw = new BinaryWriter(ms);
        bw.Write("RIFF"u8);
        bw.Write(36 + dataBytes);
        bw.Write("WAVE"u8);
        bw.Write("fmt "u8);
        bw.Write(16);
        bw.Write((short)1);
        bw.Write((short)1);
        bw.Write(sampleRate);
        bw.Write(sampleRate * 2);
        bw.Write((short)2);
        bw.Write((short)16);
        bw.Write("data"u8);
        bw.Write(dataBytes);
        for (int i = 0; i < numSamples; i++)
        {
            double t = (double)i / sampleRate;
            double env = Math.Min(1.0, Math.Min(t * 20, (seconds - t) * 20));
            short sample = (short)(Math.Sin(2 * Math.PI * freqHz * t) * 12000 * env);
            bw.Write(sample);
        }
        return ms.ToArray();
    }
}
