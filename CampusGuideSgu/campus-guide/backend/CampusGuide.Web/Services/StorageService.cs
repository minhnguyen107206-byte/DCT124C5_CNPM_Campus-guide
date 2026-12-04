namespace CampusGuide.Web.Services;

/// <summary>Lưu file (ảnh, audio, gói offline) và xuất file giữa Folder 1 -> Folder 2 trong /media/.</summary>
public interface IStorageService
{
    /// <returns>Đường dẫn tương đối dạng /media/{folder}/{file}</returns>
    Task<string> SaveAsync(byte[] data, string folder, string fileName);
    Task<byte[]?> ReadAsync(string relativeUrl);
    void Delete(string? relativeUrl);
    string PhysicalPath(string relativeUrl);
    /// <summary>Xuất (sao chép hoặc di chuyển) file audio từ Folder 1 sang Folder 2.</summary>
    List<string> ExportFolder(string sourceFolder, string targetFolder, bool moveMode = false, IEnumerable<string>? extensions = null);
}

public class LocalStorageService : IStorageService
{
    private readonly string _webRoot;

    public LocalStorageService(IWebHostEnvironment env)
    {
        _webRoot = env.WebRootPath ?? Path.Combine(env.ContentRootPath, "wwwroot");
        Directory.CreateDirectory(Path.Combine(_webRoot, "media"));
    }

    public async Task<string> SaveAsync(byte[] data, string folder, string fileName)
    {
        var safe = string.Concat(fileName.Select(c => char.IsLetterOrDigit(c) || c is '.' or '-' or '_' ? c : '_'));
        var dir = Path.Combine(_webRoot, "media", folder);
        Directory.CreateDirectory(dir);
        await File.WriteAllBytesAsync(Path.Combine(dir, safe), data);
        return $"/media/{folder}/{safe}";
    }

    public async Task<byte[]?> ReadAsync(string relativeUrl)
    {
        var p = PhysicalPath(relativeUrl);
        return File.Exists(p) ? await File.ReadAllBytesAsync(p) : null;
    }

    public void Delete(string? relativeUrl)
    {
        if (string.IsNullOrEmpty(relativeUrl)) return;
        var p = PhysicalPath(relativeUrl);
        if (File.Exists(p)) File.Delete(p);
    }

    public string PhysicalPath(string relativeUrl)
    {
        var rel = relativeUrl.TrimStart('/').Replace('/', Path.DirectorySeparatorChar);
        var full = Path.GetFullPath(Path.Combine(_webRoot, rel));
        if (!full.StartsWith(Path.GetFullPath(_webRoot))) throw new InvalidOperationException("Đường dẫn không hợp lệ");
        return full;
    }

    public List<string> ExportFolder(string sourceFolder, string targetFolder, bool moveMode = false, IEnumerable<string>? extensions = null)
    {
        var srcDir = Path.Combine(_webRoot, "media", sourceFolder);
        var dstDir = Path.Combine(_webRoot, "media", targetFolder);
        if (Path.GetFullPath(srcDir).Equals(Path.GetFullPath(dstDir), StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Folder 1 (nguồn) và Folder 2 (đích) phải khác nhau.");

        Directory.CreateDirectory(srcDir);
        Directory.CreateDirectory(dstDir);
        var extSet = extensions != null ? new HashSet<string>(extensions, StringComparer.OrdinalIgnoreCase) : null;
        var exported = new List<string>();

        foreach (var srcFile in Directory.EnumerateFiles(srcDir))
        {
            if (extSet != null && !extSet.Contains(Path.GetExtension(srcFile))) continue;
            var name = Path.GetFileName(srcFile);
            var dstFile = Path.Combine(dstDir, name);
            if (moveMode) File.Move(srcFile, dstFile, overwrite: true);
            else File.Copy(srcFile, dstFile, overwrite: true);
            exported.Add(name);
        }
        return exported;
    }
}
